using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Tests;

public sealed class BornaRealtimeSyncTests
{
    private const string IsolatedMasterConn =
        "Server=127.0.0.1,49733;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;Application Name=ClubOS_SyncTests;";

    [Fact]
    public void BuildReadOnlyConnectionString_EnforcesReadOnlyAndSafeTimeouts()
    {
        const string raw = "Server=127.0.0.1,59997;Database=club;User ID=secretUser;Password=SuperSecret!;Connect Timeout=60;";
        var safe = BornaRealtimeSyncEngine.BuildReadOnlyConnectionString(raw);
        var b = new SqlConnectionStringBuilder(safe);

        Assert.Equal(ApplicationIntent.ReadOnly, b.ApplicationIntent);
        Assert.Equal(5, b.ConnectTimeout);
        Assert.False(b.Pooling);
        Assert.True(b.TrustServerCertificate);
        Assert.Equal("ClubOS_BornaRealtimeSync", b.ApplicationName);
    }

    [Fact]
    public void IsLikelyProductionBornaSource_AndBackoff_WorkCorrectly()
    {
        Assert.True(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource("Server=.\\SQLEXPRESS2022;Database=club;Trusted_Connection=True;"));
        Assert.True(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource("Server=127.0.0.1,1433;Database=club;Trusted_Connection=True;"));
        Assert.True(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource("Server=.\\SQLEXPRESS2022;Database=other;Trusted_Connection=True;"));
        Assert.False(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource("Server=127.0.0.1,49733;Database=club_compat160;Trusted_Connection=True;"));
        Assert.False(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource("Server=127.0.0.1,49733;Database=ClubOS_SyncTest;Trusted_Connection=True;"));
        Assert.False(BornaRealtimeSyncEngine.IsLikelyProductionBornaSource(""));

        Assert.Equal(5, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 0));
        Assert.Equal(10, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 1));
        Assert.Equal(20, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 2));
        Assert.Equal(40, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 3));
        Assert.Equal(60, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 4));
        Assert.Equal(60, BornaRealtimeSyncEngine.ComputeBackoffDelaySeconds(5, 10));
    }

    [Fact]
    public async Task ProductionTarget_BlocksStartAndTickWithoutExplicitConfirmation()
    {
        var targetFactory = new InMemoryFactory($"ClubOS_SyncGuard_{Guid.NewGuid():N}");
        using var engine = new BornaRealtimeSyncEngine(targetFactory, new BornaRealtimeSyncOptions
        {
            Enabled = false,
            SourceConnectionString = "Server=127.0.0.1,59997;Database=club;User ID=u;Password=SecretPass!;Trusted_Connection=False;",
            IntervalSeconds = 5
        });

        Assert.False(engine.Start(confirmLiveSync: false));
        var st = engine.GetStatus();
        Assert.False(st.IsRunning);
        Assert.True(st.RequiresLiveConfirmation);
        Assert.Equal("paused-guard", st.LastState);
        Assert.DoesNotContain("SecretPass", st.SourceLabel, StringComparison.OrdinalIgnoreCase);

        var tick = await engine.RunSingleTickAsync(confirmLiveSync: false);
        Assert.False(tick.Ok);
        Assert.True(tick.BlockedByGuard);
        Assert.True(tick.ReadOnlyEnforced);
    }

    [Fact]
    public void UpdateOptions_SwitchingToUnconfirmedProductionSource_ImmediatelyStopsLoop()
    {
        var targetFactory = new InMemoryFactory($"ClubOS_SyncGuardSwitch_{Guid.NewGuid():N}");
        using var engine = new BornaRealtimeSyncEngine(targetFactory, new BornaRealtimeSyncOptions
        {
            Enabled = false,
            SourceConnectionString = "Server=127.0.0.1,59996;Database=club_compat160;Trusted_Connection=True;",
            IntervalSeconds = 60
        });

        Assert.True(engine.Start(confirmLiveSync: false));
        Assert.True(engine.GetStatus().IsRunning);

        engine.UpdateOptions(new BornaRealtimeSyncOptions
        {
            Enabled = true,
            SourceConnectionString = "Server=.\\SQLEXPRESS2022;Database=club;Trusted_Connection=True;",
            IntervalSeconds = 5
        }, confirmLiveSync: false);

        var st = engine.GetStatus();
        Assert.False(st.IsRunning);
        Assert.True(st.RequiresLiveConfirmation);
        Assert.Equal("stopped", st.LastState);
    }

    [Fact]
    public async Task RealtimeSync_IsolatedBornaStaging_HandlesInitialDeltaUpdatesAndIdempotency()
    {
        // Strictly verify isolated BORNA_TEST instance before creating temporary staging DB.
        await using (var master = new SqlConnection(IsolatedMasterConn))
        {
            await master.OpenAsync();
            await using var chk = master.CreateCommand();
            chk.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceName') AS nvarchar(128))";
            var inst = (await chk.ExecuteScalarAsync())?.ToString() ?? string.Empty;
            Assert.Equal("BORNA_TEST", inst, ignoreCase: true);
        }

        var fakeBornaDb = $"ClubOS_SyncSrc_{Guid.NewGuid():N}";
        var fakeBornaConn = new SqlConnectionStringBuilder(IsolatedMasterConn)
        {
            InitialCatalog = fakeBornaDb
        }.ConnectionString;

        var targetFactory = new InMemoryFactory($"ClubOS_SyncTarget_{Guid.NewGuid():N}");
        await DatabaseInitializer.EnsureInitializedAsync(targetFactory);

        // Add a local ClubOS-only member (no LegacyMemberId) to prove sync never touches/deletes local members.
        await using (var db = targetFactory.CreateDbContext())
        {
            db.Members.Add(new Member
            {
                MemberCode = "M-LOCAL-999",
                FirstName = "عضو",
                LastName = "محلی",
                Status = MemberStatus.Active
            });
            await db.SaveChangesAsync();
        }

        try
        {
            await CreateFakeBornaSchemaAndSeedAsync(fakeBornaDb, fakeBornaConn);

            using var engine = new BornaRealtimeSyncEngine(targetFactory, new BornaRealtimeSyncOptions
            {
                Enabled = false,
                SourceConnectionString = fakeBornaConn,
                IntervalSeconds = 2,
                SyncPlans = true,
                SyncMembers = true,
                SyncFingerprints = true,
                SyncFees = true,
                SyncAttendance = true,
                SyncLockers = true
            });

            // 1) Initial sync
            var tick1 = await engine.RunSingleTickAsync(confirmLiveSync: false);
            Assert.True(tick1.Ok, tick1.Message);
            Assert.True(tick1.ReadOnlyEnforced);
            Assert.Equal(1, tick1.PlansUpserted);
            Assert.Equal(1, tick1.MembersInserted);
            Assert.Equal(2, tick1.FingerprintsSynced); // slot 1 + extra finger
            Assert.Equal(1, tick1.FeesInserted);
            Assert.Equal(1, tick1.PaymentsSynced);
            Assert.Equal(1, tick1.AttendancesInserted);
            Assert.True(tick1.ActiveLockersChanged >= 1);

            await using (var db = targetFactory.CreateDbContext())
            {
                Assert.True(await db.Members.AnyAsync(m => m.MemberCode == "M-LOCAL-999"));
                var m1 = await db.Members.Include(m => m.Fingerprints).SingleAsync(m => m.LegacyMemberId == 1);
                Assert.Equal("علی", m1.FirstName);
                Assert.Equal("09120001111", m1.PhoneNumber);
                Assert.Equal(101, m1.FingerprintSlotId);
                Assert.Equal(2, m1.Fingerprints.Count);
                Assert.Equal(1, m1.Fingerprints.First(f => f.SlotIndex == 1).TemplateBytes![0]);

                var f1 = await db.MemberSubscriptions.SingleAsync(s => s.LegacyFeeId == 10);
                Assert.Equal(20_000_000, f1.PaidAmountIrr); // 2,000,000 Toman
                Assert.Equal(5_000_000, f1.DebtAmountIrr);  // 500,000 Toman
                Assert.Equal(1, f1.UsedSessions);

                var activeLk = await db.Lockers.Include(l => l.Assignments).SingleAsync(l => l.LockerNumber == 4);
                Assert.Contains(activeLk.Assignments, a => a.IsActive && a.MemberId == m1.Id);
            }

            // 2) Idle tick must report 0 changes
            var tickIdle = await engine.RunSingleTickAsync(confirmLiveSync: false);
            Assert.True(tickIdle.Ok, tickIdle.Message);
            Assert.Equal(0, tickIdle.TotalChanges);

            // 3) Simulate live mutations inside Borna:
            //    - Insert Member 2, taking over FingerPrintID 101 from Member 1 (tests collision-free release!)
            //    - Update Member 1: phone, deactivate, clear FingerPrintID, replace 498-byte template content (same length!)
            //    - Update Fee 10: settle remaining 500,000 Toman debt (no duplicate PaymentTransaction!)
            //    - Insert Fee 11 for Member 2 + Entrance 1002 + occupy Locker 5
            //    - Populate ExitTime on Entrance 1001 + release Locker 4
            await ApplyLiveMutationsToFakeBornaAsync(fakeBornaConn);

            var tick2 = await engine.RunSingleTickAsync(confirmLiveSync: false);
            Assert.True(tick2.Ok, tick2.Message);
            Assert.True(tick2.MembersInserted >= 1);
            Assert.True(tick2.MembersUpdated >= 1);
            Assert.True(tick2.FeesInserted >= 1);
            Assert.True(tick2.FeesUpdated >= 1);
            Assert.True(tick2.AttendancesInserted >= 1);
            Assert.True(tick2.AttendancesUpdated >= 1);
            Assert.True(tick2.ActiveLockersChanged >= 2);

            await using (var db = targetFactory.CreateDbContext())
            {
                // Local member untouched
                Assert.True(await db.Members.AnyAsync(m => m.MemberCode == "M-LOCAL-999"));

                var m1 = await db.Members.Include(m => m.Fingerprints).SingleAsync(m => m.LegacyMemberId == 1);
                var m2 = await db.Members.Include(m => m.Fingerprints).SingleAsync(m => m.LegacyMemberId == 2);

                Assert.Equal(MemberStatus.Archived, m1.Status);
                Assert.Equal("09129990000", m1.PhoneNumber);
                Assert.Equal(7, m1.Fingerprints.First(f => f.SlotIndex == 1).TemplateBytes![0]); // same-length 498B update caught!
                Assert.Null(m1.Fingerprints.First(f => f.SlotIndex == 1).TerminalFingerprintId);

                Assert.Equal("سارا", m2.FirstName);
                Assert.Equal(101, m2.FingerprintSlotId); // reassigned without unique violation

                // Fee 10 debt settled, still exactly 1 PaymentTransaction for LegacyTransactionId == 10
                var f1 = await db.MemberSubscriptions.SingleAsync(s => s.LegacyFeeId == 10);
                Assert.Equal(25_000_000, f1.PaidAmountIrr);
                Assert.Equal(0, f1.DebtAmountIrr);
                Assert.Single(await db.PaymentTransactions.Where(p => p.LegacyTransactionId == 10).ToListAsync());
                Assert.Equal(25_000_000, (await db.PaymentTransactions.SingleAsync(p => p.LegacyTransactionId == 10)).AmountIrr);

                // Entrance 1001 exit updated, Entrance 1002 inserted
                var e1 = await db.AttendanceRecords.SingleAsync(a => a.LegacyEntranceId == 1001);
                Assert.NotNull(e1.ExitedAtUtc);
                var e2 = await db.AttendanceRecords.SingleAsync(a => a.LegacyEntranceId == 1002);
                Assert.Equal(m2.Id, e2.MemberId);
                Assert.Null(e2.ExitedAtUtc);

                // Locker 4 released, Locker 5 occupied by Member 2
                var lk4 = await db.Lockers.Include(l => l.Assignments).SingleAsync(l => l.LockerNumber == 4);
                Assert.DoesNotContain(lk4.Assignments, a => a.IsActive);
                var lk5 = await db.Lockers.Include(l => l.Assignments).SingleAsync(l => l.LockerNumber == 5);
                Assert.Contains(lk5.Assignments, a => a.IsActive && a.MemberId == m2.Id);
            }

            // 4) Third tick must be 100% idempotent (0 changes)
            var tick3 = await engine.RunSingleTickAsync(confirmLiveSync: false);
            Assert.True(tick3.Ok, tick3.Message);
            Assert.Equal(0, tick3.TotalChanges);
        }
        finally
        {
            await DropDatabaseQuietlyAsync(fakeBornaDb);
        }
    }

    private static async Task CreateFakeBornaSchemaAndSeedAsync(string dbName, string dbConnStr)
    {
        await using (var master = new SqlConnection(IsolatedMasterConn))
        {
            await master.OpenAsync();
            await using var cmd = master.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE [{dbName}]";
            await cmd.ExecuteNonQueryAsync();
        }

        await using var conn = new SqlConnection(dbConnStr);
        await conn.OpenAsync();

        var fp1 = new byte[498];
        fp1[0] = 1;
        var fpExtra = new byte[498];
        fpExtra[0] = 9;

        await using var sql = conn.CreateCommand();
        sql.CommandText = """
            CREATE TABLE dbo.tbl_Sport (
                sportID int PRIMARY KEY,
                SportName nvarchar(120) NOT NULL,
                MonthCost decimal(18,2) NOT NULL,
                duration float NOT NULL,
                SessionInMonth int NOT NULL,
                active bit NOT NULL
            );

            CREATE TABLE dbo.tbl_Members (
                MemberID_int int PRIMARY KEY,
                MemberNumber int NOT NULL,
                Fname_nvc nvarchar(100) NULL,
                Lname_nvc nvarchar(100) NULL,
                Phone_nvc nvarchar(32) NULL,
                Mobile nvarchar(32) NULL,
                NationalID nvarchar(20) NULL,
                sex int NULL,
                BirthDate datetime NULL,
                CreateDate_nvc datetime NULL,
                Insurance_bit bit NULL,
                InsuranceStartDate datetime NULL,
                Description nvarchar(500) NULL,
                Active bit NULL,
                MemberCardNumber nvarchar(50) NULL,
                FingerPrintFeature varbinary(max) NULL,
                FingerPrintID int NULL
            );

            CREATE TABLE dbo.tbl_memberFinger (
                ID int IDENTITY(1,1) PRIMARY KEY,
                MemberID_int int NULL,
                Description nvarchar(100) NULL,
                FingerPrint varbinary(max) NULL
            );

            CREATE TABLE dbo.tbl_Fees (
                FeesID_int int PRIMARY KEY,
                MemberID_int int NOT NULL,
                ReceiptDate_nvc nvarchar(20) NULL,
                ReceiptDate_en datetime NULL,
                FeesApplyDate nvarchar(20) NULL,
                totalFees decimal(18,2) NULL,
                takhfif decimal(18,2) NULL,
                Baghimandeh decimal(18,2) NULL,
                SessionInMonth int NULL,
                duration float NULL,
                AdditionalDays int NULL,
                PayWithPos bit NULL,
                Sport int NULL,
                sportName nvarchar(120) NULL
            );

            CREATE TABLE dbo.tbl_Entrance (
                EnterID bigint PRIMARY KEY,
                MemberID_Int int NOT NULL,
                EnterDate nvarchar(20) NULL,
                EnterTime nvarchar(20) NULL,
                ExitTime nvarchar(20) NULL,
                LockerNumber int NULL,
                feesID int NULL,
                EnterType int NULL
            );

            CREATE TABLE dbo.tbl_Locker (
                lockerId int PRIMARY KEY,
                isActive bit NOT NULL,
                ReservedFor int NULL,
                memberId int NULL,
                allocateDate datetime NULL,
                allocateTime nvarchar(20) NULL,
                releaseTime nvarchar(20) NULL
            );

            INSERT INTO dbo.tbl_Sport VALUES (1, N'بدنسازي ويژه', 2500000, 1.0, 26, 1);
            INSERT INTO dbo.tbl_Members VALUES (1, 1001, N'علي', N'رضايي', NULL, N'09120001111', N'0011223344', 1, NULL, GETUTCDATE(), 1, GETUTCDATE(), NULL, 1, N'CARD-1', @Fp1, 101);
            INSERT INTO dbo.tbl_memberFinger (MemberID_int, Description, FingerPrint) VALUES (1, N'اشاره راست', @FpExtra);
            INSERT INTO dbo.tbl_Fees VALUES (10, 1, N'1405/09/29', GETUTCDATE(), N'1405/09/29', 2000000, 0, 500000, 26, 1.0, 0, 1, 1, N'بدنسازي ويژه');
            INSERT INTO dbo.tbl_Entrance VALUES (1001, 1, N'1405/09/29', N'10:00:00', NULL, 4, 10, 1);
            INSERT INTO dbo.tbl_Locker VALUES (4, 1, NULL, 1, GETUTCDATE(), N'10:00:00', NULL);
            INSERT INTO dbo.tbl_Locker VALUES (5, 1, NULL, NULL, NULL, NULL, NULL);
            """;
        sql.Parameters.AddWithValue("@Fp1", fp1);
        sql.Parameters.AddWithValue("@FpExtra", fpExtra);
        await sql.ExecuteNonQueryAsync();
    }

    private static async Task ApplyLiveMutationsToFakeBornaAsync(string dbConnStr)
    {
        await using var conn = new SqlConnection(dbConnStr);
        await conn.OpenAsync();

        var fp1Updated = new byte[498];
        fp1Updated[0] = 7; // same length (498B), different byte!
        var fp2 = new byte[498];
        fp2[0] = 2;

        await using var sql = conn.CreateCommand();
        sql.CommandText = """
            UPDATE dbo.tbl_Members
            SET Mobile = N'09129990000', Active = 0, FingerPrintID = NULL, FingerPrintFeature = @Fp1Updated
            WHERE MemberID_int = 1;

            INSERT INTO dbo.tbl_Members
            VALUES (2, 1002, N'سارا', N'محمدي', NULL, N'09351112233', NULL, 2, NULL, GETUTCDATE(), 0, NULL, NULL, 1, N'CARD-2', @Fp2, 101);

            UPDATE dbo.tbl_Fees
            SET totalFees = 2500000, Baghimandeh = 0
            WHERE FeesID_int = 10;

            INSERT INTO dbo.tbl_Fees
            VALUES (11, 2, N'1405/09/29', GETUTCDATE(), N'1405/09/29', 2500000, 0, 0, 26, 1.0, 0, 1, 1, N'بدنسازي ويژه');

            UPDATE dbo.tbl_Entrance SET ExitTime = N'11:30:00' WHERE EnterID = 1001;
            INSERT INTO dbo.tbl_Entrance VALUES (1002, 2, N'1405/09/29', N'11:35:00', NULL, 5, 11, 1);

            UPDATE dbo.tbl_Locker SET memberId = NULL, releaseTime = N'11:30:00' WHERE lockerId = 4;
            UPDATE dbo.tbl_Locker SET memberId = 2, allocateDate = GETUTCDATE(), allocateTime = N'11:35:00', releaseTime = NULL WHERE lockerId = 5;
            """;
        sql.Parameters.AddWithValue("@Fp1Updated", fp1Updated);
        sql.Parameters.AddWithValue("@Fp2", fp2);
        await sql.ExecuteNonQueryAsync();
    }

    private static async Task DropDatabaseQuietlyAsync(string dbName)
    {
        try
        {
            await using var master = new SqlConnection(IsolatedMasterConn);
            await master.OpenAsync();
            await using var cmd = master.CreateCommand();
            cmd.CommandText = $"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch { }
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
