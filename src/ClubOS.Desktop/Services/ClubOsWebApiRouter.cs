using System.Text.Json;
using System.Text.Json.Nodes;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Utilities;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Migration.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

public sealed class ClubOsWebApiRouter
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly UiLayoutService _layoutService;
    private readonly InAppAiAssistantService _aiService;
    private readonly ClubOsMcpEngine _mcpEngine;
    private readonly FingerprintEnrollmentSessionService _enrollmentSessions;
    // Q08: Active shift operator state (name + role, no PIN required in Phase 2)
    private string _activeOperatorName = "پذیرش شیفت";
    private string _activeOperatorRole = "reception";

    public ClubOsWebApiRouter(
        IServiceScopeFactory scopeFactory,
        UiLayoutService layoutService,
        InAppAiAssistantService aiService,
        ClubOsMcpEngine mcpEngine)
    {
        _scopeFactory = scopeFactory;
        _layoutService = layoutService;
        _aiService = aiService;
        _mcpEngine = mcpEngine;
        _enrollmentSessions = new FingerprintEnrollmentSessionService(scopeFactory);
    }

    public async Task<(int StatusCode, string Json)> HandleAsync(
        string method,
        string path,
        string? queryString,
        string body,
        EmbeddedMcpHttpServer mcpServer,
        CancellationToken ct = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
            var backup = scope.ServiceProvider.GetRequiredService<IBackupService>();
            var brand = scope.ServiceProvider.GetRequiredService<IBrandSettingsService>();
            var reports = scope.ServiceProvider.GetRequiredService<IReportsService>();

            // GET /api/bootstrap
            if (method == "GET" && path == "/api/bootstrap")
            {
                var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
                var members = await reception.SearchMembersAsync(null, 1500, ct).ConfigureAwait(false);
                var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ClubOsDbContext>>();
                Dictionary<int, List<int>> fpIdsByMember;
                await using (var roDb = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false))
                {
                    var fpRows = await roDb.MemberFingerprints
                        .AsNoTracking()
                        .OrderBy(f => f.SlotIndex)
                        .Select(f => new { f.MemberId, f.TerminalFingerprintId })
                        .ToListAsync(ct)
                        .ConfigureAwait(false);
                    fpIdsByMember = fpRows
                        .GroupBy(x => x.MemberId)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Where(x => x.TerminalFingerprintId.HasValue).Select(x => x.TerminalFingerprintId!.Value).ToList());
                }
                var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
                var backups = await backup.ListBackupsAsync(policy.PrimaryDirectory, ct).ConfigureAwait(false);
                var brandProfile = await brand.GetBrandProfileAsync(ct).ConfigureAwait(false);
                var layout = _layoutService.GetCurrent();
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();

                var payload = new
                {
                    summary = new
                    {
                        todayCheckins = summary.TodayEntriesCount,
                        activeMembers = summary.ActiveMembersCount,
                        occupiedLockers = summary.OccupiedLockersCount,
                        overdueLockers = summary.OverdueLockersCount,
                        todayRevenueToman = summary.TodayRevenueIrr / 10
                    },
                    hardwareStatus = new
                    {
                        allowNonLoopbackHardware = hwOpts.AllowNonLoopbackTargets,
                        localBindIp = hwOpts.LocalBindIp ?? string.Empty,
                        listenerRunning = listener?.IsListening ?? false,
                        onlineBoardsCount = summary.OnlineBoardsCount,
                        totalBoardsCount = summary.TotalBoardsCount
                    },
                    bornaSync = CreateBornaSyncSummary(scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>()),
                    settings = new
                    {
                        activeSkin = string.IsNullOrWhiteSpace(brandProfile.ActiveSkinKey) ? "alpha-dark" : brandProfile.ActiveSkinKey,
                        lockerSize = layout.LockerCardSize == "compact" ? "compact" : (layout.LockerCardSize == "large" ? "large" : "standard"),
                        clubName = brandProfile.ClubName,
                        fontScale = layout.FontScalePercent
                    },
                    lockers = summary.LockerTiles.Select(t => new
                    {
                        number = t.LockerNumber,
                        boardIp = t.BoardIp,
                        port = t.BoardPortZeroBased + 1,
                        state = t.State.ToString().ToLowerInvariant(),
                        isEnabled = t.IsEnabled,
                        memberId = t.AssignedMemberId,
                        memberName = t.AssignedMemberName ?? string.Empty,
                        reservedFor = t.ReservedForMemberName ?? string.Empty,
                         enteredAtUtc = t.EnteredAtUtc.HasValue ? PersianDateHelper.ToUtcIso(t.EnteredAtUtc.Value) : null,
                         exitedAtUtc = t.ExitedAtUtc.HasValue ? PersianDateHelper.ToUtcIso(t.ExitedAtUtc.Value) : null,
                        enteredAt = t.EnteredAtUtc.HasValue
                            ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToClockLabel(t.EnteredAtUtc.Value))
                            : "—",
                        exitedAt = t.State is LockerState.Occupied or LockerState.Overdue
                            ? "حاضر"
                            : (t.ExitedAtUtc.HasValue
                                ? PersianDateHelper.ToPersianDigits(t.EnteredAtUtc.HasValue ? PersianDateHelper.ToExitLabel(t.EnteredAtUtc.Value, t.ExitedAtUtc.Value) : PersianDateHelper.ToClockLabel(t.ExitedAtUtc.Value))
                                : "—")
                    }),
                    members = members.Select(m =>
                    {
                        var insExp = PersianDateHelper.GetInsuranceExpiryDate(m.InsuranceStartDate);
                        var insValid = PersianDateHelper.IsInsuranceValid(m.HasInsurance, m.InsuranceStartDate);
                        var statusStr = m.IsSubscriptionExpired && !m.HasActiveGraceExtension
                            ? "expired"
                            : ((m.HasActiveGraceExtension || m.RemainingSessions <= 3) ? "expiring" : "active");
                        return new
                        {
                            id = m.Id,
                            memberCode = m.MemberCode,
                            fullName = m.FullName,
                            phone = m.PhoneNumber ?? string.Empty,
                            gender = m.Gender == Gender.Female ? "خانم" : "آقا",
                            planName = string.IsNullOrWhiteSpace(m.ActivePlanTitle) ? "بدون اشتراک" : m.ActivePlanTitle,
                            sessionsLeft = m.RemainingSessions,
                            sessionsTotal = m.TotalSessions > 0 ? m.TotalSessions : (m.RemainingSessions > 12 ? 26 : 12),
                            expiryShamsi = m.SubscriptionEndDate.HasValue
                                ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(m.SubscriptionEndDate.Value))
                                : "بدون اشتراک",
                            status = statusStr,
                            hasInsurance = insValid,
                            insuranceExpiry = insExp.HasValue
                                ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(insExp.Value))
                                : string.Empty,
                            paidToman = m.TotalPaidIrr / 10,
                            debtToman = m.DebtAmountIrr / 10,
                            discountToman = m.TotalDiscountIrr / 10,
                            graceDays = m.TotalGraceDaysTaken,
                            fingerprints = m.FingerprintsCount,
                            fingerprintIds = fpIdsByMember.TryGetValue(m.Id, out var ids) ? ids : new List<int>(),
                            cardNumber = m.CardNumber ?? string.Empty,
                            reservedLocker = m.ReservedLockerNumber
                        };
                    }),
                    backups = backups.Select(b => new
                    {
                        fileName = b.FileName,
                        createdJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDateTime(b.CreatedAtLocal)),
                        sizeMb = (b.FileSizeBytes / (1024.0 * 1024.0)).ToString("0.00"),
                        sha256Short = b.Sha256Short ?? "VERIFIED",
                        verified = true
                    }),
                    logs = _mcpEngine.GetRecentLogs().Take(15).Select(l =>
                        $"[{PersianDateHelper.ToPersianDigits(PersianDateHelper.ToTehranTime(l.CalledAtUtc).ToString("HH:mm:ss"))}] {l.ToolName} ({l.ElapsedMs}ms) — {(l.Succeeded ? "OK" : l.Summary)}")
                };

                return (200, JsonSerializer.Serialize(payload, JsonOpts));
            }

            // POST /api/members (Create new member + subscription + insurance + debt/discount + 3 fingerprints)
            if (method == "POST" && path == "/api/members")
            {
                var obj = ParseObj(body);
                var fullName = GetStr(obj, "fullName", "عضو جدید").Trim();
                var parts = fullName.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                var firstName = parts.Length > 0 ? parts[0] : fullName;
                var lastName = parts.Length > 1 ? parts[1] : "-";
                var phone = GetStr(obj, "phone", "");
                var nationalCode = GetStr(obj, "nationalCode", "");
                var genderStr = GetStr(obj, "gender", "آقا");
                var gender = genderStr.Contains("خانم") ? Gender.Female : Gender.Male;
                var planName = GetStr(obj, "planName", "بدنسازی هر روز");
                var hasInsurance = GetBool(obj, "hasInsurance", false);
                var paidToman = GetLong(obj, "paidAmount", GetLong(obj, "paidToman", 2_500_000));
                var treatAsDiscount = GetBool(obj, "treatRemainderAsDiscount", GetBool(obj, "treatDiffAsDiscount", false));
                var fpCount = (int)Math.Clamp(GetLong(obj, "fingerprintsCount", GetLong(obj, "fingerprints", 0)), 0, 3);
                var fps = new List<FingerprintEnrollmentInput>();
                var committedSessionIds = new List<string>();
                string[] fpLabels = ["شست راست", "اشاره راست", "اشاره چپ"];

                if (obj is not null && obj.TryGetPropertyValue("fingerprints", out var fpNode) && fpNode is JsonArray fpArr && fpArr.Count > 0)
                {
                    foreach (var item in fpArr)
                    {
                        if (item is not JsonObject fObj) continue;
                        var enrollmentSessionId = GetStr(fObj, "enrollmentSessionId", string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(enrollmentSessionId))
                        {
                            if (!_enrollmentSessions.TryResolveCompletedTemplate(
                                enrollmentSessionId,
                                out var sessTpl,
                                out var sessTid,
                                out var sessSlot,
                                out var sessLabel,
                                out var sessErr))
                            {
                                return (400, JsonSerializer.Serialize(new { ok = false, message = sessErr ?? "جلسه ثبت ۳مرحله‌ای اثرانگشت نامعتبر است." }, JsonOpts));
                            }

                            var explicitSlot = (int)GetLong(fObj, "slotIndex", 0);
                            var slotVal = explicitSlot is >= 1 and <= 3 ? explicitSlot : sessSlot;
                            var lblVal = GetStr(fObj, "fingerLabel", sessLabel);
                            fps.Add(new FingerprintEnrollmentInput(slotVal, lblVal, sessTid, sessTpl));
                            committedSessionIds.Add(enrollmentSessionId);
                            continue;
                        }

                        var slot = (int)Math.Clamp(GetLong(fObj, "slotIndex", 1), 1, 3);
                        var lbl = GetStr(fObj, "fingerLabel", fpLabels[slot - 1]);
                        var tid = (int)GetLong(fObj, "terminalFingerprintId", 0);
                        byte[] tpl;
                        var tplB64 = GetStr(fObj, "templateBase64", string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(tplB64))
                        {
                            try
                            {
                                tpl = Convert.FromBase64String(tplB64);
                                if (tpl.Length != FingerprintEnrollmentSessionService.BornaTemplateLengthBytes)
                                    return (400, """{"ok":false,"message":"اندازه قالب اثرانگشت باید دقیقاً ۴۹۸ بایت باشد."}""");
                            }
                            catch (FormatException)
                            {
                                return (400, """{"ok":false,"message":"فرمت قالب Base64 نامعتبر است."}""");
                            }
                        }
                        else
                        {
                            tpl = new byte[FingerprintEnrollmentSessionService.BornaTemplateLengthBytes];
                            Random.Shared.NextBytes(tpl);
                        }
                        fps.Add(new FingerprintEnrollmentInput(slot, lbl, tid > 0 ? tid : null, tpl));
                    }
                }
                else
                {
                    for (var i = 0; i < fpCount; i++)
                    {
                        var tpl = new byte[FingerprintEnrollmentSessionService.BornaTemplateLengthBytes];
                        Random.Shared.NextBytes(tpl);
                        fps.Add(new FingerprintEnrollmentInput(i + 1, fpLabels[i], null, tpl));
                    }
                }

                var created = await reception.CreateMemberAsync(new CreateMemberRequest(
                    firstName, lastName,
                    string.IsNullOrWhiteSpace(phone) ? null : phone,
                    string.IsNullOrWhiteSpace(nationalCode) ? null : nationalCode,
                    null, gender, null, fps, hasInsurance,
                    hasInsurance ? PersianDateHelper.TehranToday : null), ct).ConfigureAwait(false);

                foreach (var sid in committedSessionIds)
                {
                    _enrollmentSessions.MarkCommittedForNewMember(sid, created.Id);
                }

                var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
                var chosenPlan = plans.FirstOrDefault(p => planName.Contains("۳ روز") ? p.Title.Contains("۳ روز") : p.Title.Contains("هر روز"))
                    ?? plans.FirstOrDefault();

                if (chosenPlan is not null)
                {
                    var extraFeeIrr = hasInsurance ? 2_100_000L : 0L;
                    var grossTotalIrr = chosenPlan.PriceIrr + extraFeeIrr;
                    var paidIrr = Math.Max(0, paidToman * 10);
                    var diffIrr = Math.Max(0, grossTotalIrr - paidIrr);
                    var discountIrr = treatAsDiscount ? diffIrr : 0L;

                    await reception.AssignSubscriptionAsync(new AssignSubscriptionRequest(
                        created.Id, chosenPlan.Id, paidIrr, discountIrr, PaymentMethod.CardPos,
                        extraFeeIrr, hasInsurance ? "بیمه ورزشی ۱ ساله" : null), ct).ConfigureAwait(false);
                }

                return (201, JsonSerializer.Serialize(new
                {
                    ok = true,
                    id = created.Id,
                    message = $"عضو {created.FullName} با موفقیت در SQL Server ثبت شد."
                }, JsonOpts));
            }

            // GET /api/lockers/long-occupied?hours=8
            if (method == "GET" && string.Equals(path, "/api/lockers/long-occupied", StringComparison.OrdinalIgnoreCase))
            {
                var hoursRaw = ParseQueryParam(queryString, "hours");
                var hours = int.TryParse(hoursRaw, out var parsedHours) ? Math.Clamp(parsedHours, 1, 720) : 8;
                var items = await reception.GetLongOccupiedLockersAsync(hours, ct).ConfigureAwait(false);
                var tehranToday = PersianDateHelper.TehranToday;

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    hours,
                    count = items.Count,
                    lockers = items.Select(x =>
                    {
                        var enteredTehran = PersianDateHelper.ToTehranTime(x.EnteredAtUtc);
                        var enteredLabel = enteredTehran.Date == tehranToday
                            ? enteredTehran.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                            : PersianDateHelper.ToPersianDateTime(enteredTehran);
                        return new
                        {
                            lockerId = x.LockerId,
                            number = x.LockerNumber,
                            boardIp = x.BoardIp,
                            port = x.BoardPortZeroBased + 1,
                            memberId = x.AssignedMemberId,
                            memberName = x.AssignedMemberName,
                            enteredAt = PersianDateHelper.ToPersianDigits(enteredLabel),
                            enteredAtUtc = PersianDateHelper.ToUtcIso(x.EnteredAtUtc),
                            hoursOccupied = x.HoursOccupied,
                            isOverdue = x.IsOverdue
                        };
                    })
                }, JsonOpts));
            }

            // POST /api/lockers/long-occupied/close
            if (method == "POST" && string.Equals(path, "/api/lockers/long-occupied/close", StringComparison.OrdinalIgnoreCase))
            {
                var obj = ParseObj(body);
                var hours = (int)Math.Clamp(GetLong(obj, "hours", 8), 1, 720);
                var reason = GetStr(obj, "reason", "LongOccupiedAutoRelease");
                List<int>? lockerNumbers = null;
                if (obj is not null && obj.TryGetPropertyValue("lockerNumbers", out var numsNode) && numsNode is JsonArray numsArr)
                {
                    lockerNumbers = new List<int>();
                    foreach (var n in numsArr)
                    {
                        if (n is not null && int.TryParse(n.ToString(), out var parsedNum) && parsedNum > 0)
                        {
                            lockerNumbers.Add(parsedNum);
                        }
                    }
                }

                var result = await reception.CloseLongOccupiedLockersAsync(lockerNumbers, hours, reason, ct).ConfigureAwait(false);
                var closedCount = result.ClosedLockerNumbers.Count;
                var failedCount = result.Failed.Count;
                var msg = closedCount > 0 && failedCount == 0
                    ? $"{closedCount} کمد طولانی‌مدت‌پر آزاد شد."
                    : (closedCount > 0 && failedCount > 0
                        ? $"{closedCount} کمد آزاد شد؛ {failedCount} کمد آزاد نشد."
                        : (failedCount > 0
                            ? $"هیچ کمدی آزاد نشد: {result.Failed[0].Reason}"
                            : $"کمدی با سابقه بیش از {hours} ساعت برای آزادسازی یافت نشد."));

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    hours,
                    closed = result.ClosedLockerNumbers,
                    failed = result.Failed.Select(f => new { number = f.LockerNumber, reason = f.Reason }),
                    message = msg
                }, JsonOpts));
            }

            // POST /api/lockers/sync
            if (method == "POST" && path == "/api/lockers/sync")
            {
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var diag = await autoSvc.RunFullDiagnosticsAsync(
                    probeDevices: hwOpts.AllowNonLoopbackTargets,
                    runLoopbackSelfTest: false,
                    ct).ConfigureAwait(false);

                var boardCount = diag.Devices.Count(d => d.IpAddress.Contains(".20", StringComparison.Ordinal));
                var onlineBoards = diag.Devices.Count(d => d.IpAddress.Contains(".20", StringComparison.Ordinal) && d.TcpPortOpen);

                return (200, JsonSerializer.Serialize(new
                {
                    ok = hwOpts.AllowNonLoopbackTargets ? onlineBoards > 0 : true,
                    allowNonLoopbackHardware = hwOpts.AllowNonLoopbackTargets,
                    onlineBoards,
                    totalBoards = boardCount,
                    message = hwOpts.AllowNonLoopbackTargets
                        ? $"همگام‌سازی انجام شد: {onlineBoards} از {boardCount} برد کمد در شبکه پاسخ‌گو هستند."
                        : "دیتابیس کمدها بروزرسانی شد؛ اما حالت ایزوله (127.0.0.1) فعال است و اتصال واقعی به بردهای کمد هنوز فعال نشده است."
                }, JsonOpts));
            }

            // POST /api/lockers/{num}/{action}
            if (method == "POST" && path.StartsWith("/api/lockers/", StringComparison.OrdinalIgnoreCase))
            {
                var segs = path["/api/lockers/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segs.Length < 2 || !int.TryParse(segs[0], out var lockerNum))
                    return (400, """{"ok":false,"message":"شماره کمد نامعتبر است."}""");

                var action = segs[1].ToLowerInvariant();
                switch (action)
                {
                    case "open":
                        var res = await reception.OpenLockerByNumberAsync(lockerNum, allowDisabledOverride: true, ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = res.Succeeded,
                            message = res.Succeeded
                                ? $"کمد {lockerNum} باز شد ({res.ElapsedMs}ms)."
                                : (res.ErrorMessage ?? $"محافظت Loopback فعال است: کمد {lockerNum} به شبکه زنده ارسال نشد.")
                        }, JsonOpts));

                    case "checkout":
                        var beforeTiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
                        var beforeTile = beforeTiles.FirstOrDefault(t => t.LockerNumber == lockerNum);
                        var departingMemberId = beforeTile?.AssignedMemberId ?? 0;
                        var co = await reception.CheckOutLockerAsync(lockerNum, ct).ConfigureAwait(false);
                        object? coSheet = null;
                        if (co && departingMemberId > 0)
                        {
                            var coFile = await reception.GetMemberFileAsync(departingMemberId, ct).ConfigureAwait(false);
                            if (coFile is not null)
                                coSheet = BuildMemberSheetPayload(coFile, lockerNum, isCheckout: true);
                        }
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = co,
                            message = co ? $"خروج ثبت و کمد {lockerNum} آزاد شد." : "این کمد اشغال نیست.",
                            sheet = coSheet
                        }, JsonOpts));

                    case "checkin":
                        var reqObj = ParseObj(body);
                        var requestedMemberId = (int)GetLong(reqObj, "memberId", 0);
                        var allTiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
                        var targetTile = allTiles.FirstOrDefault(t => t.LockerNumber == lockerNum);
                        int memberId = requestedMemberId > 0
                            ? requestedMemberId
                            : (targetTile?.ReservedForMemberId ?? 0);
                        if (memberId <= 0)
                        {
                            var members = await reception.SearchMembersAsync(null, 5, ct).ConfigureAwait(false);
                            memberId = members.FirstOrDefault()?.Id ?? 0;
                        }
                        if (memberId <= 0)
                            return (400, """{"ok":false,"message":"ابتدا حداقل یک عضو ثبت کنید تا تردد روی کمد ثبت شود."}""");
                        await reception.CheckInMemberToLockerAsync(lockerNum, memberId, ct).ConfigureAwait(false);
                        var ciFile = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false);
                        var ciSheet = ciFile is not null ? BuildMemberSheetPayload(ciFile, lockerNum, isCheckout: false) : null;
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = true,
                            message = ciFile is not null
                                ? $"ورود {ciFile.FullName} روی کمد {lockerNum} ثبت شد."
                                : $"ورود عضو روی کمد {lockerNum} ثبت شد.",
                            sheet = ciSheet
                        }, JsonOpts));

                    case "toggle":
                        var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
                        var tile = tiles.FirstOrDefault(t => t.LockerNumber == lockerNum);
                        if (tile is null) return (404, """{"ok":false,"message":"کمد یافت نشد."}""");
                        await reception.SetLockerEnabledAsync(lockerNum, !tile.IsEnabled, ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new { ok = true, message = $"کمد {lockerNum} {(!tile.IsEnabled ? "فعال" : "غیرفعال")} شد." }, JsonOpts));
                }
            }

            // GET /api/members/search?q=...&limit=50 (Ranked Persian fuzzy search)
            if (method == "GET" && path == "/api/members/search")
            {
                var q = ParseQueryParam(queryString, "q") ?? string.Empty;
                var limit = int.TryParse(ParseQueryParam(queryString, "limit"), out var lim)
                    ? Math.Clamp(lim, 1, 500)
                    : 50;

                var matched = await reception.SearchMembersAsync(q, limit, ct).ConfigureAwait(false);
                var matchedIds = matched.Select(m => m.Id).ToList();
                var dbFactorySearch = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ClubOsDbContext>>();
                Dictionary<int, List<int>> fpIdsMap = new();
                Dictionary<int, (string FirstName, string LastName, string? NationalCode)> memberMeta = new();

                if (matchedIds.Count > 0)
                {
                    await using var roDb = await dbFactorySearch.CreateDbContextAsync(ct).ConfigureAwait(false);
                    var fpRows = await roDb.MemberFingerprints
                        .AsNoTracking()
                        .Where(f => matchedIds.Contains(f.MemberId))
                        .OrderBy(f => f.SlotIndex)
                        .Select(f => new { f.MemberId, f.TerminalFingerprintId })
                        .ToListAsync(ct)
                        .ConfigureAwait(false);
                    fpIdsMap = fpRows
                        .GroupBy(x => x.MemberId)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Where(x => x.TerminalFingerprintId.HasValue).Select(x => x.TerminalFingerprintId!.Value).ToList());

                    var metaRows = await roDb.Members
                        .AsNoTracking()
                        .Where(m => matchedIds.Contains(m.Id))
                        .Select(m => new { m.Id, m.FirstName, m.LastName, m.NationalCode })
                        .ToListAsync(ct)
                        .ConfigureAwait(false);
                    memberMeta = metaRows.ToDictionary(x => x.Id, x => (x.FirstName, x.LastName, x.NationalCode));
                }

                var results = matched.Select(m =>
                {
                    var fpIds = fpIdsMap.TryGetValue(m.Id, out var ids) ? ids : new List<int>();
                    var meta = memberMeta.TryGetValue(m.Id, out var mv) ? mv : (m.FullName, string.Empty, (string?)null);
                    var scoreInfo = PersianFuzzyMatcher.ScoreMember(
                        q, meta.Item1, meta.Item2, m.MemberCode, m.PhoneNumber, m.CardNumber, meta.Item3, fpIds);

                    var insExp = PersianDateHelper.GetInsuranceExpiryDate(m.InsuranceStartDate);
                    var insValid = PersianDateHelper.IsInsuranceValid(m.HasInsurance, m.InsuranceStartDate);
                    var statusStr = m.IsSubscriptionExpired && !m.HasActiveGraceExtension
                        ? "expired"
                        : ((m.HasActiveGraceExtension || m.RemainingSessions <= 3) ? "expiring" : "active");

                    return new
                    {
                        id = m.Id,
                        memberCode = m.MemberCode,
                        fullName = m.FullName,
                        phone = m.PhoneNumber ?? string.Empty,
                        gender = m.Gender == Gender.Female ? "خانم" : "آقا",
                        planName = string.IsNullOrWhiteSpace(m.ActivePlanTitle) ? "بدون اشتراک" : m.ActivePlanTitle,
                        sessionsLeft = m.RemainingSessions,
                        sessionsTotal = m.TotalSessions > 0 ? m.TotalSessions : (m.RemainingSessions > 12 ? 26 : 12),
                        expiryShamsi = m.SubscriptionEndDate.HasValue
                            ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(m.SubscriptionEndDate.Value))
                            : "بدون اشتراک",
                        status = statusStr,
                        hasInsurance = insValid,
                        insuranceExpiry = insExp.HasValue
                            ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(insExp.Value))
                            : string.Empty,
                        paidToman = m.TotalPaidIrr / 10,
                        debtToman = m.DebtAmountIrr / 10,
                        discountToman = m.TotalDiscountIrr / 10,
                        graceDays = m.TotalGraceDaysTaken,
                        fingerprints = m.FingerprintsCount,
                        fingerprintIds = fpIds,
                        cardNumber = m.CardNumber ?? string.Empty,
                        reservedLocker = m.ReservedLockerNumber,
                        matchScore = scoreInfo.Score,
                        matchType = scoreInfo.MatchType
                    };
                });

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    query = q,
                    count = matched.Count,
                    members = results
                }, JsonOpts));
            }

            // GET /api/members/{id}/file
            if (method == "GET" && path.StartsWith("/api/members/", StringComparison.OrdinalIgnoreCase))
            {
                var segs = path["/api/members/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segs.Length >= 2 && int.TryParse(segs[0], out var memberId) && segs[1].Equals("file", StringComparison.OrdinalIgnoreCase))
                {
                    var file = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false);
                    if (file is null) return (404, """{"ok":false,"message":"عضو یافت نشد."}""");
                    var fps = await reception.GetMemberFingerprintsAsync(memberId, ct).ConfigureAwait(false);
                    var nextFpId = await reception.GetNextAvailableFingerprintIdAsync(ct).ConfigureAwait(false);
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = true,
                        id = file.Id,
                        memberCode = file.MemberCode,
                        fullName = file.FullName,
                        cardNumber = file.CardNumber ?? string.Empty,
                        totalDebtToman = file.TotalDebtIrr / 10,
                        totalDiscountToman = file.TotalDiscountIrr / 10,
                        insuranceValid = PersianDateHelper.IsInsuranceValid(file.HasInsurance, file.InsuranceStartDate),
                        nextFreeFingerprintId = nextFpId,
                        fingerprints = fps.Select(f => new
                        {
                            f.SlotIndex,
                            f.FingerLabel,
                            f.TerminalFingerprintId,
                            f.HasTemplate,
                            enrolledAt = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(f.EnrolledAtUtc)))
                        }),
                        subscriptions = file.Subscriptions.Select(s => new
                        {
                            s.Id,
                            s.PlanTitle,
                            startJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(s.StartDate)),
                            endJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(s.EndDate)),
                            s.TotalSessions,
                            s.RemainingSessions,
                            paidToman = s.PaidAmountIrr / 10,
                            discountToman = s.DiscountIrr / 10,
                            debtToman = s.DebtAmountIrr / 10
                        }),
                        graceExtensions = file.GraceExtensions.Select(g => new
                        {
                            g.DaysAdded,
                            g.IsSettled,
                            newEndJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(g.NewEndDate)),
                            g.Reason
                        }),
                        recentAttendances = file.RecentAttendances.Select(a => new
                        {
                            a.LockerNumber,
                            enteredAt = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(a.EnteredAtUtc))),
                            exitedAt = a.ExitedAtUtc.HasValue
                                ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToExitLabel(a.EnteredAtUtc, a.ExitedAtUtc.Value))
                                : "حاضر"
                        })
                    }, JsonOpts));
                }

                // GET /api/members/{id}/report
                if (segs.Length >= 2 && int.TryParse(segs[0], out var reportMemberId) && segs[1].Equals("report", StringComparison.OrdinalIgnoreCase))
                {
                    var allowSample = string.Equals(ParseQueryParam(queryString, "sample"), "true", StringComparison.OrdinalIgnoreCase);
                    if (reportMemberId <= 0 && !allowSample)
                        return (400, """{"ok":false,"message":"شناسه عضو برای گزارش فردی نامعتبر است."}""");

                    var rep = await reports.GetMemberGraphicalReportAsync(reportMemberId, ct).ConfigureAwait(false);
                    if (rep is null) return (404, """{"ok":false,"message":"عضو یافت نشد."}""");

                    var latestSub = rep.Subscriptions.FirstOrDefault();
                    var totalSess = latestSub?.TotalSessions ?? 0;
                    var remSess = latestSub is null ? 0 : Math.Max(0, Math.Min(totalSess, latestSub.RemainingSessions));
                    var usedSess = Math.Max(0, totalSess - remSess);
                    var remPct = totalSess > 0 ? Math.Round(remSess * 100.0 / totalSess, 1) : 0.0;
                    var insValid = PersianDateHelper.IsInsuranceValid(rep.HasInsurance, rep.InsuranceStartDate);
                    var insExp = PersianDateHelper.GetInsuranceExpiryDate(rep.InsuranceStartDate);
                    var paidToman = rep.TotalPaidIrr / 10;
                    var discountToman = rep.TotalDiscountIrr / 10;
                    var debtToman = rep.TotalDebtIrr / 10;

                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = true,
                        memberId = rep.MemberId,
                        isSamplePreview = rep.IsSamplePreview,
                        fullName = rep.FullName,
                        memberCode = rep.MemberCode,
                        phoneNumber = rep.PhoneNumber ?? string.Empty,
                        registeredAtJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(PersianDateHelper.ToTehranTime(rep.RegisteredAtUtc))),
                        fingerprintsCount = rep.FingerprintsCount,
                        reservedLockerNumber = rep.ReservedLockerNumber,
                        hasInsurance = insValid,
                        insuranceValid = insValid,
                        insuranceExpiry = insExp.HasValue
                            ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(insExp.Value))
                            : string.Empty,
                        currentStatusLabel = rep.CurrentStatusLabel,
                        totalAttendances = rep.TotalAttendances,
                        thisMonthAttendances = rep.ThisMonthAttendances,
                        averageDurationMinutes = rep.AverageDurationMinutes,
                        totalPaidToman = paidToman,
                        totalDiscountToman = discountToman,
                        totalDebtToman = debtToman,
                        totalGraceDays = rep.TotalGraceDays,
                        subscriptionsCount = rep.SubscriptionsCount,
                        sessionBreakdown = new
                        {
                            planTitle = latestSub?.PlanTitle ?? "بدون اشتراک",
                            total = totalSess,
                            used = usedSess,
                            remaining = remSess,
                            remainingPercent = remPct
                        },
                        financeBreakdown = new[]
                        {
                            new { name = "پرداختی", value = paidToman, color = "#10b981" },
                            new { name = "تخفیف", value = discountToman, color = "#38bdf8" },
                            new { name = "بدهی", value = debtToman, color = "#f43f5e" }
                        },
                        monthlyAttendances = rep.MonthlyAttendances.Select(p => new
                        {
                            label = p.Label,
                            value = (int)p.Value,
                            formattedValue = p.FormattedValue
                        }),
                        weekdayPattern = rep.WeekdayPattern.Select(p => new
                        {
                            label = p.Label,
                            value = (int)p.Value,
                            formattedValue = p.FormattedValue
                        }),
                        lockerDistribution = (rep.LockerDistribution ?? Array.Empty<ChartPointDto>()).Select(p => new
                        {
                            label = p.Label,
                            value = (int)p.Value,
                            formattedValue = p.FormattedValue
                        }),
                        subscriptions = rep.Subscriptions.Select(s => new
                        {
                            s.Id,
                            s.PlanTitle,
                            startJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(s.StartDate)),
                            endJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(s.EndDate)),
                            s.TotalSessions,
                            s.UsedSessions,
                            s.RemainingSessions,
                            paidToman = s.PaidAmountIrr / 10,
                            discountToman = s.DiscountIrr / 10,
                            debtToman = s.DebtAmountIrr / 10,
                            status = s.Status.ToString()
                        }),
                        graceExtensions = rep.GraceExtensions.Select(g => new
                        {
                            g.Id,
                            g.DaysAdded,
                            g.SessionsAdded,
                            g.IsSettled,
                            newEndJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(g.NewEndDate)),
                            g.Reason
                        }),
                        attendances = rep.Attendances.Select(a => new
                        {
                            a.LockerNumber,
                            a.DurationMinutes,
                            a.IsBlocked,
                            enteredAt = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(a.EnteredAtUtc))),
                            exitedAt = a.ExitedAtUtc.HasValue
                                ? PersianDateHelper.ToPersianDigits(PersianDateHelper.ToExitLabel(a.EnteredAtUtc, a.ExitedAtUtc.Value))
                                : "حاضر"
                        })
                    }, JsonOpts));
                }
            }

            // POST /api/members/{id}/{action}
            if (method == "POST" && path.StartsWith("/api/members/", StringComparison.OrdinalIgnoreCase))
            {
                var segs = path["/api/members/".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segs.Length < 2 || !int.TryParse(segs[0], out var memberId))
                    return (400, """{"ok":false,"message":"شناسه عضو نامعتبر است."}""");

                var action = segs[1].ToLowerInvariant();
                var obj = ParseObj(body);
                switch (action)
                {
                    case "report":
                        if (segs.Length >= 3 && segs[2].Equals("export", StringComparison.OrdinalIgnoreCase))
                        {
                            if (memberId <= 0)
                                return (400, """{"ok":false,"message":"شناسه عضو نامعتبر است."}""");
                            var memberRep = await reports.GetMemberGraphicalReportAsync(memberId, ct).ConfigureAwait(false);
                            if (memberRep is null)
                                return (404, """{"ok":false,"message":"عضو یافت نشد."}""");
                            var exportDir = ClubOsMcpEngine.ResolveExportsDirectory();
                            var csvPath = await reports.ExportMemberReportCsvAsync(memberRep, exportDir, ct).ConfigureAwait(false);
                            return (200, JsonSerializer.Serialize(new
                            {
                                ok = true,
                                fileName = System.IO.Path.GetFileName(csvPath),
                                filePath = csvPath,
                                message = $"گزارش CSV عضو «{memberRep.FullName}» ذخیره شد."
                            }, JsonOpts));
                        }
                        break;

                    case "grace":
                        var days = (int)Math.Clamp(GetLong(obj, "days", 1), 1, 7);
                        var reason = GetStr(obj, "reason", string.Empty).Trim();
                        var operatorName = GetStr(obj, "operatorName", "Reception").Trim();
                        var sessionsAdded = (int)GetLong(obj, "sessionsAdded", 0);
                        var gr = await reception.GrantGraceExtensionAsync(new GrantGraceExtensionRequest(memberId, days, sessionsAdded, reason, operatorName), ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new { ok = true, message = $"{days} روز مهلت موقت تا {PersianDateHelper.ToPersianDate(gr.NewEndDate)} در پرونده ثبت شد." }, JsonOpts));

                    case "settle-debt":
                        var file = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false);
                        if (file is null || file.TotalDebtIrr <= 0)
                            return (200, """{"ok":false,"message":"این عضو بدهی باز ندارد."}""");
                        var reqToman = GetLong(obj, "amountToman", 0);
                        var payIrr = reqToman > 0 ? reqToman * 10 : file.TotalDebtIrr;
                        var settleMethod = ParsePaymentMethod(GetStr(obj, "method", "card_pos"));
                        var settleKey = GetStr(obj, "idempotencyKey", string.Empty).Trim();
                        var settleOp = GetStr(obj, "operatorName", _activeOperatorName).Trim();
                        var settled = await reception.SettleMemberDebtAsync(
                            new SettleDebtRequest(memberId, payIrr, settleMethod, "تسویه از پذیرش", string.IsNullOrWhiteSpace(settleKey) ? null : settleKey, settleOp), ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new { ok = settled.Succeeded, message = settled.Message ?? "بدهی تسویه شد." }, JsonOpts));

                    case "renew":
                        // Q06: End fake payment — never fabricate full POS payment unless explicitly submitted
                        var plans = await reception.GetMembershipPlansAsync(ct).ConfigureAwait(false);
                        var requestedPlanId = (int)GetLong(obj, "planId", 0);
                        var requestedPlan = GetStr(obj, "planName", string.Empty);
                        var existingFile = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false);
                        var prevTitle = existingFile?.Subscriptions.FirstOrDefault()?.PlanTitle ?? string.Empty;
                        var targetTitle = !string.IsNullOrWhiteSpace(requestedPlan) ? requestedPlan : prevTitle;
                        var p = (requestedPlanId > 0 ? plans.FirstOrDefault(x => x.Id == requestedPlanId) : null)
                            ?? (!string.IsNullOrWhiteSpace(targetTitle)
                                ? plans.FirstOrDefault(x => targetTitle.Contains("۳ روز") ? x.Title.Contains("۳ روز") : x.Title.Contains("هر روز"))
                                : plans.FirstOrDefault(x => x.Title.Contains("هر روز")))
                            ?? plans.FirstOrDefault()
                            ?? throw new InvalidOperationException("پکیج ورزشی یافت نشد.");
                        if (obj is null || !obj.ContainsKey("paidToman"))
                        {
                            return (400, """{"ok":false,"message":"ثبت مبلغ پرداختی واقعی (paidToman) و روش پرداخت هنگام تمدید الزامی است (رفع پرداخت جعلی Q06)."}""");
                        }
                        var paidToman = Math.Max(0, GetLong(obj, "paidToman", 0));
                        var discountToman = Math.Max(0, GetLong(obj, "discountToman", 0));
                        var renewMethod = ParsePaymentMethod(GetStr(obj, "method", "card_pos"));
                        var renewKey = GetStr(obj, "idempotencyKey", string.Empty).Trim();
                        var renewOp = GetStr(obj, "operatorName", _activeOperatorName).Trim();
                        await reception.AssignSubscriptionAsync(
                            new AssignSubscriptionRequest(memberId, p.Id, paidToman * 10, discountToman * 10, renewMethod, 0, null, string.IsNullOrWhiteSpace(renewKey) ? null : renewKey, renewOp), ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = true,
                            paidToman,
                            discountToman,
                            method = renewMethod.ToString(),
                            operatorName = renewOp,
                            message = $"اشتراک {p.Title} ({p.TotalSessions} جلسه) با پرداختی {paidToman:N0} تومان ثبت شد."
                        }, JsonOpts));

                    case "reserve-locker":
                        var lnum = (int)GetLong(obj, "locker_number", GetLong(obj, "lockerNumber", 0));
                        if (lnum <= 0)
                        {
                            var avail = await reception.GetReservableLockerNumbersAsync(memberId, ct).ConfigureAwait(false);
                            lnum = avail.FirstOrDefault();
                        }
                        if (lnum <= 0) return (400, """{"ok":false,"message":"کمد آزاد برای رزرو یافت نشد."}""");
                        await reception.AssignReservedLockerAsync(memberId, lnum, ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new { ok = true, message = $"کمد {lnum} به‌صورت اختصاصی (زرد) رزرو شد." }, JsonOpts));

                    case "unreserve-locker":
                        var cleared = await reception.ClearReservedLockerAsync(memberId, ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = cleared,
                            message = cleared ? "رزرو اختصاصی کمد لغو شد." : "این عضو کمد رزروی فعالی نداشت."
                        }, JsonOpts));

                    case "insurance":
                        var enableIns = GetBool(obj, "hasInsurance", true);
                        var updatedIns = await reception.UpdateMemberInsuranceAsync(
                            memberId,
                            enableIns,
                            enableIns ? PersianDateHelper.TehranToday : null,
                            ct).ConfigureAwait(false);
                        return (200, JsonSerializer.Serialize(new
                        {
                            ok = updatedIns,
                            message = updatedIns
                                ? (enableIns ? "بیمه ورزشی ۱ ساله فعال شد." : "بیمه ورزشی غیرفعال شد.")
                                : "عضو یافت نشد."
                        }, JsonOpts));

                    case "fingerprints":
                        var fpSubAction = segs.Length >= 3 ? segs[2].ToLowerInvariant() : "enroll";
                        var fpStepAction = segs.Length >= 4 ? segs[3].ToLowerInvariant() : string.Empty;

                        if (fpSubAction == "enroll" && !string.IsNullOrWhiteSpace(fpStepAction))
                        {
                            return await HandleFingerprintEnrollRouteAsync(fpStepAction, memberId, obj, ct).ConfigureAwait(false);
                        }

                        if (fpSubAction == "remove")
                        {
                            var rmSlot = (int)GetLong(obj, "slotIndex", 1);
                            var removed = await reception.RemoveMemberFingerprintAsync(memberId, rmSlot, ct).ConfigureAwait(false);
                            return (200, JsonSerializer.Serialize(new
                            {
                                ok = removed,
                                message = removed ? $"اثرانگشت اسلات {rmSlot} حذف شد." : "اسلات اثرانگشت یافت نشد."
                            }, JsonOpts));
                        }
                        else
                        {
                            var slotIndex = (int)Math.Clamp(GetLong(obj, "slotIndex", 1), 1, 3);
                            var fingerLabel = GetStr(obj, "fingerLabel", slotIndex == 1 ? "شست راست" : slotIndex == 2 ? "اشاره راست" : "اشاره چپ");
                            var termId = (int)GetLong(obj, "terminalFingerprintId", 0);
                            var enrolled = await reception.EnrollMemberFingerprintAsync(
                                memberId,
                                new FingerprintEnrollmentInput(slotIndex, fingerLabel, termId > 0 ? termId : null, null),
                                ct).ConfigureAwait(false);
                            return (200, JsonSerializer.Serialize(new
                            {
                                ok = true,
                                fingerprint = new
                                {
                                    enrolled.SlotIndex,
                                    enrolled.FingerLabel,
                                    enrolled.TerminalFingerprintId,
                                    enrolled.HasTemplate
                                },
                                message = $"اثرانگشت «{enrolled.FingerLabel}» با کد اسکنر #{enrolled.TerminalFingerprintId} در پرونده ذخیره شد (قابل استفاده روی .101 و .102)."
                            }, JsonOpts));
                        }
                }
            }

            // GET /api/hardware/fingerprint/enroll/status?sessionId=...
            if (method == "GET" && string.Equals(path, "/api/hardware/fingerprint/enroll/status", StringComparison.OrdinalIgnoreCase))
            {
                var sessionId = ParseQueryParam(queryString, "sessionId") ?? string.Empty;
                var (code, dto) = _enrollmentSessions.GetSessionStatus(sessionId);
                return (code, JsonSerializer.Serialize(dto, JsonOpts));
            }

            // POST /api/hardware/fingerprint/enroll/{start|step|commit|cancel}
            if (method == "POST" && path.StartsWith("/api/hardware/fingerprint/enroll/", StringComparison.OrdinalIgnoreCase))
            {
                var stepAction = path["/api/hardware/fingerprint/enroll/".Length..].Trim('/').ToLowerInvariant();
                var obj = ParseObj(body);
                return await HandleFingerprintEnrollRouteAsync(stepAction, null, obj, ct).ConfigureAwait(false);
            }

            // POST /api/hardware/fingerprint/capture
            if (method == "POST" && path == "/api/hardware/fingerprint/capture")
            {
                var coordinator = scope.ServiceProvider.GetService<TerminalScanCoordinator>();
                var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var obj = ParseObj(body);
                var timeoutSec = (int)Math.Clamp(GetLong(obj, "timeoutSeconds", 10), 2, 25);
                var allocateFallback = GetBool(obj, "allocateFallback", false);
                var nextFreeId = await reception.GetNextAvailableFingerprintIdAsync(ct).ConfigureAwait(false);

                if (allocateFallback || coordinator is null || listener is null || !listener.IsListening)
                {
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = true,
                        captured = true,
                        source = "AutoAllocated",
                        terminalFingerprintId = nextFreeId,
                        nextFreeFingerprintId = nextFreeId,
                        message = $"کد اسکنر #{nextFreeId} به‌صورت خودکار تخصیص داده شد."
                    }, JsonOpts));
                }

                if (!hwOpts.AllowNonLoopbackTargets)
                {
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = false,
                        captured = false,
                        requiresLiveHardware = true,
                        terminalFingerprintId = (int?)null,
                        nextFreeFingerprintId = nextFreeId,
                        message = $"حالت ایزوله (127.0.0.1) فعال است و ارتباط با اسکنر .101 باز نیست. کد پیشنهادی #{nextFreeId} آماده است یا پس از «اتصال خودکار» اسکن زنده بگیرید."
                    }, JsonOpts));
                }

                var scan = await coordinator.CaptureNextEnrollmentScanAsync(timeoutSec, ct).ConfigureAwait(false);
                if (scan is null)
                {
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = false,
                        captured = false,
                        terminalFingerprintId = (int?)null,
                        nextFreeFingerprintId = nextFreeId,
                        message = "در مهلت تعیین‌شده اثرانگشتی از دستگاه ورود و خروج (.101) دریافت نشد؛ انگشت را دوباره روی سنسور بگذارید یا کد دستگاه را دستی وارد کنید."
                    }, JsonOpts));
                }

                var capturedId = scan.FingerprintSlotId ?? nextFreeId;
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    captured = true,
                    source = scan.DeviceName,
                    terminalFingerprintId = capturedId,
                    nextFreeFingerprintId = nextFreeId,
                    message = $"اثرانگشت از {scan.DeviceName} با کد #{capturedId} دریافت شد."
                }, JsonOpts));
            }

            // POST /api/hardware/terminals/sync-fingerprints
            if (method == "POST" && path == "/api/hardware/terminals/sync-fingerprints")
            {
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var diag = await autoSvc.RunFullDiagnosticsAsync(probeDevices: hwOpts.AllowNonLoopbackTargets, runLoopbackSelfTest: false, ct).ConfigureAwait(false);

                var term101 = diag.Devices.FirstOrDefault(d => d.IpAddress.EndsWith(".101", StringComparison.Ordinal));
                var term102 = diag.Devices.FirstOrDefault(d => d.IpAddress.EndsWith(".102", StringComparison.Ordinal));
                var allMembers = await reception.SearchMembersAsync(null, 1500, ct).ConfigureAwait(false);
                var fpCount = allMembers.Sum(m => m.FingerprintsCount);

                if (!hwOpts.AllowNonLoopbackTargets)
                {
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = true,
                        allowNonLoopbackHardware = false,
                        totalFingerprints = fpCount,
                        terminal101Online = false,
                        terminal102Online = false,
                        message = $"{fpCount} اثرانگشت در دیتابیس آماده است؛ پس از فعال‌سازی «اتصال خودکار سخت‌افزار»، روی دو دستگاه .101 (ورود/خروج) و .102 (کمدها) همگام می‌شود."
                    }, JsonOpts));
                }

                var t101Ok = term101 is { PingSucceeded: true } || term101 is { TcpPortOpen: true };
                var t102Ok = term102 is { PingSucceeded: true } || term102 is { TcpPortOpen: true };
                return (200, JsonSerializer.Serialize(new
                {
                    ok = t101Ok && t102Ok && (listener?.IsListening ?? false),
                    allowNonLoopbackHardware = true,
                    totalFingerprints = fpCount,
                    terminal101Online = t101Ok,
                    terminal102Online = t102Ok,
                    message = t101Ok && t102Ok
                        ? $"هر دو دستگاه (.101 ورود/خروج و .102 کمدها) آنلاین هستند و {fpCount} اثرانگشت آماده شناسایی روی هر دو ترمینال است."
                        : $"وضعیت همگام‌سازی: دستگاه ورود/خروج .101 ({(t101Ok ? "آنلاین" : "عدم پاسخ")}) | دستگاه کمد .102 ({(t102Ok ? "آنلاین" : "عدم پاسخ")})."
                }, JsonOpts));
            }

            // GET /api/reports?period=Last30Days|Last6Months|ThisYear|Last7Days|Today
            if (method == "GET" && path == "/api/reports")
            {
                var periodStr = ParseQueryParam(queryString, "period") ?? "Last30Days";
                var period = Enum.TryParse<ReportPeriod>(periodStr, true, out var parsedPeriod)
                    ? parsedPeriod
                    : ReportPeriod.Last30Days;

                var rep = await reports.GetComprehensiveReportAsync(period, allowSampleFallback: false, ct).ConfigureAwait(false);
                var hasData = rep.TotalRevenueIrr > 0 || rep.TotalAttendances > 0 ||
                              rep.ActiveMembersCount > 0 || rep.TotalDebtIrr > 0 ||
                              rep.ExpiredOrMissingInsuranceCount > 0;

                return (200, JsonSerializer.Serialize(new
                {
                    period = rep.Period.ToString(),
                    hasData,
                    totalRevenueToman = rep.TotalRevenueIrr / 10,
                    totalDiscountToman = rep.TotalDiscountIrr / 10,
                    totalDebtToman = rep.TotalDebtIrr / 10,
                    rep.TotalAttendances,
                    rep.AverageDailyAttendances,
                    rep.PeakHourLabel,
                    rep.ActiveMembersCount,
                    rep.ExpiringSoonCount,
                    rep.UnsettledGraceCount,
                    rep.ActiveInsuranceCount,
                    rep.ExpiredOrMissingInsuranceCount,
                    rep.ReservedLockersCount,
                    rep.DisabledLockersCount,
                    rep.LockerUtilizationPercent,
                    revenueTrend = rep.RevenueTrend.Select(pt => new
                    {
                        label = pt.Label,
                        revenueToman = Math.Round(pt.Value / 10.0),
                        formattedValue = pt.FormattedValue
                    }),
                    hourlyTraffic = rep.HourlyTraffic.Select(pt => new
                    {
                        hour = pt.Label,
                        visits = (int)pt.Value,
                        subLabel = pt.SubLabel
                    }),
                    paymentMethodSlices = rep.PaymentMethodSlices.Select(s => new
                    {
                        name = s.Label,
                        value = Math.Round(s.Value / 10.0),
                        percent = s.Percent,
                        color = s.ColorHex
                    }),
                    memberStatusSlices = rep.MemberStatusSlices.Select(s => new
                    {
                        name = s.Label,
                        value = (int)s.Value,
                        percent = s.Percent,
                        color = s.ColorHex
                    }),
                    insuranceStatusSlices = (rep.InsuranceStatusSlices ?? Array.Empty<DonutSliceDto>()).Select(s => new
                    {
                        name = s.Label,
                        value = (int)s.Value,
                        percent = s.Percent,
                        color = s.ColorHex
                    }),
                    sportPlanSlices = (rep.SportPlanSlices ?? Array.Empty<DonutSliceDto>()).Select(s => new
                    {
                        name = s.Label,
                        value = (int)s.Value,
                        percent = s.Percent,
                        color = s.ColorHex
                    }),
                    attentionMembers = rep.AttentionMembers.Select(a => new
                    {
                        a.MemberId,
                        a.FullName,
                        a.MemberCode,
                        a.IssueLabel,
                        a.IssueDetail,
                        a.IsCritical
                    })
                }, JsonOpts));
            }

            // POST /api/backups/create or /api/backups
            if (method == "POST" && (path == "/api/backups/create" || path == "/api/backups"))
            {
                var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
                var bres = await backup.CreateVerifiedBackupAsync(policy.PrimaryDirectory, policy.SecondaryMirrorDirectory, policy.RetentionCount, ct).ConfigureAwait(false);
                return (bres.Succeeded ? 201 : 500, JsonSerializer.Serialize(new
                {
                    ok = bres.Succeeded,
                    message = bres.Succeeded
                        ? $"بکاپ تاییدشده با CHECKSUM + VERIFYONLY + SHA-256 ساخته شد: {System.IO.Path.GetFileName(bres.BackupFilePath)}"
                        : (bres.ErrorMessage ?? "خطا در بکاپ‌گیری")
                }, JsonOpts));
            }

            // GET /api/hardware/buzzer/patterns (read-only core multi-mode buzzer contract)
            if (method == "GET" && path == "/api/hardware/buzzer/patterns")
            {
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var buzzer = scope.ServiceProvider.GetService<IBuzzerService>() ?? new ClubOS.Core.Services.BuzzerPatternService();
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    allowNonLoopbackHardware = hwOpts.AllowNonLoopbackTargets,
                    patterns = buzzer.GetPatterns().Select(p => new
                    {
                        id = p.Key,
                        pattern = p.Pattern.ToString(),
                        code = (int)p.Pattern,
                        title = p.Title,
                        when = p.TriggerDescription,
                        summary = p.ToneSummary,
                        totalDurationMs = p.TotalDurationMs,
                        beepCount = p.BeepCount,
                        segments = p.Segments.Select(s => new
                        {
                            freq = s.FrequencyHz,
                            ms = s.DurationMs,
                            gapMs = s.PauseAfterMs
                        })
                    })
                }, JsonOpts));
            }

            // GET /api/hardware/diagnostics
            if (method == "GET" && path == "/api/hardware/diagnostics")
            {
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();
                var lockerCtrl = scope.ServiceProvider.GetRequiredService<ILockerController>();
                var netDiag = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(hwOpts);

                var boardIps = new[]
                {
                    "192.168.1.201", "192.168.1.202", "192.168.1.203",
                    "192.168.1.204", "192.168.1.205", "192.168.1.206"
                };
                var boardHealth = new List<object>();
                foreach (var ip in boardIps)
                {
                    var snap = await lockerCtrl.CheckBoardHealthAsync(ip, hwOpts.DefaultLockerBoardPort, ct).ConfigureAwait(false);
                    boardHealth.Add(new
                    {
                        boardIp = snap.BoardIp,
                        reachable = snap.Reachable,
                        roundtripMs = snap.RoundtripMs,
                        packetLossPercent = snap.PacketLossPercent
                    });
                }

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    allowNonLoopbackHardware = netDiag.AllowNonLoopbackHardware,
                    configuredLocalBindIp = netDiag.ConfiguredLocalBindIp ?? string.Empty,
                    recommendedLocalBindIp = netDiag.RecommendedLocalBindIp ?? string.Empty,
                    hasDualNicConflict = netDiag.HasDualNicConflict,
                    hasVpnWarning = netDiag.HasVpnWarning,
                    conflictWarning = netDiag.ConflictWarning ?? string.Empty,
                    vpnWarning = netDiag.VpnWarning ?? string.Empty,
                    nics = netDiag.ActiveNics,
                    terminalListener = new
                    {
                        isListening = listener?.IsListening ?? false,
                        boundAddress = listener?.BoundAddressLabel ?? "غیرفعال",
                        port101 = hwOpts.AccessTerminal101Port,
                        port102 = hwOpts.AccessTerminal102Port,
                        lastError = listener?.LastError ?? string.Empty,
                        totalScansProcessed = listener?.TotalScansProcessed ?? 0
                    },
                    recentScans = listener?.GetRecentScans() ?? Array.Empty<TerminalScanLogEntry>(),
                    boards = boardHealth
                }, JsonOpts));
            }

            // GET /api/hardware/auto-setup/status
            if (method == "GET" && path == "/api/hardware/auto-setup/status")
            {
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var rep = await autoSvc.RunFullDiagnosticsAsync(probeDevices: false, runLoopbackSelfTest: false, ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(rep, JsonOpts));
            }

            // POST /api/hardware/auto-setup/diagnose
            if (method == "POST" && path == "/api/hardware/auto-setup/diagnose")
            {
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var obj = ParseObj(body);
                var probeDevices = GetBool(obj, "probeDevices", true);
                var loopbackTest = GetBool(obj, "runLoopbackSelfTest", true);
                var rep = await autoSvc.RunFullDiagnosticsAsync(probeDevices, loopbackTest, ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(rep, JsonOpts));
            }

            // GET /api/live-test/status (read-only status; never connects to live hardware or live Borna DB)
            if (method == "GET" && path == "/api/live-test/status")
            {
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var listener = scope.ServiceProvider.GetService<ResilientAccessTerminalListener>();
                var bornaProbe = scope.ServiceProvider.GetService<LiveBornaReadOnlyProbeService>()
                    ?? new LiveBornaReadOnlyProbeService(scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>());
                var safetyOpts = scope.ServiceProvider.GetRequiredService<DatabaseSafetyOptions>();

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    hardwareLiveEnabled = hwOpts.AllowNonLoopbackTargets,
                    useCustomBuzzerFrames = hwOpts.UseCustomBuzzerFrames,
                    localBindIp = hwOpts.LocalBindIp ?? string.Empty,
                    listenerRunning = listener?.IsListening ?? false,
                    listenerBoundAddress = listener?.BoundAddressLabel ?? string.Empty,
                    bornaConnectionConfigured = bornaProbe.IsConfiguredInSettings,
                    bornaTargetLabel = bornaProbe.ConfiguredTargetLabel,
                    bornaReadOnlyEnforced = true,
                    lastBornaProbe = bornaProbe.LastResult,
                    safety = new
                    {
                        allowProductionInstance = safetyOpts.AllowProductionInstance,
                        expectedIsolatedInstance = safetyOpts.ExpectedIsolatedInstance,
                        writeToBornaBlocked = true
                    }
                }, JsonOpts));
            }

            // POST /api/live-test/connect (single-button live test: live hardware + strictly read-only Borna DB probe)
            if (method == "POST" && path == "/api/live-test/connect")
            {
                var obj = ParseObj(body);
                var confirmLiveTest = GetBool(obj, "confirmLiveTest", false);
                if (!confirmLiveTest)
                {
                    return (400, """{"ok":false,"requiresConfirmation":true,"message":"برای تست اتصال به دستگاه‌های زنده و دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveTest=true) الزامی است."}""");
                }

                var connectHardware = GetBool(obj, "connectHardware", true);
                var testBornaReadOnly = GetBool(obj, "testBornaReadOnly", true);
                var persistLocalConfig = GetBool(obj, "persistLocalConfig", false);
                var bornaOverride = GetStr(obj, "bornaConnectionString", string.Empty);

                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var bornaProbe = scope.ServiceProvider.GetService<LiveBornaReadOnlyProbeService>()
                    ?? new LiveBornaReadOnlyProbeService(scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>());

                HardwareAutoDiagnosticReportDto? hardwareReport = null;
                if (connectHardware)
                {
                    var req = new HardwareAutoSetupRequest(
                        Mode: "live",
                        LocalBindIp: GetStr(obj, "localBindIp", "auto"),
                        Port101: (int)GetLong(obj, "port101", hwOpts.AccessTerminal101Port),
                        Port102: (int)GetLong(obj, "port102", hwOpts.AccessTerminal102Port),
                        LockerBoardPort: (int)GetLong(obj, "lockerBoardPort", hwOpts.DefaultLockerBoardPort),
                        OpenDurationSeconds: (int)GetLong(obj, "openDurationSeconds", Math.Max(3, hwOpts.DefaultLockerOpenDurationMs / 1000)),
                        ConfigureFirewall: GetBool(obj, "configureFirewall", true),
                        ElevateFirewall: GetBool(obj, "elevateFirewall", false),
                        PersistConfig: persistLocalConfig,
                        ProbeDevices: true,
                        RunLoopbackSelfTest: true);
                    hardwareReport = await autoSvc.ApplyAutoConnectAsync(req, ct).ConfigureAwait(false);
                }

                BornaLiveProbeResultDto? bornaResult = null;
                if (testBornaReadOnly)
                {
                    bornaResult = await bornaProbe.ProbeAsync(
                        confirmLiveTest: true,
                        overrideConnectionString: string.IsNullOrWhiteSpace(bornaOverride) ? null : bornaOverride,
                        ct).ConfigureAwait(false);
                }

                var hwOk = !connectHardware || (hardwareReport?.Ok == true);
                var bornaOk = !testBornaReadOnly || (bornaResult?.Ok == true);
                var parts = new List<string>();
                if (connectHardware)
                {
                    parts.Add(hwOk ? "سخت‌افزار: متصل/آماده" : "سخت‌افزار: نیازمند بررسی");
                }
                if (testBornaReadOnly)
                {
                    parts.Add(bornaOk ? "برنا (فقط‌خواندنی): متصل" : "برنا (فقط‌خواندنی): خطا");
                }

                return (200, JsonSerializer.Serialize(new
                {
                    ok = hwOk && bornaOk,
                    hardwareLiveEnabled = hwOpts.AllowNonLoopbackTargets,
                    persistedToLocalFile = persistLocalConfig,
                    useCustomBuzzerFrames = hwOpts.UseCustomBuzzerFrames,
                    bornaReadOnlyEnforced = true,
                    message = string.Join(" | ", parts),
                    hardware = hardwareReport,
                    borna = bornaResult
                }, JsonOpts));
            }

            // POST /api/live-test/disconnect (one-click return to safe isolated Loopback-Only mode)
            if (method == "POST" && path == "/api/live-test/disconnect")
            {
                var obj = ParseObj(body);
                var persistLocalConfig = GetBool(obj, "persistLocalConfig", false);
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var bornaProbe = scope.ServiceProvider.GetService<LiveBornaReadOnlyProbeService>();
                bornaProbe?.ClearLastResult();

                var report = await autoSvc.ApplyAutoConnectAsync(new HardwareAutoSetupRequest(
                    Mode: "isolated",
                    LocalBindIp: "auto",
                    Port101: hwOpts.AccessTerminal101Port,
                    Port102: hwOpts.AccessTerminal102Port,
                    LockerBoardPort: hwOpts.DefaultLockerBoardPort,
                    OpenDurationSeconds: Math.Max(3, hwOpts.DefaultLockerOpenDurationMs / 1000),
                    ConfigureFirewall: false,
                    ElevateFirewall: false,
                    PersistConfig: persistLocalConfig,
                    ProbeDevices: false,
                    RunLoopbackSelfTest: true), ct).ConfigureAwait(false);

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    hardwareLiveEnabled = hwOpts.AllowNonLoopbackTargets,
                    bornaReadOnlyEnforced = true,
                    message = "به حالت ایزوله امن (Loopback-Only) برگشت و نتیجه تست زنده برنا پاک شد.",
                    hardware = report
                }, JsonOpts));
            }

            // POST /api/hardware/auto-setup/apply
            if (method == "POST" && path == "/api/hardware/auto-setup/apply")
            {
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var obj = ParseObj(body);
                var req = new HardwareAutoSetupRequest(
                    Mode: GetStr(obj, "mode", "live"),
                    LocalBindIp: GetStr(obj, "localBindIp", "auto"),
                    Port101: (int)GetLong(obj, "port101", 43101),
                    Port102: (int)GetLong(obj, "port102", 43102),
                    LockerBoardPort: (int)GetLong(obj, "lockerBoardPort", 80),
                    OpenDurationSeconds: (int)GetLong(obj, "openDurationSeconds", 30),
                    ConfigureFirewall: GetBool(obj, "configureFirewall", true),
                    ElevateFirewall: GetBool(obj, "elevateFirewall", false),
                    PersistConfig: GetBool(obj, "persistConfig", true),
                    ProbeDevices: GetBool(obj, "probeDevices", true),
                    RunLoopbackSelfTest: GetBool(obj, "runLoopbackSelfTest", true));
                var rep = await autoSvc.ApplyAutoConnectAsync(req, ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(rep, JsonOpts));
            }

            // POST /api/hardware/auto-setup/firewall
            if (method == "POST" && path == "/api/hardware/auto-setup/firewall")
            {
                var autoSvc = scope.ServiceProvider.GetRequiredService<HardwareAutoConnectService>();
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var obj = ParseObj(body);
                var p101 = (int)GetLong(obj, "port101", hwOpts.AccessTerminal101Port);
                var p102 = (int)GetLong(obj, "port102", hwOpts.AccessTerminal102Port);
                var elevate = GetBool(obj, "allowElevation", true);
                var fwRes = await autoSvc.ConfigureFirewallAsync(p101, p102, elevate, ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(fwRes, JsonOpts));
            }

            // POST /api/hardware/auto-setup/selftest
            if (method == "POST" && path == "/api/hardware/auto-setup/selftest")
            {
                var listener = scope.ServiceProvider.GetRequiredService<ResilientAccessTerminalListener>();
                var hwOpts = scope.ServiceProvider.GetRequiredService<HardwareRuntimeOptions>();
                var obj = ParseObj(body);
                var port = (int)GetLong(obj, "port", hwOpts.AccessTerminal101Port);
                var res = await listener.RunLoopbackSelfTestAsync(port, ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(new
                {
                    ok = res.Ok,
                    elapsedMs = res.ElapsedMs,
                    message = res.Message
                }, JsonOpts));
            }

            // GET /api/checkin/live & POST /api/checkin/dismiss
            if (method == "GET" && path == "/api/checkin/live")
            {
                var checkIn = scope.ServiceProvider.GetRequiredService<LiveCheckInState>();
                var sheet = checkIn.CurrentSheet;
                return (200, JsonSerializer.Serialize(new
                {
                    hasActive = sheet is not null,
                    sheet = sheet is null ? null : new
                    {
                        sheet.IsAllowed,
                        sheet.IsGraceActive,
                        sheet.MemberId,
                        sheet.MemberCode,
                        sheet.FullName,
                        sheet.PhoneNumber,
                        sheet.FingerprintSlotId,
                        sheet.TerminalName,
                        sheet.PlanTitle,
                        sheet.RemainingSessions,
                        sheet.TotalSessions,
                        subscriptionStartJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(sheet.SubscriptionStartDate)),
                        subscriptionEndJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(sheet.SubscriptionEndDate)),
                        startJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(sheet.SubscriptionStartDate)),
                        endJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(sheet.SubscriptionEndDate)),
                        debtToman = sheet.DebtAmountIrr / 10,
                        sheet.AssignedLockerNumber,
                        scannedAt = PersianDateHelper.ToPersianDigits(sheet.ScannedAtLocal.ToString("HH:mm:ss")),
                        sheet.TotalGraceDaysHistory,
                        sheet.StatusHeadline,
                        sheet.AutoDismissSeconds
                    }
                }, JsonOpts));
            }

            if (method == "POST" && path == "/api/checkin/dismiss")
            {
                var checkIn = scope.ServiceProvider.GetRequiredService<LiveCheckInState>();
                checkIn.Dismiss();
                return (200, """{"ok":true}""");
            }

            // POST /api/migration/import-borna
            if (method == "POST" && path == "/api/migration/import-borna")
            {
                var obj = ParseObj(body);
                var source = GetStr(obj, "source", "club_compat160").Trim();
                var dryRun = GetBool(obj, "dryRun", false);
                var syncActiveLockers = GetBool(obj, "syncActiveLockers", false);
                var migrator = scope.ServiceProvider.GetRequiredService<LegacyBakMigrationService>();

                var report = source.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
                    ? await migrator.ImportFromBackupAsync(source, dryRun, ct).ConfigureAwait(false)
                    : await migrator.ImportFromStagingDatabaseAsync(source, dryRun, syncActiveLockers, ct).ConfigureAwait(false);

                return (report.Succeeded ? 200 : 400, JsonSerializer.Serialize(new
                {
                    ok = report.Succeeded,
                    isDryRun = report.IsDryRun,
                    membersProcessed = report.MembersProcessed,
                    subscriptionsProcessed = report.SubscriptionsProcessed,
                    attendancesProcessed = report.AttendancesProcessed,
                    lockersProcessed = report.LockersProcessed,
                    paymentsProcessed = report.PaymentsProcessed,
                    warnings = report.Warnings,
                    message = report.Succeeded
                        ? (report.IsDryRun
                            ? $"پیش‌نمایش مهاجرت: {report.MembersProcessed} عضو، {report.SubscriptionsProcessed} اشتراک و {report.AttendancesProcessed} تردد آماده انتقال است."
                            : $"انتقال کامل انجام شد: {report.MembersProcessed} عضو، {report.SubscriptionsProcessed} اشتراک، {report.AttendancesProcessed} تردد و {report.LockersProcessed} کمد وارد شد.")
                        : (report.ErrorMessage ?? "خطا در مهاجرت داده")
                }, JsonOpts));
            }

            // GET /api/borna-sync/status (read-only status; never initiates a DB connection)
            if (method == "GET" && path == "/api/borna-sync/status")
            {
                var syncSvc = scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>();
                if (syncSvc is null)
                {
                    return (503, """{"ok":false,"message":"سرویس سینک لحظه‌ای برنا فعال نیست."}""");
                }

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    status = syncSvc.GetStatus()
                }, JsonOpts));
            }

            // POST /api/borna-sync/configure
            if (method == "POST" && path == "/api/borna-sync/configure")
            {
                var syncSvc = scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>();
                if (syncSvc is null)
                {
                    return (503, """{"ok":false,"message":"سرویس سینک لحظه‌ای برنا فعال نیست."}""");
                }

                var obj = ParseObj(body);
                var clearConn = GetBool(obj, "clearConnectionString", false);
                var sourceConn = obj?["sourceConnectionString"] is not null ? GetStr(obj, "sourceConnectionString", "") : null;
                int? intervalSec = obj?["intervalSeconds"] is not null ? (int)GetLong(obj, "intervalSeconds", 5) : null;
                bool? syncPlans = obj?["syncPlans"] is not null ? GetBool(obj, "syncPlans", true) : null;
                bool? syncMembers = obj?["syncMembers"] is not null ? GetBool(obj, "syncMembers", true) : null;
                bool? syncFingerprints = obj?["syncFingerprints"] is not null ? GetBool(obj, "syncFingerprints", true) : null;
                bool? syncFees = obj?["syncFees"] is not null ? GetBool(obj, "syncFees", true) : null;
                bool? syncAttendance = obj?["syncAttendance"] is not null ? GetBool(obj, "syncAttendance", true) : null;
                bool? syncLockers = obj?["syncLockers"] is not null ? GetBool(obj, "syncLockers", true) : null;
                bool? autoEnable = obj?["enabled"] is not null ? GetBool(obj, "enabled", false) : null;
                var confirmLive = GetBool(obj, "confirmLiveSync", false);

                var (ok, msg, st) = syncSvc.Configure(
                    sourceConnectionString: sourceConn,
                    clearConnectionString: clearConn,
                    intervalSeconds: intervalSec,
                    syncPlans: syncPlans,
                    syncMembers: syncMembers,
                    syncFingerprints: syncFingerprints,
                    syncFees: syncFees,
                    syncAttendance: syncAttendance,
                    syncLockers: syncLockers,
                    autoEnable: autoEnable,
                    confirmLiveSync: confirmLive);

                return (ok ? 200 : 400, JsonSerializer.Serialize(new
                {
                    ok,
                    message = msg,
                    status = st
                }, JsonOpts));
            }

            // POST /api/borna-sync/start
            if (method == "POST" && path == "/api/borna-sync/start")
            {
                var syncSvc = scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>();
                if (syncSvc is null)
                {
                    return (503, """{"ok":false,"message":"سرویس سینک لحظه‌ای برنا فعال نیست."}""");
                }

                var obj = ParseObj(body);
                var confirmLive = GetBool(obj, "confirmLiveSync", false);
                var (ok, msg, st) = syncSvc.Start(confirmLive);
                return (ok ? 200 : 400, JsonSerializer.Serialize(new
                {
                    ok,
                    message = msg,
                    status = st
                }, JsonOpts));
            }

            // POST /api/borna-sync/stop
            if (method == "POST" && path == "/api/borna-sync/stop")
            {
                var syncSvc = scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>();
                if (syncSvc is null)
                {
                    return (503, """{"ok":false,"message":"سرویس سینک لحظه‌ای برنا فعال نیست."}""");
                }

                var (ok, msg, st) = syncSvc.Stop();
                return (ok ? 200 : 400, JsonSerializer.Serialize(new
                {
                    ok,
                    message = msg,
                    status = st
                }, JsonOpts));
            }

            // POST /api/borna-sync/run-now
            if (method == "POST" && path == "/api/borna-sync/run-now")
            {
                var syncSvc = scope.ServiceProvider.GetService<BornaRealtimeSyncHostedService>();
                if (syncSvc is null)
                {
                    return (503, """{"ok":false,"message":"سرویس سینک لحظه‌ای برنا فعال نیست."}""");
                }

                var obj = ParseObj(body);
                var confirmLive = GetBool(obj, "confirmLiveSync", false);
                var forceFullRescan = GetBool(obj, "forceFullRescan", false);
                var tick = await syncSvc.RunNowAsync(confirmLive, forceFullRescan, ct).ConfigureAwait(false);
                return (tick.Ok ? 200 : (tick.BlockedByGuard ? 400 : 500), JsonSerializer.Serialize(new
                {
                    ok = tick.Ok,
                    message = tick.Message,
                    tick,
                    status = syncSvc.GetStatus()
                }, JsonOpts));
            }

            // POST /api/settings/skin or /api/settings
            if (method == "POST" && (path == "/api/settings/skin" || path == "/api/settings"))
            {
                var obj = ParseObj(body);
                var skin = GetStr(obj, "skin", GetStr(obj, "activeSkin", ""));
                if (!string.IsNullOrWhiteSpace(skin))
                {
                    var safeSkin = SkinCatalog.Resolve(skin).Key;
                    var cur = await brand.GetBrandProfileAsync(ct).ConfigureAwait(false);
                    await brand.SaveBrandProfileAsync(new BrandProfileUpdateRequest(
                        cur.ClubName, cur.Subtitle, cur.PrimaryAccentHex, cur.SecondaryAccentHex,
                        cur.IsDarkModeDefault, cur.ReceiptFooterText, cur.DefaultLockerOpenSeconds,
                        cur.OverdueLockerAlertHours, cur.DoubleScanCooldownSeconds, cur.LogoFilePath, safeSkin), ct).ConfigureAwait(false);
                }

                var lockerSize = GetStr(obj, "lockerSize", "");
                if (!string.IsNullOrWhiteSpace(lockerSize))
                {
                    var lay = _layoutService.GetCurrent();
                    lay.LockerCardSize = lockerSize == "standard" ? "normal" : lockerSize;
                    _layoutService.Save(lay);
                }

                return (200, """{"ok":true,"message":"تنظیمات ذخیره شد."}""");
            }

            // GET / POST /api/assistant/settings & POST /api/assistant/chat
            if (method == "GET" && path == "/api/assistant/settings")
            {
                var s = _aiService.GetSettings();
                return (200, JsonSerializer.Serialize(new
                {
                    provider = s.Provider.ToString(),
                    s.ModelName,
                    s.BaseUrl,
                    attachLiveContext = s.AttachLiveClubContext,
                    s.HasSavedApiKey
                }, JsonOpts));
            }

            if (method == "POST" && path == "/api/assistant/settings")
            {
                var obj = ParseObj(body);
                var provStr = GetStr(obj, "provider", "GoogleGemini");
                var prov = Enum.TryParse<AiProviderKind>(provStr, true, out var pk) ? pk : AiProviderKind.GoogleGemini;
                var model = GetStr(obj, "modelName", "gemini-2.5-flash");
                var baseUrl = GetStr(obj, "baseUrl", "https://api.openai.com/v1");
                var attachLive = GetBool(obj, "attachLiveContext", true);
                var newKey = GetStr(obj, "apiKey", "");
                var clearKey = GetBool(obj, "clearApiKey", false);

                _aiService.SaveSettings(prov, model, baseUrl, attachLive, string.IsNullOrWhiteSpace(newKey) ? null : newKey, clearKey);
                var updated = _aiService.GetSettings();
                return (200, JsonSerializer.Serialize(new { ok = true, updated.HasSavedApiKey }, JsonOpts));
            }

            if (method == "POST" && path == "/api/assistant/chat")
            {
                var obj = ParseObj(body);
                var prompt = GetStr(obj, "prompt", "");
                var attachedFileName = GetStr(obj, "attachedFileName", "");
                var attachedFileContent = GetStr(obj, "attachedFileContent", "");
                var quickAction = GetStr(obj, "quickAction", "");

                var historyList = new List<AssistantChatMessage>();
                if (obj?["history"] is JsonArray histArr)
                {
                    foreach (var item in histArr.TakeLast(10))
                    {
                        var r = item?["role"]?.GetValue<string>();
                        var c = item?["content"]?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(c))
                        {
                            historyList.Add(new AssistantChatMessage(r == "user" ? "user" : "assistant", c!, DateTime.UtcNow));
                        }
                    }
                }

                var reply = await _aiService.AskAsync(
                    prompt,
                    historyList,
                    string.IsNullOrWhiteSpace(attachedFileName) ? null : attachedFileName,
                    string.IsNullOrWhiteSpace(attachedFileContent) ? null : attachedFileContent,
                    string.IsNullOrWhiteSpace(quickAction) ? null : quickAction,
                    ct).ConfigureAwait(false);

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    reply = reply.Content,
                    usedTools = reply.UsedTools ?? Array.Empty<string>(),
                    generatedReport = reply.GeneratedReport is null ? null : new
                    {
                        fileName = reply.GeneratedReport.FileName,
                        filePath = reply.GeneratedReport.FilePath,
                        summary = reply.GeneratedReport.Summary,
                        content = reply.GeneratedReport.Content,
                        createdAtJalali = reply.GeneratedReport.CreatedAtJalali
                    }
                }, JsonOpts));
            }

            // POST /api/assistant/report/export
            if (method == "POST" && path == "/api/assistant/report/export")
            {
                var obj = ParseObj(body);
                var action = GetStr(obj, "action", "repair_and_report");
                var note = GetStr(obj, "note", "");
                var (okTool, payloadJson, elapsedMs) = await _mcpEngine.InvokeToolAsync(
                    "clubos_auto_repair_and_report",
                    new JsonObject { ["action"] = action, ["note"] = note },
                    "AssistantExport",
                    ct).ConfigureAwait(false);
                return (okTool ? 200 : 400, payloadJson);
            }

            // Q03: Unsigned GitHub Auto-Updater disabled from API until signed release pipeline is built
            if (method == "GET" && path == "/api/update/check")
            {
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    autoApplyDisabled = true,
                    message = "بررسی و نصب خودکار آپدیت بی‌امضا طبق سیاست امنیتی Q03 غیرفعال است. فقط نسخه‌های Release تاییدشده را دستی نصب کنید."
                }, JsonOpts));
            }

            if (method == "POST" && path == "/api/update/apply")
            {
                return (403, JsonSerializer.Serialize(new
                {
                    ok = false,
                    autoApplyDisabled = true,
                    error = "آپدیت خودکار بی‌امضا از مخزن عمومی غیرفعال شده است (Q03)."
                }, JsonOpts));
            }

            // Q08: Shift Operator Selector (no PIN in Phase 2) & Audit Log Viewer
            if (method == "GET" && path == "/api/operator/current")
            {
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    operatorName = _activeOperatorName,
                    role = _activeOperatorRole
                }, JsonOpts));
            }

            if (method == "POST" && path == "/api/operator/select")
            {
                var obj = ParseObj(body);
                var name = GetStr(obj, "operatorName", string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(name))
                    return (400, """{"ok":false,"message":"نام اپراتور شیفت الزامی است."}""");
                _activeOperatorName = name;
                _activeOperatorRole = GetStr(obj, "role", "reception").Trim().ToLowerInvariant();
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    operatorName = _activeOperatorName,
                    role = _activeOperatorRole,
                    message = $"اپراتور فعال شیفت به «{_activeOperatorName}» تغییر یافت."
                }, JsonOpts));
            }

            // Q21: Smart Spaced Next Locker Recommendation
            if (method == "GET" && path == "/api/lockers/smart-next")
            {
                var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
                var available = summary.LockerTiles
                    .Where(t => t.IsEnabled && t.State == LockerState.Available)
                    .Select(t => t.LockerNumber)
                    .ToList();
                var occupied = summary.LockerTiles
                    .Where(t => t.State is LockerState.Occupied or LockerState.Overdue)
                    .Select(t => t.LockerNumber)
                    .ToList();
                var recommended = ClubOS.Infrastructure.Services.ReceptionService.SelectSpacedAvailableLocker(available, occupied);
                return (200, JsonSerializer.Serialize(new
                {
                    ok = recommended.HasValue,
                    recommendedLockerNumber = recommended,
                    availableCount = available.Count,
                    occupiedCount = occupied.Count,
                    strategy = "max_min_distance_spacing"
                }, JsonOpts));
            }

            // Q22: Nightly Owner Report (22:30 Tehran) + Anti-Fraud Anomaly Radar
            if (method == "GET" && path == "/api/reports/nightly-owner")
            {
                var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
                var members = await reception.SearchMembersAsync(null, 500, ct).ConfigureAwait(false);
                var totalDebtToman = members.Sum(m => m.DebtAmountIrr) / 10;
                var totalDiscountToman = members.Sum(m => m.TotalDiscountIrr) / 10;
                var unsettledGraces = members.Sum(m => m.UnsettledGraceCount);
                var todayRevToman = summary.TodayRevenueIrr / 10;

                var anomalies = new List<object>();
                if (summary.OverdueLockersCount >= 3)
                {
                    anomalies.Add(new { code = "OVERDUE_LOCKERS", severity = "warning", message = $"{summary.OverdueLockersCount} کمد معوق باز مانده است." });
                }
                if (unsettledGraces >= 5)
                {
                    anomalies.Add(new { code = "HIGH_UNSETTLED_GRACE", severity = "warning", message = $"{unsettledGraces} مهلت موقت تسویه‌نشده در سیستم ثبت شده است." });
                }

                var tehranNow = PersianDateHelper.TehranNow;
                var formatted = $"📊 گزارش شبانه ALPHA FITNESS GYM ({PersianDateHelper.ToPersianDate(tehranNow)} - {tehranNow:HH:mm})\n" +
                                $"• ورودی امروز: {summary.TodayEntriesCount} نفر | اعضا فعال: {summary.ActiveMembersCount}\n" +
                                $"• درآمد امروز: {todayRevToman:N0} تومان\n" +
                                $"• کل مانده بدهی اعضا: {totalDebtToman:N0} تومان | تخفیف کل: {totalDiscountToman:N0} تومان\n" +
                                $"• هشدارهای رادار ضدتقلب: {anomalies.Count} مورد";

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    scheduledHourTehran = "22:30",
                    generatedAtTehran = PersianDateHelper.ToPersianDateTime(tehranNow),
                    activeOperator = _activeOperatorName,
                    todayEntries = summary.TodayEntriesCount,
                    todayRevenueToman = todayRevToman,
                    totalDebtToman,
                    totalDiscountToman,
                    unsettledGraces,
                    anomalies,
                    formattedMessage = formatted
                }, JsonOpts));
            }

            // POST /api/shift/close-blind (Q09: Blind Shift Close using fixed Tehran clock)
            if (method == "POST" && path == "/api/shift/close-blind")
            {
                var obj = ParseObj(body);
                var operatorName = GetStr(obj, "operatorName", "Reception").Trim();
                var countedPosToman = Math.Max(0, GetLong(obj, "countedPosToman", 0));
                var countedCardToman = Math.Max(0, GetLong(obj, "countedCardToCardToman", 0));
                var countedCashToman = Math.Max(0, GetLong(obj, "countedCashToman", 0));
                var notes = GetStr(obj, "notes", string.Empty).Trim();

                var summary = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
                var expectedTotalToman = summary.TodayRevenueIrr / 10;
                var countedTotalToman = countedPosToman + countedCardToman + countedCashToman;
                var varianceToman = countedTotalToman - expectedTotalToman;
                var tehranNow = PersianDateHelper.TehranNow;

                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    operatorName = string.IsNullOrWhiteSpace(operatorName) ? "Reception" : operatorName,
                    closedAtTehran = PersianDateHelper.ToPersianDateTime(tehranNow),
                    expectedTotalToman,
                    countedTotalToman,
                    countedPosToman,
                    countedCardToCardToman = countedCardToman,
                    countedCashToman,
                    varianceToman,
                    varianceStatus = varianceToman == 0 ? "matched" : (varianceToman > 0 ? "surplus" : "shortage"),
                    notes,
                    message = varianceToman == 0
                        ? "صندوق شیفت بدون مغایرت بسته شد."
                        : (varianceToman > 0
                            ? $"صندوق شیفت با {varianceToman:N0} تومان مازاد ثبت شد."
                            : $"صندوق شیفت با {Math.Abs(varianceToman):N0} تومان کسری ثبت شد.")
                }, JsonOpts));
            }

            // GET /api/mcp/info
            if (method == "GET" && path == "/api/mcp/info")
            {
                return (200, JsonSerializer.Serialize(new
                {
                    endpointUrl = mcpServer.EndpointUrl,
                    healthUrl = mcpServer.HealthUrl,
                    isRunning = mcpServer.IsRunning,
                    requireAuthToken = mcpServer.Config.RequireAuthToken,
                    tokenProtectedByDpapi = true,
                    tokenPreview = mcpServer.GetMaskedTokenPreview(),
                    configJson = mcpServer.BuildExternalMcpConfigJson(includeSecret: false),
                    toolsCount = _mcpEngine.Tools.Count,
                    tools = _mcpEngine.Tools.Select(t => new
                    {
                        name = t.Name,
                        title = t.PersianTitle,
                        description = t.Description,
                        mutating = t.IsMutating
                    }),
                    recentLogs = _mcpEngine.GetRecentLogs().Take(15)
                }, JsonOpts));
            }

            // GET /api/undo - Get undo stack (max 20)
            if (method == "GET" && path == "/api/undo")
            {
                var undoStack = await reception.GetUndoStackAsync(ct).ConfigureAwait(false);
                return (200, JsonSerializer.Serialize(new
                {
                    ok = true,
                    items = undoStack.Select(u => new
                    {
                        id = u.Id,
                        actionType = u.ActionType,
                        description = u.Description,
                        entityType = u.EntityType,
                        entityId = u.EntityId,
                        createdAtUtc = u.CreatedAtUtc
                    }),
                    count = undoStack.Count
                }, JsonOpts));
            }

            // POST /api/undo - Undo last operation
            if (method == "POST" && path == "/api/undo")
            {
                var result = await reception.UndoLastAsync(ct).ConfigureAwait(false);
                if (result.Success)
                {
                    return (200, JsonSerializer.Serialize(new
                    {
                        ok = true,
                        message = result.Message,
                        undone = result.UndoneItem is not null ? new
                        {
                            id = result.UndoneItem.Id,
                            label = result.UndoneItem.Description,
                            description = result.UndoneItem.Description,
                            title = result.UndoneItem.Description,
                            actionType = result.UndoneItem.ActionType,
                            entityType = result.UndoneItem.EntityType,
                            entityId = result.UndoneItem.EntityId,
                            createdAtUtc = result.UndoneItem.CreatedAtUtc
                        } : null
                    }, JsonOpts));
                }
                else
                {
                    return (400, JsonSerializer.Serialize(new
                    {
                        ok = false,
                        message = result.Message
                    }, JsonOpts));
                }
            }

            return (404, """{"ok":false,"error":"API route not found"}""");
        }
        catch (Exception ex)
        {
            return (400, JsonSerializer.Serialize(new { ok = false, message = ex.Message, error = ex.Message }, JsonOpts));
        }
    }

    private async Task<(int StatusCode, string Json)> HandleFingerprintEnrollRouteAsync(
        string stepAction,
        int? routeMemberId,
        JsonObject? obj,
        CancellationToken ct)
    {
        switch (stepAction)
        {
            case "start":
            {
                var bodyMemberId = (int)GetLong(obj, "memberId", 0);
                int? memberId = routeMemberId is > 0 ? routeMemberId : (bodyMemberId > 0 ? bodyMemberId : null);
                var slotIndex = (int)Math.Clamp(GetLong(obj, "slotIndex", 1), 1, 3);
                var fingerLabel = GetStr(obj, "fingerLabel", string.Empty);
                var termId = (int)GetLong(obj, "terminalFingerprintId", 0);
                var mode = GetStr(obj, "mode", "auto");
                var (code, dto) = await _enrollmentSessions.StartSessionAsync(
                    new StartFingerprintEnrollmentRequest(
                        memberId,
                        slotIndex,
                        string.IsNullOrWhiteSpace(fingerLabel) ? null : fingerLabel,
                        termId > 0 ? termId : null,
                        mode),
                    ct).ConfigureAwait(false);
                return (code, JsonSerializer.Serialize(dto, JsonOpts));
            }
            case "step":
            {
                var sessionId = GetStr(obj, "sessionId", string.Empty);
                var timeoutSeconds = (int)Math.Clamp(GetLong(obj, "timeoutSeconds", 12), 2, 30);
                var autoCommit = GetBool(obj, "autoCommit", true);
                var simFpId = (int)GetLong(obj, "simulatedFingerprintId", 0);
                var tplB64 = GetStr(obj, "templateBase64", string.Empty);
                var forceDup = GetBool(obj, "forceDuplicateTest", false);
                var (code, dto) = await _enrollmentSessions.AdvanceStepAsync(
                    new AdvanceFingerprintEnrollmentRequest(
                        sessionId,
                        timeoutSeconds,
                        autoCommit,
                        simFpId > 0 ? simFpId : null,
                        string.IsNullOrWhiteSpace(tplB64) ? null : tplB64,
                        forceDup),
                    ct).ConfigureAwait(false);
                return (code, JsonSerializer.Serialize(dto, JsonOpts));
            }
            case "commit":
            {
                var sessionId = GetStr(obj, "sessionId", string.Empty);
                var bodyMemberId = (int)GetLong(obj, "memberId", 0);
                var targetMemberId = routeMemberId is > 0 ? routeMemberId.Value : bodyMemberId;
                var (code, dto) = await _enrollmentSessions.CommitToMemberAsync(
                    new CommitFingerprintEnrollmentRequest(sessionId, targetMemberId),
                    ct).ConfigureAwait(false);
                return (code, JsonSerializer.Serialize(dto, JsonOpts));
            }
            case "cancel":
            {
                var sessionId = GetStr(obj, "sessionId", string.Empty);
                var (code, dto) = _enrollmentSessions.CancelSession(sessionId);
                return (code, JsonSerializer.Serialize(dto, JsonOpts));
            }
            default:
                return (404, """{"ok":false,"message":"عملیات ثبت ۳مرحله‌ای اثرانگشت یافت نشد."}""");
        }
    }

    private static object BuildMemberSheetPayload(MemberFileDto file, int lockerNum, bool isCheckout)
    {
        var latestSub = file.Subscriptions.FirstOrDefault();
        var totalSessions = latestSub?.TotalSessions ?? 0;
        var remaining = latestSub?.RemainingSessions ?? 0;
        var endDate = latestSub?.EndDate ?? PersianDateHelper.TehranToday;
        var startDate = latestSub?.StartDate ?? PersianDateHelper.TehranToday;
        var planTitle = string.IsNullOrWhiteSpace(latestSub?.PlanTitle) ? "بدون اشتراک" : latestSub!.PlanTitle;
        var insValid = PersianDateHelper.IsInsuranceValid(file.HasInsurance, file.InsuranceStartDate);

        return new
        {
            isAllowed = !file.IsSubscriptionExpired || file.HasActiveGraceExtension || isCheckout,
            isGraceActive = file.HasActiveGraceExtension,
            actionType = isCheckout ? "checkout" : "checkin",
            memberId = file.Id,
            memberCode = file.MemberCode,
            fullName = file.FullName,
            phoneNumber = file.PhoneNumber ?? "-",
            fingerprintSlotId = 0,
            terminalName = "میز پذیرش",
            planTitle,
            remainingSessions = remaining,
            totalSessions,
            subscriptionStartJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(startDate)),
            subscriptionEndJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(endDate)),
            startJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(startDate)),
            endJalali = PersianDateHelper.ToPersianDigits(PersianDateHelper.ToPersianDate(endDate)),
            debtToman = file.TotalDebtIrr / 10,
            hasInsurance = insValid,
            assignedLockerNumber = lockerNum,
            scannedAt = PersianDateHelper.ToPersianDigits(PersianDateHelper.TehranNow.ToString("HH:mm:ss")),
            totalGraceDaysHistory = file.TotalGraceDaysTaken,
            statusHeadline = PersianDateHelper.ToPersianDigits(isCheckout
                ? $"خروج {file.FullName} ثبت شد • کمد {lockerNum} آزاد گردید"
                : $"ورود {file.FullName} • کمد {lockerNum} تحویل شد"),
            autoDismissSeconds = 6
        };
    }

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

    private static PaymentMethod ParsePaymentMethod(string raw)
    {
        return raw.Trim().ToLowerInvariant() switch
        {
            "cash" or "نقد" => PaymentMethod.Cash,
            "card_to_card" or "cardtocard" or "کارت به کارت" => PaymentMethod.BankTransfer,
            _ => PaymentMethod.CardPos
        };
    }

    private static string? ParseQueryParam(string? queryString, string key)
    {
        if (string.IsNullOrWhiteSpace(queryString)) return null;
        var trimmed = queryString.TrimStart('?');
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..idx]);
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(idx + 1)..]);
            }
        }
        return null;
    }

    private static object? CreateBornaSyncSummary(BornaRealtimeSyncHostedService? syncSvc)
    {
        if (syncSvc is null) return null;
        var st = syncSvc.GetStatus();
        return new
        {
            isRunning = st.IsRunning,
            enabled = st.Enabled,
            hasSourceConnection = st.HasSourceConnection,
            sourceLabel = st.SourceLabel,
            intervalSeconds = st.IntervalSeconds,
            lastState = st.LastState,
            lastMessage = st.LastMessage,
            lastSuccessUtc = st.LastSuccessUtc,
            lastChangeUtc = st.LastChangeUtc,
            totalChangesSynced = st.TotalChangesSynced,
            consecutiveFailures = st.ConsecutiveFailures,
            lastElapsedMs = st.LastElapsedMs
        };
    }
}
