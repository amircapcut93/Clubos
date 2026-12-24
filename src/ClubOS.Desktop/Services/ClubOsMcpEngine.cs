using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

public sealed record McpToolSpec(
    string Name,
    string PersianTitle,
    string Description,
    string InputSchemaJson,
    bool IsMutating);

public sealed record McpCallLogEntry(
    DateTime CalledAtUtc,
    string Source,
    string ToolName,
    bool Succeeded,
    long ElapsedMs,
    string Summary);

public sealed class ClubOsMcpEngine
{
    public const string ServerName = "clubos-alpha-mcp";
    public const string ServerVersion = "1.0.0";
    public const string ProtocolVersion = "2024-11-05";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly UiLayoutService _layoutService;
    private readonly ConcurrentQueue<McpCallLogEntry> _recentLogs = new();

    public event Action? LogAdded;

    public ClubOsMcpEngine(IServiceScopeFactory scopeFactory, UiLayoutService layoutService)
    {
        _scopeFactory = scopeFactory;
        _layoutService = layoutService;
    }

    public IReadOnlyList<McpToolSpec> Tools { get; } =
    [
        new("clubos_dashboard_summary", "خلاصه زنده پذیرش",
            "Get live gym reception KPIs: active members, today entries, occupied/overdue lockers, today revenue, and board status.",
            """{"type":"object","properties":{}}""", false),
        new("clubos_search_members", "جست‌وجوی اعضا (نرمال‌سازی ی/ک)",
            "Search gym members by name, code, phone, or RFID card with automatic Persian/Arabic normalization. Returns sessions, debt, discount, insurance, and reserved locker.",
            """{"type":"object","properties":{"query":{"type":"string","description":"Search query (optional; empty returns latest members)"},"maxRows":{"type":"integer","default":30}}}""", false),
        new("clubos_get_member_file", "پرونده کامل عضو",
            "Get complete member profile including subscriptions, discounts, remaining debt, 1-year insurance status, reserved locker, grace extensions, and recent attendances.",
            """{"type":"object","properties":{"memberId":{"type":"integer","description":"Member numeric ID"}},"required":["memberId"]}""", false),
        new("clubos_list_lockers", "وضعیت زنده ۸۴ کمد",
            "List all 84 lockers with status (Available/Occupied/Reserved/Disabled/Overdue), assigned member, reserved owner, and Tehran entry/exit timestamps.",
            """{"type":"object","properties":{"state":{"type":"string","enum":["all","available","occupied","reserved","disabled","overdue"],"default":"all"}}}""", false),
        new("clubos_locker_control", "کنترل کمد (بازکردن/خروج/فعال‌سازی)",
            "Perform safe locker action: open, checkout, enable, or disable a specific locker number (respects Loopback Hardware Safety Guard).",
            """{"type":"object","properties":{"lockerNumber":{"type":"integer","minimum":1,"maximum":84},"action":{"type":"string","enum":["open","checkout","enable","disable"]}},"required":["lockerNumber","action"]}""", true),
        new("clubos_grant_grace_days", "ثبت مهلت موقت (۱ تا ۷ روز)",
            "Grant 1 to 7 temporary grace days to a member whose fee expired and permanently log it in their profile.",
            """{"type":"object","properties":{"memberId":{"type":"integer"},"days":{"type":"integer","minimum":1,"maximum":7},"reason":{"type":"string"}},"required":["memberId","days"]}""", true),
        new("clubos_settle_debt", "ثبت پرداخت بدهی عضو",
            "Record partial or full debt settlement in Toman for a member.",
            """{"type":"object","properties":{"memberId":{"type":"integer"},"amountToman":{"type":"integer","minimum":1},"method":{"type":"string","enum":["CardPos","BankTransfer","Cash"],"default":"CardPos"},"note":{"type":"string"}},"required":["memberId","amountToman"]}""", true),
        new("clubos_club_report", "گزارش جامع تحلیلی باشگاه",
            "Get comprehensive club analytics: revenue, discounts, debt, insurance stats, sport plan breakdown, peak hours, and attention members.",
            """{"type":"object","properties":{"period":{"type":"string","enum":["Today","Last7Days","Last30Days","Last6Months","ThisYear"],"default":"Last30Days"}}}""", false),
        new("clubos_member_report", "گزارش گرافیکی یک عضو",
            "Get individual member 6-month attendance trend, weekday pattern, total paid, debt, and insurance details.",
            """{"type":"object","properties":{"memberId":{"type":"integer"}},"required":["memberId"]}""", false),
        new("clubos_list_backups", "فهرست بکاپ‌های تاییدشده SQL",
            "List verified SQL backups, backup policy schedule, mirror path, and retention status.",
            """{"type":"object","properties":{}}""", false),
        new("clubos_create_backup", "بکاپ‌گیری فوری و تاییدشده SQL",
            "Create a verified SQL backup (CHECKSUM + RESTORE VERIFYONLY + SHA-256 + secondary mirror copy).",
            """{"type":"object","properties":{}}""", true),
        new("clubos_ui_layout", "مدیریت چیدمان و پوسته UI",
            "Inspect or update ClubOS UI layout profile (lockerCardSize, fontScalePercent, sidebarWidthPx, active skin) for instant redesigns.",
            """{"type":"object","properties":{"lockerCardSize":{"type":"string","enum":["compact","normal","large"]},"fontScalePercent":{"type":"integer","minimum":85,"maximum":130},"sidebarWidthPx":{"type":"integer","minimum":200,"maximum":340}}}""", true),
        new("clubos_hardware_diagnostics", "عیب‌یابی شبکه، دو مودم و سخت‌افزار",
            "Inspect full ClubOS hardware & network topology: dual-modem Wi-Fi Internet vs Ethernet LAN NICs, LocalBindIp, firewall rules, .101/.102 terminal listeners, 6 locker boards (.201-.206), and Loopback-Only guard status.",
            """{"type":"object","properties":{"probeDevices":{"type":"boolean","default":true},"runLoopbackSelfTest":{"type":"boolean","default":true}}}""", false),
        new("clubos_run_self_tests", "اجرای مجموعه تست‌های خودکار سیستم",
            "Run a comprehensive non-destructive system verification suite across SQL ClubOS_Dev, DatabaseSafetyGuard, dual-modem NICs, terminal listener loopback self-tests (43101/43102), 84 lockers/6 boards, and backup readiness.",
            """{"type":"object","properties":{}}""", false),
        new("clubos_auto_repair_and_report", "تعمیر نرم‌افزاری خودکار و ساخت فایل گزارش",
            "Safely repair software/listener/binding issues without bypassing Loopback safety guards, and generate a downloadable Markdown diagnostic report file in exports/.",
            """{"type":"object","properties":{"action":{"type":"string","enum":["export_report","repair_safe","repair_and_report"],"default":"export_report"},"note":{"type":"string","description":"Optional operator/AI finding note to embed in the report."}}}""", true)
    ];

