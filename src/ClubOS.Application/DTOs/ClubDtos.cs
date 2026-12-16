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
    DateTime? EnteredAtUtc,
    DateTime? ExitedAtUtc,
    bool IsOverdue);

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
    long DebtAmountIrr);

public sealed record CreateMemberRequest(
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? NationalCode,
    string? CardNumber,
    Gender Gender,
    string? Notes);

public sealed record BrandProfileUpdateRequest(
    string ClubName,
    string Subtitle,
    string PrimaryAccentHex,
    string SecondaryAccentHex,
    bool IsDarkModeDefault,
    string ReceiptFooterText,
    int DefaultLockerOpenSeconds,
    int OverdueLockerAlertHours,
    int DoubleScanCooldownSeconds);
