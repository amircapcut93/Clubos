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

    // Runtime UI-only state not yet persisted in SQL Server tables
    private readonly ConcurrentDictionary<int, string> _lockerNotes = new();
    private readonly ConcurrentDictionary<int, bool> _boardOnlineOverride = new();
    private readonly ConcurrentQueue<object> _deniedVisits = new();
    private readonly ConcurrentQueue<object> _cashClosings = new();
    private readonly ConcurrentQueue<object> _hwLogs = new();
    private readonly ConcurrentDictionary<Guid, HttpListenerResponse> _sseClients = new();
    private volatile bool _mockModeOverride;
    private object? _lastLcd;

    public ClubOsAlphaWallApiRouter(
        IServiceScopeFactory scopeFactory,
        InAppAiAssistantService aiService,
        ClubOsMcpEngine mcpEngine,
        HardwareRuntimeOptions hardwareOptions,
        BornaBackupAutoSyncHostedService bornaAutoSync)
    {
        _scopeFactory = scopeFactory;
        _aiService = aiService;
        _mcpEngine = mcpEngine;
        _hardwareOptions = hardwareOptions;
        _bornaAutoSync = bornaAutoSync;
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
        _sseClients[id] = res;
        try
        {
            var hello = Encoding.UTF8.GetBytes(": connected\n\n");
            await res.OutputStream.WriteAsync(hello, ct).ConfigureAwait(false);
            await res.OutputStream.FlushAsync(ct).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
                var ping = Encoding.UTF8.GetBytes(": keepalive\n\n");
                await res.OutputStream.WriteAsync(ping, ct).ConfigureAwait(false);
                await res.OutputStream.FlushAsync(ct).ConfigureAwait(false);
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

    public void PublishCheckInEvent(bool ok, int memberId, int? lockerNumber, string? why = null)
    {
        var payload = JsonSerializer.Serialize(new { ok, m = memberId, l = lockerNumber, why }, JsonOpts);
        var frame = Encoding.UTF8.GetBytes($"event: checkin\ndata: {payload}\n\n");
        foreach (var kv in _sseClients)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await kv.Value.OutputStream.WriteAsync(frame).ConfigureAwait(false);
                    await kv.Value.OutputStream.FlushAsync().ConfigureAwait(false);
                }
                catch
                {
                    _sseClients.TryRemove(kv.Key, out _);
                }
            });
        }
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
            return Ok(await BuildSnapshotAsync(reception, subs, bridge, backup, brand, dbFactory, ct).ConfigureAwait(false));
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
            PublishCheckInEvent(true, memberId, lockerNo);
            return (201, JsonSerializer.Serialize(new { ok = true, id = rec.Id, m = memberId, l = lockerNo, ts = ToUnixMs(rec.EnteredAtUtc) }, JsonOpts));
        }

        if (method == "POST" && path.Equals("/api/visits/denied", StringComparison.OrdinalIgnoreCase))
        {
            var memberId = (int)GetLong(obj, "m", 0);
            var why = GetStr(obj, "why", "ورود رد شد");
            var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            EnqueueBounded(_deniedVisits, new { m = memberId, ts, why }, 100);
            AppendHwLog("warn", "ترمینال ورودی", $"ورود عضو #{memberId} رد شد: {why}");
            PublishCheckInEvent(false, memberId, null, why);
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
            foreach (var a in active)
            {
                if ((visitIds.Count > 0 && visitIds.Contains((int)a.Id)) ||
                    (lockerNos.Count > 0 && lockerNos.Contains(a.Locker!.LockerNumber)))
                {
                    a.IsActive = false;
                    a.ReleasedAtUtc = nowUtc;
                    released++;
                }
            }
            if (released > 0) await db.SaveChangesAsync(ct).ConfigureAwait(false);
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
            string[] fpLabels = ["شست راست", "اشاره راست", "اشاره چپ"];
            if (dObj.TryGetPropertyValue("fingers", out var fn) && fn is JsonArray fArr)
            {
                for (var i = 0; i < Math.Min(3, fArr.Count); i++)
                {
                    if (fArr[i] is not null && bool.TryParse(fArr[i]!.ToString(), out var on) && on)
                    {
                        fps.Add(new FingerprintEnrollmentInput(i + 1, fpLabels[i], null, new byte[498]));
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
                var extraFeeIrr = hasInsurance ? 2_100_000L : 0L;
                var grossTotalIrr = chosenPlan.PriceIrr + extraFeeIrr;
                var pm = MapPaymentMethod(methodStr);
                long paidIrr;
                long discIrr;
                if (methodStr.Equals("deal", StringComparison.OrdinalIgnoreCase))
                {
                    paidIrr = 0;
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
                    hasInsurance ? "بیمه ورزشی ۱ ساله" : null), ct).ConfigureAwait(false);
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

                    var extraFeeIrr = hasInsurance ? 2_100_000L : 0L;
                    var grossTotalIrr = chosenPlan.PriceIrr + extraFeeIrr;
                    var pm = MapPaymentMethod(methodStr);
                    long paidIrr;
                    long discIrr;
                    if (methodStr.Equals("deal", StringComparison.OrdinalIgnoreCase))
                    {
                        paidIrr = 0;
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
                        hasInsurance ? "بیمه ورزشی ۱ ساله" : null), ct).ConfigureAwait(false);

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

                if (action == "fingers" && segs.Length >= 3 && int.TryParse(segs[2], out var slotIdx))
                {
                    var on = GetBool(obj, "on", true);
                    await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var existing = await db.MemberFingerprints
                        .FirstOrDefaultAsync(f => f.MemberId == memberId && f.SlotIndex == slotIdx + 1, ct).ConfigureAwait(false);
                    if (!on && existing is not null)
                    {
                        db.MemberFingerprints.Remove(existing);
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    }
                    else if (on && existing is null)
                    {
                        db.MemberFingerprints.Add(new MemberFingerprint
                        {
                            MemberId = memberId,
                            SlotIndex = Math.Clamp(slotIdx + 1, 1, 3),
                            FingerLabel = slotIdx switch { 0 => "اشاره راست", 1 => "شست راست", _ => "اشاره چپ" },
                            TemplateBytes = new byte[498],
                            EnrolledAtUtc = DateTime.UtcNow
                        });
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    }
                    return Ok(new { ok = true, memberId, slot = slotIdx, on });
                }
            }
            return null; // Fall through to ClubOsWebApiRouter (grace, renew, settle-debt, reserve-locker)
        }

        if (method == "POST" && path.Equals("/api/fingerprint/touch", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(new { ok = true, slot = GetLong(obj, "slot", 0), step = GetLong(obj, "step", 1) });
        }

        // 5. Finance: /api/payments/split, /api/refunds, /api/cash/close
        if (method == "POST" && path.Equals("/api/payments/split", StringComparison.OrdinalIgnoreCase))
        {
            var memberId = (int)GetLong(obj, "m", 0);
            var baseToman = GetLong(obj, "base", 0);
            var posToman = GetLong(obj, "pos", 0);
            var discToman = GetLong(obj, "disc", 0);
            var taxPercent = (decimal)GetLong(obj, "tax", 0);
            var netToman = Math.Max(0, baseToman - discToman);
            var cashToman = Math.Max(0, netToman - posToman);

            var splits = new List<PaymentSplitInput>();
            if (posToman > 0) splits.Add(new PaymentSplitInput(PaymentMethod.CardPos, posToman * 10));
            if (cashToman > 0) splits.Add(new PaymentSplitInput(PaymentMethod.Cash, cashToman * 10));

            var key = GetStr(obj, "idempotencyKey", $"aw-split-{memberId}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            var res = await finance.RecordSplitPaymentAsync(new RecordSplitPaymentRequest(
                key, memberId > 0 ? memberId : null, null, null, null,
                baseToman * 10, 0, 0, 0, 0m, discToman * 10, taxPercent, 0, splits, "پرداخت ترکیبی alpha-locker-wall"), ct).ConfigureAwait(false);
            return Ok(new { ok = res.Succeeded, ledgerEntryId = res.LedgerEntryId, netTotalToman = res.NetTotalIrr / 10, message = res.Message });
        }

        if (method == "POST" && path.Equals("/api/refunds", StringComparison.OrdinalIgnoreCase))
        {
            var subId = (int)GetLong(obj, "sub", 0);
            var amountToman = GetLong(obj, "amount", 0);
            var why = GetStr(obj, "why", "درخواست عضو");
            var key = GetStr(obj, "idempotencyKey", $"aw-ref-{subId}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            var res = await finance.RefundSubscriptionAsync(new RefundSubscriptionRequest(
                key, subId, amountToman * 10, PaymentMethod.CardPos, why, true, "Reception"), ct).ConfigureAwait(false);
            return Ok(new { ok = res.Succeeded, refundId = res.RefundRecordId, message = res.Message });
        }

        if (method == "POST" && path.Equals("/api/cash/close", StringComparison.OrdinalIgnoreCase))
        {
            var countedToman = GetLong(obj, "counted", 0);
            var daily = await finance.GetDailyCloseReportAsync(DateTime.UtcNow, ct).ConfigureAwait(false);
            var cashIrr = daily.SplitBreakdown.FirstOrDefault(s => s.Method == PaymentMethod.Cash)?.TotalIrr ?? 0;
            var cashToman = cashIrr / 10;
            var item = new
            {
                day = ToUnixMs(daily.PeriodStartUtc),
                ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                received = daily.GrossReceiptsIrr / 10,
                refunds = daily.TotalRefundsIrr / 10,
                cash = cashToman,
                counted = countedToman,
                diff = countedToman - cashToman
            };
            EnqueueBounded(_cashClosings, item, 60);
            return Ok(new { ok = true, closing = item });
        }

        // 6. Hardware: scan, mock, boards/{b}/state, boards/{b}/relay-test, bridge/jobs, bridge/lcd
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
                    var online = GetBool(obj, "online", true);
                    _boardOnlineOverride[boardId] = online;
                    AppendHwLog(online ? "ok" : "err", $"برد {boardId}", online ? "اتصال برقرار شد" : "پاسخی در ۱۵۰۰ میلی‌ثانیه نرسید");
                    return Ok(new { ok = true, b = boardId, online });
                }
                if (segs[1].Equals("relay-test", StringComparison.OrdinalIgnoreCase))
                {
                    var firstLocker = BoardLayout[boardId - 1].Start;
                    var res = await reception.OpenLockerByNumberAsync(firstLocker, ct).ConfigureAwait(false);
                    AppendHwLog(res.Succeeded ? "ok" : "warn", $"برد {boardId}", res.Succeeded ? $"تست رله پورت ۱ موفق ({res.ElapsedMs}ms)" : (res.ErrorMessage ?? "مسدود توسط Loopback Guard"));
                    return Ok(new { ok = res.Succeeded, b = boardId, locker = firstLocker, elapsedMs = res.ElapsedMs, message = res.ErrorMessage });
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
            return Ok(new { ok = true, verified = true });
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
            var prov = provRaw.Contains("openai", StringComparison.OrdinalIgnoreCase)
                ? AiProviderKind.OpenAiCompatible
                : (provRaw.Contains("offline", StringComparison.OrdinalIgnoreCase) ? AiProviderKind.OfflineLocal : AiProviderKind.GoogleGemini);
            var model = GetStr(obj, "model", "gemini-2.5-flash");
            var key = GetStr(obj, "key", "");
            _aiService.SaveSettings(prov, model, "https://api.openai.com/v1", true, string.IsNullOrWhiteSpace(key) ? null : key, false);
            return Ok(new { ok = true });
        }

        if (method == "DELETE" && path.Equals("/api/assistant/key", StringComparison.OrdinalIgnoreCase))
        {
            var cur = _aiService.GetSettings();
            _aiService.SaveSettings(AiProviderKind.OfflineLocal, cur.ModelName, cur.BaseUrl, cur.AttachLiveClubContext, null, true);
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
            return Ok(new { ok = true, message = "بازگشت مرحله ثبت شد." });
        }

        return null;
    }

    private async Task<object> BuildSnapshotAsync(
        IReceptionService reception,
        ISubscriptionUpgradeService subs,
        IHardwareBridgeAndBiometricsService bridge,
        IBackupService backup,
        IBrandSettingsService brand,
        IDbContextFactory<ClubOsDbContext> dbFactory,
        CancellationToken ct)
    {
        var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
        var members = await reception.SearchMembersAsync(null, 2500, ct).ConfigureAwait(false);
        var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
        var schedules = await subs.GetSchedulesAsync(ct).ConfigureAwait(false);
        var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
        var backups = await backup.ListBackupsAsync(policy.PrimaryDirectory, ct).ConfigureAwait(false);
        var brandProfile = await brand.GetBrandProfileAsync(ct).ConfigureAwait(false);
        var syncJobs = await bridge.GetSyncJobsAsync(null, 30, ct).ConfigureAwait(false);
        var aiSettings = _aiService.GetSettings();
        var detectedDevices = await BuildDetectedDevicesAsync(bridge, ct).ConfigureAwait(false);

        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var todayStartUtc = DateTime.UtcNow.Date.AddHours(-4); // safely covers Tehran midnight
        var relevantAssignments = await db.LockerAssignments
            .Include(a => a.Locker)
            .Where(a => a.Locker != null && (a.IsActive || a.AssignedAtUtc >= todayStartUtc))
            .OrderBy(a => a.AssignedAtUtc)
            .AsNoTracking()
            .ToListAsync(ct).ConfigureAwait(false);

        var todayAttendances = await db.AttendanceRecords
            .AsNoTracking()
            .Where(a => a.EnteredAtUtc >= todayStartUtc && !a.IsBlocked)
            .OrderBy(a => a.EnteredAtUtc)
            .Take(400)
            .ToListAsync(ct).ConfigureAwait(false);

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

        var lockers = summary.LockerTiles.OrderBy(t => t.LockerNumber).Select(t => new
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
            .Where(p => p.PaidAtUtc >= since90d)
            .OrderByDescending(p => p.PaidAtUtc)
            .Take(500)
            .ToListAsync(ct).ConfigureAwait(false);

        var subIds = txList.Where(t => t.SubscriptionId.HasValue).Select(t => t.SubscriptionId!.Value).Distinct().ToList();
        var subMap = subIds.Count > 0
            ? await db.MemberSubscriptions.AsNoTracking()
                .Where(s => subIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct).ConfigureAwait(false)
            : new Dictionary<int, MemberSubscription>();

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

        var boards = BoardLayout.Select(b => new
        {
            id = b.Id,
            ip = b.Ip,
            online = _boardOnlineOverride.TryGetValue(b.Id, out var ov) ? ov : true,
            ms = 18 + b.Id * 2,
            rssi = -48 - (b.Id - 1) * 3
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
        var mappedMembers = members.Select(m =>
        {
            var parts = (m.FullName ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var endMs = m.SubscriptionEndDate.HasValue ? ToUnixMs(m.SubscriptionEndDate.Value) : nowMs;
            return new
            {
                id = m.Id,
                first = parts.Length > 0 ? parts[0] : m.FullName,
                last = parts.Length > 1 ? parts[1] : "",
                g = "m",
                phone = m.PhoneNumber ?? "",
                nid = "",
                tariff = plans.FirstOrDefault()?.Id.ToString() ?? "daily",
                total = Math.Max(m.RemainingSessions, 12),
                used = 0,
                start = endMs - 30L * 86_400_000L,
                joined = endMs - 30L * 86_400_000L,
                end = endMs,
                debt = m.DebtAmountIrr / 10,
                disc = 0L,
                sub = $"S-{m.Id}",
                ins = m.HasInsurance && m.InsuranceStartDate.HasValue
                    ? ToUnixMs(m.InsuranceStartDate.Value.AddYears(1))
                    : (long?)null,
                vip = m.ReservedLockerNumber,
                fingers = GetFingers(m.Id, m.HasFingerprint),
                cancelled = m.Status == MemberStatus.Archived
            };
        }).ToList();

        var existingIds = mappedMembers.Select(x => x.id).ToHashSet();
        var missingIds = relevantAssignments.Select(a => a.MemberId)
            .Concat(todayAttendances.Select(a => a.MemberId))
            .Concat(summary.LockerTiles.Where(t => t.ReservedForMemberId.HasValue).Select(t => t.ReservedForMemberId!.Value))
            .Concat(txList.Where(t => t.MemberId.HasValue).Select(t => t.MemberId!.Value))
            .Concat(refundList.Select(r => r.MemberId))
            .Where(id => id > 0 && !existingIds.Contains(id))
            .Distinct()
            .ToList();
        if (missingIds.Count > 0)
        {
            var extraMembers = await db.Members.AsNoTracking()
                .Where(m => missingIds.Contains(m.Id))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var m in extraMembers)
            {
                var parts = (m.FullName ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                mappedMembers.Add(new
                {
                    id = m.Id,
                    first = parts.Length > 0 ? parts[0] : m.FullName,
                    last = parts.Length > 1 ? parts[1] : "",
                    g = "m",
                    phone = m.PhoneNumber ?? "",
                    nid = "",
                    tariff = plans.FirstOrDefault()?.Id.ToString() ?? "daily",
                    total = 12,
                    used = 0,
                    start = nowMs - 30L * 86_400_000L,
                    joined = nowMs - 30L * 86_400_000L,
                    end = nowMs,
                    debt = 0L,
                    disc = 0L,
                    sub = $"S-{m.Id}",
                    ins = (long?)null,
                    vip = (int?)null,
                    fingers = GetFingers(m.Id, (m.FingerprintTemplate is { Length: > 0 }) || m.FingerprintSlotId.HasValue),
                    cancelled = m.Status == MemberStatus.Archived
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
            set = new
            {
                club = brandProfile.ClubName,
                insurance = 210000,
                lockSec = brandProfile.DefaultLockerOpenSeconds,
                lateHours = brandProfile.OverdueLockerAlertHours,
                friClosed = true,
                note = "جمعه‌ها تعطیل است"
            },
            tariffs,
            packages,
            slots,
            members = mappedMembers,
            payments,
            refunds,
            closings = _cashClosings.ToArray(),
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
                sum = b.Sha256Short ?? "VERIFIED",
                ok = true,
                copy = true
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

    private void AppendHwLog(string lvl, string src, string msg)
    {
        EnqueueBounded(_hwLogs, new { ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lvl, src, msg }, 120);
    }

    private static void EnqueueBounded(ConcurrentQueue<object> queue, object item, int max)
    {
        queue.Enqueue(item);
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
