using ClubOS.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Persistence;

public sealed class ClubOsDbContext : DbContext
{
    public ClubOsDbContext(DbContextOptions<ClubOsDbContext> options) : base(options)
    {
    }

    public DbSet<BrandProfile> BrandProfiles => Set<BrandProfile>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<MembershipPlan> MembershipPlans => Set<MembershipPlan>();
    public DbSet<Coach> Coaches => Set<Coach>();
    public DbSet<MemberSubscription> MemberSubscriptions => Set<MemberSubscription>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<LockerBoard> LockerBoards => Set<LockerBoard>();
    public DbSet<Locker> Lockers => Set<Locker>();
    public DbSet<LockerAssignment> LockerAssignments => Set<LockerAssignment>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<HardwareDevice> HardwareDevices => Set<HardwareDevice>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<GraceExtensionRecord> GraceExtensionRecords => Set<GraceExtensionRecord>();
    public DbSet<MemberFingerprint> MemberFingerprints => Set<MemberFingerprint>();
    public DbSet<BackupPolicySettings> BackupPolicySettings => Set<BackupPolicySettings>();
    public DbSet<UndoOperation> UndoOperations => Set<UndoOperation>();
    public DbSet<Discipline> Disciplines => Set<Discipline>();
    public DbSet<PlanDiscipline> PlanDisciplines => Set<PlanDiscipline>();
    public DbSet<SessionSchedule> SessionSchedules => Set<SessionSchedule>();
    public DbSet<SubscriptionDisciplineUsage> SubscriptionDisciplineUsages => Set<SubscriptionDisciplineUsage>();
    public DbSet<CashRegister> CashRegisters => Set<CashRegister>();
    public DbSet<CostCenter> CostCenters => Set<CostCenter>();
    public DbSet<IncomeCenter> IncomeCenters => Set<IncomeCenter>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<PaymentSplit> PaymentSplits => Set<PaymentSplit>();
    public DbSet<RefundRecord> RefundRecords => Set<RefundRecord>();
    public DbSet<DeviceEvent> DeviceEvents => Set<DeviceEvent>();
    public DbSet<LockerZone> LockerZones => Set<LockerZone>();
    public DbSet<LockerEvent> LockerEvents => Set<LockerEvent>();
    public DbSet<MemberCredential> MemberCredentials => Set<MemberCredential>();
    public DbSet<DeviceSyncJob> DeviceSyncJobs => Set<DeviceSyncJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BrandProfile>(e =>
        {
            e.ToTable("BrandProfiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.ClubName).HasMaxLength(160).IsRequired();
            e.Property(x => x.Subtitle).HasMaxLength(240).IsRequired();
            e.Property(x => x.PrimaryAccentHex).HasMaxLength(16).IsRequired();
            e.Property(x => x.SecondaryAccentHex).HasMaxLength(16).IsRequired();
            e.Property(x => x.LogoFilePath).HasMaxLength(500);
            e.Property(x => x.ReceiptFooterText).HasMaxLength(300);
        });

        modelBuilder.Entity<Member>(e =>
        {
            e.ToTable("Members");
            e.HasKey(x => x.Id);
            e.Property(x => x.MemberCode).HasMaxLength(32).IsRequired();
            e.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            e.Property(x => x.LastName).HasMaxLength(100).IsRequired();
            e.Property(x => x.NationalCode).HasMaxLength(20);
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.CardNumber).HasMaxLength(64);
            e.Property(x => x.PhotoFilePath).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasIndex(x => x.MemberCode).IsUnique();
            e.HasIndex(x => x.LegacyMemberId).IsUnique().HasFilter("[LegacyMemberId] IS NOT NULL");
            e.HasIndex(x => x.FingerprintSlotId).HasFilter("[FingerprintSlotId] IS NOT NULL");
            e.HasIndex(x => x.CardNumber).HasFilter("[CardNumber] IS NOT NULL");
            e.HasIndex(x => x.PhoneNumber);
        });

        modelBuilder.Entity<MembershipPlan>(e =>
        {
            e.ToTable("MembershipPlans");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(140).IsRequired();
            e.HasIndex(x => x.LegacyPlanId).IsUnique().HasFilter("[LegacyPlanId] IS NOT NULL");
        });

