using ClubOS.Application.DTOs;
using ClubOS.Core.Entities;
using ClubOS.Core.Interfaces;

namespace ClubOS.Application.Services;

public interface IReceptionService
{
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemberListItemDto>> SearchMembersAsync(string? query, int maxRows = 50, CancellationToken cancellationToken = default);
    Task<Member> CreateMemberAsync(CreateMemberRequest request, CancellationToken cancellationToken = default);
    Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, CancellationToken cancellationToken = default);
    Task<bool> ReleaseLockerAsync(int lockerNumber, string reason = "ManualRelease", CancellationToken cancellationToken = default);
    Task<int> ReleaseAllOccupiedLockersAsync(string reason = "BulkManualRelease", CancellationToken cancellationToken = default);
}

public interface IBrandSettingsService
{
    Task<BrandProfile> GetBrandProfileAsync(CancellationToken cancellationToken = default);
    Task<BrandProfile> SaveBrandProfileAsync(BrandProfileUpdateRequest request, CancellationToken cancellationToken = default);
}
