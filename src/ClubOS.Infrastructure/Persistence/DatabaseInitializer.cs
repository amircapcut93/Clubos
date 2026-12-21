using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task EnsureInitializedAsync(
        IDbContextFactory<ClubOsDbContext> dbFactory,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlRawAsync("""
                IF OBJECT_ID(N'dbo.GraceExtensionRecords', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[GraceExtensionRecords] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [MemberId] INT NOT NULL,
                        [SubscriptionId] INT NULL,
                        [DaysAdded] INT NOT NULL,
                        [SessionsAdded] INT NOT NULL,
                        [PreviousEndDate] DATETIME2 NOT NULL,
                        [NewEndDate] DATETIME2 NOT NULL,
                        [Reason] NVARCHAR(300) NOT NULL,
                        [GrantedBy] NVARCHAR(80) NOT NULL,
                        [GrantedAtUtc] DATETIME2 NOT NULL,
                        [IsSettled] BIT NOT NULL DEFAULT 0,
                        [SettledAtUtc] DATETIME2 NULL,
                        CONSTRAINT [FK_GraceExtensionRecords_Members] FOREIGN KEY ([MemberId]) REFERENCES [dbo].[Members]([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_GraceExtensionRecords_Subscriptions] FOREIGN KEY ([SubscriptionId]) REFERENCES [dbo].[MemberSubscriptions]([Id])
                    );
                    CREATE INDEX [IX_GraceExtensionRecords_MemberId_GrantedAtUtc] ON [dbo].[GraceExtensionRecords] ([MemberId], [GrantedAtUtc]);
                END

                IF OBJECT_ID(N'dbo.UndoOperations', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[UndoOperations] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [ActionType] NVARCHAR(80) NOT NULL,
                        [Description] NVARCHAR(300) NOT NULL,
                        [EntityType] NVARCHAR(80) NOT NULL,
                        [EntityId] INT NOT NULL,
                        [SnapshotJson] NVARCHAR(MAX) NOT NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL,
                        [IsReverted] BIT NOT NULL DEFAULT 0
                    );
                    CREATE INDEX [IX_UndoOperations_CreatedAtUtc] ON [dbo].[UndoOperations] ([CreatedAtUtc] DESC);
                    CREATE INDEX [IX_UndoOperations_IsReverted_CreatedAtUtc] ON [dbo].[UndoOperations] ([IsReverted], [CreatedAtUtc] DESC);
                END

                IF OBJECT_ID(N'dbo.MemberFingerprints', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MemberFingerprints] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [MemberId] INT NOT NULL,
                        [SlotIndex] INT NOT NULL,
                        [FingerLabel] NVARCHAR(80) NOT NULL,
                        [TerminalFingerprintId] INT NULL,
                        [TemplateBytes] VARBINARY(MAX) NULL,
                        [EnrolledAtUtc] DATETIME2 NOT NULL,
                        CONSTRAINT [FK_MemberFingerprints_Members] FOREIGN KEY ([MemberId]) REFERENCES [dbo].[Members]([Id]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_MemberFingerprints_MemberId_SlotIndex] ON [dbo].[MemberFingerprints] ([MemberId], [SlotIndex]);
                    CREATE UNIQUE INDEX [IX_MemberFingerprints_TerminalFingerprintId] ON [dbo].[MemberFingerprints] ([TerminalFingerprintId]) WHERE [TerminalFingerprintId] IS NOT NULL;
                END

                IF COL_LENGTH(N'dbo.Lockers', N'ReservedForMemberId') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[Lockers] ADD [ReservedForMemberId] INT NULL;
                END
                """, cancellationToken).ConfigureAwait(false);

            await db.Database.ExecuteSqlRawAsync("""
                IF OBJECT_ID(N'dbo.FK_Lockers_ReservedMember', N'F') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[Lockers] WITH CHECK ADD CONSTRAINT [FK_Lockers_ReservedMember]
                        FOREIGN KEY ([ReservedForMemberId]) REFERENCES [dbo].[Members]([Id]) ON DELETE SET NULL;
                END
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Lockers_ReservedForMemberId' AND object_id = OBJECT_ID(N'dbo.Lockers'))
                BEGIN
                    CREATE INDEX [IX_Lockers_ReservedForMemberId] ON [dbo].[Lockers] ([ReservedForMemberId]) WHERE [ReservedForMemberId] IS NOT NULL;
                END

                IF OBJECT_ID(N'dbo.BackupPolicySettings', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[BackupPolicySettings] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [AutoBackupEnabled] BIT NOT NULL DEFAULT 1,
                        [AutoBackupHour] INT NOT NULL DEFAULT 22,
                        [PrimaryDirectory] NVARCHAR(500) NOT NULL,
                        [SecondaryMirrorDirectory] NVARCHAR(500) NULL,
                        [RetentionCount] INT NOT NULL DEFAULT 14,
                        [LastAutoBackupUtc] DATETIME2 NULL,
                        [UpdatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF COL_LENGTH(N'dbo.Members', N'HasInsurance') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[Members] ADD [HasInsurance] BIT NOT NULL CONSTRAINT [DF_Members_HasInsurance] DEFAULT 0;
                END

                IF COL_LENGTH(N'dbo.Members', N'InsuranceStartDate') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[Members] ADD [InsuranceStartDate] DATETIME2 NULL;
                END

                IF COL_LENGTH(N'dbo.BrandProfiles', N'ActiveSkinKey') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[BrandProfiles] ADD [ActiveSkinKey] NVARCHAR(60) NOT NULL CONSTRAINT [DF_BrandProfiles_ActiveSkinKey] DEFAULT N'alpha-dark';
                END

                -- Idempotent backfill: ensure every member with legacy FingerprintSlotId/FingerprintTemplate has a MemberFingerprints row in their dossier.
                INSERT INTO [dbo].[MemberFingerprints] ([MemberId], [SlotIndex], [FingerLabel], [TerminalFingerprintId], [TemplateBytes], [EnrolledAtUtc])
                SELECT
                    m.[Id],
                    1,
                    N'شست راست (برنا)',
                    CASE
                        WHEN m.[FingerprintSlotId] IS NOT NULL AND m.[FingerprintSlotId] > 0
                             AND NOT EXISTS (SELECT 1 FROM [dbo].[MemberFingerprints] x WHERE x.[TerminalFingerprintId] = m.[FingerprintSlotId])
                        THEN m.[FingerprintSlotId]
                        ELSE NULL
                    END,
                    m.[FingerprintTemplate],
                    ISNULL(m.[CreatedAtUtc], SYSUTCDATETIME())
                FROM [dbo].[Members] m
                WHERE (m.[FingerprintSlotId] IS NOT NULL OR DATALENGTH(m.[FingerprintTemplate]) > 0)
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[MemberFingerprints] mf WHERE mf.[MemberId] = m.[Id] AND mf.[SlotIndex] = 1);
                """, cancellationToken).ConfigureAwait(false);

            await db.Database.ExecuteSqlRawAsync("""
                IF COL_LENGTH(N'dbo.MembershipPlans', N'WeeklyLimit') IS NULL
                    ALTER TABLE [dbo].[MembershipPlans] ADD [WeeklyLimit] INT NULL;
                IF COL_LENGTH(N'dbo.MembershipPlans', N'MinPaymentIrr') IS NULL
                    ALTER TABLE [dbo].[MembershipPlans] ADD [MinPaymentIrr] BIGINT NOT NULL CONSTRAINT [DF_MembershipPlans_MinPaymentIrr] DEFAULT 0;
                IF COL_LENGTH(N'dbo.MemberSubscriptions', N'AdditionalDays') IS NULL
                    ALTER TABLE [dbo].[MemberSubscriptions] ADD [AdditionalDays] INT NOT NULL CONSTRAINT [DF_MemberSubscriptions_AdditionalDays] DEFAULT 0;
                IF COL_LENGTH(N'dbo.MemberSubscriptions', N'WeeklyLimit') IS NULL
                    ALTER TABLE [dbo].[MemberSubscriptions] ADD [WeeklyLimit] INT NULL;
                IF COL_LENGTH(N'dbo.AttendanceRecords', N'DisciplineId') IS NULL
                    ALTER TABLE [dbo].[AttendanceRecords] ADD [DisciplineId] INT NULL;

                IF OBJECT_ID(N'dbo.Disciplines', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[Disciplines] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [Code] NVARCHAR(40) NOT NULL UNIQUE,
                        [Name] NVARCHAR(120) NOT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1,
                        [CreatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF OBJECT_ID(N'dbo.PlanDisciplines', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[PlanDisciplines] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [PlanId] INT NOT NULL,
                        [DisciplineId] INT NOT NULL,
                        [SessionLimit] INT NOT NULL,
                        [WeeklyLimit] INT NULL,
                        CONSTRAINT [UQ_PlanDisciplines] UNIQUE ([PlanId], [DisciplineId])
                    );
                END

                IF OBJECT_ID(N'dbo.SessionSchedules', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[SessionSchedules] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [DisciplineId] INT NULL,
                        [FacilityId] NVARCHAR(64) NOT NULL,
                        [Title] NVARCHAR(140) NOT NULL,
                        [DayOfWeek] INT NOT NULL,
                        [StartTime] TIME NOT NULL,
                        [EndTime] TIME NOT NULL,
                        [Capacity] INT NOT NULL,
                        [AllowedGender] INT NOT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1
                    );
                END

                IF OBJECT_ID(N'dbo.SubscriptionDisciplineUsages', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[SubscriptionDisciplineUsages] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [SubscriptionId] INT NOT NULL,
                        [DisciplineId] INT NOT NULL,
                        [SessionLimit] INT NOT NULL,
                        [UsedSessions] INT NOT NULL DEFAULT 0,
                        [WeeklyLimit] INT NULL,
                        CONSTRAINT [UQ_SubDisciplineUsage] UNIQUE ([SubscriptionId], [DisciplineId])
                    );
                END

                IF OBJECT_ID(N'dbo.CashRegisters', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[CashRegisters] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [Name] NVARCHAR(120) NOT NULL,
                        [IsOpen] BIT NOT NULL DEFAULT 1,
                        [OpeningBalanceIrr] BIGINT NOT NULL DEFAULT 0,
                        [OpenedAtUtc] DATETIME2 NOT NULL,
                        [ClosedAtUtc] DATETIME2 NULL,
                        [OpenedBy] NVARCHAR(80) NOT NULL,
                        [ClosedBy] NVARCHAR(80) NULL
                    );
                END

                IF OBJECT_ID(N'dbo.CostCenters', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[CostCenters] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [Code] NVARCHAR(40) NOT NULL UNIQUE,
                        [Name] NVARCHAR(120) NOT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1
                    );
                END

                IF OBJECT_ID(N'dbo.IncomeCenters', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[IncomeCenters] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [Code] NVARCHAR(40) NOT NULL UNIQUE,
                        [Name] NVARCHAR(120) NOT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1
                    );
                END

                IF OBJECT_ID(N'dbo.LedgerEntries', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[LedgerEntries] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [IdempotencyKey] NVARCHAR(120) NOT NULL UNIQUE,
                        [EntryType] INT NOT NULL,
                        [CashRegisterId] INT NULL,
                        [MemberId] INT NULL,
                        [SubscriptionId] INT NULL,
                        [IncomeCenterId] INT NULL,
                        [CostCenterId] INT NULL,
                        [ShahriehIrr] BIGINT NOT NULL DEFAULT 0,
                        [RegistrationFeeIrr] BIGINT NOT NULL DEFAULT 0,
                        [InsuranceFeeIrr] BIGINT NOT NULL DEFAULT 0,
                        [LockerFeeIrr] BIGINT NOT NULL DEFAULT 0,
                        [DiscountPercent] DECIMAL(5,2) NOT NULL DEFAULT 0,
                        [DiscountAmountIrr] BIGINT NOT NULL DEFAULT 0,
                        [TaxRatePercent] DECIMAL(5,2) NOT NULL DEFAULT 0,
                        [TaxAmountIrr] BIGINT NOT NULL DEFAULT 0,
                        [RoundingAdjustmentIrr] BIGINT NOT NULL DEFAULT 0,
                        [NetTotalIrr] BIGINT NOT NULL DEFAULT 0,
                        [PaidTotalIrr] BIGINT NOT NULL DEFAULT 0,
                        [RemainingBalanceIrr] BIGINT NOT NULL DEFAULT 0,
                        [DebitIrr] BIGINT NOT NULL DEFAULT 0,
                        [CreditIrr] BIGINT NOT NULL DEFAULT 0,
                        [Notes] NVARCHAR(500) NULL,
                        [RecordedBy] NVARCHAR(80) NOT NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF OBJECT_ID(N'dbo.PaymentSplits', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[PaymentSplits] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [LedgerEntryId] BIGINT NOT NULL,
                        [Method] INT NOT NULL,
                        [AmountIrr] BIGINT NOT NULL,
                        [ReferenceNumber] NVARCHAR(80) NULL
                    );
                END

                IF OBJECT_ID(N'dbo.RefundRecords', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[RefundRecords] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [IdempotencyKey] NVARCHAR(120) NOT NULL UNIQUE,
                        [SubscriptionId] INT NOT NULL,
                        [MemberId] INT NOT NULL,
                        [OffsettingLedgerEntryId] BIGINT NOT NULL,
                        [RefundAmountIrr] BIGINT NOT NULL,
                        [RefundMethod] INT NOT NULL,
                        [Reason] NVARCHAR(300) NOT NULL,
                        [ProcessedBy] NVARCHAR(80) NOT NULL,
                        [RefundedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF OBJECT_ID(N'dbo.DeviceEvents', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[DeviceEvents] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [DeviceId] INT NULL,
                        [BridgeId] NVARCHAR(80) NOT NULL,
                        [EventType] NVARCHAR(60) NOT NULL,
                        [CommandId] NVARCHAR(80) NULL,
                        [Status] INT NOT NULL,
                        [PayloadJson] NVARCHAR(4000) NOT NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF OBJECT_ID(N'dbo.LockerZones', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[LockerZones] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [Code] NVARCHAR(40) NOT NULL UNIQUE,
                        [Name] NVARCHAR(120) NOT NULL,
                        [AllowedGender] INT NOT NULL,
                        [StartNumber] INT NOT NULL,
                        [EndNumber] INT NOT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1
                    );
                END

                IF OBJECT_ID(N'dbo.LockerEvents', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[LockerEvents] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [LockerNumber] INT NOT NULL,
                        [MemberId] INT NULL,
                        [EventType] INT NOT NULL,
                        [BoardIp] NVARCHAR(45) NULL,
                        [AttemptsUsed] INT NOT NULL DEFAULT 0,
                        [ElapsedMs] BIGINT NOT NULL DEFAULT 0,
                        [WasDebounced] BIT NOT NULL DEFAULT 0,
                        [Actor] NVARCHAR(80) NOT NULL,
                        [Details] NVARCHAR(400) NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF OBJECT_ID(N'dbo.MemberCredentials', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MemberCredentials] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [MemberId] INT NOT NULL,
                        [CredentialType] INT NOT NULL,
                        [CredentialValue] NVARCHAR(128) NOT NULL,
                        [DeviceUserId] NVARCHAR(64) NULL,
                        [DeviceId] INT NULL,
                        [IsActive] BIT NOT NULL DEFAULT 1,
                        [CreatedAtUtc] DATETIME2 NOT NULL
                    );
                END

                IF COL_LENGTH(N'dbo.Lockers', N'LockerLabel') IS NULL
                    ALTER TABLE [dbo].[Lockers] ADD [LockerLabel] NVARCHAR(40) NULL;
                IF COL_LENGTH(N'dbo.Lockers', N'LockerZoneId') IS NULL
                    ALTER TABLE [dbo].[Lockers] ADD [LockerZoneId] INT NULL;
                IF COL_LENGTH(N'dbo.HardwareDevices', N'DoorId') IS NULL
                    ALTER TABLE [dbo].[HardwareDevices] ADD [DoorId] NVARCHAR(40) NULL;
                IF COL_LENGTH(N'dbo.HardwareDevices', N'JustForShow') IS NULL
                    ALTER TABLE [dbo].[HardwareDevices] ADD [JustForShow] BIT NOT NULL CONSTRAINT [DF_HardwareDevices_JustForShow] DEFAULT 0;
                IF COL_LENGTH(N'dbo.HardwareDevices', N'DoNotOpenLocker') IS NULL
                    ALTER TABLE [dbo].[HardwareDevices] ADD [DoNotOpenLocker] BIT NOT NULL CONSTRAINT [DF_HardwareDevices_DoNotOpenLocker] DEFAULT 0;
                IF COL_LENGTH(N'dbo.HardwareDevices', N'LockerZoneId') IS NULL
                    ALTER TABLE [dbo].[HardwareDevices] ADD [LockerZoneId] INT NULL;
                IF COL_LENGTH(N'dbo.HardwareDevices', N'LegacyExternalId') IS NULL
                    ALTER TABLE [dbo].[HardwareDevices] ADD [LegacyExternalId] NVARCHAR(80) NULL;

                IF OBJECT_ID(N'dbo.DeviceSyncJobs', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[DeviceSyncJobs] (
                        [Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [DeviceId] INT NOT NULL,
                        [MemberId] INT NULL,
                        [Action] INT NOT NULL,
                        [Status] INT NOT NULL,
                        [PayloadJson] NVARCHAR(4000) NOT NULL,
                        [ResultMessage] NVARCHAR(500) NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL,
                        [CompletedAtUtc] DATETIME2 NULL
                    );
                END
                """, cancellationToken).ConfigureAwait(false);
        }

        var existingBrand = await db.BrandProfiles.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (existingBrand is null)
        {
            db.BrandProfiles.Add(new BrandProfile
            {
                ClubName = "ALPHA FITNESS GYM",
                Subtitle = "باشگاه بدنسازی آلفا • سامانه هوشمند مدیریت اعضا و کمدها",
                PrimaryAccentHex = "#00E5A0",
                SecondaryAccentHex = "#38BDF8",
                IsDarkModeDefault = true,
                LogoFilePath = "branding/alpha-logo.svg",
                ReceiptFooterText = "ALPHA FITNESS GYM (@alpha_gymmmm) • با آرزوی سلامتی و تمرین پرانرژی",
                DefaultLockerOpenSeconds = 30,
                OverdueLockerAlertHours = 4,
                DoubleScanCooldownSeconds = 120
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else if (existingBrand.ClubName.Contains("ClubOS") || existingBrand.ClubName == "باشگاه بدنسازی اختصاصی" || string.IsNullOrWhiteSpace(existingBrand.LogoFilePath))
        {
            if (existingBrand.ClubName.Contains("ClubOS") || existingBrand.ClubName == "باشگاه بدنسازی اختصاصی")
            {
                existingBrand.ClubName = "ALPHA FITNESS GYM";
                existingBrand.Subtitle = "باشگاه بدنسازی آلفا • سامانه هوشمند مدیریت اعضا و کمدها";
                existingBrand.ReceiptFooterText = "ALPHA FITNESS GYM (@alpha_gymmmm) • با آرزوی سلامتی و تمرین پرانرژی";
            }
            if (string.IsNullOrWhiteSpace(existingBrand.LogoFilePath))
            {
                existingBrand.LogoFilePath = "branding/alpha-logo.svg";
            }
            existingBrand.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.MembershipPlans.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.MembershipPlans.AddRange(
                new MembershipPlan
                {
                    Title = "بدنسازی هر روز",
                    DurationDays = 30,
                    TotalSessions = 26,
                    AllowsUnlimitedSessions = false,
                    PriceIrr = 25_000_000, // 2,500,000 Toman
                    IsActive = true
                },
                new MembershipPlan
                {
                    Title = "بدنسازی ۳ روز در هفته (یک روز در میان)",
                    DurationDays = 30,
                    TotalSessions = 12,
                    AllowsUnlimitedSessions = false,
                    PriceIrr = 20_000_000, // 2,000,000 Toman
                    IsActive = true
                });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // Upgrade old placeholder starter plans on clean dev DBs to the club's exact 2 default sports
            var existingPlans = await db.MembershipPlans.ToListAsync(cancellationToken).ConfigureAwait(false);
            var hasOldPlaceholders = existingPlans.Any(p => p.Title.StartsWith("ماهانه ۱۲") || p.Title.StartsWith("ماهانه ۱۶") || p.Title.Contains("VIP"));
            if (hasOldPlaceholders)
            {
                foreach (var old in existingPlans.Where(p => p.Title.StartsWith("ماهانه ۱۲") || p.Title.StartsWith("ماهانه ۱۶") || p.Title.Contains("VIP")))
                {
                    old.IsActive = false;
                }

                if (!existingPlans.Any(p => p.Title == "بدنسازی هر روز"))
                {
                    db.MembershipPlans.Add(new MembershipPlan
                    {
                        Title = "بدنسازی هر روز",
                        DurationDays = 30,
                        TotalSessions = 26,
                        PriceIrr = 25_000_000,
                        IsActive = true
                    });
                }

                if (!existingPlans.Any(p => p.Title.StartsWith("بدنسازی ۳ روز")))
                {
                    db.MembershipPlans.Add(new MembershipPlan
                    {
                        Title = "بدنسازی ۳ روز در هفته (یک روز در میان)",
                        DurationDays = 30,
                        TotalSessions = 12,
                        PriceIrr = 20_000_000,
                        IsActive = true
                    });
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        if (!await db.LockerBoards.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            var boardSpecs = new (string Name, string Ip, int ActivePorts)[]
            {
                ("برد کمد ۱ (.201)", "192.168.1.201", 16),
                ("برد کمد ۲ (.202)", "192.168.1.202", 16),
                ("برد کمد ۳ (.203)", "192.168.1.203", 12),
                ("برد کمد ۴ (.204)", "192.168.1.204", 16),
                ("برد کمد ۵ (.205)", "192.168.1.205", 16),
                ("برد کمد ۶ (.206)", "192.168.1.206", 8)
            };

            var nextLockerNumber = 1;
            foreach (var spec in boardSpecs)
            {
                var board = new LockerBoard
                {
                    Name = spec.Name,
                    IpAddress = spec.Ip,
                    TcpPort = 80,
                    Capacity = 16,
                    Protocol = DeviceProtocol.TcpRawPort80,
                    IsEnabled = true
                };

                for (var port = 0; port < spec.ActivePorts; port++)
                {
                    board.Lockers.Add(new Locker
                    {
                        LockerNumber = nextLockerNumber++,
                        BoardPortZeroBased = port,
                        ZoneName = "سالن اصلی",
                        IsEnabled = true
                    });
                }

                db.LockerBoards.Add(board);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.HardwareDevices.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.HardwareDevices.AddRange(
                new HardwareDevice
                {
                    Name = "دستگاه اثرانگشت ورود و خروج (.101)",
                    Kind = DeviceKind.AccessTerminal,
                    Protocol = DeviceProtocol.TcpListenerWithPort80Control,
                    Address = "192.168.1.101",
                    ListenPort = 43101,
                    ControlPort = 80,
                    TriggersGate = true,
                    SupportsEnrollment = true,
                    IsEnabled = true
                },
                new HardwareDevice
                {
                    Name = "دستگاه اثرانگشت کمدها (.102)",
                    Kind = DeviceKind.LockerOnlyTerminal,
                    Protocol = DeviceProtocol.TcpListenerWithPort80Control,
                    Address = "192.168.1.102",
                    ListenPort = 43102,
                    ControlPort = 80,
                    TriggersLockerOnly = true,
                    IsEnabled = true
                });

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.Disciplines.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.Disciplines.AddRange(
                new Discipline { Code = "BODYBUILDING", Name = "بدنسازی", IsActive = true },
                new Discipline { Code = "CROSSFIT", Name = "کراس‌فیت", IsActive = true },
                new Discipline { Code = "TRX", Name = "تی‌آرایکس (TRX)", IsActive = true },
                new Discipline { Code = "CARDIO", Name = "هوازی و چربی‌سوزی", IsActive = true });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.CashRegisters.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.CashRegisters.Add(new CashRegister
            {
                Name = "صندوق اصلی پذیرش",
                IsOpen = true,
                OpeningBalanceIrr = 0,
                OpenedBy = "Reception"
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.IncomeCenters.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.IncomeCenters.AddRange(
                new IncomeCenter { Code = "MEMBERSHIP", Name = "شهریه و اشتراک‌ها", IsActive = true },
                new IncomeCenter { Code = "LOCKER", Name = "اجاره کمد اختصاصی", IsActive = true },
                new IncomeCenter { Code = "INSURANCE", Name = "بیمه ورزشی", IsActive = true });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.CostCenters.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.CostCenters.AddRange(
                new CostCenter { Code = "REFUND", Name = "استرداد شهریه", IsActive = true },
                new CostCenter { Code = "MAINTENANCE", Name = "تعمیر و نگهداری تجهیزات", IsActive = true });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!await db.LockerZones.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            db.LockerZones.AddRange(
                new LockerZone { Code = "MAIN_A", Name = "سالن اصلی — ردیف A", AllowedGender = Gender.Male, StartNumber = 1, EndNumber = 44, IsActive = true },
                new LockerZone { Code = "VIP_B", Name = "بخش VIP — ردیف B", AllowedGender = Gender.Male, StartNumber = 45, EndNumber = 84, IsActive = true });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
