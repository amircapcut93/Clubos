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
    }
}
