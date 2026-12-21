using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClubOS.Application.DTOs;
using ClubOS.Application.Services;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Services;

public sealed class HardwareBridgeAndBiometricsService : IHardwareBridgeAndBiometricsService
{
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly ILockerController _lockerController;
    private readonly int _settingsCacheTtlSeconds;
    private readonly int _mappingCacheTtlSeconds;

    private readonly ConcurrentDictionary<string, BridgeCommandSnapshot> _commands = new();
    private readonly ConcurrentQueue<string> _offlineCommandQueue = new();

    // Borna LockerPatch TTL caches: settings=30s, mapping=60s
    private readonly ConcurrentDictionary<int, (string BoardIp, int TcpPort, int BoardPort, string? Label, DateTime ExpiresUtc)> _lockerMappingCache = new();
    private DateTime _settingsCacheExpiresUtc = DateTime.MinValue;
    private int _cachedDefaultOpenSeconds = 30;

    public HardwareBridgeAndBiometricsService(
        IDbContextFactory<ClubOsDbContext> dbFactory,
        ILockerController lockerController,
        int settingsCacheTtlSeconds = 30,
        int mappingCacheTtlSeconds = 60)
    {
        _dbFactory = dbFactory;
        _lockerController = lockerController;
        _settingsCacheTtlSeconds = settingsCacheTtlSeconds;
        _mappingCacheTtlSeconds = mappingCacheTtlSeconds;
    }

    private static string ResolveBridgeSecret()
    {
        var env = Environment.GetEnvironmentVariable("CLUBOS_BRIDGE_SECRET");
        return string.IsNullOrWhiteSpace(env) ? "clubos-dev-bridge-token" : env.Trim();
    }

    public bool ValidateBridgeToken(string? providedToken)
    {
        if (string.IsNullOrWhiteSpace(providedToken))
        {
            return false;
        }

        var secret = ResolveBridgeSecret();
        var trimmed = providedToken.Trim();

        // Mode 1: Direct shared token match (constant-time comparison)
        if (CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(trimmed),
                Encoding.UTF8.GetBytes(secret)))
        {
            return true;
        }