        modelBuilder.Entity<Coach>(e =>
        {
            e.ToTable("Coaches");
            e.HasKey(x => x.Id);
            e.Property(x => x.FullName).HasMaxLength(160).IsRequired();
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.CommissionPercent).HasPrecision(5, 2);
            e.HasIndex(x => x.LegacyCoachId).IsUnique().HasFilter("[LegacyCoachId] IS NOT NULL");
        });

        modelBuilder.Entity<MemberSubscription>(e =>
        {
            e.ToTable("MemberSubscriptions");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Member).WithMany(m => m.Subscriptions).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Coach).WithMany().HasForeignKey(x => x.CoachId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.MemberId, x.Status, x.EndDate });
            e.HasIndex(x => x.LegacyFeeId).IsUnique().HasFilter("[LegacyFeeId] IS NOT NULL");
        });

        modelBuilder.Entity<AttendanceRecord>(e =>
        {
            e.ToTable("AttendanceRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.BlockReason).HasMaxLength(200);
            e.HasOne(x => x.Member).WithMany(m => m.Attendances).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.EnteredAtUtc);
            e.HasIndex(x => new { x.MemberId, x.EnteredAtUtc });
            e.HasIndex(x => x.LegacyEntranceId).IsUnique().HasFilter("[LegacyEntranceId] IS NOT NULL");
        });

        modelBuilder.Entity<LockerBoard>(e =>
        {
            e.ToTable("LockerBoards");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
            e.HasIndex(x => x.IpAddress).IsUnique();
        });

        modelBuilder.Entity<Locker>(e =>
        {
            e.ToTable("Lockers");
            e.HasKey(x => x.Id);
            e.Property(x => x.ZoneName).HasMaxLength(80).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(300);
            e.HasOne(x => x.Board).WithMany(b => b.Lockers).HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReservedForMember).WithMany().HasForeignKey(x => x.ReservedForMemberId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.LockerNumber).IsUnique();
            e.HasIndex(x => new { x.BoardId, x.BoardPortZeroBased }).IsUnique();
            e.HasIndex(x => x.ReservedForMemberId).HasFilter("[ReservedForMemberId] IS NOT NULL");
        });

        modelBuilder.Entity<LockerAssignment>(e =>
        {
            e.ToTable("LockerAssignments");
            e.HasKey(x => x.Id);
            e.Property(x => x.ReleaseReason).HasMaxLength(120);
            e.HasOne(x => x.Locker).WithMany(l => l.Assignments).HasForeignKey(x => x.LockerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Member).WithMany(m => m.LockerAssignments).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.IsActive, x.LockerId });
            // Q11: Guarantees at the SQL Server engine level that one locker can never have two active assignments
            e.HasIndex(x => x.LockerId).IsUnique().HasFilter("[IsActive] = 1");
        });

        modelBuilder.Entity<PaymentTransaction>(e =>
        {
            e.ToTable("PaymentTransactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.ReferenceNumber).HasMaxLength(80);
            e.Property(x => x.Description).HasMaxLength(300);
            e.HasOne(x => x.Member).WithMany(m => m.Payments).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.PaidAtUtc);
            e.HasIndex(x => x.LegacyTransactionId).IsUnique().HasFilter("[LegacyTransactionId] IS NOT NULL");
            // Q06: Idempotency guard against double-click duplicate payment recording
            e.HasIndex(x => x.ReferenceNumber).IsUnique().HasFilter("[ReferenceNumber] IS NOT NULL");
        });

        modelBuilder.Entity<HardwareDevice>(e =>
        {
            e.ToTable("HardwareDevices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Address).HasMaxLength(80).IsRequired();
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLogs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Category).HasMaxLength(60).IsRequired();
            e.Property(x => x.Action).HasMaxLength(120).IsRequired();
            e.Property(x => x.Actor).HasMaxLength(80).IsRequired();
            e.Property(x => x.Details).HasMaxLength(1000);
            e.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<GraceExtensionRecord>(e =>
        {
            e.ToTable("GraceExtensionRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(300).IsRequired();
            e.Property(x => x.GrantedBy).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Member).WithMany(m => m.GraceExtensions).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.MemberId, x.GrantedAtUtc });
        });

        modelBuilder.Entity<MemberFingerprint>(e =>
        {
            e.ToTable("MemberFingerprints");
            e.HasKey(x => x.Id);
            e.Property(x => x.FingerLabel).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Member).WithMany(m => m.Fingerprints).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.MemberId, x.SlotIndex }).IsUnique();
            e.HasIndex(x => x.TerminalFingerprintId).IsUnique().HasFilter("[TerminalFingerprintId] IS NOT NULL");
        });

        modelBuilder.Entity<BackupPolicySettings>(e =>
        {
            e.ToTable("BackupPolicySettings");
            e.HasKey(x => x.Id);
            e.Property(x => x.PrimaryDirectory).HasMaxLength(500).IsRequired();
            e.Property(x => x.SecondaryMirrorDirectory).HasMaxLength(500);
        });

        modelBuilder.Entity<UndoOperation>(e =>
        {
            e.ToTable("UndoOperations");
            e.HasKey(x => x.Id);
            e.Property(x => x.ActionType).HasMaxLength(80).IsRequired();
            e.Property(x => x.Description).HasMaxLength(300).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(80).IsRequired();
            e.Property(x => x.SnapshotJson).HasMaxLength(4000).IsRequired();
            e.HasIndex(x => x.CreatedAtUtc);
            e.HasIndex(x => new { x.IsReverted, x.CreatedAtUtc });
        });

        modelBuilder.Entity<Discipline>(e =>
        {
            e.ToTable("Disciplines");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<PlanDiscipline>(e =>
        {
            e.ToTable("PlanDisciplines");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Plan).WithMany(p => p.PlanDisciplines).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Discipline).WithMany().HasForeignKey(x => x.DisciplineId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanId, x.DisciplineId }).IsUnique();
        });

        modelBuilder.Entity<SessionSchedule>(e =>
        {
            e.ToTable("SessionSchedules");
            e.HasKey(x => x.Id);
            e.Property(x => x.FacilityId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Title).HasMaxLength(140).IsRequired();
            e.HasOne(x => x.Discipline).WithMany().HasForeignKey(x => x.DisciplineId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.DayOfWeek, x.StartTime, x.FacilityId });
        });

        modelBuilder.Entity<SubscriptionDisciplineUsage>(e =>
        {
            e.ToTable("SubscriptionDisciplineUsages");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Subscription).WithMany(s => s.DisciplineUsages).HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Discipline).WithMany().HasForeignKey(x => x.DisciplineId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SubscriptionId, x.DisciplineId }).IsUnique();
        });

        modelBuilder.Entity<CashRegister>(e =>
        {
            e.ToTable("CashRegisters");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.OpenedBy).HasMaxLength(80).IsRequired();
            e.Property(x => x.ClosedBy).HasMaxLength(80);
        });

        modelBuilder.Entity<CostCenter>(e =>
        {
            e.ToTable("CostCenters");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<IncomeCenter>(e =>
        {
            e.ToTable("IncomeCenters");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<LedgerEntry>(e =>
        {
            e.ToTable("LedgerEntries");
            e.HasKey(x => x.Id);
            e.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.RecordedBy).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.CashRegister).WithMany().HasForeignKey(x => x.CashRegisterId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.IncomeCenter).WithMany().HasForeignKey(x => x.IncomeCenterId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.CostCenter).WithMany().HasForeignKey(x => x.CostCenterId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<PaymentSplit>(e =>
        {
            e.ToTable("PaymentSplits");
            e.HasKey(x => x.Id);
            e.Property(x => x.ReferenceNumber).HasMaxLength(80);
            e.HasOne(x => x.LedgerEntry).WithMany(l => l.Splits).HasForeignKey(x => x.LedgerEntryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefundRecord>(e =>
        {
            e.ToTable("RefundRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(300).IsRequired();
            e.Property(x => x.ProcessedBy).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Subscription).WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.OffsettingLedgerEntry).WithMany().HasForeignKey(x => x.OffsettingLedgerEntryId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
        });

        modelBuilder.Entity<DeviceEvent>(e =>
        {
            e.ToTable("DeviceEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.BridgeId).HasMaxLength(80).IsRequired();
            e.Property(x => x.EventType).HasMaxLength(60).IsRequired();
            e.Property(x => x.CommandId).HasMaxLength(80);
            e.Property(x => x.PayloadJson).HasMaxLength(4000).IsRequired();
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<LockerZone>(e =>
        {
            e.ToTable("LockerZones");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<LockerEvent>(e =>
        {
            e.ToTable("LockerEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.BoardIp).HasMaxLength(45);
            e.Property(x => x.Actor).HasMaxLength(80).IsRequired();
            e.Property(x => x.Details).HasMaxLength(400);
            e.HasIndex(x => new { x.LockerNumber, x.CreatedAtUtc });
        });

        modelBuilder.Entity<MemberCredential>(e =>
        {
            e.ToTable("MemberCredentials");
            e.HasKey(x => x.Id);
            e.Property(x => x.CredentialValue).HasMaxLength(128).IsRequired();
            e.Property(x => x.DeviceUserId).HasMaxLength(64);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.CredentialType, x.CredentialValue });
        });

        modelBuilder.Entity<DeviceSyncJob>(e =>
        {
            e.ToTable("DeviceSyncJobs");
            e.HasKey(x => x.Id);
            e.Property(x => x.PayloadJson).HasMaxLength(4000).IsRequired();
            e.Property(x => x.ResultMessage).HasMaxLength(500);
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.DeviceId, x.Status, x.CreatedAtUtc });
        });
    }
}
