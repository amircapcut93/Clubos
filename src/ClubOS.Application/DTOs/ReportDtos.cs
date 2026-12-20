namespace ClubOS.Application.DTOs;

public enum ReportPeriod
{
    Today = 1,
    Last7Days = 2,
    Last30Days = 3,
    Last6Months = 4,
    ThisYear = 5
}

public sealed record ChartPointDto(
    string Label,
    double Value,
    string FormattedValue,
    string? SubLabel = null);

public sealed record DonutSliceDto(
    string Label,
    double Value,
    double Percent,
    string ColorHex,
    string FormattedValue);

public sealed record BoardUsageItemDto(
    string BoardName,
    string BoardIp,
    int ActiveLockers,
    int TotalOpens,
    double UtilizationPercent);

public sealed record AttentionMemberDto(
    int MemberId,
    string FullName,
    string MemberCode,
    string IssueLabel,
    string IssueDetail,
    bool IsCritical);

public sealed record ComprehensiveReportDto(
    ReportPeriod Period,
    bool IsSampleData,
    long TotalRevenueIrr,
    double RevenueGrowthPercent,
    int TotalAttendances,
    int AverageDailyAttendances,
    string PeakHourLabel,
    int ActiveMembersCount,
    int ExpiringSoonCount,
    double LockerUtilizationPercent,
    int UnsettledGraceCount,
    long TotalDebtIrr,
    IReadOnlyList<ChartPointDto> RevenueTrend,
    IReadOnlyList<ChartPointDto> HourlyTraffic,
    IReadOnlyList<DonutSliceDto> PaymentMethodSlices,
    IReadOnlyList<DonutSliceDto> MemberStatusSlices,
    IReadOnlyList<BoardUsageItemDto> BoardUsages,
    IReadOnlyList<AttentionMemberDto> AttentionMembers,
    long TotalDiscountIrr = 0,
    int ActiveInsuranceCount = 0,
    int ExpiringInsuranceSoonCount = 0,
    int ExpiredOrMissingInsuranceCount = 0,
    int ReservedLockersCount = 0,
    int DisabledLockersCount = 0,
    int TotalGraceDaysGranted = 0,
    IReadOnlyList<DonutSliceDto>? SportPlanSlices = null,
    IReadOnlyList<DonutSliceDto>? InsuranceStatusSlices = null);

public sealed record MemberAttendanceHistoryItemDto(
    DateTime EnteredAtUtc,
    DateTime? ExitedAtUtc,
    int? DurationMinutes,
    int? LockerNumber,
    bool IsBlocked);

public sealed record MemberGraphicalReportDto(
    int MemberId,
    bool IsSamplePreview,
    string FullName,
    string MemberCode,
    string? PhoneNumber,
    DateTime RegisteredAtUtc,
    int FingerprintsCount,
    int? ReservedLockerNumber,
    bool HasInsurance,
    DateTime? InsuranceStartDate,
    string CurrentStatusLabel,
    int TotalAttendances,
    int ThisMonthAttendances,
    int AverageDurationMinutes,
    long TotalPaidIrr,
    long TotalDebtIrr,
    int TotalGraceDays,
    int SubscriptionsCount,
    IReadOnlyList<ChartPointDto> MonthlyAttendances,
    IReadOnlyList<ChartPointDto> WeekdayPattern,
    IReadOnlyList<SubscriptionItemDto> Subscriptions,
    IReadOnlyList<GraceExtensionItemDto> GraceExtensions,
    IReadOnlyList<MemberAttendanceHistoryItemDto> Attendances,
    long TotalDiscountIrr = 0,
    IReadOnlyList<ChartPointDto>? LockerDistribution = null);
