using ClubOS.Application.DTOs;
using ClubOS.Core.Entities;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Services;

namespace ClubOS.Application.Services;

public interface IReceptionService
{
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LockerTileDto>> GetAllLockerTilesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemberListItemDto>> SearchMembersAsync(string? query, int maxRows = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MembershipPlan>> GetMembershipPlansAsync(CancellationToken cancellationToken = default);
    Task<MemberFileDto?> GetMemberFileAsync(int memberId, CancellationToken cancellationToken = default);
    Task<Member> CreateMemberAsync(CreateMemberRequest request, CancellationToken cancellationToken = default);
    Task<bool> UpdateMemberInsuranceAsync(int memberId, bool hasInsurance, DateTime? insuranceStartDate, CancellationToken cancellationToken = default);
    Task<Member?> FindMemberByFingerprintIdAsync(int terminalFingerprintId, CancellationToken cancellationToken = default);
    Task<Member?> FindMemberByCardNumberAsync(string cardNumber, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemberFingerprintDto>> GetMemberFingerprintsAsync(int memberId, CancellationToken cancellationToken = default);
    Task<MemberFingerprintDto> EnrollMemberFingerprintAsync(int memberId, FingerprintEnrollmentInput input, CancellationToken cancellationToken = default);
    Task<bool> RemoveMemberFingerprintAsync(int memberId, int slotIndex, CancellationToken cancellationToken = default);
    Task<int> GetNextAvailableFingerprintIdAsync(CancellationToken cancellationToken = default);
    Task<AccessScanOutcomeDto> ProcessAccessScanAsync(AccessScanEvent scan, int lockerTerminalPort = 43102, CancellationToken cancellationToken = default);
    Task<MemberSubscription> AssignSubscriptionAsync(AssignSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<DebtSettlementResult> SettleMemberDebtAsync(SettleDebtRequest request, CancellationToken cancellationToken = default);
    Task<GraceExtensionRecord> GrantGraceExtensionAsync(GrantGraceExtensionRequest request, CancellationToken cancellationToken = default);
    Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, CancellationToken cancellationToken = default);
    Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, bool allowDisabledOverride, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> CheckInMemberToLockerAsync(int lockerNumber, int memberId, CancellationToken cancellationToken = default);
    Task<bool> CheckOutLockerAsync(int lockerNumber, CancellationToken cancellationToken = default);
    Task<bool> SetLockerEnabledAsync(int lockerNumber, bool isEnabled, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<int>> GetReservableLockerNumbersAsync(int? currentMemberId = null, CancellationToken cancellationToken = default);
    Task<bool> AssignReservedLockerAsync(int memberId, int lockerNumber, CancellationToken cancellationToken = default);
    Task<bool> ClearReservedLockerAsync(int memberId, CancellationToken cancellationToken = default);
    Task<bool> ReleaseLockerAsync(int lockerNumber, string reason = "ManualRelease", CancellationToken cancellationToken = default);
    Task<int> ReleaseAllOccupiedLockersAsync(string reason = "BulkManualRelease", CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LongOccupiedLockerDto>> GetLongOccupiedLockersAsync(int thresholdHours = 8, CancellationToken cancellationToken = default);
    Task<LongOccupiedCloseResultDto> CloseLongOccupiedLockersAsync(
        IReadOnlyCollection<int>? lockerNumbers = null,
        int thresholdHours = 8,
        string reason = "LongOccupiedAutoRelease",
        CancellationToken cancellationToken = default);

    // Undo Stack (max 20 operations)
    Task<IReadOnlyList<UndoStackItem>> GetUndoStackAsync(CancellationToken cancellationToken = default);
    Task<(bool Success, string? Message, UndoStackItem? UndoneItem)> UndoLastAsync(CancellationToken cancellationToken = default);
}

public interface IBrandSettingsService
{
    Task<BrandProfile> GetBrandProfileAsync(CancellationToken cancellationToken = default);
    Task<BrandProfile> SaveBrandProfileAsync(BrandProfileUpdateRequest request, CancellationToken cancellationToken = default);
}
