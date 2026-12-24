using System.IO;
using System.Text.Json;
using ClubOS.Migration.Services;
using Microsoft.Extensions.Configuration;

namespace ClubOS.Desktop.Services;

public sealed record BornaBackupAutoSyncStatusDto(
    bool Enabled,
    bool Running,
    string Dir,
    int IntervalSec,
    string LastFile,
    long? LastSyncTs,
    string LastSummary,
    string LastError);

/// <summary>
/// Watches the configured Borna backup folder (default: D:\BackUp) for new .bak files
/// and automatically imports them into the isolated BORNA_TEST / ClubOS_Dev database
/// via <see cref="LegacyBakMigrationService"/>. Never touches live production SQL or hardware.
/// </summary>
public sealed class BornaBackupAutoSyncHostedService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private sealed class PersistedState
    {
        public bool Enabled { get; set; } = true;
        public string BackupDirectory { get; set; } = @"D:\BackUp";
        public int PollIntervalSeconds { get; set; } = 30;
        public string LastSyncedFile { get; set; } = string.Empty;
        public long LastSyncedFileSize { get; set; }
        public DateTime? LastSyncedFileWriteUtc { get; set; }
        public DateTime? LastSyncedAtUtc { get; set; }
        public string LastSummary { get; set; } = string.Empty;
        public string LastError { get; set; } = string.Empty;
    }

    private readonly LegacyBakMigrationService _migrator;
    private readonly string _statePath;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private PersistedState _state;
    private FileSystemWatcher? _watcher;
    private Timer? _pollTimer;
    private Timer? _debounceTimer;
    private CancellationTokenSource? _cts;
    private string _failedFileKey = string.Empty;
    private int _failedAttempts;
    private DateTime _retryAfterUtc = DateTime.MinValue;
    private volatile bool _running;
    private volatile bool _started;

    public event Action? SyncCompleted;

    public BornaBackupAutoSyncHostedService(
        LegacyBakMigrationService migrator,
        IConfiguration config,
        string? customStatePath = null)
    {
        _migrator = migrator;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _statePath = string.IsNullOrWhiteSpace(customStatePath)
            ? Path.Combine(dir, "borna-bak-autosync.json")
            : customStatePath;

        _state = LoadOrInitState(config);
    }

    public BornaBackupAutoSyncStatusDto GetStatus()
    {
        lock (_gate)
        {
            return new BornaBackupAutoSyncStatusDto(
                Enabled: _state.Enabled,
                Running: _running,
                Dir: _state.BackupDirectory,
                IntervalSec: _state.PollIntervalSeconds,
                LastFile: _state.LastSyncedFile,
                LastSyncTs: _state.LastSyncedAtUtc.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(_state.LastSyncedAtUtc.Value, DateTimeKind.Utc)).ToUnixTimeMilliseconds()
                    : null,
                LastSummary: _state.LastSummary,
                LastError: _state.LastError);
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_started) return;
            _started = true;
            _cts = new CancellationTokenSource();
        }

        RestartWatchers();

        var ct = _cts?.Token ?? CancellationToken.None;
        _ = Task.Run(() => TrySyncLatestAsync(force: false, ct), ct);
    }

    public BornaBackupAutoSyncStatusDto Configure(bool? enabled, string? dir, int? intervalSec)
    {
        lock (_gate)
        {
            if (enabled.HasValue) _state.Enabled = enabled.Value;
            if (!string.IsNullOrWhiteSpace(dir)) _state.BackupDirectory = dir.Trim();
            if (intervalSec.HasValue) _state.PollIntervalSeconds = Math.Clamp(intervalSec.Value, 10, 3600);
            SaveStateNoLock();
        }

        if (_started)
        {
            RestartWatchers();
            if (_state.Enabled)
            {
                var ct = _cts?.Token ?? CancellationToken.None;
                _ = Task.Run(() => TrySyncLatestAsync(force: false, ct), ct);
            }
        }

        return GetStatus();
    }

    public Task<object> RunNowAsync(bool force = true, CancellationToken ct = default)
        => TrySyncLatestAsync(force, ct);

    private void RestartWatchers()
    {
        StopWatchers();

        bool enabled;
        string dir;
        int intervalSec;
        lock (_gate)
        {
            enabled = _state.Enabled;
            dir = _state.BackupDirectory;
            intervalSec = _state.PollIntervalSeconds;
        }

        if (!enabled || string.IsNullOrWhiteSpace(dir)) return;

        try
        {
            if (Directory.Exists(dir))
            {
                var watcher = new FileSystemWatcher(dir, "*.bak")
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true
                };
                watcher.Created += (_, _) => ScheduleDebouncedSync();
                watcher.Changed += (_, _) => ScheduleDebouncedSync();
                watcher.Renamed += (_, _) => ScheduleDebouncedSync();
                _watcher = watcher;
            }
        }
        catch
        {
            // Polling timer below still handles directory appearance / recovery.
        }

        var period = TimeSpan.FromSeconds(intervalSec);
        _pollTimer = new Timer(_ =>
        {
            var ct = _cts?.Token ?? CancellationToken.None;
            if (!ct.IsCancellationRequested)
            {
                _ = Task.Run(() => TrySyncLatestAsync(force: false, ct), ct);
            }
        }, null, period, period);
    }

    private void ScheduleDebouncedSync()
    {
        lock (_gate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ =>
            {
                var ct = _cts?.Token ?? CancellationToken.None;
                if (!ct.IsCancellationRequested)
                {
                    _ = Task.Run(() => TrySyncLatestAsync(force: false, ct), ct);
                }
            }, null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
        }
    }

    private void StopWatchers()
    {
        try { _watcher?.Dispose(); } catch { }
        _watcher = null;
        try { _pollTimer?.Dispose(); } catch { }
        _pollTimer = null;
        try { _debounceTimer?.Dispose(); } catch { }
        _debounceTimer = null;
    }

    private async Task<object> TrySyncLatestAsync(bool force, CancellationToken ct)
    {
        bool acquired;
        if (force)
        {
            await _syncLock.WaitAsync(ct).ConfigureAwait(false);
            acquired = true;
        }
        else
        {
            acquired = await _syncLock.WaitAsync(0, ct).ConfigureAwait(false);
        }

        if (!acquired)
        {
            return new { ok = false, skipped = true, message = "همگام‌سازی دیگری در حال اجرا است.", status = GetStatus() };
        }

        try
        {
            string dir;
            bool enabled;
            string prevFile;
            long prevSize;
            DateTime? prevWrite;
            lock (_gate)
            {
                dir = _state.BackupDirectory;
                enabled = _state.Enabled;
                prevFile = _state.LastSyncedFile;
                prevSize = _state.LastSyncedFileSize;
                prevWrite = _state.LastSyncedFileWriteUtc;
            }

            if (!force && !enabled)
            {
                return new { ok = false, skipped = true, message = "همگام‌سازی خودکار غیرفعال است.", status = GetStatus() };
            }

            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                var msg = $"پوشه بکاپ برنا یافت نشد: {dir}";
                SetError(msg);
                return new { ok = false, message = msg, status = GetStatus() };
            }

            var latest = new DirectoryInfo(dir)
                .EnumerateFiles("*.bak", SearchOption.TopDirectoryOnly)
                .Where(f => f.Length > 0)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null)
            {
                return new { ok = false, skipped = true, message = "فایل بکاپ (.bak) در پوشه پیدا نشد.", status = GetStatus() };
            }

            if (!force &&
                string.Equals(latest.Name, prevFile, StringComparison.OrdinalIgnoreCase) &&
                latest.Length == prevSize &&
                prevWrite.HasValue &&
                Math.Abs((latest.LastWriteTimeUtc - prevWrite.Value).TotalSeconds) < 1)
            {
                return new { ok = true, skipped = true, message = "آخرین بکاپ برنا قبلاً همگام شده است.", status = GetStatus() };
            }

            // بکاپ خراب هر ۳۰ ثانیه یک RESTORE کامل راه می‌انداخت؛ برای همان فایل، فاصله تلاش‌ها تا ۳۰ دقیقه بیشتر می‌شود.
            var fileKey = $"{latest.Name}|{latest.Length}|{latest.LastWriteTimeUtc.Ticks}";
            if (!force && fileKey == _failedFileKey && DateTime.UtcNow < _retryAfterUtc)
            {
                return new { ok = false, skipped = true, message = "این بکاپ قبلاً خطا داده؛ تلاش بعدی با فاصله انجام می‌شود.", status = GetStatus() };
            }

            _running = true;

            var stable = await WaitForStableFileAsync(latest.FullName, ct).ConfigureAwait(false);
            if (!stable)
            {
                var msg = $"فایل {latest.Name} هنوز در حال نوشتن است؛ در نوبت بعد دوباره تلاش می‌شود.";
                SetError(msg);
                return new { ok = false, skipped = true, message = msg, status = GetStatus() };
            }

            latest.Refresh();
            var report = await _migrator.ImportFromBackupAsync(latest.FullName, dryRun: false, ct).ConfigureAwait(false);
            if (report.Succeeded)
            {
                _failedFileKey = string.Empty;
                _failedAttempts = 0;
                var summary = $"{report.MembersProcessed} عضو، {report.SubscriptionsProcessed} اشتراک، {report.AttendancesProcessed} تردد، {report.LockersProcessed} کمد";
                lock (_gate)
                {
                    _state.LastSyncedFile = latest.Name;
                    _state.LastSyncedFileSize = latest.Length;
                    _state.LastSyncedFileWriteUtc = latest.LastWriteTimeUtc;
                    _state.LastSyncedAtUtc = DateTime.UtcNow;
                    _state.LastSummary = summary;
                    _state.LastError = string.Empty;
                    SaveStateNoLock();
                }

                try { SyncCompleted?.Invoke(); } catch { }
                return new { ok = true, skipped = false, file = latest.Name, message = $"همگام‌سازی خودکار از {latest.Name} انجام شد: {summary}.", status = GetStatus() };
            }
            else
            {
                var err = report.ErrorMessage ?? "خطا در بازیابی و انتقال بکاپ برنا.";
                _failedAttempts = fileKey == _failedFileKey ? _failedAttempts + 1 : 1;
                _failedFileKey = fileKey;
                _retryAfterUtc = DateTime.UtcNow.AddSeconds(Math.Min(1800, 30 * Math.Pow(2, _failedAttempts)));
                SetError(err);
                return new { ok = false, file = latest.Name, message = err, status = GetStatus() };
            }
        }
        catch (OperationCanceledException)
        {
            return new { ok = false, skipped = true, message = "همگام‌سازی لغو شد.", status = GetStatus() };
        }
        catch (Exception ex)
        {
            var err = $"خطا در همگام‌سازی خودکار بکاپ برنا: {ex.Message}";
            SetError(err);
            return new { ok = false, message = err, status = GetStatus() };
        }
        finally
        {
            _running = false;
            _syncLock.Release();
        }
    }

    private static async Task<bool> WaitForStableFileAsync(string path, CancellationToken ct)
    {
        for (var i = 0; i < 6; i++)
        {
            try
            {
                long len1;
                using (var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    len1 = fs.Length;
                }
                await Task.Delay(1500, ct).ConfigureAwait(false);
                var len2 = new FileInfo(path).Length;
                if (len1 > 0 && len1 == len2) return true;
            }
            catch (IOException)
            {
                await Task.Delay(1500, ct).ConfigureAwait(false);
            }
        }
        return false;
    }

    private void SetError(string err)
    {
        lock (_gate)
        {
            _state.LastError = err;
            SaveStateNoLock();
        }
    }

    private PersistedState LoadOrInitState(IConfiguration config)
    {
        var defaultEnabled = config.GetValue("BornaBackupAutoSync:Enabled", true);
        var defaultDir = config.GetValue("BornaBackupAutoSync:BackupDirectory", @"D:\BackUp") ?? @"D:\BackUp";
        var defaultInterval = Math.Clamp(config.GetValue("BornaBackupAutoSync:PollIntervalSeconds", 30), 10, 3600);

        try
        {
            if (File.Exists(_statePath))
            {
                var loaded = JsonSerializer.Deserialize<PersistedState>(File.ReadAllText(_statePath));
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.BackupDirectory)) loaded.BackupDirectory = defaultDir;
                    loaded.PollIntervalSeconds = Math.Clamp(loaded.PollIntervalSeconds <= 0 ? defaultInterval : loaded.PollIntervalSeconds, 10, 3600);
                    return loaded;
                }
            }
        }
        catch { }

        var fresh = new PersistedState
        {
            Enabled = defaultEnabled,
            BackupDirectory = defaultDir,
            PollIntervalSeconds = defaultInterval
        };
        try
        {
            File.WriteAllText(_statePath, JsonSerializer.Serialize(fresh, JsonOpts));
        }
        catch { }
        return fresh;
    }

    private void SaveStateNoLock()
    {
        try
        {
            var tmp = _statePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_state, JsonOpts));
            File.Move(tmp, _statePath, overwrite: true);
        }
        catch { }
    }

    public void Dispose()
    {
        StopWatchers();
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _syncLock.Dispose();
    }
}
