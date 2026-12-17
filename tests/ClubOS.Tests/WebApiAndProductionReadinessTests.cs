using ClubOS.Application.DTOs;
using ClubOS.Core.Enums;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Infrastructure.Services;
using ClubOS.Migration.Services;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Tests;

public sealed class ProductionReadinessTests
{
    [Fact]
    public async Task SearchMembers_PopulatesRealGenderPlanPaidAndFingerprints()
    {
        var dbName = $"ClubOS_Readiness_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var reception = new ReceptionService(factory, controller);

        var female = await reception.CreateMemberAsync(new CreateMemberRequest(
            "مهسا", "اکبری", "09129998877", null, null, Gender.Female, null,
            new[]
            {
                new FingerprintEnrollmentInput(1, "شست راست", 801, new byte[498]),
                new FingerprintEnrollmentInput(2, "اشاره راست", 802, new byte[498]),
                new FingerprintEnrollmentInput(3, "اشاره چپ", 803, new byte[498])
            },
            HasInsurance: true,
            InsuranceStartDate: DateTime.Today));

        var plans = await reception.GetMembershipPlansAsync();
        var dailyPlan = plans.First(p => p.Title.Contains("هر روز"));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
            female.Id, dailyPlan.Id, 27_100_000, 0, PaymentMethod.CardPos, 2_100_000, "بیمه ورزشی"));

        var results = await reception.SearchMembersAsync("مهسا");
        var item = Assert.Single(results);
        Assert.Equal(Gender.Female, item.Gender);
        Assert.Equal("بدنسازی هر روز", item.ActivePlanTitle);
        Assert.Equal(26, item.TotalSessions);
        Assert.Equal(27_100_000, item.TotalPaidIrr);
        Assert.Equal(3, item.FingerprintsCount);
        Assert.True(item.HasInsurance);
    }

    [Fact]
    public async Task ReportsService_EmptyStateAndRealState_NoSampleFallbackLeak()
    {
        var dbName = $"ClubOS_Reports_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        var reports = new ReportsService(factory);
        var empty = await reports.GetComprehensiveReportAsync(ReportPeriod.Last30Days, allowSampleFallback: false);
        Assert.False(empty.IsSampleData);
        Assert.Equal(0, empty.TotalRevenueIrr);
        Assert.Equal(0, empty.TotalAttendances);
        Assert.Equal(0, empty.ActiveMembersCount);

        using var controller = new ResilientWifiLockerController();
        var reception = new ReceptionService(factory, controller);
        var m = await reception.CreateMemberAsync(new CreateMemberRequest("سارا", "نادری", "09121234567", null, null, Gender.Female, null));
        var plan = (await reception.GetMembershipPlansAsync()).First(p => p.Title.Contains("۳ روز"));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(m.Id, plan.Id, 15_000_000, 5_000_000, PaymentMethod.CardPos));
        await reception.CheckInMemberToLockerAsync(4, m.Id);

        var populated = await reports.GetComprehensiveReportAsync(ReportPeriod.Last30Days, allowSampleFallback: false);
        Assert.Equal(15_000_000, populated.TotalRevenueIrr);
        Assert.Equal(5_000_000, populated.TotalDiscountIrr);
        Assert.Equal(1, populated.TotalAttendances);
        Assert.Equal(1, populated.ActiveMembersCount);
    }

    [Fact]
    public async Task InMemoryDemoBackupService_CreatesVerifiedSnapshotWithSha256AndMirror()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"clubos_demo_bkp_{Guid.NewGuid():N}");
        var primary = Path.Combine(tempRoot, "primary");
        var mirror = Path.Combine(tempRoot, "mirror");
        try
        {
            var svc = new InMemoryDemoBackupService();
            var res = await svc.CreateVerifiedBackupAsync(primary, mirror);
            Assert.True(res.Succeeded);
            Assert.True(res.ChecksumVerified);
            Assert.True(res.RestoreVerifyOnlyPassed);
            Assert.False(string.IsNullOrWhiteSpace(res.Sha256Hash));
            Assert.True(File.Exists(res.BackupFilePath));
            Assert.True(File.Exists(res.SecondaryCopyPath));

            var listed = await svc.ListBackupsAsync(primary);
            Assert.Single(listed);
            Assert.Equal(res.Sha256Hash![..12], listed[0].Sha256Short);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task DatabaseSafetyGuard_BlocksWrongInstanceAndUnreachableServer()
    {
        var options = new DatabaseSafetyOptions
        {
            AllowProductionInstance = false,
            ExpectedIsolatedInstance = "BORNA_TEST"
        };

        await Assert.ThrowsAnyAsync<Exception>(() =>
            DatabaseSafetyGuard.VerifyTargetInstanceAsync(
                "Server=127.0.0.1,59999;Database=club;Trusted_Connection=True;Connect Timeout=1;",
                options));
    }

    [Fact]
    public async Task HardwareListener_And_MigrationGuard_EnforceSafetyInvariants()
    {
        var hwOpts = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            AccessTerminal101Port = 0,
            AccessTerminal102Port = 0
        };
        var diag = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(hwOpts);
        Assert.False(diag.AllowNonLoopbackHardware);

        using var listener = new ResilientAccessTerminalListener(hwOpts);
        var sent = await listener.TriggerGateRelayAsync("192.168.1.101", 1, 5);
        Assert.False(sent);

        var migrator = new LegacyBakMigrationService("Server=127.0.0.1,49733;Database=master;Trusted_Connection=True;TrustServerCertificate=True;");
        var blocked = await migrator.ImportFromStagingDatabaseAsync("club", dryRun: true);
        Assert.False(blocked.Succeeded);
        Assert.Contains("club", blocked.ErrorMessage);
    }

    [Fact]
    public async Task ProcessAccessScanAsync_EntryAndLockerTerminal_EnforceCooldownAndSessionRules()
    {
        var dbName = $"ClubOS_AccessScan_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var reception = new ReceptionService(factory, controller);

        var member = await reception.CreateMemberAsync(new CreateMemberRequest(
            "کیانوش", "بهرامی", "09120001122", null, "CARD-9001", Gender.Male, null,
            [new FingerprintEnrollmentInput(1, "شست راست", 670, new byte[498])]));

        var plan = (await reception.GetMembershipPlansAsync()).First(p => p.Title.Contains("هر روز"));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(member.Id, plan.Id, 25_000_000, 0, PaymentMethod.CardPos));

        // 1. Entry on .101 assigns locker and deducts 1 session (26 -> 25).
        var entry = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 670, DateTime.UtcNow));
        Assert.True(entry.Decision.Allowed);
        Assert.True(entry.Decision.LockerNumber > 0);
        Assert.Equal(25, entry.RemainingSessions);

        // 2. Duplicate scan within cooldown re-opens same locker without double deduction or checkout.
        var dup = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 670, DateTime.UtcNow));
        Assert.True(dup.Decision.Allowed);
        Assert.Equal(entry.Decision.LockerNumber, dup.Decision.LockerNumber);
        Assert.Equal(25, dup.RemainingSessions);

        // 3. Scan on .102 (locker-only terminal) re-opens active locker by card without deducting session.
        var lockerScan = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال کمد (.102)", 43102, "CARD-9001", null, DateTime.UtcNow));
        Assert.True(lockerScan.Decision.Allowed);
        Assert.Equal(entry.Decision.LockerNumber, lockerScan.Decision.LockerNumber);
        Assert.Equal(25, lockerScan.RemainingSessions);
    }

    [Fact]
    public async Task TerminalListener_LoopbackSelfTest_AndProbeGuard_WorkSafely()
    {
        var hwOpts = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            AccessTerminal101Port = 43901,
            AccessTerminal102Port = 43902,
            EnableBackgroundTerminalListeners = true
        };

        using var listener = new ResilientAccessTerminalListener(hwOpts);
        await listener.StartListeningAsync();
        Assert.True(listener.IsListening);

        var selfTest = await listener.RunLoopbackSelfTestAsync(43901);
        Assert.True(selfTest.Ok);

        var blockedProbe = await NetworkDiagnosticsHelper.ProbeDeviceAsync("برد ۱", "192.168.1.201", 80, hwOpts);
        Assert.True(blockedProbe.BlockedByLoopbackGuard);
        Assert.False(blockedProbe.TcpPortOpen);

        var (fp, card) = ResilientAccessTerminalListener.ParseTerminalPayload("fp=670");
        Assert.Equal(670, fp);
        Assert.Null(card);

        var (fp2, card2) = ResilientAccessTerminalListener.ParseTerminalPayload("card=009911");
        Assert.Null(fp2);
        Assert.Equal("009911", card2);
    }

    [Fact]
    public async Task EnrollMemberFingerprintAsync_Supports3Slots_EnforcesUniqueness_AndPromotesPrimary()
    {
        var dbName = $"ClubOS_FpEnroll_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var reception = new ReceptionService(factory, controller);

        var m1 = await reception.CreateMemberAsync(new CreateMemberRequest("امیر", "احمدی", "09121111111", null, null, Gender.Male, null));
        var m2 = await reception.CreateMemberAsync(new CreateMemberRequest("رضا", "صادقی", "09122222222", null, null, Gender.Male, null));

        var fp1 = await reception.EnrollMemberFingerprintAsync(m1.Id, new FingerprintEnrollmentInput(1, "شست راست", 1201, null));
        Assert.Equal(1201, fp1.TerminalFingerprintId);
        Assert.True(fp1.HasTemplate);

        var fp2 = await reception.EnrollMemberFingerprintAsync(m1.Id, new FingerprintEnrollmentInput(2, "اشاره راست", null, null));
        Assert.True(fp2.TerminalFingerprintId > 1201);

        // Duplicate terminal ID on a different member must be rejected clearly.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reception.EnrollMemberFingerprintAsync(m2.Id, new FingerprintEnrollmentInput(1, "شست راست", 1201, null)));

        // Lookup by enrolled finger resolves to m1 cleanly.
        var found = await reception.FindMemberByFingerprintIdAsync(fp2.TerminalFingerprintId!.Value);
        Assert.NotNull(found);
        Assert.Equal(m1.Id, found!.Id);

        // Removing slot 1 leaves slot 2 active.
        Assert.True(await reception.RemoveMemberFingerprintAsync(m1.Id, 1));
        var remaining = await reception.GetMemberFingerprintsAsync(m1.Id);
        Assert.Single(remaining);
        Assert.Equal(2, remaining[0].SlotIndex);
    }

    [Fact]
    public async Task NetworkDiagnostics_DetectsNicsCleanly_AndNeverTouchesHardwareWhenGuarded()
    {
        var opts = new HardwareRuntimeOptions { AllowNonLoopbackTargets = false, LocalBindIp = null };
        var report = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(opts);
        Assert.False(report.AllowNonLoopbackHardware);
        Assert.NotNull(report.ActiveNics);

        // Even if multiple 192.168.1.* adapters exist, ProbeDeviceAsync strictly blocks 192.168.1.* when guarded.
        foreach (var ip in new[] { "192.168.1.101", "192.168.1.102", "192.168.1.201" })
        {
            var probe = await NetworkDiagnosticsHelper.ProbeDeviceAsync("TestDevice", ip, 80, opts);
            Assert.True(probe.BlockedByLoopbackGuard);
            Assert.False(probe.PingSucceeded);
            Assert.False(probe.TcpPortOpen);
        }
    }

    private sealed class InMemoryFactory(string dbName) : IDbContextFactory<ClubOsDbContext>
    {
        public ClubOsDbContext CreateDbContext()
        {
            var opts = new DbContextOptionsBuilder<ClubOsDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
            return new ClubOsDbContext(opts);
        }
    }
}
