using System.IO;
using System.Net;
using System.Net.WebSockets;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClubOS.Desktop.Services;

public sealed class McpServerConfig
{
    public bool AutoStart { get; set; } = true;
    public int Port { get; set; } = 43880;
    public bool RequireAuthToken { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public string AuthToken { get; set; } = string.Empty;
    /// <summary>
    /// DPAPI-encrypted (CurrentUser) Base64 representation of AuthToken stored on disk (Q02).
    /// </summary>
    public string? AuthTokenProtected { get; set; }
    /// <summary>
    /// Legacy plaintext field kept only for one-time transparent migration; never written back.
    /// </summary>
    [System.Text.Json.Serialization.JsonPropertyName("AuthToken")]
    public string? LegacyPlaintextAuthToken { get; set; }
}

public sealed class EmbeddedMcpHttpServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private readonly ClubOsMcpEngine _engine;
    private readonly ClubOsWebApiRouter _apiRouter;
    private readonly ClubOsV1ApiRouter _v1Router;
    private readonly ClubOsMobileApiRouter _mobileRouter;
    private readonly ClubOsAlphaWallApiRouter _alphaWallRouter;
    private readonly IHardwareBridgeAndBiometricsService _bridgeService;
    private readonly DateTime _startedAtUtc = DateTime.UtcNow;
    private readonly string _configPath;
    private readonly string _reactWwwRoot;
    private readonly string _mobileWwwRoot;
    private readonly string _uiPacksDir;
    private readonly string? _cliUiFile;
    private readonly string? _cliUiDir;
    private readonly object _sync = new();
    private readonly string _uiSessionToken = "clubos_ui_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private McpServerConfig _config;

    public event Action? StateChanged;
    public string UiSessionToken => _uiSessionToken;

