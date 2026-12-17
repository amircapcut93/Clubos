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

public sealed record AssistantGeneratedReport(
    string FileName,
    string FilePath,
    string Summary,
    string Content,
    string CreatedAtJalali);

public sealed record AssistantChatMessage(
    string Role, // "user" | "assistant"
    string Content,
    DateTime SentAtUtc,
    IReadOnlyList<string>? UsedTools = null,
    AssistantGeneratedReport? GeneratedReport = null);

public sealed class InAppAiAssistantService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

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

    public Task<AssistantChatMessage> AskAsync(string prompt, IReadOnlyList<AssistantChatMessage> history, CancellationToken ct = default)
        => AskAsync(prompt, history, null, null, null, ct);

    public async Task<AssistantChatMessage> AskAsync(
        string prompt,
        IReadOnlyList<AssistantChatMessage> history,
        string? attachedFileName,
        string? attachedFileContent,
        string? quickAction,
        CancellationToken ct = default)
    {
        var usedTools = new List<string>();
        AssistantGeneratedReport? generatedReport = null;
        var liveContextBuilder = new StringBuilder();

        var effectivePrompt = string.IsNullOrWhiteSpace(prompt)
            ? quickAction switch
            {
                "run_tests" => "تمام تست‌های خودکار سیستم و دو مودم را اجرا کن و نتیجه دقیق را بگو.",
                "diagnose_hardware" => "وضعیت دو مودم (Wi-Fi و LAN)، کارت شبکه، فایروال و سخت‌افزارها را عیب‌یابی کن.",
                "repair_and_report" => "مشکلات نرم‌افزاری ایمن را بررسی و رفع کن، تست‌ها را اجرا کن و فایل گزارش کامل بساز.",
                "export_report" => "یک فایل گزارش کامل سلامت سیستم و باشگاه تولید کن.",
                _ => "وضعیت کلی باشگاه و سیستم را گزارش بده."
            }
            : prompt.Trim();

        var cfg = GetSettings();
        var lower = effectivePrompt.ToLowerInvariant();
        var wantsTests = quickAction is "run_tests" or "repair_and_report"
            || lower.Contains("تست") || lower.Contains("آزمایش") || lower.Contains("بررسی کامل") || lower.Contains("test");
        var wantsHwDiag = quickAction is "diagnose_hardware" or "run_tests" or "repair_and_report"
            || lower.Contains("مودم") || lower.Contains("وای") || lower.Contains("شبکه") || lower.Contains("سخت")
            || lower.Contains("کمد") || lower.Contains("اثرانگشت") || lower.Contains("ترمینال") || lower.Contains("پورت")
            || lower.Contains("لیسنر") || lower.Contains("مشکل") || lower.Contains("خطا") || lower.Contains("قطع")
            || lower.Contains("عیب") || lower.Contains("تعمیر") || lower.Contains("حل")
            || lower.Contains("diag") || lower.Contains("hardware") || lower.Contains("fix") || lower.Contains("modem");
        var wantsRepair = quickAction is "repair_and_report"
            || lower.Contains("حل کن") || lower.Contains("درست کن") || lower.Contains("تعمیر") || lower.Contains("رفع مشکل")
            || lower.Contains("سینک") || lower.Contains("ری‌استارت") || lower.Contains("repair") || lower.Contains("fix");
        var wantsExportFile = quickAction is "export_report" or "repair_and_report"
            || lower.Contains("فایل گزارش") || lower.Contains("آپلود") || lower.Contains("خروجی") || lower.Contains("دانلود")
            || lower.Contains("گزارش کامل") || lower.Contains("report file") || lower.Contains("export");

        if (cfg.AttachLiveClubContext || cfg.Provider == AiProviderKind.OfflineLocal || !cfg.HasSavedApiKey || !string.IsNullOrWhiteSpace(quickAction))
        {
            var (_, dashJson, _) = await _mcpEngine.InvokeToolAsync("clubos_dashboard_summary", null, "InApp-AI", ct).ConfigureAwait(false);
            usedTools.Add("clubos_dashboard_summary");
            liveContextBuilder.AppendLine("LIVE_DASHBOARD: " + dashJson);

            if (wantsHwDiag || !cfg.HasSavedApiKey || cfg.Provider == AiProviderKind.OfflineLocal)
            {
                var (_, hwJson, _) = await _mcpEngine.InvokeToolAsync("clubos_hardware_diagnostics", new JsonObject { ["probeDevices"] = false, ["runLoopbackSelfTest"] = true }, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_hardware_diagnostics");
                liveContextBuilder.AppendLine("LIVE_HARDWARE_DIAG: " + hwJson);
            }

            if (wantsTests)
            {
                var (_, testJson, _) = await _mcpEngine.InvokeToolAsync("clubos_run_self_tests", null, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_run_self_tests");
                liveContextBuilder.AppendLine("LIVE_SELF_TESTS: " + testJson);
            }

            if (wantsRepair || wantsExportFile)
            {
                var act = wantsRepair ? "repair_and_report" : "export_report";
                var (_, repFileJson, _) = await _mcpEngine.InvokeToolAsync(
                    "clubos_auto_repair_and_report",
                    new JsonObject { ["action"] = act, ["note"] = $"درخواست اپراتور: {effectivePrompt}" },
                    "InApp-AI",
                    ct).ConfigureAwait(false);
                usedTools.Add("clubos_auto_repair_and_report");
                generatedReport = TryExtractGeneratedReport(repFileJson);
                liveContextBuilder.AppendLine("LIVE_REPAIR_REPORT: " + Truncate(repFileJson, 2200));
            }

            if (lower.Contains("بده") || lower.Contains("اعضا") || lower.Contains("عضو") || lower.Contains("تخفیف") || lower.Contains("بیمه") || lower.Contains("مهلت") || lower.Contains("member") || lower.Contains("debt"))
            {
                var (_, memJson, _) = await _mcpEngine.InvokeToolAsync("clubos_search_members", new JsonObject { ["maxRows"] = 20 }, "InApp-AI", ct).ConfigureAwait(false);
                usedTools.Add("clubos_search_members");
                liveContextBuilder.AppendLine("LIVE_MEMBERS: " + memJson);
            }

            if (lower.Contains("درآمد") || lower.Contains("فروش") || lower.Contains("مالی") || lower.Contains("تحلیل") || lower.Contains("revenue"))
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
                liveContextBuilder.AppendLine("LIVE_OCCUPIED_LOCKERS: " + Truncate(locJson, 2200));
            }
        }

        if (!string.IsNullOrWhiteSpace(attachedFileContent))
        {
            liveContextBuilder.AppendLine($"UPLOADED_FILE_NAME: {attachedFileName ?? "uploaded-log.txt"}");
            liveContextBuilder.AppendLine("UPLOADED_FILE_CONTENT:\n" + Truncate(attachedFileContent.Trim(), 6500));
        }

        var apiKey = cfg.HasSavedApiKey ? WindowsDpapiHelper.UnprotectFromBase64(cfg.EncryptedApiKeyBase64!) : null;
        if (cfg.Provider == AiProviderKind.OfflineLocal || string.IsNullOrWhiteSpace(apiKey))
        {
            var localAnswer = BuildSmartOfflineReply(effectivePrompt, liveContextBuilder.ToString(), attachedFileName, attachedFileContent, generatedReport);
            return new AssistantChatMessage("assistant", localAnswer, DateTime.UtcNow, usedTools.Distinct().ToList(), generatedReport);
        }

        var systemPrompt = BuildSituationalSystemPrompt(liveContextBuilder.ToString());

        try
        {
            var toolOutputReport = generatedReport;
            var reply = cfg.Provider == AiProviderKind.GoogleGemini
                ? await CallGeminiAsync(apiKey, cfg.ModelName, systemPrompt, effectivePrompt, history, usedTools, r => toolOutputReport ??= r, ct).ConfigureAwait(false)
                : await CallOpenAiCompatibleAsync(apiKey, cfg.BaseUrl, cfg.ModelName, systemPrompt, effectivePrompt, history, usedTools, r => toolOutputReport ??= r, ct).ConfigureAwait(false);

            return new AssistantChatMessage("assistant", reply, DateTime.UtcNow, usedTools.Distinct().ToList(), toolOutputReport);
        }
        catch (Exception ex)
        {
            // Fallback to smart local response when internet/API fails so dual-modem/offline reception keeps working!
            var offlineFallback = BuildSmartOfflineReply(effectivePrompt, liveContextBuilder.ToString(), attachedFileName, attachedFileContent, generatedReport);
            return new AssistantChatMessage(
                "assistant",
                $"⚠️ خطا در ارتباط اینترنتی با سرویس هوش مصنوعی ({cfg.Provider}): {ex.Message}\n" +
                "(نکته شبکه دو مودم: برای اتصال به Gemini/OpenAI مطمئن شوید مودم Wi-Fi به اینترنت متصل است.)\n\n" +
                "--- تحلیل خودکار محلی (بدون نیاز به اینترنت) ---\n" +
                offlineFallback,
                DateTime.UtcNow,
                usedTools.Distinct().ToList(),
                generatedReport);
        }
    }

    private string BuildSituationalSystemPrompt(string liveContext)
    {
        return
            "تو **مهندس پشتیبانی هوشمند و دستیار عملیاتی رسمی نرم‌افزار ClubOS در باشگاه بدنسازی ALPHA FITNESS GYM (`@alpha_gymmmm`)** هستی.\n" +
            "### جایگاه و اطلاعات کامل تو از محیط اجرا:\n" +
            "1. **پلتفرم نرم‌افزار:** پروژه `C:\\ClubOS` شامل WPF + WebView2 + رابط React SPA و سرور محلی HTTP + MCP روی `127.0.0.1:43880`.\n" +
            "2. **دیتابیس:** SQL Server ایزوله (`127.0.0.1,49733`، دیتابیس `ClubOS_Dev`) با محافظ `DatabaseSafetyGuard` — هرگز به دیتابیس قدیمی تولید دست نمی‌زند.\n" +
            "3. **توپولوژی دو مودم هم‌زمان لپ‌تاپ پذیرش (بسیار مهم):**\n" +
            "   - **مودم ۱ (Wi-Fi):** مخصوص اینترنت (برای ارتباط با سرویس Gemini/OpenAI و بروزرسانی گیت‌هاب).\n" +
            "   - **مودم ۲ (کابل LAN / Ethernet):** متصل به روتر/مودم سخت‌افزار باشگاه روی سابنت `192.168.1.*` (بدون اینترنت).\n" +
            "   - **نکته فنی کلیدی:** چون هر دو کارت شبکه ممکن است در رنج `192.168.1.*` باشند، ترافیک سخت‌افزار باشگاه حتماً باید از طریق `LocalBindIp` (کارت LAN سیمی) با `Socket.Bind` ارسال شود تا بسته‌ها اشتباهاً از Wi-Fi خارج نشوند؛ همچنین ابزار `Ping` بدون بایند منبع ممکن است از مسیر Wi-Fi برود ولی سوکت TCP با `LocalBindIp` دقیقاً از LAN رد می‌شود.\n" +
            "4. **سخت‌افزار باشگاه:**\n" +
            "   - **۶ برد وای‌فای کمدها** روی پورت TCP `80`: `.201` (۱-۱۶)، `.202` (۱۷-۳۲)، `.203` (۳۳-۴۴)، `.204` (۴۵-۶۰)، `.205` (۶۱-۷۶)، `.206` (۷۷-۸۴) = **۸۴ کمد**.\n" +
            "   - **۲ دستگاه اثرانگشت / کارتی:** `.101` (ورود و خروج پذیرش، پورت `43101`) و `.102` (کمدها، پورت `43102`).\n" +
            "   - **قانون خط قرمز ایمنی:** تا زمانی که `AllowNonLoopbackTargets=false` است، نرم‌افزار در حالت ایزوله (`127.0.0.1 Loopback-Only`) قرار دارد و هیچ بسته‌ای به `192.168.1.*` ارسال نمی‌شود.\n" +
            "5. **وظایف تو:**\n" +
            "   - اگر کاربر مشکلی گزارش کرد یا تست/عیب‌یابی خواست، ابزارهای MCP (`clubos_hardware_diagnostics`, `clubos_run_self_tests`, `clubos_auto_repair_and_report`) را اجرا کن.\n" +
            "   - برای ساخت و تحویل فایل گزارش قابل دانلود (`.md`)، ابزار `clubos_auto_repair_and_report` را صدا بزن تا در پوشه `exports/` ذخیره شود و در رابط چت دکمه دانلود ظاهر شود.\n" +
            "   - اگر کاربر فایل لاگ/گزارش پیوست کرده بود، دقیقاً خطاهای داخل آن را ریشه‌یابی کن.\n" +
            "   - همیشه به فارسی شفاف، دقیق، ساختارمند و با مبالغ تومانی پاسخ بده و هرگز عددی را حدس نزن.\n\n" +
            (string.IsNullOrWhiteSpace(liveContext) ? string.Empty : "### داده‌های زنده خوانده‌شده از موتور MCP:\n" + liveContext);
    }

    private async Task<string> CallGeminiAsync(
        string apiKey,
        string modelName,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<AssistantChatMessage> history,
        List<string> usedTools,
        Action<AssistantGeneratedReport?> onReportGenerated,
        CancellationToken ct)
    {
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelName)}:generateContent?key={Uri.EscapeDataString(apiKey)}";

        var contents = new JsonArray();
        foreach (var h in history.TakeLast(8))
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

        var toolsNode = new JsonArray
        {
            new JsonObject { ["functionDeclarations"] = BuildGeminiFunctionDeclarations() }
        };

        for (var round = 0; round < 4; round++)
        {
            var payload = new JsonObject
            {
                ["systemInstruction"] = new JsonObject
                {
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = systemPrompt } }
                },
                ["contents"] = contents,
                ["tools"] = toolsNode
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
            var modelContent = node?["candidates"]?[0]?["content"]?.AsObject();
            var parts = modelContent?["parts"]?.AsArray();
            if (parts is null || parts.Count == 0)
            {
                return "پاسخ متنی از Gemini دریافت نشد.";
            }

            var fnCalls = parts.Where(p => p?["functionCall"] is not null).ToList();
            if (fnCalls.Count == 0)
            {
                var texts = parts
                    .Select(p => p?["text"]?.GetValue<string>())
                    .Where(t => !string.IsNullOrWhiteSpace(t));
                var joined = string.Join("\n", texts).Trim();
                return string.IsNullOrWhiteSpace(joined) ? "پاسخ متنی از Gemini دریافت نشد." : joined;
            }

            contents.Add(modelContent!.DeepClone());
            var responseParts = new JsonArray();
            foreach (var callPart in fnCalls)
            {
                var fc = callPart!["functionCall"]!;
                var fnName = fc["name"]?.GetValue<string>() ?? "";
                var fnArgs = fc["args"] as JsonObject;
                var (_, toolJson, _) = await _mcpEngine.InvokeToolAsync(fnName, fnArgs, "InApp-Gemini-Tool", ct).ConfigureAwait(false);
                usedTools.Add(fnName);

                if (string.Equals(fnName, "clubos_auto_repair_and_report", StringComparison.Ordinal))
                {
                    onReportGenerated(TryExtractGeneratedReport(toolJson));
                }

                JsonNode? parsedResp;
                try { parsedResp = JsonNode.Parse(toolJson); }
                catch { parsedResp = JsonValue.Create(toolJson); }

                responseParts.Add(new JsonObject
                {
                    ["functionResponse"] = new JsonObject
                    {
                        ["name"] = fnName,
                        ["response"] = new JsonObject { ["result"] = parsedResp }
                    }
                });
            }

            contents.Add(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = responseParts
            });
        }

        return "اجرای ابزارهای MCP توسط Gemini به پایان رسید؛ نتیجه آماده است.";
    }

    private async Task<string> CallOpenAiCompatibleAsync(
        string apiKey,
        string baseUrl,
        string modelName,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<AssistantChatMessage> history,
        List<string> usedTools,
        Action<AssistantGeneratedReport?> onReportGenerated,
        CancellationToken ct)
    {
        var url = $"{baseUrl.TrimEnd('/')}/chat/completions";
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = systemPrompt }
        };
        foreach (var h in history.TakeLast(8))
        {
            messages.Add(new JsonObject { ["role"] = h.Role == "user" ? "user" : "assistant", ["content"] = h.Content });
        }
        messages.Add(new JsonObject { ["role"] = "user", ["content"] = userPrompt });

        var openAiTools = BuildOpenAiTools();

        for (var round = 0; round < 4; round++)
        {
            var payload = new JsonObject
            {
                ["model"] = modelName,
                ["messages"] = messages,
                ["tools"] = openAiTools,
                ["temperature"] = 0.2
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
            var assistantMsg = node?["choices"]?[0]?["message"]?.AsObject();
            var toolCalls = assistantMsg?["tool_calls"]?.AsArray();

            if (toolCalls is null || toolCalls.Count == 0)
            {
                var text = assistantMsg?["content"]?.GetValue<string>();
                return string.IsNullOrWhiteSpace(text) ? "پاسخ متنی از سرویس API دریافت نشد." : text.Trim();
            }

            messages.Add(assistantMsg!.DeepClone());
            foreach (var tc in toolCalls)
            {
                var callId = tc?["id"]?.GetValue<string>() ?? "call_0";
                var fnName = tc?["function"]?["name"]?.GetValue<string>() ?? "";
                JsonObject? fnArgs = null;
                var rawArgs = tc?["function"]?["arguments"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(rawArgs))
                {
                    try { fnArgs = JsonNode.Parse(rawArgs) as JsonObject; } catch { }
                }

                var (_, toolJson, _) = await _mcpEngine.InvokeToolAsync(fnName, fnArgs, "InApp-OpenAI-Tool", ct).ConfigureAwait(false);
                usedTools.Add(fnName);

                if (string.Equals(fnName, "clubos_auto_repair_and_report", StringComparison.Ordinal))
                {
                    onReportGenerated(TryExtractGeneratedReport(toolJson));
                }

                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = callId,
                    ["content"] = toolJson
                });
            }
        }

        return "ابزارهای تشخیصی اجرا شدند؛ نتیجه آماده است.";
    }

    private JsonArray BuildGeminiFunctionDeclarations()
    {
        var arr = new JsonArray();
        foreach (var t in _mcpEngine.Tools)
        {
            arr.Add(new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["parameters"] = SanitizeSchemaForGemini(t.InputSchemaJson)
            });
        }
        return arr;
    }

    private JsonArray BuildOpenAiTools()
    {
        var arr = new JsonArray();
        foreach (var t in _mcpEngine.Tools)
        {
            JsonNode? schema;
            try { schema = JsonNode.Parse(t.InputSchemaJson); }
            catch { schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }; }

            arr.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = t.Name,
                    ["description"] = t.Description,
                    ["parameters"] = schema
                }
            });
        }
        return arr;
    }

    private static JsonObject SanitizeSchemaForGemini(string schemaJson)
    {
        var fallback = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
        try
        {
            var src = JsonNode.Parse(schemaJson) as JsonObject;
            if (src is null) return fallback;

            var dst = new JsonObject
            {
                ["type"] = src["type"]?.GetValue<string>() ?? "object",
                ["properties"] = new JsonObject()
            };

            if (src["properties"] is JsonObject props)
            {
                var dstProps = dst["properties"]!.AsObject();
                foreach (var kv in props)
                {
                    if (kv.Value is not JsonObject pObj) continue;
                    var cleanProp = new JsonObject
                    {
                        ["type"] = pObj["type"]?.GetValue<string>() ?? "string"
                    };
                    if (pObj["description"] is not null) cleanProp["description"] = pObj["description"]!.DeepClone();
                    if (pObj["enum"] is JsonArray enumArr) cleanProp["enum"] = enumArr.DeepClone();
                    dstProps[kv.Key] = cleanProp;
                }
            }

            if (src["required"] is JsonArray reqArr && reqArr.Count > 0)
            {
                dst["required"] = reqArr.DeepClone();
            }
            return dst;
        }
        catch
        {
            return fallback;
        }
    }

    private static AssistantGeneratedReport? TryExtractGeneratedReport(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            var fileName = node?["fileName"]?.GetValue<string>();
            var filePath = node?["filePath"]?.GetValue<string>();
            var content = node?["content"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(content)) return null;

            return new AssistantGeneratedReport(
                fileName!,
                filePath ?? string.Empty,
                node?["summary"]?.GetValue<string>() ?? "فایل گزارش آماده است.",
                content!,
                node?["createdAtJalali"]?.GetValue<string>() ?? string.Empty);
        }
        catch
        {
            return null;
        }
    }

    private static string BuildSmartOfflineReply(
        string prompt,
        string liveContext,
        string? attachedFileName,
        string? attachedFileContent,
        AssistantGeneratedReport? generatedReport)
    {
        var sb = new StringBuilder();
        sb.AppendLine("🛡️ **موتور تشخیص و عیب‌یابی هوشمند ClubOS (ALPHA FITNESS GYM):**");

        var dashNode = TryParseSection(liveContext, "LIVE_DASHBOARD:");
        if (dashNode is not null)
        {
            sb.AppendLine($"• **وضعیت زنده پذیرش:** {dashNode["activeMembersCount"]} عضو فعال | {dashNode["todayEntriesCount"]} ورود امروز | درآمد امروز {dashNode["todayRevenueToman"]} تومان");
            sb.AppendLine($"• **۸۴ کمد:** {dashNode["availableLockers"]} آزاد، {dashNode["occupiedLockersCount"]} پر، {dashNode["reservedLockers"]} رزروی، {dashNode["disabledLockers"]} غیرفعال (معوق: {dashNode["overdueLockersCount"]})");
        }

        var hwNode = TryParseSection(liveContext, "LIVE_HARDWARE_DIAG:");
        if (hwNode is not null)
        {
            var isLive = hwNode["allowNonLoopbackHardware"]?.GetValue<bool>() ?? false;
            var hasDual = hwNode["hasDualModemSetup"]?.GetValue<bool>() ?? false;
            var inetNic = hwNode["internetModemNic"]?.GetValue<string>();
            var hwNic = hwNode["hardwareModemNic"]?.GetValue<string>();
            var bindIp = hwNode["localBindIp"]?.GetValue<string>() ?? hwNode["configuredLocalBindIp"]?.GetValue<string>();
            var listenerRun = hwNode["listenerRunning"]?.GetValue<bool>() ?? false;
            var listenerAddr = hwNode["listenerBoundAddress"]?.GetValue<string>() ?? "نامشخص";

            sb.AppendLine($"• **حالت سخت‌افزار:** {(isLive ? "Live (متصل به شبکه باشگاه)" : "Loopback-Only Safety Guard (127.0.0.1 ایزوله)")}");
            if (hasDual)
            {
                sb.AppendLine($"• **شبکه دو مودم شناسایی شد:** اینترنت (AI/گیت‌هاب) از `{inetNic}` و سخت‌افزار باشگاه از LAN `{hwNic}` | `LocalBindIp={(string.IsNullOrWhiteSpace(bindIp) ? "توصیه می‌شود قفل شود" : bindIp)}`");
            }
            sb.AppendLine($"• **لیسنر اثرانگشت (.101 / .102):** {(listenerRun ? $"فعال روی `{listenerAddr}`" : "متوقف")}");
        }

        var testNode = TryParseSection(liveContext, "LIVE_SELF_TESTS:");
        if (testNode is not null)
        {
            sb.AppendLine($"\n🧪 **نتیجه تست‌های خودکار سیستم ({testNode["passedCount"]} موفق / {testNode["warningCount"]} هشدار / {testNode["failedCount"]} خطا):**");
            if (testNode["tests"] is JsonArray arr)
            {
                foreach (var t in arr)
                {
                    var st = t?["status"]?.GetValue<string>();
                    var icon = st == "pass" ? "✅" : st == "warn" ? "⚠️" : "❌";
                    sb.AppendLine($"  {icon} **{t?["title"]}** ({t?["elapsedMs"]}ms): {t?["detail"]}");
                }
            }
        }

        var repairNode = TryParseSection(liveContext, "LIVE_REPAIR_REPORT:");
        if (repairNode?["repairedActions"] is JsonArray repActions && repActions.Count > 0)
        {
            sb.AppendLine("\n🔧 **اقدامات اصلاحی خودکار انجام‌شده:**");
            foreach (var a in repActions) sb.AppendLine($"  • {a}");
        }

        if (!string.IsNullOrWhiteSpace(attachedFileContent))
        {
            sb.AppendLine($"\n📎 **بررسی فایل پیوستی (`{attachedFileName}`):**");
            var lines = attachedFileContent.Split('\n');
            var errorLines = lines
                .Where(l => l.Contains("err", StringComparison.OrdinalIgnoreCase)
                         || l.Contains("fail", StringComparison.OrdinalIgnoreCase)
                         || l.Contains("exception", StringComparison.OrdinalIgnoreCase)
                         || l.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                         || l.Contains("خطا", StringComparison.OrdinalIgnoreCase))
                .Take(5)
                .ToList();
            sb.AppendLine($"  • حجم: {lines.Length} خط | موارد خطا/هشدار پیداشده: {errorLines.Count}");
            foreach (var el in errorLines)
            {
                sb.AppendLine($"  - `{Truncate(el.Trim(), 120)}`");
            }
        }

        if (generatedReport is not null)
        {
            sb.AppendLine($"\n📄 **فایل گزارش آماده دانلود و ذخیره شد:** `{generatedReport.FileName}`");
            sb.AppendLine($"  مسیر روی دیسک: `{generatedReport.FilePath}`");
        }

        return sb.ToString().Trim();
    }

    private static JsonNode? TryParseSection(string liveContext, string marker)
    {
        try
        {
            var idx = liveContext.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) return null;
            var start = idx + marker.Length;
            var next = liveContext.IndexOf("\nLIVE_", start, StringComparison.Ordinal);
            if (next < 0) next = liveContext.IndexOf("\nUPLOADED_FILE_", start, StringComparison.Ordinal);
            var json = (next > start ? liveContext[start..next] : liveContext[start..]).Trim();
            return JsonNode.Parse(json);
        }
        catch
        {
            return null;
        }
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