    public IReadOnlyList<McpCallLogEntry> GetRecentLogs() => _recentLogs.Reverse().Take(40).ToList();

    public async Task<string> HandleJsonRpcAsync(string rawJson, string source = "HTTP-MCP", CancellationToken ct = default)
    {
        JsonNode? request;
        try
        {
            request = JsonNode.Parse(rawJson);
        }
        catch (Exception ex)
        {
            return BuildJsonRpcError(null, -32700, $"Parse error: {ex.Message}");
        }

        if (request is not JsonObject reqObj)
        {
            return BuildJsonRpcError(null, -32600, "Invalid JSON-RPC request object.");
        }

        var idNode = reqObj["id"]?.DeepClone();
        var method = reqObj["method"]?.GetValue<string>() ?? string.Empty;
        var paramsObj = reqObj["params"] as JsonObject;

        switch (method)
        {
            case "initialize":
                return BuildJsonRpcResult(idNode, new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["capabilities"] = new JsonObject
                    {
                        ["tools"] = new JsonObject { ["listChanged"] = false },
                        ["resources"] = new JsonObject { ["subscribe"] = false, ["listChanged"] = false }
                    },
                    ["serverInfo"] = new JsonObject
                    {
                        ["name"] = ServerName,
                        ["version"] = ServerVersion
                    }
                });

            case "notifications/initialized":
                return idNode is null ? string.Empty : BuildJsonRpcResult(idNode, new JsonObject());

            case "ping":
                return BuildJsonRpcResult(idNode, new JsonObject
                {
                    ["status"] = "ok",
                    ["tehranTime"] = PersianDateHelper.ToPersianDateTime(PersianDateHelper.TehranNow)
                });

            case "tools/list":
                var toolsArray = new JsonArray();
                foreach (var t in Tools)
                {
                    toolsArray.Add(new JsonObject
                    {
                        ["name"] = t.Name,
                        ["description"] = t.Description,
                        ["inputSchema"] = JsonNode.Parse(t.InputSchemaJson)
                    });
                }
                return BuildJsonRpcResult(idNode, new JsonObject { ["tools"] = toolsArray });

            case "resources/list":
                return BuildJsonRpcResult(idNode, new JsonObject
                {
                    ["resources"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["uri"] = "clubos://summary/live",
                            ["name"] = "Live Club Reception Summary",
                            ["mimeType"] = "application/json"
                        },
                        new JsonObject
                        {
                            ["uri"] = "clubos://ui/layout",
                            ["name"] = "Current ClubOS UI Layout Profile",
                            ["mimeType"] = "application/json"
                        }
                    }
                });

            case "resources/read":
                var uri = paramsObj?["uri"]?.GetValue<string>() ?? string.Empty;
                if (uri == "clubos://summary/live")
                {
                    var (_, text, _) = await InvokeToolAsync("clubos_dashboard_summary", null, source, ct).ConfigureAwait(false);
                    return BuildJsonRpcResult(idNode, new JsonObject
                    {
                        ["contents"] = new JsonArray
                        {
                            new JsonObject { ["uri"] = uri, ["mimeType"] = "application/json", ["text"] = text }
                        }
                    });
                }
                if (uri == "clubos://ui/layout")
                {
                    var layoutJson = JsonSerializer.Serialize(_layoutService.GetCurrent(), JsonOpts);
                    return BuildJsonRpcResult(idNode, new JsonObject
                    {
                        ["contents"] = new JsonArray
                        {
                            new JsonObject { ["uri"] = uri, ["mimeType"] = "application/json", ["text"] = layoutJson }
                        }
                    });
                }
                return BuildJsonRpcError(idNode, -32602, $"Unknown resource URI: {uri}");

