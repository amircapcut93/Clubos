using ClubOS.Core.Enums;

namespace ClubOS.Core.Entities;

public sealed class BrandProfile
{
    public int Id { get; set; }
    public string ClubName { get; set; } = "ALPHA FITNESS GYM";
    public string Subtitle { get; set; } = "باشگاه بدنسازی آلفا • سامانه هوشمند مدیریت اعضا و کمدها";
    public string PrimaryAccentHex { get; set; } = "#00E5A0";
    public string SecondaryAccentHex { get; set; } = "#38BDF8";
    public bool IsDarkModeDefault { get; set; } = true;
    public string ActiveSkinKey { get; set; } = "alpha-dark";
    public string? LogoFilePath { get; set; } = "branding/alpha-logo.svg";
    public string ReceiptFooterText { get; set; } = "ALPHA FITNESS GYM (@alpha_gymmmm) • با آرزوی سلامتی و تمرین پرانرژی";
    public int DefaultLockerOpenSeconds { get; set; } = 30;
    public int OverdueLockerAlertHours { get; set; } = 4;
    public int DoubleScanCooldownSeconds { get; set; } = 120;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Member
{
    public int Id { get; set; }
    public int? LegacyMemberId { get; set; }
    public string MemberCode { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public string? NationalCode { get; set; }
    public string? PhoneNumber { get; set; }
    public Gender Gender { get; set; } = Gender.Male;
    public DateTime? BirthDate { get; set; }
    public string? PhotoFilePath { get; set; }
    public string? CardNumber { get; set; }
    public int? FingerprintSlotId { get; set; }
    public byte[]? FingerprintTemplate { get; set; }
    public MemberStatus Status { get; set; } = MemberStatus.Active;
    public bool HasInsurance { get; set; }
    public DateTime? InsuranceStartDate { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<MemberSubscription> Subscriptions { get; set; } = new List<MemberSubscription>();
    public ICollection<AttendanceRecord> Attendances { get; set; } = new List<AttendanceRecord>();
    public ICollection<LockerAssignment> LockerAssignments { get; set; } = new List<LockerAssignment>();
    public ICollection<PaymentTransaction> Payments { get; set; } = new List<PaymentTransaction>();
    public ICollection<GraceExtensionRecord> GraceExtensions { get; set; } = new List<GraceExtensionRecord>();
    public ICollection<MemberFingerprint> Fingerprints { get; set; } = new List<MemberFingerprint>();
}

public sealed class MemberFingerprint
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public int SlotIndex { get; set; } // 1, 2, or 3
    public string FingerLabel { get; set; } = "انگشت اول";
    public int? TerminalFingerprintId { get; set; }
    public byte[]? TemplateBytes { get; set; }
    public DateTime EnrolledAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class GraceExtensionRecord
{
    public long Id { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public int? SubscriptionId { get; set; }
    public MemberSubscription? Subscription { get; set; }
    public int DaysAdded { get; set; }
    public int SessionsAdded { get; set; }
    public DateTime PreviousEndDate { get; set; }
    public DateTime NewEndDate { get; set; }
    public string Reason { get; set; } = "مهلت موقت پرداخت شهریه";
    public string GrantedBy { get; set; } = "Reception";
    public DateTime GrantedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsSettled { get; set; }
    public DateTime? SettledAtUtc { get; set; }
}

public sealed class MembershipPlan
{
    public int Id { get; set; }
    public int? LegacyPlanId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int DurationDays { get; set; } = 30;
    public int TotalSessions { get; set; } = 12;
    public bool AllowsUnlimitedSessions { get; set; }
    public long PriceIrr { get; set; }
    public int? WeeklyLimit { get; set; }
    public long MinPaymentIrr { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<PlanDiscipline> PlanDisciplines { get; set; } = new List<PlanDiscipline>();
}

public sealed class Coach
{
    public int Id { get; set; }
    public int? LegacyCoachId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public decimal CommissionPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class MemberSubscription
{
    public int Id { get; set; }
    public int? LegacyFeeId { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public int? PlanId { get; set; }
    public MembershipPlan? Plan { get; set; }
    public int? CoachId { get; set; }
    public Coach? Coach { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int AdditionalDays { get; set; }
    public int? WeeklyLimit { get; set; }
    public int TotalSessions { get; set; }
    public int UsedSessions { get; set; }
    public int RemainingSessions => Math.Max(0, TotalSessions - UsedSessions);
    public long TotalAmountIrr { get; set; }
    public long PaidAmountIrr { get; set; }
    public long DiscountIrr { get; set; }
    public long DebtAmountIrr => Math.Max(0, TotalAmountIrr - DiscountIrr - PaidAmountIrr);
    public long CoachCommissionAmountIrr { get; set; }
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<SubscriptionDisciplineUsage> DisciplineUsages { get; set; } = new List<SubscriptionDisciplineUsage>();
}

public sealed class AttendanceRecord
{
    public long Id { get; set; }
    public long? LegacyEntranceId { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public int? SubscriptionId { get; set; }
    public MemberSubscription? Subscription { get; set; }
    public int? DisciplineId { get; set; }
    public Discipline? Discipline { get; set; }
    public int? DeviceId { get; set; }
    public int? LockerNumber { get; set; }
    public DateTime EnteredAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExitedAtUtc { get; set; }
    public AttendanceDirection Direction { get; set; } = AttendanceDirection.Entry;
    public bool IsBlocked { get; set; }
    public string? BlockReason { get; set; }
    public int? RemainingSessionsSnapshot { get; set; }
}

public sealed class UndoOperation
{
    public int Id { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }
    public string SnapshotJson { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsReverted { get; set; }
}
