using System.IO;
using System.Text.Json;

namespace ClubOS.Desktop.Services;

public sealed class NavItemLayoutConfig
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Href { get; set; } = "/";
    public string IconKey { get; set; } = "Dashboard";
    public bool IsVisible { get; set; } = true;
}

public sealed class DashboardSectionConfig
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool IsVisible { get; set; } = true;
}

public sealed class UiLayoutProfile
{
    public string LockerCardSize { get; set; } = "normal"; // compact | normal | large
    public int FontScalePercent { get; set; } = 100;       // 90 | 100 | 110 | 120
    public int SidebarWidthPx { get; set; } = 256;         // 220 | 256 | 300
    public string DensityMode { get; set; } = "normal";    // compact | normal | spacious
    public bool ShowTehranClockInHeader { get; set; } = true;
    public bool ShowTestButtonsInHeader { get; set; } = true;
    public List<NavItemLayoutConfig> NavItems { get; set; } = CreateDefaultNavItems();
    public List<DashboardSectionConfig> DashboardSections { get; set; } = CreateDefaultDashboardSections();

    public static List<NavItemLayoutConfig> CreateDefaultNavItems() =>
    [
        new() { Key = "dashboard", Title = "داشبورد پذیرش و کمدها", Href = "/", IconKey = "Dashboard", IsVisible = true },
        new() { Key = "members", Title = "اعضا و شهریه", Href = "/members", IconKey = "Groups", IsVisible = true },
        new() { Key = "reports", Title = "گزارش‌های جامع", Href = "/reports", IconKey = "Insights", IsVisible = true },
        new() { Key = "assistant", Title = "دستیار هوشمند و MCP", Href = "/assistant", IconKey = "AutoAwesome", IsVisible = true },
        new() { Key = "devices", Title = "دستگاه‌ها و شبکه", Href = "/devices", IconKey = "Router", IsVisible = true },
        new() { Key = "migration", Title = "بکاپ و مهاجرت .bak", Href = "/migration", IconKey = "RestorePage", IsVisible = true },
        new() { Key = "settings", Title = "برندینگ و تنظیمات", Href = "/settings", IconKey = "Palette", IsVisible = true }
    ];

    public static List<DashboardSectionConfig> CreateDefaultDashboardSections() =>
    [
        new() { Key = "kpis", Title = "کارت‌های آمار زنده (۴ KPI)", IsVisible = true },
        new() { Key = "filters", Title = "نوار جست‌وجو و فیلتر کمدها", IsVisible = true },
        new() { Key = "lockers", Title = "شبکه زنده ۸۴ کمد باشگاه", IsVisible = true }
    ];
}

public sealed class UiLayoutService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly object _sync = new();
    private UiLayoutProfile _current;

    public event Action? Changed;

    public UiLayoutService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "ui-layout.json");
        _current = LoadInternal();
    }

    public string ConfigFilePath => _filePath;

    public UiLayoutProfile GetCurrent()
    {
        lock (_sync)
        {
            return Clone(_current);
        }
    }

    public void Save(UiLayoutProfile profile)
    {
        Normalize(profile);
        lock (_sync)
        {
            _current = Clone(profile);
            var json = JsonSerializer.Serialize(_current, JsonOpts);
            File.WriteAllText(_filePath, json);
        }
        Changed?.Invoke();
    }

    public UiLayoutProfile ResetToDefault()
    {
        var def = new UiLayoutProfile();
        Save(def);
        return def;
    }

    private UiLayoutProfile LoadInternal()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<UiLayoutProfile>(json, JsonOpts);
                if (loaded is not null)
                {
                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fallback to defaults if file is corrupt
        }

        return new UiLayoutProfile();
    }

    private static void Normalize(UiLayoutProfile p)
    {
        p.FontScalePercent = Math.Clamp(p.FontScalePercent, 85, 130);
        p.SidebarWidthPx = Math.Clamp(p.SidebarWidthPx, 200, 340);
        p.LockerCardSize = p.LockerCardSize is "compact" or "normal" or "large" ? p.LockerCardSize : "normal";
        p.DensityMode = p.DensityMode is "compact" or "normal" or "spacious" ? p.DensityMode : "normal";

        var defaults = UiLayoutProfile.CreateDefaultNavItems();
        if (p.NavItems is null || p.NavItems.Count == 0)
        {
            p.NavItems = defaults;
        }
        else
        {
            foreach (var d in defaults)
            {
                if (!p.NavItems.Any(x => string.Equals(x.Key, d.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    p.NavItems.Add(d);
                }
            }
            // Always keep Settings accessible so user can never lock themselves out
            var settingsItem = p.NavItems.FirstOrDefault(x => x.Key == "settings");
            if (settingsItem is not null) settingsItem.IsVisible = true;
        }

        var secDefaults = UiLayoutProfile.CreateDefaultDashboardSections();
        if (p.DashboardSections is null || p.DashboardSections.Count == 0)
        {
            p.DashboardSections = secDefaults;
        }
        else
        {
            foreach (var d in secDefaults)
            {
                if (!p.DashboardSections.Any(x => string.Equals(x.Key, d.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    p.DashboardSections.Add(d);
                }
            }
        }
    }

    private static UiLayoutProfile Clone(UiLayoutProfile src)
    {
        var json = JsonSerializer.Serialize(src, JsonOpts);
        return JsonSerializer.Deserialize<UiLayoutProfile>(json, JsonOpts) ?? new UiLayoutProfile();
    }
}
