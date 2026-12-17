using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClubOS.Desktop.Services;

public enum AiProviderKind
{
    OfflineLocal = 0,
    GoogleGemini = 1,
    OpenAiCompatible = 2
}

public sealed class AssistantSettingsModel
{
    public AiProviderKind Provider { get; set; } = AiProviderKind.GoogleGemini;
    public string ModelName { get; set; } = "gemini-2.5-flash";
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public bool AttachLiveClubContext { get; set; } = true;
    public string? EncryptedApiKeyBase64 { get; set; }
    public bool HasSavedApiKey => !string.IsNullOrWhiteSpace(EncryptedApiKeyBase64);
}

public sealed record AssistantChatMessage(
    string Role, // "user" | "assistant"
    string Content,
    DateTime SentAtUtc,
    IReadOnlyList<string>? UsedTools = null);

public sealed class InAppAiAssistantService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };

    private readonly ClubOsMcpEngine _mcpEngine;
    private readonly string _configPath;
    private readonly object _sync = new();
    private AssistantSettingsModel _settings;

    public InAppAiAssistantService(ClubOsMcpEngine mcpEngine)
    {
        _mcpEngine = mcpEngine;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "assistant-config.json");
        _settings = LoadSettings();
    }

    public AssistantSettingsModel GetSettings()
    {
        lock (_sync)
        {
            return new AssistantSettingsModel
            {
                Provider = _settings.Provider,
                ModelName = _settings.ModelName,
                BaseUrl = _settings.BaseUrl,
                AttachLiveClubContext = _settings.AttachLiveClubContext,
                EncryptedApiKeyBase64 = _settings.EncryptedApiKeyBase64
            };
        }
    }

    public void SaveSettings(AiProviderKind provider, string modelName, string baseUrl, bool attachLiveContext, string? newPlainApiKey = null, bool clearApiKey = false)
    {
        lock (_sync)
        {
            _settings.Provider = provider;
            _settings.ModelName = string.IsNullOrWhiteSpace(modelName)
                ? (provider == AiProviderKind.GoogleGemini ? "gemini-2.5-flash" : "gpt-4o-mini")
                : modelName.Trim();
            _settings.BaseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.Trim().TrimEnd('/');
            _settings.AttachLiveClubContext = attachLiveContext;

            if (clearApiKey)
            {
                _settings.EncryptedApiKeyBase64 = null;
            }
            else if (!string.IsNullOrWhiteSpace(newPlainApiKey))
            {
                _settings.EncryptedApiKeyBase64 = WindowsDpapiHelper.ProtectToBase64(newPlainApiKey.Trim());
            }

            File.WriteAllText(_configPath, JsonSerializer.Serialize(_settings, JsonOpts));
        }
    }

    public async Task<AssistantChatMessage> AskAsync(string prompt, IReadOnlyList<AssistantChatMessage> history, CancellationToken ct = default)
    {
        var usedTools = new List<string>();
        var liveContextBuilder = new StringBuilder();

        var cfg = GetSettings();
        if (cfg.AttachLiveClubContext || cfg.Provider == AiProviderKind.OfflineLocal || !cfg.HasSavedApiKey)
        {
            // Pull fast live context from our internal MCP engine based on user's Persian/English question
            var lower = prompt.ToLowerInvariant();
            var (_, dashJson, _) = await _mcpEngine.InvokeToolAsync("clubos_dashboard_summary", null, "InApp-AI", ct).ConfigureAwait(false);
            usedTools.Add("clubos_dashboard_summary");
            liveContextBuilder.AppendLine("LIVE_DASHBOARD: " + dashJson);

            if (lower.Contains("بده") || lower.Contains("اعضا") || lower.Contains("عضو") || lower.Contains("تخفیف") || lower.Contains("بیمه") || lower.Contains("مهلت") || lower.Contains("member") || lower.Contains("debt"))
            {
                var (_, memJson, _) = await _mcpEngine.InvokeToolAsync("clubos_search_members", new JsonObject { ["maxRows"] = 25 }, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_search_members");
                liveContextBuilder.AppendLine("LIVE_MEMBERS: " + memJson);
            }

            if (lower.Contains("گزارش") || lower.Contains("درآمد") || lower.Contains("فروش") || lower.Contains("report") || lower.Contains("revenue"))
            {
                var (_, repJson, _) = await _mcpEngine.InvokeToolAsync("clubos_club_report", new JsonObject { ["period"] = "Last30Days" }, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_club_report");
                liveContextBuilder.AppendLine("LIVE_REPORT_30D: " + repJson);
            }

            if (lower.Contains("بکاپ") || lower.Contains("پشتیبان") || lower.Contains("backup"))
            {
                var (_, bkpJson, _) = await _mcpEngine.InvokeToolAsync("clubos_list_backups", null, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_list_backups");
                liveContextBuilder.AppendLine("LIVE_BACKUPS: " + bkpJson);
            }

            if (lower.Contains("کمد") || lower.Contains("locker"))
            {
                var (_, locJson, _) = await _mcpEngine.InvokeToolAsync("clubos_list_lockers", new JsonObject { ["state"] = "occupied" }, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_list_lockers");
                liveContextBuilder.AppendLine("LIVE_OCCUPIED_LOCKERS: " + locJson);
            }
        }

        var apiKey = cfg.HasSavedApiKey ? WindowsDpapiHelper.UnprotectFromBase64(cfg.EncryptedApiKeyBase64!) : null;
        if (cfg.Provider == AiProviderKind.OfflineLocal || string.IsNullOrWhiteSpace(apiKey))
        {
            var localAnswer = BuildSmartOfflineReply(prompt, liveContextBuilder.ToString());
            return new AssistantChatMessage("assistant", localAnswer, DateTime.UtcNow, usedTools);
        }

        var systemPrompt =
            "تو دستیار هوشمند رسمی باشگاه بدنسازی ALPHA FITNESS GYM (داخل نرم‌افزار ClubOS) هستی. " +
            "همیشه به فارسی ساده، دقیق و کوتاه پاسخ بده. مبالغ را به تومان گزارش کن. " +
            "فقط بر اساس داده‌های زنده زیر که از MCP داخلی خوانده شده پاسخ بده و هیچ عددی را حدس نزن.\n\n" +
            liveContextBuilder;

        try
        {
            var reply = cfg.Provider == AiProviderKind.GoogleGemini
                ? await CallGeminiAsync(apiKey, cfg.ModelName, systemPrompt, prompt, history, ct).ConfigureAwait(false)
                : await CallOpenAiCompatibleAsync(apiKey, cfg.BaseUrl, cfg.ModelName, systemPrompt, prompt, history, ct).ConfigureAwait(false);

            return new AssistantChatMessage("assistant", reply, DateTime.UtcNow, usedTools);
        }
        catch (Exception ex)
        {
            return new AssistantChatMessage(
                "assistant",
                $"خطا در ارتباط با سرویس هوش مصنوعی ({cfg.Provider}): {ex.Message}\n\nکلید API، نام مدل یا اتصال اینترنت را بررسی کنید.",
                DateTime.UtcNow,
                usedTools);
        }
    }

    private static async Task<string> CallGeminiAsync(
        string apiKey,
        string modelName,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<AssistantChatMessage> history,
        CancellationToken ct)
    {
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelName)}:generateContent?key={Uri.EscapeDataString(apiKey)}";

        var contents = new JsonArray();
        foreach (var h in history.TakeLast(6))
        {
            contents.Add(new JsonObject
            {
                ["role"] = h.Role == "user" ? "user" : "model",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = h.Content } }
            });
        }
        contents.Add(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray { new JsonObject { ["text"] = userPrompt } }
        });

        var payload = new JsonObject
        {
            ["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray { new JsonObject { ["text"] = systemPrompt } }
            },
            ["contents"] = contents
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)res.StatusCode}: {Truncate(body, 220)}");
        }

        var node = JsonNode.Parse(body);
        var text = node?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
        return string.IsNullOrWhiteSpace(text) ? "پاسخ متنی از Gemini دریافت نشد." : text.Trim();
    }

    private static async Task<string> CallOpenAiCompatibleAsync(
        string apiKey,
        string baseUrl,
        string modelName,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<AssistantChatMessage> history,
        CancellationToken ct)
    {
        var url = $"{baseUrl.TrimEnd('/')}/chat/completions";
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = systemPrompt }
        };
        foreach (var h in history.TakeLast(6))
        {
            messages.Add(new JsonObject { ["role"] = h.Role == "user" ? "user" : "assistant", ["content"] = h.Content });
        }
        messages.Add(new JsonObject { ["role"] = "user", ["content"] = userPrompt });

        var payload = new JsonObject
        {
            ["model"] = modelName,
            ["messages"] = messages,
            ["temperature"] = 0.3
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)res.StatusCode}: {Truncate(body, 220)}");
        }

        var node = JsonNode.Parse(body);
        var text = node?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        return string.IsNullOrWhiteSpace(text) ? "پاسخ متنی از سرویس API دریافت نشد." : text.Trim();
    }

    private static string BuildSmartOfflineReply(string prompt, string liveContext)
    {
        var sb = new StringBuilder();
        sb.AppendLine("گزارش زنده از موتور MCP داخلی باشگاه (حالت آفلاین بدون کلید API):");

        try
        {
            var dashIdx = liveContext.IndexOf("LIVE_DASHBOARD:", StringComparison.Ordinal);
            if (dashIdx >= 0)
            {
                var nextSection = liveContext.IndexOf("\nLIVE_", dashIdx + 15, StringComparison.Ordinal);
                var json = nextSection > 0
                    ? liveContext[(dashIdx + 15)..nextSection].Trim()
                    : liveContext[(dashIdx + 15)..].Trim();

                var node = JsonNode.Parse(json);
                if (node is not null)
                {
                    sb.AppendLine($"• اعضای فعال: {node["activeMembersCount"]} نفر | تردد امروز: {node["todayEntriesCount"]}");
                    sb.AppendLine($"• کمدها: {node["availableLockers"]} آزاد، {node["occupiedLockersCount"]} پر، {node["reservedLockers"]} رزروی، {node["disabledLockers"]} غیرفعال");
                    sb.AppendLine($"• درآمد امروز: {node["todayRevenueToman"]} تومان | نزدیک انقضا: {node["expiringSoonMembersCount"]} نفر");
                }
            }
        }
        catch { }

        sb.AppendLine("\nبرای مکالمه طبیعی و تحلیل هوشمند کامل، کلید API (مثل Google Gemini یا OpenAI) را در پنل تنظیمات همین صفحه وارد و ذخیره کنید.");
        return sb.ToString().Trim();
    }

    private AssistantSettingsModel LoadSettings()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var loaded = JsonSerializer.Deserialize<AssistantSettingsModel>(File.ReadAllText(_configPath));
                if (loaded is not null) return loaded;
            }
        }
        catch { }
        return new AssistantSettingsModel();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

