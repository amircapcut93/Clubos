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

        var todayUtcStart = DateTime.UtcNow.Date;
        var soonCutoff = DateTime.UtcNow.Date.AddDays(5);

        var activeMembers = await db.Members.CountAsync(m => m.Status == MemberStatus.Active, cancellationToken).ConfigureAwait(false);
        var todayEntries = await db.AttendanceRecords.CountAsync(a => a.EnteredAtUtc >= todayUtcStart && !a.IsBlocked, cancellationToken).ConfigureAwait(false);
        var todayRevenue = await db.PaymentTransactions
            .Where(p => p.PaidAtUtc >= todayUtcStart && p.Category != PaymentCategory.Expense && p.Category != PaymentCategory.Refund)
            .SumAsync(p => (long?)p.AmountIrr, cancellationToken).ConfigureAwait(false) ?? 0L;

        var expiringSoon = await db.MemberSubscriptions
            .CountAsync(s => s.Status == SubscriptionStatus.Active && s.EndDate >= todayUtcStart && s.EndDate <= soonCutoff, cancellationToken)
            .ConfigureAwait(false);

        var boards = await db.LockerBoards.AsNoTracking().OrderBy(b => b.IpAddress).ToListAsync(cancellationToken).ConfigureAwait(false);
        var lockerTiles = await BuildLockerTilesAsync(db, cancellationToken).ConfigureAwait(false);

        var occupiedCount = lockerTiles.Count(t => t.State is LockerState.Occupied or LockerState.Overdue);
        var overdueCount = lockerTiles.Count(t => t.IsOverdue);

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
                a.ExitedAtUtc,
                a.Direction,
                a.IsBlocked,
                a.BlockReason))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new DashboardSummaryDto(
            ActiveMembersCount: activeMembers,
            TodayEntriesCount: todayEntries,
            OccupiedLockersCount: occupiedCount,
            TotalEnabledLockersCount: lockerTiles.Count(l => l.IsEnabled),
            OverdueLockersCount: overdueCount,
            ExpiringSoonMembersCount: expiringSoon,
            TodayRevenueIrr: todayRevenue,
            OnlineBoardsCount: boards.Count(b => b.LastPingMs.HasValue && b.PacketLossPercent < 100),
            TotalBoardsCount: boards.Count,
            RecentAttendances: recentAttendances,
            LockerTiles: lockerTiles);
    }

    public async Task<IReadOnlyList<LockerTileDto>> GetAllLockerTilesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await BuildLockerTilesAsync(db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<LockerTileDto>> BuildLockerTilesAsync(
        ClubOsDbContext db,
        CancellationToken cancellationToken)
    {
        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var overdueHours = brand?.OverdueLockerAlertHours ?? 4;
        var overdueThreshold = DateTime.UtcNow.AddHours(-overdueHours);

        var lockers = await db.Lockers
            .AsNoTracking()
            .Include(l => l.Board)
            .OrderBy(l => l.LockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var recentAssignments = await db.LockerAssignments
            .AsNoTracking()
            .Include(a => a.Member)
            .OrderByDescending(a => a.AssignedAtUtc)
            .Take(500)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeByLockerId = recentAssignments
            .Where(a => a.IsActive)
            .GroupBy(a => a.LockerId)
            .ToDictionary(g => g.Key, g => g.First());

        var latestClosedByLockerId = recentAssignments
            .Where(a => !a.IsActive)
            .GroupBy(a => a.LockerId)
            .ToDictionary(g => g.Key, g => g.First());

        var attendanceIds = activeByLockerId.Values
            .Concat(latestClosedByLockerId.Values)
            .Where(a => a.AttendanceId.HasValue)
            .Select(a => a.AttendanceId!.Value)
            .Distinct()
            .ToList();

        var attendanceMap = attendanceIds.Count > 0
            ? await db.AttendanceRecords
                .AsNoTracking()
                .Where(a => attendanceIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, cancellationToken).ConfigureAwait(false)
            : new Dictionary<long, AttendanceRecord>();

        var tiles = new List<LockerTileDto>(lockers.Count);
        foreach (var locker in lockers)
        {
            var hasActive = activeByLockerId.TryGetValue(locker.Id, out var activeAssignment);
            latestClosedByLockerId.TryGetValue(locker.Id, out var lastClosedAssignment);

            var isOverdue = hasActive && activeAssignment!.AssignedAtUtc <= overdueThreshold;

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
                state = isOverdue ? LockerState.Overdue : LockerState.Occupied;
            }
            else
            {
                state = LockerState.Available;
            }

            DateTime? enteredAtUtc = null;
            DateTime? exitedAtUtc = null;

            if (hasActive)
            {
                if (activeAssignment!.AttendanceId.HasValue && attendanceMap.TryGetValue(activeAssignment.AttendanceId.Value, out var att))
                {
                    enteredAtUtc = att.EnteredAtUtc;
                    exitedAtUtc = att.ExitedAtUtc;
                }
                else
                {
                    enteredAtUtc = activeAssignment.AssignedAtUtc;
                    exitedAtUtc = null;
                }
            }
            else if (lastClosedAssignment is not null)
            {
                if (lastClosedAssignment.AttendanceId.HasValue && attendanceMap.TryGetValue(lastClosedAssignment.AttendanceId.Value, out var lastAtt))
                {
                    enteredAtUtc = lastAtt.EnteredAtUtc;
                    exitedAtUtc = lastAtt.ExitedAtUtc ?? lastClosedAssignment.ReleasedAtUtc;
                }
                else
                {
                    enteredAtUtc = lastClosedAssignment.AssignedAtUtc;
                    exitedAtUtc = lastClosedAssignment.ReleasedAtUtc;
                }
            }

            tiles.Add(new LockerTileDto(
                LockerId: locker.Id,
                LockerNumber: locker.LockerNumber,
                BoardIp: locker.Board?.IpAddress ?? "-",
                BoardPortZeroBased: locker.BoardPortZeroBased,
                IsEnabled: locker.IsEnabled,
                State: state,
                AssignedMemberId: hasActive ? activeAssignment!.MemberId : null,
                AssignedMemberName: hasActive ? activeAssignment!.Member?.FullName : null,
                EnteredAtUtc: enteredAtUtc,
                ExitedAtUtc: exitedAtUtc,
                IsOverdue: isOverdue));
        }

        return tiles;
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

    public async Task<AttendanceRecord> CheckInMemberToLockerAsync(int lockerNumber, int memberId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"کمد شماره {lockerNumber} یافت نشد.");

        if (!locker.IsEnabled || locker.IsMaintenance)
        {
            throw new InvalidOperationException($"کمد شماره {lockerNumber} غیرفعال است و قابل تحویل نیست.");
        }

        var alreadyOccupied = await db.LockerAssignments.AnyAsync(a => a.LockerId == locker.Id && a.IsActive, cancellationToken).ConfigureAwait(false);
        if (alreadyOccupied)
        {
            throw new InvalidOperationException($"کمد شماره {lockerNumber} در حال حاضر در اختیار عضو دیگری است.");
        }

        var member = await db.Members.Include(m => m.Subscriptions).FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

        var activeSub = member.Subscriptions
            .Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= DateTime.UtcNow.Date)
            .OrderByDescending(s => s.EndDate)
            .FirstOrDefault();

        int? remainingSnapshot = null;
        if (activeSub is not null)
        {
            if (activeSub.RemainingSessions > 0)
            {
                activeSub.UsedSessions++;
            }
            remainingSnapshot = activeSub.RemainingSessions;
        }

        var nowUtc = DateTime.UtcNow;
        var attendance = new AttendanceRecord
        {
            MemberId = member.Id,
            SubscriptionId = activeSub?.Id,
            LockerNumber = locker.LockerNumber,
            EnteredAtUtc = nowUtc,
            Direction = AttendanceDirection.Entry,
            IsBlocked = false,
            RemainingSessionsSnapshot = remainingSnapshot
        };

        db.AttendanceRecords.Add(attendance);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        db.LockerAssignments.Add(new LockerAssignment
        {
            LockerId = locker.Id,
            MemberId = member.Id,
            AttendanceId = attendance.Id,
            AssignedAtUtc = nowUtc,
            IsActive = true
        });

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Attendance",
            Action = "LockerCheckIn",
            Details = $"ثبت ورود {member.FullName} ({member.MemberCode}) و تحویل کمد {locker.LockerNumber}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return attendance;
    }

    public async Task<bool> CheckOutLockerAsync(int lockerNumber, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var activeAssignments = await db.LockerAssignments
            .Include(a => a.Locker)
            .Include(a => a.Member)
            .Where(a => a.IsActive && a.Locker != null && a.Locker.LockerNumber == lockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (activeAssignments.Count == 0)
        {
            return false;
        }

        var nowUtc = DateTime.UtcNow;
        foreach (var assignment in activeAssignments)
        {
            assignment.IsActive = false;
            assignment.ReleasedAtUtc = nowUtc;
            assignment.ReleaseReason = "CheckOut";

            if (assignment.AttendanceId.HasValue)
            {
                var attendance = await db.AttendanceRecords.FirstOrDefaultAsync(x => x.Id == assignment.AttendanceId.Value, cancellationToken).ConfigureAwait(false);
                if (attendance is not null && !attendance.ExitedAtUtc.HasValue)
                {
                    attendance.ExitedAtUtc = nowUtc;
                }
            }
        }

        var memberName = activeAssignments[0].Member?.FullName ?? "عضو";
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Attendance",
            Action = "LockerCheckOut",
            Details = $"ثبت خروج {memberName} و آزادسازی کمد {lockerNumber}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> SetLockerEnabledAsync(int lockerNumber, bool isEnabled, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, cancellationToken).ConfigureAwait(false);
        if (locker is null)
        {
            return false;
        }

        if (!isEnabled)
        {
            var isOccupied = await db.LockerAssignments.AnyAsync(a => a.LockerId == locker.Id && a.IsActive, cancellationToken).ConfigureAwait(false);
            if (isOccupied)
            {
                throw new InvalidOperationException($"کمد {lockerNumber} در حال حاضر اشغال است؛ ابتدا خروج عضو را ثبت کنید و سپس غیرفعال نمایید.");
            }
        }

        locker.IsEnabled = isEnabled;
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = isEnabled ? "LockerEnabled" : "LockerDisabled",
            Details = $"وضعیت کمد {lockerNumber} به {(isEnabled ? "فعال" : "غیرفعال")} تغییر یافت."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> ReleaseLockerAsync(int lockerNumber, string reason = "ManualRelease", CancellationToken cancellationToken = default)
    {
        return await CheckOutLockerAsync(lockerNumber, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> ReleaseAllOccupiedLockersAsync(string reason = "BulkManualRelease", CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var active = await db.LockerAssignments.Where(a => a.IsActive).ToListAsync(cancellationToken).ConfigureAwait(false);
        var nowUtc = DateTime.UtcNow;

        foreach (var item in active)
        {
            item.IsActive = false;
            item.ReleasedAtUtc = nowUtc;
            item.ReleaseReason = reason;

            if (item.AttendanceId.HasValue)
            {
                var attendance = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.Id == item.AttendanceId.Value, cancellationToken).ConfigureAwait(false);
                if (attendance is not null && !attendance.ExitedAtUtc.HasValue)
                {
                    attendance.ExitedAtUtc = nowUtc;
                }
            }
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
