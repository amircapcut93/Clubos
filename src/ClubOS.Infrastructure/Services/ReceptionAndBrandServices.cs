using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Services;

public sealed class ReceptionService : IReceptionService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly ILockerController _lockerController;

    public ReceptionService(
        IDbContextFactory<ClubOsDbContext> dbFactory,
        ILockerController lockerController)
    {
        _dbFactory = dbFactory;
        _lockerController = lockerController;
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var overdueHours = brand?.OverdueLockerAlertHours ?? 4;

        var todayUtcStart = DateTime.UtcNow.Date;
        var soonCutoff = DateTime.UtcNow.Date.AddDays(5);
        var overdueThreshold = DateTime.UtcNow.AddHours(-overdueHours);

        var activeMembers = await db.Members.CountAsync(m => m.Status == MemberStatus.Active, cancellationToken).ConfigureAwait(false);
        var todayEntries = await db.AttendanceRecords.CountAsync(a => a.EnteredAtUtc >= todayUtcStart && !a.IsBlocked, cancellationToken).ConfigureAwait(false);
        var todayRevenue = await db.PaymentTransactions
            .Where(p => p.PaidAtUtc >= todayUtcStart && p.Category != PaymentCategory.Expense && p.Category != PaymentCategory.Refund)
            .SumAsync(p => (long?)p.AmountIrr, cancellationToken).ConfigureAwait(false) ?? 0L;

        var expiringSoon = await db.MemberSubscriptions
            .CountAsync(s => s.Status == SubscriptionStatus.Active && s.EndDate >= todayUtcStart && s.EndDate <= soonCutoff, cancellationToken)
            .ConfigureAwait(false);

        var boards = await db.LockerBoards.AsNoTracking().OrderBy(b => b.IpAddress).ToListAsync(cancellationToken).ConfigureAwait(false);
        var lockers = await db.Lockers
            .AsNoTracking()
            .Include(l => l.Board)
            .OrderBy(l => l.LockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeAssignments = await db.LockerAssignments
            .AsNoTracking()
            .Include(a => a.Member)
            .Where(a => a.IsActive)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeByLockerId = activeAssignments
            .GroupBy(a => a.LockerId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.AssignedAtUtc).First());

        var lockerTiles = new List<LockerTileDto>(lockers.Count);
        var occupiedCount = 0;
        var overdueCount = 0;

        foreach (var locker in lockers)
        {
            var hasActive = activeByLockerId.TryGetValue(locker.Id, out var assignment);
            var isOverdue = hasActive && assignment!.AssignedAtUtc <= overdueThreshold;

            LockerState state;
            if (!locker.IsEnabled)
            {
                state = LockerState.Disabled;
            }
            else if (locker.IsMaintenance)
            {
                state = LockerState.Maintenance;
            }
            else if (hasActive)
            {
                occupiedCount++;
                if (isOverdue)
                {
                    overdueCount++;
                    state = LockerState.Overdue;
                }
                else
                {
                    state = LockerState.Occupied;
                }
            }
            else
            {
                state = LockerState.Available;
            }

            lockerTiles.Add(new LockerTileDto(
                locker.Id,
                locker.LockerNumber,
                locker.Board?.IpAddress ?? "-",
                locker.BoardPortZeroBased,
                state,
                assignment?.Member?.FullName,
                assignment?.AssignedAtUtc,
                isOverdue));
        }

        var recentAttendances = await db.AttendanceRecords
            .AsNoTracking()
            .Include(a => a.Member)
            .OrderByDescending(a => a.EnteredAtUtc)
            .Take(12)
            .Select(a => new RecentAttendanceItemDto(
                a.Id,
                a.Member != null ? a.Member.MemberCode : "-",
                a.Member != null ? (a.Member.FirstName + " " + a.Member.LastName) : "نامشخص",
                a.LockerNumber,
                a.RemainingSessionsSnapshot,
                a.EnteredAtUtc,
                a.Direction,
                a.IsBlocked,
                a.BlockReason))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new DashboardSummaryDto(
            ActiveMembersCount: activeMembers,
            TodayEntriesCount: todayEntries,
            OccupiedLockersCount: occupiedCount,
            TotalEnabledLockersCount: lockers.Count(l => l.IsEnabled),
            OverdueLockersCount: overdueCount,
            ExpiringSoonMembersCount: expiringSoon,
            TodayRevenueIrr: todayRevenue,
            OnlineBoardsCount: boards.Count(b => b.LastPingMs.HasValue && b.PacketLossPercent < 100),
            TotalBoardsCount: boards.Count,
            RecentAttendances: recentAttendances,
            LockerTiles: lockerTiles);
    }

    public async Task<IReadOnlyList<MemberListItemDto>> SearchMembersAsync(string? query, int maxRows = 50, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var membersQuery = db.Members.AsNoTracking().Include(m => m.Subscriptions).AsQueryable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            membersQuery = membersQuery.Where(m =>
                m.FirstName.Contains(term) ||
                m.LastName.Contains(term) ||
                m.MemberCode.Contains(term) ||
                (m.PhoneNumber != null && m.PhoneNumber.Contains(term)) ||
                (m.CardNumber != null && m.CardNumber.Contains(term)));
        }

        var members = await membersQuery
            .OrderByDescending(m => m.Id)
            .Take(Math.Clamp(maxRows, 1, 200))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return members.Select(m =>
        {
            var activeSub = m.Subscriptions
                .Where(s => s.Status == SubscriptionStatus.Active)
                .OrderByDescending(s => s.EndDate)
                .FirstOrDefault();

            var totalDebt = m.Subscriptions.Sum(s => s.DebtAmountIrr);

            return new MemberListItemDto(
                m.Id,
                m.MemberCode,
                m.FullName,
                m.PhoneNumber,
                m.CardNumber,
                m.FingerprintSlotId.HasValue || (m.FingerprintTemplate is { Length: > 0 }),
                m.Status,
                activeSub?.RemainingSessions ?? 0,
                activeSub?.EndDate,
                totalDebt);
        }).ToList();
    }

    public async Task<Member> CreateMemberAsync(CreateMemberRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.FirstName) || string.IsNullOrWhiteSpace(request.LastName))
        {
            throw new ArgumentException("نام و نام خانوادگی عضو الزامی است.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var maxId = await db.Members.MaxAsync(m => (int?)m.Id, cancellationToken).ConfigureAwait(false) ?? 1000;
        var member = new Member
        {
            MemberCode = $"M-{maxId + 1:D5}",
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            NationalCode = string.IsNullOrWhiteSpace(request.NationalCode) ? null : request.NationalCode.Trim(),
            CardNumber = string.IsNullOrWhiteSpace(request.CardNumber) ? null : request.CardNumber.Trim(),
            Gender = request.Gender,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            Status = MemberStatus.Active,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        db.Members.Add(member);
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Members",
            Action = "MemberCreated",
            Details = $"عضو جدید ثبت شد: {member.MemberCode} ({member.FullName})"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return member;
    }

    public async Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var locker = await db.Lockers
            .AsNoTracking()
            .Include(l => l.Board)
            .FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, cancellationToken).ConfigureAwait(false);

        if (locker is null || locker.Board is null)
        {
            return new LockerCommandResult(false, lockerNumber, "-", -1, 0, 0, false, $"کمد شماره {lockerNumber} در جدول نگاشت یافت نشد.");
        }

        if (!locker.IsEnabled || locker.IsMaintenance)
        {
            return new LockerCommandResult(false, lockerNumber, locker.Board.IpAddress, locker.BoardPortZeroBased, 0, 0, false, $"کمد شماره {lockerNumber} غیرفعال یا در حالت تعمیر است.");
        }

        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var durationMs = (brand?.DefaultLockerOpenSeconds ?? 30) * 1000;

        var result = await _lockerController.OpenLockerAsync(
            locker.LockerNumber,
            locker.Board.IpAddress,
            locker.BoardPortZeroBased,
            durationMs,
            cancellationToken).ConfigureAwait(false);

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = result.Succeeded ? "OpenRequested" : "OpenFailed",
            Details = $"کمد {lockerNumber} ({locker.Board.IpAddress} پورت {locker.BoardPortZeroBased}) | تلاش: {result.AttemptsUsed} | زمان: {result.ElapsedMs}ms | {result.ErrorMessage ?? "OK"}"
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<bool> ReleaseLockerAsync(int lockerNumber, string reason = "ManualRelease", CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var active = await db.LockerAssignments
            .Include(a => a.Locker)
            .Where(a => a.IsActive && a.Locker != null && a.Locker.LockerNumber == lockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (active.Count == 0)
        {
            return false;
        }

        foreach (var item in active)
        {
            item.IsActive = false;
            item.ReleasedAtUtc = DateTime.UtcNow;
            item.ReleaseReason = reason;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = "LockerReleased",
            Details = $"کمد {lockerNumber} آزاد شد ({reason})."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<int> ReleaseAllOccupiedLockersAsync(string reason = "BulkManualRelease", CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var active = await db.LockerAssignments.Where(a => a.IsActive).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var item in active)
        {
            item.IsActive = false;
            item.ReleasedAtUtc = DateTime.UtcNow;
            item.ReleaseReason = reason;
        }

        if (active.Count > 0)
        {
            db.AuditLogs.Add(new AuditLog
            {
                Category = "Locker",
                Action = "AllLockersReleased",
                Details = $"تعداد {active.Count} کمد به‌صورت گروهی آزاد شد."
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return active.Count;
    }
}

public sealed class BrandSettingsService : IBrandSettingsService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;

    public BrandSettingsService(IDbContextFactory<ClubOsDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<BrandProfile> GetBrandProfileAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var profile = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return profile ?? new BrandProfile();
    }

    public async Task<BrandProfile> SaveBrandProfileAsync(BrandProfileUpdateRequest request, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var profile = await db.BrandProfiles.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            profile = new BrandProfile();
            db.BrandProfiles.Add(profile);
        }

        profile.ClubName = string.IsNullOrWhiteSpace(request.ClubName) ? "باشگاه اختصاصی ClubOS" : request.ClubName.Trim();
        profile.Subtitle = request.Subtitle.Trim();
        profile.PrimaryAccentHex = string.IsNullOrWhiteSpace(request.PrimaryAccentHex) ? "#00E5A0" : request.PrimaryAccentHex.Trim();
        profile.SecondaryAccentHex = string.IsNullOrWhiteSpace(request.SecondaryAccentHex) ? "#38BDF8" : request.SecondaryAccentHex.Trim();
        profile.IsDarkModeDefault = request.IsDarkModeDefault;
        profile.ReceiptFooterText = request.ReceiptFooterText.Trim();
        profile.DefaultLockerOpenSeconds = Math.Clamp(request.DefaultLockerOpenSeconds, 3, 120);
        profile.OverdueLockerAlertHours = Math.Clamp(request.OverdueLockerAlertHours, 1, 24);
        profile.DoubleScanCooldownSeconds = Math.Clamp(request.DoubleScanCooldownSeconds, 5, 3600);
        profile.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return profile;
    }
}
