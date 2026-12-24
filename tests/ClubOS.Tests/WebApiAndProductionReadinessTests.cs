using ClubOS.Application.DTOs;
using ClubOS.Core.Enums;
using ClubOS.Core.Services;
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
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);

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
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);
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
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);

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
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);

        var m1 = await reception.CreateMemberAsync(new CreateMemberRequest("امیر", "احمدی", "09121111111", null, null, Gender.Male, null));
        var m2 = await reception.CreateMemberAsync(new CreateMemberRequest("رضا", "صادقی", "09122222222", null, null, Gender.Male, null));

        var fp1 = await reception.EnrollMemberFingerprintAsync(m1.Id, new FingerprintEnrollmentInput(1, "شست راست", 1201, null));
        Assert.Equal(1201, fp1.TerminalFingerprintId);
        Assert.False(fp1.HasTemplate); // بدون قالب واقعی، قالب ساختگی ذخیره نمی‌شود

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

    [Fact]
    public async Task LongOccupiedLockers_IdentifiesAndClosesSafelyWithoutTouchingRecentOrSessions()
    {
        var dbName = $"ClubOS_LongOcc_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);

        var plan = (await reception.GetMembershipPlansAsync()).First(p => p.Title.Contains("هر روز"));
        var m1 = await reception.CreateMemberAsync(new CreateMemberRequest("فرهاد", "کریمی", "09123000001", null, null, Gender.Male, null));
        var m2 = await reception.CreateMemberAsync(new CreateMemberRequest("پدرام", "موسوی", "09123000002", null, null, Gender.Male, null));
        var m3 = await reception.CreateMemberAsync(new CreateMemberRequest("نیما", "رحیمی", "09123000003", null, null, Gender.Male, null));

        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(m1.Id, plan.Id, plan.PriceIrr, 0, PaymentMethod.CardPos));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(m2.Id, plan.Id, plan.PriceIrr, 0, PaymentMethod.CardPos));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(m3.Id, plan.Id, plan.PriceIrr, 0, PaymentMethod.CardPos));

        await reception.CheckInMemberToLockerAsync(1, m1.Id);
        await reception.CheckInMemberToLockerAsync(2, m2.Id);
        await reception.CheckInMemberToLockerAsync(3, m3.Id);

        // Age assignments in isolated in-memory DB: locker 1 = 14h, locker 2 = 9h, locker 3 = 2h.
        await using (var db = factory.CreateDbContext())
        {
            var assignments = await db.LockerAssignments.Include(a => a.Locker).ToListAsync();
            foreach (var a in assignments)
            {
                var offset = a.Locker!.LockerNumber switch
                {
                    1 => -14,
                    2 => -9,
                    _ => -2
                };
                a.AssignedAtUtc = DateTime.UtcNow.AddHours(offset);
            }
            await db.SaveChangesAsync();
        }

        var beforeFile = await reception.GetMemberFileAsync(m1.Id);
        var beforeRemaining = beforeFile!.Subscriptions[0].RemainingSessions;

        // List with 8-hour threshold -> only [1, 2], ordered by longest duration first.
        var stale = await reception.GetLongOccupiedLockersAsync(8);
        Assert.Equal(new[] { 1, 2 }, stale.Select(x => x.LockerNumber).ToArray());
        Assert.True(stale[0].HoursOccupied >= stale[1].HoursOccupied);

        // Targeted close with mixed valid, recent, and unoccupied numbers.
        var targeted = await reception.CloseLongOccupiedLockersAsync([1, 3, 99], thresholdHours: 8, reason: "UnitTestRelease");
        Assert.Equal(new[] { 1 }, targeted.ClosedLockerNumbers);
        Assert.Equal(2, targeted.Failed.Count);
        Assert.Contains(targeted.Failed, f => f.LockerNumber == 3 && f.Reason.Contains("آستانه"));
        Assert.Contains(targeted.Failed, f => f.LockerNumber == 99 && f.Reason.Contains("اشغال نیست"));

        // Verify member 1 sessions were NOT modified and attendance exit was recorded.
        var afterFile = await reception.GetMemberFileAsync(m1.Id);
        Assert.Equal(beforeRemaining, afterFile!.Subscriptions[0].RemainingSessions);

        await using (var db = factory.CreateDbContext())
        {
            var a1 = await db.LockerAssignments.Include(a => a.Locker).SingleAsync(a => a.Locker!.LockerNumber == 1);
            Assert.False(a1.IsActive);
            Assert.Equal("UnitTestRelease", a1.ReleaseReason);
            Assert.NotNull(a1.ReleasedAtUtc);
            var att1 = await db.AttendanceRecords.SingleAsync(a => a.Id == a1.AttendanceId);
            Assert.NotNull(att1.ExitedAtUtc);
            Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == "LongOccupiedBulkRelease"));
        }

        // Bulk close remaining >= 8h -> closes locker 2 only, leaves recent locker 3 occupied.
        var bulk = await reception.CloseLongOccupiedLockersAsync(null, thresholdHours: 8);
        Assert.Equal(new[] { 2 }, bulk.ClosedLockerNumbers);

        var tiles = await reception.GetAllLockerTilesAsync();
        Assert.Equal(84, tiles.Count);
        Assert.Equal(LockerState.Available, tiles.Single(t => t.LockerNumber == 1).State);
        Assert.Equal(LockerState.Available, tiles.Single(t => t.LockerNumber == 2).State);
        Assert.Equal(LockerState.Occupied, tiles.Single(t => t.LockerNumber == 3).State);
    }

    [Fact]
    public async Task BuzzerPatternService_ReturnsDistinctPatternsAndResolvesAllStates()
    {
        var buzzer = new BuzzerPatternService();
        var patterns = buzzer.GetPatterns();
        Assert.Equal(7, patterns.Count);

        // Every pattern must have a unique tone signature (freq/duration/gap sequence).
        var signatures = patterns
            .Select(p => string.Join("|", p.Segments.Select(s => $"{s.FrequencyHz}:{s.DurationMs}:{s.PauseAfterMs}")))
            .ToHashSet();
        Assert.Equal(patterns.Count, signatures.Count);

        Assert.Equal(BuzzerPattern.SuccessEntry, buzzer.ResolveForEntry(0, false, 20, 10));
        Assert.Equal(BuzzerPattern.WarningDebtOrExpiry, buzzer.ResolveForEntry(500_000, false, 20, 10));
        Assert.Equal(BuzzerPattern.WarningDebtOrExpiry, buzzer.ResolveForEntry(0, true, 20, 10));
        Assert.Equal(BuzzerPattern.WarningDebtOrExpiry, buzzer.ResolveForEntry(0, false, 2, 10));
        Assert.Equal(BuzzerPattern.WarningDebtOrExpiry, buzzer.ResolveForEntry(0, false, 20, 2));

        var dbName = $"ClubOS_Buzzer_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService, buzzer);
        var plan = (await reception.GetMembershipPlansAsync()).First(p => p.Title.Contains("هر روز"));

        // Unknown scan -> ErrorDenied
        var unknown = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 99999, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.ErrorDenied, unknown.Decision.BuzzerPattern);

        // Healthy member -> SuccessEntry -> cooldown -> locker reopen (.102) -> exit after cooldown
        var okMember = await reception.CreateMemberAsync(new CreateMemberRequest(
            "بهنام", "راد", "09124000001", null, null, Gender.Male, null,
            [new FingerprintEnrollmentInput(1, "شست راست", 701, new byte[498])]));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(okMember.Id, plan.Id, plan.PriceIrr, 0, PaymentMethod.CardPos));

        var entry = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 701, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.SuccessEntry, entry.Decision.BuzzerPattern);

        var dup = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 701, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.DoubleScanCooldown, dup.Decision.BuzzerPattern);

        var reopen = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال کمد (.102)", 43102, null, 701, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.LockerReopen, reopen.Decision.BuzzerPattern);

        await using (var db = factory.CreateDbContext())
        {
            var a = await db.LockerAssignments.SingleAsync(x => x.MemberId == okMember.Id && x.IsActive);
            a.AssignedAtUtc = DateTime.UtcNow.AddMinutes(-30);
            await db.SaveChangesAsync();
        }

        var exit = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 701, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.SuccessExit, exit.Decision.BuzzerPattern);

        // Debt member -> WarningDebtOrExpiry
        var debtMember = await reception.CreateMemberAsync(new CreateMemberRequest(
            "سینا", "شریفی", "09124000002", null, null, Gender.Male, null,
            [new FingerprintEnrollmentInput(1, "شست راست", 702, new byte[498])]));
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(debtMember.Id, plan.Id, plan.PriceIrr - 1_000_000, 0, PaymentMethod.CardPos));

        var debtEntry = await reception.ProcessAccessScanAsync(
            new ClubOS.Core.Interfaces.AccessScanEvent("ترمینال ورودی (.101)", 43101, null, 702, DateTime.UtcNow));
        Assert.Equal(BuzzerPattern.WarningDebtOrExpiry, debtEntry.Decision.BuzzerPattern);
    }

    [Fact]
    public async Task BornaLiveReadOnlyProbe_EnforcesReadOnly_RequiresConfirm_AndStripsCredentials()
    {
        const string raw = "Server=127.0.0.1,59997;Database=club;User ID=secretUser;Password=SuperSecretPassword!;Connect Timeout=60;";
        var sanitized = BornaLiveReadOnlyProbe.SanitizeTargetLabel(raw);
        Assert.Equal("127.0.0.1,59997 / club", sanitized);
        Assert.DoesNotContain("secretUser", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SuperSecretPassword", sanitized, StringComparison.OrdinalIgnoreCase);

        var safeConnStr = BornaLiveReadOnlyProbe.BuildReadOnlyConnectionString(raw);
        var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(safeConnStr);
        Assert.Equal(Microsoft.Data.SqlClient.ApplicationIntent.ReadOnly, builder.ApplicationIntent);
        Assert.Equal(5, builder.ConnectTimeout);
        Assert.False(builder.Pooling);
        Assert.Equal("ClubOS_LiveReadOnlyProbe", builder.ApplicationName);

        var probe = new BornaLiveReadOnlyProbe(raw);

        // Without explicit confirmation, probe must block immediately without touching SQL.
        var blocked = await probe.ProbeAsync(confirmLiveTest: false);
        Assert.False(blocked.Ok);
        Assert.True(blocked.BlockedByGuard);
        Assert.True(blocked.ReadOnlyEnforced);
        Assert.Null(probe.LastResult);

        // With explicit confirmation against an unreachable loopback port, fails gracefully with read-only enforced.
        var unreachable = await probe.ProbeAsync(confirmLiveTest: true);
        Assert.False(unreachable.Ok);
        Assert.False(unreachable.BlockedByGuard);
        Assert.True(unreachable.ReadOnlyEnforced);
        Assert.Equal("127.0.0.1,59997 / club", unreachable.TargetLabel);
        Assert.NotNull(probe.LastResult);

        probe.ClearLastResult();
        Assert.Null(probe.LastResult);
    }

    [Fact]
    public async Task OpenLockerByNumberAsync_BlocksDisabledByDefault_AllowsManualOverrideAndAudits()
    {
        var dbName = $"ClubOS_DisabledOpen_{Guid.NewGuid():N}";
        var factory = new InMemoryFactory(dbName);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        var fakeController = new RecordingLockerController();
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, fakeController, undoService);

        // Disable locker #12
        await reception.SetLockerEnabledAsync(12, false);

        // 1) Automatic / default call must stay blocked
        var blocked = await reception.OpenLockerByNumberAsync(12);
        Assert.False(blocked.Succeeded);
        Assert.Equal(0, fakeController.OpenCalls);

        // 2) Manual override must succeed and log OpenDisabledOverride audit entry
        var opened = await reception.OpenLockerByNumberAsync(12, allowDisabledOverride: true);
        Assert.True(opened.Succeeded);
        Assert.Equal(1, fakeController.OpenCalls);
        Assert.Equal(12, fakeController.LastLockerNumber);

        await using var db = factory.CreateDbContext();
        var audit = await db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(a => a.Category == "Locker");
        Assert.Equal("OpenDisabledOverride", audit.Action);
        Assert.Contains("کمد 12", audit.Details);
    }

    private sealed class RecordingLockerController : ClubOS.Core.Interfaces.ILockerController
    {
        public int OpenCalls { get; private set; }
        public int LastLockerNumber { get; private set; }

        public Task<ClubOS.Core.Interfaces.LockerCommandResult> OpenLockerAsync(
            int lockerNumber,
            string boardIp,
            int boardPortZeroBased,
            int openDurationMs = 30000,
            CancellationToken cancellationToken = default)
        {
            OpenCalls++;
            LastLockerNumber = lockerNumber;
            return Task.FromResult(new ClubOS.Core.Interfaces.LockerCommandResult(
                true, lockerNumber, boardIp, boardPortZeroBased, 1, 5, false, null, "Opened"));
        }

        public Task<ClubOS.Core.Interfaces.BoardHealthSnapshot> CheckBoardHealthAsync(
            string boardIp,
            int tcpPort = 80,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new ClubOS.Core.Interfaces.BoardHealthSnapshot(boardIp, true, 1, 0, 0, DateTime.UtcNow));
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
