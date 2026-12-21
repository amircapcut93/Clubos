using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ClubOS.Application.Services;

namespace ClubOS.Infrastructure.Services;

public sealed class MobileDeviceTokenStore : IMobileDeviceTokenStore
{
    private sealed class StoredToken
    {
        public string TokenId { get; set; } = string.Empty;
        public string DeviceLabel { get; set; } = string.Empty;
        public MobileRole Role { get; set; }
        public string TokenHashHex { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? LastSeenAtUtc { get; set; }
        public bool IsRevoked { get; set; }
    }

    private readonly string _storageFilePath;
    private readonly object _lock = new();
    private readonly List<StoredToken> _tokens = [];

    public MobileDeviceTokenStore(string? storageFilePath = null)
    {
        _storageFilePath = storageFilePath
            ?? Path.Combine(AppContext.BaseDirectory, "data", "mobile-tokens.json");
        LoadFromDisk();
    }

    public IssuedMobileTokenResult CreateToken(string deviceLabel, MobileRole role)
    {
        var label = string.IsNullOrWhiteSpace(deviceLabel) ? "Mobile Device" : deviceLabel.Trim();
        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var plaintext = $"cmob_{Convert.ToHexString(rawBytes).ToLowerInvariant()}";
        var hashHex = ComputeSha256Hex(plaintext);

        var stored = new StoredToken
        {
            TokenId = Guid.NewGuid().ToString("N")[..12],
            DeviceLabel = label,
            Role = role,
            TokenHashHex = hashHex,
            CreatedAtUtc = DateTime.UtcNow,
            IsRevoked = false
        };

        lock (_lock)
        {
            _tokens.Add(stored);
            SaveToDiskUnsafe();
        }

        return new IssuedMobileTokenResult(ToSummary(stored), plaintext);
    }

    public MobileDeviceTokenSummary? ValidateToken(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return null;
        var candidateHash = Encoding.UTF8.GetBytes(ComputeSha256Hex(rawToken.Trim()));

        lock (_lock)
        {
            foreach (var item in _tokens)
            {
                if (item.IsRevoked) continue;
                var storedHash = Encoding.UTF8.GetBytes(item.TokenHashHex);
                if (storedHash.Length == candidateHash.Length &&
                    CryptographicOperations.FixedTimeEquals(storedHash, candidateHash))
                {
                    item.LastSeenAtUtc = DateTime.UtcNow;
                    return ToSummary(item);
                }
            }
        }

        return null;
    }

    public IReadOnlyList<MobileDeviceTokenSummary> ListTokens()
    {
        lock (_lock)
        {
            return _tokens
                .OrderByDescending(t => t.CreatedAtUtc)
                .Select(ToSummary)
                .ToList();
        }
    }

    public bool RevokeToken(string tokenId)
    {
        if (string.IsNullOrWhiteSpace(tokenId)) return false;
        lock (_lock)
        {
            var found = _tokens.FirstOrDefault(t =>
                string.Equals(t.TokenId, tokenId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (found is null) return false;
            found.IsRevoked = true;
            SaveToDiskUnsafe();
            return true;
        }
    }

    private static MobileDeviceTokenSummary ToSummary(StoredToken s) =>
        new(s.TokenId, s.DeviceLabel, s.Role, s.CreatedAtUtc, s.LastSeenAtUtc, s.IsRevoked);

    private static string ComputeSha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_storageFilePath)) return;
            var json = File.ReadAllText(_storageFilePath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<List<StoredToken>>(json);
            if (parsed is not null)
            {
                lock (_lock)
                {
                    _tokens.Clear();
                    _tokens.AddRange(parsed);
                }
            }
        }
        catch
        {
            // Keep empty list if storage file is missing or corrupt.
        }
    }

