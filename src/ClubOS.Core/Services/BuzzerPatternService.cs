using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;

namespace ClubOS.Core.Services;

/// <summary>
/// منبع واحد الگوهای صدای بوق چندحالته در هسته ClubOS.
/// بدون هیچ تماس سخت‌افزاری؛ فقط تعریف الگو و تصمیم‌گیری منطقی بر اساس وضعیت عضو.
/// </summary>
public sealed class BuzzerPatternService : IBuzzerService
{
    private static readonly IReadOnlyList<BuzzerPatternProfile> Catalog =
    [
        new(
            Pattern: BuzzerPattern.SuccessEntry,
            Key: "entry-ok",
            Title: "ورود موفق / مجاز",
            TriggerDescription: "اثرانگشت معتبر، اشتراک فعال و بدهی صفر",
            ToneSummary: "دو بوق کوتاه صعودی (۸۸۰ ← ۱۳۲۰ هرتز)",
            TotalDurationMs: 300,
            BeepCount: 2,
            Segments:
            [
                new BuzzerToneSegment(880, 95, 65),
                new BuzzerToneSegment(1320, 140, 0)
            ]),
        new(
            Pattern: BuzzerPattern.SuccessExit,
            Key: "exit-ok",
            Title: "خروج موفق",
            TriggerDescription: "ثبت خروج عضو و آزادسازی کمد",
            ToneSummary: "دو بوق کوتاه نزولی (۸۸۰ ← ۶۶۰ هرتز)",
            TotalDurationMs: 250,
            BeepCount: 2,
            Segments:
            [
                new BuzzerToneSegment(880, 100, 50),
                new BuzzerToneSegment(660, 100, 0)
            ]),
        new(
            Pattern: BuzzerPattern.DoubleScanCooldown,
            Key: "cooldown",
            Title: "تردد تکراری (کول‌داون)",
            TriggerDescription: "اسکن مجدد در بازه کوتاه پس از ورود؛ بدون کسر جلسه اضافه",
            ToneSummary: "یک بوق ملایم متوسط (۵۸۷ هرتز)",
            TotalDurationMs: 150,
            BeepCount: 1,
            Segments:
            [
                new BuzzerToneSegment(587, 150, 0)
            ]),
        new(
            Pattern: BuzzerPattern.LockerReopen,
            Key: "locker",
            Title: "باز / بسته شدن کمد",
            TriggerDescription: "بازگشایی مجدد کمد از ترمینال .۱۰۲ یا عملیات کمد",
            ToneSummary: "یک تقه دو نتی کوتاه (۵۲۰ ← ۷۸۰ هرتز)",
            TotalDurationMs: 240,
            BeepCount: 2,
            Segments:
            [
                new BuzzerToneSegment(520, 70, 55),
                new BuzzerToneSegment(780, 115, 0)
            ]),
        new(
            Pattern: BuzzerPattern.WarningDebtOrExpiry,
            Key: "warning",
            Title: "هشدار / نزدیک انقضا یا بدهی",
            TriggerDescription: "بدهی باز، مهلت موقت فعال، یا ۳ روز/۳ جلسه پایانی اشتراک",
            ToneSummary: "سه بوق هم‌ارتفاع و متوسط (۶۶۰ هرتز)",
            TotalDurationMs: 610,
            BeepCount: 3,
            Segments:
            [
                new BuzzerToneSegment(660, 140, 95),
                new BuzzerToneSegment(660, 140, 95),
                new BuzzerToneSegment(660, 140, 0)
            ]),
        new(
            Pattern: BuzzerPattern.ErrorDenied,
            Key: "blocked",
            Title: "خطا / ناشناخته یا مسدود",
            TriggerDescription: "اثرانگشت ناشناس، اشتراک منقضی یا حساب غیرفعال",
            ToneSummary: "دو بوق بم و طولانی (۲۲۰ ← ۱۸۵ هرتز)",
            TotalDurationMs: 1090,
            BeepCount: 2,
            Segments:
            [
                new BuzzerToneSegment(220, 420, 130),
                new BuzzerToneSegment(185, 540, 0)
            ]),
        new(
            Pattern: BuzzerPattern.ErrorNoLocker,
            Key: "no-locker",
            Title: "کمد آزاد یافت نشد / خطای عملیاتی",
            TriggerDescription: "نبود کمد آزاد هنگام ورود عضو مجاز",
            ToneSummary: "سه بوق کوتاه سریع (۳۲۰ هرتز)",
            TotalDurationMs: 310,
            BeepCount: 3,
            Segments:
            [
                new BuzzerToneSegment(320, 70, 50),
                new BuzzerToneSegment(320, 70, 50),
                new BuzzerToneSegment(320, 70, 0)
            ])
    ];

    private static readonly BuzzerPatternProfile SilentProfile = new(
        Pattern: BuzzerPattern.None,
        Key: "none",
        Title: "بدون بوق",
        TriggerDescription: "حالت ساکت پیش‌فرض",
        ToneSummary: "بدون صدا",
        TotalDurationMs: 0,
        BeepCount: 0,
        Segments: []);

    private static readonly IReadOnlyDictionary<BuzzerPattern, BuzzerPatternProfile> ByPattern =
        Catalog.ToDictionary(p => p.Pattern);

    public IReadOnlyList<BuzzerPatternProfile> GetPatterns() => Catalog;

    public BuzzerPatternProfile GetProfile(BuzzerPattern pattern)
        => ByPattern.TryGetValue(pattern, out var profile) ? profile : SilentProfile;

    public BuzzerPattern ResolveForEntry(
        long totalDebtIrr,
        bool isGraceActive,
        int daysUntilExpiry,
        int remainingSessionsAfterEntry)
    {
        if (totalDebtIrr > 0 || isGraceActive || daysUntilExpiry <= 3 || remainingSessionsAfterEntry <= 3)
        {
            return BuzzerPattern.WarningDebtOrExpiry;
        }

        return BuzzerPattern.SuccessEntry;
    }
}
