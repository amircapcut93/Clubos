using System.IO;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.Json;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;

namespace ClubOS.Desktop.Services;

public sealed class ClubOsMobileApiRouter
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMobileDeviceTokenStore _tokens;
    private readonly IMobileAuditLogService _audit;
    private readonly IMobileEventBus _eventBus;
    private readonly ISlidingWindowRateLimiter _rateLimiter;

    public ClubOsMobileApiRouter(
        IServiceScopeFactory scopeFactory,
        IMobileDeviceTokenStore tokens,
        IMobileAuditLogService audit,
        IMobileEventBus eventBus,
        ISlidingWindowRateLimiter rateLimiter)
    {
        _scopeFactory = scopeFactory;
        _tokens = tokens;
        _audit = audit;
        _eventBus = eventBus;
        _rateLimiter = rateLimiter;
    }

    public int ActiveSseSubscribers => _eventBus.ActiveSubscriberCount;

    public MobileDeviceTokenSummary? AuthenticateRequest(HttpListenerRequest req)
    {
        var auth = req.Headers["Authorization"];
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return _tokens.ValidateToken(auth["Bearer ".Length..].Trim());
        }

        // Allow ?token=... for EventSource/SSE clients that cannot attach custom headers
        var queryToken = ParseQueryParam(req.Url?.Query, "token");
        if (!string.IsNullOrWhiteSpace(queryToken))
        {
            return _tokens.ValidateToken(queryToken);
        }

        return null;
    }

    public async Task<(int StatusCode, string Json)> HandleAsync(
        string method,
        string path,
        string? rawQuery,
        string body,
        string clientIp,
        bool isExternalTunnel,
        MobileDeviceTokenSummary? caller,
        CancellationToken ct)
    {
        // Local-only mobile token administration (strictly blocked via external tunnel)
        if (path.StartsWith("/api/mobile/admin/tokens", StringComparison.OrdinalIgnoreCase))
        {
            if (isExternalTunnel)
            {
                return Forbidden("مدیریت توکن‌های موبایل فقط از روی سیستم پذیرش باشگاه مجاز است.");
            }

            return HandleAdminTokens(method, path, body);
        }

        // All other /api/mobile/* endpoints require valid device Bearer token
        if (caller is null)
        {
            return (401, JsonSerializer.Serialize(new
            {
                ok = false,
                code = "UNAUTHORIZED",
                message = "توکن معتبر موبایل ارسال نشده یا باطل شده است."
            }, JsonOpts));
        }

        // Per-device sliding window rate limit: 90 req / minute
        if (!_rateLimiter.TryAcquire($"mobile:{caller.TokenId}", 90, TimeSpan.FromMinutes(1)))
        {
            return (429, JsonSerializer.Serialize(new
            {
                ok = false,
                code = "RATE_LIMITED",
                message = "تعداد درخواست‌ها بیش از حد مجاز است. چند ثانیه بعد تلاش کنید."
            }, JsonOpts));
        }

        if (method == "GET" && path.Equals("/api/mobile/ping", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(new
            {
                ok = true,
                role = caller.Role.ToString().ToLowerInvariant(),
                deviceLabel = caller.DeviceLabel,
                serverTimeUtc = DateTime.UtcNow,
                toastDurationMs = 3000
            });
        }

        // --- Staff & Manager shared routes (Lockers + Live Attendance) ---
        if (method == "GET" && path.Equals("/api/mobile/lockers", StringComparison.OrdinalIgnoreCase))
        {
            using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var lockers = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
            return Ok(new { ok = true, count = lockers.Count, lockers });
        }

        if (method == "GET" && path.Equals("/api/mobile/attendances", StringComparison.OrdinalIgnoreCase))
        {
            using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var lockers = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
            var active = lockers
                .Where(l => !string.IsNullOrWhiteSpace(l.AssignedMemberName))
                .Select(l => new
                {
                    lockerNumber = l.LockerNumber,
                    memberId = l.AssignedMemberId,
                    memberName = l.AssignedMemberName,
                    enteredAtUtc = l.EnteredAtUtc,
                    status = l.State.ToString(),
                    isOverdue = l.IsOverdue
                })
                .ToList();
            return Ok(new { ok = true, activeCount = active.Count, items = active });
        }

        if (method == "POST" && path.StartsWith("/api/mobile/lockers/", StringComparison.OrdinalIgnoreCase))
        {
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            // api / mobile / lockers / {number} / {open|checkout}
            if (segments.Length == 5 && int.TryParse(segments[3], out var lockerNumber))
            {
                var action = segments[4].ToLowerInvariant();
                if (action == "open")
                {
                    if (!_rateLimiter.TryAcquire($"mobile-open:{caller.TokenId}", 20, TimeSpan.FromMinutes(1)))
                    {
                        return (429, JsonSerializer.Serialize(new
                        {
                            ok = false,
                            code = "RATE_LIMITED",
                            message = "محدودیت نرخ باز کردن کمد فعال شد."
                        }, JsonOpts));
                    }

                    using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var result = await reception.OpenLockerByNumberAsync(lockerNumber, ct).ConfigureAwait(false);
                    var openMsg = result.Succeeded
                        ? $"فرمان باز شدن کمد {lockerNumber} با موفقیت ارسال شد ({result.ElapsedMs}ms)"
                        : (result.ErrorMessage ?? $"خطا در باز کردن کمد {lockerNumber}");
                    _audit.Record(
                        caller.DeviceLabel,
                        caller.Role,
                        "locker_open",
                        lockerNumber,
                        clientIp,
                        openMsg);

                    _eventBus.Publish(new MobileLiveEvent(
                        Id: Guid.NewGuid().ToString("N")[..12],
                        Type: "locker_opened",
                        Title: $"باز شدن کمد {lockerNumber}",
                        Message: $"توسط {caller.DeviceLabel} ({(caller.Role == MobileRole.Manager ? "مدیر" : "پرسنل")})",
                        RouteHint: "lockers",
                        TargetId: lockerNumber,
                        Audience: "all",
                        CreatedAtUtc: DateTime.UtcNow,
                        AutoDismissMs: 3000));

                    return Ok(new { ok = result.Succeeded, lockerNumber, attemptsUsed = result.AttemptsUsed, elapsedMs = result.ElapsedMs, message = openMsg });
                }

                if (action == "checkout")
                {
                    using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var checkedOut = await reception.CheckOutLockerAsync(lockerNumber, ct).ConfigureAwait(false);
                    _audit.Record(
                        caller.DeviceLabel,
                        caller.Role,
                        "locker_checkout",
                        lockerNumber,
                        clientIp,
                        checkedOut ? "آزادسازی کمد انجام شد" : "کمد در وضعیت اشغال نبود");

                    if (checkedOut)
                    {
                        _eventBus.Publish(new MobileLiveEvent(
                            Id: Guid.NewGuid().ToString("N")[..12],
                            Type: "locker_checkout",
                            Title: $"خروج و آزادسازی کمد {lockerNumber}",
                            Message: $"ثبت توسط {caller.DeviceLabel}",
                            RouteHint: "attendances",
                            TargetId: lockerNumber,
                            Audience: "all",
                            CreatedAtUtc: DateTime.UtcNow,
                            AutoDismissMs: 3000));
                    }

                    return Ok(new
                    {
                        ok = checkedOut,
                        lockerNumber,
                        message = checkedOut ? $"کمد {lockerNumber} آزاد شد" : $"کمد {lockerNumber} در حال استفاده نبود"
                    });
                }
            }
        }

        // --- Manager-only routes (Overview, Members, Reports, Audit) ---
        if (caller.Role != MobileRole.Manager)
        {
            return Forbidden("این بخش فقط برای حساب مدیر باشگاه (manager) مجاز است.");
        }

        if (method == "GET" && path.Equals("/api/mobile/overview", StringComparison.OrdinalIgnoreCase))
        {
            using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
            return Ok(new { ok = true, summary });
        }

        if (method == "GET" && path.Equals("/api/mobile/members", StringComparison.OrdinalIgnoreCase))
        {
            var q = ParseQueryParam(rawQuery, "q");
            var limitStr = ParseQueryParam(rawQuery, "limit");
            var limit = int.TryParse(limitStr, out var parsedLimit) ? Math.Clamp(parsedLimit, 1, 200) : 50;
            using var scope = _scopeFactory.CreateScope(); var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>(); var members = await reception.SearchMembersAsync(q, limit, ct).ConfigureAwait(false);
            return Ok(new { ok = true, count = members.Count, members });
        }

        if (method == "GET" && path.Equals("/api/mobile/reports", StringComparison.OrdinalIgnoreCase))
        {
            var periodRaw = ParseQueryParam(rawQuery, "period");
            var period = Enum.TryParse<ReportPeriod>(periodRaw, true, out var parsed)
                ? parsed
                : ReportPeriod.Last30Days;
            using var scope = _scopeFactory.CreateScope(); var reports = scope.ServiceProvider.GetRequiredService<IReportsService>(); var report = await reports.GetComprehensiveReportAsync(period, allowSampleFallback: true, ct).ConfigureAwait(false);
            return Ok(new { ok = true, period = period.ToString(), report });
        }

        if (method == "GET" && path.Equals("/api/mobile/audit", StringComparison.OrdinalIgnoreCase))
        {
            var limitStr = ParseQueryParam(rawQuery, "limit");
            var limit = int.TryParse(limitStr, out var parsedLimit) ? Math.Clamp(parsedLimit, 1, 500) : 100;
            var entries = _audit.GetRecent(limit);
            return Ok(new { ok = true, count = entries.Count, entries });
        }

        return (404, JsonSerializer.Serialize(new
        {
            ok = false,
            code = "NOT_FOUND",
            message = $"مسیر موبایل یافت نشد: {path}"
        }, JsonOpts));
    }

    public async Task HandleSseStreamAsync(
        HttpListenerContext ctx,
        MobileDeviceTokenSummary caller,
        CancellationToken serverCt)
    {
        var res = ctx.Response;
        res.StatusCode = 200;
        res.ContentType = "text/event-stream; charset=utf-8";
        res.Headers["Cache-Control"] = "no-cache";
        res.Headers["Connection"] = "keep-alive";
        res.Headers["X-Accel-Buffering"] = "no";

        await using var writer = new StreamWriter(res.OutputStream, new UTF8Encoding(false), leaveOpen: false);
        var welcome = JsonSerializer.Serialize(new
        {
            type = "connected",
            role = caller.Role.ToString().ToLowerInvariant(),
            deviceLabel = caller.DeviceLabel,
            toastDurationMs = 3000
        }, JsonOpts);

        await writer.WriteAsync($"event: connected\ndata: {welcome}\n\n").ConfigureAwait(false);
        await writer.FlushAsync(serverCt).ConfigureAwait(false);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(serverCt);
        var heartbeatTask = Task.Run(async () =>
        {
            while (!linkedCts.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), linkedCts.Token).ConfigureAwait(false);
                await writer.WriteAsync(": ping\n\n").ConfigureAwait(false);
                await writer.FlushAsync(linkedCts.Token).ConfigureAwait(false);
            }
        }, linkedCts.Token);

        try
        {
            await foreach (var evt in _eventBus.SubscribeAsync(caller.Role, linkedCts.Token).ConfigureAwait(false))
            {
                var json = JsonSerializer.Serialize(evt, JsonOpts);
                await writer.WriteAsync($"id: {evt.Id}\nevent: {evt.Type}\ndata: {json}\n\n").ConfigureAwait(false);
                await writer.FlushAsync(linkedCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal disconnect / shutdown
        }
        catch (HttpListenerException)
        {
            // Client closed stream
        }
        finally
        {
            linkedCts.Cancel();
            try { await heartbeatTask.ConfigureAwait(false); } catch { }
        }
    }

    private (int StatusCode, string Json) HandleAdminTokens(string method, string path, string body)
    {
        if (method == "GET" && path.Equals("/api/mobile/admin/tokens", StringComparison.OrdinalIgnoreCase))
        {
            var items = _tokens.ListTokens();
            return Ok(new { ok = true, count = items.Count, tokens = items });
        }

        if (method == "POST" && path.Equals("/api/mobile/admin/tokens", StringComparison.OrdinalIgnoreCase))
        {
            string deviceLabel = "گوشی پرسنل";
            MobileRole role = MobileRole.Staff;

            if (!string.IsNullOrWhiteSpace(body))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("deviceLabel", out var lbl))
                    deviceLabel = lbl.GetString() ?? deviceLabel;
                if (doc.RootElement.TryGetProperty("role", out var rProp))
                {
                    var rStr = (rProp.GetString() ?? "staff").Trim();
                    role = string.Equals(rStr, "manager", StringComparison.OrdinalIgnoreCase)
                        ? MobileRole.Manager
                        : MobileRole.Staff;
                }
            }

            var issued = _tokens.CreateToken(deviceLabel, role);
            return (201, JsonSerializer.Serialize(new
            {
                ok = true,
                token = issued.PlaintextToken,
                summary = issued.Summary,
                warning = "این توکن فقط همین یک‌بار نمایش داده می‌شود؛ آن را در اپلیکیشن موبایل ذخیره کنید."
            }, JsonOpts));
        }

        if (method == "POST" && path.EndsWith("/revoke", StringComparison.OrdinalIgnoreCase))
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            // api / mobile / admin / tokens / {id} / revoke
            if (parts.Length == 6)
            {
                var revoked = _tokens.RevokeToken(parts[4]);
                return revoked
                    ? Ok(new { ok = true, message = "توکن دستگاه باطل شد." })
                    : (404, JsonSerializer.Serialize(new { ok = false, message = "توکن یافت نشد." }, JsonOpts));
            }
        }

        return (405, JsonSerializer.Serialize(new { ok = false, message = "متد یا مسیر نامعتبر است." }, JsonOpts));
    }

    private static (int StatusCode, string Json) Ok(object payload) =>
        (200, JsonSerializer.Serialize(payload, JsonOpts));

    private static (int StatusCode, string Json) Forbidden(string message) =>
        (403, JsonSerializer.Serialize(new { ok = false, code = "FORBIDDEN", message }, JsonOpts));

    private static string? ParseQueryParam(string? rawQuery, string key)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return null;
        var trimmed = rawQuery.TrimStart('?');
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..idx]);
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(pair[(idx + 1)..]);
        }
        return null;
    }
}