    private void SaveToDiskUnsafe()
    {
        try
        {
            var dir = Path.GetDirectoryName(_storageFilePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(_tokens, new JsonSerializerOptions { WriteIndented = true });
            var temp = _storageFilePath + ".tmp";
            File.WriteAllText(temp, json, Encoding.UTF8);
            File.Move(temp, _storageFilePath, overwrite: true);
        }
        catch
        {
            // Do not crash caller on transient disk I/O error.
        }
    }
}

public sealed class MobileAuditLogService : IMobileAuditLogService
{
    private const int MaxInMemoryEntries = 500;
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly string _logsDirectory;
    private readonly object _lock = new();
    private readonly LinkedList<MobileAuditEntry> _recent = new();

    public MobileAuditLogService(string? logsDirectory = null)
    {
        _logsDirectory = logsDirectory ?? Path.Combine(AppContext.BaseDirectory, "logs");
    }

    public MobileAuditEntry Record(
        string deviceLabel,
        MobileRole role,
        string action,
        int? targetLockerNumber,
        string clientIp,
        string details)
    {
        var nowUtc = DateTime.UtcNow;
        var tehran = nowUtc.Add(TehranOffset);
        var entry = new MobileAuditEntry(
            Id: Guid.NewGuid().ToString("N")[..12],
            TimestampUtc: nowUtc,
            TimestampTehran: tehran.ToString("yyyy-MM-dd HH:mm:ss"),
            DeviceLabel: deviceLabel,
            Role: role.ToString().ToLowerInvariant(),
            Action: action,
            TargetLockerNumber: targetLockerNumber,
            ClientIp: string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp,
            Details: details);

        lock (_lock)
        {
            _recent.AddFirst(entry);
            while (_recent.Count > MaxInMemoryEntries)
            {
                _recent.RemoveLast();
            }
        }

        TryAppendToDailyLog(entry);
        return entry;
    }

    public IReadOnlyList<MobileAuditEntry> GetRecent(int limit = 100)
    {
        var take = Math.Clamp(limit, 1, MaxInMemoryEntries);
        lock (_lock)
        {
            return _recent.Take(take).ToList();
        }
    }

    private void TryAppendToDailyLog(MobileAuditEntry entry)
    {
        try
        {
            Directory.CreateDirectory(_logsDirectory);
            var file = Path.Combine(_logsDirectory, $"mobile-audit-{entry.TimestampUtc:yyyy-MM-dd}.jsonl");
            var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            File.AppendAllText(file, line, Encoding.UTF8);
        }
        catch
        {
            // Non-blocking audit persistence.
        }
    }
}

public sealed class MobileEventBus : IMobileEventBus
{
    private sealed record Subscriber(MobileRole Role, Channel<MobileLiveEvent> Channel);

    private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();

    public int ActiveSubscriberCount => _subscribers.Count;

    public void Publish(MobileLiveEvent liveEvent)
    {
        var managerOnly = string.Equals(liveEvent.Audience, "manager", StringComparison.OrdinalIgnoreCase);

        foreach (var kv in _subscribers)
        {
            if (managerOnly && kv.Value.Role != MobileRole.Manager)
                continue;

            kv.Value.Channel.Writer.TryWrite(liveEvent);
        }
    }

    public async IAsyncEnumerable<MobileLiveEvent> SubscribeAsync(
        MobileRole role,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<MobileLiveEvent>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _subscribers[id] = new Subscriber(role, channel);
        try
        {
            await foreach (var evt in channel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                yield return evt;
            }
        }
        finally
        {
            _subscribers.TryRemove(id, out _);
            channel.Writer.TryComplete();
        }
    }
}

public sealed class SlidingWindowRateLimiter : ISlidingWindowRateLimiter
{
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _buckets = new();

    public bool TryAcquire(string key, int maxRequests, TimeSpan window)
    {
        if (maxRequests <= 0) return false;
        var now = DateTime.UtcNow;
        var cutoff = now - window;
        var queue = _buckets.GetOrAdd(key, _ => new Queue<DateTime>());

        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() <= cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= maxRequests)
                return false;

            queue.Enqueue(now);
            return true;
        }
    }
}
