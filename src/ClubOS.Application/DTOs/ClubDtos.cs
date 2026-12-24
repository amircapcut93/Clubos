using ClubOS.Core.Enums;

namespace ClubOS.Application.DTOs;

public sealed record DashboardSummaryDto(
    int ActiveMembersCount,
    int TodayEntriesCount,
    int OccupiedLockersCount,
    int TotalEnabledLockersCount,
    int OverdueLockersCount,
    int ExpiringSoonMembersCount,
    long TodayRevenueIrr,
    int OnlineBoardsCount,
    int TotalBoardsCount,
    IReadOnlyList<RecentAttendanceItemDto> RecentAttendances,
    IReadOnlyList<LockerTileDto> LockerTiles);

public sealed record RecentAttendanceItemDto(
    long AttendanceId,
    string MemberCode,
    string MemberFullName,
    int? LockerNumber,
    int? RemainingSessions,
    DateTime EnteredAtUtc,
    DateTime? ExitedAtUtc,
    AttendanceDirection Direction,
    bool IsBlocked,
    string? BlockReason);

public sealed record LockerTileDto(
    int LockerId,
    int LockerNumber,
    string BoardIp,
    int BoardPortZeroBased,
    bool IsEnabled,
    LockerState State,
    int? AssignedMemberId,
    string? AssignedMemberName,
    int? ReservedForMemberId,
    string? ReservedForMemberName,
    DateTime? EnteredAtUtc,
    DateTime? ExitedAtUtc,
    bool IsOverdue);

public sealed record LongOccupiedLockerDto(
    int LockerId,
    int LockerNumber,
    string BoardIp,
    int BoardPortZeroBased,
    int AssignedMemberId,
    string AssignedMemberName,
    DateTime EnteredAtUtc,
    double HoursOccupied,
    bool IsOverdue);

public sealed record LongOccupiedCloseFailureDto(
    int LockerNumber,
    string Reason);

public sealed record LongOccupiedCloseResultDto(
    IReadOnlyList<int> ClosedLockerNumbers,
    IReadOnlyList<LongOccupiedCloseFailureDto> Failed);

public sealed record MemberListItemDto(
    int Id,
    string MemberCode,
    string FullName,
    string? PhoneNumber,
    string? CardNumber,
    bool HasFingerprint,
    MemberStatus Status,
    int RemainingSessions,
    DateTime? SubscriptionEndDate,
    bool IsSubscriptionExpired,
    bool HasActiveGraceExtension,
    int TotalGraceDaysTaken,
    int UnsettledGraceCount,
    long DebtAmountIrr,
    int? ReservedLockerNumber = null,
    bool HasInsurance = false,
    DateTime? InsuranceStartDate = null,
    long TotalDiscountIrr = 0,
    Gender Gender = Gender.Male,
    string? ActivePlanTitle = null,
    int TotalSessions = 26,
    long TotalPaidIrr = 0,
    int FingerprintsCount = 0);

public sealed record GraceExtensionItemDto(
    long Id,
    int DaysAdded,
    int SessionsAdded,
    DateTime PreviousEndDate,
    DateTime NewEndDate,
    string Reason,
    string GrantedBy,
    DateTime GrantedAtUtc,
    bool IsSettled,
    DateTime? SettledAtUtc);

public sealed record SubscriptionItemDto(
    int Id,
    string PlanTitle,
    DateTime StartDate,
    DateTime EndDate,
    int TotalSessions,
    int UsedSessions,
    int RemainingSessions,
    long TotalAmountIrr,
    long PaidAmountIrr,
    long DebtAmountIrr,
    SubscriptionStatus Status,
    long DiscountIrr = 0);

public sealed record MemberFileDto(
    int Id,
    string MemberCode,
    string FullName,
    string? PhoneNumber,
    string? NationalCode,
    string? CardNumber,
    Gender Gender,
    MemberStatus Status,
    string? Notes,
    bool IsSubscriptionExpired,
    bool HasActiveGraceExtension,
    int TotalGraceDaysTaken,
    int UnsettledGraceCount,
    int? ReservedLockerNumber,
    long TotalDebtIrr,
    bool HasInsurance,
    DateTime? InsuranceStartDate,
    IReadOnlyList<SubscriptionItemDto> Subscriptions,
    IReadOnlyList<GraceExtensionItemDto> GraceExtensions,
    IReadOnlyList<RecentAttendanceItemDto> RecentAttendances,
    long TotalDiscountIrr = 0);

public sealed record FingerprintEnrollmentInput(
    int SlotIndex,
    string FingerLabel,
    int? TerminalFingerprintId = null,
    byte[]? TemplateBytes = null);

public sealed record MemberFingerprintDto(
    int SlotIndex,
    string FingerLabel,
    int? TerminalFingerprintId,
    bool HasTemplate,
    DateTime EnrolledAtUtc);

public sealed record CreateMemberRequest(
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? NationalCode,
    string? CardNumber,
    Gender Gender,
    string? Notes,
    IReadOnlyList<FingerprintEnrollmentInput>? Fingerprints = null,
    bool HasInsurance = false,
    DateTime? InsuranceStartDate = null);

public sealed record AssignSubscriptionRequest(
    int MemberId,
    int PlanId,
    long PaidAmountIrr,
    long DiscountIrr,
    PaymentMethod Method,
    long ExtraFeeIrr = 0,
    string? ExtraFeeLabel = null,
    string? IdempotencyKey = null,
    string? OperatorName = null,
    int? SessionsOverride = null,
    int ExtraDays = 0);

public sealed record GrantGraceExtensionRequest(
    int MemberId,
    int DaysAdded,
    int SessionsAdded = 0,
    string? Reason = null,
    string? OperatorName = null);

public sealed record SettleDebtRequest(
    int MemberId,
    long AmountIrr,
    PaymentMethod Method,
    string? Note = null,
    string? IdempotencyKey = null,
    string? OperatorName = null);

public sealed record DebtSettlementResult(
    bool Succeeded,
    long AppliedAmountIrr,
    long RemainingDebtIrr,
    string? Message = null);

public sealed record BrandProfileUpdateRequest(
    string ClubName,
    string Subtitle,
    string PrimaryAccentHex,
    string SecondaryAccentHex,
    bool IsDarkModeDefault,
    string ReceiptFooterText,
    int DefaultLockerOpenSeconds,
    int OverdueLockerAlertHours,
    int DoubleScanCooldownSeconds,
    string? LogoFilePath = null,
    string? ActiveSkinKey = null);

public sealed record AccessScanOutcomeDto(
    ClubOS.Core.Interfaces.AccessDecisionResponse Decision,
    int? MemberId,
    string MemberCode,
    string FullName,
    string? PhoneNumber,
    string PlanTitle,
    int RemainingSessions,
    int TotalSessions,
    DateTime SubscriptionStartDate,
    DateTime SubscriptionEndDate,
    long DebtAmountIrr,
    int TotalGraceDaysHistory,
    bool IsGraceActive,
    string StatusHeadline,
    string TerminalName,
    int FingerprintSlotId);
