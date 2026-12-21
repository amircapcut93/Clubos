using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ClubOS.Desktop.Services;

/// <summary>
/// Persisted configuration wrapper for real-time Borna sync stored in %LOCALAPPDATA%\ClubOS\borna-sync.json.
/// Connection string is protected with Windows DPAPI (CurrentUser) so credentials are never stored in plaintext.
/// Uses atomic temp-file writes and locks around confirmation state.
/// </summary>
public sealed class BornaRealtimeSyncHostedService : IDisposable
{
    private static readonly JsonSerializerOptions WriteOpts = new() { WriteIndented = true };

    private sealed class PersistedSyncConfig
    {
        public bool Enabled { get; set; }
        public string? SourceConnectionStringProtected { get; set; }
        public bool ConnectionExplicitlyCleared { get; set; }
        public int IntervalSeconds { get; set; } = 5;
        public bool SyncPlans { get; set; } = true;
        public bool SyncMembers { get; set; } = true;
        public bool SyncFingerprints { get; set; } = true;
        public bool SyncFees { get; set; } = true;
        public bool SyncAttendance { get; set; } = true;
        public bool SyncLockers { get; set; } = true;
        public bool LiveSyncConfirmed { get; set; }
    }

    private readonly string _configPath;
    private readonly BornaRealtimeSyncEngine _engine;
    private readonly object _configGate = new();
    private bool _liveSyncConfirmed;
    private bool _connectionExplicitlyCleared;

    public BornaRealtimeSyncHostedService(
        IDbContextFactory<ClubOsDbContext> dbFactory,
        IConfiguration config,
        string? customConfigPath = null)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClubOS");
        Directory.CreateDirectory(dir);
        _configPath = string.IsNullOrWhiteSpace(customConfigPath)
            ? Path.Combine(dir, "borna-sync.json")
            : customConfigPath;