    public EmbeddedMcpHttpServer(
        ClubOsMcpEngine engine,
        ClubOsWebApiRouter apiRouter,
        ClubOsV1ApiRouter v1Router,
        ClubOsMobileApiRouter mobileRouter,
        ClubOsAlphaWallApiRouter alphaWallRouter,
        IHardwareBridgeAndBiometricsService bridgeService)
    {
        _engine = engine;
        _apiRouter = apiRouter;
        _v1Router = v1Router;
        _mobileRouter = mobileRouter;
        _alphaWallRouter = alphaWallRouter;
        _bridgeService = bridgeService;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "mcp-server.json");
        _reactWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot-react");
        _mobileWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot-mobile");
        _uiPacksDir = Path.Combine(AppContext.BaseDirectory, "ui-packs");
        _cliUiFile = ResolveCliArg("--ui-file");
        _cliUiDir = ResolveCliArg("--ui-dir");
        _config = LoadOrCreateConfig();
    }

    public bool IsRunning => _listener?.IsListening == true;
    public bool IsLanListening { get; private set; }
    public string? LastError { get; private set; }
    public McpServerConfig Config => new()
    {
        AutoStart = _config.AutoStart,
        Port = _config.Port,
        RequireAuthToken = _config.RequireAuthToken,
        AuthToken = _config.AuthToken
    };

    public string EndpointUrl => $"http://127.0.0.1:{_config.Port}/mcp";
    public string HealthUrl => $"http://127.0.0.1:{_config.Port}/health";

    public void EnsureAutoStarted()
    {
        if (_config.AutoStart && !IsRunning)
        {
            TryStart();
        }
    }

    public bool TryStart()
    {
        lock (_sync)
        {
            if (IsRunning) return true;
            LastError = null;
            try
            {
                HttpListener? listener = null;
                var lanBound = false;

                // اول تلاش برای گوش دادن روی شبکه (وای‌فای داخلی + Tailscale) در صورت وجود URLACL
                HttpListener? lanListener = null;
                try
                {
                    lanListener = new HttpListener();
                    lanListener.Prefixes.Add($"http://+:{_config.Port}/");
                    lanListener.Start();
                    listener = lanListener;
                    lanBound = true;
                }
                catch
                {
                    try { lanListener?.Close(); } catch { }
                    // نبود URLACL نباید اجرای دسکتاپ را متوقف کند؛ بازگشت ایمن به loopback
                    var localListener = new HttpListener();
                    localListener.Prefixes.Add($"http://127.0.0.1:{_config.Port}/");
                    localListener.Start();
                    listener = localListener;
                    lanBound = false;
                }

                var cts = new CancellationTokenSource();
                _listener = listener;
                IsLanListening = lanBound;
                _cts = cts;

                _ = Task.Run(() => AcceptLoopAsync(listener, cts.Token));
                StateChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                StateChanged?.Invoke();
                return false;
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            try { _listener?.Close(); } catch { }
            _listener = null;
            _cts?.Dispose();
            _cts = null;
            StateChanged?.Invoke();
        }
    }

    public void UpdateConfig(McpServerConfig updated, bool restartIfRunning = true)
    {
        var wasRunning = IsRunning;
        updated.Port = Math.Clamp(updated.Port, 1025, 65000);
        if (string.IsNullOrWhiteSpace(updated.AuthToken))
        {
            updated.AuthToken = GenerateSecureToken();
        }

        lock (_sync)
        {
            _config = updated;
            SaveConfigProtected(_config);
        }

        if (wasRunning && restartIfRunning)
        {
            Stop();
            TryStart();
        }
        else
        {
            StateChanged?.Invoke();
        }
    }

    public string RegenerateToken()
    {
        var cfg = Config;
        cfg.AuthToken = GenerateSecureToken();
        UpdateConfig(cfg, restartIfRunning: false);
        return cfg.AuthToken;
    }

    public string BuildExternalMcpConfigJson(bool includeSecret = false)
    {
        var tokenDisplay = includeSecret ? _config.AuthToken : "<CLUBOS_MCP_TOKEN_PROTECTED_BY_DPAPI>";
        var headers = _config.RequireAuthToken
            ? $$"""
                  "headers": {
                    "Authorization": "Bearer {{tokenDisplay}}"
                  }
            """
            : """
                  "headers": {}
            """;

        return $$"""
        {
          "mcpServers": {
            "clubos-alpha": {
              "transport": "streamable-http",
              "url": "{{EndpointUrl}}",
        {{headers}}
            }
          }
        }
        """;
    }

    public string GetMaskedTokenPreview()
    {
        if (string.IsNullOrEmpty(_config.AuthToken) || _config.AuthToken.Length < 12)
        {
            return "****";
        }
        return $"{_config.AuthToken[..8]}...{_config.AuthToken[^4..]}";
    }

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested || !listener.IsListening) break;
                // قطع ناگهانی یک کلاینت نباید کل سرور محلی (و در نتیجه UI) را تا راه‌اندازی بعدی از کار بیندازد.
                LastError = ex.Message;
                await Task.Delay(100).ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
        }
    }

    private const int MaxRequestBodyBytes = 1_048_576; // 1 MB safety cap

    private static bool IsMobilePublicPath(string path) =>
        (path.StartsWith("/api/mobile/", StringComparison.OrdinalIgnoreCase) &&
         !path.StartsWith("/api/mobile/admin/", StringComparison.OrdinalIgnoreCase)) ||
        string.Equals(path, "/mobile", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/mobile/", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "/api/health", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "/api/v1/health", StringComparison.OrdinalIgnoreCase);

    private static bool IsPrivateOrTailscaleHost(string hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname)) return false;
        if (hostname.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
            hostname.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            hostname.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IPAddress.TryParse(hostname, out var ip)) return false;
        if (IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        if (b.Length != 4) return false;
        return b[0] == 10 ||
               (b[0] == 192 && b[1] == 168) ||
               (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
               (b[0] == 100 && b[1] >= 64 && b[1] <= 127); // Tailscale CGNAT 100.64.0.0/10
    }

    private bool IsAllowedHost(string? host, string path)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        if (string.Equals(host, $"127.0.0.1:{_config.Port}", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(host, $"localhost:{_config.Port}", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IsMobilePublicPath(path)) return false;

        var hostOnly = host;
        var colon = host.LastIndexOf(':');
        if (colon > 0 && !host.Contains(']')) hostOnly = host[..colon];
        return IsPrivateOrTailscaleHost(hostOnly);
    }

    private bool IsAllowedOrigin(string? origin, string path)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;
        if (string.Equals(origin, $"http://127.0.0.1:{_config.Port}", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(origin, $"http://localhost:{_config.Port}", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IsMobilePublicPath(path)) return false;

        if (string.Equals(origin, "capacitor://localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(origin, "ionic://localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(origin, "http://localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(origin, "https://localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return IsPrivateOrTailscaleHost(uri.Host);

        return false;
    }

    private static bool IsLoopbackClient(HttpListenerRequest req)
    {
        var addr = req.RemoteEndPoint?.Address;
        return addr is not null && IPAddress.IsLoopback(addr);
    }

    private bool IsUiSessionAuthorized(HttpListenerRequest req)
    {
        var token = req.Headers["X-ClubOS-Token"];
        if (string.IsNullOrWhiteSpace(token)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(token.Trim()),
            Encoding.UTF8.GetBytes(_uiSessionToken));
    }

    private bool IsQueryUiTokenAuthorized(HttpListenerRequest req)
    {
        var token = req.QueryString["token"];
        if (string.IsNullOrWhiteSpace(token)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(token.Trim()),
            Encoding.UTF8.GetBytes(_uiSessionToken));
    }

    private static bool IsJsonContentType(HttpListenerRequest req)
    {
        var ctHeader = req.ContentType ?? string.Empty;
        return ctHeader.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        var requestId = Guid.NewGuid().ToString("N")[..12];
        res.ContentEncoding = Encoding.UTF8;
        res.Headers["X-Content-Type-Options"] = "nosniff";
        res.Headers["X-Frame-Options"] = "DENY";
        res.Headers["X-Request-Id"] = requestId;
        ApplyCorsHeaders(req, res);

        try
        {
            var path = req.Url?.AbsolutePath?.TrimEnd('/') ?? string.Empty;

            // Q01: Strict Host header validation (loopback for desktop; LAN/Tailscale for mobile paths only)
            if (!IsAllowedHost(req.UserHostName, path))
            {
                await WriteJsonAsync(res, 403, """{"error":"Forbidden host header."}""").ConfigureAwait(false);
                return;
            }

            // Q01: Strict Origin validation
            var origin = req.Headers["Origin"];
            if (!IsAllowedOrigin(origin, path))
            {
                await WriteJsonAsync(res, 403, """{"error":"Forbidden cross-origin request."}""").ConfigureAwait(false);
                return;
            }

            if (!string.IsNullOrWhiteSpace(origin))
            {
                res.Headers["Access-Control-Allow-Origin"] = origin;
                res.Headers["Vary"] = "Origin";
            }

            if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            var isExternalTunnel = IsExternalTunnelRequest(req) || !IsLoopbackClient(req);
            var clientIp = ResolveClientIp(req);

            if (string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, "/api/health", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, "/api/v1/health", StringComparison.OrdinalIgnoreCase))
            {
                var health = JsonSerializer.Serialize(new
                {
                    status = "ok",
                    server = ClubOsMcpEngine.ServerName,
                    version = ClubOsMcpEngine.ServerVersion,
                    protocol = ClubOsMcpEngine.ProtocolVersion,
                    toolsCount = _engine.Tools.Count,
                    uptimeSeconds = (int)(DateTime.UtcNow - _startedAtUtc).TotalSeconds,
                    memoryMb = Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 1),
                    activeMobileSseSubscribers = _mobileRouter.ActiveSseSubscribers,
                    endpoint = EndpointUrl
                });
                await WriteJsonAsync(res, 200, health).ConfigureAwait(false);
                return;
            }

            // Tunnel & LAN security guard: remote clients may ONLY access /api/mobile/* (except admin), /mobile/*, and health
            if (isExternalTunnel && !IsMobilePublicPath(path))
            {
                var blocked = JsonSerializer.Serialize(new
                {
                    ok = false,
                    code = "TUNNEL_FORBIDDEN",
                    message = "دسترسی شبکه‌ای فقط برای مسیرهای مجاز اپلیکیشن موبایل باز است.",
                    requestId
                });
                await WriteJsonAsync(res, 403, blocked).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/mobile", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/mobile/", StringComparison.OrdinalIgnoreCase))
            {
                await ServeStaticMobileAsync(res, path).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/api/mobile/admin/network-info", StringComparison.OrdinalIgnoreCase))
            {
                if (isExternalTunnel || (!IsUiSessionAuthorized(req) && !IsAuthorized(req)))
                {
                    await WriteJsonAsync(res, 403, """{"ok":false,"code":"FORBIDDEN","message":"این مسیر فقط از روی سیستم پذیرش باشگاه مجاز است."}""").ConfigureAwait(false);
                    return;
                }
                await WriteJsonAsync(res, 200, _mobileRouter.BuildNetworkInfoJson(_config.Port, IsLanListening)).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/api/mobile/events/stream", StringComparison.OrdinalIgnoreCase))
            {
                var caller = _mobileRouter.AuthenticateRequest(req);
                if (caller is null)
                {
                    await WriteJsonAsync(res, 401, """{"ok":false,"code":"UNAUTHORIZED","message":"توکن معتبر موبایل برای اتصال زنده ارسال نشده است."}""").ConfigureAwait(false);
                    return;
                }
                await _mobileRouter.HandleSseStreamAsync(ctx, caller, ct).ConfigureAwait(false);
                return;
            }

            if (path.StartsWith("/api/mobile/", StringComparison.OrdinalIgnoreCase))
            {
                if (path.StartsWith("/api/mobile/admin/", StringComparison.OrdinalIgnoreCase) &&
                    (isExternalTunnel || (!IsUiSessionAuthorized(req) && !IsAuthorized(req))))
                {
                    await WriteJsonAsync(res, 403, """{"ok":false,"code":"FORBIDDEN","message":"مدیریت توکن‌های موبایل فقط از روی سیستم پذیرش باشگاه مجاز است."}""").ConfigureAwait(false);
                    return;
                }
                string mobileBody = req.HasEntityBody
                    ? await ReadBodyWithLimitAsync(req, MaxRequestBodyBytes, ct).ConfigureAwait(false)
                    : string.Empty;
                var caller = _mobileRouter.AuthenticateRequest(req);
                var (code, json) = await _mobileRouter.HandleAsync(
                    req.HttpMethod.ToUpperInvariant(),
                    path,
                    req.Url?.Query,
                    mobileBody,
                    clientIp,
                    isExternalTunnel,
                    caller,
                    ct).ConfigureAwait(false);
                await WriteJsonAsync(res, code, json).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/ws/bridge/events", StringComparison.OrdinalIgnoreCase))
            {
                await HandleBridgeWebSocketAsync(ctx, ct).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/api/v1/ui/packs", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(res, 200, BuildUiPacksJson()).ConfigureAwait(false);
                return;
            }

            if (path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase))
            {
                string apiBody = req.HasEntityBody
                    ? await ReadBodyWithLimitAsync(req, MaxRequestBodyBytes, ct).ConfigureAwait(false)
                    : string.Empty;
                var bridgeToken = req.Headers["X-Bridge-Token"];
                var (code, json) = await _v1Router.HandleAsync(
                    req.HttpMethod.ToUpperInvariant(),
                    path,
                    req.Url?.Query,
                    apiBody,
                    bridgeToken,
                    ct).ConfigureAwait(false);
                await WriteJsonAsync(res, code, json).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/api/ui/events", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsUiSessionAuthorized(req) && !IsAuthorized(req) && !IsQueryUiTokenAuthorized(req))
                {
                    await WriteJsonAsync(res, 401, """{"error":"Unauthorized. Missing or invalid X-ClubOS-Token."}""").ConfigureAwait(false);
                    return;
                }
                await _alphaWallRouter.HandleSseAsync(ctx, ct).ConfigureAwait(false);
                return;
            }

            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                // Q01: Require per-launch X-ClubOS-Token (or valid MCP Bearer token) on all /api/* routes
                if (!IsUiSessionAuthorized(req) && !IsAuthorized(req))
                {
                    await WriteJsonAsync(res, 401, """{"error":"Unauthorized. Missing or invalid X-ClubOS-Token."}""").ConfigureAwait(false);
                    return;
                }

                var isWriteWithBody =
                    (string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(req.HttpMethod, "PUT", StringComparison.OrdinalIgnoreCase)) &&
                    req.HasEntityBody &&
                    req.ContentLength64 != 0;

                if (isWriteWithBody && !IsJsonContentType(req))
                {
                    await WriteJsonAsync(res, 415, """{"error":"Content-Type must be application/json."}""").ConfigureAwait(false);
                    return;
                }

                string apiBody = req.HasEntityBody
                    ? await ReadBodyWithLimitAsync(req, MaxRequestBodyBytes, ct).ConfigureAwait(false)
                    : string.Empty;

                var alphaHandled = await _alphaWallRouter.TryHandleAsync(
                    req.HttpMethod.ToUpperInvariant(),
                    path,
                    req.Url?.Query,
                    apiBody,
                    ct).ConfigureAwait(false);
                if (alphaHandled.HasValue)
                {
                    await WriteJsonAsync(res, alphaHandled.Value.StatusCode, alphaHandled.Value.Json).ConfigureAwait(false);
                    return;
                }

                var (code, json) = await _apiRouter.HandleAsync(
                    req.HttpMethod.ToUpperInvariant(),
                    path,
                    req.Url?.Query,
                    apiBody,
                    this,
                    ct).ConfigureAwait(false);
                await WriteJsonAsync(res, code, json).ConfigureAwait(false);
                return;
            }

            if (string.Equals(path, "/mcp", StringComparison.OrdinalIgnoreCase))
            {
                // Q01: Removed spoofable Origin/Referer bypass; require valid MCP token or UI session token
                if (_config.RequireAuthToken && !IsAuthorized(req) && !IsUiSessionAuthorized(req))
                {
                    await WriteJsonAsync(res, 401, """{"error":"Unauthorized. Provide Authorization: Bearer <token>, X-MCP-Token, or X-ClubOS-Token."}""").ConfigureAwait(false);
                    return;
                }

                if (string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    var info = JsonSerializer.Serialize(new
                    {
                        server = ClubOsMcpEngine.ServerName,
                        protocol = ClubOsMcpEngine.ProtocolVersion,
                        transport = "streamable-http",
                        tools = _engine.Tools.Select(t => t.Name)
                    });
                    await WriteJsonAsync(res, 200, info).ConfigureAwait(false);
                    return;
                }

                if (!string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteJsonAsync(res, 405, """{"error":"Method not allowed. Send JSON-RPC 2.0 via POST /mcp."}""").ConfigureAwait(false);
                    return;
                }

                var body = await ReadBodyWithLimitAsync(req, MaxRequestBodyBytes, ct).ConfigureAwait(false);

                var reply = await _engine.HandleJsonRpcAsync(body, IsUiSessionAuthorized(req) ? "Desktop-UI" : "External-MCP", ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(reply))
                {
                    res.StatusCode = 202;
                    res.Close();
                    return;
                }

                await WriteJsonAsync(res, 200, reply).ConfigureAwait(false);
                return;
            }

            // Serve compiled React v3.1 SPA from wwwroot-react
            await ServeStaticReactAsync(res, path).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var (statusCode, errorCode, userMessage) = ex switch
            {
                InvalidDataException => (413, "PAYLOAD_TOO_LARGE", "حجم درخواست بیش از حد مجاز (۱ مگابایت) است."),
                JsonException => (400, "INVALID_JSON", "ساختار JSON درخواست نامعتبر است."),
                ArgumentException => (400, "VALIDATION_ERROR", ex.Message),
                KeyNotFoundException => (404, "NOT_FOUND", ex.Message),
                UnauthorizedAccessException => (403, "FORBIDDEN", ex.Message),
                InvalidOperationException => (409, "CONFLICT", ex.Message),
                OperationCanceledException => (408, "REQUEST_TIMEOUT", "درخواست لغو شد یا زمان آن به پایان رسید."),
                _ => (500, "INTERNAL_ERROR", ex.Message)
            };

            try
            {
                var err = JsonSerializer.Serialize(new
                {
                    ok = false,
                    code = errorCode,
                    error = userMessage,
                    message = userMessage,
                    requestId
                });
                await WriteJsonAsync(res, statusCode, err).ConfigureAwait(false);
            }
            catch { }
        }
    }


    private static bool IsExternalTunnelRequest(HttpListenerRequest req)
    {
        return !string.IsNullOrWhiteSpace(req.Headers["CF-Connecting-IP"]) ||
               !string.IsNullOrWhiteSpace(req.Headers["X-Forwarded-For"]) ||
               !string.IsNullOrWhiteSpace(req.Headers["Tailscale-User-Login"]);
    }

    private static string ResolveClientIp(HttpListenerRequest req)
    {
        var remote = req.RemoteEndPoint?.Address;
        // فقط در صورتی به هدرهای پروکسی اعتماد کن که اتصال مستقیم از لوپ‌بک (مثل cloudflared/tailscale محلی) آمده باشد
        if (remote is not null && IPAddress.IsLoopback(remote))
        {
            var cf = req.Headers["CF-Connecting-IP"];
            if (!string.IsNullOrWhiteSpace(cf)) return cf.Trim();
            var xff = req.Headers["X-Forwarded-For"];
            if (!string.IsNullOrWhiteSpace(xff)) return xff.Split(',')[0].Trim();
        }
        return remote?.ToString() ?? "unknown";
    }

    private void ApplyCorsHeaders(HttpListenerRequest req, HttpListenerResponse res)
    {
        var origin = req.Headers["Origin"];
        var path = req.Url?.AbsolutePath ?? "/";
        var allowedOrigin = "http://127.0.0.1";

        if (!string.IsNullOrWhiteSpace(origin) && (IsAllowedCorsOrigin(origin) || (IsMobilePublicPath(path) && IsAllowedOrigin(origin, path))))
        {
            allowedOrigin = origin;
        }

        res.Headers["Access-Control-Allow-Origin"] = allowedOrigin;
        res.Headers["Vary"] = "Origin";
        res.Headers["Access-Control-Allow-Headers"] = "Content-Type, Authorization, X-MCP-Token, X-ClubOS-Token, X-Bridge-Token, X-Request-Id";
        res.Headers["Access-Control-Allow-Methods"] = "GET, POST, PUT, PATCH, DELETE, OPTIONS";
    }

    private static bool IsAllowedCorsOrigin(string origin)
    {
        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        {
            if (uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var configured = Environment.GetEnvironmentVariable("CLUBOS_ALLOWED_ORIGINS");
        if (string.IsNullOrWhiteSpace(configured)) return false;

        foreach (var raw in configured.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(raw, "*", StringComparison.Ordinal) ||
                string.Equals(raw.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<string> ReadBodyWithLimitAsync(HttpListenerRequest req, int maxBytes, CancellationToken ct)
    {
        if (req.ContentLength64 > maxBytes)
            throw new InvalidDataException("Request body exceeds maximum allowed size.");

        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int total = 0;
        int read;
        while ((read = await req.InputStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new InvalidDataException("Request body exceeds maximum allowed size.");
            ms.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private bool IsAuthorized(HttpListenerRequest req)
    {
        var expected = _config.AuthToken;
        if (string.IsNullOrWhiteSpace(expected)) return true;

        var authHeader = req.Headers["Authorization"];
        if (!string.IsNullOrWhiteSpace(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = authHeader["Bearer ".Length..].Trim();
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(expected)))
                return true;
        }

        var custom = req.Headers["X-MCP-Token"];
        if (!string.IsNullOrWhiteSpace(custom))
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(custom.Trim()), Encoding.UTF8.GetBytes(expected));
        }

        return false;
    }

    private static string? ResolveCliArg(string key)
    {
        var args = Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, key, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                return args[i + 1];
            if (arg.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                return arg[(key.Length + 1)..];
        }
        return null;
    }

    private string? ResolvePluggableHtmlPath()
    {
        if (!string.IsNullOrWhiteSpace(_cliUiFile) && File.Exists(_cliUiFile))
            return Path.GetFullPath(_cliUiFile);

        var activePack = Path.Combine(_uiPacksDir, "active.html");
        if (File.Exists(activePack))
            return activePack;

        return null;
    }

    private string BuildUiPacksJson()
    {
        var activeHtml = ResolvePluggableHtmlPath();
        var activeSource = activeHtml != null
            ? (!string.IsNullOrWhiteSpace(_cliUiFile) && File.Exists(_cliUiFile) ? "cli-ui-file" : "ui-packs-active")
            : (!string.IsNullOrWhiteSpace(_cliUiDir) && Directory.Exists(_cliUiDir) ? "cli-ui-dir" : "wwwroot-react");

        var packs = Directory.Exists(_uiPacksDir)
            ? Directory.GetFiles(_uiPacksDir, "*.html")
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : Array.Empty<string>();

        return JsonSerializer.Serialize(new
        {
            activeSource,
            activeFile = activeHtml != null ? Path.GetFileName(activeHtml) : null,
            uiPacksDir = _uiPacksDir,
            availablePacks = packs
        });
    }

    private string InjectUiSessionToken(string html)
    {
        var metaTag = $"<meta name=\"clubos-session-token\" content=\"{_uiSessionToken}\">";
        var shim = $$"""
<script>
(function(){
  var t = {{JsonSerializer.Serialize(_uiSessionToken)}};
  var origFetch = window.fetch;
  if (typeof origFetch === 'function') {
    window.fetch = function(input, init) {
      var url = typeof input === 'string' ? input : (input && input.url ? input.url : '');
      var isSameApi = url.startsWith('/api/') || url === '/mcp' || url.startsWith(location.origin + '/api/') || url.startsWith(location.origin + '/mcp');
      if (isSameApi) {
        init = Object.assign({}, init);
        var h = new Headers(init.headers || {});
        if (!h.has('X-ClubOS-Token')) h.set('X-ClubOS-Token', t);
        init.headers = h;
      }
      return origFetch.call(this, input, init);
    };
  }
  var OrigES = window.EventSource;
  if (typeof OrigES === 'function') {
    window.EventSource = function(url, cfg) {
      if (typeof url === 'string' && url.indexOf('/api/ui/events') !== -1 && url.indexOf('token=') === -1) {
        url += (url.indexOf('?') === -1 ? '?' : '&') + 'token=' + encodeURIComponent(t);
      }
      return new OrigES(url, cfg);
    };
    window.EventSource.prototype = OrigES.prototype;
  }
})();
</script>
""";
        var injection = $"  {metaTag}\n{shim}";
        return html.Contains("</head>", StringComparison.OrdinalIgnoreCase)
            ? html.Replace("</head>", $"{injection}\n</head>", StringComparison.OrdinalIgnoreCase)
            : injection + html;
    }

    private async Task ServeStaticMobileAsync(HttpListenerResponse res, string path)
    {
        var rel = path.Length <= "/mobile".Length
            ? "index.html"
            : path["/mobile/".Length..].TrimStart('/');
        if (string.IsNullOrWhiteSpace(rel) || !rel.Contains('.'))
            rel = "index.html";

        if (rel.Contains("..", StringComparison.Ordinal) ||
            rel.Contains('\\') ||
            rel.Contains(':', StringComparison.Ordinal) ||
            rel.Contains('\0', StringComparison.Ordinal))
        {
            res.StatusCode = 403;
            res.Close();
            return;
        }

        if (!Directory.Exists(_mobileWwwRoot))
        {
            await WriteJsonAsync(res, 404, """{"ok":false,"error":"نسخه وب موبایل (wwwroot-mobile) هنوز بیلد نشده است."}""").ConfigureAwait(false);
            return;
        }

        var canonicalRoot = Path.GetFullPath(_mobileWwwRoot);
        var rootWithSep = canonicalRoot.EndsWith(Path.DirectorySeparatorChar)
            ? canonicalRoot
            : canonicalRoot + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(canonicalRoot, rel.Replace('/', Path.DirectorySeparatorChar)));

        if (!fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            res.StatusCode = 403;
            res.Close();
            return;
        }

        if (!File.Exists(fullPath))
            fullPath = Path.Combine(canonicalRoot, "index.html");

        if (!File.Exists(fullPath))
        {
            await WriteJsonAsync(res, 404, """{"ok":false,"error":"mobile index.html not found"}""").ConfigureAwait(false);
            return;
        }

        // نکته امنیتی: هرگز X-ClubOS-Token دسکتاپ به HTML موبایل تزریق نمی‌شود.
        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var bytes = await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false);
        res.Headers["Cache-Control"] = ext == ".html" ? "no-store" : "public, max-age=3600";
        res.ContentType = ext switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".json" or ".webmanifest" => "application/manifest+json; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".ico" => "image/x-icon",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream"
        };
        res.StatusCode = 200;
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        res.Close();
    }

    private async Task ServeStaticReactAsync(HttpListenerResponse res, string path)
    {
        // 1. Direct preview of any standalone HTML UI pack or modular UI asset via /ui-packs/...
        if (path.StartsWith("/ui-packs/", StringComparison.OrdinalIgnoreCase))
        {
            var packRel = path["/ui-packs/".Length..].TrimStart('/');
            if (string.IsNullOrWhiteSpace(packRel) ||
                packRel.Contains("..", StringComparison.Ordinal) ||
                packRel.Contains('\\') ||
                packRel.Contains(':', StringComparison.Ordinal) ||
                packRel.Contains('\0', StringComparison.Ordinal))
            {
                res.StatusCode = 403;
                res.Close();
                return;
            }

            var canonicalPacksRoot = Path.GetFullPath(_uiPacksDir);
            var packsRootWithSep = canonicalPacksRoot.EndsWith(Path.DirectorySeparatorChar)
                ? canonicalPacksRoot
                : canonicalPacksRoot + Path.DirectorySeparatorChar;
            var packFull = Path.GetFullPath(Path.Combine(canonicalPacksRoot, packRel.Replace('/', Path.DirectorySeparatorChar)));

            if (!packFull.StartsWith(packsRootWithSep, StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 403;
                res.Close();
                return;
            }

            if (!File.Exists(packFull))
            {
                await WriteJsonAsync(res, 404, """{"error":"ui pack asset not found"}""").ConfigureAwait(false);
                return;
            }

            res.Headers["Cache-Control"] = "no-store";
            var packExt = Path.GetExtension(packFull).ToLowerInvariant();
            if (packExt == ".html")
            {
                var packHtml = await File.ReadAllTextAsync(packFull, Encoding.UTF8).ConfigureAwait(false);
                var packBytes = Encoding.UTF8.GetBytes(InjectUiSessionToken(packHtml));
                res.ContentType = "text/html; charset=utf-8";
                res.StatusCode = 200;
                res.ContentLength64 = packBytes.Length;
                await res.OutputStream.WriteAsync(packBytes).ConfigureAwait(false);
                res.Close();
                return;
            }

            var contentType = packExt switch
            {
                ".css" => "text/css; charset=utf-8",
                ".js" => "application/javascript; charset=utf-8",
                ".json" => "application/json; charset=utf-8",
                ".svg" => "image/svg+xml",
                ".png" => "image/png",
                ".woff2" => "font/woff2",
                _ => "application/octet-stream"
            };
            var assetBytes = await File.ReadAllBytesAsync(packFull).ConfigureAwait(false);
            res.ContentType = contentType;
            res.StatusCode = 200;
            res.ContentLength64 = assetBytes.Length;
            await res.OutputStream.WriteAsync(assetBytes).ConfigureAwait(false);
            res.Close();
            return;
        }

        var cleanRel = path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var isSpaRoot = string.IsNullOrWhiteSpace(cleanRel) ||
                        string.Equals(cleanRel, "index.html", StringComparison.OrdinalIgnoreCase) ||
                        !cleanRel.Contains('.');

        // 2. Pluggable single-file HTML UI override (--ui-file <path> or ui-packs/active.html)
        if (isSpaRoot)
        {
            var pluggableHtml = ResolvePluggableHtmlPath();
            if (pluggableHtml != null)
            {
                res.Headers["Cache-Control"] = "no-store";
                var html = await File.ReadAllTextAsync(pluggableHtml, Encoding.UTF8).ConfigureAwait(false);
                var htmlBytes = Encoding.UTF8.GetBytes(InjectUiSessionToken(html));
                res.ContentType = "text/html; charset=utf-8";
                res.StatusCode = 200;
                res.ContentLength64 = htmlBytes.Length;
                await res.OutputStream.WriteAsync(htmlBytes).ConfigureAwait(false);
                res.Close();
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(cleanRel) || !cleanRel.Contains('.'))
        {
            cleanRel = "index.html";
        }

        // Q02: Strict path traversal & rooted-path guard
        if (cleanRel.Contains("..", StringComparison.Ordinal) ||
            cleanRel.Contains(':', StringComparison.Ordinal) ||
            cleanRel.Contains('\0', StringComparison.Ordinal) ||
            Path.IsPathRooted(cleanRel))
        {
            res.StatusCode = 403;
            res.Close();
            return;
        }

        var staticRoot = !string.IsNullOrWhiteSpace(_cliUiDir) && Directory.Exists(_cliUiDir)
            ? _cliUiDir
            : _reactWwwRoot;

        var canonicalRoot = Path.GetFullPath(staticRoot);
        var rootWithSep = canonicalRoot.EndsWith(Path.DirectorySeparatorChar)
            ? canonicalRoot
            : canonicalRoot + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(canonicalRoot, cleanRel));

        if (!fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            res.StatusCode = 403;
            res.Close();
            return;
        }

        if (!File.Exists(fullPath))
        {
            fullPath = Path.Combine(canonicalRoot, "index.html");
        }

        if (!File.Exists(fullPath))
        {
            await WriteJsonAsync(res, 404, """{"error":"No UI found. Build wwwroot-react or place an HTML UI in ui-packs/active.html"}""").ConfigureAwait(false);
            return;
        }

        byte[] bytes;
        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        if (ext == ".html")
        {
            // Q01: Inject per-launch UI session token into served HTML for WebView2 SPA
            var html = await File.ReadAllTextAsync(fullPath, Encoding.UTF8).ConfigureAwait(false);
            bytes = Encoding.UTF8.GetBytes(InjectUiSessionToken(html));
        }
        else
        {
            bytes = await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false);
        }

        res.ContentType = ext switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".ico" => "image/x-icon",
            ".woff2" => "font/woff2",
            ".woff" => "font/woff",
            ".json" => "application/json; charset=utf-8",
            _ => "application/octet-stream"
        };
        res.StatusCode = 200;
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        res.Close();
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int statusCode, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        res.StatusCode = statusCode;
        res.ContentType = "application/json; charset=utf-8";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        res.Close();
    }

    private void SaveConfigProtected(McpServerConfig cfg)
    {
        try
        {
            var plainBytes = Encoding.UTF8.GetBytes(cfg.AuthToken);
            var protectedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            cfg.AuthTokenProtected = Convert.ToBase64String(protectedBytes);
            cfg.LegacyPlaintextAuthToken = null;
            File.WriteAllText(_configPath, JsonSerializer.Serialize(cfg, JsonOpts));
        }
        catch { }
    }

    private McpServerConfig LoadOrCreateConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var loaded = JsonSerializer.Deserialize<McpServerConfig>(File.ReadAllText(_configPath));
                if (loaded is not null)
                {
                    if (!string.IsNullOrWhiteSpace(loaded.AuthTokenProtected))
                    {
                        var protectedBytes = Convert.FromBase64String(loaded.AuthTokenProtected);
                        var plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                        loaded.AuthToken = Encoding.UTF8.GetString(plainBytes);
                        return loaded;
                    }

                    if (!string.IsNullOrWhiteSpace(loaded.LegacyPlaintextAuthToken))
                    {
                        // Transparent one-time migration from plaintext to Windows DPAPI
                        loaded.AuthToken = loaded.LegacyPlaintextAuthToken;
                        SaveConfigProtected(loaded);
                        return loaded;
                    }

                    loaded.AuthToken = GenerateSecureToken();
                    SaveConfigProtected(loaded);
                    return loaded;
                }
            }
        }
        catch { }

        var fresh = new McpServerConfig
        {
            AutoStart = true,
            Port = 43880,
            RequireAuthToken = true,
            AuthToken = GenerateSecureToken()
        };
        SaveConfigProtected(fresh);
        return fresh;
    }

    private static string GenerateSecureToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(24);
        return "clubos_" + Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public void Dispose() => Stop();

    private async Task HandleBridgeWebSocketAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var token = req.Headers["X-Bridge-Token"] ?? req.QueryString["token"];
        if (!_bridgeService.ValidateBridgeToken(token))
        {
            await WriteJsonAsync(ctx.Response, 401, """{"error":"Unauthorized bridge WebSocket token"}""").ConfigureAwait(false);
            return;
        }

        if (!req.IsWebSocketRequest)
        {
            await WriteJsonAsync(ctx.Response, 400, """{"error":"Expected WebSocket upgrade on /ws/bridge/events"}""").ConfigureAwait(false);
            return;
        }

        HttpListenerWebSocketContext wsCtx;
        try
        {
            wsCtx = await ctx.AcceptWebSocketAsync(subProtocol: null).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await WriteJsonAsync(ctx.Response, 500, JsonSerializer.Serialize(new { error = ex.Message })).ConfigureAwait(false);
            return;
        }

        using var ws = wsCtx.WebSocket;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var pumpTask = Task.Run(async () =>
        {
            while (ws.State == WebSocketState.Open && !linkedCts.IsCancellationRequested)
            {
                var pending = _bridgeService.DrainPendingCommandsForBridge();
                foreach (var cmd in pending)
                {
                    var envelope = JsonSerializer.Serialize(new { type = "command", command = cmd });
                    var bytes = Encoding.UTF8.GetBytes(envelope);
                    await ws.SendAsync(bytes, WebSocketMessageType.Text, true, linkedCts.Token).ConfigureAwait(false);
                }
                await Task.Delay(250, linkedCts.Token).ConfigureAwait(false);
            }
        }, linkedCts.Token);

        var buffer = new byte[8192];
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var recv = await ws.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                if (recv.MessageType == WebSocketMessageType.Close)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", ct).ConfigureAwait(false);
                    break;
                }

                if (recv.MessageType == WebSocketMessageType.Text && recv.Count > 0)
                {
                    var text = Encoding.UTF8.GetString(buffer, 0, recv.Count);
                    using var doc = JsonDocument.Parse(text);
                    var msgType = doc.RootElement.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
                    if (string.Equals(msgType, "heartbeat", StringComparison.OrdinalIgnoreCase))
                    {
                        var bridgeId = doc.RootElement.TryGetProperty("bridgeId", out var bEl) ? bEl.GetString() ?? "ws-bridge" : "ws-bridge";
                        int? deviceId = doc.RootElement.TryGetProperty("deviceId", out var dEl) && dEl.ValueKind == JsonValueKind.Number ? dEl.GetInt32() : null;
                        int? latency = doc.RootElement.TryGetProperty("latencyMs", out var lEl) && lEl.ValueKind == JsonValueKind.Number ? lEl.GetInt32() : null;
                        await _bridgeService.RecordHeartbeatAsync(new BridgeHeartbeatRequest(bridgeId, deviceId, null, latency, true), ct).ConfigureAwait(false);
                    }
                    else if (string.Equals(msgType, "ack", StringComparison.OrdinalIgnoreCase))
                    {
                        var cmdId = doc.RootElement.TryGetProperty("commandId", out var cEl) ? cEl.GetString() ?? string.Empty : string.Empty;
                        var ok = doc.RootElement.TryGetProperty("succeeded", out var sEl) && sEl.GetBoolean();
                        var msg = doc.RootElement.TryGetProperty("message", out var mEl) ? mEl.GetString() : null;
                        await _bridgeService.AcknowledgeCommandAsync(cmdId, ok, msg, ct).ConfigureAwait(false);
                    }
                }
            }
        }
        catch
        {
            // Bridge disconnected
        }
        finally
        {
            linkedCts.Cancel();
            try { await pumpTask.ConfigureAwait(false); } catch { }
        }
    }

}
