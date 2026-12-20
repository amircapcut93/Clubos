using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ClubOS.Application.DTOs;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Tests;

public sealed class Phase1FoundationTests
{
    [Fact]
    public void PersianDateHelper_ConvertsAndParsesLegacyDates()
    {
        Assert.True(PersianDateHelper.TryParsePersianDate("1405/09/25", out var gregorian));
        Assert.Equal("1405/09/25", PersianDateHelper.ToPersianDate(gregorian));

        Assert.True(PersianDateHelper.TryParsePersianDate("۱۴۰۵/۰۹/۲۵", out var gregorianPersianDigits));
        Assert.Equal(gregorian, gregorianPersianDigits);

        // Arabic Yeh/Kaf -> Persian normalization + Arabic legacy variant
        Assert.Equal("علی کریمی", PersianDateHelper.NormalizePersianText("  علي   كريمي  "));
        Assert.Equal("علي كريمي", PersianDateHelper.ToArabicLegacyVariant("علی کریمی"));

        // Tehran timezone (UTC+03:30) independent of OS timezone + 1-year insurance validity
        var sampleUtc = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
        var tehranTime = PersianDateHelper.ToTehranTime(sampleUtc);
        Assert.Equal(new DateTime(2026, 12, 16, 13, 30, 0), tehranTime);
        Assert.True(PersianDateHelper.IsInsuranceValid(true, PersianDateHelper.TehranToday.AddMonths(-6)));
        Assert.False(PersianDateHelper.IsInsuranceValid(true, PersianDateHelper.TehranToday.AddYears(-1).AddDays(-1)));
    }

    [Fact]
    public async Task WifiLockerController_BlocksNonLoopbackInIsolatedMode()
    {
        using var controller = new ResilientWifiLockerController(new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false
        });

        var result = await controller.OpenLockerAsync(15, "192.168.1.201", 14);

