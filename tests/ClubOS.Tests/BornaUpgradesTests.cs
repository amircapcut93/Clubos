using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ClubOS.Application.DTOs;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ClubOS.Tests;

public sealed class BornaUpgradesTests
{
    private sealed class TestDbFactory : IDbContextFactory<ClubOsDbContext>
    {
        private readonly DbContextOptions<ClubOsDbContext> _options;

        public TestDbFactory(string dbName)
        {
            _options = new DbContextOptionsBuilder<ClubOsDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
        }

        public ClubOsDbContext CreateDbContext() => new(_options);
    }

    private static async Task<TestDbFactory> CreateInitializedFactoryAsync(string dbName)
    {
        var factory = new TestDbFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);
        return factory;
    }

    [Fact]
    public async Task CoreSubscriptions_MultiSportBundleAndWeeklyCapDecrementAtomically()
    {
        var factory = await CreateInitializedFactoryAsync($"SubTest_{Guid.NewGuid():N}");
        var service = new SubscriptionUpgradeService(factory);

        var disciplines = await service.GetDisciplinesAsync();
        Assert.True(disciplines.Count >= 2);
        var bb = disciplines[0];
        var cf = disciplines[1];

        var schedule = await service.CreateScheduleAsync(new SessionScheduleInput(
            bb.Id, "MAIN_HALL", "سانس صبح آقایان", DayOfWeek.Saturday, "08:00", "11:00", 40, Gender.Male));
        Assert.True(schedule.Id > 0);

        var plan = await service.CreateMultiSportPlanAsync(new CreateMultiSportPlanRequest(
            "پکیج ترکیبی بدنسازی + کراس‌فیت",
            30,
            30_000_000,
            WeeklyLimit: 2,
            MinPaymentIrr: 10_000_000,
            new[]
            {
                new PlanDisciplineInput(bb.Id, 12),
                new PlanDisciplineInput(cf.Id, 4)
            }));

        Assert.Equal(16, plan.TotalSessions);
        Assert.Equal(2, plan.WeeklyLimit);

        int memberId;
        await using (var db = factory.CreateDbContext())
        {
            var m = new Member { MemberCode = "M-1001", FirstName = "امیر", LastName = "تستی", Status = MemberStatus.Active };
            db.Members.Add(m);
            await db.SaveChangesAsync();
            memberId = m.Id;
        }

        var sub = await service.EnrollMemberAsync(new EnrollSubscriptionRequest(
            memberId, plan.Id, AdditionalDays: 5, DiscountPercent: 10m, PaidAmountIrr: 27_000_000));
        Assert.Equal(5, sub.AdditionalDays);
        Assert.Equal(3_000_000, sub.DiscountIrr);
        Assert.Equal(16, sub.RemainingSessions);

        // Check-in #1 (Bodybuilding)
        var c1 = await service.CheckInWithRulesAsync(memberId, bb.Id, lockerNumber: 12);
        Assert.True(c1.Allowed);
        Assert.Equal(15, c1.RemainingSessionsTotal);
        Assert.Equal(11, c1.RemainingDisciplineSessions);
        Assert.Equal(1, c1.WeeklyUsedCount);
        Assert.Equal("M-1001", c1.MemberNumber);
        Assert.Equal("L-12", c1.LockerLabel);

        // Check-in #2 (CrossFit)
        var c2 = await service.CheckInWithRulesAsync(memberId, cf.Id, lockerNumber: 14);
        Assert.True(c2.Allowed);
        Assert.Equal(14, c2.RemainingSessionsTotal);
        Assert.Equal(3, c2.RemainingDisciplineSessions);
        Assert.Equal(2, c2.WeeklyUsedCount);

        // Check-in #3 in same week -> blocked by WeeklyLimit=2
        var c3 = await service.CheckInWithRulesAsync(memberId, bb.Id);
        Assert.False(c3.Allowed);
        Assert.Equal(2, c3.WeeklyUsedCount);
        Assert.Equal(14, c3.RemainingSessionsTotal);
    }

    [Fact]
    public async Task CoreFinanceSplit_SplitPaymentDailyCloseIdempotencyAndRefundOffset()
    {
        var factory = await CreateInitializedFactoryAsync($"FinTest_{Guid.NewGuid():N}");
        var subSvc = new SubscriptionUpgradeService(factory);
        var finSvc = new FinanceSplitService(factory);

        int memberId;
        int planId;
        await using (var db = factory.CreateDbContext())
        {
            var m = new Member { MemberCode = "M-2001", FirstName = "رضا", LastName = "کریمی" };
            db.Members.Add(m);
            await db.SaveChangesAsync();
            memberId = m.Id;
            planId = (await db.MembershipPlans.FirstAsync()).Id;
        }

        var sub = await subSvc.EnrollMemberAsync(new EnrollSubscriptionRequest(memberId, planId, PaidAmountIrr: 0));

        // 10,000,000 gross, 0 discount, 0 tax -> 60% POS (6,000,000) + 40% Cash (4,000,000)
        var payReq = new RecordSplitPaymentRequest(
            IdempotencyKey: "idem-pay-001",
            MemberId: memberId,
            SubscriptionId: sub.Id,
            CashRegisterId: null,
            IncomeCenterId: null,
            ShahriehIrr: 10_000_000,
            Splits: new[]
            {
                new PaymentSplitInput(PaymentMethod.CardPos, 6_000_000, "POS-991"),
                new PaymentSplitInput(PaymentMethod.Cash, 4_000_000)
            });

        var payRes = await finSvc.RecordSplitPaymentAsync(payReq);
        Assert.True(payRes.Succeeded);
        Assert.False(payRes.WasIdempotentReplay);
        Assert.Equal(10_000_000, payRes.NetTotalIrr);
        Assert.Equal(10_000_000, payRes.PaidTotalIrr);
        Assert.Equal(0, payRes.RemainingBalanceIrr);

        // Idempotent replay should NOT double-record
        var replayRes = await finSvc.RecordSplitPaymentAsync(payReq);
        Assert.True(replayRes.WasIdempotentReplay);
        Assert.Equal(payRes.LedgerEntryId, replayRes.LedgerEntryId);

        // Refund 3,000,000 -> offsetting ledger entry & SubscriptionStatus.Refunded, history preserved
        var refRes = await finSvc.RefundSubscriptionAsync(new RefundSubscriptionRequest(
            IdempotencyKey: "idem-ref-001",
            SubscriptionId: sub.Id,
            RefundAmountIrr: 3_000_000,
            RefundMethod: PaymentMethod.BankTransfer,
            Reason: "انصراف به علت سفر"));

        Assert.True(refRes.Succeeded);
        Assert.Equal(SubscriptionStatus.Refunded, refRes.NewSubscriptionStatus);
        Assert.True(refRes.OffsettingLedgerEntryId > 0);

        // Daily close reflects 6M POS + 4M Cash - 3M Refund = 7M net
        var close = await finSvc.GetDailyCloseReportAsync();
        Assert.Equal(10_000_000, close.GrossReceiptsIrr);
        Assert.Equal(3_000_000, close.TotalRefundsIrr);
        Assert.Equal(7_000_000, close.NetCashFlowIrr);
        Assert.Contains(close.SplitBreakdown, b => b.Method == PaymentMethod.CardPos && b.TotalIrr == 6_000_000);
        Assert.Contains(close.SplitBreakdown, b => b.Method == PaymentMethod.Cash && b.TotalIrr == 4_000_000);
    }

    [Fact]
    public async Task HardwareBridgeAndBiometrics_SignedTokenQueueSyncJobsAndLcd()
    {
        var factory = await CreateInitializedFactoryAsync($"BridgeTest_{Guid.NewGuid():N}");
        var lockerCtrl = new ResilientWifiLockerController(new HardwareRuntimeOptions());
        var svc = new HardwareBridgeAndBiometricsService(factory, lockerCtrl);

        // Signed HMAC-SHA256 device token validation
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payload = $"bridge-01:{ts}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("clubos-dev-bridge-token"));
        var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        Assert.True(svc.ValidateBridgeToken($"{payload}:{sig}"));
        Assert.False(svc.ValidateBridgeToken("bridge-01:12345:badsignature"));

        var devices = await svc.GetDevicesAsync();
        var deviceId = devices[0].Id;

        // Heartbeat
        var hb = await svc.RecordHeartbeatAsync(new BridgeHeartbeatRequest("bridge-01", deviceId, "1.0.0", 9, true));
        Assert.Equal("heartbeat", hb.EventType);

        // Member credentials + sync job lifecycle + LCD display
        int memberId;
        await using (var db = factory.CreateDbContext())
        {
            var m = new Member { MemberCode = "M-3001", FirstName = "سارا", LastName = "محمدی" };
            db.Members.Add(m);
            await db.SaveChangesAsync();
            memberId = m.Id;
        }

        var cred = await svc.AddMemberCredentialAsync(new CreateCredentialRequest(memberId, CredentialType.Rfid, "RFID-998877", "10042", deviceId));
        Assert.Equal("RFID-998877", cred.CredentialValue);
        Assert.Single(await svc.GetMemberCredentialsAsync(memberId));

        var job = await svc.EnqueueSyncJobAsync(new CreateDeviceSyncJobRequest(deviceId, DeviceSyncAction.Enroll, memberId));
        Assert.Equal(DeviceSyncStatus.Pending, job.Status);

        var doneJob = await svc.UpdateSyncJobStatusAsync(job.Id, DeviceSyncStatus.Success, "Enrolled");
        Assert.Equal(DeviceSyncStatus.Success, doneJob?.Status);

        var lcdCmd = await svc.SendLcdRemainingSessionsAsync(new LcdDisplayCommandRequest(deviceId, "سارا محمدی", 7, 15, MemberNumber: "M-3001", LockerLabel: "L-15"));
        Assert.Equal("lcd_display", lcdCmd.CommandType);
        Assert.Contains("M-3001", lcdCmd.PayloadJson);
        Assert.Contains("L-15", lcdCmd.PayloadJson);

        // Drain & Ack
        var pending = svc.DrainPendingCommandsForBridge(deviceId);
        Assert.True(pending.Count >= 2);
        var acked = await svc.AcknowledgeCommandAsync(lcdCmd.CommandId, true, "Displayed");
        Assert.Equal(BridgeCommandStatus.Acknowledged, acked?.Status);
    }

    [Fact]
    public async Task SmartLockers_BurstClickDebouncesWithin1500msAndOfflineFailsGracefully()
    {
        // Spin up a local loopback TCP listener that accepts & immediately replies OK
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var acceptTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            var buf = new byte[64];
            var n = await client.GetStream().ReadAsync(buf);
            if (n > 0)
            {
                await client.GetStream().WriteAsync(new byte[] { 0x01, 0x00 });
            }
        });

        var options = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            ConnectTimeoutMs = 1500,
            SendTimeoutMs = 1500,
            ReceiveTimeoutMs = 1500,
            DuplicateDebounceMs = 1500,
            MaxAttemptsOnFailure = 3,
            RetryBackoffMs = 150,
            PerBoardPacingDelayMs = 60,
            DefaultLockerBoardPort = port
        };
        var ctrl = new ResilientWifiLockerController(options);

        // 1. Burst click same locker within 1500ms -> 1st succeeds, 2nd is debounced (0 hardware attempts)
        var first = await ctrl.OpenLockerAsync(1, "127.0.0.1", 0);
        var second = await ctrl.OpenLockerAsync(1, "127.0.0.1", 0);

        Assert.True(first.Succeeded);
        Assert.Equal(1, first.AttemptsUsed);
        Assert.True(second.WasDebounced);
        Assert.Equal(0, second.AttemptsUsed);

        await acceptTask;

        // 2. Offline port fails gracefully without hanging
        var closedPort = port + 1;
        var sw = Stopwatch.StartNew();
        var offlineCtrl = new ResilientWifiLockerController(new HardwareRuntimeOptions
        {
            ConnectTimeoutMs = 400,
            SendTimeoutMs = 400,
            ReceiveTimeoutMs = 400,
            MaxAttemptsOnFailure = 2,
            RetryBackoffMs = 100,
            DefaultLockerBoardPort = closedPort
        });
        var failed = await offlineCtrl.OpenLockerAsync(2, "127.0.0.1", 1);
        sw.Stop();

        Assert.False(failed.Succeeded);
        Assert.True(sw.ElapsedMilliseconds < 2500, $"Offline controller took {sw.ElapsedMilliseconds}ms");
    }
}
