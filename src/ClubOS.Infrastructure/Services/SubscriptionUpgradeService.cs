using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Services;

public sealed class SubscriptionUpgradeService : ISubscriptionUpgradeService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;

    public SubscriptionUpgradeService(IDbContextFactory<ClubOsDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<IReadOnlyList<Discipline>> GetDisciplinesAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Disciplines
            .AsNoTracking()
            .Where(d => d.IsActive)
            .OrderBy(d => d.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<Discipline> CreateDisciplineAsync(string code, string name, CancellationToken ct = default)
    {
        var cleanCode = code.Trim().ToUpperInvariant();
        var cleanName = PersianDateHelper.NormalizePersianText(name);
        if (string.IsNullOrWhiteSpace(cleanCode) || string.IsNullOrWhiteSpace(cleanName))
        {
            throw new ArgumentException("کد و نام رشته ورزشی الزامی است.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existing = await db.Disciplines.FirstOrDefaultAsync(d => d.Code == cleanCode, ct).ConfigureAwait(false);
        if (existing is not null)
        {
            existing.Name = cleanName;
            existing.IsActive = true;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return existing;
        }

        var entity = new Discipline
        {
            Code = cleanCode,
            Name = cleanName,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Disciplines.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return entity;
    }

    public async Task<IReadOnlyList<SessionSchedule>> GetSchedulesAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.SessionSchedules
            .AsNoTracking()
            .Include(s => s.Discipline)
            .Where(s => s.IsActive)
            .OrderBy(s => s.DayOfWeek)
            .ThenBy(s => s.StartTime)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<SessionSchedule> CreateScheduleAsync(SessionScheduleInput input, CancellationToken ct = default)
    {
        if (!TimeSpan.TryParse(input.StartTime, out var start))
        {
            throw new ArgumentException("فرمت ساعت شروع نامعتبر است (HH:mm).");
        }
        if (!TimeSpan.TryParse(input.EndTime, out var end) || end <= start)
        {
            throw new ArgumentException("ساعت پایان باید بعد از ساعت شروع باشد.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var schedule = new SessionSchedule
        {
            DisciplineId = input.DisciplineId,
            FacilityId = string.IsNullOrWhiteSpace(input.FacilityId) ? "MAIN_HALL" : input.FacilityId.Trim(),
            Title = PersianDateHelper.NormalizePersianText(input.Title),
            DayOfWeek = input.DayOfWeek,
            StartTime = start,
            EndTime = end,
            Capacity = Math.Max(1, input.Capacity),
            AllowedGender = input.AllowedGender,
            IsActive = true
        };

        db.SessionSchedules.Add(schedule);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return schedule;
    }

    public async Task<IReadOnlyList<MembershipPlan>> GetPlansWithDisciplinesAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.MembershipPlans
            .AsNoTracking()
            .Include(p => p.PlanDisciplines)
            .ThenInclude(pd => pd.Discipline)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<MembershipPlan> CreateMultiSportPlanAsync(CreateMultiSportPlanRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new ArgumentException("عنوان پکیج الزامی است.");
        }

        var totalSessions = request.Disciplines.Count > 0
            ? request.Disciplines.Sum(d => Math.Max(0, d.SessionLimit))
            : 12;

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var plan = new MembershipPlan
        {
            Title = PersianDateHelper.NormalizePersianText(request.Title),
            DurationDays = Math.Max(1, request.DurationDays),
            TotalSessions = totalSessions,
            AllowsUnlimitedSessions = totalSessions == 0,
            PriceIrr = Math.Max(0, request.PriceIrr),
            WeeklyLimit = request.WeeklyLimit is > 0 ? request.WeeklyLimit : null,
            MinPaymentIrr = Math.Max(0, request.MinPaymentIrr),
            IsActive = true
        };

        foreach (var item in request.Disciplines)
        {
            plan.PlanDisciplines.Add(new PlanDiscipline
            {
                DisciplineId = item.DisciplineId,
                SessionLimit = Math.Max(1, item.SessionLimit),
                WeeklyLimit = item.WeeklyLimit is > 0 ? item.WeeklyLimit : null
            });
        }

        db.MembershipPlans.Add(plan);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return plan;
    }

    public async Task<MemberSubscription> EnrollMemberAsync(EnrollSubscriptionRequest request, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == request.MemberId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("عضو مورد نظر یافت نشد.");

        var plan = await db.MembershipPlans
            .Include(p => p.PlanDisciplines)
            .FirstOrDefaultAsync(p => p.Id == request.PlanId, ct)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("پکیج یا تعرفه مورد نظر یافت نشد.");

        var startUtc = request.StartDateUtc ?? DateTime.UtcNow;
        var additionalDays = Math.Max(0, request.AdditionalDays);
        var endUtc = startUtc.AddDays(plan.DurationDays + additionalDays);

        var percentDiscount = request.DiscountPercent > 0
            ? (long)Math.Round(plan.PriceIrr * request.DiscountPercent / 100m, MidpointRounding.AwayFromZero)
            : 0L;
        var totalDiscount = Math.Min(plan.PriceIrr, Math.Max(0, percentDiscount + Math.Max(0, request.DiscountFixedIrr)));
        var netFee = Math.Max(0, plan.PriceIrr - totalDiscount);
        var paid = Math.Max(0, request.PaidAmountIrr);

        if (plan.MinPaymentIrr > 0 && paid < Math.Min(plan.MinPaymentIrr, netFee))
        {
            throw new InvalidOperationException($"حداقل پرداخت اولیه برای این پکیج {plan.MinPaymentIrr:N0} ریال است.");
        }

        var subscription = new MemberSubscription
        {
            MemberId = member.Id,
            PlanId = plan.Id,
            StartDate = startUtc,
            EndDate = endUtc,
            AdditionalDays = additionalDays,
            TotalSessions = plan.AllowsUnlimitedSessions ? 9999 : plan.TotalSessions,
            UsedSessions = 0,
            WeeklyLimit = plan.WeeklyLimit,
            TotalAmountIrr = plan.PriceIrr,
            DiscountIrr = totalDiscount,
            PaidAmountIrr = paid,
            Status = SubscriptionStatus.Active
        };

        foreach (var pd in plan.PlanDisciplines)
        {
            subscription.DisciplineUsages.Add(new SubscriptionDisciplineUsage
            {
                DisciplineId = pd.DisciplineId,
                SessionLimit = pd.SessionLimit,
                UsedSessions = 0,
                WeeklyLimit = pd.WeeklyLimit
            });
        }

        db.MemberSubscriptions.Add(subscription);
        member.Status = MemberStatus.Active;

        member.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return subscription;
    }

    public async Task<IReadOnlyList<MemberSubscription>> GetMemberSubscriptionsAsync(int memberId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.MemberSubscriptions
            .AsNoTracking()
            .Include(s => s.DisciplineUsages)
            .ThenInclude(u => u.Discipline)
            .Where(s => s.MemberId == memberId)
            .OrderByDescending(s => s.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<SubscriptionCheckInResult> CheckInWithRulesAsync(
        int memberId,
        int? disciplineId = null,
        int? lockerNumber = null,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct).ConfigureAwait(false);
        if (member is null)
        {
            return new SubscriptionCheckInResult(false, "عضو یافت نشد.");
        }

        var nowUtc = DateTime.UtcNow;
        var sub = await db.MemberSubscriptions
            .Include(s => s.DisciplineUsages)
            .Where(s => s.MemberId == memberId && s.Status == SubscriptionStatus.Active)
            .OrderByDescending(s => s.EndDate)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (sub is null)
        {
            return new SubscriptionCheckInResult(false, "عضو اشتراک فعالی ندارد.", MemberNumber: member.MemberCode, DisplayMessage: "NO ACTIVE PLAN");
        }

        if (nowUtc > sub.EndDate)
        {
            sub.Status = SubscriptionStatus.Expired;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            if (tx is not null) await tx.CommitAsync(ct).ConfigureAwait(false);
            return new SubscriptionCheckInResult(false, "اعتبار زمانی اشتراک به پایان رسیده است.", sub.Id, 0, MemberNumber: member.MemberCode, DisplayMessage: "EXPIRED");
        }

        if (sub.TotalSessions < 9999 && sub.RemainingSessions <= 0)
        {
            return new SubscriptionCheckInResult(false, "تعداد جلسات اشتراک به پایان رسیده است.", sub.Id, 0, MemberNumber: member.MemberCode, DisplayMessage: "0 SESSIONS");
        }

        // Resolve discipline usage if multi-sport package
        SubscriptionDisciplineUsage? disciplineUsage = null;
        if (sub.DisciplineUsages.Count > 0)
        {
            disciplineUsage = disciplineId.HasValue
                ? sub.DisciplineUsages.FirstOrDefault(u => u.DisciplineId == disciplineId.Value)
                : sub.DisciplineUsages.FirstOrDefault(u => u.RemainingSessions > 0) ?? sub.DisciplineUsages.First();

            if (disciplineUsage is null)
            {
                return new SubscriptionCheckInResult(false, "رشته انتخاب‌شده در پکیج عضو وجود ندارد.", sub.Id, sub.RemainingSessions, MemberNumber: member.MemberCode, DisplayMessage: "INVALID SPORT");
            }

            if (disciplineUsage.RemainingSessions <= 0)
            {
                return new SubscriptionCheckInResult(false, "جلسات این رشته در پکیج به پایان رسیده است.", sub.Id, sub.RemainingSessions, 0, MemberNumber: member.MemberCode, DisplayMessage: "SPORT LIMIT 0");
            }
        }

        // Enforce weekly cap (Iranian calendar week: Saturday -> Friday in Tehran time)
        var effectiveWeeklyLimit = disciplineUsage?.WeeklyLimit ?? sub.WeeklyLimit;
        var weeklyUsed = 0;
        if (effectiveWeeklyLimit is > 0)
        {
            var tehranNow = PersianDateHelper.ToTehranTime(nowUtc);
            var daysSinceSaturday = ((int)tehranNow.DayOfWeek + 1) % 7;
            var weekStartTehran = tehranNow.Date.AddDays(-daysSinceSaturday);
            var weekStartUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(weekStartTehran, DateTimeKind.Unspecified),
                TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran"));

            var weeklyQuery = db.AttendanceRecords.Where(a =>
                a.MemberId == memberId &&
                a.Direction == AttendanceDirection.Entry &&
                a.EnteredAtUtc >= weekStartUtc);

            if (disciplineUsage?.WeeklyLimit is > 0 && disciplineUsage is not null)
            {
                var targetDiscId = disciplineUsage.DisciplineId;
                weeklyQuery = weeklyQuery.Where(a => a.DisciplineId == targetDiscId);
            }

            weeklyUsed = await weeklyQuery.CountAsync(ct).ConfigureAwait(false);
            if (weeklyUsed >= effectiveWeeklyLimit.Value)
            {
                return new SubscriptionCheckInResult(
                    false,
                    $"سقف مجاز ورود هفتگی ({effectiveWeeklyLimit.Value} جلسه) تکمیل شده است.",
                    sub.Id,
                    sub.RemainingSessions,
                    disciplineUsage?.RemainingSessions,
                    weeklyUsed,
                    effectiveWeeklyLimit,
                    MemberNumber: member.MemberCode,
                    DisplayMessage: "WEEKLY LIMIT");
            }
        }

        // Atomic decrement + attendance commit
        if (sub.TotalSessions < 9999)
        {
            sub.UsedSessions += 1;
            if (sub.RemainingSessions <= 0)
            {
                sub.Status = SubscriptionStatus.Completed;
            }
        }

        if (disciplineUsage is not null)
        {
            disciplineUsage.UsedSessions += 1;
        }

        var attendance = new AttendanceRecord
        {
            MemberId = member.Id,
            SubscriptionId = sub.Id,
            DisciplineId = disciplineUsage?.DisciplineId ?? disciplineId,
            Direction = AttendanceDirection.Entry,
            EnteredAtUtc = nowUtc,
            LockerNumber = lockerNumber,
            RemainingSessionsSnapshot = sub.RemainingSessions
        };
        db.AttendanceRecords.Add(attendance);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (tx is not null) await tx.CommitAsync(ct).ConfigureAwait(false);

        var isLastSession = sub.TotalSessions < 9999 && sub.RemainingSessions == 0;
        var lockerLabel = lockerNumber.HasValue ? $"L-{lockerNumber.Value}" : null;
        var displayMsg = isLastSession
            ? $"LAST SESSION | REM: 0"
            : $"WELCOME | REM: {sub.RemainingSessions}";

        return new SubscriptionCheckInResult(
            true,
            isLastSession ? "ورود ثبت شد (جلسه آخر اشتراک)." : "ورود با موفقیت ثبت شد.",
            sub.Id,
            sub.TotalSessions >= 9999 ? null : sub.RemainingSessions,
            disciplineUsage?.RemainingSessions,
            effectiveWeeklyLimit is > 0 ? weeklyUsed + 1 : null,
            effectiveWeeklyLimit,
            isLastSession,
            member.MemberCode,
            lockerLabel,
            displayMsg);
    }
}