            case "tools/call":
                var toolName = paramsObj?["name"]?.GetValue<string>() ?? string.Empty;
                var argsObj = paramsObj?["arguments"] as JsonObject;
                var (ok, payload, _) = await InvokeToolAsync(toolName, argsObj, source, ct).ConfigureAwait(false);
                return BuildJsonRpcResult(idNode, new JsonObject
                {
                    ["isError"] = !ok,
                    ["content"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = payload
                        }
                    }
                });

            default:
                return BuildJsonRpcError(idNode, -32601, $"Method not found: {method}");
        }
    }

    public async Task<(bool Succeeded, string JsonPayload, long ElapsedMs)> InvokeToolAsync(
        string toolName,
        JsonObject? args = null,
        string source = "InApp",
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();
            var reports = scope.ServiceProvider.GetRequiredService<IReportsService>();
            var backup = scope.ServiceProvider.GetRequiredService<IBackupService>();
            var brand = scope.ServiceProvider.GetRequiredService<IBrandSettingsService>();

            object? result = toolName switch
            {
                "clubos_dashboard_summary" or "get_today_summary" => await ExecuteDashboardAsync(reception, ct).ConfigureAwait(false),
                "clubos_search_members" or "search_members" => await ExecuteSearchMembersAsync(reception, args, ct).ConfigureAwait(false),
                "clubos_get_member_file" or "get_member" => await ExecuteMemberFileOrLatestAsync(reception, args, ct).ConfigureAwait(false),
                "clubos_list_lockers" or "list_lockers" => await ExecuteListLockersAsync(reception, args, ct).ConfigureAwait(false),
                "get_locker" => await ExecuteGetSingleLockerAsync(reception, args, ct).ConfigureAwait(false),
                "open_locker" => await ExecuteOpenLockerShortAsync(reception, args, ct).ConfigureAwait(false),
                "release_locker" => await ExecuteReleaseLockerDryRunAsync(reception, args, ct).ConfigureAwait(false),
                "list_debtors" => await ExecuteListDebtorsAsync(reception, ct).ConfigureAwait(false),
                "list_expired" => await ExecuteListExpiredAsync(reception, ct).ConfigureAwait(false),
                "clubos_locker_control" => await ExecuteLockerControlAsync(reception, args, ct).ConfigureAwait(false),
                "clubos_grant_grace_days" => await ExecuteGrantGraceAsync(reception, args, ct).ConfigureAwait(false),
                "clubos_settle_debt" => await ExecuteSettleDebtAsync(reception, args, ct).ConfigureAwait(false),
                "clubos_club_report" or "revenue_report" => await ExecuteClubReportAsync(reports, args, ct).ConfigureAwait(false),
                "clubos_member_report" => await ExecuteMemberReportAsync(reports, args, ct).ConfigureAwait(false),
                "clubos_list_backups" or "backup_status" => await ExecuteListBackupsAsync(backup, ct).ConfigureAwait(false),
                "clubos_create_backup" => await ExecuteCreateBackupAsync(backup, ct).ConfigureAwait(false),
                "clubos_ui_layout" => await ExecuteUiLayoutAsync(brand, args, ct).ConfigureAwait(false),
                "clubos_hardware_diagnostics" or "hardware_status" => await ExecuteHardwareDiagnosticsAsync(scope.ServiceProvider, args, ct).ConfigureAwait(false),
                "clubos_run_self_tests" => await ExecuteRunSelfTestsAsync(scope.ServiceProvider, reception, backup, ct).ConfigureAwait(false),
                "clubos_auto_repair_and_report" => await ExecuteAutoRepairAndReportAsync(scope.ServiceProvider, reception, reports, backup, args, ct).ConfigureAwait(false),
                _ => throw new InvalidOperationException($"Unknown MCP tool: {toolName}")
            };

            sw.Stop();
            var json = JsonSerializer.Serialize(result, JsonOpts);
            AppendLog(new McpCallLogEntry(DateTime.UtcNow, source, toolName, true, sw.ElapsedMilliseconds, "OK"));
            return (true, json, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            var errJson = JsonSerializer.Serialize(new { error = ex.Message, tool = toolName }, JsonOpts);
            AppendLog(new McpCallLogEntry(DateTime.UtcNow, source, toolName, false, sw.ElapsedMilliseconds, ex.Message));
            return (false, errJson, sw.ElapsedMilliseconds);
        }
    }

    private async Task<object> ExecuteDashboardAsync(IReceptionService reception, CancellationToken ct)
    {
        var s = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
        return new
        {
            tehranNow = PersianDateHelper.ToPersianDateTime(PersianDateHelper.TehranNow),
            s.ActiveMembersCount,
            s.TodayEntriesCount,
            s.OccupiedLockersCount,
            s.TotalEnabledLockersCount,
            availableLockers = s.LockerTiles.Count(t => t.State == LockerState.Available),
            reservedLockers = s.LockerTiles.Count(t => t.State == LockerState.Reserved),
            disabledLockers = s.LockerTiles.Count(t => !t.IsEnabled),
            s.OverdueLockersCount,
            s.ExpiringSoonMembersCount,
            todayRevenueToman = s.TodayRevenueIrr / 10
        };
    }

    private static async Task<object> ExecuteSearchMembersAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var query = args?["query"]?.GetValue<string>();
        var maxRows = GetInt(args, "maxRows", 30);
        var list = await reception.SearchMembersAsync(query, maxRows, ct).ConfigureAwait(false);
        return new
        {
            count = list.Count,
            members = list.Select(m => new
            {
                m.Id,
                m.MemberCode,
                m.FullName,
                m.PhoneNumber,
                m.RemainingSessions,
                subscriptionEndJalali = m.SubscriptionEndDate.HasValue ? PersianDateHelper.ToPersianDate(m.SubscriptionEndDate.Value) : null,
                m.IsSubscriptionExpired,
                m.HasActiveGraceExtension,
                m.TotalGraceDaysTaken,
                debtToman = m.DebtAmountIrr / 10,
                discountToman = m.TotalDiscountIrr / 10,
                m.ReservedLockerNumber,
                m.HasInsurance,
                insuranceValid = PersianDateHelper.IsInsuranceValid(m.HasInsurance, m.InsuranceStartDate)
            })
        };
    }

    private static async Task<object> ExecuteMemberFileOrLatestAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var memberId = GetInt(args, "memberId", GetInt(args, "id", 0));
        if (memberId <= 0)
        {
            var latest = await reception.SearchMembersAsync(null, 1, ct).ConfigureAwait(false);
            if (latest.Count == 0) return new { found = false, message = "هیچ عضوی ثبت نشده است." };
            memberId = latest[0].Id;
        }
        return await ExecuteMemberFileAsync(reception, new JsonObject { ["memberId"] = memberId }, ct).ConfigureAwait(false);
    }

    private static async Task<object> ExecuteGetSingleLockerAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var no = Math.Clamp(GetInt(args, "no", GetInt(args, "lockerNumber", 1)), 1, 84);
        var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
        var t = tiles.FirstOrDefault(x => x.LockerNumber == no);
        if (t is null) return new { found = false, lockerNumber = no };
        return new
        {
            t.LockerNumber,
            state = t.State.ToString(),
            t.BoardIp,
            t.IsEnabled,
            t.AssignedMemberName,
            t.ReservedForMemberName,
            enteredTehran = t.EnteredAtUtc.HasValue ? PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(t.EnteredAtUtc.Value)) : null
        };
    }

    private static async Task<object> ExecuteOpenLockerShortAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var no = Math.Clamp(GetInt(args, "no", GetInt(args, "lockerNumber", 1)), 1, 84);
        return await reception.OpenLockerByNumberAsync(no, allowDisabledOverride: false, ct).ConfigureAwait(false);
    }

    private static async Task<object> ExecuteReleaseLockerDryRunAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var no = Math.Clamp(GetInt(args, "no", GetInt(args, "lockerNumber", 1)), 1, 84);
        var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
        var t = tiles.FirstOrDefault(x => x.LockerNumber == no);
        return new
        {
            dryRun = true,
            lockerNumber = no,
            state = t?.State.ToString() ?? "Unknown",
            canRelease = t?.State is LockerState.Occupied or LockerState.Overdue,
            assignedMember = t?.AssignedMemberName
        };
    }

    private static async Task<object> ExecuteListDebtorsAsync(IReceptionService reception, CancellationToken ct)
    {
        var all = await reception.SearchMembersAsync(null, 2500, ct).ConfigureAwait(false);
        var debtors = all.Where(m => m.DebtAmountIrr > 0).OrderByDescending(m => m.DebtAmountIrr).ToList();
        return new
        {
            count = debtors.Count,
            totalDebtToman = debtors.Sum(m => m.DebtAmountIrr) / 10,
            items = debtors.Take(15).Select(m => new
            {
                m.Id,
                m.FullName,
                m.PhoneNumber,
                debtToman = m.DebtAmountIrr / 10,
                m.RemainingSessions
            })
        };
    }

    private static async Task<object> ExecuteListExpiredAsync(IReceptionService reception, CancellationToken ct)
    {
        var all = await reception.SearchMembersAsync(null, 2500, ct).ConfigureAwait(false);
        var expired = all.Where(m => m.IsSubscriptionExpired).ToList();
        return new
        {
            count = expired.Count,
            items = expired.Take(15).Select(m => new
            {
                m.Id,
                m.FullName,
                m.PhoneNumber,
                subscriptionEndJalali = m.SubscriptionEndDate.HasValue ? PersianDateHelper.ToPersianDate(m.SubscriptionEndDate.Value) : null,
                m.RemainingSessions
            })
        };
    }

    private static async Task<object> ExecuteMemberFileAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var memberId = GetInt(args, "memberId", 0);
        if (memberId <= 0) throw new ArgumentException("memberId is required.");
        var file = await reception.GetMemberFileAsync(memberId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Member #{memberId} not found.");
        return new
        {
            file.Id,
            file.MemberCode,
            file.FullName,
            file.PhoneNumber,
            file.IsSubscriptionExpired,
            file.HasActiveGraceExtension,
            file.TotalGraceDaysTaken,
            file.ReservedLockerNumber,
            totalDebtToman = file.TotalDebtIrr / 10,
            totalDiscountToman = file.TotalDiscountIrr / 10,
            file.HasInsurance,
            insuranceValid = PersianDateHelper.IsInsuranceValid(file.HasInsurance, file.InsuranceStartDate),
            subscriptions = file.Subscriptions.Select(s => new
            {
                s.PlanTitle,
                startJalali = PersianDateHelper.ToPersianDate(s.StartDate),
                endJalali = PersianDateHelper.ToPersianDate(s.EndDate),
                s.RemainingSessions,
                paidToman = s.PaidAmountIrr / 10,
                discountToman = s.DiscountIrr / 10,
                debtToman = s.DebtAmountIrr / 10
            }),
            graceExtensionsCount = file.GraceExtensions.Count,
            recentAttendancesCount = file.RecentAttendances.Count
        };
    }

    private static async Task<object> ExecuteListLockersAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var state = (args?["state"]?.GetValue<string>() ?? "all").ToLowerInvariant();
        var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
        var filtered = tiles.Where(t => state switch
        {
            "available" => t.State == LockerState.Available,
            "occupied" => t.State is LockerState.Occupied or LockerState.Overdue,
            "reserved" => t.State == LockerState.Reserved,
            "disabled" => !t.IsEnabled,
            "overdue" => t.IsOverdue,
            _ => true
        }).ToList();

        return new
        {
            filter = state,
            totalReturned = filtered.Count,
            lockers = filtered.Select(t => new
            {
                t.LockerNumber,
                state = t.State.ToString(),
                t.BoardIp,
                t.IsEnabled,
                t.AssignedMemberName,
                t.ReservedForMemberName,
                enteredTehran = t.EnteredAtUtc.HasValue ? PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(t.EnteredAtUtc.Value)) : null,
                exitedTehran = t.ExitedAtUtc.HasValue ? PersianDateHelper.ToPersianDateTime(PersianDateHelper.ToTehranTime(t.ExitedAtUtc.Value)) : null
            })
        };
    }

    private static async Task<object> ExecuteLockerControlAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var num = GetInt(args, "lockerNumber", 0);
        var action = (args?["action"]?.GetValue<string>() ?? string.Empty).ToLowerInvariant();
        if (num is < 1 or > 84) throw new ArgumentException("lockerNumber must be between 1 and 84.");

        return action switch
        {
            "open" => await reception.OpenLockerByNumberAsync(num, allowDisabledOverride: true, ct).ConfigureAwait(false),
            "checkout" => new { lockerNumber = num, checkedOut = await reception.CheckOutLockerAsync(num, ct).ConfigureAwait(false) },
            "enable" => new { lockerNumber = num, enabled = await reception.SetLockerEnabledAsync(num, true, ct).ConfigureAwait(false) },
            "disable" => new { lockerNumber = num, disabled = await reception.SetLockerEnabledAsync(num, false, ct).ConfigureAwait(false) },
            _ => throw new ArgumentException("action must be open, checkout, enable, or disable.")
        };
    }

    private static async Task<object> ExecuteGrantGraceAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var memberId = GetInt(args, "memberId", 0);
        var days = GetInt(args, "days", 1);
        var reason = args?["reason"]?.GetValue<string>();
        var rec = await reception.GrantGraceExtensionAsync(new GrantGraceExtensionRequest(memberId, days, days, reason), ct).ConfigureAwait(false);
        return new
        {
            rec.Id,
            rec.MemberId,
            rec.DaysAdded,
            newEndDateJalali = PersianDateHelper.ToPersianDate(rec.NewEndDate),
            rec.Reason
        };
    }

    private static async Task<object> ExecuteSettleDebtAsync(IReceptionService reception, JsonObject? args, CancellationToken ct)
    {
        var memberId = GetInt(args, "memberId", 0);
        var amountToman = GetLong(args, "amountToman", 0);
        var methodStr = args?["method"]?.GetValue<string>() ?? "CardPos";
        var note = args?["note"]?.GetValue<string>();
        var method = Enum.TryParse<PaymentMethod>(methodStr, true, out var m) ? m : PaymentMethod.CardPos;
        var res = await reception.SettleMemberDebtAsync(new SettleDebtRequest(memberId, amountToman * 10, method, note), ct).ConfigureAwait(false);
        return new
        {
            res.Succeeded,
            appliedToman = res.AppliedAmountIrr / 10,
            remainingDebtToman = res.RemainingDebtIrr / 10,
            res.Message
        };
    }

    private static async Task<object> ExecuteClubReportAsync(IReportsService reports, JsonObject? args, CancellationToken ct)
    {
        var periodStr = args?["period"]?.GetValue<string>() ?? "Last30Days";
        var period = Enum.TryParse<ReportPeriod>(periodStr, true, out var p) ? p : ReportPeriod.Last30Days;
        var rep = await reports.GetComprehensiveReportAsync(period, allowSampleFallback: false, ct).ConfigureAwait(false);
        return new
        {
            period = rep.Period.ToString(),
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
            rep.LockerUtilizationPercent
        };
    }

    private static async Task<object> ExecuteMemberReportAsync(IReportsService reports, JsonObject? args, CancellationToken ct)
    {
        var memberId = GetInt(args, "memberId", 0);
        var rep = await reports.GetMemberGraphicalReportAsync(memberId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Member #{memberId} not found.");
        return new
        {
            rep.MemberId,
            rep.FullName,
            rep.CurrentStatusLabel,
            rep.TotalAttendances,
            rep.ThisMonthAttendances,
            rep.AverageDurationMinutes,
            totalPaidToman = rep.TotalPaidIrr / 10,
            totalDebtToman = rep.TotalDebtIrr / 10,
            rep.TotalGraceDays,
            rep.HasInsurance,
            rep.ReservedLockerNumber
        };
    }

    private static async Task<object> ExecuteListBackupsAsync(IBackupService backup, CancellationToken ct)
    {
        var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
        var list = await backup.ListBackupsAsync(policy.PrimaryDirectory, ct).ConfigureAwait(false);
        return new
        {
            policy.AutoBackupEnabled,
            policy.AutoBackupHour,
            policy.PrimaryDirectory,
            policy.SecondaryMirrorDirectory,
            policy.RetentionCount,
            backupsCount = list.Count,
            latestBackups = list.Take(10).Select(b => new
            {
                b.FileName,
                sizeMb = Math.Round(b.FileSizeBytes / (1024.0 * 1024.0), 2),
                b.Sha256Short,
                createdJalali = PersianDateHelper.ToPersianDateTime(b.CreatedAtLocal)
            })
        };
    }

    private static async Task<object> ExecuteCreateBackupAsync(IBackupService backup, CancellationToken ct)
    {
        var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
        return await backup.CreateVerifiedBackupAsync(policy.PrimaryDirectory, policy.SecondaryMirrorDirectory, policy.RetentionCount, ct).ConfigureAwait(false);
    }

    private static async Task<object> ExecuteHardwareDiagnosticsAsync(IServiceProvider sp, JsonObject? args, CancellationToken ct)
    {
        var probeDevices = args?["probeDevices"]?.GetValueKind() == JsonValueKind.False ? false : true;
        var runSelfTest = args?["runLoopbackSelfTest"]?.GetValueKind() == JsonValueKind.False ? false : true;
        var autoSvc = sp.GetService<HardwareAutoConnectService>();
        if (autoSvc is not null)
        {
            var hwOpts = sp.GetService<HardwareRuntimeOptions>();
            var allowProbe = probeDevices && (hwOpts?.AllowNonLoopbackTargets ?? false);
            return await autoSvc.RunFullDiagnosticsAsync(allowProbe, runSelfTest, ct).ConfigureAwait(false);
        }

        var fallbackOpts = sp.GetService<HardwareRuntimeOptions>() ?? new HardwareRuntimeOptions();
        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(fallbackOpts);
        var listener = sp.GetService<ResilientAccessTerminalListener>();
        return new
        {
            ok = !net.HasDualNicConflict,
            allowNonLoopbackHardware = fallbackOpts.AllowNonLoopbackTargets,
            activeMode = fallbackOpts.AllowNonLoopbackTargets ? "live" : "isolated",
            net.HasDualModemSetup,
            net.InternetModemNic,
            net.HardwareModemNic,
            net.DualModemSummary,
            net.HasDualNicConflict,
            net.ConflictWarning,
            net.RecommendedLocalBindIp,
            configuredLocalBindIp = net.ConfiguredLocalBindIp,
            listenerRunning = listener?.IsListening ?? false,
            listenerBoundAddress = listener?.BoundAddressLabel ?? "نامشخص",
            nics = net.ActiveNics
        };
    }

    private sealed record SelfTestItem(string Id, string Title, string Status, long ElapsedMs, string Detail);

    private static async Task<object> ExecuteRunSelfTestsAsync(
        IServiceProvider sp,
        IReceptionService reception,
        IBackupService backup,
        CancellationToken ct)
    {
        var tests = new List<SelfTestItem>();

        // 1. Reception + SQL ClubOS_Dev
        var sw = Stopwatch.StartNew();
        try
        {
            var dash = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
            sw.Stop();
            var lockersOk = dash.LockerTiles.Count >= 84;
            tests.Add(new SelfTestItem(
                "sql_reception",
                "سلامت دیتابیس SQL و داشبورد پذیرش (۸۴ کمد)",
                lockersOk ? "pass" : "warn",
                sw.ElapsedMilliseconds,
                $"{dash.ActiveMembersCount} عضو فعال، {dash.TodayEntriesCount} ورود امروز، {dash.LockerTiles.Count} کمد لود شد."));
        }
        catch (Exception ex)
        {
            sw.Stop();
            tests.Add(new SelfTestItem("sql_reception", "سلامت دیتابیس SQL و داشبورد پذیرش", "fail", sw.ElapsedMilliseconds, ex.Message));
        }

        // 2. Database Safety Guard
        sw.Restart();
        var dbFactory = sp.GetService<IDbContextFactory<ClubOsDbContext>>();
        if (dbFactory is not null)
        {
            try
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
                var boardCount = await db.LockerBoards.CountAsync(ct).ConfigureAwait(false);
                var fpCount = await db.MemberFingerprints.CountAsync(ct).ConfigureAwait(false);
                var devCount = await db.HardwareDevices.CountAsync(ct).ConfigureAwait(false);
                sw.Stop();
                tests.Add(new SelfTestItem(
                    "db_hardware_integrity",
                    "یکپارچگی ۶ برد، ۲ ترمینال و اثرانگشت‌ها",
                    boardCount >= 6 && devCount >= 2 ? "pass" : "warn",
                    sw.ElapsedMilliseconds,
                    $"{boardCount} برد، {devCount} ترمینال بیومتریک، {fpCount} اثرانگشت ثبت‌شده."));
            }
            catch (Exception ex)
            {
                sw.Stop();
                tests.Add(new SelfTestItem("db_hardware_integrity", "یکپارچگی بردها و دیتابیس", "fail", sw.ElapsedMilliseconds, ex.Message));
            }
        }

        // 3. Hardware Safety Guard & Dual-Modem NIC check
        sw.Restart();
        var hwOpts = sp.GetService<HardwareRuntimeOptions>() ?? new HardwareRuntimeOptions();
        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(hwOpts);
        sw.Stop();
        var nicStatus = net.HasDualNicConflict ? "warn" : "pass";
        var nicDetail = net.HasDualModemSetup
            ? $"حالت: {(hwOpts.AllowNonLoopbackTargets ? "Live (باشگاه)" : "Loopback-Only (ایزوله)")} • دو مودم: اینترنت {net.InternetModemNic} | LAN سخت‌افزار {net.HardwareModemNic} | LocalBindIp={(string.IsNullOrWhiteSpace(hwOpts.LocalBindIp) ? "تنظیم‌نشده" : hwOpts.LocalBindIp)}"
            : $"حالت: {(hwOpts.AllowNonLoopbackTargets ? "Live (باشگاه)" : "Loopback-Only (ایزوله)")} • LocalBindIp={(string.IsNullOrWhiteSpace(hwOpts.LocalBindIp) ? "خودکار" : hwOpts.LocalBindIp)}";
        tests.Add(new SelfTestItem("dual_modem_guard", "تست توپولوژی شبکه (دو مودم) و محافظ سخت‌افزار", nicStatus, sw.ElapsedMilliseconds, nicDetail));

        // 4. Biometric Listener Loopback Self-Test (.101 and .102)
        sw.Restart();
        var listener = sp.GetService<ResilientAccessTerminalListener>();
        if (listener is null)
        {
            sw.Stop();
            tests.Add(new SelfTestItem("terminal_listener", "تست داخلی لیسنر ترمینال‌ها (.101 / .102)", "warn", sw.ElapsedMilliseconds, "سرویس لیسنر در این محیط تزریق نشده است."));
        }
        else if (!listener.IsListening)
        {
            sw.Stop();
            tests.Add(new SelfTestItem("terminal_listener", "تست داخلی لیسنر ترمینال‌ها (.101 / .102)", "fail", sw.ElapsedMilliseconds, $"لیسنر متوقف است: {listener.LastError}"));
        }
        else
        {
            var t101 = await listener.RunLoopbackSelfTestAsync(hwOpts.AccessTerminal101Port, ct).ConfigureAwait(false);
            var t102 = await listener.RunLoopbackSelfTestAsync(hwOpts.AccessTerminal102Port, ct).ConfigureAwait(false);
            sw.Stop();
            tests.Add(new SelfTestItem(
                "terminal_listener",
                $"تست داخلی لیسنر ({hwOpts.AccessTerminal101Port} / {hwOpts.AccessTerminal102Port})",
                t101.Ok && t102.Ok ? "pass" : "warn",
                sw.ElapsedMilliseconds,
                $".101: {(t101.Ok ? "OK" : "FAIL")} ({t101.ElapsedMs}ms) | .102: {(t102.Ok ? "OK" : "FAIL")} ({t102.ElapsedMs}ms)"));
        }

        // 5. Verified SQL Backup Readiness
        sw.Restart();
        try
        {
            var policy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
            var list = await backup.ListBackupsAsync(policy.PrimaryDirectory, ct).ConfigureAwait(false);
            sw.Stop();
            var latest = list.FirstOrDefault();
            tests.Add(new SelfTestItem(
                "backup_readiness",
                "تست وضعیت بکاپ‌های تاییدشده SQL (SHA-256)",
                list.Count > 0 ? "pass" : "warn",
                sw.ElapsedMilliseconds,
                latest is not null
                    ? $"{list.Count} فایل بکاپ موجود است؛ آخرین بکاپ: {latest.FileName}"
                    : "هنوز بکاپ تاییدشده‌ای ساخته نشده است؛ ساخت بکاپ فوری توصیه می‌شود."));
        }
        catch (Exception ex)
        {
            sw.Stop();
            tests.Add(new SelfTestItem("backup_readiness", "تست وضعیت بکاپ‌های SQL", "fail", sw.ElapsedMilliseconds, ex.Message));
        }

        var passed = tests.Count(t => t.Status == "pass");
        var warned = tests.Count(t => t.Status == "warn");
        var failed = tests.Count(t => t.Status == "fail");

        return new
        {
            tehranNow = PersianDateHelper.ToPersianDateTime(PersianDateHelper.TehranNow),
            totalCount = tests.Count,
            passedCount = passed,
            warningCount = warned,
            failedCount = failed,
            allPassed = failed == 0,
            tests
        };
    }

    private static async Task<object> ExecuteAutoRepairAndReportAsync(
        IServiceProvider sp,
        IReceptionService reception,
        IReportsService reports,
        IBackupService backup,
        JsonObject? args,
        CancellationToken ct)
    {
        var action = (args?["action"]?.GetValue<string>() ?? "export_report").Trim().ToLowerInvariant();
        var note = args?["note"]?.GetValue<string>()?.Trim();

        var repairedActions = new List<string>();
        var autoSvc = sp.GetService<HardwareAutoConnectService>();
        if (autoSvc is not null && action is "repair_safe" or "repair_and_report")
        {
            var repaired = await autoSvc.RepairSoftwareLayerSafeAsync(ct).ConfigureAwait(false);
            repairedActions.AddRange(repaired);
        }

        var dash = await reception.GetDashboardSummaryAsync(ct).ConfigureAwait(false);
        var clubRep = await reports.GetComprehensiveReportAsync(ReportPeriod.Last30Days, allowSampleFallback: false, ct).ConfigureAwait(false);
        var bkpPolicy = await backup.GetPolicyAsync(ct).ConfigureAwait(false);
        var backups = await backup.ListBackupsAsync(bkpPolicy.PrimaryDirectory, ct).ConfigureAwait(false);
        var hwOpts = sp.GetService<HardwareRuntimeOptions>() ?? new HardwareRuntimeOptions();
        var diagObj = await ExecuteHardwareDiagnosticsAsync(sp, new JsonObject { ["probeDevices"] = false, ["runLoopbackSelfTest"] = true }, ct).ConfigureAwait(false);
        var selfTestsJson = JsonSerializer.Serialize(await ExecuteRunSelfTestsAsync(sp, reception, backup, ct).ConfigureAwait(false), JsonOpts);

        var nowTehran = PersianDateHelper.TehranNow;
        var jalaliNow = PersianDateHelper.ToPersianDateTime(nowTehran);
        var fileName = $"ClubOS_Diagnostic_Report_{nowTehran:yyyyMMdd_HHmmss}.md";
        var exportDir = ResolveExportsDirectory();
        Directory.CreateDirectory(exportDir);
        var fullPath = Path.Combine(exportDir, fileName);

        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(hwOpts);
        var sb = new StringBuilder();
        sb.AppendLine($"# گزارش جامع سلامت، تست و عیب‌یابی ClubOS — ALPHA FITNESS GYM");
        sb.AppendLine();
        sb.AppendLine($"- **تاریخ و ساعت (تهران):** {jalaliNow}");
        sb.AppendLine($"- **پلتفرم:** ClubOS Desktop (.NET 8 + WebView2 + React SPA) روی `127.0.0.1:43880`");
        sb.AppendLine($"- **حالت ایمنی سخت‌افزار:** {(hwOpts.AllowNonLoopbackTargets ? "Live Mode (باشگاه)" : "Loopback-Only Safety Guard (127.0.0.1 Only)")}");
        sb.AppendLine($"- **شماره پورت ترمینال‌ها:** `.101` (ورود/خروج) روی پورت `{hwOpts.AccessTerminal101Port}` | `.102` (کمدها) روی پورت `{hwOpts.AccessTerminal102Port}`");
        sb.AppendLine($"- **کل کمدها و بردها:** ۸۴ کمد روی ۶ برد (`.201` تا `.206` روی پورت `{hwOpts.DefaultLockerBoardPort}`)");
        sb.AppendLine();
        sb.AppendLine("## ۱. توپولوژی شبکه (دو مودم هم‌زمان)");
        if (net.HasDualModemSetup)
        {
            sb.AppendLine($"- **مودم اینترنت (هوش مصنوعی / گیت‌هاب):** {net.InternetModemNic}");
            sb.AppendLine($"- **مودم سخت‌افزار باشگاه (کمدها و دستگاه‌ها):** {net.HardwareModemNic}");
            sb.AppendLine($"- **IP اختصاصی قفل‌شده برای سخت‌افزار (`LocalBindIp`):** `{(string.IsNullOrWhiteSpace(hwOpts.LocalBindIp) ? "خودکار (توصیه: قفل شود)" : hwOpts.LocalBindIp)}`");
        }
        else
        {
            sb.AppendLine($"- **کارت‌های شبکه فعال:** {string.Join(" | ", net.ActiveNics.Select(n => $"{n.Name} ({n.IpAddress})"))}");
            sb.AppendLine($"- **`LocalBindIp`:** `{(string.IsNullOrWhiteSpace(hwOpts.LocalBindIp) ? "خودکار" : hwOpts.LocalBindIp)}`");
        }
        if (!string.IsNullOrWhiteSpace(net.ConflictWarning)) sb.AppendLine($"- **هشدار:** {net.ConflictWarning}");
        if (!string.IsNullOrWhiteSpace(net.VpnWarning)) sb.AppendLine($"- **یادآوری VPN:** {net.VpnWarning}");
        sb.AppendLine();
        sb.AppendLine("## ۲. آمار زنده پذیرش و گزارش ۳۰ روزه");
        sb.AppendLine($"- **اعضای فعال:** {dash.ActiveMembersCount:N0} نفر | **نزدیک به اتمام:** {dash.ExpiringSoonMembersCount:N0} نفر");
        sb.AppendLine($"- **ورود امروز:** {dash.TodayEntriesCount:N0} مورد | **کمدهای اشغال:** {dash.OccupiedLockersCount}/{dash.TotalEnabledLockersCount} (معوق: {dash.OverdueLockersCount})");
        sb.AppendLine($"- **درآمد امروز:** {dash.TodayRevenueIrr / 10:N0} تومان | **درآمد ۳۰ روز گذشته:** {clubRep.TotalRevenueIrr / 10:N0} تومان");
        sb.AppendLine($"- **کل مانده بدهی اعضا:** {clubRep.TotalDebtIrr / 10:N0} تومان | **تخفیف‌های ثبت‌شده (۳۰ روز):** {clubRep.TotalDiscountIrr / 10:N0} تومان");
        sb.AppendLine($"- **بکاپ‌های تاییدشده SQL:** {backups.Count} فایل{(backups.FirstOrDefault() is { } bLatest ? $" (آخرین: `{bLatest.FileName}`)" : "")}");
        sb.AppendLine();
        if (repairedActions.Count > 0)
        {
            sb.AppendLine("## ۳. اقدامات اصلاحی خودکار انجام‌شده");
            foreach (var a in repairedActions) sb.AppendLine($"- ✅ {a}");
            sb.AppendLine();
        }
        if (!string.IsNullOrWhiteSpace(note))
        {
            sb.AppendLine("## یادداشت تحلیلی");
            sb.AppendLine(note);
            sb.AppendLine();
        }
        sb.AppendLine("## ۴. خروجی دقیق تست‌های خودکار (JSON)");
        sb.AppendLine("```json");
        sb.AppendLine(selfTestsJson);
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("## ۵. وضعیت جزئیات سخت‌افزار و عیب‌یابی (JSON)");
        sb.AppendLine("```json");
        sb.AppendLine(JsonSerializer.Serialize(diagObj, JsonOpts));
        sb.AppendLine("```");

        var content = sb.ToString();
        await File.WriteAllTextAsync(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct).ConfigureAwait(false);

        return new
        {
            ok = true,
            action,
            repairedActions,
            fileName,
            filePath = fullPath,
            createdAtJalali = jalaliNow,
            summary = $"فایل گزارش کامل «{fileName}» ساخته و در پوشه exports ذخیره شد ({repairedActions.Count} اقدام اصلاحی نرم‌افزاری).",
            content
        };
    }

    public static string ResolveExportsDirectory()
    {
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && cur is not null; i++)
        {
            if (File.Exists(Path.Combine(cur.FullName, "ClubOS.sln")))
            {
                return Path.Combine(cur.FullName, "exports");
            }
            cur = cur.Parent;
        }
        var cwdExports = Path.Combine(Environment.CurrentDirectory, "exports");
        return Directory.Exists(Path.Combine(Environment.CurrentDirectory, "src")) ? cwdExports : Path.Combine(AppContext.BaseDirectory, "exports");
    }

    private async Task<object> ExecuteUiLayoutAsync(IBrandSettingsService brandService, JsonObject? args, CancellationToken ct)
    {
        var layout = _layoutService.GetCurrent();
        var updated = false;

        if (args?["lockerCardSize"] is JsonNode szNode)
        {
            layout.LockerCardSize = szNode.GetValue<string>();
            updated = true;
        }
        if (args?["fontScalePercent"] is JsonNode fsNode)
        {
            layout.FontScalePercent = fsNode.GetValue<int>();
            updated = true;
        }
        if (args?["sidebarWidthPx"] is JsonNode swNode)
        {
            layout.SidebarWidthPx = swNode.GetValue<int>();
            updated = true;
        }

        if (updated)
        {
            _layoutService.Save(layout);
        }

        var brand = await brandService.GetBrandProfileAsync(ct).ConfigureAwait(false);
        return new
        {
            updated,
            brand = new { brand.ClubName, brand.ActiveSkinKey, brand.LogoFilePath },
            availableSkins = SkinCatalog.AvailableSkins.Select(s => s.Key),
            layout = _layoutService.GetCurrent(),
            layoutConfigFile = _layoutService.ConfigFilePath
        };
    }

    private void AppendLog(McpCallLogEntry entry)
    {
        _recentLogs.Enqueue(entry);
        while (_recentLogs.Count > 50 && _recentLogs.TryDequeue(out _)) { }
        LogAdded?.Invoke();
    }

    private static int GetInt(JsonObject? obj, string key, int fallback)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out var node) || node is null) return fallback;
        return node.GetValueKind() == JsonValueKind.Number ? node.GetValue<int>() : (int.TryParse(node.ToString(), out var v) ? v : fallback);
    }

    private static long GetLong(JsonObject? obj, string key, long fallback)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out var node) || node is null) return fallback;
        return node.GetValueKind() == JsonValueKind.Number ? node.GetValue<long>() : (long.TryParse(node.ToString(), out var v) ? v : fallback);
    }

    private static string BuildJsonRpcResult(JsonNode? id, JsonNode result) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result
        }.ToJsonString(JsonOpts);

    private static string BuildJsonRpcError(JsonNode? id, int code, string message) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        }.ToJsonString(JsonOpts);
}