        // Mode 2: Signed device token format "bridgeId:unixSeconds:hmacSha256Hex"
        var parts = trimmed.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[1], out var ts))
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - ts) > 300) // 5-minute replay window
        {
            return false;
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var payload = $"{parts[0]}:{parts[1]}";
        var expectedHex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        var actualHex = parts[2].ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedHex),
            Encoding.UTF8.GetBytes(actualHex));
    }

    public string GetBridgeTokenHint()
    {
        var envSet = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CLUBOS_BRIDGE_SECRET"));
        return envSet ? "CLUBOS_BRIDGE_SECRET (env configured)" : "clubos-dev-bridge-token (dev default)";
    }

    public async Task<IReadOnlyList<HardwareDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.HardwareDevices
            .AsNoTracking()
            .OrderBy(d => d.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<DeviceEvent> RecordHeartbeatAsync(BridgeHeartbeatRequest request, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var nowUtc = DateTime.UtcNow;

        if (request.DeviceId.HasValue)
        {
            var device = await db.HardwareDevices.FirstOrDefaultAsync(d => d.Id == request.DeviceId.Value, ct).ConfigureAwait(false);
            if (device is not null)
            {
                device.IsOnline = request.IsOnline;
                device.LastPingMs = request.LatencyMs;
                device.LastSeenUtc = nowUtc;
            }
        }

        var ev = new DeviceEvent
        {
            DeviceId = request.DeviceId,
            BridgeId = string.IsNullOrWhiteSpace(request.BridgeId) ? "local-bridge-01" : request.BridgeId.Trim(),
            EventType = "heartbeat",
            Status = BridgeCommandStatus.Acknowledged,
            PayloadJson = JsonSerializer.Serialize(new
            {
                request.FirmwareVersion,
                request.LatencyMs,
                request.IsOnline
            }),
            CreatedAtUtc = nowUtc
        };

        db.DeviceEvents.Add(ev);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return ev;
    }

    public async Task<BridgeCommandSnapshot> EnqueueDeviceCommandAsync(BridgeCommandRequest request, CancellationToken ct = default)
    {
        var commandId = $"cmd_{Guid.NewGuid():N}";
        var nowUtc = DateTime.UtcNow;

        var snapshot = new BridgeCommandSnapshot(
            commandId,
            request.DeviceId,
            request.CommandType.Trim(),
            string.IsNullOrWhiteSpace(request.PayloadJson) ? "{}" : request.PayloadJson,
            BridgeCommandStatus.Queued,
            null,
            nowUtc,
            null);

        _commands[commandId] = snapshot;
        _offlineCommandQueue.Enqueue(commandId);

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        db.DeviceEvents.Add(new DeviceEvent
        {
            DeviceId = request.DeviceId,
            BridgeId = "clubos-core",
            EventType = "command_queued",
            CommandId = commandId,
            Status = BridgeCommandStatus.Queued,
            PayloadJson = JsonSerializer.Serialize(new
            {
                request.CommandType,
                request.TimeoutMs,
                Payload = snapshot.PayloadJson
            }),
            CreatedAtUtc = nowUtc
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return snapshot;
    }

    public IReadOnlyList<BridgeCommandSnapshot> DrainPendingCommandsForBridge(int? deviceId = null)
    {
        var drained = new List<BridgeCommandSnapshot>();
        var requeue = new List<string>();

        while (_offlineCommandQueue.TryDequeue(out var cmdId))
        {
            if (!_commands.TryGetValue(cmdId, out var snap))
            {
                continue;
            }

            if (snap.Status != BridgeCommandStatus.Queued)
            {
                continue;
            }

            if (deviceId.HasValue && snap.DeviceId != deviceId.Value)
            {
                requeue.Add(cmdId);
                continue;
            }

            var dispatched = snap with { Status = BridgeCommandStatus.Dispatched };
            _commands[cmdId] = dispatched;
            drained.Add(dispatched);
        }

        foreach (var id in requeue)
        {
            _offlineCommandQueue.Enqueue(id);
        }

        return drained;
    }

    public async Task<BridgeCommandSnapshot?> AcknowledgeCommandAsync(
        string commandId,
        bool succeeded,
        string? message = null,
        CancellationToken ct = default)
    {
        if (!_commands.TryGetValue(commandId, out var current))
        {
            return null;
        }

        var nowUtc = DateTime.UtcNow;
        var nextStatus = succeeded
            ? BridgeCommandStatus.Acknowledged
            : (message?.Contains("timeout", StringComparison.OrdinalIgnoreCase) == true
                ? BridgeCommandStatus.TimedOut
                : BridgeCommandStatus.Failed);

        var updated = current with
        {
            Status = nextStatus,
            AckMessage = message,
            CompletedAtUtc = nowUtc
        };
        _commands[commandId] = updated;

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        db.DeviceEvents.Add(new DeviceEvent
        {
            DeviceId = updated.DeviceId,
            BridgeId = "local-bridge",
            EventType = succeeded ? "command_ack" : "command_timeout",
            CommandId = commandId,
            Status = nextStatus,
            PayloadJson = JsonSerializer.Serialize(new { succeeded, message }),
            CreatedAtUtc = nowUtc
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return updated;
    }

    public async Task<LockerCommandResult> OpenLockerWithAuditAsync(
        int lockerNumber,
        string actor = "Reception",
        CancellationToken ct = default)
    {
        var nowUtc = DateTime.UtcNow;

        // 1. Settings TTL cache (30s)
        if (nowUtc >= _settingsCacheExpiresUtc)
        {
            await using var settingsDb = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var brand = await settingsDb.BrandProfiles.AsNoTracking().FirstOrDefaultAsync(ct).ConfigureAwait(false);
            _cachedDefaultOpenSeconds = brand?.DefaultLockerOpenSeconds ?? 30;
            _settingsCacheExpiresUtc = nowUtc.AddSeconds(_settingsCacheTtlSeconds);
        }

        // 2. Locker-to-controller mapping TTL cache (60s)
        if (!_lockerMappingCache.TryGetValue(lockerNumber, out var mapping) || nowUtc >= mapping.ExpiresUtc)
        {
            await using var mapDb = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var locker = await mapDb.Lockers
                .AsNoTracking()
                .Include(l => l.Board)
                .FirstOrDefaultAsync(l => l.LockerNumber == lockerNumber, ct)
                .ConfigureAwait(false);

            if (locker is null || locker.Board is null)
            {
                return new LockerCommandResult(false, lockerNumber, string.Empty, 0, 0, 0, false, $"کمد شماره {lockerNumber} یافت نشد.");
            }

            mapping = (
                locker.Board.IpAddress,
                locker.Board.TcpPort,
                locker.BoardPortZeroBased,
                locker.LockerLabel ?? $"L-{locker.LockerNumber}",
                nowUtc.AddSeconds(_mappingCacheTtlSeconds));
            _lockerMappingCache[lockerNumber] = mapping;
        }

        // 3. Execute resilient Wi-Fi/RFM controller command (1500ms timeout, 3 retries/150ms, 1500ms debounce, 60ms gap)
        var result = await _lockerController.OpenLockerAsync(
            lockerNumber,
            mapping.BoardIp,
            mapping.BoardPort,
            _cachedDefaultOpenSeconds * 1000,
            ct).ConfigureAwait(false);

        var wasDebounced = result.WasDebounced;
        var eventType = wasDebounced
            ? LockerEventType.Debounced
            : (result.Succeeded ? LockerEventType.Opened : LockerEventType.OpenFailed);

        await using var auditDb = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        auditDb.LockerEvents.Add(new LockerEvent
        {
            LockerNumber = lockerNumber,
            EventType = eventType,
            BoardIp = mapping.BoardIp,
            AttemptsUsed = result.AttemptsUsed,
            ElapsedMs = result.ElapsedMs,
            WasDebounced = wasDebounced,
            Actor = string.IsNullOrWhiteSpace(actor) ? "Reception" : actor.Trim(),
            Details = result.ErrorMessage ?? (result.Succeeded ? "OK" : "Failed"),
            CreatedAtUtc = DateTime.UtcNow
        });
        await auditDb.SaveChangesAsync(ct).ConfigureAwait(false);

        return result;
    }

    public async Task<IReadOnlyList<LockerZone>> GetLockerZonesAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.LockerZones
            .AsNoTracking()
            .Where(z => z.IsActive)
            .OrderBy(z => z.StartNumber)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LockerEvent>> GetRecentLockerEventsAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.LockerEvents
            .AsNoTracking()
            .OrderByDescending(e => e.Id)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<MemberCredential> AddMemberCredentialAsync(CreateCredentialRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.CredentialValue))
        {
            throw new ArgumentException("مقدار اعتبارسنجی (کارت/بارکد/شناسه بیومتریک) الزامی است.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var memberExists = await db.Members.AnyAsync(m => m.Id == request.MemberId, ct).ConfigureAwait(false);
        if (!memberExists)
        {
            throw new InvalidOperationException("عضو مورد نظر یافت نشد.");
        }

        var cred = new MemberCredential
        {
            MemberId = request.MemberId,
            CredentialType = request.CredentialType,
            CredentialValue = request.CredentialValue.Trim(),
            DeviceUserId = string.IsNullOrWhiteSpace(request.DeviceUserId) ? null : request.DeviceUserId.Trim(),
            DeviceId = request.DeviceId,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.MemberCredentials.Add(cred);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return cred;
    }

    public async Task<IReadOnlyList<MemberCredential>> GetMemberCredentialsAsync(int memberId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.MemberCredentials
            .AsNoTracking()
            .Where(c => c.MemberId == memberId && c.IsActive)
            .OrderByDescending(c => c.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<DeviceSyncJob> EnqueueSyncJobAsync(CreateDeviceSyncJobRequest request, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var deviceExists = await db.HardwareDevices.AnyAsync(d => d.Id == request.DeviceId, ct).ConfigureAwait(false);
        if (!deviceExists)
        {
            throw new InvalidOperationException("دستگاه مورد نظر یافت نشد.");
        }

        var payload = string.IsNullOrWhiteSpace(request.PayloadJson)
            ? JsonSerializer.Serialize(new { request.DeviceId, Action = request.Action.ToString(), request.MemberId })
            : request.PayloadJson;

        var job = new DeviceSyncJob
        {
            DeviceId = request.DeviceId,
            MemberId = request.MemberId,
            Action = request.Action,
            Status = DeviceSyncStatus.Pending,
            PayloadJson = payload,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.DeviceSyncJobs.Add(job);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        // Also enqueue a corresponding command for the Local Hardware Bridge
        await EnqueueDeviceCommandAsync(new BridgeCommandRequest(
            request.DeviceId,
            $"biometric_{request.Action.ToString().ToLowerInvariant()}",
            JsonSerializer.Serialize(new
            {
                sync_job_id = job.Id,
                action = request.Action.ToString(),
                member_id = request.MemberId,
                payload
            })), ct).ConfigureAwait(false);

        return job;
    }

    public async Task<DeviceSyncJob?> UpdateSyncJobStatusAsync(
        long jobId,
        DeviceSyncStatus status,
        string? resultMessage = null,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var job = await db.DeviceSyncJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct).ConfigureAwait(false);
        if (job is null)
        {
            return null;
        }

        job.Status = status;
        job.ResultMessage = resultMessage;
        if (status is DeviceSyncStatus.Success or DeviceSyncStatus.Failed)
        {
            job.CompletedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return job;
    }

    public async Task<IReadOnlyList<DeviceSyncJob>> GetSyncJobsAsync(int? deviceId = null, int limit = 50, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var query = db.DeviceSyncJobs.AsNoTracking().AsQueryable();
        if (deviceId.HasValue)
        {
            query = query.Where(j => j.DeviceId == deviceId.Value);
        }

        return await query
            .OrderByDescending(j => j.Id)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public Task<BridgeCommandSnapshot> SendLcdRemainingSessionsAsync(LcdDisplayCommandRequest request, CancellationToken ct = default)
    {
        var lockerLabel = !string.IsNullOrWhiteSpace(request.LockerLabel)
            ? request.LockerLabel
            : (request.LockerNumber.HasValue ? $"L-{request.LockerNumber.Value}" : null);

        var displayMessage = !string.IsNullOrWhiteSpace(request.CustomLine)
            ? request.CustomLine
            : $"جلسات باقی‌مانده: {request.RemainingSessions}" + (lockerLabel is not null ? $" | کمد {lockerLabel}" : string.Empty);

        var payload = JsonSerializer.Serialize(new
        {
            member_number = request.MemberNumber,
            member_name = request.MemberName,
            locker_number = request.LockerNumber,
            locker_label = lockerLabel,
            remaining_sessions = request.RemainingSessions,
            display_message = displayMessage
        });

        return EnqueueDeviceCommandAsync(new BridgeCommandRequest(
            request.DeviceId,
            "lcd_display",
            payload,
            2000), ct);
    }
}