        Assert.False(result.Succeeded);
        Assert.Equal(0, result.AttemptsUsed);
        Assert.Contains("ایزوله", result.ErrorMessage);
    }

    [Fact]
    public async Task WifiLockerController_SendsExactFrameAndDebouncesConcurrentClicks()
    {
        var receivedFrames = new ConcurrentQueue<string>();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    using var client = await listener.AcceptTcpClientAsync(cts.Token);
                    using var stream = client.GetStream();
                    var buf = new byte[256];
                    var read = await stream.ReadAsync(buf, cts.Token);
                    receivedFrames.Enqueue(Encoding.ASCII.GetString(buf, 0, read));
                    await stream.WriteAsync(new byte[] { 0x01, 0x00 }, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        });

        using var controller = new ResilientWifiLockerController(new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            DefaultLockerBoardPort = port,
            ConnectTimeoutMs = 1500,
            ReceiveTimeoutMs = 1500,
            DuplicateDebounceMs = 1500,
            PerBoardPacingDelayMs = 60
        });

        var tasks = Enumerable.Range(0, 6)
            .Select(_ => controller.OpenLockerAsync(15, "127.0.0.1", 14, 30000))
            .ToArray();

        var results = await Task.WhenAll(tasks);
        cts.Cancel();
        listener.Stop();
        await serverTask;

        var succeeded = results.Where(r => r.Succeeded).ToList();
        var debounced = results.Where(r => !r.Succeeded && r.WasDebounced).ToList();
        Assert.Single(succeeded);
        Assert.Equal(5, debounced.Count);
        Assert.All(debounced, r => Assert.Equal("Debounced", r.CommandOutcome));
        Assert.Single(receivedFrames);
        Assert.True(receivedFrames.TryDequeue(out var frame));
        Assert.StartsWith("?port=14;status=0;time=30000;rnd=", frame);
        Assert.EndsWith(";\r", frame);
    }

    [Fact]
    public async Task WifiLockerController_SerializesPerIpWithPacing()
    {
        var activeCount = 0;
        var maxObservedConcurrency = 0;

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    using var client = await listener.AcceptTcpClientAsync(cts.Token);
                    var current = Interlocked.Increment(ref activeCount);
                    maxObservedConcurrency = Math.Max(maxObservedConcurrency, current);
                    await Task.Delay(25, cts.Token);
                    using var stream = client.GetStream();
                    var buf = new byte[128];
                    _ = await stream.ReadAsync(buf, cts.Token);
                    await stream.WriteAsync(new byte[] { 0x01, 0x00 }, cts.Token);
                    Interlocked.Decrement(ref activeCount);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        });

        using var controller = new ResilientWifiLockerController(new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            DefaultLockerBoardPort = port,
            PerBoardPacingDelayMs = 60
        });

        var calls = new[]
        {
            controller.OpenLockerAsync(1, "127.0.0.1", 0),
            controller.OpenLockerAsync(2, "127.0.0.1", 1),
            controller.OpenLockerAsync(3, "127.0.0.1", 2)
        };

        var results = await Task.WhenAll(calls);
        cts.Cancel();
        listener.Stop();
        await serverTask;

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal(1, maxObservedConcurrency);
    }

    [Fact]
    public async Task DatabaseInitializer_Seeds84LockersAcross6BoardsAndReceptionWorks()
    {
        var dbName = $"ClubOS_Test_{Guid.NewGuid():N}";
        var factory = new TestDbContextFactory(dbName);

        await DatabaseInitializer.EnsureInitializedAsync(factory);

        using var controller = new ResilientWifiLockerController();
        var undoService = new UndoService(factory);
        var reception = new ReceptionService(factory, controller, undoService);
        var brandService = new BrandSettingsService(factory, undoService);

        var summary = await reception.GetDashboardSummaryAsync();
        Assert.Equal(6, summary.TotalBoardsCount);
        Assert.Equal(84, summary.TotalEnabledLockersCount);

        var created = await reception.CreateMemberAsync(new CreateMemberRequest(
            "آرش", "رادمنش", "09120000000", null, "100200300", Gender.Male, "تست فاز ۱",
            new[]
            {
                new FingerprintEnrollmentInput(1, "شست راست", 501, new byte[498]),
                new FingerprintEnrollmentInput(2, "اشاره راست", 502, new byte[498]),
                new FingerprintEnrollmentInput(3, "اشاره چپ", 503, new byte[498])
            }));
        Assert.StartsWith("M-", created.MemberCode);
        Assert.Equal(3, created.Fingerprints.Count);

        // Verify ANY of the 3 distinct fingerprints resolves to the exact same member account
        var match1 = await reception.FindMemberByFingerprintIdAsync(501);
        var match2 = await reception.FindMemberByFingerprintIdAsync(502);
        var match3 = await reception.FindMemberByFingerprintIdAsync(503);
        Assert.Equal(created.Id, match1?.Id);
        Assert.Equal(created.Id, match2?.Id);
        Assert.Equal(created.Id, match3?.Id);

        var found = await reception.SearchMembersAsync("آرش");
        Assert.Single(found);

        var updatedBrand = await brandService.SaveBrandProfileAsync(new BrandProfileUpdateRequest(
            "باشگاه نمونه", "تست", "#00E5A0", "#38BDF8", true, "خوش آمدید", 30, 4, 120));
        Assert.Equal("باشگاه نمونه", updatedBrand.ClubName);

        // Check-in member to locker #5 -> verifies occupant + entry time + blocks disabling while occupied
        var att = await reception.CheckInMemberToLockerAsync(5, created.Id);
        Assert.Equal(5, att.LockerNumber);

        var tilesAfterCheckIn = await reception.GetAllLockerTilesAsync();
        var locker5 = tilesAfterCheckIn.Single(t => t.LockerNumber == 5);
        Assert.Equal(LockerState.Occupied, locker5.State);
        Assert.Equal("آرش رادمنش", locker5.AssignedMemberName);
        Assert.NotNull(locker5.EnteredAtUtc);
        Assert.Null(locker5.ExitedAtUtc);

        await Assert.ThrowsAsync<InvalidOperationException>(() => reception.SetLockerEnabledAsync(5, false));

        // Check-out locker #5 -> records exit time and frees locker, then allows disable/re-enable
        Assert.True(await reception.CheckOutLockerAsync(5));
        var tilesAfterCheckOut = await reception.GetAllLockerTilesAsync();
        var locker5AfterExit = tilesAfterCheckOut.Single(t => t.LockerNumber == 5);
        Assert.Equal(LockerState.Available, locker5AfterExit.State);
        Assert.NotNull(locker5AfterExit.EnteredAtUtc);
        Assert.NotNull(locker5AfterExit.ExitedAtUtc);

        Assert.True(await reception.SetLockerEnabledAsync(5, false));
        var locker5Disabled = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 5);
        Assert.False(locker5Disabled.IsEnabled);
        Assert.Equal(LockerState.Disabled, locker5Disabled.State);

        Assert.True(await reception.SetLockerEnabledAsync(5, true));
        var locker5ReEnabled = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 5);
        Assert.True(locker5ReEnabled.IsEnabled);
        Assert.Equal(LockerState.Available, locker5ReEnabled.State);

        // Reserved/dedicated locker assignment -> turns LockerState.Reserved (Yellow) & shows in Member File
        Assert.True(await reception.AssignReservedLockerAsync(created.Id, 12));
        var locker12 = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 12);
        Assert.Equal(LockerState.Reserved, locker12.State);
        Assert.Equal(created.Id, locker12.ReservedForMemberId);
        Assert.Equal("آرش رادمنش", locker12.ReservedForMemberName);

        var memberFileWithLocker = await reception.GetMemberFileAsync(created.Id);
        Assert.Equal(12, memberFileWithLocker?.ReservedLockerNumber);

        // Check-in owner -> Occupied (Red); check-out -> returns to Reserved (Yellow)!
        await reception.CheckInMemberToLockerAsync(12, created.Id);
        var locker12Occupied = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 12);
        Assert.Equal(LockerState.Occupied, locker12Occupied.State);

        await reception.CheckOutLockerAsync(12);
        var locker12BackToReserved = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 12);
        Assert.Equal(LockerState.Reserved, locker12BackToReserved.State);

        Assert.True(await reception.ClearReservedLockerAsync(created.Id));
        var locker12Free = (await reception.GetAllLockerTilesAsync()).Single(t => t.LockerNumber == 12);
        Assert.Equal(LockerState.Available, locker12Free.State);

        var plans = await reception.GetMembershipPlansAsync();
        Assert.Equal(2, plans.Count);
        Assert.Contains(plans, p => p.Title == "بدنسازی هر روز" && p.TotalSessions == 26 && p.PriceIrr == 25_000_000);
        Assert.Contains(plans, p => p.Title.StartsWith("بدنسازی ۳ روز") && p.TotalSessions == 12 && p.PriceIrr == 20_000_000);

        // Q07: grace extension must be rejected when the member has no prior subscription
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reception.GrantGraceExtensionAsync(new GrantGraceExtensionRequest(created.Id, 2, 1, "بدون اشتراک قبلی")));

        // Seed an initial paid prior subscription so grace extension applies to an existing subscription
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
            created.Id, plans[0].Id, plans[0].PriceIrr, 0, PaymentMethod.CardPos, 0, "اشتراک اولیه"));

        // Grace extension (+2 days, capped to 1 emergency session under Q07) -> persisted in member file -> settled on renewal
        var grace = await reception.GrantGraceExtensionAsync(new GrantGraceExtensionRequest(created.Id, 2, 2, "پرداخت پس‌فردا"));
        Assert.Equal(2, grace.DaysAdded);
        Assert.Equal(1, grace.SessionsAdded);
        Assert.False(grace.IsSettled);

        var fileAfterGrace = await reception.GetMemberFileAsync(created.Id);
        Assert.NotNull(fileAfterGrace);
        Assert.True(fileAfterGrace!.HasActiveGraceExtension);
        Assert.Equal(2, fileAfterGrace.TotalGraceDaysTaken);
        Assert.Equal(1, fileAfterGrace.UnsettledGraceCount);
        Assert.Single(fileAfterGrace.GraceExtensions);

        // Assign with insurance (+210,000 Toman = 2,100,000 IRR) and partial payment -> verify debt & insurance update
        Assert.True(await reception.UpdateMemberInsuranceAsync(created.Id, true, DateTime.Today));
        const long insuranceFeeIrr = 2_100_000;
        var partialPaid = plans[0].PriceIrr + insuranceFeeIrr - 2_000_000;
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
            created.Id, plans[0].Id, partialPaid, 0, PaymentMethod.CardPos, insuranceFeeIrr, "بیمه ورزشی"));

        var fileWithDebt = await reception.GetMemberFileAsync(created.Id);
        Assert.NotNull(fileWithDebt);
        Assert.True(fileWithDebt!.HasInsurance);
        Assert.NotNull(fileWithDebt.InsuranceStartDate);
        Assert.Equal(0, fileWithDebt.UnsettledGraceCount);
        Assert.Equal(2, fileWithDebt.TotalGraceDaysTaken);
        Assert.True(fileWithDebt.GraceExtensions[0].IsSettled);
        Assert.Equal(2_000_000, fileWithDebt.TotalDebtIrr);

        var partialSettle = await reception.SettleMemberDebtAsync(new SettleDebtRequest(created.Id, 500_000, PaymentMethod.Cash, "قسط اول"));
        Assert.True(partialSettle.Succeeded);
        Assert.Equal(500_000, partialSettle.AppliedAmountIrr);
        Assert.Equal(1_500_000, partialSettle.RemainingDebtIrr);

        var fullSettle = await reception.SettleMemberDebtAsync(new SettleDebtRequest(created.Id, 1_500_000, PaymentMethod.CardPos, "تسویه نهایی"));
        Assert.True(fullSettle.Succeeded);
        Assert.Equal(0, fullSettle.RemainingDebtIrr);

        // Arabic Yeh/Kaf search test: create with Arabic variants, find with Persian query & vice versa
        var arabicMember = await reception.CreateMemberAsync(new CreateMemberRequest("علي", "كريمي", "۰۹۱۲۱۱۱۲۲۳۳", null, null, Gender.Male, null));
        Assert.Equal("علی کریمی", arabicMember.FullName);
        Assert.Single(await reception.SearchMembersAsync("علی کریمی"));
        Assert.Single(await reception.SearchMembersAsync("علي كريمي"));

        // Discount toggle test: member pays less with Discount ON -> remaining becomes DiscountIrr and Debt = 0
        await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
            arabicMember.Id, plans[1].Id, plans[1].PriceIrr - 3_000_000, 3_000_000, PaymentMethod.CardPos));
        var arabicFile = await reception.GetMemberFileAsync(arabicMember.Id);
        Assert.NotNull(arabicFile);
        Assert.Equal(0, arabicFile!.TotalDebtIrr);
        Assert.Equal(3_000_000, arabicFile.TotalDiscountIrr);

        // Comprehensive ReportsService real data + CSV export verification
        var reportsService = new ReportsService(factory);
        var report = await reportsService.GetComprehensiveReportAsync(ReportPeriod.Last30Days, allowSampleFallback: false);
        Assert.False(report.IsSampleData);
        Assert.Equal((plans[0].PriceIrr * 2) + insuranceFeeIrr + (plans[1].PriceIrr - 3_000_000), report.TotalRevenueIrr);
        Assert.Equal(3_000_000, report.TotalDiscountIrr);
        Assert.Equal(1, report.ActiveInsuranceCount);
        Assert.NotNull(report.SportPlanSlices);
        Assert.NotNull(report.InsuranceStatusSlices);
        Assert.Equal(2, report.TotalAttendances);

        var tempDir = Path.Combine(Path.GetTempPath(), $"clubos_export_{Guid.NewGuid():N}");
        try
        {
            var csvPath = await reportsService.ExportSummaryCsvAsync(report, tempDir);
            Assert.True(File.Exists(csvPath));
            var content = await File.ReadAllTextAsync(csvPath);
            Assert.Contains("درآمد کل", content);

            // Individual member graphical report + per-member CSV export
            var memberReport = await reportsService.GetMemberGraphicalReportAsync(created.Id);
            Assert.NotNull(memberReport);
            Assert.Equal("آرش رادمنش", memberReport!.FullName);
            Assert.Equal(2, memberReport.TotalAttendances);
            Assert.Equal(3, memberReport.FingerprintsCount);
            Assert.Equal(6, memberReport.MonthlyAttendances.Count);
            Assert.Equal(7, memberReport.WeekdayPattern.Count);

            var memberCsv = await reportsService.ExportMemberReportCsvAsync(memberReport, tempDir);
            Assert.True(File.Exists(memberCsv));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task IsolatedSqlServer_SafetyGuardAndRealDatabaseInitializationWork()
    {
        const string connStr = "Server=127.0.0.1,49733;Database=ClubOS_Dev;Trusted_Connection=True;TrustServerCertificate=True;";
        var safety = new DatabaseSafetyOptions
        {
            AllowProductionInstance = false,
            ExpectedIsolatedInstance = "BORNA_TEST"
        };

        await DatabaseSafetyGuard.VerifyTargetInstanceAsync(connStr, safety);

        var options = new DbContextOptionsBuilder<ClubOsDbContext>()
            .UseSqlServer(connStr)
            .Options;

        var factory = new SimpleSqlDbContextFactory(options);
        await DatabaseInitializer.EnsureInitializedAsync(factory);

        await using var db = factory.CreateDbContext();
        Assert.Equal(6, await db.LockerBoards.CountAsync());
        Assert.Equal(84, await db.Lockers.CountAsync());
        Assert.Equal(2, await db.HardwareDevices.CountAsync());
        var brand = await db.BrandProfiles.FirstOrDefaultAsync();
        Assert.NotNull(brand);
        Assert.Equal("ALPHA FITNESS GYM", brand!.ClubName);
        Assert.Equal("branding/alpha-logo.svg", brand.LogoFilePath);

        // Real live verified SQL backup on isolated BORNA_TEST (CHECKSUM + RESTORE VERIFYONLY + SHA-256 + Mirror copy)
        var backupService = new SqlBackupService(connStr, factory, safety);
        var backupResult = await backupService.CreateVerifiedBackupAsync(
            @"C:\Users\alpha\OpenBot\Shared\ClubOS\backups",
            @"C:\Users\alpha\OpenBot\Shared\ClubOS\backups-mirror",
            retentionCount: 5);

        Assert.True(backupResult.Succeeded, backupResult.ErrorMessage);
        Assert.True(backupResult.RestoreVerifyOnlyPassed);
        Assert.False(string.IsNullOrWhiteSpace(backupResult.Sha256Hash));
        Assert.True(File.Exists(backupResult.BackupFilePath));
        Assert.True(File.Exists(backupResult.SecondaryCopyPath));
    }

    private sealed class TestDbContextFactory(string dbName) : IDbContextFactory<ClubOsDbContext>
    {
        public ClubOsDbContext CreateDbContext()
        {
            var opts = new DbContextOptionsBuilder<ClubOsDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
            return new ClubOsDbContext(opts);
        }
    }

    private sealed class SimpleSqlDbContextFactory(DbContextOptions<ClubOsDbContext> options) : IDbContextFactory<ClubOsDbContext>
    {
        public ClubOsDbContext CreateDbContext() => new(options);
    }
}
