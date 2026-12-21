using ClubOS.Core.Enums;

namespace ClubOS.Core.Entities;

// ============================================================================
// 1. Multi-Discipline Subscriptions & Normalized Seance Schedules
// ============================================================================

public sealed class Discipline
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class PlanDiscipline
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public MembershipPlan? Plan { get; set; }
    public int DisciplineId { get; set; }
    public Discipline? Discipline { get; set; }
    public int SessionLimit { get; set; } = 12;
    public int? WeeklyLimit { get; set; }
}

public sealed class SessionSchedule
{
    public int Id { get; set; }
    public int? DisciplineId { get; set; }
    public Discipline? Discipline { get; set; }
    public string FacilityId { get; set; } = "MAIN_HALL";
    public string Title { get; set; } = string.Empty;
    public DayOfWeek DayOfWeek { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int Capacity { get; set; } = 40;
    public Gender AllowedGender { get; set; } = Gender.Unknown;
    public bool IsActive { get; set; } = true;
}

public sealed class SubscriptionDisciplineUsage
{
    public int Id { get; set; }
    public int SubscriptionId { get; set; }
    public MemberSubscription? Subscription { get; set; }
    public int DisciplineId { get; set; }
    public Discipline? Discipline { get; set; }
    public int SessionLimit { get; set; }
    public int UsedSessions { get; set; }
    public int? WeeklyLimit { get; set; }
    public int RemainingSessions => Math.Max(0, SessionLimit - UsedSessions);
}

// ============================================================================
// 2. Finance: Cash Registers, Split Payments, Ledger, Cost/Income Centers & Refunds
// ============================================================================

public sealed class CashRegister
{
    public int Id { get; set; }
    public string Name { get; set; } = "صندوق اصلی پذیرش";
    public bool IsOpen { get; set; } = true;
    public long OpeningBalanceIrr { get; set; }
    public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAtUtc { get; set; }
    public string OpenedBy { get; set; } = "Reception";
    public string? ClosedBy { get; set; }
}

public sealed class CostCenter
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class IncomeCenter
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class LedgerEntry
{
    public long Id { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public LedgerEntryType EntryType { get; set; } = LedgerEntryType.Payment;
    public int? CashRegisterId { get; set; }
    public CashRegister? CashRegister { get; set; }
    public int? MemberId { get; set; }
    public Member? Member { get; set; }
    public int? SubscriptionId { get; set; }
    public MemberSubscription? Subscription { get; set; }
    public int? IncomeCenterId { get; set; }
    public IncomeCenter? IncomeCenter { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }

    // Itemized fee components (IRR)
    public long ShahriehIrr { get; set; }
    public long RegistrationFeeIrr { get; set; }
    public long InsuranceFeeIrr { get; set; }
    public long LockerFeeIrr { get; set; }

    // Discount, tax & rounding
    public decimal DiscountPercent { get; set; }
    public long DiscountAmountIrr { get; set; }
    public decimal TaxRatePercent { get; set; }
    public long TaxAmountIrr { get; set; }
    public long RoundingAdjustmentIrr { get; set; }

    // Totals (double-entry friendly)
    public long NetTotalIrr { get; set; }
    public long PaidTotalIrr { get; set; }
    public long RemainingBalanceIrr { get; set; }
    public long DebitIrr { get; set; }
    public long CreditIrr { get; set; }

    public string? Notes { get; set; }
    public string RecordedBy { get; set; } = "Reception";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<PaymentSplit> Splits { get; set; } = new List<PaymentSplit>();
}

public sealed class PaymentSplit
{
    public long Id { get; set; }
    public long LedgerEntryId { get; set; }
    public LedgerEntry? LedgerEntry { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.CardPos;
    public long AmountIrr { get; set; }
    public string? ReferenceNumber { get; set; }
}

public sealed class RefundRecord
{
    public long Id { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public int SubscriptionId { get; set; }
    public MemberSubscription? Subscription { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public long OffsettingLedgerEntryId { get; set; }
    public LedgerEntry? OffsettingLedgerEntry { get; set; }
    public long RefundAmountIrr { get; set; }
    public PaymentMethod RefundMethod { get; set; } = PaymentMethod.BankTransfer;
    public string Reason { get; set; } = "انصراف عضو";
    public string ProcessedBy { get; set; } = "Manager";
    public DateTime RefundedAtUtc { get; set; } = DateTime.UtcNow;
}

// ============================================================================
// 3. Hardware Bridge, Smart Locker Zones/Events & Biometric/RFID Credentials
// ============================================================================

public sealed class DeviceEvent
{
    public long Id { get; set; }
    public int? DeviceId { get; set; }
    public HardwareDevice? Device { get; set; }
    public string BridgeId { get; set; } = "local-bridge-01";
    public string EventType { get; set; } = string.Empty; // heartbeat, command_queued, command_ack, command_timeout, scan, lcd_display
    public string? CommandId { get; set; }
    public BridgeCommandStatus Status { get; set; } = BridgeCommandStatus.Acknowledged;
    public string PayloadJson { get; set; } = "{}";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class LockerZone
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Gender AllowedGender { get; set; } = Gender.Unknown;
    public int StartNumber { get; set; }
    public int EndNumber { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class LockerEvent
{
    public long Id { get; set; }
    public int LockerNumber { get; set; }
    public int? MemberId { get; set; }
    public LockerEventType EventType { get; set; }
    public string? BoardIp { get; set; }
    public int AttemptsUsed { get; set; }
    public long ElapsedMs { get; set; }
    public bool WasDebounced { get; set; }
    public string Actor { get; set; } = "Reception";
    public string? Details { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class MemberCredential
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public CredentialType CredentialType { get; set; } = CredentialType.Rfid;
    public string CredentialValue { get; set; } = string.Empty;
    public string? DeviceUserId { get; set; }
    public int? DeviceId { get; set; }
    public HardwareDevice? Device { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class DeviceSyncJob
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public HardwareDevice? Device { get; set; }
    public int? MemberId { get; set; }
    public Member? Member { get; set; }
    public DeviceSyncAction Action { get; set; } = DeviceSyncAction.PushUser;
    public DeviceSyncStatus Status { get; set; } = DeviceSyncStatus.Pending;
    public string PayloadJson { get; set; } = "{}";
    public string? ResultMessage { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}
