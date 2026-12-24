using System.Data;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Services;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ClubOS.Infrastructure.Services;

public sealed class ReceptionService : IReceptionService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly ILockerController _lockerController;
    private readonly IBuzzerService _buzzerService;
    private readonly UndoService _undoService;

    public ReceptionService(
        IDbContextFactory<ClubOsDbContext> dbFactory,
        ILockerController lockerController,
        UndoService undoService,
        IBuzzerService? buzzerService = null)
    {
        _dbFactory = dbFactory;
        _lockerController = lockerController;
        _undoService = undoService;
        _buzzerService = buzzerService ?? new BuzzerPatternService();
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // مرز «امروز» نیمه‌شب تهران است (مثل برنا)، نه نیمه‌شب UTC که ۳:۳۰ بامداد تهران می‌شود.
        var todayUtcStart = PersianDateHelper.TehranTodayStartUtc;
        var todayLocalDate = PersianDateHelper.TehranToday;
        var soonCutoff = todayLocalDate.AddDays(5);

        var activeMembers = await db.Members.CountAsync(m => m.Status == MemberStatus.Active, cancellationToken).ConfigureAwait(false);
        var todayEntries = await db.AttendanceRecords.CountAsync(a => a.EnteredAtUtc >= todayUtcStart && !a.IsBlocked, cancellationToken).ConfigureAwait(false);
        var todayRevenue = await db.PaymentTransactions
            .Where(p => p.PaidAtUtc >= todayUtcStart && p.Category != PaymentCategory.Expense && p.Category != PaymentCategory.Refund && p.Method != PaymentMethod.Contract)
            .SumAsync(p => (long?)p.AmountIrr, cancellationToken).ConfigureAwait(false) ?? 0L;

        var expiringSoon = await db.MemberSubscriptions
            .CountAsync(s => s.Status == SubscriptionStatus.Active && s.EndDate >= todayLocalDate && s.EndDate <= soonCutoff, cancellationToken)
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

    private static readonly TimeSpan TehranOffset = TimeSpan.FromMinutes(210);

    private static bool IsSameTehranDay(DateTime utcTime, DateTime nowUtc)
    {
        var entryDate = DateTime.SpecifyKind(utcTime, DateTimeKind.Utc) + TehranOffset;
        var nowDate = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc) + TehranOffset;
        return entryDate.Date == nowDate.Date;
    }

    private static async Task<IReadOnlyList<LockerTileDto>> BuildLockerTilesAsync(
        ClubOsDbContext db,
        CancellationToken cancellationToken)
    {
        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var overdueHours = brand?.OverdueLockerAlertHours ?? 4;
        var nowUtc = DateTime.UtcNow;
        var overdueThreshold = nowUtc.AddHours(-overdueHours);

        var lockers = await db.Lockers
            .AsNoTracking()
            .Include(l => l.Board)
            .Include(l => l.ReservedForMember)
            .OrderBy(l => l.LockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeAssignments = await db.LockerAssignments
            .AsNoTracking()
            .Include(a => a.Member)
            .Where(a => a.IsActive)
            .OrderByDescending(a => a.AssignedAtUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // فقط ستون‌های لازم: Include(Member) در هر بار، تا ۵۰۰ عضو با BLOB اثر انگشت را بی‌استفاده می‌خواند.
        var recentClosedAssignments = await db.LockerAssignments
            .AsNoTracking()
            .Where(a => !a.IsActive)
            .OrderByDescending(a => a.ReleasedAtUtc ?? a.AssignedAtUtc)
            .Take(500)
            .Select(a => new { a.LockerId, a.AttendanceId, a.AssignedAtUtc, a.ReleasedAtUtc })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeByLockerId = activeAssignments
            .GroupBy(a => a.LockerId)
            .ToDictionary(g => g.Key, g => g.First());

        var latestClosedByLockerId = recentClosedAssignments
            .GroupBy(a => a.LockerId)
            .ToDictionary(g => g.Key, g => g.First());

        var attendanceIds = activeByLockerId.Values.Select(a => a.AttendanceId)
            .Concat(latestClosedByLockerId.Values.Select(a => a.AttendanceId))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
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

            var isOverdue = hasActive &&
                            IsSameTehranDay(activeAssignment!.AssignedAtUtc, nowUtc) &&
                            activeAssignment.AssignedAtUtc <= overdueThreshold;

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
            else if (locker.ReservedForMemberId.HasValue)
            {
                state = LockerState.Reserved;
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
                ReservedForMemberId: locker.ReservedForMemberId,
                ReservedForMemberName: locker.ReservedForMember?.FullName,
                EnteredAtUtc: enteredAtUtc,
                ExitedAtUtc: exitedAtUtc,
                IsOverdue: isOverdue));
        }

        return tiles;
    }

    public async Task<IReadOnlyList<MemberListItemDto>> SearchMembersAsync(string? query, int maxRows = 50, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var limit = Math.Clamp(maxRows, 1, 2000);

        List<int>? rankedIds = null;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var candidates = await db.Members
                .AsNoTracking()
                .Select(m => new
                {
                    m.Id,
                    m.FirstName,
                    m.LastName,
                    m.MemberCode,
                    m.PhoneNumber,
                    m.CardNumber,
                    m.NationalCode,
                    m.FingerprintSlotId,
                    FingerprintIds = m.Fingerprints
                        .Where(f => f.TerminalFingerprintId.HasValue)
                        .Select(f => f.TerminalFingerprintId!.Value)
                        .ToList()
                })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            rankedIds = candidates
                .Select(c =>
                {
                    IEnumerable<int>? fpIds = c.FingerprintIds.Count > 0
                        ? c.FingerprintIds
                        : (c.FingerprintSlotId.HasValue ? [c.FingerprintSlotId.Value] : null);
                    var match = PersianFuzzyMatcher.ScoreMember(
                        query,
                        c.FirstName,
                        c.LastName,
                        c.MemberCode,
                        c.PhoneNumber,
                        c.CardNumber,
                        c.NationalCode,
                        fpIds);
                    return (c.Id, match.Score);
                })
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Id)
                .Take(limit)
                .Select(x => x.Id)
                .ToList();

            if (rankedIds.Count == 0)
            {
                return [];
            }
        }

        var membersQuery = db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions).ThenInclude(s => s.Plan)
            .Include(m => m.GraceExtensions)
            .Include(m => m.Fingerprints)
            .AsQueryable();

        if (rankedIds is not null)
        {
            membersQuery = membersQuery.Where(m => rankedIds.Contains(m.Id));
        }

        if (db.Database.IsSqlServer())
        {
            membersQuery = membersQuery.AsSplitQuery();
        }

        var members = rankedIds is not null
            ? await membersQuery.ToListAsync(cancellationToken).ConfigureAwait(false)
            : await membersQuery
                .OrderByDescending(m => m.Id)
                .Take(limit)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (rankedIds is not null)
        {
            var orderMap = rankedIds
                .Select((id, idx) => (id, idx))
                .ToDictionary(x => x.id, x => x.idx);
            members = members.OrderBy(m => orderMap.GetValueOrDefault(m.Id, int.MaxValue)).ToList();
        }

        var memberIds = members.Select(m => m.Id).ToList();
        var reservedRows = memberIds.Count > 0
            ? await db.Lockers
                .AsNoTracking()
                .Where(l => l.ReservedForMemberId.HasValue && memberIds.Contains(l.ReservedForMemberId.Value))
                .Select(l => new { MemberId = l.ReservedForMemberId!.Value, l.LockerNumber })
                .ToListAsync(cancellationToken).ConfigureAwait(false)
            : [];
        var reservedByMember = reservedRows
            .GroupBy(x => x.MemberId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.LockerNumber));

        var today = PersianDateHelper.TehranToday;
        return members.Select(m =>
        {
            var latestSub = m.Subscriptions
                .OrderByDescending(s => s.Id)
                .ThenByDescending(s => s.EndDate)
                .FirstOrDefault();

            var remaining = latestSub?.RemainingSessions ?? 0;
            var isExpired = latestSub is null
                || latestSub.EndDate.Date < today
                || remaining <= 0
                || latestSub.Status is SubscriptionStatus.Expired or SubscriptionStatus.Completed or SubscriptionStatus.Cancelled;

            var unsettledGraces = m.GraceExtensions.Where(g => !g.IsSettled).ToList();
            var hasActiveGrace = unsettledGraces.Any(g => g.NewEndDate.Date >= today);
            var totalGraceDays = m.GraceExtensions.Sum(g => g.DaysAdded);
            var totalDebt = m.Subscriptions.Sum(s => s.DebtAmountIrr);
            var totalDiscount = m.Subscriptions.Sum(s => s.DiscountIrr);
            var totalPaid = m.Subscriptions.Sum(s => s.PaidAmountIrr);
            var fpCount = m.Fingerprints.Count > 0
                ? m.Fingerprints.Count
                : ((m.FingerprintSlotId.HasValue || (m.FingerprintTemplate is { Length: > 0 })) ? 1 : 0);
            var planTitle = latestSub?.Plan?.Title ?? (latestSub is not null ? "اشتراک آزاد" : "بدون اشتراک");
            var totalSessions = latestSub?.TotalSessions ?? 0;
            reservedByMember.TryGetValue(m.Id, out var resLocker);

            return new MemberListItemDto(
                m.Id,
                m.MemberCode,
                m.FullName,
                m.PhoneNumber,
                m.CardNumber,
                fpCount > 0,
                m.Status,
                remaining,
                latestSub?.EndDate,
                isExpired,
                hasActiveGrace,
                totalGraceDays,
                unsettledGraces.Count,
                totalDebt,
                resLocker > 0 ? resLocker : null,
                m.HasInsurance,
                m.InsuranceStartDate,
                totalDiscount,
                m.Gender,
                planTitle,
                totalSessions,
                totalPaid,
                fpCount);
        }).ToList();
    }

    public async Task<IReadOnlyList<MembershipPlan>> GetMembershipPlansAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.MembershipPlans
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.PriceIrr)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MemberFileDto?> GetMemberFileAsync(int memberId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions).ThenInclude(s => s.Plan)
            .Include(m => m.GraceExtensions)
            .Include(m => m.Attendances)
            .FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false);

        if (member is null)
        {
            return null;
        }

        var today = PersianDateHelper.TehranToday;
        var orderedSubs = member.Subscriptions
            .OrderByDescending(s => s.Id)
            .ThenByDescending(s => s.EndDate)
            .ToList();

        var latestSub = orderedSubs.FirstOrDefault();
        var isExpired = latestSub is null
            || latestSub.EndDate.Date < today
            || latestSub.RemainingSessions <= 0
            || latestSub.Status is SubscriptionStatus.Expired or SubscriptionStatus.Completed or SubscriptionStatus.Cancelled;

        var orderedGraces = member.GraceExtensions
            .OrderByDescending(g => g.GrantedAtUtc)
            .ToList();

        var unsettledCount = orderedGraces.Count(g => !g.IsSettled);
        var hasActiveGrace = orderedGraces.Any(g => !g.IsSettled && g.NewEndDate.Date >= today);
        var reservedLockerNum = await db.Lockers
            .AsNoTracking()
            .Where(l => l.ReservedForMemberId == member.Id)
            .Select(l => (int?)l.LockerNumber)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var totalDebt = orderedSubs.Sum(s => s.DebtAmountIrr);
        var totalDiscount = orderedSubs.Sum(s => s.DiscountIrr);

        return new MemberFileDto(
            member.Id,
            member.MemberCode,
            member.FullName,
            member.PhoneNumber,
            member.NationalCode,
            member.CardNumber,
            member.Gender,
            member.Status,
            member.Notes,
            isExpired,
            hasActiveGrace,
            orderedGraces.Sum(g => g.DaysAdded),
            unsettledCount,
            reservedLockerNum,
            totalDebt,
            member.HasInsurance,
            member.InsuranceStartDate,
            orderedSubs.Select(s => new SubscriptionItemDto(
                s.Id,
                s.Plan?.Title ?? "اشتراک آزاد",
                s.StartDate,
                s.EndDate,
                s.TotalSessions,
                s.UsedSessions,
                s.RemainingSessions,
                s.TotalAmountIrr,
                s.PaidAmountIrr,
                s.DebtAmountIrr,
                s.Status,
                s.DiscountIrr)).ToList(),
            orderedGraces.Select(g => new GraceExtensionItemDto(
                g.Id,
                g.DaysAdded,
                g.SessionsAdded,
                g.PreviousEndDate,
                g.NewEndDate,
                g.Reason,
                g.GrantedBy,
                g.GrantedAtUtc,
                g.IsSettled,
                g.SettledAtUtc)).ToList(),
            member.Attendances
                .OrderByDescending(a => a.EnteredAtUtc)
                .Take(15)
                .Select(a => new RecentAttendanceItemDto(
                    a.Id,
                    member.MemberCode,
                    member.FullName,
                    a.LockerNumber,
                    a.RemainingSessionsSnapshot,
                    a.EnteredAtUtc,
                    a.ExitedAtUtc,
                    a.Direction,
                    a.IsBlocked,
                    a.BlockReason)).ToList(),
            totalDiscount);
    }

    public async Task<MemberSubscription> AssignSubscriptionAsync(AssignSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var member = await db.Members
            .Include(m => m.Subscriptions) // بدون این، activeSub همیشه null بود و تمدید پیوسته Q10 هیچ‌وقت اجرا نمی‌شد.
            .Include(m => m.GraceExtensions)
            .FirstOrDefaultAsync(m => m.Id == request.MemberId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

        var plan = await db.MembershipPlans.FirstOrDefaultAsync(p => p.Id == request.PlanId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("پکیج شهریه انتخاب‌شده یافت نشد.");

        var today = PersianDateHelper.TehranToday;

        // Q10: Continuous renewal — if member has an active subscription extending beyond today,
        // start the new subscription continuously from the previous EndDate + 1 day (no lost days or parallel overlap).
        var activeSub = member.Subscriptions
            .Where(s => s.Status == SubscriptionStatus.Active)
            .OrderByDescending(s => s.EndDate)
            .FirstOrDefault();

        var start = (activeSub is not null && activeSub.EndDate.Date >= today)
            ? activeSub.EndDate.Date.AddDays(1)
            : today;
        var end = start.AddDays(Math.Max(1, plan.DurationDays) + Math.Clamp(request.ExtraDays, 0, 60));
        var extraIrr = Math.Max(0, request.ExtraFeeIrr);

        if (activeSub is not null && activeSub.RemainingSessions <= 0)
        {
            activeSub.Status = SubscriptionStatus.Completed;
        }

        var sub = new MemberSubscription
        {
            MemberId = member.Id,
            PlanId = plan.Id,
            StartDate = start,
            EndDate = end,
            TotalSessions = request.SessionsOverride is >= 1 and <= 200 ? request.SessionsOverride.Value : plan.TotalSessions,
            UsedSessions = 0,
            TotalAmountIrr = plan.PriceIrr + extraIrr,
            DiscountIrr = Math.Max(0, request.DiscountIrr),
            PaidAmountIrr = Math.Max(0, request.PaidAmountIrr),
            Status = SubscriptionStatus.Active,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.MemberSubscriptions.Add(sub);
        member.Status = MemberStatus.Active;
        member.UpdatedAtUtc = DateTime.UtcNow;

        // Q07: Only settle unsettled grace extensions when an actual payment (> 0) is recorded
        var nowUtc = DateTime.UtcNow;
        var settledCount = 0;
        if (request.PaidAmountIrr > 0)
        {
            foreach (var grace in member.GraceExtensions.Where(g => !g.IsSettled))
            {
                grace.IsSettled = true;
                grace.SettledAtUtc = nowUtc;
                settledCount++;
            }
        }

        if (request.PaidAmountIrr > 0)
        {
            var feeDesc = string.IsNullOrWhiteSpace(request.ExtraFeeLabel)
                ? $"پرداخت شهریه ({plan.Title})"
                : $"پرداخت شهریه ({plan.Title}) + {request.ExtraFeeLabel}";

            // Q06: Idempotency check so double-clicks cannot duplicate a payment row
            var refKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
            if (refKey is not null)
            {
                var duplicatePay = await db.PaymentTransactions.AnyAsync(p => p.ReferenceNumber == refKey, cancellationToken).ConfigureAwait(false);
                if (duplicatePay)
                {
                    throw new InvalidOperationException("این تراکنش پرداخت قبلاً با همین شناسه ثبت شده است (محافظت ضدتکرار Q06).");
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // sub.Id لازم است تا پرداخت به اشتراک وصل شود.
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                MemberId = member.Id,
                SubscriptionId = sub.Id,
                AmountIrr = request.PaidAmountIrr,
                Method = request.Method,
                Category = PaymentCategory.MembershipFee,
                ReferenceNumber = refKey,
                Description = feeDesc,
                PaidAtUtc = nowUtc
            });
        }

        var actor = string.IsNullOrWhiteSpace(request.OperatorName) ? "Reception" : request.OperatorName.Trim();
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Subscription",
            Action = "SubscriptionAssigned",
            Actor = actor,
            Details = $"ثبت اشتراک {plan.Title} برای {member.FullName} ({member.MemberCode}) توسط {actor} | پرداختی: {sub.PaidAmountIrr / 10:N0} ت | تخفیف: {sub.DiscountIrr / 10:N0} ت | مانده: {sub.DebtAmountIrr / 10:N0} ت | تسویه مهلت‌های قبلی: {settledCount}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (tx is not null) await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.SubscriptionAssigned,
            $"ثبت اشتراک {plan.Title} برای {member.FullName}",
            "MemberSubscription",
            sub.Id,
            new { SubscriptionId = sub.Id, sub.MemberId, sub.PlanId },
            cancellationToken).ConfigureAwait(false);

        return sub;
    }

    public async Task<DebtSettlementResult> SettleMemberDebtAsync(SettleDebtRequest request, CancellationToken cancellationToken = default)
    {
        if (request.AmountIrr <= 0)
        {
            return new DebtSettlementResult(false, 0, 0, "مبلغ پرداخت بدهی باید بزرگ‌تر از صفر باشد.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members
            .Include(m => m.Subscriptions)
            .FirstOrDefaultAsync(m => m.Id == request.MemberId, cancellationToken).ConfigureAwait(false);

        if (member is null)
        {
            return new DebtSettlementResult(false, 0, 0, "عضو انتخاب‌شده یافت نشد.");
        }

        var openDebtSubs = member.Subscriptions
            .Where(s => s.DebtAmountIrr > 0)
            .OrderBy(s => s.StartDate)
            .ThenBy(s => s.Id)
            .ToList();

        var totalDebtBefore = openDebtSubs.Sum(s => s.DebtAmountIrr);
        if (totalDebtBefore <= 0)
        {
            return new DebtSettlementResult(false, 0, 0, "این عضو هیچ بدهی باز ندارد.");
        }

        var remainingToApply = Math.Min(request.AmountIrr, totalDebtBefore);
        var appliedTotal = 0L;
        var allocations = new List<object>();

        foreach (var sub in openDebtSubs)
        {
            if (remainingToApply <= 0) break;
            var take = Math.Min(sub.DebtAmountIrr, remainingToApply);
            sub.PaidAmountIrr += take;
            allocations.Add(new { SubscriptionId = sub.Id, AmountIrr = take });
            remainingToApply -= take;
            appliedTotal += take;
        }

        var remainingDebtAfter = Math.Max(0, totalDebtBefore - appliedTotal);
        var noteText = string.IsNullOrWhiteSpace(request.Note)
            ? "تسویه بدهی شهریه"
            : $"تسویه بدهی شهریه ({PersianDateHelper.NormalizePersianText(request.Note)})";

        // Q06: Idempotency guard against double-click debt settlement
        var refKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (refKey is not null)
        {
            var exists = await db.PaymentTransactions.AnyAsync(p => p.ReferenceNumber == refKey, cancellationToken).ConfigureAwait(false);
            if (exists)
            {
                return new DebtSettlementResult(true, 0, totalDebtBefore, "این رسید تسویه قبلاً ثبت شده است (جلوگیری از ثبت تکراری).");
            }
        }

        var payment = new PaymentTransaction
        {
            MemberId = member.Id,
            SubscriptionId = openDebtSubs.FirstOrDefault()?.Id,
            AmountIrr = appliedTotal,
            Method = request.Method,
            Category = PaymentCategory.MembershipFee,
            ReferenceNumber = refKey,
            Description = noteText,
            PaidAtUtc = DateTime.UtcNow
        };
        db.PaymentTransactions.Add(payment);

        var actor = string.IsNullOrWhiteSpace(request.OperatorName) ? "Reception" : request.OperatorName.Trim();
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Finance",
            Action = "DebtSettled",
            Actor = actor,
            Details = $"ثبت پرداخت بدهی برای {member.FullName} ({member.MemberCode}) توسط {actor}: {appliedTotal:N0} ریال | مانده جدید: {remainingDebtAfter:N0} ریال"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.DebtSettled,
            $"تسویه بدهی: {member.FullName} ({appliedTotal / 10:N0} تومان)",
            "PaymentTransaction",
            member.Id,
            new { MemberId = member.Id, Amount = appliedTotal, RemainingDebt = remainingDebtAfter, PaymentId = payment.Id, Allocations = allocations },
            cancellationToken).ConfigureAwait(false);

        return new DebtSettlementResult(true, appliedTotal, remainingDebtAfter, "پرداخت بدهی با موفقیت ثبت شد.");
    }

    public async Task<GraceExtensionRecord> GrantGraceExtensionAsync(GrantGraceExtensionRequest request, CancellationToken cancellationToken = default)
    {
        // Q07: Enforce strict monthly grace cap (max 3 days/month), mandatory reason, and operator tracking
        const int maxMonthlyGraceDays = 3;
        if (request.DaysAdded < 1 || request.DaysAdded > maxMonthlyGraceDays)
        {
            throw new ArgumentOutOfRangeException(nameof(request.DaysAdded), $"تعداد روزهای مهلت موقت در هر نوبت باید بین ۱ تا {maxMonthlyGraceDays} روز باشد.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ArgumentException("ثبت دلیل برای اعطای مهلت موقت الزامی است.", nameof(request.Reason));
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members
            .Include(m => m.Subscriptions)
            .Include(m => m.GraceExtensions)
            .FirstOrDefaultAsync(m => m.Id == request.MemberId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

        var monthWindowStartUtc = DateTime.UtcNow.AddDays(-30);
        var usedGraceDaysLast30d = member.GraceExtensions
            .Where(g => g.GrantedAtUtc >= monthWindowStartUtc)
            .Sum(g => g.DaysAdded);

        if (usedGraceDaysLast30d + request.DaysAdded > maxMonthlyGraceDays)
        {
            var remaining = Math.Max(0, maxMonthlyGraceDays - usedGraceDaysLast30d);
            throw new InvalidOperationException($"سقف مجاز مهلت موقت ماهانه (حداکثر {maxMonthlyGraceDays} روز در ماه) برای این عضو تکمیل شده است (باقی‌مانده: {remaining} روز).");
        }

        var today = PersianDateHelper.TehranToday;
        var latestSub = member.Subscriptions
            .OrderByDescending(s => s.EndDate)
            .ThenByDescending(s => s.Id)
            .FirstOrDefault();

        // Q07: Do NOT create a free zero-amount subscription if the member has no prior subscription
        if (latestSub is null)
        {
            throw new InvalidOperationException("این عضو هیچ اشتراک قبلی ندارد؛ ابتدا اشتراک ثبت کنید و سپس در صورت نیاز مهلت موقت بدهید.");
        }

        var previousEndDate = latestSub.EndDate.Date;
        var baseDate = previousEndDate >= today ? previousEndDate : today;
        var newEndDate = baseDate.AddDays(request.DaysAdded);
        latestSub.EndDate = newEndDate;

        // Separate grace days from free sessions: allow at most 1 emergency session if requested
        var sessionsToAdd = Math.Clamp(request.SessionsAdded, 0, 1);
        if (sessionsToAdd > 0)
        {
            latestSub.TotalSessions += sessionsToAdd;
        }

        latestSub.Status = SubscriptionStatus.Active;
        member.Status = MemberStatus.Active;
        member.UpdatedAtUtc = DateTime.UtcNow;

        var reason = request.Reason.Trim();
        var operatorName = string.IsNullOrWhiteSpace(request.OperatorName) ? "Reception" : request.OperatorName.Trim();

        var record = new GraceExtensionRecord
        {
            MemberId = member.Id,
            SubscriptionId = latestSub.Id,
            DaysAdded = request.DaysAdded,
            SessionsAdded = sessionsToAdd,
            PreviousEndDate = previousEndDate,
            NewEndDate = newEndDate,
            Reason = reason,
            GrantedBy = operatorName,
            GrantedAtUtc = DateTime.UtcNow,
            IsSettled = false
        };

        db.GraceExtensionRecords.Add(record);
        db.AuditLogs.Add(new AuditLog
        {
            Category = "GraceExtension",
            Action = "GraceDaysGranted",
            Actor = operatorName,
            Details = $"ثبت {request.DaysAdded} روز مهلت موقت (+{sessionsToAdd} جلسه) توسط {operatorName} برای {member.FullName} ({member.MemberCode}) تا {newEndDate:yyyy-MM-dd} | علت: {reason}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.GraceGranted,
            $"ثبت مهلت {request.DaysAdded} روزه: {member.FullName}",
            "GraceExtensionRecord",
            (int)record.Id,
            record,
            cancellationToken).ConfigureAwait(false);

        return record;
    }

    public async Task<Member> CreateMemberAsync(CreateMemberRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.FirstName) || string.IsNullOrWhiteSpace(request.LastName))
        {
            throw new ArgumentException("نام و نام خانوادگی عضو الزامی است.");
        }

        var normalizedPhone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : PersianDateHelper.NormalizeDigits(request.PhoneNumber.Trim());
        var normalizedNationalCode = string.IsNullOrWhiteSpace(request.NationalCode) ? null : PersianDateHelper.NormalizeDigits(request.NationalCode.Trim());

        // Q10: Validate Iranian National Code checksum if supplied
        if (!string.IsNullOrWhiteSpace(normalizedNationalCode) && !PersianDateHelper.IsValidIranianNationalCode(normalizedNationalCode))
        {
            throw new ArgumentException("کد ملی واردشده نامعتبر است (رقم کنترلی صحیح نیست).", nameof(request.NationalCode));
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Q10: Block duplicate registration by NationalCode or PhoneNumber to prevent debt evasion
        if (!string.IsNullOrWhiteSpace(normalizedNationalCode) || !string.IsNullOrWhiteSpace(normalizedPhone))
        {
            var duplicate = await db.Members
                .Include(m => m.Subscriptions)
                .FirstOrDefaultAsync(m =>
                    (!string.IsNullOrWhiteSpace(normalizedNationalCode) && m.NationalCode == normalizedNationalCode) ||
                    (!string.IsNullOrWhiteSpace(normalizedPhone) && m.PhoneNumber == normalizedPhone),
                    cancellationToken)
                .ConfigureAwait(false);

            if (duplicate is not null)
            {
                var dupDebtToman = duplicate.Subscriptions.Sum(s => Math.Max(0L, s.TotalAmountIrr - s.DiscountIrr - s.PaidAmountIrr)) / 10;
                throw new InvalidOperationException(
                    $"عضو با این کد ملی یا شماره موبایل قبلاً ثبت شده است: {duplicate.FullName} ({duplicate.MemberCode}) | بدهی فعلی: {dupDebtToman:N0} تومان. لطفاً به‌جای ثبت‌نام مجدد، پرونده موجود را تمدید کنید.");
            }
        }

        var maxId = await db.Members.MaxAsync(m => (int?)m.Id, cancellationToken).ConfigureAwait(false) ?? 1000;
        var member = new Member
        {
            MemberCode = $"M-{maxId + 1:D5}",
            FirstName = PersianDateHelper.NormalizePersianText(request.FirstName),
            LastName = PersianDateHelper.NormalizePersianText(request.LastName),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : PersianDateHelper.NormalizeDigits(request.PhoneNumber.Trim()),
            NationalCode = string.IsNullOrWhiteSpace(request.NationalCode) ? null : PersianDateHelper.NormalizeDigits(request.NationalCode.Trim()),
            CardNumber = string.IsNullOrWhiteSpace(request.CardNumber) ? null : PersianDateHelper.NormalizeDigits(request.CardNumber.Trim()),
            Gender = request.Gender,
            HasInsurance = request.HasInsurance,
            InsuranceStartDate = request.HasInsurance ? (request.InsuranceStartDate ?? PersianDateHelper.TehranToday) : request.InsuranceStartDate,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : PersianDateHelper.NormalizePersianText(request.Notes),
            Status = MemberStatus.Active,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        db.Members.Add(member);

        if (request.Fingerprints is { Count: > 0 })
        {
            var distinctSlots = request.Fingerprints
                .Where(f => f.SlotIndex is >= 1 and <= 3)
                .GroupBy(f => f.SlotIndex)
                .Select(g => g.First())
                .OrderBy(f => f.SlotIndex)
                .ToList();

            var maxFromFp = await db.MemberFingerprints
                .MaxAsync(f => (int?)f.TerminalFingerprintId, cancellationToken).ConfigureAwait(false) ?? 1000;
            var maxFromMem = await db.Members
                .MaxAsync(m => m.FingerprintSlotId, cancellationToken).ConfigureAwait(false) ?? 1000;
            var maxTerminalId = Math.Max(1000, Math.Max(maxFromFp, maxFromMem));

            var requestedIds = distinctSlots
                .Where(f => f.TerminalFingerprintId.HasValue && f.TerminalFingerprintId.Value > 0)
                .Select(f => f.TerminalFingerprintId!.Value)
                .ToList();

            if (requestedIds.Count > 0)
            {
                var duplicateId = await db.MemberFingerprints
                    .AsNoTracking()
                    .Where(f => f.TerminalFingerprintId.HasValue && requestedIds.Contains(f.TerminalFingerprintId.Value))
                    .Select(f => f.TerminalFingerprintId!.Value)
                    .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
                if (duplicateId > 0)
                {
                    throw new InvalidOperationException($"شناسه اثرانگشت #{duplicateId} قبلاً برای عضو دیگری ثبت شده است.");
                }
            }

            foreach (var fp in distinctSlots)
            {
                var assignedTerminalId = fp.TerminalFingerprintId is > 0 ? fp.TerminalFingerprintId : (++maxTerminalId);
                member.Fingerprints.Add(new MemberFingerprint
                {
                    SlotIndex = fp.SlotIndex,
                    FingerLabel = string.IsNullOrWhiteSpace(fp.FingerLabel) ? $"انگشت {fp.SlotIndex}" : fp.FingerLabel.Trim(),
                    TerminalFingerprintId = assignedTerminalId,
                    TemplateBytes = fp.TemplateBytes,
                    EnrolledAtUtc = DateTime.UtcNow
                });
            }

            var primary = member.Fingerprints.OrderBy(f => f.SlotIndex).FirstOrDefault();
            if (primary is not null)
            {
                member.FingerprintSlotId = primary.TerminalFingerprintId;
                member.FingerprintTemplate = primary.TemplateBytes;
            }
        }

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Members",
            Action = "MemberCreated",
            Details = $"عضو جدید ثبت شد: {member.MemberCode} ({member.FullName}) | اثرانگشت: {member.Fingerprints.Count}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.MemberCreated,
            $"ایجاد عضو: {member.FullName} ({member.MemberCode})",
            "Member",
            member.Id,
            member,
            cancellationToken).ConfigureAwait(false);

        return member;
    }

    public async Task<bool> UpdateMemberInsuranceAsync(int memberId, bool hasInsurance, DateTime? insuranceStartDate, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return false;
        }

        var before = new Member
        {
            Id = member.Id,
            HasInsurance = member.HasInsurance,
            InsuranceStartDate = member.InsuranceStartDate,
            FirstName = member.FirstName,
            LastName = member.LastName,
            MemberCode = member.MemberCode
        };

        member.HasInsurance = hasInsurance;
        member.InsuranceStartDate = hasInsurance ? (insuranceStartDate ?? PersianDateHelper.TehranToday) : null;
        member.UpdatedAtUtc = DateTime.UtcNow;

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Members",
            Action = "InsuranceUpdated",
            Details = hasInsurance
                ? $"بیمه ورزشی عضو {member.FullName} ثبت شد (شروع: {PersianDateHelper.ToPersianDate(member.InsuranceStartDate!.Value)})"
                : $"وضعیت بیمه ورزشی عضو {member.FullName} غیرفعال شد."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.InsuranceUpdated,
            hasInsurance ? $"ثبت بیمه: {member.FullName}" : $"غیرفعال‌سازی بیمه: {member.FullName}",
            "Member",
            member.Id,
            before,
            cancellationToken).ConfigureAwait(false);

        return true;
    }

    public async Task<Member?> FindMemberByFingerprintIdAsync(int terminalFingerprintId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var fp = await db.MemberFingerprints
            .AsNoTracking()
            .Include(x => x.Member)
            .FirstOrDefaultAsync(x => x.TerminalFingerprintId == terminalFingerprintId, cancellationToken)
            .ConfigureAwait(false);

        if (fp?.Member is not null)
        {
            return fp.Member;
        }

        return await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.FingerprintSlotId == terminalFingerprintId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> GetNextAvailableFingerprintIdAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var maxFp = await db.MemberFingerprints.MaxAsync(f => (int?)f.TerminalFingerprintId, cancellationToken).ConfigureAwait(false) ?? 1000;
        var maxMem = await db.Members.MaxAsync(m => m.FingerprintSlotId, cancellationToken).ConfigureAwait(false) ?? 1000;
        return Math.Max(1000, Math.Max(maxFp, maxMem)) + 1;
    }

    public async Task<IReadOnlyList<MemberFingerprintDto>> GetMemberFingerprintsAsync(int memberId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var list = await db.MemberFingerprints
            .AsNoTracking()
            .Where(f => f.MemberId == memberId)
            .OrderBy(f => f.SlotIndex)
            .Select(f => new MemberFingerprintDto(
                f.SlotIndex,
                f.FingerLabel,
                f.TerminalFingerprintId,
                f.TemplateBytes != null && f.TemplateBytes.Length > 0,
                f.EnrolledAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (list.Count == 0)
        {
            var m = await db.Members
                .AsNoTracking()
                .Where(x => x.Id == memberId)
                .Select(x => new { x.FingerprintSlotId, x.FingerprintTemplate, x.CreatedAtUtc })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (m is not null && (m.FingerprintSlotId.HasValue || (m.FingerprintTemplate is { Length: > 0 })))
            {
                return
                [
                    new MemberFingerprintDto(
                        1,
                        "شست راست (برنا)",
                        m.FingerprintSlotId,
                        m.FingerprintTemplate is { Length: > 0 },
                        m.CreatedAtUtc)
                ];
            }
        }

        return list;
    }

    public async Task<MemberFingerprintDto> EnrollMemberFingerprintAsync(
        int memberId,
        FingerprintEnrollmentInput input,
        CancellationToken cancellationToken = default)
    {
        if (input.SlotIndex is < 1 or > 3)
        {
            throw new InvalidOperationException("شماره انگشت باید بین ۱ تا ۳ باشد.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var member = await db.Members
            .Include(m => m.Fingerprints)
            .FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

        int? resolvedTerminalId = input.TerminalFingerprintId is > 0 ? input.TerminalFingerprintId : null;
        if (resolvedTerminalId.HasValue)
        {
            var conflict = await db.MemberFingerprints
                .Include(f => f.Member)
                .FirstOrDefaultAsync(
                    f => f.TerminalFingerprintId == resolvedTerminalId.Value && f.MemberId != memberId,
                    cancellationToken)
                .ConfigureAwait(false);

            if (conflict is not null)
            {
                throw new InvalidOperationException(
                    $"کد اثرانگشت #{resolvedTerminalId.Value} قبلاً برای «{conflict.Member?.FullName ?? "عضو دیگر"}» ثبت شده است.");
            }
        }
        else
        {
            var existingSlot = member.Fingerprints.FirstOrDefault(f => f.SlotIndex == input.SlotIndex);
            if (existingSlot?.TerminalFingerprintId is > 0)
            {
                resolvedTerminalId = existingSlot.TerminalFingerprintId;
            }
            else
            {
                var maxFp = await db.MemberFingerprints.MaxAsync(f => (int?)f.TerminalFingerprintId, cancellationToken).ConfigureAwait(false) ?? 1000;
                var maxMem = await db.Members.MaxAsync(m => m.FingerprintSlotId, cancellationToken).ConfigureAwait(false) ?? 1000;
                resolvedTerminalId = Math.Max(1000, Math.Max(maxFp, maxMem)) + 1;
            }
        }

        var slot = member.Fingerprints.FirstOrDefault(f => f.SlotIndex == input.SlotIndex);
        var nowUtc = DateTime.UtcNow;
        // هرگز قالب تصادفی نساز: عضو «ثبت‌شده» دیده می‌شود ولی هیچ ترمینالی او را نمی‌شناسد. شناسه ترمینال کافی است.
        var tpl = input.TemplateBytes is { Length: > 0 } ? input.TemplateBytes : slot?.TemplateBytes;

        var label = string.IsNullOrWhiteSpace(input.FingerLabel)
            ? (input.SlotIndex switch { 1 => "شست راست", 2 => "اشاره راست", _ => "اشاره چپ" })
            : input.FingerLabel.Trim();

        if (slot is null)
        {
            slot = new MemberFingerprint
            {
                MemberId = member.Id,
                SlotIndex = input.SlotIndex,
                FingerLabel = label,
                TerminalFingerprintId = resolvedTerminalId,
                TemplateBytes = tpl,
                EnrolledAtUtc = nowUtc
            };
            db.MemberFingerprints.Add(slot);
        }
        else
        {
            slot.FingerLabel = label;
            slot.TerminalFingerprintId = resolvedTerminalId;
            slot.TemplateBytes = tpl;
            slot.EnrolledAtUtc = nowUtc;
        }

        if (input.SlotIndex == 1 || !member.FingerprintSlotId.HasValue)
        {
            member.FingerprintSlotId = resolvedTerminalId;
            member.FingerprintTemplate = tpl;
        }
        member.UpdatedAtUtc = nowUtc;

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Biometric",
            Action = "FingerprintEnrolled",
            Details = $"ثبت اثرانگشت اسلات {input.SlotIndex} ({label}) با کد ترمینال #{resolvedTerminalId} برای {member.FullName} ({member.MemberCode})"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.FingerprintEnrolled,
            $"ثبت اثرانگشت اسلات {input.SlotIndex}: {member.FullName}",
            "MemberFingerprint",
            slot.Id,
            slot,
            cancellationToken).ConfigureAwait(false);

        return new MemberFingerprintDto(slot.SlotIndex, slot.FingerLabel, slot.TerminalFingerprintId, slot.TemplateBytes is { Length: > 0 }, slot.EnrolledAtUtc);
    }

    public async Task<bool> RemoveMemberFingerprintAsync(int memberId, int slotIndex, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var member = await db.Members
            .Include(m => m.Fingerprints)
            .FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken)
            .ConfigureAwait(false);

        if (member is null) return false;

        var target = member.Fingerprints.FirstOrDefault(f => f.SlotIndex == slotIndex);
        if (target is null) return false;

        var before = target;
        db.MemberFingerprints.Remove(target);
        var remaining = member.Fingerprints.Where(f => f.SlotIndex != slotIndex).OrderBy(f => f.SlotIndex).FirstOrDefault();
        member.FingerprintSlotId = remaining?.TerminalFingerprintId;
        member.FingerprintTemplate = remaining?.TemplateBytes;
        member.UpdatedAtUtc = DateTime.UtcNow;

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Biometric",
            Action = "FingerprintRemoved",
            Details = $"حذف اثرانگشت اسلات {slotIndex} از پرونده {member.FullName} ({member.MemberCode})"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.FingerprintRemoved,
            $"حذف اثرانگشت اسلات {slotIndex}: {member.FullName}",
            "MemberFingerprint",
            target.Id,
            before,
            cancellationToken).ConfigureAwait(false);

        return true;
    }

    public async Task<Member?> FindMemberByCardNumberAsync(string cardNumber, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cardNumber))
        {
            return null;
        }

        var clean = PersianDateHelper.NormalizePersianText(cardNumber.Trim());
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.CardNumber != null && m.CardNumber == clean, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>سقف انتظار ترمینال برای برد کمد؛ بعد از آن پاسخ '1'/'0' فرستاده می‌شود و فرمان در پس‌زمینه ادامه می‌یابد.</summary>
    private const int TerminalReplyBudgetMs = 900;

    private async Task<string> OpenLockerForTerminalAsync(int lockerNumber, CancellationToken cancellationToken)
    {
        try
        {
            var openTask = OpenLockerByNumberAsync(lockerNumber, CancellationToken.None);
            var finished = await Task.WhenAny(openTask, Task.Delay(TerminalReplyBudgetMs, cancellationToken)).ConfigureAwait(false);
            if (finished != openTask)
            {
                _ = openTask.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                return "در حال باز شدن";
            }

            var result = await openTask.ConfigureAwait(false);
            return result.Succeeded || result.WasDebounced ? "باز شد" : "باز نشد؛ از پذیرش باز کنید";
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return "باز نشد؛ از پذیرش باز کنید"; // تردد قبلاً ثبت شده؛ خطای کمد نباید پاسخ ورود را به «0» تبدیل کند.
        }
    }

    public async Task<AccessScanOutcomeDto> ProcessAccessScanAsync(
        AccessScanEvent scan,
        int lockerTerminalPort = 43102,
        CancellationToken cancellationToken = default)
    {
        Member? member = null;
        if (scan.FingerprintSlotId.HasValue && scan.FingerprintSlotId.Value > 0)
        {
            member = await FindMemberByFingerprintIdAsync(scan.FingerprintSlotId.Value, cancellationToken).ConfigureAwait(false);
        }

        if (member is null && !string.IsNullOrWhiteSpace(scan.CardNumber))
        {
            member = await FindMemberByCardNumberAsync(scan.CardNumber, cancellationToken).ConfigureAwait(false);
        }

        var fpId = scan.FingerprintSlotId ?? 0;
        var isLockerOnlyTerminal = scan.ListenPort == lockerTerminalPort ||
                                   scan.DeviceName.Contains(".102", StringComparison.OrdinalIgnoreCase);

        if (member is null)
        {
            await using var logDb = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            logDb.AuditLogs.Add(new AuditLog
            {
                Category = "Access",
                Action = "UnknownScan",
                Details = $"اسکن ناشناس روی {scan.DeviceName} (پورت {scan.ListenPort}) | FP={scan.FingerprintSlotId?.ToString() ?? "-"} | Card={scan.CardNumber ?? "-"}"
            });
            await logDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new AccessScanOutcomeDto(
                Decision: new AccessDecisionResponse(false, 0, 0, 0, 0, null, BuzzerPattern.ErrorDenied),
                MemberId: null,
                MemberCode: "-",
                FullName: "ناشناس",
                PhoneNumber: null,
                PlanTitle: "نامشخص",
                RemainingSessions: 0,
                TotalSessions: 0,
                SubscriptionStartDate: PersianDateHelper.TehranToday,
                SubscriptionEndDate: PersianDateHelper.TehranToday,
                DebtAmountIrr: 0,
                TotalGraceDaysHistory: 0,
                IsGraceActive: false,
                StatusHeadline: "اثرانگشت یا کارت عضویت در سیستم ثبت نشده است",
                TerminalName: scan.DeviceName,
                FingerprintSlotId: fpId);
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var loaded = await db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions).ThenInclude(s => s.Plan)
            .Include(m => m.GraceExtensions)
            .FirstOrDefaultAsync(m => m.Id == member.Id, cancellationToken)
            .ConfigureAwait(false) ?? member;

        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var cooldownSeconds = brand?.DoubleScanCooldownSeconds ?? 120;
        var today = PersianDateHelper.TehranToday;
        var nowUtc = DateTime.UtcNow;

        var orderedSubs = loaded.Subscriptions
            .OrderByDescending(s => s.Id)
            .ThenByDescending(s => s.EndDate)
            .ToList();
        var latestSub = orderedSubs.FirstOrDefault();
        var usableSubs = orderedSubs.Where(s => s.Status == SubscriptionStatus.Active && s.EndDate.Date >= today).ToList();
        var remaining = usableSubs.Count > 0 ? usableSubs.Sum(s => s.RemainingSessions) : latestSub?.RemainingSessions ?? 0;
        var totalSessions = usableSubs.Count > 0 ? usableSubs.Sum(s => s.TotalSessions) : latestSub?.TotalSessions ?? 0;
        var subEndDate = usableSubs.Count > 0 ? usableSubs.Max(s => s.EndDate) : latestSub?.EndDate ?? today;
        var subStartDate = latestSub?.StartDate ?? today;
        var planTitle = latestSub?.Plan?.Title ?? (latestSub is not null ? "اشتراک" : "بدون اشتراک");
        var totalDebt = orderedSubs.Sum(s => s.DebtAmountIrr);
        var totalGraceDays = loaded.GraceExtensions.Sum(g => g.DaysAdded);
        var isGraceActive = loaded.GraceExtensions.Any(g => !g.IsSettled && g.NewEndDate.Date >= today);
        // معیار مثبت: فقط اشتراک «فعال و معتبر». قبلاً وضعیت Refunded در فهرست نبود و عضو مستردشده وارد می‌شد.
        var isExpired = usableSubs.Count == 0 || remaining <= 0;

        var activeAssignment = await db.LockerAssignments
            .AsNoTracking()
            .Include(a => a.Locker)
            .Where(a => a.MemberId == loaded.Id && a.IsActive)
            .OrderByDescending(a => a.AssignedAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        int.TryParse(new string(loaded.MemberCode.Where(char.IsDigit).ToArray()), out var memberNumber);

        // Terminal .102 operates in locker-only mode (opens current locker without consuming a session).
        if (isLockerOnlyTerminal)
        {
            if (activeAssignment?.Locker is not null)
            {
                var lockerNum = activeAssignment.Locker.LockerNumber;
                var lockerText = await OpenLockerForTerminalAsync(lockerNum, cancellationToken).ConfigureAwait(false);
                return new AccessScanOutcomeDto(
                    Decision: new AccessDecisionResponse(true, memberNumber, lockerNum, 0, remaining, null, BuzzerPattern.LockerReopen),
                    MemberId: loaded.Id,
                    MemberCode: loaded.MemberCode,
                    FullName: loaded.FullName,
                    PhoneNumber: loaded.PhoneNumber,
                    PlanTitle: planTitle,
                    RemainingSessions: remaining,
                    TotalSessions: totalSessions,
                    SubscriptionStartDate: subStartDate,
                    SubscriptionEndDate: subEndDate,
                    DebtAmountIrr: totalDebt,
                    TotalGraceDaysHistory: totalGraceDays,
                    IsGraceActive: isGraceActive,
                    StatusHeadline: $"کمد {lockerNum} دوباره {lockerText} (ترمینال کمد)",
                    TerminalName: scan.DeviceName,
                    FingerprintSlotId: fpId);
            }

            return new AccessScanOutcomeDto(
                Decision: new AccessDecisionResponse(false, memberNumber, 0, 0, remaining, null, BuzzerPattern.ErrorDenied),
                MemberId: loaded.Id,
                MemberCode: loaded.MemberCode,
                FullName: loaded.FullName,
                PhoneNumber: loaded.PhoneNumber,
                PlanTitle: planTitle,
                RemainingSessions: remaining,
                TotalSessions: totalSessions,
                SubscriptionStartDate: subStartDate,
                SubscriptionEndDate: subEndDate,
                DebtAmountIrr: totalDebt,
                TotalGraceDaysHistory: totalGraceDays,
                IsGraceActive: isGraceActive,
                StatusHeadline: "ابتدا روی ترمینال ورودی (.۱۰۱) تردد ثبت کنید",
                TerminalName: scan.DeviceName,
                FingerprintSlotId: fpId);
        }

        // Terminal .101 (Gate & Entry): inspect double-scan cooldown or exit if active locker already held.
        if (activeAssignment?.Locker is not null)
        {
            var heldLocker = activeAssignment.Locker.LockerNumber;
            var secondsSinceCheckIn = (nowUtc - activeAssignment.AssignedAtUtc).TotalSeconds;
            if (secondsSinceCheckIn < cooldownSeconds)
            {
                var lockerText = await OpenLockerForTerminalAsync(heldLocker, cancellationToken).ConfigureAwait(false);
                return new AccessScanOutcomeDto(
                    Decision: new AccessDecisionResponse(true, memberNumber, heldLocker, 1, remaining, null, BuzzerPattern.DoubleScanCooldown),
                    MemberId: loaded.Id,
                    MemberCode: loaded.MemberCode,
                    FullName: loaded.FullName,
                    PhoneNumber: loaded.PhoneNumber,
                    PlanTitle: planTitle,
                    RemainingSessions: remaining,
                    TotalSessions: totalSessions,
                    SubscriptionStartDate: subStartDate,
                    SubscriptionEndDate: subEndDate,
                    DebtAmountIrr: totalDebt,
                    TotalGraceDaysHistory: totalGraceDays,
                    IsGraceActive: isGraceActive,
                    StatusHeadline: $"تردد اخیر ثبت شده • کمد {heldLocker} {lockerText}",
                    TerminalName: scan.DeviceName,
                    FingerprintSlotId: fpId);
            }

            await CheckOutLockerAsync(heldLocker, cancellationToken).ConfigureAwait(false);
            return new AccessScanOutcomeDto(
                Decision: new AccessDecisionResponse(true, memberNumber, heldLocker, 2, remaining, null, BuzzerPattern.SuccessExit),
                MemberId: loaded.Id,
                MemberCode: loaded.MemberCode,
                FullName: loaded.FullName,
                PhoneNumber: loaded.PhoneNumber,
                PlanTitle: planTitle,
                RemainingSessions: remaining,
                TotalSessions: totalSessions,
                SubscriptionStartDate: subStartDate,
                SubscriptionEndDate: subEndDate,
                DebtAmountIrr: totalDebt,
                TotalGraceDaysHistory: totalGraceDays,
                IsGraceActive: isGraceActive,
                StatusHeadline: $"خروج ثبت شد • کمد {heldLocker} آزاد گردید",
                TerminalName: scan.DeviceName,
                FingerprintSlotId: fpId);
        }

        if (loaded.Status != MemberStatus.Active || (isExpired && !isGraceActive))
        {
            var blockReason = loaded.Status != MemberStatus.Active
                ? "حساب عضویت غیرفعال یا بایگانی است"
                : latestSub?.Status is SubscriptionStatus.Refunded or SubscriptionStatus.Cancelled ? "اشتراک لغو یا مسترد شده است"
                : (remaining <= 0 ? "جلسات اشتراک به پایان رسیده است" : "تاریخ اشتراک منقضی شده است");

            db.AttendanceRecords.Add(new AttendanceRecord
            {
                MemberId = loaded.Id,
                SubscriptionId = latestSub?.Id,
                EnteredAtUtc = nowUtc,
                Direction = AttendanceDirection.Entry,
                IsBlocked = true,
                BlockReason = blockReason,
                RemainingSessionsSnapshot = remaining
            });
            db.AuditLogs.Add(new AuditLog
            {
                Category = "Access",
                Action = "EntryBlocked",
                Details = $"ورود مسدود برای {loaded.FullName} ({loaded.MemberCode}): {blockReason}"
            });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new AccessScanOutcomeDto(
                Decision: new AccessDecisionResponse(false, memberNumber, 0, 0, remaining, null, BuzzerPattern.ErrorDenied),
                MemberId: loaded.Id,
                MemberCode: loaded.MemberCode,
                FullName: loaded.FullName,
                PhoneNumber: loaded.PhoneNumber,
                PlanTitle: planTitle,
                RemainingSessions: remaining,
                TotalSessions: totalSessions,
                SubscriptionStartDate: subStartDate,
                SubscriptionEndDate: subEndDate,
                DebtAmountIrr: totalDebt,
                TotalGraceDaysHistory: totalGraceDays,
                IsGraceActive: isGraceActive,
                StatusHeadline: blockReason,
                TerminalName: scan.DeviceName,
                FingerprintSlotId: fpId);
        }

        // Valid entry: choose reserved locker if available, otherwise lowest free enabled locker.
        var occupiedIds = await db.LockerAssignments
            .AsNoTracking()
            .Where(a => a.IsActive)
            .Select(a => a.LockerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var targetLocker = await db.Lockers
            .AsNoTracking()
            .Where(l => l.IsEnabled && !l.IsMaintenance && !occupiedIds.Contains(l.Id) && l.ReservedForMemberId == loaded.Id)
            .OrderBy(l => l.LockerNumber)
            .Select(l => (int?)l.LockerNumber)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        targetLocker ??= await db.Lockers
            .AsNoTracking()
            .Where(l => l.IsEnabled && !l.IsMaintenance && !occupiedIds.Contains(l.Id) && l.ReservedForMemberId == null)
            .OrderBy(l => l.LockerNumber)
            .Select(l => (int?)l.LockerNumber)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!targetLocker.HasValue)
        {
            return new AccessScanOutcomeDto(
                Decision: new AccessDecisionResponse(false, memberNumber, 0, 0, remaining, null, BuzzerPattern.ErrorNoLocker),
                MemberId: loaded.Id,
                MemberCode: loaded.MemberCode,
                FullName: loaded.FullName,
                PhoneNumber: loaded.PhoneNumber,
                PlanTitle: planTitle,
                RemainingSessions: remaining,
                TotalSessions: totalSessions,
                SubscriptionStartDate: subStartDate,
                SubscriptionEndDate: subEndDate,
                DebtAmountIrr: totalDebt,
                TotalGraceDaysHistory: totalGraceDays,
                IsGraceActive: isGraceActive,
                StatusHeadline: "هیچ کمد آزادی موجود نیست",
                TerminalName: scan.DeviceName,
                FingerprintSlotId: fpId);
        }

        var att = await CheckInMemberToLockerAsync(targetLocker.Value, loaded.Id, cancellationToken).ConfigureAwait(false);
        var entryLockerText = await OpenLockerForTerminalAsync(targetLocker.Value, cancellationToken).ConfigureAwait(false);

        var afterRemaining = att.RemainingSessionsSnapshot ?? Math.Max(0, remaining - 1);
        var graceTag = isGraceActive ? " (مهلت موقت)" : "";
        var entryBuzzer = _buzzerService.ResolveForEntry(
            totalDebt,
            isGraceActive,
            (subEndDate - today).Days,
            afterRemaining);

        return new AccessScanOutcomeDto(
            Decision: new AccessDecisionResponse(true, memberNumber, targetLocker.Value, 1, afterRemaining, null, entryBuzzer),
                MemberId: loaded.Id,
                MemberCode: loaded.MemberCode,
                FullName: loaded.FullName,
                PhoneNumber: loaded.PhoneNumber,
                PlanTitle: planTitle,
                RemainingSessions: afterRemaining,
                TotalSessions: totalSessions,
                SubscriptionStartDate: subStartDate,
                SubscriptionEndDate: subEndDate,
                DebtAmountIrr: totalDebt,
                TotalGraceDaysHistory: totalGraceDays,
                IsGraceActive: isGraceActive,
                StatusHeadline: $"ورود مجاز{graceTag} • کمد {targetLocker.Value} {entryLockerText}",
            TerminalName: scan.DeviceName,
            FingerprintSlotId: fpId);
    }

    public Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, CancellationToken cancellationToken = default)
        => OpenLockerByNumberAsync(lockerNumber, allowDisabledOverride: false, cancellationToken);

    public async Task<LockerCommandResult> OpenLockerByNumberAsync(int lockerNumber, bool allowDisabledOverride, CancellationToken cancellationToken = default)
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

        var isDisabledOrMaintenance = !locker.IsEnabled || locker.IsMaintenance;
        if (isDisabledOrMaintenance && !allowDisabledOverride)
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

        // سلامت برد از نتیجه همین فرمان‌های واقعی ثبت می‌شود؛ هیچ بسته اضافه‌ای به شبکه نمی‌رود.
        if (result.AttemptsUsed > 0)
        {
            var board = await db.LockerBoards.FirstOrDefaultAsync(b => b.Id == locker.BoardId, cancellationToken).ConfigureAwait(false);
            if (board is not null)
            {
                board.LastHealthCheckUtc = DateTime.UtcNow;
                board.PacketLossPercent = result.CommandOutcome is "Timeout" or "NetworkError" ? 100 : 0;
                if (result.Succeeded) board.LastPingMs = (int)Math.Min(result.ElapsedMs, int.MaxValue);
            }
        }

        var overrideTag = isDisabledOrMaintenance ? " [باز کردن دستی کمد غیرفعال/تعمیراتی]" : string.Empty;
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = result.Succeeded
                ? (isDisabledOrMaintenance ? "OpenDisabledOverride" : "OpenRequested")
                : "OpenFailed",
            Details = $"کمد {lockerNumber} ({locker.Board.IpAddress} پورت {locker.BoardPortZeroBased}){overrideTag} | تلاش: {result.AttemptsUsed} | زمان: {result.ElapsedMs}ms | {result.ErrorMessage ?? "OK"}"
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<AttendanceRecord> CheckInMemberToLockerAsync(int lockerNumber, int memberId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        // Q11: Single atomic Serializable transaction so a locker conflict rolls back session deduction cleanly
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false)
            : null;

        AttendanceRecord attendance;
        string undoLabel;
        var sessionConsumed = false;
        try
        {
            var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"کمد شماره {lockerNumber} یافت نشد.");

            if (!locker.IsEnabled || locker.IsMaintenance)
            {
                throw new InvalidOperationException($"کمد شماره {lockerNumber} غیرفعال است و قابل تحویل نیست.");
            }

            if (locker.ReservedForMemberId.HasValue && locker.ReservedForMemberId.Value != memberId)
            {
                throw new InvalidOperationException($"کمد شماره {lockerNumber} به‌صورت اختصاصی برای عضو دیگری رزرو شده است.");
            }

            var alreadyOccupied = await db.LockerAssignments.AnyAsync(a => a.LockerId == locker.Id && a.IsActive, cancellationToken).ConfigureAwait(false);
            if (alreadyOccupied)
            {
                throw new InvalidOperationException($"کمد شماره {lockerNumber} هم‌اکنون در اختیار عضو دیگری است (جلوگیری از تداخل Q11).");
            }

            var member = await db.Members.Include(m => m.Subscriptions).FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

            var tehranToday = PersianDateHelper.TehranToday;
            // FIFO: اول اشتراکی که جلسه دارد و زودتر تمام می‌شود؛ وگرنه با تمدید زودهنگام، جلسه‌های قبلی می‌سوزند.
            var usableSubs = member.Subscriptions
                .Where(s => s.Status == SubscriptionStatus.Active && s.EndDate.Date >= tehranToday)
                .OrderByDescending(s => s.RemainingSessions > 0)
                .ThenBy(s => s.EndDate)
                .ToList();
            var activeSub = usableSubs.FirstOrDefault();

            int? remainingSnapshot = null;
            if (activeSub is not null)
            {
                if (activeSub.RemainingSessions > 0)
                {
                    activeSub.UsedSessions++;
                    sessionConsumed = true;
                }
                remainingSnapshot = usableSubs.Sum(s => s.RemainingSessions);
            }

            var nowUtc = DateTime.UtcNow;
            attendance = new AttendanceRecord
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
                Details = $"ثبت ورود اتمیک {member.FullName} ({member.MemberCode}) و تحویل کمد {locker.LockerNumber}"
            });

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            undoLabel = $"ورود {member.FullName} به کمد {locker.LockerNumber}";
        }
        catch (DbUpdateException)
        {
            if (tx is not null) await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"کمد شماره {lockerNumber} همین لحظه توسط درخواست دیگری اشغال شد؛ جلسه‌ای از عضو کسر نشد.");
        }
        catch
        {
            if (tx is not null) await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        // Push to undo stack (after commit so a rolled-back check-in is never undoable)
        await _undoService.PushAsync(
            UndoOperationTypes.LockerCheckIn,
            undoLabel,
            "AttendanceRecord",
            (int)attendance.Id,
            // فقط همین سه مقدار؛ سریال‌سازی کل موجودیت، عضو و BLOB اثر انگشتش را در هر ورود داخل UndoOperations می‌نوشت.
            new { AttendanceId = attendance.Id, attendance.SubscriptionId, SessionConsumed = sessionConsumed },
            cancellationToken).ConfigureAwait(false);

        return attendance;
    }

    /// <summary>
    /// Q21: Smart Spaced Locker Selection — picks an available locker maximizing distance from currently occupied lockers
    /// to avoid crowding one row of the locker room.
    /// </summary>
    public static int? SelectSpacedAvailableLocker(IReadOnlyCollection<int> availableLockerNumbers, IReadOnlyCollection<int> occupiedLockerNumbers)
    {
        if (availableLockerNumbers.Count == 0) return null;
        if (occupiedLockerNumbers.Count == 0)
        {
            // Spread starting from middle of first zone or lowest available
            return availableLockerNumbers.OrderBy(n => n).First();
        }

        return availableLockerNumbers
            .OrderByDescending(candidate => occupiedLockerNumbers.Min(occ => Math.Abs(candidate - occ)))
            .ThenBy(candidate => candidate)
            .First();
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
        var attendanceId = (int)(activeAssignments[0].AttendanceId ?? 0);
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Attendance",
            Action = "LockerCheckOut",
            Details = $"ثبت خروج {memberName} و آزادسازی کمد {lockerNumber}"
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.LockerCheckOut,
            $"خروج {memberName} از کمد {lockerNumber}",
            "AttendanceRecord",
            attendanceId,
            new { LockerNumber = lockerNumber, MemberName = memberName },
            cancellationToken).ConfigureAwait(false);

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

        var beforeEnabled = locker.IsEnabled;
        locker.IsEnabled = isEnabled;
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = isEnabled ? "LockerEnabled" : "LockerDisabled",
            Details = $"وضعیت کمد {lockerNumber} به {(isEnabled ? "فعال" : "غیرفعال")} تغییر یافت."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            isEnabled ? UndoOperationTypes.LockerEnabled : UndoOperationTypes.LockerDisabled,
            $"کمد {lockerNumber} {(isEnabled ? "فعال" : "غیرفعال")} شد",
            "Locker",
            lockerNumber,
            new { LockerNumber = lockerNumber, WasEnabled = beforeEnabled },
            cancellationToken).ConfigureAwait(false);

        return true;
    }

    public async Task<IReadOnlyList<int>> GetReservableLockerNumbersAsync(int? currentMemberId = null, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var occupiedIds = await db.LockerAssignments
            .AsNoTracking()
            .Where(a => a.IsActive)
            .Select(a => a.LockerId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return await db.Lockers
            .AsNoTracking()
            .Where(l => l.IsEnabled && !l.IsMaintenance
                        && !occupiedIds.Contains(l.Id)
                        && (l.ReservedForMemberId == null || (currentMemberId.HasValue && l.ReservedForMemberId == currentMemberId.Value)))
            .OrderBy(l => l.LockerNumber)
            .Select(l => l.LockerNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> AssignReservedLockerAsync(int memberId, int lockerNumber, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو انتخاب‌شده یافت نشد.");

        var target = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"کمد شماره {lockerNumber} یافت نشد.");

        if (!target.IsEnabled || target.IsMaintenance)
        {
            throw new InvalidOperationException($"کمد شماره {lockerNumber} غیرفعال است و قابل رزرو نیست.");
        }

        if (target.ReservedForMemberId.HasValue && target.ReservedForMemberId.Value != memberId)
        {
            throw new InvalidOperationException($"کمد شماره {lockerNumber} قبلاً برای عضو دیگری رزرو شده است.");
        }

        var isOccupiedByOther = await db.LockerAssignments.AnyAsync(a => a.LockerId == target.Id && a.IsActive && a.MemberId != memberId, cancellationToken).ConfigureAwait(false);
        if (isOccupiedByOther)
        {
            throw new InvalidOperationException($"کمد شماره {lockerNumber} در حال حاضر توسط عضو دیگری اشغال است.");
        }

        // Release any previous reserved locker belonging to this member
        var previous = await db.Lockers.Where(l => l.ReservedForMemberId == memberId && l.Id != target.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var prev in previous)
        {
            prev.ReservedForMemberId = null;
        }

        target.ReservedForMemberId = memberId;
        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = "LockerReserved",
            Details = $"کمد شماره {lockerNumber} به‌صورت اختصاصی برای {member.FullName} ({member.MemberCode}) رزرو شد."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.LockerReserved,
            $"رزرو کمد {lockerNumber} برای {member.FullName}",
            "Locker",
            lockerNumber,
            new { LockerNumber = lockerNumber, MemberId = memberId },
            cancellationToken).ConfigureAwait(false);

        return true;
    }

    public async Task<bool> ClearReservedLockerAsync(int memberId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var reserved = await db.Lockers.Where(l => l.ReservedForMemberId == memberId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (reserved.Count == 0)
        {
            return false;
        }

        var lockerNumbers = reserved.Select(l => l.LockerNumber).ToList();
        foreach (var l in reserved)
        {
            l.ReservedForMemberId = null;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Category = "Locker",
            Action = "LockerReservationCleared",
            Details = $"رزرو اختصاصی کمد برای عضو شناسه {memberId} لغو شد."
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.LockerUnreserved,
            $"لغو رزرو کمد(های) {string.Join(", ", lockerNumbers)} برای عضو {memberId}",
            "Locker",
            memberId,
            new { LockerNumbers = lockerNumbers, MemberId = memberId },
            cancellationToken).ConfigureAwait(false);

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

    public async Task<IReadOnlyList<LongOccupiedLockerDto>> GetLongOccupiedLockersAsync(
        int thresholdHours = 8,
        CancellationToken cancellationToken = default)
    {
        var safeThreshold = Math.Clamp(thresholdHours, 1, 720);
        var nowUtc = DateTime.UtcNow;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var brand = await db.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var overdueHours = brand?.OverdueLockerAlertHours ?? 4;

        var active = await db.LockerAssignments
            .AsNoTracking()
            .Include(a => a.Locker).ThenInclude(l => l!.Board)
            .Include(a => a.Member)
            .Where(a => a.IsActive && a.Locker != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return active
            .GroupBy(a => a.LockerId)
            .Select(g => g.OrderByDescending(x => x.AssignedAtUtc).First())
            .Where(a => IsSameTehranDay(a.AssignedAtUtc, nowUtc))
            .Select(a =>
            {
                var elapsed = Math.Max(0d, (nowUtc - a.AssignedAtUtc).TotalHours);
                var roundedHours = Math.Round(elapsed, 2);
                return new LongOccupiedLockerDto(
                    LockerId: a.LockerId,
                    LockerNumber: a.Locker!.LockerNumber,
                    BoardIp: a.Locker.Board?.IpAddress ?? "-",
                    BoardPortZeroBased: a.Locker.BoardPortZeroBased,
                    AssignedMemberId: a.MemberId,
                    AssignedMemberName: a.Member?.FullName ?? "عضو",
                    EnteredAtUtc: a.AssignedAtUtc,
                    HoursOccupied: roundedHours,
                    IsOverdue: roundedHours >= overdueHours);
            })
            .Where(x => x.HoursOccupied >= safeThreshold)
            .OrderByDescending(x => x.HoursOccupied)
            .ThenBy(x => x.LockerNumber)
            .ToList();
    }

    public async Task<LongOccupiedCloseResultDto> CloseLongOccupiedLockersAsync(
        IReadOnlyCollection<int>? lockerNumbers = null,
        int thresholdHours = 8,
        string reason = "LongOccupiedAutoRelease",
        CancellationToken cancellationToken = default)
    {
        var safeThreshold = Math.Clamp(thresholdHours, 1, 720);
        var safeReason = string.IsNullOrWhiteSpace(reason) ? "LongOccupiedAutoRelease" : reason.Trim();
        var nowUtc = DateTime.UtcNow;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var active = await db.LockerAssignments
            .Include(a => a.Locker)
            .Include(a => a.Member)
            .Where(a => a.IsActive && a.Locker != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var activeByLockerNumber = active
            .GroupBy(a => a.Locker!.LockerNumber)
            .ToDictionary(g => g.Key, g => g.ToList());

        var closed = new List<int>();
        var failed = new List<LongOccupiedCloseFailureDto>();
        var assignmentsToRelease = new List<LockerAssignment>();

        if (lockerNumbers is { Count: > 0 })
        {
            foreach (var num in lockerNumbers.Where(n => n > 0).Distinct().OrderBy(n => n))
            {
                if (!activeByLockerNumber.TryGetValue(num, out var list) || list.Count == 0)
                {
                    failed.Add(new LongOccupiedCloseFailureDto(num, "کمد اشغال نیست."));
                    continue;
                }

                var currentAssignment = list.OrderByDescending(x => x.AssignedAtUtc).First();
                var roundedHours = Math.Round(Math.Max(0d, (nowUtc - currentAssignment.AssignedAtUtc).TotalHours), 2);
                if (roundedHours < safeThreshold)
                {
                    failed.Add(new LongOccupiedCloseFailureDto(num, $"مدت حضور کمتر از آستانه {safeThreshold} ساعت است."));
                    continue;
                }

                assignmentsToRelease.AddRange(list);
                closed.Add(num);
            }
        }
        else
        {
            foreach (var kv in activeByLockerNumber.OrderBy(x => x.Key))
            {
                var currentAssignment = kv.Value.OrderByDescending(x => x.AssignedAtUtc).First();
                var roundedHours = Math.Round(Math.Max(0d, (nowUtc - currentAssignment.AssignedAtUtc).TotalHours), 2);
                if (roundedHours >= safeThreshold)
                {
                    assignmentsToRelease.AddRange(kv.Value);
                    closed.Add(kv.Key);
                }
            }
        }

        if (assignmentsToRelease.Count > 0)
        {
            var attIds = assignmentsToRelease
                .Where(a => a.AttendanceId.HasValue)
                .Select(a => a.AttendanceId!.Value)
                .Distinct()
                .ToList();

            var attendances = attIds.Count > 0
                ? await db.AttendanceRecords.Where(a => attIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken).ConfigureAwait(false)
                : new Dictionary<long, AttendanceRecord>();

            foreach (var assignment in assignmentsToRelease)
            {
                assignment.IsActive = false;
                assignment.ReleasedAtUtc = nowUtc;
                assignment.ReleaseReason = safeReason;

                if (assignment.AttendanceId.HasValue &&
                    attendances.TryGetValue(assignment.AttendanceId.Value, out var attendance) &&
                    !attendance.ExitedAtUtc.HasValue)
                {
                    attendance.ExitedAtUtc = nowUtc;
                }
            }

            var lockerListText = string.Join("، ", closed);
            db.AuditLogs.Add(new AuditLog
            {
                Category = "Locker",
                Action = "LongOccupiedBulkRelease",
                Details = $"تعداد {closed.Count} کمد طولانی‌مدت‌پر (آستانه {safeThreshold} ساعت) آزاد شد: [{lockerListText}] | دلیل: {safeReason}"
            });

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new LongOccupiedCloseResultDto(closed, failed);
    }

    public async Task<IReadOnlyList<UndoStackItem>> GetUndoStackAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.UndoOperations
            .AsNoTracking()
            .Where(u => !u.IsReverted)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Take(20)
            .Select(u => new UndoStackItem(u.Id, u.ActionType, u.Description, u.EntityType, u.EntityId, u.CreatedAtUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(bool Success, string? Message, UndoStackItem? UndoneItem)> UndoLastAsync(CancellationToken cancellationToken = default)
    {
        return await _undoService.RevertLastAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class BrandSettingsService : IBrandSettingsService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly UndoService _undoService;

    public BrandSettingsService(IDbContextFactory<ClubOsDbContext> dbFactory, UndoService undoService)
    {
        _dbFactory = dbFactory;
        _undoService = undoService;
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

        profile.ClubName = string.IsNullOrWhiteSpace(request.ClubName) ? "ALPHA FITNESS GYM" : request.ClubName.Trim();
        profile.Subtitle = request.Subtitle.Trim();
        profile.PrimaryAccentHex = string.IsNullOrWhiteSpace(request.PrimaryAccentHex) ? "#00E5A0" : request.PrimaryAccentHex.Trim();
        profile.SecondaryAccentHex = string.IsNullOrWhiteSpace(request.SecondaryAccentHex) ? "#38BDF8" : request.SecondaryAccentHex.Trim();
        profile.IsDarkModeDefault = request.IsDarkModeDefault;
        if (request.LogoFilePath is not null)
        {
            profile.LogoFilePath = string.IsNullOrWhiteSpace(request.LogoFilePath) ? "branding/alpha-logo.svg" : request.LogoFilePath.Trim();
        }
        if (!string.IsNullOrWhiteSpace(request.ActiveSkinKey))
        {
            profile.ActiveSkinKey = request.ActiveSkinKey.Trim();
        }
        profile.ReceiptFooterText = request.ReceiptFooterText.Trim();
        profile.DefaultLockerOpenSeconds = Math.Clamp(request.DefaultLockerOpenSeconds, 3, 120);
        profile.OverdueLockerAlertHours = Math.Clamp(request.OverdueLockerAlertHours, 1, 24);
        profile.DoubleScanCooldownSeconds = Math.Clamp(request.DoubleScanCooldownSeconds, 5, 3600);
        var before = new BrandProfile
        {
            Id = profile.Id,
            ClubName = profile.ClubName,
            Subtitle = profile.Subtitle,
            PrimaryAccentHex = profile.PrimaryAccentHex,
            SecondaryAccentHex = profile.SecondaryAccentHex,
            IsDarkModeDefault = profile.IsDarkModeDefault,
            LogoFilePath = profile.LogoFilePath,
            ActiveSkinKey = profile.ActiveSkinKey,
            ReceiptFooterText = profile.ReceiptFooterText,
            DefaultLockerOpenSeconds = profile.DefaultLockerOpenSeconds,
            OverdueLockerAlertHours = profile.OverdueLockerAlertHours,
            DoubleScanCooldownSeconds = profile.DoubleScanCooldownSeconds
        };

        profile.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Push to undo stack
        await _undoService.PushAsync(
            UndoOperationTypes.BrandUpdated,
            "بروزرسانی تنظیمات برند",
            "BrandProfile",
            profile.Id,
            before,
            cancellationToken).ConfigureAwait(false);

        return profile;
    }
}