        var initialOpts = LoadInitialOptions(config, out _liveSyncConfirmed, out _connectionExplicitlyCleared);
        _engine = new BornaRealtimeSyncEngine(dbFactory, initialOpts);
    }

    public string ConfigPath => _configPath;

    public event Action<BornaSyncTickResultDto>? SyncChanged
    {
        add => _engine.SyncChanged += value;
        remove => _engine.SyncChanged -= value;
    }

    public BornaRealtimeSyncStatusDto GetStatus() => _engine.GetStatus();

    public void StartIfEnabled()
    {
        BornaRealtimeSyncOptions opts;
        bool confirmed;
        lock (_configGate)
        {
            opts = _engine.GetOptionsSnapshot();
            confirmed = _liveSyncConfirmed;
        }

        if (!opts.Enabled || string.IsNullOrWhiteSpace(opts.SourceConnectionString))
        {
            return;
        }

        var isProd = BornaRealtimeSyncEngine.IsLikelyProductionBornaSource(opts.SourceConnectionString);
        if (isProd && !confirmed)
        {
            return;
        }

        _engine.Start(confirmLiveSync: confirmed);
    }

    public (bool Ok, string Message, BornaRealtimeSyncStatusDto Status) Configure(
        string? sourceConnectionString,
        bool clearConnectionString,
        int? intervalSeconds,
        bool? syncPlans,
        bool? syncMembers,
        bool? syncFingerprints,
        bool? syncFees,
        bool? syncAttendance,
        bool? syncLockers,
        bool? autoEnable,
        bool confirmLiveSync)
    {
        bool effectiveConfirmed;
        bool sourceChangedToUnconfirmedProd = false;
        BornaRealtimeSyncOptions opts;

        lock (_configGate)
        {
            opts = _engine.GetOptionsSnapshot();

            if (clearConnectionString)
            {
                _engine.Stop("اتصال سینک برنا پاک شد.");
                opts.SourceConnectionString = string.Empty;
                opts.Enabled = false;
                _liveSyncConfirmed = false;
                _connectionExplicitlyCleared = true;
            }
            else if (!string.IsNullOrWhiteSpace(sourceConnectionString))
            {
                var trimmed = sourceConnectionString.Trim();
                try
                {
                    _ = BornaRealtimeSyncEngine.BuildReadOnlyConnectionString(trimmed);
                }
                catch
                {
                    // W1: Never echo raw connection string parsing errors back to API/UI.
                    return (false, "فرمت رشته اتصال معتبر نیست (برای امنیت، جزئیات خام نمایش داده نمی‌شود).", _engine.GetStatus());
                }

                _connectionExplicitlyCleared = false;
                if (!string.Equals(opts.SourceConnectionString, trimmed, StringComparison.Ordinal))
                {
                    _liveSyncConfirmed = confirmLiveSync;
                    opts.SourceConnectionString = trimmed;
                    if (BornaRealtimeSyncEngine.IsLikelyProductionBornaSource(trimmed) && !confirmLiveSync)
                    {
                        opts.Enabled = false;
                        sourceChangedToUnconfirmedProd = true;
                    }
                }
                else if (confirmLiveSync)
                {
                    _liveSyncConfirmed = true;
                }
            }
            else if (confirmLiveSync)
            {
                _liveSyncConfirmed = true;
            }

            if (intervalSeconds.HasValue) opts.IntervalSeconds = Math.Clamp(intervalSeconds.Value, 2, 300);
            if (syncPlans.HasValue) opts.SyncPlans = syncPlans.Value;
            if (syncMembers.HasValue) opts.SyncMembers = syncMembers.Value;
            if (syncFingerprints.HasValue) opts.SyncFingerprints = syncFingerprints.Value;
            if (syncFees.HasValue) opts.SyncFees = syncFees.Value;
            if (syncAttendance.HasValue) opts.SyncAttendance = syncAttendance.Value;
            if (syncLockers.HasValue) opts.SyncLockers = syncLockers.Value;

            if (autoEnable.HasValue && !sourceChangedToUnconfirmedProd)
            {
                opts.Enabled = autoEnable.Value;
            }

            effectiveConfirmed = _liveSyncConfirmed;
        }

        _engine.UpdateOptions(opts, confirmLiveSync: effectiveConfirmed);

        // C1: Explicitly halt loop if source changed to an unconfirmed live DB.
        if (sourceChangedToUnconfirmedProd)
        {
            _engine.Stop("محافظ ایمنی: به دلیل تغییر منبع به دیتابیس زنده بدون تأیید صریح، سینک متوقف شد.");
            lock (_configGate)
            {
                SavePersistedConfigNoLock(_engine.GetOptionsSnapshot(), _liveSyncConfirmed, _connectionExplicitlyCleared);
            }
            return (false, "برای فعال‌سازی سینک روی دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveSync=true) الزامی است.", _engine.GetStatus());
        }

        string message = "تنظیمات سینک لحظه‌ای با برنا ذخیره شد.";
        if (autoEnable == true)
        {
            var started = _engine.Start(confirmLiveSync: confirmLiveSync || effectiveConfirmed);
            message = started
                ? $"سینک لحظه‌ای با برنا فعال شد (هر {opts.ClampedIntervalSeconds} ثانیه، فقط‌خواندنی)."
                : _engine.GetStatus().LastMessage;
            lock (_configGate)
            {
                SavePersistedConfigNoLock(_engine.GetOptionsSnapshot(), _liveSyncConfirmed, _connectionExplicitlyCleared);
            }
            return (started, message, _engine.GetStatus());
        }

        if (autoEnable == false)
        {
            _engine.Stop();
            message = "سینک لحظه‌ای با برنا متوقف و ذخیره شد.";
        }

        lock (_configGate)
        {
            SavePersistedConfigNoLock(_engine.GetOptionsSnapshot(), _liveSyncConfirmed, _connectionExplicitlyCleared);
        }
        return (true, message, _engine.GetStatus());
    }

    public (bool Ok, string Message, BornaRealtimeSyncStatusDto Status) Start(bool confirmLiveSync)
    {
        bool confirmed;
        lock (_configGate)
        {
            var opts = _engine.GetOptionsSnapshot();
            var isProd = BornaRealtimeSyncEngine.IsLikelyProductionBornaSource(opts.SourceConnectionString);
            if (isProd && !confirmLiveSync && !_liveSyncConfirmed)
            {
                return (false, "برای فعال‌سازی سینک لحظه‌ای روی دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveSync=true) الزامی است.", _engine.GetStatus());
            }

            if (confirmLiveSync)
            {
                _liveSyncConfirmed = true;
            }
            confirmed = _liveSyncConfirmed;
        }

        var ok = _engine.Start(confirmLiveSync: confirmed);
        lock (_configGate)
        {
            SavePersistedConfigNoLock(_engine.GetOptionsSnapshot(), _liveSyncConfirmed, _connectionExplicitlyCleared);
        }
        return (ok, _engine.GetStatus().LastMessage, _engine.GetStatus());
    }

    public (bool Ok, string Message, BornaRealtimeSyncStatusDto Status) Stop()
    {
        _engine.Stop();
        lock (_configGate)
        {
            SavePersistedConfigNoLock(_engine.GetOptionsSnapshot(), _liveSyncConfirmed, _connectionExplicitlyCleared);
        }
        return (true, _engine.GetStatus().LastMessage, _engine.GetStatus());
    }

    public Task<BornaSyncTickResultDto> RunNowAsync(bool confirmLiveSync, bool forceFullRescan, CancellationToken ct = default)
    {
        bool confirmed;
        lock (_configGate)
        {
            confirmed = confirmLiveSync || _liveSyncConfirmed;
        }
        return _engine.RunSingleTickAsync(confirmLiveSync: confirmed, forceFullRescan, ct);
    }

    private BornaRealtimeSyncOptions LoadInitialOptions(
        IConfiguration config,
        out bool liveConfirmed,
        out bool explicitlyCleared)
    {
        liveConfirmed = false;
        explicitlyCleared = false;
        var fallbackConn = config["BornaSync:SourceConnectionString"]
            ?? config["BornaLive:ConnectionString"]
            ?? string.Empty;

        var opts = new BornaRealtimeSyncOptions
        {
            Enabled = config.GetValue("BornaSync:Enabled", false),
            SourceConnectionString = fallbackConn.Trim(),
            IntervalSeconds = config.GetValue("BornaSync:IntervalSeconds", 5),
            SyncPlans = config.GetValue("BornaSync:SyncPlans", true),
            SyncMembers = config.GetValue("BornaSync:SyncMembers", true),
            SyncFingerprints = config.GetValue("BornaSync:SyncFingerprints", true),
            SyncFees = config.GetValue("BornaSync:SyncFees", true),
            SyncAttendance = config.GetValue("BornaSync:SyncAttendance", true),
            SyncLockers = config.GetValue("BornaSync:SyncLockers", true)
        };

        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var saved = JsonSerializer.Deserialize<PersistedSyncConfig>(json);
                if (saved is not null)
                {
                    opts.Enabled = saved.Enabled;
                    opts.IntervalSeconds = Math.Clamp(saved.IntervalSeconds, 2, 300);
                    opts.SyncPlans = saved.SyncPlans;
                    opts.SyncMembers = saved.SyncMembers;
                    opts.SyncFingerprints = saved.SyncFingerprints;
                    opts.SyncFees = saved.SyncFees;
                    opts.SyncAttendance = saved.SyncAttendance;
                    opts.SyncLockers = saved.SyncLockers;
                    liveConfirmed = saved.LiveSyncConfirmed;
                    explicitlyCleared = saved.ConnectionExplicitlyCleared;

                    if (explicitlyCleared)
                    {
                        // W8: Respect explicit user clear even if appsettings.Local.json has a fallback value.
                        opts.SourceConnectionString = string.Empty;
                        opts.Enabled = false;
                    }
                    else if (!string.IsNullOrWhiteSpace(saved.SourceConnectionStringProtected))
                    {
                        var dec = UnprotectString(saved.SourceConnectionStringProtected);
                        if (!string.IsNullOrWhiteSpace(dec))
                        {
                            opts.SourceConnectionString = dec;
                        }
                    }
                }
            }
        }
        catch
        {
            // Ignore corrupt local config cleanly and stay safely disabled.
            opts.Enabled = false;
            liveConfirmed = false;
        }

        return opts;
    }

    private void SavePersistedConfigNoLock(BornaRealtimeSyncOptions opts, bool liveConfirmed, bool explicitlyCleared)
    {
        try
        {
            var payload = new PersistedSyncConfig
            {
                Enabled = opts.Enabled,
                SourceConnectionStringProtected = string.IsNullOrWhiteSpace(opts.SourceConnectionString)
                    ? null
                    : ProtectString(opts.SourceConnectionString),
                ConnectionExplicitlyCleared = explicitlyCleared,
                IntervalSeconds = opts.ClampedIntervalSeconds,
                SyncPlans = opts.SyncPlans,
                SyncMembers = opts.SyncMembers,
                SyncFingerprints = opts.SyncFingerprints,
                SyncFees = opts.SyncFees,
                SyncAttendance = opts.SyncAttendance,
                SyncLockers = opts.SyncLockers,
                LiveSyncConfirmed = liveConfirmed
            };

            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            var tmpPath = _configPath + ".tmp";
            File.WriteAllText(tmpPath, JsonSerializer.Serialize(payload, WriteOpts));
            File.Move(tmpPath, _configPath, overwrite: true);
        }
        catch
        {
            // Never crash on config persistence failure.
        }
    }

    private static string ProtectString(string plain)
    {
        var bytes = Encoding.UTF8.GetBytes(plain);
        var protectedBytes = ProtectedData.Protect(bytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    private static string? UnprotectString(string base64)
    {
        var protectedBytes = Convert.FromBase64String(base64);
        var plainBytes = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plainBytes);
    }

    public void Dispose() => _engine.Dispose();
}
