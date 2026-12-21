using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using Microsoft.Extensions.DependencyInjection;

namespace ClubOS.Desktop.Services;

public sealed class ClubOsV1ApiRouter
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IServiceScopeFactory _scopeFactory;

    public ClubOsV1ApiRouter(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<(int StatusCode, string Json)> HandleAsync(
        string method,
        string path,
        string? queryString,
        string body,
        string? bridgeToken,
        CancellationToken ct = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var subs = scope.ServiceProvider.GetRequiredService<ISubscriptionUpgradeService>();
            var finance = scope.ServiceProvider.GetRequiredService<IFinanceSplitService>();
            var bridge = scope.ServiceProvider.GetRequiredService<IHardwareBridgeAndBiometricsService>();
            var reception = scope.ServiceProvider.GetRequiredService<IReceptionService>();

            var node = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);

            // ====================================================================
            // 1. core_subscriptions
            // ====================================================================
            if (method == "GET" && path == "/api/v1/disciplines")
            {
                var list = await subs.GetDisciplinesAsync(ct).ConfigureAwait(false);
                return Ok(new { items = list });
            }

            if (method == "POST" && path == "/api/v1/disciplines")
            {
                var code = node?["code"]?.GetValue<string>() ?? string.Empty;
                var name = node?["name"]?.GetValue<string>() ?? string.Empty;
                var created = await subs.CreateDisciplineAsync(code, name, ct).ConfigureAwait(false);
                return (201, JsonSerializer.Serialize(created, JsonOpts));
            }

            if (method == "GET" && path == "/api/v1/schedules")
            {
                var list = await subs.GetSchedulesAsync(ct).ConfigureAwait(false);
                return Ok(new
                {
                    items = list.Select(s => new
                    {
                        s.Id,
                        s.DisciplineId,
                        disciplineName = s.Discipline?.Name,
                        s.FacilityId,
                        s.Title,
                        dayOfWeek = (int)s.DayOfWeek,
                        dayName = s.DayOfWeek.ToString(),
                        startTime = s.StartTime.ToString(@"hh\:mm"),
                        endTime = s.EndTime.ToString(@"hh\:mm"),
                        s.Capacity,
                        allowedGender = s.AllowedGender.ToString(),
                        s.IsActive
                    })
                });
            }

            if (method == "POST" && path == "/api/v1/schedules")
            {
                var input = new SessionScheduleInput(
                    node?["disciplineId"]?.GetValue<int?>(),
                    node?["facilityId"]?.GetValue<string>() ?? "MAIN_HALL",
                    node?["title"]?.GetValue<string>() ?? "سانس عمومی",
                    (DayOfWeek)(node?["dayOfWeek"]?.GetValue<int>() ?? 6),
                    node?["startTime"]?.GetValue<string>() ?? "08:00",
                    node?["endTime"]?.GetValue<string>() ?? "10:00",
                    node?["capacity"]?.GetValue<int>() ?? 40,
                    ParseEnum(node?["allowedGender"]?.GetValue<string>(), Gender.Unknown));
                var created = await subs.CreateScheduleAsync(input, ct).ConfigureAwait(false);
                return (201, JsonSerializer.Serialize(created, JsonOpts));
            }

            if (method == "GET" && path == "/api/v1/plans")
            {
                var plans = await subs.GetPlansWithDisciplinesAsync(ct).ConfigureAwait(false);
                return Ok(new
                {
                    items = plans.Select(p => new
                    {
                        p.Id,
                        p.Title,
                        p.DurationDays,
                        p.TotalSessions,
                        p.AllowsUnlimitedSessions,
                        p.PriceIrr,
                        priceToman = p.PriceIrr / 10,
                        p.WeeklyLimit,
                        p.MinPaymentIrr,
                        disciplines = p.PlanDisciplines.Select(d => new
                        {
                            d.DisciplineId,
                            disciplineName = d.Discipline?.Name ?? string.Empty,
                            d.SessionLimit,
                            d.WeeklyLimit
                        })
                    })
                });
            }

            if (method == "POST" && path == "/api/v1/plans")
            {
                var discList = new List<PlanDisciplineInput>();
                if (node?["disciplines"] is JsonArray arr)
                {
                    foreach (var el in arr)
                    {
                        if (el is null) continue;
                        discList.Add(new PlanDisciplineInput(
                            el["disciplineId"]?.GetValue<int>() ?? 0,
                            el["sessionLimit"]?.GetValue<int>() ?? 12,
                            el["weeklyLimit"]?.GetValue<int?>()));
                    }
                }

                var req = new CreateMultiSportPlanRequest(
                    node?["title"]?.GetValue<string>() ?? string.Empty,
                    node?["durationDays"]?.GetValue<int>() ?? 30,
                    node?["priceIrr"]?.GetValue<long>() ?? 0,
                    node?["weeklyLimit"]?.GetValue<int?>(),
                    node?["minPaymentIrr"]?.GetValue<long>() ?? 0,
                    discList);

                var created = await subs.CreateMultiSportPlanAsync(req, ct).ConfigureAwait(false);
                return (201, JsonSerializer.Serialize(new { created.Id, created.Title, created.TotalSessions, created.WeeklyLimit }, JsonOpts));
            }

            if (method == "POST" && path == "/api/v1/subscriptions")
            {
                var req = new EnrollSubscriptionRequest(
                    node?["memberId"]?.GetValue<int>() ?? 0,
                    node?["planId"]?.GetValue<int>() ?? 0,
                    node?["additionalDays"]?.GetValue<int>() ?? 0,
                    node?["discountPercent"]?.GetValue<decimal>() ?? 0m,
                    node?["discountFixedIrr"]?.GetValue<long>() ?? 0,
                    node?["paidAmountIrr"]?.GetValue<long>() ?? 0,
                    ParseEnum(node?["paymentMethod"]?.GetValue<string>(), PaymentMethod.CardPos),
                    null);

                var created = await subs.EnrollMemberAsync(req, ct).ConfigureAwait(false);
                return (201, JsonSerializer.Serialize(new
                {
                    created.Id,
                    created.MemberId,
                    created.PlanId,
                    startDateShamsi = PersianDateHelper.ToPersianDate(created.StartDate),
                    endDateShamsi = PersianDateHelper.ToPersianDate(created.EndDate),
                    created.AdditionalDays,
                    created.TotalSessions,
                    created.RemainingSessions,
                    created.WeeklyLimit,
                    status = created.Status.ToString()
                }, JsonOpts));
            }

            var memberSubMatch = Regex.Match(path, @"^/api/v1/members/(\d+)/subscriptions$");
            if (method == "GET" && memberSubMatch.Success)
            {
                var memberId = int.Parse(memberSubMatch.Groups[1].Value);
                var list = await subs.GetMemberSubscriptionsAsync(memberId, ct).ConfigureAwait(false);
                return Ok(new
                {
                    memberId,
                    items = list.Select(s => new
                    {
                        s.Id,
                        s.PlanId,
                        startDateUtc = s.StartDate,
                        endDateUtc = s.EndDate,
                        startDateShamsi = PersianDateHelper.ToPersianDate(s.StartDate),
                        endDateShamsi = PersianDateHelper.ToPersianDate(s.EndDate),
                        s.AdditionalDays,
                        s.TotalSessions,
                        s.UsedSessions,
                        s.RemainingSessions,
                        s.WeeklyLimit,
                        s.TotalAmountIrr,
                        s.DiscountIrr,
                        s.PaidAmountIrr,
                        s.DebtAmountIrr,
                        status = s.Status.ToString(),
                        disciplines = s.DisciplineUsages.Select(u => new
                        {
                            u.DisciplineId,
                            disciplineName = u.Discipline?.Name ?? string.Empty,
                            u.SessionLimit,
                            u.UsedSessions,
                            u.RemainingSessions,
                            u.WeeklyLimit
                        })
                    })
                });
            }

            if (method == "POST" && path == "/api/v1/attendance/checkin")
            {
                var memberId = node?["memberId"]?.GetValue<int>() ?? 0;
                var disciplineId = node?["disciplineId"]?.GetValue<int?>();
                var lockerNumber = node?["lockerNumber"]?.GetValue<int?>();
                var result = await subs.CheckInWithRulesAsync(memberId, disciplineId, lockerNumber, ct).ConfigureAwait(false);
                return Ok(result);
            }

            // ====================================================================
            // 2. core_finance_split
            // ====================================================================
            if (method == "POST" && path == "/api/v1/payments")
            {
                var splits = new List<PaymentSplitInput>();
                if (node?["splits"] is JsonArray arr)
                {
                    foreach (var el in arr)
                    {
                        if (el is null) continue;
                        splits.Add(new PaymentSplitInput(
                            ParseEnum(el["method"]?.GetValue<string>(), PaymentMethod.CardPos),
                            el["amountIrr"]?.GetValue<long>() ?? 0,
                            el["referenceNumber"]?.GetValue<string>()));
                    }
                }

                var req = new RecordSplitPaymentRequest(
                    node?["idempotencyKey"]?.GetValue<string>() ?? $"pay-{Guid.NewGuid():N}",
                    node?["memberId"]?.GetValue<int?>(),
                    node?["subscriptionId"]?.GetValue<int?>(),
                    node?["cashRegisterId"]?.GetValue<int?>(),
                    node?["incomeCenterId"]?.GetValue<int?>(),
                    node?["shahriehIrr"]?.GetValue<long>() ?? 0,
                    node?["registrationFeeIrr"]?.GetValue<long>() ?? 0,
                    node?["insuranceFeeIrr"]?.GetValue<long>() ?? 0,
                    node?["lockerFeeIrr"]?.GetValue<long>() ?? 0,
                    node?["discountPercent"]?.GetValue<decimal>() ?? 0m,
                    node?["discountFixedIrr"]?.GetValue<long>() ?? 0,
                    node?["taxRatePercent"]?.GetValue<decimal>() ?? 0m,
                    node?["roundingStepIrr"]?.GetValue<long>() ?? 0,
                    splits,
                    node?["notes"]?.GetValue<string>(),
                    node?["recordedBy"]?.GetValue<string>() ?? "Reception");

                var result = await finance.RecordSplitPaymentAsync(req, ct).ConfigureAwait(false);
                return Ok(result);
            }

            var refundMatch = Regex.Match(path, @"^/api/v1/subscriptions/(\d+)/refund$");
            if (method == "POST" && refundMatch.Success)
            {
                var subId = int.Parse(refundMatch.Groups[1].Value);
                var req = new RefundSubscriptionRequest(
                    node?["idempotencyKey"]?.GetValue<string>() ?? $"ref-{subId}-{Guid.NewGuid():N}",
                    subId,
                    node?["refundAmountIrr"]?.GetValue<long>() ?? 0,
                    ParseEnum(node?["refundMethod"]?.GetValue<string>(), PaymentMethod.BankTransfer),
                    node?["reason"]?.GetValue<string>() ?? "انصراف عضو",
                    node?["deactivateSubscription"]?.GetValue<bool>() ?? true,
                    node?["processedBy"]?.GetValue<string>() ?? "Manager");

                var result = await finance.RefundSubscriptionAsync(req, ct).ConfigureAwait(false);
                return Ok(result);
            }

            if (method == "GET" && path == "/api/v1/finance/daily-close")
            {
                DateTime? targetDate = null;
                var dateParam = ReadQueryParam(queryString, "date");
                if (!string.IsNullOrWhiteSpace(dateParam) && DateTime.TryParse(dateParam, out var parsed))
                {
                    targetDate = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                }
                var report = await finance.GetDailyCloseReportAsync(targetDate, ct).ConfigureAwait(false);
                return Ok(report);
            }

            if (method == "GET" && path == "/api/v1/finance/centers")
            {
                var income = await finance.GetIncomeCentersAsync(ct).ConfigureAwait(false);
                var cost = await finance.GetCostCentersAsync(ct).ConfigureAwait(false);
                return Ok(new { incomeCenters = income, costCenters = cost });
            }

            // ====================================================================
            // 3. hw_bridge_agent
            // ====================================================================
            if (method == "GET" && path == "/api/v1/devices")
            {
                var devices = await bridge.GetDevicesAsync(ct).ConfigureAwait(false);
                return Ok(new
                {
                    bridgeTokenHint = bridge.GetBridgeTokenHint(),
                    wsEndpoint = "/ws/bridge/events",
                    items = devices.Select(d => new
                    {
                        d.Id,
                        d.Name,
                        kind = d.Kind.ToString(),
                        protocol = d.Protocol.ToString(),
                        d.Address,
                        d.ListenPort,
                        d.ControlPort,
                        d.DoorId,
                        d.TriggersGate,
                        d.TriggersLockerOnly,
                        d.JustForShow,
                        d.DoNotOpenLocker,
                        d.LockerZoneId,
                        d.SupportsEnrollment,
                        d.IsEnabled,
                        d.IsOnline,
                        d.LastPingMs,
                        d.LastSeenUtc
                    })
                });
            }

            var devCmdMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/command$");
            if (method == "POST" && devCmdMatch.Success)
            {
                var deviceId = int.Parse(devCmdMatch.Groups[1].Value);
                var req = new BridgeCommandRequest(
                    deviceId,
                    node?["commandType"]?.GetValue<string>() ?? "ping",
                    node?["payload"]?.ToJsonString() ?? node?["payloadJson"]?.GetValue<string>() ?? "{}",
                    node?["timeoutMs"]?.GetValue<int>() ?? 3000);
                var snap = await bridge.EnqueueDeviceCommandAsync(req, ct).ConfigureAwait(false);
                return Ok(snap);
            }

            var devHbMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/heartbeat$");
            if (method == "POST" && devHbMatch.Success)
            {
                if (!string.IsNullOrEmpty(bridgeToken) && !bridge.ValidateBridgeToken(bridgeToken))
                {
                    return (401, """{"error":"Invalid X-Bridge-Token"}""");
                }
                var deviceId = int.Parse(devHbMatch.Groups[1].Value);
                var req = new BridgeHeartbeatRequest(
                    node?["bridgeId"]?.GetValue<string>() ?? "local-bridge-01",
                    deviceId,
                    node?["firmwareVersion"]?.GetValue<string>(),
                    node?["latencyMs"]?.GetValue<int?>(),
                    node?["isOnline"]?.GetValue<bool>() ?? true);
                var ev = await bridge.RecordHeartbeatAsync(req, ct).ConfigureAwait(false);
                return Ok(new { ev.Id, ev.DeviceId, ev.BridgeId, ev.CreatedAtUtc });
            }

            if (method == "GET" && path == "/api/v1/bridge/pending")
            {
                if (!bridge.ValidateBridgeToken(bridgeToken))
                {
                    return (401, """{"error":"Unauthorized bridge token"}""");
                }
                int? devId = int.TryParse(ReadQueryParam(queryString, "deviceId"), out var parsedDev) ? parsedDev : null;
                var pending = bridge.DrainPendingCommandsForBridge(devId);
                return Ok(new { commands = pending });
            }

            if (method == "POST" && path == "/api/v1/bridge/ack")
            {
                if (!bridge.ValidateBridgeToken(bridgeToken))
                {
                    return (401, """{"error":"Unauthorized bridge token"}""");
                }
                var commandId = node?["commandId"]?.GetValue<string>() ?? string.Empty;
                var succeeded = node?["succeeded"]?.GetValue<bool>() ?? false;
                var message = node?["message"]?.GetValue<string>();
                var updated = await bridge.AcknowledgeCommandAsync(commandId, succeeded, message, ct).ConfigureAwait(false);
                return updated is null ? (404, """{"error":"Command not found"}""") : Ok(updated);
            }

            // ====================================================================
            // 4. hw_smart_lockers
            // ====================================================================
            var lockerOpenMatch = Regex.Match(path, @"^/api/v1/lockers/(\d+)/open$");
            if (method == "POST" && lockerOpenMatch.Success)
            {
                var lockerNumber = int.Parse(lockerOpenMatch.Groups[1].Value);
                var actor = node?["actor"]?.GetValue<string>() ?? "Reception";
                var result = await bridge.OpenLockerWithAuditAsync(lockerNumber, actor, ct).ConfigureAwait(false);
                return Ok(result);
            }

            if (method == "POST" && path == "/api/v1/lockers/assign")
            {
                var memberId = node?["memberId"]?.GetValue<int>() ?? 0;
                var lockerNumber = node?["lockerNumber"]?.GetValue<int?>();
                var permanent = node?["permanent"]?.GetValue<bool>() ?? false;

                if (permanent && lockerNumber.HasValue)
                {
                    var ok = await reception.AssignReservedLockerAsync(memberId, lockerNumber.Value, ct).ConfigureAwait(false);
                    return Ok(new { succeeded = ok, memberId, lockerNumber, permanent = true });
                }

                var targetLocker = lockerNumber;
                if (!targetLocker.HasValue)
                {
                    var tiles = await reception.GetAllLockerTilesAsync(ct).ConfigureAwait(false);
                    targetLocker = tiles.FirstOrDefault(t => t.State == LockerState.Available && t.IsEnabled)?.LockerNumber;
                }
                if (!targetLocker.HasValue)
                {
                    return (409, """{"error":"کمد خالی در دسترس نیست."}""");
                }

                var rec = await reception.CheckInMemberToLockerAsync(targetLocker.Value, memberId, ct).ConfigureAwait(false);
                return Ok(new { succeeded = true, attendanceId = rec.Id, memberId, lockerNumber = targetLocker.Value, permanent = false });
            }

            if (method == "POST" && path == "/api/v1/lockers/release-all")
            {
                var releasedCount = await reception.ReleaseAllOccupiedLockersAsync("BulkEndOfDayRelease", ct).ConfigureAwait(false);
                return Ok(new { releasedCount, message = $"{releasedCount} کمد اشغال‌شده با موفقیت آزاد شد (کمدهای رزرو دائمی حفظ شدند)." });
            }

            if (method == "GET" && path == "/api/v1/lockers/zones")
            {
                var zones = await bridge.GetLockerZonesAsync(ct).ConfigureAwait(false);
                return Ok(new { items = zones });
            }

            if (method == "GET" && path == "/api/v1/lockers/events")
            {
                var events = await bridge.GetRecentLockerEventsAsync(50, ct).ConfigureAwait(false);
                return Ok(new { items = events });
            }

            // ====================================================================
            // 5. hw_biometrics_lcd
            // ====================================================================
            var credMatch = Regex.Match(path, @"^/api/v1/members/(\d+)/credentials$");
            if (credMatch.Success)
            {
                var memberId = int.Parse(credMatch.Groups[1].Value);
                if (method == "GET")
                {
                    var creds = await bridge.GetMemberCredentialsAsync(memberId, ct).ConfigureAwait(false);
                    return Ok(new { memberId, items = creds });
                }
                if (method == "POST")
                {
                    var req = new CreateCredentialRequest(
                        memberId,
                        ParseEnum(node?["credentialType"]?.GetValue<string>(), CredentialType.Rfid),
                        node?["credentialValue"]?.GetValue<string>() ?? string.Empty,
                        node?["deviceUserId"]?.GetValue<string>(),
                        node?["deviceId"]?.GetValue<int?>());
                    var created = await bridge.AddMemberCredentialAsync(req, ct).ConfigureAwait(false);
                    return (201, JsonSerializer.Serialize(created, JsonOpts));
                }
            }

            var syncJobsMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/sync-jobs$");
            if (method == "GET" && syncJobsMatch.Success)
            {
                var deviceId = int.Parse(syncJobsMatch.Groups[1].Value);
                var jobs = await bridge.GetSyncJobsAsync(deviceId, 50, ct).ConfigureAwait(false);
                return Ok(new { deviceId, items = jobs });
            }

            var syncUsersMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/sync-users$");
            if (method == "POST" && syncUsersMatch.Success)
            {
                var deviceId = int.Parse(syncUsersMatch.Groups[1].Value);
                var action = ParseEnum(node?["action"]?.GetValue<string>(), DeviceSyncAction.PushUser);
                var req = new CreateDeviceSyncJobRequest(
                    deviceId,
                    action,
                    node?["memberId"]?.GetValue<int?>(),
                    node?["payload"]?.ToJsonString());
                var job = await bridge.EnqueueSyncJobAsync(req, ct).ConfigureAwait(false);
                return (202, JsonSerializer.Serialize(job, JsonOpts));
            }

            var enrollMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/enroll$");
            if (method == "POST" && enrollMatch.Success)
            {
                var deviceId = int.Parse(enrollMatch.Groups[1].Value);
                var req = new CreateDeviceSyncJobRequest(
                    deviceId,
                    DeviceSyncAction.Enroll,
                    node?["memberId"]?.GetValue<int?>(),
                    node?["payload"]?.ToJsonString());
                var job = await bridge.EnqueueSyncJobAsync(req, ct).ConfigureAwait(false);
                return (202, JsonSerializer.Serialize(job, JsonOpts));
            }

            var lcdMatch = Regex.Match(path, @"^/api/v1/devices/(\d+)/lcd-display$");
            if (method == "POST" && lcdMatch.Success)
            {
                var deviceId = int.Parse(lcdMatch.Groups[1].Value);
                var req = new LcdDisplayCommandRequest(
                    deviceId,
                    node?["memberName"]?.GetValue<string>() ?? "عضو باشگاه",
                    node?["remainingSessions"]?.GetValue<int>() ?? 0,
                    node?["lockerNumber"]?.GetValue<int?>(),
                    node?["customLine"]?.GetValue<string>(),
                    node?["memberNumber"]?.GetValue<string>(),
                    node?["lockerLabel"]?.GetValue<string>());
                var snap = await bridge.SendLcdRemainingSessionsAsync(req, ct).ConfigureAwait(false);
                return Ok(snap);
            }

            return (404, JsonSerializer.Serialize(new { error = $"Unknown v1 endpoint: {method} {path}" }, JsonOpts));
        }
        catch (ArgumentException ex)
        {
            return (400, JsonSerializer.Serialize(new { error = ex.Message }, JsonOpts));
        }
        catch (InvalidOperationException ex)
        {
            return (409, JsonSerializer.Serialize(new { error = ex.Message }, JsonOpts));
        }
        catch (Exception ex)
        {
            return (500, JsonSerializer.Serialize(new { error = ex.Message }, JsonOpts));
        }
    }

    private static (int, string) Ok(object payload) => (200, JsonSerializer.Serialize(payload, JsonOpts));

    private static TEnum ParseEnum<TEnum>(string? raw, TEnum fallback) where TEnum : struct, Enum
    {
        if (!string.IsNullOrWhiteSpace(raw) && Enum.TryParse<TEnum>(raw.Trim(), ignoreCase: true, out var parsed))
        {
            return parsed;
        }
        return fallback;
    }

    private static string? ReadQueryParam(string? queryString, string key)
    {
        if (string.IsNullOrWhiteSpace(queryString)) return null;
        var clean = queryString.TrimStart('?');
        foreach (var pair in clean.Split('&', StringSplitOptions.RemoveEmptyEntries))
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
}