internal static class WindowsDpapiHelper
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static string ProtectToBase64(string plainText)
    {
        var raw = Encoding.UTF8.GetBytes(plainText);
        var inBlob = new DATA_BLOB { cbData = raw.Length, pbData = Marshal.AllocHGlobal(raw.Length) };
        try
        {
            Marshal.Copy(raw, 0, inBlob.pbData, raw.Length);
            if (!CryptProtectData(ref inBlob, "ClubOS-API-Key", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0x01, out var outBlob))
            {
                throw new InvalidOperationException("DPAPI encryption failed.");
            }
            try
            {
                var cipher = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, cipher, 0, outBlob.cbData);
                return Convert.ToBase64String(cipher);
            }
            finally
            {
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
        }
    }

    public static string? UnprotectFromBase64(string base64Cipher)
    {
        try
        {
            var cipher = Convert.FromBase64String(base64Cipher);
            var inBlob = new DATA_BLOB { cbData = cipher.Length, pbData = Marshal.AllocHGlobal(cipher.Length) };
            try
            {
                Marshal.Copy(cipher, 0, inBlob.pbData, cipher.Length);
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0x01, out var outBlob))
                {
                    return null;
                }
                try
                {
                    var plain = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
                    return Encoding.UTF8.GetString(plain);
                }
                finally
                {
                    if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
                }
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            }
        }
        catch
        {
            return null;
        }
    }
}
