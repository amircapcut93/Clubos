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
            .Where(p => p.PaidAtUtc >= fromUtc && p.Category != PaymentCategory.Expense && p.Category != PaymentCategory.Refund)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var attendances = await db.AttendanceRecords
            .AsNoTracking()
            .Where(a => a.EnteredAtUtc >= fromUtc && !a.IsBlocked)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var members = await db.Members
            .AsNoTracking()
            .Include(m => m.Subscriptions)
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
            .GroupBy(a => a.EnteredAtUtc.ToLocalTime().Hour)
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

        var today = DateTime.Today;
        var soonCutoff = today.AddDays(5);

        var activeCount = 0;
        var expiringCount = 0;
        var expiredCount = 0;
        var graceCount = 0;
        var unsettledGraceCount = 0;
        long totalDebt = 0;
        var attentionList = new List<AttentionMemberDto>();

        foreach (var m in members)
        {
            var latestSub = m.Subscriptions.OrderByDescending(s => s.EndDate).FirstOrDefault();
            var debt = m.Subscriptions.Sum(s => s.DebtAmountIrr);
            totalDebt += debt;

            var unsettled = m.GraceExtensions.Count(g => !g.IsSettled);
            unsettledGraceCount += unsettled;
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
                attentionList.Add(new AttentionMemberDto(m.Id, m.FullName, m.MemberCode, "دارای بدهی", $"{PersianDateHelper.ToPersianDigits(debt.ToString("N0"))} ریال", true));
            }
        }

        var memberSlices = BuildDonutSlices(new (string Label, double Val, string Hex)[]
        {
            ("اشتراک فعال", activeCount, "#00E5A0"),
            ("مهلت موقت", graceCount, "#F59E0B"),
            ("شهریه منقضی", expiredCount, "#EF4444")
        }, isCurrency: false);

        var activeLockerAssignments = await db.LockerAssignments.CountAsync(a => a.IsActive, cancellationToken).ConfigureAwait(false);
        var totalEnabledLockers = boards.Sum(b => b.Lockers.Count(l => l.IsEnabled));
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
            AttentionMembers: attentionList.Take(10).ToList());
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
        sb.AppendLine($"خلاصه,درآمد کل (ریال),{report.TotalRevenueIrr}");
        sb.AppendLine($"خلاصه,تعداد کل تردد,{report.TotalAttendances}");
        sb.AppendLine($"خلاصه,میانگین تردد روزانه,{report.AverageDailyAttendances}");
        sb.AppendLine($"خلاصه,ساعت اوج شلوغی,{report.PeakHourLabel}");
        sb.AppendLine($"خلاصه,اعضای فعال,{report.ActiveMembersCount}");
        sb.AppendLine($"خلاصه,نزدیک انقضا,{report.ExpiringSoonCount}");
        sb.AppendLine($"خلاصه,مهلت‌های تسویه‌نشده,{report.UnsettledGraceCount}");
        sb.AppendLine($"خلاصه,کل بدهی (ریال),{report.TotalDebtIrr}");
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

    private static (DateTime FromUtc, int DaysSpan) ResolveDateRange(ReportPeriod period)
    {
        var localToday = DateTime.Today;
        return period switch
        {
            ReportPeriod.Today => (localToday.ToUniversalTime(), 1),
            ReportPeriod.Last7Days => (localToday.AddDays(-6).ToUniversalTime(), 7),
            ReportPeriod.Last30Days => (localToday.AddDays(-29).ToUniversalTime(), 30),
            ReportPeriod.Last6Months => (localToday.AddMonths(-6).ToUniversalTime(), 180),
            ReportPeriod.ThisYear => (localToday.AddYears(-1).ToUniversalTime(), 365),
            _ => (localToday.AddDays(-29).ToUniversalTime(), 30)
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
        var today = DateTime.Today;

        if (period is ReportPeriod.Last6Months or ReportPeriod.ThisYear)
        {
            for (var i = buckets - 1; i >= 0; i--)
            {
                var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-i);
                var monthEnd = monthStart.AddMonths(1);
                var sum = payments.Where(p => p.PaidAtUtc.ToLocalTime() >= monthStart && p.PaidAtUtc.ToLocalTime() < monthEnd).Sum(p => p.AmountIrr);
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
                var sum = payments.Where(p => p.PaidAtUtc.ToLocalTime() >= day && p.PaidAtUtc.ToLocalTime() < next).Sum(p => p.AmountIrr);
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
            new(2, "مهدی محمدی (نمونه)", "M-01074", "دارای بدهی", "۳,۵۰۰,۰۰۰ ریال مانده", true),
            new(3, "پویا احمدی (نمونه)", "M-01129", "نزدیک انقضا", "۱ جلسه باقیمانده", false),
            new(4, "علی شریفی (نمونه)", "M-01015", "شهریه منقضی", "۳ روز گذشته از انقضا", true)
        };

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
            TotalDebtIrr: 18_500_000,
            RevenueTrend: revTrend,
            HourlyTraffic: hourlyTraffic,
            PaymentMethodSlices: paymentSlices,
            MemberStatusSlices: memberSlices,
            BoardUsages: boardUsages,
            AttentionMembers: attention);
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
