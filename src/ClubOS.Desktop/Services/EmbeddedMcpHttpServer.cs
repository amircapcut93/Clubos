using System.IO;
using System.Net;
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
    private readonly string _configPath;
    private readonly string _reactWwwRoot;
    private readonly object _sync = new();
    private readonly string _uiSessionToken = "clubos_ui_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private McpServerConfig _config;

    public event Action? StateChanged;
    public string UiSessionToken => _uiSessionToken;

    public EmbeddedMcpHttpServer(ClubOsMcpEngine engine, ClubOsWebApiRouter apiRouter)
    {
        _engine = engine;
        _apiRouter = apiRouter;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "mcp-server.json");
        _reactWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot-react");
        _config = LoadOrCreateConfig();
    }

    public bool IsRunning => _listener?.IsListening == true;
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
                var listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{_config.Port}/");
                listener.Start();

                var cts = new CancellationTokenSource();
                _listener = listener;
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
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
        }
    }

    private bool IsAllowedHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        return string.Equals(host, $"127.0.0.1:{_config.Port}", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(host, $"localhost:{_config.Port}", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;
        return string.Equals(origin, $"http://127.0.0.1:{_config.Port}", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(origin, $"http://localhost:{_config.Port}", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsUiSessionAuthorized(HttpListenerRequest req)
    {
        var token = req.Headers["X-ClubOS-Token"];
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
        res.ContentEncoding = Encoding.UTF8;
        res.Headers["X-Content-Type-Options"] = "nosniff";
        res.Headers["X-Frame-Options"] = "DENY";

        try
        {
            // Q01: Strict Host header validation (blocks DNS rebinding)
            if (!IsAllowedHost(req.UserHostName))
            {
                await WriteJsonAsync(res, 403, """{"error":"Forbidden host header."}""").ConfigureAwait(false);
                return;
            }

            // Q01: Strict Origin validation (exact scheme + loopback + port)
            var origin = req.Headers["Origin"];
            if (!IsAllowedOrigin(origin))
            {
                await WriteJsonAsync(res, 403, """{"error":"Forbidden cross-origin request."}""").ConfigureAwait(false);
                return;
            }

            if (!string.IsNullOrWhiteSpace(origin))
            {
                res.Headers["Access-Control-Allow-Origin"] = origin;
                res.Headers["Vary"] = "Origin";
            }
            res.Headers["Access-Control-Allow-Headers"] = "Content-Type, Authorization, X-MCP-Token, X-ClubOS-Token";
            res.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";

            if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            var path = req.Url?.AbsolutePath?.TrimEnd('/') ?? string.Empty;
            if (string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase))
            {
                var health = JsonSerializer.Serialize(new
                {
                    status = "ok",
                    server = ClubOsMcpEngine.ServerName,
                    version = ClubOsMcpEngine.ServerVersion,
                    protocol = ClubOsMcpEngine.ProtocolVersion,
                    toolsCount = _engine.Tools.Count,
                    endpoint = EndpointUrl
                });
                await WriteJsonAsync(res, 200, health).ConfigureAwait(false);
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

                if (string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) && !IsJsonContentType(req))
                {
                    await WriteJsonAsync(res, 415, """{"error":"Content-Type must be application/json."}""").ConfigureAwait(false);
                    return;
                }

                string apiBody = string.Empty;
                if (req.HasEntityBody)
                {
                    using var r = new StreamReader(req.InputStream, Encoding.UTF8);
                    apiBody = await r.ReadToEndAsync(ct).ConfigureAwait(false);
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

                string body;
                using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                {
                    body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                }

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
            try
            {
                var err = JsonSerializer.Serialize(new { error = ex.Message });
                await WriteJsonAsync(res, 500, err).ConfigureAwait(false);
            }
            catch { }
        }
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

    private async Task ServeStaticReactAsync(HttpListenerResponse res, string path)
    {
        var cleanRel = path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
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

        var canonicalRoot = Path.GetFullPath(_reactWwwRoot);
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
            await WriteJsonAsync(res, 404, """{"error":"wwwroot-react not built"}""").ConfigureAwait(false);
            return;
        }

        byte[] bytes;
        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        if (ext == ".html")
        {
            // Q01: Inject per-launch UI session token into served HTML for WebView2 SPA
            var html = await File.ReadAllTextAsync(fullPath, Encoding.UTF8).ConfigureAwait(false);
            var metaTag = $"<meta name=\"clubos-session-token\" content=\"{_uiSessionToken}\">";
            html = html.Contains("</head>", StringComparison.OrdinalIgnoreCase)
                ? html.Replace("</head>", $"  {metaTag}\n</head>", StringComparison.OrdinalIgnoreCase)
                : metaTag + html;
            bytes = Encoding.UTF8.GetBytes(html);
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
}
