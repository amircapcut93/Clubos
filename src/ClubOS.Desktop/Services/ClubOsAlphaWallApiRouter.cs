using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

/// <summary>
/// Adapter router bridging the pluggable single-file UI <c>alpha-locker-wall</c> (v3.1.0)
/// manifest endpoints (<c>/api/ui/snapshot</c>, <c>/api/ui/events</c>, <c>/api/visits</c>,
/// <c>/api/lockers/{no}/disable</c>, etc.) onto ClubOS's real .NET 8 services and EF Core store.
/// Returns <c>null</c> for unmatched paths so <see cref="EmbeddedMcpHttpServer"/> falls through
/// to <see cref="ClubOsWebApiRouter"/> with zero regression.
/// </summary>
public sealed class ClubOsAlphaWallApiRouter
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly (int Id, string Ip, int Start, int End, int Count)[] BoardLayout =
    [
        (1, "192.168.1.201", 1, 16, 16),
        (2, "192.168.1.202", 17, 32, 16),
        (3, "192.168.1.203", 33, 44, 12),
        (4, "192.168.1.204", 45, 60, 16),
        (5, "192.168.1.205", 61, 76, 16),
        (6, "192.168.1.206", 77, 84, 8)
    ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly InAppAiAssistantService _aiService;
    private readonly ClubOsMcpEngine _mcpEngine;
    private readonly HardwareRuntimeOptions _hardwareOptions;
    private readonly BornaBackupAutoSyncHostedService _bornaAutoSync;
    private readonly IMobileEventBus _mobileEventBus;

    // Runtime UI-only state not yet persisted in SQL Server tables
    private readonly ConcurrentDictionary<int, string> _lockerNotes = new();
    private readonly ConcurrentQueue<object> _deniedVisits = new();
    private readonly ConcurrentQueue<object> _hwLogs = new();
    private sealed record SseClient(HttpListenerResponse Response, SemaphoreSlim Gate);
    private readonly ConcurrentDictionary<Guid, SseClient> _sseClients = new();
    /// <summary>شناسه‌هایی که واقعاً از ترمینال .101 خوانده شده‌اند؛ کلید: (عضو یا ۰ برای فرم ثبت‌نام، اسلات).</summary>
    private readonly ConcurrentDictionary<(int MemberId, int Slot), int> _capturedFingers = new();
    private static readonly string[] FingerLabels = ["شست راست", "اشاره راست", "اشاره چپ"];
    private sealed record AlphaWallSettings(
        long InsuranceToman,
        bool FriClosed,
        string Note,
        int MaxFreezeDays = 15,
        int MinFreezeDays = 3,
        int DefaultGraceDays = 1);
    private sealed record FreezeLogEntry(
        int MemberId,
        int SubscriptionId,
        long FromMs,
        long UntilMs,
        int Days,
        string Reason,
        bool Active,
        long? EndedAtMs = null,
        int? UsedDays = null);
    private static readonly string AlphaSettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClubOS", "alpha-wall-settings.json");
    private AlphaWallSettings _alphaSettings = LoadAlphaSettings();

    private static AlphaWallSettings LoadAlphaSettings()
    {
        try
        {
            if (File.Exists(AlphaSettingsPath) &&
                JsonSerializer.Deserialize<AlphaWallSettings>(File.ReadAllText(AlphaSettingsPath)) is { InsuranceToman: >= 0 } saved)
            {
                var maxF = Math.Clamp(saved.MaxFreezeDays <= 0 ? 15 : saved.MaxFreezeDays, 1, 90);
                var minF = Math.Clamp(saved.MinFreezeDays <= 0 ? 3 : saved.MinFreezeDays, 1, maxF);
                var graceD = Math.Clamp(saved.DefaultGraceDays <= 0 ? 1 : saved.DefaultGraceDays, 1, 14);
                return saved with { MaxFreezeDays = maxF, MinFreezeDays = minF, DefaultGraceDays = graceD };
            }
        }
        catch { /* فایل خراب: مقدار پیش‌فرض */ }
        return new AlphaWallSettings(210_000, true, "جمعه‌ها تعطیل است", 15, 3, 1);
    }
    private volatile bool _mockModeOverride;
    private object? _lastLcd;
    private readonly object _backupCacheLock = new();
    private DateTime _backupCacheExpiresUtc = DateTime.MinValue;
    private IReadOnlyList<BackupFileItem>? _backupCache;

    public ClubOsAlphaWallApiRouter(
        IServiceScopeFactory scopeFactory,
        InAppAiAssistantService aiService,
        ClubOsMcpEngine mcpEngine,
        HardwareRuntimeOptions hardwareOptions,
        BornaBackupAutoSyncHostedService bornaAutoSync,
        IMobileEventBus mobileEventBus)
    {
        _scopeFactory = scopeFactory;
        _aiService = aiService;
        _mcpEngine = mcpEngine;
        _hardwareOptions = hardwareOptions;
        _bornaAutoSync = bornaAutoSync;
        _mobileEventBus = mobileEventBus;
        _mockModeOverride = !hardwareOptions.AllowNonLoopbackTargets;
    }

    public async Task HandleSseAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var res = ctx.Response;
        res.StatusCode = 200;
        res.ContentType = "text/event-stream; charset=utf-8";
        res.Headers["Cache-Control"] = "no-cache";
        res.Headers["Connection"] = "keep-alive";
        res.SendChunked = true;

        var id = Guid.NewGuid();
        var client = new SseClient(res, new SemaphoreSlim(1, 1));
        _sseClients[id] = client;
        try
        {
            await WriteSseAsync(client, ": connected\n\n"u8.ToArray(), ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested && _sseClients.ContainsKey(id))
            {
                await Task.Delay(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
                await WriteSseAsync(client, ": keepalive\n\n"u8.ToArray(), ct).ConfigureAwait(false);
            }
        }
        catch
        {
            // Client disconnected
        }
        finally
        {
            _sseClients.TryRemove(id, out _);
            try { res.Close(); } catch { }
        }
    }

    /// <summary>جریان پاسخ HttpListener هم‌زمان‌پذیر نیست؛ keepalive و دو اسکن پشت‌سرهم نباید در هم نوشته شوند.</summary>
    private static async Task WriteSseAsync(SseClient client, byte[] frame, CancellationToken ct)
    {
        await client.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await client.Response.OutputStream.WriteAsync(frame, ct).ConfigureAwait(false);
            await client.Response.OutputStream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            client.Gate.Release();
        }
    }

    public void PublishCheckInEvent(
        bool ok,
        int? memberId,
        int? lockerNumber,
        string? why = null,
        string source = "ui",
        string actionType = "checkin",
        string? headline = null,
        string? memberName = null,
        string? phone = null,
        int? remainingSessions = null,
        int? totalSessions = null,
        long? debtToman = null,
        bool isGrace = false)
    {
        var payload = JsonSerializer.Serialize(new
        {
            ok,
            m = memberId ?? 0,
            l = lockerNumber,
            why,
            source,
            actionType,
            headline,
            memberName,
            phone,
            remaining = remainingSessions,
            total = totalSessions,
            debt = debtToman,
            grace = isGrace,
            ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        }, JsonOpts);
        var frame = Encoding.UTF8.GetBytes($"event: checkin\ndata: {payload}\n\n");
        foreach (var kv in _sseClients)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await WriteSseAsync(kv.Value, frame, cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    _sseClients.TryRemove(kv.Key, out _);
                }
            });
        }

        // ارسال هم‌زمان رویداد تردد/کمد به نوتیفیکیشن ۳ ثانیه‌ای اپلیکیشن موبایل (SSE)
        try
        {
            var who = !string.IsNullOrWhiteSpace(memberName) ? memberName : (memberId is > 0 ? $"عضو #{memberId}" : "عضو");
            var (evtType, title, msg, routeHint) = actionType switch
            {
                "denied" => ("checkin_denied", $"ورود رد شد · {who}", why ?? headline ?? "اشتراک نامعتبر", "attendances"),
                "checkout" => ("locker_checkout", $"خروج ثبت شد · {who}", lockerNumber is > 0 ? $"کمد {lockerNumber} آزاد شد" : "خروج از سالن", "attendances"),
                "reopen" => ("locker_opened", $"باز شدن مجدد کمد {lockerNumber}", who, "lockers"),
                _ => ("member_checkin", $"ورود {who}", lockerNumber is > 0 ? $"کمد {lockerNumber} تحویل شد" : "ورود به سالن", lockerNumber is > 0 ? "lockers" : "attendances")
            };
            _mobileEventBus.Publish(new MobileLiveEvent(
                Id: Guid.NewGuid().ToString("N")[..12],
                Type: evtType,
                Title: title,
                Message: msg,
                RouteHint: routeHint,
                TargetId: lockerNumber ?? memberId,
                Audience: "all",
                CreatedAtUtc: DateTime.UtcNow,
                AutoDismissMs: 3000));
        }
        catch { }
    }

    public async Task<(int StatusCode, string Json)?> TryHandleAsync(
        string method,
        string path,
        string? queryString,
        string body,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
        var subs = scope.ServiceProvider.GetRequiredService<ISubscriptionUpgradeService>();
        var finance = scope.ServiceProvider.GetRequiredService<IFinanceSplitService>();
        var bridge = scope.ServiceProvider.GetRequiredService<IHardwareBridgeAndBiometricsService>();
        var backup = scope.ServiceProvider.GetRequiredService<IBackupService>();
        var brand = scope.ServiceProvider.GetRequiredService<IBrandSettingsService>();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ClubOsDbContext>>();
        var obj = ParseObj(body);

        // 1. GET /api/ui/snapshot
        if (method == "GET" && path.Equals("/api/ui/snapshot", StringComparison.OrdinalIgnoreCase))
        {
            // شماره نسخه «قبل» از خواندن داده گرفته می‌شود تا تغییر هم‌زمان از دست نرود.
            var rev = BuildUiRevision();
            if ((queryString ?? string.Empty).Contains($"rev={rev}", StringComparison.Ordinal))
                return Ok(new { same = true, rev });
            return Ok(await BuildSnapshotAsync(reception, subs, bridge, backup, brand, dbFactory, rev, ct).ConfigureAwait(false));
        }

        // 1b. POST /api/ui/client-error — log WebView2 / UI errors locally
        if (method == "POST" && path.Equals("/api/ui/client-error", StringComparison.OrdinalIgnoreCase))
        {
            var part = Truncate(GetStr(obj, "part", "unknown"), 64);
            var route = Truncate(GetStr(obj, "route", ""), 128);
            var msg = Truncate(GetStr(obj, "message", ""), 512);
            var stack = Truncate(GetStr(obj, "stack", ""), 1500);
            try
            {
                var logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
                Directory.CreateDirectory(logsDir);
                var logFile = Path.Combine(logsDir, $"ui-{DateTime.UtcNow:yyyy-MM-dd}.log");
                var entry = $"[{DateTime.UtcNow:O}] part={part} route={route} msg={msg}{Environment.NewLine}{stack}{Environment.NewLine}---{Environment.NewLine}";
                await File.AppendAllTextAsync(logFile, entry, Encoding.UTF8, ct).ConfigureAwait(false);
            }
            catch { /* never throw while logging client error */ }
            return Ok(new { ok = true });
        }

        // 1c. Borna backup auto-sync (D:\BackUp -> isolated BORNA_TEST / ClubOS_Dev)
        if (method == "GET" && path.Equals("/api/borna/autosync/status", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(_bornaAutoSync.GetStatus());
        }

        if (method == "POST" && path.Equals("/api/borna/autosync/run", StringComparison.OrdinalIgnoreCase))
        {
            var res = await _bornaAutoSync.RunNowAsync(force: true, ct).ConfigureAwait(false);
            return Ok(res);
        }

        if (method == "PUT" && path.Equals("/api/borna/autosync/config", StringComparison.OrdinalIgnoreCase))
        {
            bool? en = obj is not null && obj.ContainsKey("enabled") ? GetBool(obj, "enabled", true) : null;
            string? dir = obj is not null && obj.ContainsKey("dir") ? GetStr(obj, "dir", "") : null;
            int? sec = obj is not null && obj.ContainsKey("intervalSec") ? (int)GetLong(obj, "intervalSec", 30) : null;
            var status = _bornaAutoSync.Configure(en, string.IsNullOrWhiteSpace(dir) ? null : dir, sec);
            return Ok(new { ok = true, message = "تنظیمات همگام‌سازی خودکار برنا ذخیره شد.", status });
        }

        // 2. POST /api/lockers/{no}/disable | enable
        if (method == "POST" && path.StartsWith("/api/lockers/", StringComparison.OrdinalIgnoreCase))
        {
            var segs = path["/api/lockers/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length == 2 && int.TryParse(segs[0], out var lockerNo))
            {
                var act = segs[1].ToLowerInvariant();
                if (act == "disable")
                {
                    var note = GetStr(obj, "note", "").Trim();
                    await reception.SetLockerEnabledAsync(lockerNo, false, ct).ConfigureAwait(false);
                    _lockerNotes[lockerNo] = note;
                    try
                    {
                        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNo, ct).ConfigureAwait(false);
                        if (locker is not null)
                        {
                            locker.Notes = string.IsNullOrWhiteSpace(note) ? null : note;
                            await db.SaveChangesAsync(ct).ConfigureAwait(false);
                        }
                    }
                    catch { }
                    AppendHwLog("warn", $"کمد {lockerNo}", string.IsNullOrWhiteSpace(note) ? "غیرفعال شد" : $"غیرفعال شد: {note}");
                    return Ok(new { ok = true, no = lockerNo, off = true, note });
                }
                if (act == "enable")
                {
                    await reception.SetLockerEnabledAsync(lockerNo, true, ct).ConfigureAwait(false);
                    _lockerNotes.TryRemove(lockerNo, out _);
                    try
                    {
                        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                        var locker = await db.Lockers.FirstOrDefaultAsync(l => l.LockerNumber == lockerNo, ct).ConfigureAwait(false);
                        if (locker is not null && locker.Notes is not null)
                        {
                            locker.Notes = null;
                            await db.SaveChangesAsync(ct).ConfigureAwait(false);
                        }
                    }
                    catch { }
                    AppendHwLog("ok", $"کمد {lockerNo}", "دوباره فعال شد");
                    return Ok(new { ok = true, no = lockerNo, off = false });
                }
            }
            return null; // Let ClubOsWebApiRouter handle open/checkout/checkin/toggle
        }

        // 3. Visits: POST /api/visits, POST /api/visits/{v}/checkout, POST /api/visits/checkout-many, POST /api/visits/denied
        if (method == "POST" && path.Equals("/api/visits", StringComparison.OrdinalIgnoreCase))
        {
            var memberId = (int)GetLong(obj, "m", GetLong(obj, "memberId", 0));
            var lockerNo = (int)GetLong(obj, "l", GetLong(obj, "lockerNumber", 0));
            if (memberId <= 0) return Bad("شناسه عضو ارسال نشده است.");

            // بررسی فریز فعال اشتراک و بازگشت خودکار اشتراک‌هایی که دوره فریزشان تمام شده است
            await using (var fdb = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false))
            {
                var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var activeFreeze = await GetActiveFreezeForMemberAsync(fdb, memberId, nowMs, ct).ConfigureAwait(false);
                if (activeFreeze is not null)
                {
                    var untilDate = DateTimeOffset.FromUnixTimeMilliseconds(activeFreeze.UntilMs).ToLocalTime().Date;
                    return Conflict($"اشتراک این عضو تا {PersianDateHelper.ToPersianDate(untilDate)} در حالت فریز (مرخصی) است.");
                }
                var frozenSubs = await fdb.MemberSubscriptions
                    .Where(s => s.MemberId == memberId && s.Status == SubscriptionStatus.Frozen)
                    .ToListAsync(ct).ConfigureAwait(false);
                if (frozenSubs.Count > 0)
                {
                    var today = PersianDateHelper.TehranToday;
                    foreach (var fs in frozenSubs)
                    {
                        fs.Status = fs.RemainingSessions <= 0 ? SubscriptionStatus.Completed
                            : fs.EndDate.Date < today ? SubscriptionStatus.Expired
                            : SubscriptionStatus.Active;
                    }
                    await fdb.SaveChangesAsync(ct).ConfigureAwait(false);
                }
            }

            if (lockerNo <= 0)
            {
                var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
                var preferred = tiles.FirstOrDefault(t => t.ReservedForMemberId == memberId && t.IsEnabled && t.State == LockerState.Reserved)
                    ?? tiles.FirstOrDefault(t => t.IsEnabled && t.State == LockerState.Available);
                if (preferred is null) return Conflict("کمد آزادی برای تحویل وجود ندارد.");
                lockerNo = preferred.LockerNumber;
            }

            var rec = await reception.CheckInMemberToLockerAsync(lockerNo, memberId, ct).ConfigureAwait(false);
            AppendHwLog("ok", "پذیرش", $"ورود عضو #{memberId} روی کمد {lockerNo} ثبت شد");
            // ثبت ورود به‌تنهایی قفل را باز نمی‌کند؛ فرمان واقعی همین‌جا فرستاده و نتیجه‌اش صادقانه برگردانده می‌شود.
            var open = await reception.OpenLockerByNumberAsync(lockerNo, ct).ConfigureAwait(false);
            var isOpen = open.Succeeded || open.WasDebounced; // ضدتکرار یعنی فرمان همین کمد لحظاتی پیش رفته است
            if (!isOpen) AppendHwLog("err", $"کمد {lockerNo}", open.ErrorMessage ?? "باز نشد");
            PublishCheckInEvent(true, memberId, lockerNo, source: "ui");
            return (201, JsonSerializer.Serialize(new { ok = true, id = rec.Id, m = memberId, l = lockerNo, ts = ToUnixMs(rec.EnteredAtUtc), opened = isOpen, openMessage = isOpen ? null : open.ErrorMessage }, JsonOpts));
        }

        if (method == "POST" && path.Equals("/api/visits/denied", StringComparison.OrdinalIgnoreCase))
        {
            var memberId = (int)GetLong(obj, "m", 0);
            var why = GetStr(obj, "why", "ورود رد شد");
            var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            EnqueueBounded(_deniedVisits, new { m = memberId, ts, why }, 100);
            AppendHwLog("warn", "ترمینال ورودی", $"ورود عضو #{memberId} رد شد: {why}");
            PublishCheckInEvent(false, memberId, null, why, source: "ui", actionType: "denied");
            return Ok(new { ok = true, m = memberId, ts, why });
        }

        if (method == "POST" && path.Equals("/api/visits/checkout-many", StringComparison.OrdinalIgnoreCase))
        {
            var visitIds = ReadIntArray(obj, "list");
            var lockerNos = ReadIntArray(obj, "lockerNumbers");
            var released = 0;

            await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var active = await db.LockerAssignments
                .Include(a => a.Locker)
                .Where(a => a.IsActive && a.Locker != null)
                .ToListAsync(ct).ConfigureAwait(false);

            var nowUtc = DateTime.UtcNow;
            var attendanceIds = new List<long>();
            foreach (var a in active)
            {
                if ((visitIds.Count > 0 && visitIds.Contains((int)a.Id)) ||
                    (lockerNos.Count > 0 && lockerNos.Contains(a.Locker!.LockerNumber)))
                {
                    a.IsActive = false;
                    a.ReleasedAtUtc = nowUtc;
                    a.ReleaseReason = "BulkCheckOut";
                    if (a.AttendanceId.HasValue) attendanceIds.Add(a.AttendanceId.Value);
                    released++;
                }
            }
            if (released > 0)
            {
                // خروج تردد هم باید بسته شود، وگرنه ExitedAtUtc برای همیشه خالی و گزارش مدت حضور غلط می‌ماند.
                var openAttendances = await db.AttendanceRecords
                    .Where(x => attendanceIds.Contains(x.Id) && x.ExitedAtUtc == null)
                    .ToListAsync(ct).ConfigureAwait(false);
                foreach (var attendance in openAttendances) attendance.ExitedAtUtc = nowUtc;
                db.AuditLogs.Add(new AuditLog { Category = "Locker", Action = "BulkCheckOut", Details = $"خروج گروهی و آزادسازی {released} کمد از پذیرش" });
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            AppendHwLog("ok", "پذیرش", $"{released} کمد یکجا آزاد شد");
            return Ok(new { ok = true, releasedCount = released });
        }

        if (method == "POST" && path.StartsWith("/api/visits/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith("/checkout", StringComparison.OrdinalIgnoreCase))
        {
            var mid = path["/api/visits/".Length..^"/checkout".Length].Trim('/');
            if (!long.TryParse(mid, out var visitId)) return Bad("شناسه تردد نامعتبر است.");

            await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var assignment = await db.LockerAssignments
                .Include(a => a.Locker)
                .FirstOrDefaultAsync(a => a.Id == visitId && a.IsActive, ct).ConfigureAwait(false);
            if (assignment?.Locker is not null)
            {
                var okOut = await reception.CheckOutLockerAsync(assignment.Locker.LockerNumber, ct).ConfigureAwait(false);
                return Ok(new { ok = okOut, visitId, lockerNumber = assignment.Locker.LockerNumber });
            }
            return Ok(new { ok = true, visitId });
        }

        // 4. Member creation (alpha-locker-wall sends { d: { ... } })
        if (method == "POST" && path.Equals("/api/members", StringComparison.OrdinalIgnoreCase))
        {
            if (obj?["d"] is not JsonObject dObj)
                return null; // Fall through to ClubOsWebApiRouter for legacy React UI

            var first = GetStr(dObj, "first", "").Trim();
            var last = GetStr(dObj, "last", "-").Trim();
            if (string.IsNullOrWhiteSpace(first)) return Bad("نام عضو ارسال نشده است.");
            var phone = GetStr(dObj, "phone", "").Trim();
            var nid = GetStr(dObj, "nid", "").Trim();
            var gender = GetStr(dObj, "g", "m") == "f" ? Gender.Female : Gender.Male;
            var hasInsurance = GetBool(dObj, "ins", false);
            var tariffStr = GetStr(dObj, "tariff", "");
            var methodStr = GetStr(dObj, "method", "pos");
            var restStr = GetStr(dObj, "rest", "debt");
            var paidTomanObj = dObj.TryGetPropertyValue("paid", out var pNode) && pNode is not null && pNode.GetValueKind() != JsonValueKind.Null
                ? GetLong(dObj, "paid", -1)
                : -1;

            var fps = new List<FingerprintEnrollmentInput>();
            if (dObj.TryGetPropertyValue("fingers", out var fn) && fn is JsonArray fArr)
            {
                for (var i = 0; i < Math.Min(3, fArr.Count); i++)
                {
                    if (fArr[i] is not null && bool.TryParse(fArr[i]!.ToString(), out var on) && on &&
                        _capturedFingers.TryRemove((0, i), out var terminalId))
                    {
                        fps.Add(new FingerprintEnrollmentInput(i + 1, FingerLabels[i], terminalId, null));
                    }
                }
            }

            var created = await reception.CreateMemberAsync(new CreateMemberRequest(
                first,
                string.IsNullOrWhiteSpace(last) ? "-" : last,
                string.IsNullOrWhiteSpace(phone) ? null : phone,
                string.IsNullOrWhiteSpace(nid) ? null : nid,
                null,
                gender,
                null,
                fps,
                hasInsurance,
                hasInsurance ? PersianDateHelper.TehranToday : null), ct).ConfigureAwait(false);

            var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
            var chosenPlan = (int.TryParse(tariffStr, out var tid) ? plans.FirstOrDefault(p => p.Id == tid) : null)
                ?? plans.FirstOrDefault();
            if (chosenPlan is not null)
            {
                var extraFeeIrr = hasInsurance ? _alphaSettings.InsuranceToman * 10 : 0L;
                var grossTotalIrr = chosenPlan.PriceIrr + extraFeeIrr;
                var pm = MapPaymentMethod(methodStr);
                long paidIrr;
                long discIrr;
                if (methodStr.Equals("deal", StringComparison.OrdinalIgnoreCase))
                {
                    // «توافقی» یعنی بدهی صفر و ثبت جدا از صندوق (Method=Contract)؛ صفر گذاشتن، کل شهریه را بدهی می‌کرد.
                    paidIrr = grossTotalIrr;
                    discIrr = 0;
                }
                else
                {
                    paidIrr = paidTomanObj >= 0 ? Math.Min(paidTomanObj * 10, grossTotalIrr) : grossTotalIrr;
                    var rem = Math.Max(0, grossTotalIrr - paidIrr);
                    discIrr = restStr.Equals("disc", StringComparison.OrdinalIgnoreCase) ? rem : 0;
                }

                await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
                    created.Id,
                    chosenPlan.Id,
                    paidIrr,
                    discIrr,
                    pm,
                    extraFeeIrr,
                    hasInsurance ? "بیمه ورزشی ۱ ساله" : null,
                    BuildFormKey(dObj),
                    SessionsOverride: (int)GetLong(dObj, "sessions", 0),
                    ExtraDays: (int)GetLong(dObj, "extra", 0)), ct).ConfigureAwait(false);
            }

            return (201, JsonSerializer.Serialize(new { ok = true, id = created.Id, pay = 1, message = $"عضو {created.FullName} ثبت شد." }, JsonOpts));
        }

        // 4b. Member extensions: renew ({ d: ... }), settle, insurance, vip-locker, fingers/{slot}
        if (method == "POST" && path.StartsWith("/api/members/", StringComparison.OrdinalIgnoreCase))
        {
            var segs = path["/api/members/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length >= 2 && int.TryParse(segs[0], out var memberId))
            {
                var action = segs[1].ToLowerInvariant();
                if (action == "renew" && obj?["d"] is JsonObject rdObj)
                {
                    var hasInsurance = GetBool(rdObj, "ins", false);
                    var tariffStr = GetStr(rdObj, "tariff", "");
                    var methodStr = GetStr(rdObj, "method", "pos");
                    var restStr = GetStr(rdObj, "rest", "debt");
                    var paidTomanObj = rdObj.TryGetPropertyValue("paid", out var pNode) && pNode is not null && pNode.GetValueKind() != JsonValueKind.Null
                        ? GetLong(rdObj, "paid", -1)
                        : -1;

                    var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
                    var chosenPlan = (int.TryParse(tariffStr, out var tid) ? plans.FirstOrDefault(p => p.Id == tid) : null)
                        ?? plans.FirstOrDefault();
                    if (chosenPlan is null) return Bad("تعرفه‌ای یافت نشد.");

                    var extraFeeIrr = hasInsurance ? _alphaSettings.InsuranceToman * 10 : 0L;
                    var grossTotalIrr = chosenPlan.PriceIrr + extraFeeIrr;
                    var pm = MapPaymentMethod(methodStr);
                    long paidIrr;
                    long discIrr;
                    if (methodStr.Equals("deal", StringComparison.OrdinalIgnoreCase))
                    {
                        // «توافقی» یعنی بدهی صفر و ثبت جدا از صندوق (Method=Contract)؛ صفر گذاشتن، کل شهریه را بدهی می‌کرد.
                        paidIrr = grossTotalIrr;
                        discIrr = 0;
                    }
                    else
                    {
                        paidIrr = paidTomanObj >= 0 ? Math.Min(paidTomanObj * 10, grossTotalIrr) : grossTotalIrr;
                        var rem = Math.Max(0, grossTotalIrr - paidIrr);
                        discIrr = restStr.Equals("disc", StringComparison.OrdinalIgnoreCase) ? rem : 0;
                    }

                    await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
                        memberId,
                        chosenPlan.Id,
                        paidIrr,
                        discIrr,
                        pm,
                        extraFeeIrr,
                        hasInsurance ? "بیمه ورزشی ۱ ساله" : null,
                        BuildFormKey(rdObj),
                        SessionsOverride: (int)GetLong(rdObj, "sessions", 0),
                        ExtraDays: (int)GetLong(rdObj, "extra", 0)), ct).ConfigureAwait(false);

                    if (hasInsurance)
                    {
                        await reception.UpdateMemberInsuranceAsync(memberId, true, PersianDateHelper.TehranToday, ct).ConfigureAwait(false);
                    }

                    return Ok(new { ok = true, pay = 1, message = "تمدید اشتراک ثبت شد." });
                }

                if (action == "settle")
                {
                    var file = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false);
                    if (file is null || file.TotalDebtIrr <= 0)
                        return Ok(new { ok = false, message = "این عضو بدهی باز ندارد." });
                    var pm = MapPaymentMethod(GetStr(obj, "method", "pos"));
                    var amountToman = GetLong(obj, "amount", 0);
                    var amountIrr = amountToman > 0 ? amountToman * 10 : file.TotalDebtIrr;
                    var res = await reception.SettleMemberDebtAsync(new SettleDebtRequest(memberId, amountIrr, pm, "تسویه از alpha-locker-wall"), ct).ConfigureAwait(false);
                    return Ok(new { ok = res.Succeeded, remainingDebtToman = res.RemainingDebtIrr / 10, message = res.Message });
                }

                if (action == "insurance")
                {
                    var on = GetBool(obj, "on", true);
                    var okIns = await reception.UpdateMemberInsuranceAsync(memberId, on, on ? PersianDateHelper.TehranToday : null, ct).ConfigureAwait(false);
                    return Ok(new { ok = okIns, memberId, on });
                }

                if (action == "vip-locker")
                {
                    var lockerNo = (int)GetLong(obj, "no", 0);
                    if (lockerNo <= 0)
                    {
                        var cleared = await reception.ClearReservedLockerAsync(memberId, ct).ConfigureAwait(false);
                        return Ok(new { ok = cleared, memberId, vip = (int?)null });
                    }
                    var assigned = await reception.AssignReservedLockerAsync(memberId, lockerNo, ct).ConfigureAwait(false);
                    return Ok(new { ok = assigned, memberId, vip = lockerNo });
                }

                if (action == "grace")
                {
                    var defaultDays = Math.Clamp(_alphaSettings.DefaultGraceDays, 1, 14);
                    var days = (int)Math.Clamp(GetLong(obj, "days", defaultDays), 1, 14);
                    var reason = GetStr(obj, "reason", "").Trim();
                    if (string.IsNullOrWhiteSpace(reason))
                        reason = $"مهلت اضطراری {days} روزه از پذیرش";

                    await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var latestSub = await db.MemberSubscriptions
                        .AsNoTracking()
                        .Where(s => s.MemberId == memberId)
                        .OrderByDescending(s => s.Id)
                        .ThenByDescending(s => s.EndDate)
                        .Select(s => new { s.TotalSessions, s.UsedSessions })
                        .FirstOrDefaultAsync(ct).ConfigureAwait(false);

                    var sessionsAdded = latestSub is null || (latestSub.TotalSessions - latestSub.UsedSessions) <= 0
                        ? Math.Max(1, (int)GetLong(obj, "sessionsAdded", days))
                        : (int)GetLong(obj, "sessionsAdded", 0);

                    var gr = await reception.GrantGraceExtensionAsync(
                        new GrantGraceExtensionRequest(memberId, days, sessionsAdded, reason, "Reception"),
                        ct).ConfigureAwait(false);

                    return Ok(new
                    {
                        ok = true,
                        days,
                        sessionsAdded,
                        newEndMs = ToTehranEndOfDayUnixMs(gr.NewEndDate),
                        message = $"{days} روز مهلت اضطراری تا {PersianDateHelper.ToPersianDate(gr.NewEndDate)} ثبت شد."
                    });
                }

                if (action == "freeze")
                {
                    var maxDays = Math.Clamp(_alphaSettings.MaxFreezeDays, 1, 90);
                    var minDays = Math.Clamp(_alphaSettings.MinFreezeDays, 1, maxDays);
                    var requestedDays = (int)GetLong(obj, "days", Math.Clamp(7, minDays, maxDays));
                    var days = Math.Clamp(requestedDays, minDays, maxDays);
                    var reason = Truncate(GetStr(obj, "reason", "مرخصی").Trim(), 120);
                    if (string.IsNullOrWhiteSpace(reason)) reason = "مرخصی";

                    await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == memberId, ct).ConfigureAwait(false);
                    if (member is null) return Bad("عضو یافت نشد.");
                    if (member.Status == MemberStatus.Archived) return Conflict("اشتراک لغو شده قابل فریز نیست.");

                    var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var existingFreeze = await GetActiveFreezeForMemberAsync(db, memberId, nowMs, ct).ConfigureAwait(false);
                    if (existingFreeze is not null)
                        return Conflict("این اشتراک هم‌اکنون در حالت فریز است.");

                    var sub = await db.MemberSubscriptions
                        .Where(s => s.MemberId == memberId && s.Status != SubscriptionStatus.Cancelled && s.Status != SubscriptionStatus.Refunded)
                        .OrderByDescending(s => s.Id)
                        .ThenByDescending(s => s.EndDate)
                        .FirstOrDefaultAsync(ct).ConfigureAwait(false);
                    if (sub is null) return Conflict("اشتراک فعالی برای فریز کردن وجود ندارد.");

                    var today = PersianDateHelper.TehranToday;
                    var baseEnd = sub.EndDate.Date > today ? sub.EndDate.Date : today;
                    sub.EndDate = baseEnd.AddDays(days);
                    sub.AdditionalDays += days;
                    sub.Status = SubscriptionStatus.Frozen;

                    var untilMs = nowMs + days * 86_400_000L;
                    var entry = new FreezeLogEntry(memberId, sub.Id, nowMs, untilMs, days, reason, true);
                    db.AuditLogs.Add(new AuditLog
                    {
                        Category = "Freeze",
                        Action = "MemberFrozen",
                        Actor = "Reception",
                        Details = JsonSerializer.Serialize(entry, JsonOpts)
                    });
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    UiRevisionInterceptor.Bump();

                    return Ok(new
                    {
                        ok = true,
                        memberId,
                        days,
                        reason,
                        freeze = new { from = nowMs, until = untilMs, days, reason },
                        newEndMs = ToTehranEndOfDayUnixMs(sub.EndDate),
                        message = $"اشتراک {member.FullName} به مدت {days} روز فریز و انقضا تا {PersianDateHelper.ToPersianDate(sub.EndDate)} تمدید شد."
                    });
                }

                if (action == "unfreeze")
                {
                    await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == memberId, ct).ConfigureAwait(false);
                    if (member is null) return Bad("عضو یافت نشد.");

                    var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var activeFreeze = await GetActiveFreezeForMemberAsync(db, memberId, nowMs, ct).ConfigureAwait(false);
                    if (activeFreeze is null)
                        return Conflict("این اشتراک در حالت فریز نیست.");

                    var remDays = Math.Max(0, (int)Math.Floor((activeFreeze.UntilMs - nowMs) / 86_400_000.0));
                    var usedDays = Math.Max(0, activeFreeze.Days - remDays);
                    var today = PersianDateHelper.TehranToday;

                    var sub = await db.MemberSubscriptions
                        .FirstOrDefaultAsync(s => s.Id == activeFreeze.SubscriptionId, ct).ConfigureAwait(false)
                        ?? await db.MemberSubscriptions
                            .Where(s => s.MemberId == memberId && s.Status == SubscriptionStatus.Frozen)
                            .OrderByDescending(s => s.Id)
                            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

                    if (sub is not null)
                    {
                        if (remDays > 0)
                        {
                            var reduced = sub.EndDate.Date.AddDays(-remDays);
                            sub.EndDate = reduced < today ? today : reduced;
                            sub.AdditionalDays = Math.Max(0, sub.AdditionalDays - remDays);
                        }
                        sub.Status = sub.RemainingSessions <= 0 ? SubscriptionStatus.Completed
                            : sub.EndDate.Date < today ? SubscriptionStatus.Expired
                            : SubscriptionStatus.Active;
                    }

                    var unfreezeEntry = activeFreeze with
                    {
                        Active = false,
                        EndedAtMs = nowMs,
                        UsedDays = usedDays
                    };
                    db.AuditLogs.Add(new AuditLog
                    {
                        Category = "Freeze",
                        Action = "MemberUnfrozen",
                        Actor = "Reception",
                        Details = JsonSerializer.Serialize(unfreezeEntry, JsonOpts)
                    });
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    UiRevisionInterceptor.Bump();

                    return Ok(new
                    {
                        ok = true,
                        memberId,
                        remDays,
                        usedDays,
                        message = remDays > 0
                            ? $"فریز اشتراک {member.FullName} لغو شد ({remDays} روز استفاده‌نشده کسر شد)."
                            : $"فریز اشتراک {member.FullName} لغو شد."
                    });
                }

                if (action == "fingers" && segs.Length >= 3 && int.TryParse(segs[2], out var slotIdx) && slotIdx is >= 0 and <= 2)
                {
                    var on = GetBool(obj, "on", true);
                    if (on)
                    {
                        if (!_capturedFingers.TryRemove((memberId, slotIdx), out var terminalId))
                            return Conflict("انگشتی از ترمینال .101 خوانده نشده است؛ چیزی ذخیره نشد.");
                        await reception.EnrollMemberFingerprintAsync(
                            memberId, new FingerprintEnrollmentInput(slotIdx + 1, FingerLabels[slotIdx], terminalId, null), ct).ConfigureAwait(false);
                    }
                    else
                    {
                        // سرویس، FingerprintSlotId عضو را هم پاک می‌کند؛ حذف مستقیم ردیف، انگشت حذف‌شده را مجاز نگه می‌داشت.
                        await reception.RemoveMemberFingerprintAsync(memberId, slotIdx + 1, ct).ConfigureAwait(false);
                    }
                    return Ok(new { ok = true, memberId, slot = slotIdx, on });
                }
            }
            return null; // Fall through to ClubOsWebApiRouter (grace, renew, settle-debt, reserve-locker)
        }

        if (method == "POST" && path.Equals("/api/fingerprint/touch", StringComparison.OrdinalIgnoreCase))
        {
            var slot = (int)GetLong(obj, "slot", 0);
            var step = (int)GetLong(obj, "step", 1);
            var fingerKey = ((int)GetLong(obj, "m", 0), slot);
            if (!_hardwareOptions.AllowNonLoopbackTargets)
                return Conflict("حالت ایزوله فعال است؛ ترمینال .101 در دسترس نیست و اثر انگشتی ثبت نشد.");
            if (step <= 1)
            {
                _capturedFingers.TryRemove(fingerKey, out _);
                var coordinator = scope.ServiceProvider.GetRequiredService<TerminalScanCoordinator>();
                var scan = await coordinator.CaptureNextEnrollmentScanAsync(10, ct).ConfigureAwait(false);
                if (scan?.FingerprintSlotId is not > 0)
                    return Conflict("در ۱۰ ثانیه اثر انگشتی از ترمینال .101 نرسید.");
                _capturedFingers[fingerKey] = scan.FingerprintSlotId.Value;
            }
            return _capturedFingers.ContainsKey(fingerKey)
                ? Ok(new { ok = true, slot, step })
                : Conflict("اثر انگشت خوانده نشد؛ دوباره شروع کنید.");
        }

        // 5. Finance: /api/payments/split, /api/refunds, /api/cash/close
        if (method == "POST" && path.Equals("/api/payments/split", StringComparison.OrdinalIgnoreCase))
        {
            var memberId = (int)GetLong(obj, "m", 0);
            // قرارداد UI (mixCalc): pos، disc و tax «درصد» هستند، نه تومان. محاسبه به ریال، عین FinanceSplitService.
            var baseIrr = Math.Max(0, GetLong(obj, "base", 0)) * 10;
            if (memberId <= 0 || baseIrr <= 0) return Bad("عضو و مبلغ پایه را مشخص کنید.");
            var posPercent = Math.Clamp(GetLong(obj, "pos", 100), 0, 100);
            var discPercent = Math.Clamp(GetLong(obj, "disc", 0), 0, 100);
            var taxPercent = (decimal)Math.Clamp(GetLong(obj, "tax", 0), 0, 30);
            var discIrr = (long)Math.Round(baseIrr * discPercent / 100m, MidpointRounding.AwayFromZero);
            var taxIrr = (long)Math.Round((baseIrr - discIrr) * taxPercent / 100m, MidpointRounding.AwayFromZero);
            var finalIrr = baseIrr - discIrr + taxIrr;
            var posIrr = Math.Min((long)Math.Round(finalIrr * posPercent / 100m / 10_000m, MidpointRounding.AwayFromZero) * 10_000, finalIrr);
            var cashIrr = finalIrr - posIrr;

            var splits = new List<PaymentSplitInput>();
            if (posIrr > 0) splits.Add(new PaymentSplitInput(PaymentMethod.CardPos, posIrr));
            if (cashIrr > 0) splits.Add(new PaymentSplitInput(PaymentMethod.Cash, cashIrr));

            int? debtSubscriptionId;
            await using (var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false))
            {
                debtSubscriptionId = await db.MemberSubscriptions.AsNoTracking()
                    .Where(s => s.MemberId == memberId && s.TotalAmountIrr - s.DiscountIrr - s.PaidAmountIrr > 0)
                    .OrderBy(s => s.StartDate).ThenBy(s => s.Id)
                    .Select(s => (int?)s.Id)
                    .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            }

            var key = GetStr(obj, "idempotencyKey", $"aw-split-{memberId}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            var res = await finance.RecordSplitPaymentAsync(new RecordSplitPaymentRequest(
                key, memberId, debtSubscriptionId, null, null,
                baseIrr, 0, 0, 0, 0m, discIrr, taxPercent, 0, splits, "پرداخت ترکیبی"), ct).ConfigureAwait(false);
            return Ok(new { ok = res.Succeeded, ledgerEntryId = res.LedgerEntryId, netTotalToman = res.NetTotalIrr / 10, message = res.Message });
        }

        if (method == "POST" && path.Equals("/api/refunds", StringComparison.OrdinalIgnoreCase))
        {
            // UI شناسه را به شکل «S-123» می‌فرستد.
            var subId = int.TryParse(GetStr(obj, "sub", "").Trim().TrimStart('S', 's', '-'), out var parsedSub) ? parsedSub : 0;
            if (subId <= 0) return Bad("شناسه اشتراک نامعتبر است.");
            var amountToman = GetLong(obj, "amount", 0);
            var why = GetStr(obj, "why", "درخواست عضو");
            var refundNote = GetStr(obj, "note", "").Trim();
            if (refundNote.Length > 0) why = $"{why} — {Truncate(refundNote, 120)}";
            var key = GetStr(obj, "idempotencyKey", $"aw-ref-{subId}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            var res = await finance.RefundSubscriptionAsync(new RefundSubscriptionRequest(
                key, subId, amountToman * 10, PaymentMethod.CardPos, why, true, "Reception"), ct).ConfigureAwait(false);
            return Ok(new { ok = res.Succeeded, refundId = res.RefundRecordId, message = res.Message });
        }

        if (method == "POST" && path.Equals("/api/cash/close", StringComparison.OrdinalIgnoreCase))
        {
            var countedToman = GetLong(obj, "counted", 0);
            // منبع: PaymentTransactions که همه مسیرها در آن می‌نویسند.
            var dayStartUtc = PersianDateHelper.TehranTodayStartUtc;
            await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var rows = await db.PaymentTransactions.AsNoTracking()
                .Where(p => p.PaidAtUtc >= dayStartUtc && p.Category != PaymentCategory.Expense && p.Method != PaymentMethod.Contract)
                .Select(p => new { p.AmountIrr, p.Method, IsRefund = p.Category == PaymentCategory.Refund })
                .ToListAsync(ct).ConfigureAwait(false);
            var cashToman = rows.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.AmountIrr) / 10;
            var receivedToman = rows.Where(p => !p.IsRefund).Sum(p => p.AmountIrr) / 10;
            var refundsToman = Math.Abs(rows.Where(p => p.IsRefund).Sum(p => p.AmountIrr)) / 10;
            var item = new
            {
                day = ToUnixMs(dayStartUtc),
                ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                received = receivedToman,
                refunds = refundsToman,
                cash = cashToman,
                counted = countedToman,
                diff = countedToman - cashToman
            };
            db.AuditLogs.Add(new AuditLog { Category = "Finance", Action = "CashClosed", Details = JsonSerializer.Serialize(item) });
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Ok(new { ok = true, closing = item, message = "صندوق امروز بسته شد." });
        }

        // 6. Hardware: scan, mock, boards/{b}/state, boards/{b}/relay-test, bridge/jobs, bridge/lcd
        if (method == "POST" && path.Equals("/api/hardware/gate-open", StringComparison.OrdinalIgnoreCase))
        {
            if (!_hardwareOptions.AllowNonLoopbackTargets)
            {
                AppendHwLog("warn", "گیت ورودی", "شبیه‌سازی شد؛ فرمانی به گیت نرفت (حالت ایزوله)");
                return Ok(new { ok = true, simulated = true, message = "حالت ایزوله: باز شدن گیت فقط شبیه‌سازی شد." });
            }
            // هیچ رله‌ای پشت این دکمه نیست؛ تا اتصال رله USB، پیام صادقانه نمایش داده می‌شود.
            AppendHwLog("err", "گیت ورودی", "مسیر سخت‌افزاری گیت تعریف نشده؛ فرمانی ارسال نشد");
            return Ok(new { ok = false, simulated = false, message = "گیت از برنامه باز نشد؛ مسیر رله هنوز تعریف نشده است. دستی باز کنید." });
        }

        if (method == "POST" && path.Equals("/api/hardware/scan", StringComparison.OrdinalIgnoreCase))
        {
            var devices = await BuildDetectedDevicesAsync(bridge, ct).ConfigureAwait(false);
            AppendHwLog("ok", "تشخیص خودکار", $"{devices.Count} دستگاه شناسایی شد");
            return Ok(new { ok = true, mock = _mockModeOverride, count = devices.Count, devices });
        }

        if (method == "POST" && path.Equals("/api/hardware/mock", StringComparison.OrdinalIgnoreCase))
        {
            _mockModeOverride = GetBool(obj, "on", true);
            AppendHwLog("warn", "درایور", _mockModeOverride ? "حالت شبیه‌ساز روشن شد" : "حالت شبیه‌ساز خاموش شد");
            return Ok(new { ok = true, mock = _mockModeOverride });
        }

        if (method == "POST" && path.StartsWith("/api/boards/", StringComparison.OrdinalIgnoreCase))
        {
            var segs = path["/api/boards/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length == 2 && int.TryParse(segs[0], out var boardId) && boardId is >= 1 and <= 6)
            {
                if (segs[1].Equals("state", StringComparison.OrdinalIgnoreCase))
                {
                    // «وصل کردن» یعنی پروب واقعی (زیر گارد loopback)، نه سبز کردن دستی.
                    var lockerController = scope.ServiceProvider.GetRequiredService<ILockerController>();
                    await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var row = (await db.LockerBoards.ToListAsync(ct).ConfigureAwait(false))
                        .FirstOrDefault(r => r.IpAddress.EndsWith($".{200 + boardId}", StringComparison.Ordinal));
                    if (row is null) return Bad("برد در دیتابیس تعریف نشده است.");
                    if (!_hardwareOptions.AllowNonLoopbackTargets && !(IPAddress.TryParse(row.IpAddress, out var boardIp) && IPAddress.IsLoopback(boardIp)))
                        return Ok(new { ok = false, b = boardId, message = "حالت ایزوله فعال است؛ به برد واقعی بسته‌ای فرستاده نشد." });

                    var health = await lockerController.CheckBoardHealthAsync(row.IpAddress, _hardwareOptions.DefaultLockerBoardPort, ct).ConfigureAwait(false);
                    row.LastHealthCheckUtc = health.CheckedAtUtc;
                    row.PacketLossPercent = health.Reachable ? 0 : 100;
                    if (health.Reachable) row.LastPingMs = health.RoundtripMs;
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    AppendHwLog(health.Reachable ? "ok" : "err", $"برد {boardId}", health.Reachable ? $"پاسخ داد ({health.RoundtripMs}ms)" : "پاسخی نرسید");
                    return Ok(new { ok = health.Reachable, b = boardId, online = health.Reachable, message = health.Reachable ? $"برد {boardId} پاسخ داد." : $"برد {boardId} هنوز پاسخ نمی‌دهد." });
                }
                if (segs[1].Equals("relay-test", StringComparison.OrdinalIgnoreCase))
                {
                    var layout = BoardLayout[boardId - 1];
                    var port = (int)Math.Clamp(GetLong(obj, "port", 1), 1, layout.Count);
                    var targetLocker = layout.Start + (port - 1);
                    var res = await reception.OpenLockerByNumberAsync(targetLocker, ct).ConfigureAwait(false);
                    AppendHwLog(res.Succeeded ? "ok" : "warn", $"برد {boardId}", res.Succeeded ? $"تست رله پورت {port} (کمد {targetLocker}) موفق ({res.ElapsedMs}ms)" : (res.ErrorMessage ?? "مسدود توسط Loopback Guard"));
                    return Ok(new { ok = res.Succeeded, b = boardId, port, locker = targetLocker, elapsedMs = res.ElapsedMs, message = res.Succeeded ? $"تست رله پورت {port} برد {boardId} (کمد {targetLocker}) موفق بود." : res.ErrorMessage });
                }
            }
        }

        if (method == "POST" && path.Equals("/api/bridge/jobs", StringComparison.OrdinalIgnoreCase))
        {
            var op = GetStr(obj, "op", "push");
            var memberId = (int)GetLong(obj, "m", 0);
            var action = op switch
            {
                "finger" or "face" => DeviceSyncAction.Enroll,
                "del" => DeviceSyncAction.RemoveUser,
                "purge" => DeviceSyncAction.CleanOrphanUsers,
                "copy" => DeviceSyncAction.CopyUserBetweenDevices,
                _ => DeviceSyncAction.PushUser
            };
            var devices = await bridge.GetDevicesAsync(ct).ConfigureAwait(false);
            var targetDevId = devices.FirstOrDefault()?.Id ?? 1;
            var job = await bridge.EnqueueSyncJobAsync(new CreateDeviceSyncJobRequest(targetDevId, action, memberId > 0 ? memberId : null, body), ct).ConfigureAwait(false);
            return (201, JsonSerializer.Serialize(new { ok = true, id = job.Id, status = job.Status.ToString() }, JsonOpts));
        }

        if (method == "POST" && path.StartsWith("/api/bridge/jobs/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith("/retry", StringComparison.OrdinalIgnoreCase))
        {
            var idStr = path["/api/bridge/jobs/".Length..^"/retry".Length].Trim('/');
            if (long.TryParse(idStr, out var jobId))
            {
                await bridge.UpdateSyncJobStatusAsync(jobId, DeviceSyncStatus.Pending, "تلاش دوباره از پذیرش", ct).ConfigureAwait(false);
                return Ok(new { ok = true, id = jobId });
            }
            return Bad("شناسه صف نامعتبر است.");
        }

        if (method == "POST" && path.Equals("/api/bridge/lcd", StringComparison.OrdinalIgnoreCase))
        {
            var lineA = GetStr(obj, "a", "");
            var lineB = GetStr(obj, "b", "");
            var sec = (int)Math.Clamp(GetLong(obj, "sec", 8), 2, 60);
            _lastLcd = new { a = lineA, b = lineB, sec, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            var devices = await bridge.GetDevicesAsync(ct).ConfigureAwait(false);
            var lcdDev = devices.FirstOrDefault(d => d.Kind == DeviceKind.LcdDisplay) ?? devices.FirstOrDefault();
            if (lcdDev is not null)
            {
                await bridge.SendLcdRemainingSessionsAsync(new LcdDisplayCommandRequest(lcdDev.Id, lineA, 0, null, lineB), ct).ConfigureAwait(false);
            }
            AppendHwLog("ok", "ترمینال ورودی", "پیام روی نمایشگر ارسال شد");
            return Ok(new { ok = true, lcd = _lastLcd });
        }

        // 7. Settings, Packages, Slots, Backups verify, Update, AI Key/Chat, Undo
        if (method == "PUT" && path.Equals("/api/settings", StringComparison.OrdinalIgnoreCase))
        {
            var setObj = obj?["set"] as JsonObject ?? obj;
            // تعرفه‌ها، بیمه، جمعه و یادداشت قبلاً دور ریخته می‌شدند ولی UI «ذخیره شد» می‌گفت.
            await using var settingsDb = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            if (obj?["tariffs"] is JsonArray tariffRows)
            {
                var rows = tariffRows.OfType<JsonObject>().ToList();
                if (rows.Count == 0 || rows.Any(r => GetStr(r, "name", "").Trim().Length == 0 || GetLong(r, "price", -1) < 0))
                    return Bad("نام و مبلغ همه تعرفه‌ها را کامل کنید.");

                var plans = await settingsDb.MembershipPlans.Where(p => p.IsActive).ToListAsync(ct).ConfigureAwait(false);
                var kept = new HashSet<int>();
                foreach (var row in rows)
                {
                    var plan = int.TryParse(GetStr(row, "id", ""), out var planId) ? plans.FirstOrDefault(p => p.Id == planId) : null;
                    if (plan is null) settingsDb.MembershipPlans.Add(plan = new MembershipPlan());
                    else kept.Add(plan.Id);
                    plan.Title = Truncate(GetStr(row, "name", "").Trim(), 100);
                    plan.PriceIrr = GetLong(row, "price", 0) * 10;
                    plan.TotalSessions = (int)Math.Clamp(GetLong(row, "sessions", plan.TotalSessions), 1, 200);
                    plan.DurationDays = (int)Math.Clamp(GetLong(row, "days", plan.DurationDays), 1, 730);
                }
                foreach (var removed in plans.Where(p => !kept.Contains(p.Id) && !(p.WeeklyLimit > 0))) removed.IsActive = false;
                await settingsDb.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            var maxFreezeDays = (int)Math.Clamp(GetLong(setObj, "maxFreezeDays", _alphaSettings.MaxFreezeDays), 1, 90);
            var minFreezeDays = (int)Math.Clamp(GetLong(setObj, "minFreezeDays", _alphaSettings.MinFreezeDays), 1, maxFreezeDays);
            var defaultGraceDays = (int)Math.Clamp(GetLong(setObj, "defaultGraceDays", _alphaSettings.DefaultGraceDays), 1, 14);
            _alphaSettings = new AlphaWallSettings(
                Math.Clamp(GetLong(setObj, "insurance", _alphaSettings.InsuranceToman), 0, 100_000_000),
                GetBool(setObj, "friClosed", _alphaSettings.FriClosed),
                Truncate(GetStr(setObj, "note", _alphaSettings.Note), 500),
                maxFreezeDays,
                minFreezeDays,
                defaultGraceDays);
            if (settingsDb.Database.IsRelational()) // اجرای --demo-inmemory نباید قیمت بیمه واقعی را عوض کند
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AlphaSettingsPath)!);
                await File.WriteAllTextAsync(AlphaSettingsPath, JsonSerializer.Serialize(_alphaSettings), ct).ConfigureAwait(false);
            }
            UiRevisionInterceptor.Bump();

            var cur = await brand.GetBrandProfileAsync(ct).ConfigureAwait(false);
            var clubName = GetStr(setObj, "club", cur.ClubName);
            var lockSec = (int)Math.Clamp(GetLong(setObj, "lockSec", cur.DefaultLockerOpenSeconds), 2, 60);
            var lateHours = (int)Math.Clamp(GetLong(setObj, "lateHours", cur.OverdueLockerAlertHours), 1, 24);
            await brand.SaveBrandProfileAsync(new BrandProfileUpdateRequest(
                clubName, cur.Subtitle, cur.PrimaryAccentHex, cur.SecondaryAccentHex,
                cur.IsDarkModeDefault, cur.ReceiptFooterText, lockSec, lateHours,
                cur.DoubleScanCooldownSeconds, cur.LogoFilePath, cur.ActiveSkinKey), ct).ConfigureAwait(false);
            return Ok(new { ok = true });
        }

        if (method == "POST" && path.Equals("/api/packages", StringComparison.OrdinalIgnoreCase))
        {
            var title = GetStr(obj, "title", "پکیج جدید");
            var priceIrr = GetLong(obj, "price", 0) * 10;
            var weekly = (int)Math.Clamp(GetLong(obj, "weekly", 3), 1, 7);
            var created = await subs.CreateMultiSportPlanAsync(new CreateMultiSportPlanRequest(title, 30, priceIrr, weekly, 0, Array.Empty<PlanDisciplineInput>()), ct).ConfigureAwait(false);
            return (201, JsonSerializer.Serialize(new { ok = true, id = created.Id, created.Title }, JsonOpts));
        }

        if (method == "DELETE" && path.StartsWith("/api/packages/", StringComparison.OrdinalIgnoreCase))
        {
            var rawId = path["/api/packages/".Length..].Trim('/');
            if (int.TryParse(rawId, out var planId))
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                var plan = await db.MembershipPlans.FirstOrDefaultAsync(p => p.Id == planId, ct).ConfigureAwait(false);
                if (plan is not null) { plan.IsActive = false; await db.SaveChangesAsync(ct).ConfigureAwait(false); }
            }
            return Ok(new { ok = true });
        }

        if (method == "POST" && path.Equals("/api/slots", StringComparison.OrdinalIgnoreCase))
        {
            var day = (int)Math.Clamp(GetLong(obj, "day", 0), 0, 6);
            var dow = (DayOfWeek)((day + 6) % 7); // Saturday=0 in Persian UI -> DayOfWeek.Saturday=6
            var g = GetStr(obj, "g", "m") == "f" ? Gender.Female : Gender.Male;
            var created = await subs.CreateScheduleAsync(new SessionScheduleInput(
                null, "MAIN_HALL", GetStr(obj, "title", "سانس جدید"), dow,
                GetStr(obj, "start", "08:00"), GetStr(obj, "end", "10:00"), 40, g), ct).ConfigureAwait(false);
            return (201, JsonSerializer.Serialize(new { ok = true, id = created.Id }, JsonOpts));
        }

        if (method == "DELETE" && path.StartsWith("/api/slots/", StringComparison.OrdinalIgnoreCase))
        {
            var rawId = path["/api/slots/".Length..].Trim('/');
            if (int.TryParse(rawId, out var slotId))
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                var slot = await db.SessionSchedules.FirstOrDefaultAsync(s => s.Id == slotId, ct).ConfigureAwait(false);
                if (slot is not null) { slot.IsActive = false; await db.SaveChangesAsync(ct).ConfigureAwait(false); }
            }
            return Ok(new { ok = true });
        }

        if (method == "POST" && path.StartsWith("/api/backups/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith("/verify", StringComparison.OrdinalIgnoreCase))
        {
            var files = await backup.ListBackupsAsync((await backup.GetPolicyAsync(ct).ConfigureAwait(false)).PrimaryDirectory, ct).ConfigureAwait(false);
            var idText = path["/api/backups/".Length..^"/verify".Length].Trim('/');
            if (!int.TryParse(idText, out var backupId) || backupId < 1 || backupId > files.Count)
                return (404, JsonSerializer.Serialize(new { ok = false, verified = false, message = "این بکاپ پیدا نشد." }, JsonOpts));

            var file = files[backupId - 1];
            bool verified;
            try { verified = await backup.VerifyBackupAsync(file.FullPath, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { verified = false; }
            return Ok(new { ok = verified, verified, message = verified ? $"{file.FileName} سالم است." : $"{file.FileName} سالم نیست؛ همین حالا بکاپ تازه بگیرید." });
        }

        if (method == "POST" && path.Equals("/api/update", StringComparison.OrdinalIgnoreCase))
        {
            var updater = new GitHubUpdateService();
            var res = await updater.ApplyUpdateAsync(ct).ConfigureAwait(false);
            return (res.Ok ? 200 : 400, JsonSerializer.Serialize(res, JsonOpts));
        }

        if (method == "PUT" && path.Equals("/api/assistant/key", StringComparison.OrdinalIgnoreCase))
        {
            var provRaw = GetStr(obj, "provider", "GoogleGemini");
            var prov = provRaw.Contains("offline", StringComparison.OrdinalIgnoreCase)
                ? AiProviderKind.OfflineLocal
                : (provRaw.Contains("openai", StringComparison.OrdinalIgnoreCase) ||
                   provRaw.Contains("custom", StringComparison.OrdinalIgnoreCase) ||
                   provRaw.Contains("openrouter", StringComparison.OrdinalIgnoreCase) ||
                   provRaw.Contains("anthropic", StringComparison.OrdinalIgnoreCase)
                    ? AiProviderKind.OpenAiCompatible
                    : AiProviderKind.GoogleGemini);
            var baseUrl = provRaw.Contains("openrouter", StringComparison.OrdinalIgnoreCase)
                ? "https://openrouter.ai/api/v1"
                : "https://api.openai.com/v1";
            var model = GetStr(obj, "model", "gemini-2.5-flash");
            var key = GetStr(obj, "key", "");
            _aiService.SaveSettings(prov, model, baseUrl, true, string.IsNullOrWhiteSpace(key) ? null : key, false);
            UiRevisionInterceptor.Bump();
            return Ok(new { ok = true });
        }

        if (method == "DELETE" && path.Equals("/api/assistant/key", StringComparison.OrdinalIgnoreCase))
        {
            var cur = _aiService.GetSettings();
            _aiService.SaveSettings(AiProviderKind.OfflineLocal, cur.ModelName, cur.BaseUrl, cur.AttachLiveClubContext, null, true);
            UiRevisionInterceptor.Bump();
            return Ok(new { ok = true });
        }

        if (method == "POST" && path.Equals("/api/assistant/chat", StringComparison.OrdinalIgnoreCase))
        {
            var prompt = GetStr(obj, "q", GetStr(obj, "prompt", ""));
            var reply = await _aiService.AskAsync(prompt, Array.Empty<AssistantChatMessage>(), ct).ConfigureAwait(false);
            return Ok(new { ok = true, text = reply.Content, reply = reply.Content, usedTools = reply.UsedTools ?? Array.Empty<string>() });
        }

        if (method == "POST" && path.Equals("/api/undo", StringComparison.OrdinalIgnoreCase))
        {
            var undoRes = await reception.UndoLastAsync(ct).ConfigureAwait(false);
            return (
                undoRes.Success ? 200 : 400,
                JsonSerializer.Serialize(new
                {
                    ok = undoRes.Success,
                    message = undoRes.Message ?? (undoRes.Success ? "آخرین عملیات برگردانده شد." : "عملیاتی برای برگرداندن یافت نشد."),
                    label = undoRes.UndoneItem?.Description
                }, JsonOpts));
        }

        return null;
    }

    private static readonly string BootId = Guid.NewGuid().ToString("N")[..8];

    private string BuildUiRevision()
    {
        var sync = _bornaAutoSync.GetStatus();
        var minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        return $"{BootId}.{UiRevisionInterceptor.Current}.{minute}.{(sync.Running ? 1 : 0)}.{sync.LastSyncTs ?? 0}";
    }

    /// <summary>کلید یکتای فرم UI؛ دوبار زدن دکمه، پرداخت دوم نمی‌سازد (Q06).</summary>
    private static string? BuildFormKey(JsonObject form)
    {
        var key = GetStr(form, "k", "").Trim();
        return key.Length is >= 8 and <= 60 ? $"aw-{key}" : null;
    }

    private async Task<object> BuildSnapshotAsync(
        IReceptionService reception,
        ISubscriptionUpgradeService subs,
        IHardwareBridgeAndBiometricsService bridge,
        IBackupService backup,
        IBrandSettingsService brand,
        IDbContextFactory<ClubOsDbContext> dbFactory,
        string rev,
        CancellationToken ct)
    {
        var lockerTiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false); // فقط همین بخش از داشبورد لازم بود
        var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
        var schedules = await subs.GetSchedulesAsync(ct).ConfigureAwait(false);
        var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
        IReadOnlyList<BackupFileItem> backups;
        lock (_backupCacheLock)
        {
            backups = _backupCache is not null && DateTime.UtcNow < _backupCacheExpiresUtc
                ? _backupCache
                : null!;
        }
        if (backups is null)
        {
            backups = await backup.ListBackupsAsync(policy.PrimaryDirectory, ct).ConfigureAwait(false);
            lock (_backupCacheLock)
            {
                _backupCache = backups;
                _backupCacheExpiresUtc = DateTime.UtcNow.AddSeconds(15);
            }
        }
        var brandProfile = await brand.GetBrandProfileAsync(ct).ConfigureAwait(false);
        var syncJobs = await bridge.GetSyncJobsAsync(null, 30, ct).ConfigureAwait(false);
        var aiSettings = _aiService.GetSettings();
        var detectedDevices = await BuildDetectedDevicesAsync(bridge, ct).ConfigureAwait(false);

        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var memberRows = await db.Members
            .AsNoTracking()
            .OrderByDescending(m => m.Id)
            .Take(2500)
            .Select(m => new
            {
                m.Id,
                m.MemberCode,
                m.FirstName,
                m.LastName,
                m.PhoneNumber,
                m.NationalCode,
                m.Gender,
                m.Status,
                m.HasInsurance,
                m.InsuranceStartDate,
                m.CreatedAtUtc,
                HasLegacyFp = m.FingerprintSlotId != null || m.FingerprintTemplate != null
            })
            .ToListAsync(ct).ConfigureAwait(false);

        var subRows = await db.MemberSubscriptions
            .AsNoTracking()
            .Select(s => new
            {
                s.Id,
                s.MemberId,
                s.PlanId,
                s.TotalSessions,
                s.UsedSessions,
                s.StartDate,
                s.EndDate,
                s.DebtAmountIrr,
                s.DiscountIrr,
                s.Status
            })
            .ToListAsync(ct).ConfigureAwait(false);

        var subsByMember = subRows
            .GroupBy(s => s.MemberId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    // همان معیار ترمینال: جمع اشتراک‌های فعال (و فریز) معتبر، تا تمدید زودهنگام و فریز «جلسه مانده» را درست نشان دهد.
                    var latest = g.OrderByDescending(s => s.Id).ThenByDescending(s => s.EndDate).First();
                    var usable = g.Where(s => s.Status is SubscriptionStatus.Active or SubscriptionStatus.Frozen && s.EndDate.Date >= PersianDateHelper.TehranToday).ToList();
                    if (usable.Count == 0) usable.Add(latest);
                    return new
                    {
                        Latest = latest,
                        TotalDebtIrr = g.Sum(s => s.DebtAmountIrr),
                        Total = usable.Sum(s => s.TotalSessions),
                        Used = usable.Sum(s => s.UsedSessions),
                        Start = usable.Min(s => s.StartDate),
                        End = usable.Max(s => s.EndDate),
                        IsVoid = usable.All(s => s.Status is SubscriptionStatus.Refunded or SubscriptionStatus.Cancelled)
                    };
                });

        var reservedByMember = lockerTiles
            .Where(t => t.ReservedForMemberId.HasValue)
            .GroupBy(t => t.ReservedForMemberId!.Value)
            .ToDictionary(g => g.Key, g => g.First().LockerNumber);
        var visitsSinceUtc = DateTime.UtcNow.Date.AddDays(-7).AddHours(-4); // covers today, yesterday, and 7-day traffic view
        var relevantAssignments = (await db.LockerAssignments
            .Include(a => a.Locker)
            .Where(a => a.Locker != null && (a.IsActive || a.AssignedAtUtc >= visitsSinceUtc))
            .OrderByDescending(a => a.IsActive)
            .ThenByDescending(a => a.AssignedAtUtc)
            .Take(1200)
            .AsNoTracking()
            .ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(a => a.AssignedAtUtc)
            .ToList();

        var todayAttendances = (await db.AttendanceRecords
            .AsNoTracking()
            .Where(a => a.EnteredAtUtc >= visitsSinceUtc && !a.IsBlocked)
            .OrderByDescending(a => a.EnteredAtUtc)
            .Take(1200)
            .ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(a => a.EnteredAtUtc)
            .ToList();

        var visits = relevantAssignments.Select(a => new
        {
            id = (int)a.Id,
            m = a.MemberId,
            l = a.Locker!.LockerNumber,
            @in = ToUnixMs(a.AssignedAtUtc),
            @out = a.ReleasedAtUtc.HasValue ? ToUnixMs(a.ReleasedAtUtc.Value) : (long?)null
        }).ToList();

        foreach (var att in todayAttendances)
        {
            var attLocker = att.LockerNumber ?? 0;
            var dup = relevantAssignments.Any(a =>
                a.MemberId == att.MemberId &&
                (a.Locker!.LockerNumber == attLocker || attLocker == 0) &&
                Math.Abs((a.AssignedAtUtc - att.EnteredAtUtc).TotalMinutes) < 5);
            if (dup) continue;
            visits.Add(new
            {
                id = -(int)(att.Id % 1_000_000_000L),
                m = att.MemberId,
                l = attLocker,
                @in = ToUnixMs(att.EnteredAtUtc),
                @out = att.ExitedAtUtc.HasValue ? ToUnixMs(att.ExitedAtUtc.Value) : (long?)null
            });
        }

        var visitByLocker = relevantAssignments
            .Where(a => a.IsActive)
            .GroupBy(a => a.Locker!.LockerNumber)
            .ToDictionary(g => g.Key, g => (int)g.First().Id);

        var dbLockerNotes = await db.Lockers
            .AsNoTracking()
            .Where(l => l.Notes != null && l.Notes != "")
            .ToDictionaryAsync(l => l.LockerNumber, l => l.Notes!, ct).ConfigureAwait(false);

        var lockers = lockerTiles.OrderBy(t => t.LockerNumber).Select(t => new
        {
            no = t.LockerNumber,
            vip = t.ReservedForMemberId,
            off = !t.IsEnabled,
            note = _lockerNotes.TryGetValue(t.LockerNumber, out var n) ? n
                : (dbLockerNotes.TryGetValue(t.LockerNumber, out var dn) ? dn : ""),
            visit = visitByLocker.TryGetValue(t.LockerNumber, out var vid) ? vid : (int?)null
        }).ToList();

        var since90d = DateTime.UtcNow.AddDays(-90);
        var txList = await db.PaymentTransactions
            .AsNoTracking()
            // استرداد جداگانه در refunds می‌آید؛ آمدنش در payments باعث دوبار کم شدن از خالص صندوق می‌شد.
            .Where(p => p.PaidAtUtc >= since90d && p.Category != PaymentCategory.Refund && p.Category != PaymentCategory.Expense)
            .OrderByDescending(p => p.PaidAtUtc)
            .Take(500)
            .ToListAsync(ct).ConfigureAwait(false);

        var subIds = txList.Where(t => t.SubscriptionId.HasValue).Select(t => t.SubscriptionId!.Value).Distinct().ToList();
        var subMap = subIds.Count > 0
            ? await db.MemberSubscriptions.AsNoTracking()
                .Where(s => subIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct).ConfigureAwait(false)
            : new Dictionary<int, MemberSubscription>();

        var closingsSince = DateTime.UtcNow.AddDays(-60);
        var closings = (await db.AuditLogs.AsNoTracking()
                .Where(a => a.CreatedAtUtc >= closingsSince && a.Category == "Finance" && a.Action == "CashClosed" && a.Details != null)
                .OrderByDescending(a => a.CreatedAtUtc)
                .Take(60)
                .Select(a => a.Details!)
                .ToListAsync(ct).ConfigureAwait(false))
            .Select(d => JsonSerializer.Deserialize<JsonElement>(d))
            .ToArray();

        var defaultTariff = plans.FirstOrDefault()?.Id.ToString() ?? "daily";
        var payments = txList.Select(t =>
        {
            MemberSubscription? sub = t.SubscriptionId.HasValue && subMap.TryGetValue(t.SubscriptionId.Value, out var s) ? s : null;
            var isDeal = t.Method == PaymentMethod.Contract;
            return new
            {
                id = (int)t.Id,
                m = t.MemberId ?? 0,
                ts = ToUnixMs(t.PaidAtUtc),
                tariff = sub?.PlanId?.ToString() ?? defaultTariff,
                @base = t.AmountIrr / 10,
                ins = 0L,
                total = (sub?.TotalAmountIrr ?? t.AmountIrr) / 10,
                paid = isDeal ? 0L : t.AmountIrr / 10,
                debt = (sub?.DebtAmountIrr ?? 0L) / 10,
                disc = (sub?.DiscountIrr ?? 0L) / 10,
                deal = isDeal ? t.AmountIrr / 10 : 0L,
                method = MapPaymentMethodToUi(t.Method),
                kind = MapPaymentKindToUi(t.Category, t.Description),
                sub = t.SubscriptionId.HasValue ? $"S-{t.SubscriptionId.Value}" : (t.MemberId.HasValue ? $"S-{t.MemberId.Value}" : "")
            };
        }).ToList();

        var refundList = await db.RefundRecords
            .AsNoTracking()
            .OrderByDescending(r => r.RefundedAtUtc)
            .Take(100)
            .ToListAsync(ct).ConfigureAwait(false);

        var refunds = refundList.Select(r => new
        {
            id = (int)r.Id,
            doc = $"R-{r.Id}",
            ts = ToUnixMs(r.RefundedAtUtc),
            m = r.MemberId,
            sub = $"S-{r.SubscriptionId}",
            amount = r.RefundAmountIrr / 10,
            why = r.Reason,
            note = r.ProcessedBy
        }).ToList();

        var multiPlans = await db.MembershipPlans
            .Include(p => p.PlanDisciplines)
            .ThenInclude(pd => pd.Discipline)
            .AsNoTracking()
            .Where(p => p.IsActive && p.WeeklyLimit.HasValue && p.WeeklyLimit > 0)
            .ToListAsync(ct).ConfigureAwait(false);

        var packages = multiPlans.Select(p => new
        {
            id = p.Id.ToString(),
            title = p.Title,
            price = p.PriceIrr / 10,
            weekly = p.WeeklyLimit ?? 3,
            parts = p.PlanDisciplines.Where(pd => pd.Discipline != null).Select(pd => pd.Discipline!.Name).ToArray()
        }).ToArray();

        // وضعیت واقعی از آخرین فرمان/پروب؛ قبلاً online=true و ms/rssi ساختگی بود و برد مرده سبز دیده می‌شد.
        var boardRows = await db.LockerBoards.AsNoTracking()
            .Select(b => new { b.IpAddress, b.LastPingMs, b.PacketLossPercent, b.LastHealthCheckUtc })
            .ToListAsync(ct).ConfigureAwait(false);
        var failureWindowUtc = DateTime.UtcNow.AddMinutes(-2);
        var boards = BoardLayout.Select(b =>
        {
            var row = boardRows.FirstOrDefault(r => r.IpAddress.EndsWith($".{200 + b.Id}", StringComparison.Ordinal));
            var failedRecently = row is { PacketLossPercent: >= 100 } && row.LastHealthCheckUtc >= failureWindowUtc;
            return new { id = b.Id, ip = b.Ip, online = !failedRecently, ms = row?.LastPingMs };
        }).ToList();

        var fpRows = await db.MemberFingerprints
            .AsNoTracking()
            .Select(f => new
            {
                f.MemberId,
                f.SlotIndex,
                HasData = f.TemplateBytes != null || f.TerminalFingerprintId.HasValue
            })
            .ToListAsync(ct).ConfigureAwait(false);

        var fpSlotsByMember = new Dictionary<int, bool[]>();
        var totalFingerprints = 0;
        foreach (var fp in fpRows)
        {
            if (!fp.HasData) continue;
            if (!fpSlotsByMember.TryGetValue(fp.MemberId, out var slotsArr))
            {
                slotsArr = [false, false, false];
                fpSlotsByMember[fp.MemberId] = slotsArr;
            }
            var idx = Math.Clamp(fp.SlotIndex - 1, 0, 2);
            if (!slotsArr[idx])
            {
                slotsArr[idx] = true;
                totalFingerprints++;
            }
        }

        bool[] GetFingers(int memberId, bool hasFallback)
        {
            if (fpSlotsByMember.TryGetValue(memberId, out var arr))
            {
                return [arr[0] || hasFallback, arr[1], arr[2]];
            }
            return [hasFallback, false, false];
        }

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var (activeFreezesByMember, freezeHistoryByMember) = await LoadFreezesAsync(db, nowMs, ct).ConfigureAwait(false);

        var mappedMembers = memberRows.Select(m =>
        {
            var subInfo = subsByMember.TryGetValue(m.Id, out var si) ? si : null;
            var latestSub = subInfo?.Latest;
            var first = m.FirstName ?? string.Empty;
            var last = m.LastName ?? string.Empty;
            if (string.IsNullOrWhiteSpace(last) && first.Contains(' '))
            {
                var parts = first.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                first = parts.Length > 0 ? parts[0] : first;
                last = parts.Length > 1 ? parts[1] : "";
            }
            var isCancelled = m.Status == MemberStatus.Archived || subInfo is { IsVoid: true };
            var startMs = subInfo is not null ? ToUnixMs(subInfo.Start) : ToUnixMs(m.CreatedAtUtc);
            var endMs = !isCancelled && subInfo is not null ? ToTehranEndOfDayUnixMs(subInfo.End) : 0L;
            var activeFrz = activeFreezesByMember.TryGetValue(m.Id, out var af)
                ? (object)new { from = af.FromMs, until = af.UntilMs, days = af.Days, reason = af.Reason }
                : null;
            var frzHist = freezeHistoryByMember.TryGetValue(m.Id, out var fh)
                ? fh.Select(x => (object)new { from = x.FromMs, until = x.UntilMs, days = x.Days, reason = x.Reason, active = x.Active, endedAt = x.EndedAtMs, usedDays = x.UsedDays }).ToArray()
                : Array.Empty<object>();

            return new
            {
                id = m.Id,
                first,
                last,
                g = m.Gender == Gender.Female ? "f" : "m",
                phone = m.PhoneNumber ?? "",
                nid = m.NationalCode ?? "",
                tariff = latestSub?.PlanId?.ToString() ?? defaultTariff,
                total = subInfo?.Total ?? 0,
                used = subInfo?.Used ?? 0,
                start = startMs,
                joined = ToUnixMs(m.CreatedAtUtc),
                end = endMs,
                debt = (subInfo?.TotalDebtIrr ?? 0L) / 10,
                disc = (latestSub?.DiscountIrr ?? 0L) / 10,
                sub = latestSub is not null ? $"S-{latestSub.Id}" : "",
                ins = m.HasInsurance && m.InsuranceStartDate.HasValue
                    ? ToUnixMs(m.InsuranceStartDate.Value.AddYears(1))
                    : (long?)null,
                vip = reservedByMember.TryGetValue(m.Id, out var vipNo) ? vipNo : (int?)null,
                fingers = GetFingers(m.Id, m.HasLegacyFp),
                cancelled = isCancelled,
                freeze = activeFrz,
                freezes = frzHist
            };
        }).ToList();

        var existingIds = mappedMembers.Select(x => x.id).ToHashSet();
        var missingIds = relevantAssignments.Select(a => a.MemberId)
            .Concat(todayAttendances.Select(a => a.MemberId))
            .Concat(lockerTiles.Where(t => t.ReservedForMemberId.HasValue).Select(t => t.ReservedForMemberId!.Value))
            .Concat(txList.Where(t => t.MemberId.HasValue).Select(t => t.MemberId!.Value))
            .Concat(refundList.Select(r => r.MemberId))
            .Where(id => id > 0 && !existingIds.Contains(id))
            .Distinct()
            .ToList();
        if (missingIds.Count > 0)
        {
            var extraMembers = await db.Members.AsNoTracking()
                .Where(m => missingIds.Contains(m.Id))
                .Select(m => new { m.Id, FullName = m.FirstName + " " + m.LastName, m.PhoneNumber, m.Status, HasFp = m.FingerprintSlotId != null || m.FingerprintTemplate != null })
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var m in extraMembers)
            {
                var nameParts = (m.FullName ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                mappedMembers.Add(new
                {
                    id = m.Id,
                    first = nameParts.Length > 0 ? nameParts[0] : (m.FullName ?? ""),
                    last = nameParts.Length > 1 ? nameParts[1] : "",
                    g = "m",
                    phone = m.PhoneNumber ?? "",
                    nid = "",
                    tariff = plans.FirstOrDefault()?.Id.ToString() ?? "daily",
                    total = 0, // «۱۲ از ۱۲» ساختگی برای عضوی که اشتراکش خوانده نشده، نمایش غلط بود
                    used = 0,
                    start = nowMs - 30L * 86_400_000L,
                    joined = nowMs - 30L * 86_400_000L,
                    end = nowMs,
                    debt = 0L,
                    disc = 0L,
                    sub = $"S-{m.Id}",
                    ins = (long?)null,
                    vip = (int?)null,
                    fingers = GetFingers(m.Id, m.HasFp),
                    cancelled = m.Status == MemberStatus.Archived,
                    freeze = (object?)null,
                    freezes = Array.Empty<object>()
                });
            }
        }

        var tariffs = plans.Select(p => new
        {
            id = p.Id.ToString(),
            name = p.Title,
            sessions = p.TotalSessions,
            days = p.DurationDays,
            price = p.PriceIrr / 10
        }).ToList();

        var slots = schedules.Where(s => s.IsActive).Select(s => new
        {
            id = s.Id,
            day = ((int)s.DayOfWeek + 1) % 7, // DayOfWeek.Saturday(6) -> 0
            start = s.StartTime.ToString(@"hh\:mm"),
            end = s.EndTime.ToString(@"hh\:mm"),
            title = s.Title,
            g = s.AllowedGender == Gender.Female ? "f" : "m"
        }).ToList();

        var bs = _bornaAutoSync.GetStatus();
        var bornaSyncObj = new
        {
            enabled = bs.Enabled,
            running = bs.Running,
            dir = bs.Dir,
            intervalSec = bs.IntervalSec,
            lastFile = bs.LastFile,
            lastSyncTs = bs.LastSyncTs,
            lastSummary = bs.LastSummary,
            lastError = bs.LastError,
            totalFingerprints
        };

        return new
        {
            rev,
            set = new
            {
                club = brandProfile.ClubName,
                insurance = _alphaSettings.InsuranceToman,
                lockSec = brandProfile.DefaultLockerOpenSeconds,
                lateHours = brandProfile.OverdueLockerAlertHours,
                friClosed = _alphaSettings.FriClosed,
                note = _alphaSettings.Note,
                maxFreezeDays = _alphaSettings.MaxFreezeDays,
                minFreezeDays = _alphaSettings.MinFreezeDays,
                defaultGraceDays = _alphaSettings.DefaultGraceDays
            },
            tariffs,
            packages,
            slots,
            members = mappedMembers,
            payments,
            refunds,
            closings,
            visits,
            denies = _deniedVisits.ToArray(),
            lockers,
            boards,
            devices = detectedDevices,
            queue = syncJobs.Select(j => new
            {
                id = (int)j.Id,
                ts = ToUnixMs(j.CreatedAtUtc),
                op = j.Action switch
                {
                    DeviceSyncAction.Enroll => "finger",
                    DeviceSyncAction.RemoveUser => "del",
                    DeviceSyncAction.CleanOrphanUsers => "purge",
                    DeviceSyncAction.CopyUserBetweenDevices => "copy",
                    _ => "push"
                },
                who = j.MemberId.HasValue ? $"عضو #{j.MemberId}" : "عملیات گروهی",
                dev = $"دستگاه #{j.DeviceId}",
                st = j.Status == DeviceSyncStatus.Success ? "ok" : (j.Status == DeviceSyncStatus.Failed ? "err" : "wait"),
                note = j.ResultMessage ?? ""
            }).ToList(),
            log = _hwLogs.ToArray(),
            backups = backups.Select((b, idx) => new
            {
                id = idx + 1,
                ts = ToUnixMs(b.CreatedAtLocal.ToUniversalTime()),
                mb = Math.Round(b.FileSizeBytes / (1024.0 * 1024.0), 1),
                sum = b.Sha256Short ?? "",
                ok = b.Sha256Short is not null,
                copy = !string.IsNullOrWhiteSpace(policy.SecondaryMirrorDirectory) &&
                       (File.Exists(Path.Combine(policy.SecondaryMirrorDirectory, b.FileName + ".enc")) ||
                        File.Exists(Path.Combine(policy.SecondaryMirrorDirectory, b.FileName)))
            }).ToList(),
            mock = _mockModeOverride,
            bornaSync = bornaSyncObj,
            lcd = _lastLcd,
            app = new { ver = ClubOsMcpEngine.ServerVersion, commit = "live", behind = 0, news = Array.Empty<object>() },
            ai = new
            {
                provider = aiSettings.Provider switch
                {
                    AiProviderKind.GoogleGemini => "gemini",
                    AiProviderKind.OpenAiCompatible => "custom",
                    _ => "offline"
                },
                model = aiSettings.ModelName ?? "",
                mask = aiSettings.HasSavedApiKey ? "••••••••" : ""
            }
        };
    }

    private async Task<List<object>> BuildDetectedDevicesAsync(
        IHardwareBridgeAndBiometricsService bridge,
        CancellationToken ct)
    {
        var result = new List<object>();
        try
        {
            var dbDevices = await bridge.GetDevicesAsync(ct).ConfigureAwait(false);
            foreach (var d in dbDevices)
            {
                var conn = d.Address ?? string.Empty;
                var bus = conn.Contains("COM", StringComparison.OrdinalIgnoreCase) ? "com"
                    : (d.Kind == DeviceKind.AccessTerminal || conn.Contains('.') || conn.Contains(':') ? "lan" : "usb");
                result.Add(new
                {
                    id = $"dev-{d.Id}",
                    bus,
                    name = d.Name,
                    spec = string.IsNullOrWhiteSpace(conn) ? d.Kind.ToString() : conn,
                    on = d.IsEnabled,
                    info = d.IsEnabled ? "آماده" : "غیرفعال"
                });
            }
        }
        catch
        {
            // Fallback to static Alpha Fitness Gym hardware profiles below
        }

        if (result.Count == 0 || _mockModeOverride)
        {
            result =
            [
                new
                {
                    id = "devantech-relay",
                    bus = "usb",
                    name = "رله دربازکن USB (Devantech)",
                    spec = "USB VID_04D8&PID_FFEE",
                    on = true,
                    info = _mockModeOverride ? "حالت شبیه‌ساز" : "آماده"
                },
                new
                {
                    id = "digent-izzix",
                    bus = "usb",
                    name = "اسکنر اثر انگشت (Digent IZZIX)",
                    spec = "USB VID_1053&PID_0100",
                    on = true,
                    info = _mockModeOverride ? "حالت شبیه‌ساز" : "آماده"
                },
                new
                {
                    id = "rfid-mifare",
                    bus = "com",
                    name = "ریدر کارت RFID / Mifare",
                    spec = "COM3 · CP210x 10C4:EA60 / 0471:0222",
                    on = true,
                    info = _mockModeOverride ? "حالت شبیه‌ساز" : "آماده"
                },
                new
                {
                    id = "zkteco-entry",
                    bus = "lan",
                    name = "ترمینال ورودی ZKTeco",
                    spec = "192.168.1.101:4370",
                    on = true,
                    info = _mockModeOverride ? "حالت شبیه‌ساز" : "آماده"
                }
            ];
        }

        return result;
    }

    public void AppendHwLog(string lvl, string src, string msg)
    {
        EnqueueBounded(_hwLogs, new { ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lvl, src, msg }, 120);
    }

    private static readonly TimeZoneInfo TehranTimeZone = ResolveTehranTimeZone();

    private static TimeZoneInfo ResolveTehranTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        }
        catch
        {
            return TimeZoneInfo.CreateCustomTimeZone("Tehran", TimeSpan.FromMinutes(210), "Tehran", "Tehran");
        }
    }

    public static long ToTehranEndOfDayUnixMs(DateTime dateOnly)
    {
        var tehranLocal = new DateTime(dateOnly.Year, dateOnly.Month, dateOnly.Day, 23, 59, 59, 999, DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(tehranLocal, TehranTimeZone);
        return new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeMilliseconds();
    }

    private static void EnqueueBounded(ConcurrentQueue<object> queue, object item, int max)
    {
        queue.Enqueue(item);
        UiRevisionInterceptor.Bump();
        while (queue.Count > max) queue.TryDequeue(out _);
    }

    private static long ToUnixMs(DateTime dt)
    {
        var utc = dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        return new DateTimeOffset(utc).ToUnixTimeMilliseconds();
    }

    private static PaymentMethod MapPaymentMethod(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "cash" => PaymentMethod.Cash,
        "c2c" or "transfer" => PaymentMethod.BankTransfer,
        "deal" or "owner" => PaymentMethod.Contract,
        "online" => PaymentMethod.Wallet,
        _ => PaymentMethod.CardPos
    };

    private static string MapPaymentMethodToUi(PaymentMethod m) => m switch
    {
        PaymentMethod.Cash => "cash",
        PaymentMethod.BankTransfer => "c2c",
        PaymentMethod.Contract => "deal",
        PaymentMethod.Wallet => "online",
        _ => "pos"
    };

    private static string MapPaymentKindToUi(PaymentCategory cat, string? desc)
    {
        if (cat == PaymentCategory.Refund) return "settle";
        if (!string.IsNullOrWhiteSpace(desc))
        {
            if (desc.Contains("تسویه")) return "settle";
            if (desc.Contains("تمدید")) return "renew";
            if (desc.Contains("ترکیبی")) return "mix";
        }
        return "new";
    }

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) ? string.Empty : (s.Length <= max ? s : s[..max]);

    private static (int, string) Ok(object payload) => (200, JsonSerializer.Serialize(payload, JsonOpts));
    private static (int, string) Bad(string message) => (400, JsonSerializer.Serialize(new { ok = false, message, error = message }, JsonOpts));
    private static (int, string) Conflict(string message) => (409, JsonSerializer.Serialize(new { ok = false, message, error = message }, JsonOpts));

    private static JsonObject? ParseObj(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try { return JsonNode.Parse(body) as JsonObject; }
        catch { return null; }
    }

    private static string GetStr(JsonObject? obj, string key, string fallback)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out var n) || n is null) return fallback;
        return n.ToString();
    }

    private static bool GetBool(JsonObject? obj, string key, bool fallback)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out var n) || n is null) return fallback;
        if (n.GetValueKind() == JsonValueKind.True) return true;
        if (n.GetValueKind() == JsonValueKind.False) return false;
        return bool.TryParse(n.ToString(), out var b) ? b : fallback;
    }

    private static long GetLong(JsonObject? obj, string key, long fallback)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out var n) || n is null) return fallback;
        if (n.GetValueKind() == JsonValueKind.Number) return n.GetValue<long>();
        return long.TryParse(n.ToString(), out var v) ? v : fallback;
    }

    private static async Task<(Dictionary<int, FreezeLogEntry> Active, Dictionary<int, List<FreezeLogEntry>> History)> LoadFreezesAsync(
        ClubOsDbContext db,
        long nowMs,
        CancellationToken ct)
    {
        var active = new Dictionary<int, FreezeLogEntry>();
        var history = new Dictionary<int, List<FreezeLogEntry>>();
        var logs = (await db.AuditLogs
            .AsNoTracking()
            .Where(a => a.Category == "Freeze" && a.Details != null)
            .OrderByDescending(a => a.Id)
            .Take(2000)
            .Select(a => new { a.Id, a.Action, a.Details })
            .ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(a => a.Id)
            .ToList();

        foreach (var row in logs)
        {
            FreezeLogEntry? entry;
            try { entry = JsonSerializer.Deserialize<FreezeLogEntry>(row.Details!, JsonOpts); }
            catch { continue; }
            if (entry is null || entry.MemberId <= 0) continue;

            if (!history.TryGetValue(entry.MemberId, out var list))
            {
                list = [];
                history[entry.MemberId] = list;
            }

            if (row.Action == "MemberFrozen")
            {
                var isStillActive = entry.UntilMs > nowMs;
                var normalized = entry with { Active = isStillActive };
                list.Insert(0, normalized);
                if (list.Count > 6) list.RemoveAt(list.Count - 1);
                if (isStillActive) active[entry.MemberId] = normalized;
                else active.Remove(entry.MemberId);
            }
            else if (row.Action == "MemberUnfrozen")
            {
                active.Remove(entry.MemberId);
                var idx = list.FindIndex(x => x.FromMs == entry.FromMs && x.SubscriptionId == entry.SubscriptionId);
                if (idx >= 0) list[idx] = entry with { Active = false };
            }
        }

        return (active, history);
    }

    private static async Task<FreezeLogEntry?> GetActiveFreezeForMemberAsync(
        ClubOsDbContext db,
        int memberId,
        long nowMs,
        CancellationToken ct)
    {
        var (active, _) = await LoadFreezesAsync(db, nowMs, ct).ConfigureAwait(false);
        return active.TryGetValue(memberId, out var f) && f.UntilMs > nowMs ? f : null;
    }

    private static List<int> ReadIntArray(JsonObject? obj, string key)
    {
        var list = new List<int>();
        if (obj is not null && obj.TryGetPropertyValue(key, out var n) && n is JsonArray arr)
        {
            foreach (var el in arr)
            {
                if (el is not null && int.TryParse(el.ToString(), out var v)) list.Add(v);
            }
        }
        return list;
    }
}
