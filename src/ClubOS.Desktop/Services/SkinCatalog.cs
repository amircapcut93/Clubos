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
            DisplayName: "آلفا دارک متالیک (پیش‌فرض)",
            Description: "پوسته رسمی باشگاه آلفا با سرمه‌ای تیره و سبز زمردی ورزشی",
            CssHref: "skins/alpha-dark.css",
            PrimaryHex: "#00E5A0",
            SecondaryHex: "#38BDF8",
            SurfacePreviewHex: "#0F1521",
            IsDark: true),
        new(
            Key: "obsidian-orange",
            DisplayName: "ابسیدین ورزشی نارنجی",
            Description: "کنتراست بالا با ذغالی تیره و رنگ تاکیدی نارنجی پرانرژی",
            CssHref: "skins/obsidian-orange.css",
            PrimaryHex: "#FF6B2C",
            SecondaryHex: "#FBBF24",
            SurfacePreviewHex: "#16171C",
            IsDark: true),
        new(
            Key: "midnight-gold",
            DisplayName: "نیمه‌شب طلایی VIP",
            Description: "ظاهر لوکس باشگاهی با پس‌زمینه سرمه‌ای عمیق و طلایی",
            CssHref: "skins/midnight-gold.css",
            PrimaryHex: "#EAB308",
            SecondaryHex: "#38BDF8",
            SurfacePreviewHex: "#0E1525",
            IsDark: true),
        new(
            Key: "arctic-light",
            DisplayName: "آرکتیک روشن پذیرش",
            Description: "پوسته روشن و شفاف مناسب محیط‌های بسیار پرنور",
            CssHref: "skins/arctic-light.css",
            PrimaryHex: "#059669",
            SecondaryHex: "#0284C7",
            SurfacePreviewHex: "#F1F5F9",
            IsDark: false)
    ];

    public static UiSkinDefinition Resolve(string? key) =>
        AvailableSkins.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? AvailableSkins[0];
}
