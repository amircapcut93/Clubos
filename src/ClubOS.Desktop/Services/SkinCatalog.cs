namespace ClubOS.Desktop.Services;

public sealed record UiSkinDefinition(
    string Key,
    string DisplayName,
    string Description,
    string CssHref,
    string PrimaryHex,
    string SecondaryHex,
    string SurfacePreviewHex,
    bool IsDark);

public static class SkinCatalog
{
    public const string DefaultSkinKey = "alpha-dark";

    public static IReadOnlyList<UiSkinDefinition> AvailableSkins { get; } =
    [
        new(
            Key: "alpha-dark",
            DisplayName: "آلفا دارک v5 (پیش‌فرض)",
            Description: "پوسته مرجع باشگاه آلفا با سرمه‌ای تیره و سبز زمردی ورزشی",
            CssHref: "skins/alpha-dark.css",
            PrimaryHex: "#00E5A0",
            SecondaryHex: "#38BDF8",
            SurfacePreviewHex: "#121821",
            IsDark: true),
        new(
            Key: "obsidian-orange",
            DisplayName: "آبسیدین نارنجی",
            Description: "کنتراست بالا با بدنه زغالی گرم و تاکیدی نارنجی پرانرژی",
            CssHref: "skins/obsidian-orange.css",
            PrimaryHex: "#F97316",
            SecondaryHex: "#38BDF8",
            SurfacePreviewHex: "#171412",
            IsDark: true),
        new(
            Key: "midnight-gold",
            DisplayName: "نیمه‌شب طلایی VIP",
            Description: "سرمه‌ای عمیق شبانه با تاکیدی طلایی دقیق مناسب سالن‌های VIP",
            CssHref: "skins/midnight-gold.css",
            PrimaryHex: "#EAB308",
            SecondaryHex: "#60A5FA",
            SurfacePreviewHex: "#111524",
            IsDark: true),
        new(
            Key: "crimson-iron",
            DisplayName: "سرخ آهنی",
            Description: "پوسته قدرتی v5 با تم آهنی تیره، سرخ یاقوتی و کهربایی",
            CssHref: "skins/crimson-iron.css",
            PrimaryHex: "#E11D48",
            SecondaryHex: "#FBBF24",
            SurfacePreviewHex: "#1A0B10",
            IsDark: true),
        new(
            Key: "ultraviolet",
            DisplayName: "فرابنفش نئونی",
            Description: "پوسته مدرن v5 با بنفش عمیق و نئون فیروزه‌ای پرکنتراست",
            CssHref: "skins/ultraviolet.css",
            PrimaryHex: "#D946EF",
            SecondaryHex: "#22D3EE",
            SurfacePreviewHex: "#150D24",
            IsDark: true),
        new(
            Key: "arctic-light",
            DisplayName: "قطبی روشن",
            Description: "پوسته روشن و شفاف روزانه با خوانایی کامل زیر نور پذیرش",
            CssHref: "skins/arctic-light.css",
            PrimaryHex: "#047857",
            SecondaryHex: "#0369A1",
            SurfacePreviewHex: "#FFFFFF",
            IsDark: false)
    ];

    public static UiSkinDefinition Resolve(string? key) =>
        AvailableSkins.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? AvailableSkins[0];
}
