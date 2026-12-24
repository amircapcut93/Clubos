using System.Text;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Services;

public sealed class ReportsService : IReportsService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;

    public ReportsService(IDbContextFactory<ClubOsDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<ComprehensiveReportDto> GetComprehensiveReportAsync(
        ReportPeriod period,
        bool allowSampleFallback = true,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var (fromUtc, daysSpan) = ResolveDateRange(period);

        var payments = await db.PaymentTransactions
            .AsNoTracking()
            .Where(p => p.PaidAtUtc >= fromUtc && p.Category != PaymentCategory.Expense && p.Category != PaymentCategory.Refund && p.Method != PaymentMethod.Contract)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var attendances = await db.AttendanceRecords
            .AsNoTracking()
            .Where(a => a.EnteredAtUtc >= fromUtc && !a.IsBlocked)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var members = await db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions).ThenInclude(s => s.Plan)
            .Include(m => m.GraceExtensions)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var boards = await db.LockerBoards
            .AsNoTracking()
            .Include(b => b.Lockers)
            .OrderBy(b => b.IpAddress)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var hasRealActivity = payments.Count > 0 || attendances.Count > 0 || members.Count > 0;
        if (!hasRealActivity && allowSampleFallback)
        {
            return BuildInteractiveSampleReport(period, boards);
        }

        var totalRevenue = payments.Sum(p => p.AmountIrr);
        var totalEntries = attendances.Count;
        var avgDaily = Math.Max(0, (int)Math.Round((double)totalEntries / Math.Max(1, daysSpan)));

        var hourlyGroups = attendances
            .GroupBy(a => PersianDateHelper.ToTehranTime(a.EnteredAtUtc).Hour)
            .ToDictionary(g => g.Key, g => g.Count());

        var peakHour = hourlyGroups.Count > 0
            ? hourlyGroups.OrderByDescending(kv => kv.Value).First().Key
            : 18;
        var peakHourLabel = $"{PersianDateHelper.ToPersianDigits(peakHour.ToString("00"))}:۰۰ تا {PersianDateHelper.ToPersianDigits(((peakHour + 1) % 24).ToString("00"))}:۰۰";

        var hourlyTraffic = Enumerable.Range(7, 16)
            .Select(h =>
            {
                var count = hourlyGroups.GetValueOrDefault(h);
                return new ChartPointDto(
                    Label: PersianDateHelper.ToPersianDigits($"{h:00}"),
                    Value: count,
                    FormattedValue: $"{PersianDateHelper.ToPersianDigits(count.ToString("N0"))} تردد",
                    SubLabel: $"ساعت {PersianDateHelper.ToPersianDigits($"{h:00}:00")}");
            })
            .ToList();

        var revenueTrend = BuildRevenueTrend(payments, period);

        var posSum = payments.Where(p => p.Method == PaymentMethod.CardPos).Sum(p => p.AmountIrr);
        var transferSum = payments.Where(p => p.Method == PaymentMethod.BankTransfer).Sum(p => p.AmountIrr);
        var cashSum = payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.AmountIrr);
        var paymentSlices = BuildDonutSlices(new (string Label, double Val, string Hex)[]
        {
            ("کارت‌خوان (POS)", posSum, "#00E5A0"),
            ("کارت‌به‌کارت", transferSum, "#38BDF8"),
            ("نقدی", cashSum, "#F59E0B")
        }, isCurrency: true);

        var today = PersianDateHelper.TehranToday;
        var soonCutoff = today.AddDays(5);
        var insuranceSoonCutoff = today.AddDays(30);

        var activeCount = 0;
        var expiringCount = 0;
        var expiredCount = 0;
        var graceCount = 0;
        var unsettledGraceCount = 0;
        var totalGraceDays = 0;
        long totalDebt = 0;
        long totalDiscount = 0;
        var activeInsurance = 0;
        var expiringInsurance = 0;
        var missingOrExpiredInsurance = 0;
        var planCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var attentionList = new List<AttentionMemberDto>();

        foreach (var m in members)
        {
            var latestSub = m.Subscriptions.OrderByDescending(s => s.EndDate).FirstOrDefault();
            var debt = m.Subscriptions.Sum(s => s.DebtAmountIrr);
            var discount = m.Subscriptions.Where(s => s.CreatedAtUtc >= fromUtc).Sum(s => s.DiscountIrr);
            totalDebt += debt;
            totalDiscount += discount;

            if (latestSub is not null)
            {
                var pTitle = latestSub.Plan?.Title ?? "اشتراک آزاد";
                planCounts[pTitle] = planCounts.GetValueOrDefault(pTitle) + 1;
            }

            if (m.HasInsurance && m.InsuranceStartDate.HasValue)
            {
                var exp = PersianDateHelper.GetInsuranceExpiryDate(m.InsuranceStartDate)!.Value;
                if (exp < today)
                {
                    missingOrExpiredInsurance++;
                    attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "بیمه منقضی", $"پایان بیمه: {PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(exp))}", true));
                }
                else if (exp <= insuranceSoonCutoff)
                {
                    activeInsurance++;
                    expiringInsurance++;
                    attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "بیمه نزدیک انقضا", $"تا {PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(exp))}", false));
                }
                else
                {
                    activeInsurance++;
                }
            }
            else
            {
                missingOrExpiredInsurance++;
            }

            var unsettled = m.GraceExtensions.Count(g => !g.IsSettled);
            unsettledGraceCount += unsettled;
            totalGraceDays += m.GraceExtensions.Sum(g => g.DaysAdded);
            var hasGrace = m.GraceExtensions.Any(g => !g.IsSettled && g.NewEndDate.Date >= today);

            if (hasGrace)
            {
                graceCount++;
                attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "مهلت موقت", $"{PersianDateHelper.ToPersianDigits(unsettled.ToString())} مورد تسویه‌نشده", false));
            }
            else if (latestSub is null || latestSub.EndDate.Date < today || latestSub.RemainingSessions <= 0)
            {
                expiredCount++;
                attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "شهریه منقضی", "نیاز به تمدید یا مهلت", true));
            }
            else if (latestSub.EndDate.Date <= soonCutoff || latestSub.RemainingSessions <= 2)
            {
                expiringCount++;
                activeCount++;
                attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "نزدیک انقضا", $"{PersianDateHelper.ToPersianDigits(latestSub.RemainingSessions.ToString())} جلسه باقیمانده", false));
            }
            else
            {
                activeCount++;
            }

            if (debt > 0)
            {
                attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "مانده بدهی", $"{PersianDateHelper.ToPersianDigits((debt / 10).ToString("N0"))} تومان", true));
            }
        }

        var memberSlices = BuildDonutSlices(new (string Label, double Val, string Hex)[]
        {
            ("اشتراک فعال", activeCount, "#00E5A0"),
            ("مهلت موقت", graceCount, "#F59E0B"),
            ("شهریه منقضی", expiredCount, "#EF4444")
        }, isCurrency: false);

        var insuranceSlices = BuildDonutSlices(new (string Label, double Val, string Hex)[]
        {
            ("بیمه معتبر (۱ ساله)", Math.Max(0, activeInsurance - expiringInsurance), "#00E5A0"),
            ("نزدیک انقضا (≤۳۰ روز)", expiringInsurance, "#F59E0B"),
            ("فاقد بیمه / منقضی", missingOrExpiredInsurance, "#EF4444")
        }, isCurrency: false);

        string[] planPalette = ["#00E5A0", "#38BDF8", "#C084FC", "#F59E0B"];
        var sportPlanSlices = planCounts.Count > 0
            ? BuildDonutSlices(
                planCounts.OrderByDescending(kv => kv.Value)
                    .Select((kv, idx) => (kv.Key, (double)kv.Value, planPalette[idx % planPalette.Length]))
                    .ToArray(),
                isCurrency: false)
            : BuildDonutSlices(new (string, double, string)[]
            {
                ("بدنسازی هر روز", 0, "#00E5A0"),
                ("بدنسازی ۳ روز در هفته", 0, "#38BDF8")
            }, isCurrency: false);

        var activeLockerAssignments = await db.LockerAssignments.CountAsync(a => a.IsActive, cancellationToken).ConfigureAwait(false);
        var totalEnabledLockers = boards.Sum(b => b.Lockers.Count(l => l.IsEnabled));
        var reservedLockersCount = boards.Sum(b => b.Lockers.Count(l => l.ReservedForMemberId.HasValue));
        var disabledLockersCount = boards.Sum(b => b.Lockers.Count(l => !l.IsEnabled));
        var lockerUtilPct = totalEnabledLockers > 0
            ? Math.Round((double)activeLockerAssignments / totalEnabledLockers * 100.0, 1)
            : 0.0;

        var boardUsages = boards.Select(b =>
        {
            var lockerNums = b.Lockers.Select(l => l.LockerNumber).ToHashSet();
            var opens = attendances.Count(a => a.LockerNumber.HasValue && lockerNums.Contains(a.LockerNumber.Value));
            var util = totalEntries > 0 ? Math.Round((double)opens / totalEntries * 100.0, 1) : 0.0;
            return new BoardUsageItemDto(b.Name, b.IpAddress, b.Lockers.Count(l => l.IsEnabled), opens, util);
        }).ToList();

        return new ComprehensiveReportDto(
            Period: period,
            IsSampleData: false,
            TotalRevenueIrr: totalRevenue,
            RevenueGrowthPercent: 0,
            TotalAttendances: totalEntries,
            AverageDailyAttendances: avgDaily,
            PeakHourLabel: peakHourLabel,
            ActiveMembersCount: activeCount,
            ExpiringSoonCount: expiringCount,
            LockerUtilizationPercent: lockerUtilPct,
            UnsettledGraceCount: unsettledGraceCount,
            TotalDebtIrr: totalDebt,
            RevenueTrend: revenueTrend,
            HourlyTraffic: hourlyTraffic,
            PaymentMethodSlices: paymentSlices,
            MemberStatusSlices: memberSlices,
            BoardUsages: boardUsages,
            AttentionMembers: attentionList.Take(12).ToList(),
            TotalDiscountIrr: totalDiscount,
            ActiveInsuranceCount: activeInsurance,
            ExpiringInsuranceSoonCount: expiringInsurance,
            ExpiredOrMissingInsuranceCount: missingOrExpiredInsurance,
            ReservedLockersCount: reservedLockersCount,
            DisabledLockersCount: disabledLockersCount,
            TotalGraceDaysGranted: totalGraceDays,
            SportPlanSlices: sportPlanSlices,
            InsuranceStatusSlices: insuranceSlices);
    }

    public async Task<string> ExportSummaryCsvAsync(
        ComprehensiveReportDto report,
        string exportDirectory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(exportDirectory);
        var fileName = $"ClubOS_Report_{report.Period}_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
        var fullPath = Path.Combine(exportDirectory, fileName);

        var sb = new StringBuilder();
        sb.AppendLine("بخش,شاخص,مقدار");
        sb.AppendLine($"خلاصه,درآمد کل (تومان),{report.TotalRevenueIrr / 10}");
        sb.AppendLine($"خلاصه,کل تخفیف‌های ثبت‌شده (تومان),{report.TotalDiscountIrr / 10}");
        sb.AppendLine($"خلاصه,کل مانده بدهی (تومان),{report.TotalDebtIrr / 10}");
        sb.AppendLine($"خلاصه,تعداد کل تردد,{report.TotalAttendances}");
        sb.AppendLine($"خلاصه,میانگین تردد روزانه,{report.AverageDailyAttendances}");
        sb.AppendLine($"خلاصه,ساعت اوج شلوغی (تهران),{report.PeakHourLabel}");
        sb.AppendLine($"خلاصه,اعضای فعال,{report.ActiveMembersCount}");
        sb.AppendLine($"خلاصه,نزدیک انقضا,{report.ExpiringSoonCount}");
        sb.AppendLine($"خلاصه,بیمه ورزشی معتبر,{report.ActiveInsuranceCount}");
        sb.AppendLine($"خلاصه,بیمه منقضی یا بدون بیمه,{report.ExpiredOrMissingInsuranceCount}");
        sb.AppendLine($"خلاصه,کمدهای رزروی اختصاصی,{report.ReservedLockersCount}");
        sb.AppendLine($"خلاصه,مهلت‌های تسویه‌نشده,{report.UnsettledGraceCount}");
        sb.AppendLine();
        sb.AppendLine("روند درآمد,برچسب,مبلغ (ریال)");
        foreach (var pt in report.RevenueTrend)
        {
            sb.AppendLine($"درآمد,{pt.Label},{(long)pt.Value}");
        }
        sb.AppendLine();
        sb.AppendLine("تردد ساعتی,ساعت,تعداد تردد");
        foreach (var pt in report.HourlyTraffic)
        {
            sb.AppendLine($"تردد,{pt.SubLabel ?? pt.Label},{(int)pt.Value}");
        }

        await File.WriteAllTextAsync(fullPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken).ConfigureAwait(false);
        return fullPath;
    }

    public async Task<MemberGraphicalReportDto?> GetMemberGraphicalReportAsync(
        int memberId,
        CancellationToken cancellationToken = default)
    {
        if (memberId <= 0)
        {
            return BuildSampleMemberReport();
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions).ThenInclude(s => s.Plan)
            .Include(m => m.Attendances)
            .Include(m => m.Payments)
            .Include(m => m.GraceExtensions)
            .Include(m => m.Fingerprints)
            .FirstOrDefaultAsync(m => m.Id == memberId, cancellationToken).ConfigureAwait(false);

        if (member is null)
        {
            return null;
        }

        var reservedLocker = await db.Lockers
            .AsNoTracking()
            .Where(l => l.ReservedForMemberId == member.Id)
            .Select(l => (int?)l.LockerNumber)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var validAttendances = member.Attendances
            .Where(a => !a.IsBlocked)
            .OrderByDescending(a => a.EnteredAtUtc)
            .ToList();

        var durations = validAttendances
            .Where(a => a.ExitedAtUtc.HasValue && a.ExitedAtUtc.Value > a.EnteredAtUtc)
            .Select(a => (int)Math.Round((a.ExitedAtUtc!.Value - a.EnteredAtUtc).TotalMinutes))
            .Where(min => min is > 0 and < 600)
            .ToList();

        var avgDuration = durations.Count > 0 ? (int)Math.Round(durations.Average()) : 0;

        var today = PersianDateHelper.TehranToday;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var thisMonthCount = validAttendances.Count(a => PersianDateHelper.ToTehranTime(a.EnteredAtUtc) >= monthStart);

        var monthly = new List<ChartPointDto>(6);
        for (var i = 5; i >= 0; i--)
        {
            var mStart = monthStart.AddMonths(-i);
            var mEnd = mStart.AddMonths(1);
            var cnt = validAttendances.Count(a => PersianDateHelper.ToTehranTime(a.EnteredAtUtc) >= mStart && PersianDateHelper.ToTehranTime(a.EnteredAtUtc) < mEnd);
            var label = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(mStart)[..7]);
            monthly.Add(new ChartPointDto(label, cnt, $"{PersianDateHelper.ToPersianDigits(cnt.ToString())} جلسه", label));
        }

        var persianWeekOrder = new (DayOfWeek Day, string Label)[]
        {
            (DayOfWeek.Saturday, "شنبه"),
            (DayOfWeek.Sunday, "یکشنبه"),
            (DayOfWeek.Monday, "دوشنبه"),
            (DayOfWeek.Tuesday, "سه‌شنبه"),
            (DayOfWeek.Wednesday, "چهارشنبه"),
            (DayOfWeek.Thursday, "پنجشنبه"),
            (DayOfWeek.Friday, "جمعه")
        };

        var weekdayPattern = persianWeekOrder.Select(w =>
        {
            var cnt = validAttendances.Count(a => PersianDateHelper.ToTehranTime(a.EnteredAtUtc).DayOfWeek == w.Day);
            return new ChartPointDto(w.Label, cnt, $"{PersianDateHelper.ToPersianDigits(cnt.ToString())} ورود", w.Label);
        }).ToList();

        var orderedSubs = member.Subscriptions.OrderByDescending(s => s.EndDate).ToList();
        var latestSub = orderedSubs.FirstOrDefault();
        var hasActiveGrace = member.GraceExtensions.Any(g => !g.IsSettled && g.NewEndDate.Date >= today);
        var statusLabel = hasActiveGrace
            ? "مهلت موقت فعال"
            : (latestSub is null || latestSub.EndDate.Date < today || latestSub.RemainingSessions <= 0 ? "شهریه منقضی" : "اشتراک فعال");

        var totalPaid = member.Payments.Sum(p => p.AmountIrr);
        if (totalPaid == 0) totalPaid = orderedSubs.Sum(s => s.PaidAmountIrr);
        var totalDebt = orderedSubs.Sum(s => s.DebtAmountIrr);
        var totalDiscount = orderedSubs.Sum(s => s.DiscountIrr);

        var lockerDistribution = validAttendances
            .GroupBy(a => a.LockerNumber)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key ?? int.MaxValue)
            .Take(6)
            .Select(g =>
            {
                var label = g.Key.HasValue
                    ? $"کمد {PersianDateHelper.ToPersianDigits(g.Key.Value.ToString())}"
                    : "بدون کمد";
                var cnt = g.Count();
                return new ChartPointDto(label, cnt, $"{PersianDateHelper.ToPersianDigits(cnt.ToString())} بار", label);
            })
            .ToList();

        return new MemberGraphicalReportDto(
            MemberId: member.Id,
            IsSamplePreview: false,
            FullName: member.FullName,
            MemberCode: member.MemberCode,
            PhoneNumber: member.PhoneNumber,
            RegisteredAtUtc: member.CreatedAtUtc,
            FingerprintsCount: Math.Max(member.Fingerprints.Count, member.FingerprintSlotId.HasValue ? 1 : 0),
            ReservedLockerNumber: reservedLocker,
            HasInsurance: member.HasInsurance,
            InsuranceStartDate: member.InsuranceStartDate,
            CurrentStatusLabel: statusLabel,
            TotalAttendances: validAttendances.Count,
            ThisMonthAttendances: thisMonthCount,
            AverageDurationMinutes: avgDuration,
            TotalPaidIrr: totalPaid,
            TotalDebtIrr: totalDebt,
            TotalGraceDays: member.GraceExtensions.Sum(g => g.DaysAdded),
            SubscriptionsCount: orderedSubs.Count,
            MonthlyAttendances: monthly,
            WeekdayPattern: weekdayPattern,
            Subscriptions: orderedSubs.Select(s => new SubscriptionItemDto(
                s.Id, s.Plan?.Title ?? "اشتراک آزاد", s.StartDate, s.EndDate,
                s.TotalSessions, s.UsedSessions, s.RemainingSessions,
                s.TotalAmountIrr, s.PaidAmountIrr, s.DebtAmountIrr, s.Status, s.DiscountIrr)).ToList(),
            GraceExtensions: member.GraceExtensions.OrderByDescending(g => g.GrantedAtUtc).Select(g => new GraceExtensionItemDto(
                g.Id, g.DaysAdded, g.SessionsAdded, g.PreviousEndDate, g.NewEndDate,
                g.Reason, g.GrantedBy, g.GrantedAtUtc, g.IsSettled, g.SettledAtUtc)).ToList(),
            Attendances: member.Attendances.OrderByDescending(a => a.EnteredAtUtc).Take(30).Select(a => new MemberAttendanceHistoryItemDto(
                a.EnteredAtUtc,
                a.ExitedAtUtc,
                a.ExitedAtUtc.HasValue && a.ExitedAtUtc.Value > a.EnteredAtUtc ? (int)Math.Round((a.ExitedAtUtc.Value - a.EnteredAtUtc).TotalMinutes) : null,
                a.LockerNumber,
                a.IsBlocked)).ToList(),
            TotalDiscountIrr: totalDiscount,
            LockerDistribution: lockerDistribution);
    }

    public async Task<string> ExportMemberReportCsvAsync(
        MemberGraphicalReportDto report,
        string exportDirectory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(exportDirectory);
        var rawCode = string.IsNullOrWhiteSpace(report.MemberCode) ? $"Member_{report.MemberId}" : report.MemberCode.Trim();
        var invalidChars = Path.GetInvalidFileNameChars();
        var safeCode = new string(rawCode.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray());
        var fullPath = Path.Combine(exportDirectory, $"ClubOS_MemberReport_{safeCode}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

        static string CsvCell(string? v)
        {
            if (string.IsNullOrEmpty(v)) return string.Empty;
            var s = v.Replace("\"", "\"\"");
            return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{s}\"" : s;
        }

        var sb = new StringBuilder();
        sb.AppendLine("بخش,شرح,مقدار");
        sb.AppendLine($"مشخصات,نام عضو,{CsvCell(report.FullName)}");
        sb.AppendLine($"مشخصات,کد عضو,{CsvCell(report.MemberCode)}");
        sb.AppendLine($"مشخصات,وضعیت,{CsvCell(report.CurrentStatusLabel)}");
        sb.AppendLine($"خلاصه,کل ورودها,{report.TotalAttendances}");
        sb.AppendLine($"خلاصه,ورودهای این ماه,{report.ThisMonthAttendances}");
        sb.AppendLine($"خلاصه,میانگین مدت تمرین (دقیقه),{report.AverageDurationMinutes}");
        sb.AppendLine($"خلاصه,کل پرداختی (ریال),{report.TotalPaidIrr}");
        sb.AppendLine($"خلاصه,کل تخفیف (ریال),{report.TotalDiscountIrr}");
        sb.AppendLine($"خلاصه,بدهی (ریال),{report.TotalDebtIrr}");
        sb.AppendLine($"خلاصه,کل مهلت موقت (روز),{report.TotalGraceDays}");
        sb.AppendLine();
        sb.AppendLine("سوابق ورود و خروج,ورود,خروج,مدت (دقیقه),کمد");
        foreach (var a in report.Attendances)
        {
            var entry = PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(a.EnteredAtUtc));
            var exit = a.ExitedAtUtc.HasValue ? PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(a.ExitedAtUtc.Value)) : "حاضر";
            sb.AppendLine($"تردد,{CsvCell(entry)},{CsvCell(exit)},{a.DurationMinutes?.ToString() ?? "-"},{a.LockerNumber?.ToString() ?? "-"}");
        }

        await File.WriteAllTextAsync(fullPath, sb.ToString(), new UTF8Encoding(true), cancellationToken).ConfigureAwait(false);
        return fullPath;
    }

    private static MemberGraphicalReportDto BuildSampleMemberReport()
    {
        var now = DateTime.UtcNow;
        return new MemberGraphicalReportDto(
            MemberId: 0,
            IsSamplePreview: true,
            FullName: "امیرحسین کریمی (پیش‌نمایش نمونه)",
            MemberCode: "M-01042",
            PhoneNumber: "0912-345-6789",
            RegisteredAtUtc: now.AddMonths(-6),
            FingerprintsCount: 3,
            ReservedLockerNumber: 15,
            HasInsurance: true,
            InsuranceStartDate: PersianDateHelper.TehranToday.AddMonths(-3),
            CurrentStatusLabel: "اشتراک فعال",
            TotalAttendances: 74,
            ThisMonthAttendances: 11,
            AverageDurationMinutes: 82,
            TotalPaidIrr: 84_000_000,
            TotalDebtIrr: 0,
            TotalGraceDays: 2,
            SubscriptionsCount: 5,
            MonthlyAttendances:
            [
                new("۱۴۰۵/۰۴", 10, "۱۰ جلسه"),
                new("۱۴۰۵/۰۵", 13, "۱۳ جلسه"),
                new("۱۴۰۵/۰۶", 15, "۱۵ جلسه"),
                new("۱۴۰۵/۰۷", 12, "۱۲ جلسه"),
                new("۱۴۰۵/۰۸", 13, "۱۳ جلسه"),
                new("۱۴۰۵/۰۹", 11, "۱۱ جلسه")
            ],
            WeekdayPattern:
            [
                new("شنبه", 16, "۱۶ ورود"),
                new("یکشنبه", 7, "۷ ورود"),
                new("دوشنبه", 15, "۱۵ ورود"),
                new("سه‌شنبه", 6, "۶ ورود"),
                new("چهارشنبه", 17, "۱۷ ورود"),
                new("پنجشنبه", 11, "۱۱ ورود"),
                new("جمعه", 2, "۲ ورود")
            ],
            Subscriptions:
            [
                new(1, "بدنسازی هر روز", DateTime.Today.AddDays(-12), DateTime.Today.AddDays(18), 26, 5, 21, 25_000_000, 23_000_000, 0, SubscriptionStatus.Active, 2_000_000),
                new(2, "بدنسازی ۳ روز در هفته", DateTime.Today.AddDays(-43), DateTime.Today.AddDays(-13), 12, 12, 0, 20_000_000, 20_000_000, 0, SubscriptionStatus.Completed, 0)
            ],
            GraceExtensions:
            [
                new(1, 2, 2, DateTime.Today.AddDays(-14), DateTime.Today.AddDays(-12), "مهلت موقت پرداخت شهریه", "Reception", now.AddDays(-14), true, now.AddDays(-12))
            ],
            Attendances:
            [
                new(now.AddHours(-2), now.AddMinutes(-35), 85, 15, false),
                new(now.AddDays(-2).AddHours(-3), now.AddDays(-2).AddHours(-1).AddMinutes(-40), 80, 15, false),
                new(now.AddDays(-4).AddHours(-4), now.AddDays(-4).AddHours(-2).AddMinutes(-30), 90, 15, false)
            ],
            TotalDiscountIrr: 2_000_000,
            LockerDistribution:
            [
                new("کمد ۱۵", 38, "۳۸ بار", "کمد ۱۵"),
                new("کمد ۱۴", 12, "۱۲ بار", "کمد ۱۴"),
                new("کمد ۱۶", 7, "۷ بار", "کمد ۱۶")
            ]);
    }

    private static (DateTime FromUtc, int DaysSpan) ResolveDateRange(ReportPeriod period)
    {
        var tehranToday = PersianDateHelper.TehranToday;
        var tehranOffset = TimeSpan.FromMinutes(210);
        DateTime ToUtcFromTehranDate(DateTime d) => DateTime.SpecifyKind(d - tehranOffset, DateTimeKind.Utc);
        return period switch
        {
            ReportPeriod.Today => (ToUtcFromTehranDate(tehranToday), 1),
            ReportPeriod.Last7Days => (ToUtcFromTehranDate(tehranToday.AddDays(-6)), 7),
            ReportPeriod.Last30Days => (ToUtcFromTehranDate(tehranToday.AddDays(-29)), 30),
            ReportPeriod.Last6Months => (ToUtcFromTehranDate(tehranToday.AddMonths(-6)), 180),
            ReportPeriod.ThisYear => (ToUtcFromTehranDate(tehranToday.AddYears(-1)), 365),
            _ => (ToUtcFromTehranDate(tehranToday.AddDays(-29)), 30)
        };
    }

    private static IReadOnlyList<ChartPointDto> BuildRevenueTrend(IReadOnlyList<Core.Entities.PaymentTransaction> payments, ReportPeriod period)
    {
        var buckets = period switch
        {
            ReportPeriod.Today => 6,
            ReportPeriod.Last7Days => 7,
            ReportPeriod.Last30Days => 10,
            ReportPeriod.Last6Months => 6,
            _ => 6
        };

        var list = new List<ChartPointDto>(buckets);
        var today = PersianDateHelper.TehranToday;

        if (period is ReportPeriod.Last6Months or ReportPeriod.ThisYear)
        {
            for (var i = buckets - 1; i >= 0; i--)
            {
                var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-i);
                var monthEnd = monthStart.AddMonths(1);
                var sum = payments.Where(p => PersianDateHelper.ToTehranTime(p.PaidAtUtc) >= monthStart && PersianDateHelper.ToTehranTime(p.PaidAtUtc) < monthEnd).Sum(p => p.AmountIrr);
                var label = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(monthStart)[..7]);
                list.Add(new ChartPointDto(label, sum, FormatMillionToman(sum)));
            }
        }
        else
        {
            for (var i = buckets - 1; i >= 0; i--)
            {
                var day = today.AddDays(-i);
                var next = day.AddDays(1);
                var sum = payments.Where(p => PersianDateHelper.ToTehranTime(p.PaidAtUtc) >= day && PersianDateHelper.ToTehranTime(p.PaidAtUtc) < next).Sum(p => p.AmountIrr);
                var label = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(day)[5..]);
                list.Add(new ChartPointDto(label, sum, FormatMillionToman(sum)));
            }
        }

        return list;
    }

    private static IReadOnlyList<DonutSliceDto> BuildDonutSlices((string Label, double Val, string Hex)[] raw, bool isCurrency)
    {
        var total = raw.Sum(x => x.Val);
        return raw.Select(x =>
        {
            var pct = total > 0 ? Math.Round(x.Val / total * 100.0, 1) : 0.0;
            var formatted = isCurrency
                ? FormatMillionToman((long)x.Val)
                : $"{PersianDateHelper.ToPersianDigits(((int)x.Val).ToString("N0"))} نفر";
            return new DonutSliceDto(x.Label, x.Val, pct, x.Hex, formatted);
        }).ToList();
    }

    private static ComprehensiveReportDto BuildInteractiveSampleReport(ReportPeriod period, IReadOnlyList<Core.Entities.LockerBoard> boards)
    {
        var scale = period switch
        {
            ReportPeriod.Today => 0.05,
            ReportPeriod.Last7Days => 0.28,
            ReportPeriod.Last30Days => 1.0,
            ReportPeriod.Last6Months => 5.4,
            ReportPeriod.ThisYear => 10.6,
            _ => 1.0
        };

        var totalRevenue = (long)(485_000_000L * scale);
        var totalEntries = Math.Max(18, (int)(2_840 * scale));
        var avgDaily = period == ReportPeriod.Today ? totalEntries : Math.Max(42, (int)(95 * (scale >= 1 ? 1.0 : 0.92)));

        var trendLabels = period switch
        {
            ReportPeriod.Today => new[] { "۰۸:۰۰", "۱۱:۰۰", "۱۴:۰۰", "۱۷:۰۰", "۲۰:۰۰", "۲۲:۰۰" },
            ReportPeriod.Last7Days => new[] { "شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه" },
            ReportPeriod.Last30Days => new[] { "هفته ۱", "هفته ۲", "هفته ۳", "هفته ۴", "هفته ۵", "امروز" },
            _ => new[] { "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر" }
        };

        double[] pattern = [0.68, 0.82, 0.75, 0.94, 0.88, 1.0, 0.72];
        var revTrend = trendLabels.Select((lbl, idx) =>
        {
            var val = (long)((totalRevenue / (double)trendLabels.Length) * pattern[idx % pattern.Length]);
            return new ChartPointDto(lbl, val, FormatMillionToman(val), lbl);
        }).ToList();

        int[] hourlyWeights = [12, 24, 38, 45, 32, 26, 22, 30, 52, 74, 96, 118, 108, 86, 54, 21];
        var hourlyTraffic = Enumerable.Range(7, hourlyWeights.Length).Select((hour, i) =>
        {
            var count = Math.Max(2, (int)(hourlyWeights[i] * Math.Max(0.25, Math.Min(scale, 2.5))));
            return new ChartPointDto(
                PersianDateHelper.ToPersianDigits($"{hour:00}"),
                count,
                $"{PersianDateHelper.ToPersianDigits(count.ToString("N0"))} تردد",
                $"ساعت {PersianDateHelper.ToPersianDigits($"{hour:00}:00")} تا {PersianDateHelper.ToPersianDigits($"{hour + 1:00}:00")}");
        }).ToList();

        var paymentSlices = BuildDonutSlices(new (string, double, string)[]
        {
            ("کارت‌خوان (POS)", totalRevenue * 0.64, "#00E5A0"),
            ("کارت‌به‌کارت", totalRevenue * 0.24, "#38BDF8"),
            ("نقدی", totalRevenue * 0.12, "#F59E0B")
        }, isCurrency: true);

        var memberSlices = BuildDonutSlices(new (string, double, string)[]
        {
            ("اشتراک فعال", 512, "#00E5A0"),
            ("نزدیک انقضا", 68, "#38BDF8"),
            ("مهلت موقت", 19, "#F59E0B"),
            ("شهریه منقضی", 160, "#EF4444")
        }, isCurrency: false);

        double[] boardWeights = [0.92, 0.85, 0.68, 0.79, 0.74, 0.56];
        var boardUsages = boards.Count > 0
            ? boards.Select((b, idx) => new BoardUsageItemDto(
                b.Name,
                b.IpAddress,
                b.Lockers.Count,
                (int)(totalEntries * (boardWeights[idx % boardWeights.Length] / 4.5)),
                Math.Round(boardWeights[idx % boardWeights.Length] * 100.0, 1))).ToList()
            : new List<BoardUsageItemDto>
            {
                new("برد کمد ۱ (.201)", "192.168.1.201", 16, 480, 92.0),
                new("برد کمد ۲ (.202)", "192.168.1.202", 16, 430, 85.0),
                new("برد کمد ۳ (.203)", "192.168.1.203", 12, 310, 68.0),
                new("برد کمد ۴ (.204)", "192.168.1.204", 16, 395, 79.0),
                new("برد کمد ۵ (.205)", "192.168.1.205", 16, 360, 74.0),
                new("برد کمد ۶ (.206)", "192.168.1.206", 8, 220, 56.0)
            };

        var attention = new List<AttentionMemberDto>
        {
            new(1, "سعید رضایی (نمونه)", "M-01108", "مهلت موقت", "۲ روز مهلت • تسویه‌نشده", false),
            new(2, "مهدی محمدی (نمونه)", "M-01074", "مانده بدهی", "۵۰۰,۰۰۰ تومان مانده", true),
            new(3, "پویا احمدی (نمونه)", "M-01129", "بیمه نزدیک انقضا", "۱۲ روز تا پایان بیمه ۱ ساله", false),
            new(4, "علی شریفی (نمونه)", "M-01015", "شهریه منقضی", "۳ روز گذشته از انقضا", true)
        };

        var sportPlansSample = BuildDonutSlices(new (string, double, string)[]
        {
            ("بدنسازی هر روز (۲۶ جلسه)", 342, "#00E5A0"),
            ("بدنسازی ۳ روز در هفته (۱۲ جلسه)", 238, "#38BDF8")
        }, isCurrency: false);

        var insuranceSample = BuildDonutSlices(new (string, double, string)[]
        {
            ("بیمه معتبر (۱ ساله)", 492, "#00E5A0"),
            ("نزدیک انقضا (≤۳۰ روز)", 46, "#F59E0B"),
            ("فاقد بیمه / منقضی", 221, "#EF4444")
        }, isCurrency: false);

        return new ComprehensiveReportDto(
            Period: period,
            IsSampleData: true,
            TotalRevenueIrr: totalRevenue,
            RevenueGrowthPercent: 14.6,
            TotalAttendances: totalEntries,
            AverageDailyAttendances: avgDaily,
            PeakHourLabel: "۱۸:۰۰ تا ۱۹:۰۰",
            ActiveMembersCount: 580,
            ExpiringSoonCount: 68,
            LockerUtilizationPercent: 76.5,
            UnsettledGraceCount: 19,
            TotalDebtIrr: 185_000_000,
            RevenueTrend: revTrend,
            HourlyTraffic: hourlyTraffic,
            PaymentMethodSlices: paymentSlices,
            MemberStatusSlices: memberSlices,
            BoardUsages: boardUsages,
            AttentionMembers: attention,
            TotalDiscountIrr: (long)(34_000_000L * scale),
            ActiveInsuranceCount: 538,
            ExpiringInsuranceSoonCount: 46,
            ExpiredOrMissingInsuranceCount: 221,
            ReservedLockersCount: 6,
            DisabledLockersCount: 7,
            TotalGraceDaysGranted: 34,
            SportPlanSlices: sportPlansSample,
            InsuranceStatusSlices: insuranceSample);
    }

    private static string FormatMillionToman(long irr)
    {
        var toman = irr / 10.0;
        if (toman >= 1_000_000)
        {
            return $"{PersianDateHelper.ToPersianDigits((toman / 1_000_000.0).ToString("0.#"))} م.تومان";
        }
        return $"{PersianDateHelper.ToPersianDigits(toman.ToString("N0"))} تومان";
    }
}
