using ClubOS.Core.Enums;

namespace ClubOS.Application.DTOs;

// 1. Multi-Discipline Plans & Subscriptions
public sealed record PlanDisciplineInput(int DisciplineId, int SessionLimit, int? WeeklyLimit = null);

public sealed record CreateMultiSportPlanRequest(
    string Title,
    int DurationDays,
    long PriceIrr,
    int? WeeklyLimit,
    long MinPaymentIrr,
    IReadOnlyList<PlanDisciplineInput> Disciplines);

public sealed record SessionScheduleInput(
    int? DisciplineId,
    string FacilityId,
    string Title,
    DayOfWeek DayOfWeek,
    string StartTime, // HH:mm
    string EndTime,   // HH:mm
    int Capacity,
    Gender AllowedGender = Gender.Unknown);

public sealed record EnrollSubscriptionRequest(
    int MemberId,
    int PlanId,
    int AdditionalDays = 0,
    decimal DiscountPercent = 0m,
    long DiscountFixedIrr = 0,
    long PaidAmountIrr = 0,
    PaymentMethod PaymentMethod = PaymentMethod.CardPos,
    DateTime? StartDateUtc = null);

public sealed record SubscriptionCheckInResult(
    bool Allowed,
    string Message,
    int? SubscriptionId = null,
    int? RemainingSessionsTotal = null,
    int? RemainingDisciplineSessions = null,
    int? WeeklyUsedCount = null,
    int? WeeklyLimit = null,
    bool IsLastSession = false,
    string? MemberNumber = null,
    string? LockerLabel = null,
    string? DisplayMessage = null);

// 2. Finance Split Payments, Refunds & Daily Close
public sealed record PaymentSplitInput(PaymentMethod Method, long AmountIrr, string? ReferenceNumber = null);

public sealed record RecordSplitPaymentRequest(
    string IdempotencyKey,
    int? MemberId,
    int? SubscriptionId,
    int? CashRegisterId,
    int? IncomeCenterId,
    long ShahriehIrr,
    long RegistrationFeeIrr = 0,
    long InsuranceFeeIrr = 0,
    long LockerFeeIrr = 0,
    decimal DiscountPercent = 0m,
    long DiscountFixedIrr = 0,
    decimal TaxRatePercent = 0m,
    long RoundingStepIrr = 0,
    IReadOnlyList<PaymentSplitInput>? Splits = null,
    string? Notes = null,
    string RecordedBy = "Reception");

public sealed record SplitPaymentResult(
    bool Succeeded,
    bool WasIdempotentReplay,
    long LedgerEntryId,
    long GrossIrr,
    long DiscountAmountIrr,
    long TaxAmountIrr,
    long RoundingAdjustmentIrr,
    long NetTotalIrr,
    long PaidTotalIrr,
    long RemainingBalanceIrr,
    string Message);

public sealed record RefundSubscriptionRequest(
    string IdempotencyKey,
    int SubscriptionId,
    long RefundAmountIrr,
    PaymentMethod RefundMethod,
    string Reason,
    bool DeactivateSubscription = true,
    string ProcessedBy = "Manager");

public sealed record RefundResult(
    bool Succeeded,
    bool WasIdempotentReplay,
    long RefundRecordId,
    long OffsettingLedgerEntryId,
    long RefundAmountIrr,
    SubscriptionStatus NewSubscriptionStatus,
    string Message);

public sealed record MethodBreakdownDto(PaymentMethod Method, string Label, long TotalIrr, int Count);

public sealed record DailyCloseReportDto(
    string DateShamsi,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    long GrossReceiptsIrr,
    long TotalDiscountsIrr,
    long TotalTaxIrr,
    long TotalRefundsIrr,
    long NetCashFlowIrr,
    int PaymentCount,
    int RefundCount,
    IReadOnlyList<MethodBreakdownDto> SplitBreakdown);

// 3. Hardware Bridge, Smart Lockers & Biometrics/LCD
public sealed record BridgeHeartbeatRequest(
    string BridgeId,
    int? DeviceId,
    string? FirmwareVersion = null,
    int? LatencyMs = null,
    bool IsOnline = true);

public sealed record BridgeCommandRequest(
    int DeviceId,
    string CommandType,
    string PayloadJson = "{}",
    int TimeoutMs = 3000);

public sealed record BridgeCommandSnapshot(
    string CommandId,
    int DeviceId,
    string CommandType,
    string PayloadJson,
    BridgeCommandStatus Status,
    string? AckMessage,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record CreateCredentialRequest(
    int MemberId,
    CredentialType CredentialType,
    string CredentialValue,
    string? DeviceUserId = null,
    int? DeviceId = null);

public sealed record CreateDeviceSyncJobRequest(
    int DeviceId,
    DeviceSyncAction Action,
    int? MemberId = null,
    string? PayloadJson = null);

public sealed record LcdDisplayCommandRequest(
    int DeviceId,
    string MemberName,
    int RemainingSessions,
    int? LockerNumber = null,
    string? CustomLine = null,
    string? MemberNumber = null,
    string? LockerLabel = null);
