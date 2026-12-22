using System.Data;
using System.Diagnostics;
using System.Globalization;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Utilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClubOS.Infrastructure.Persistence;

public sealed class BornaRealtimeSyncOptions
{
    /// <summary>
    /// Disabled by default so ClubOS never touches a live Borna database in dev/test unless explicitly enabled.
    /// </summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Read-only SQL Server connection string for Borna (e.g. isolated staging DB or explicit live Borna DB).
    /// </summary>
    public string SourceConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Polling interval in seconds (clamped 2..300 to stay light on SQL Server + laptop RAM).
    /// </summary>
    public int IntervalSeconds { get; set; } = 5;

    public bool SyncPlans { get; set; } = true;
    public bool SyncMembers { get; set; } = true;
    public bool SyncFingerprints { get; set; } = true;
    public bool SyncFees { get; set; } = true;
    public bool SyncAttendance { get; set; } = true;
    public bool SyncLockers { get; set; } = true;

    public int ClampedIntervalSeconds => Math.Clamp(IntervalSeconds, 2, 300);

    public BornaRealtimeSyncOptions Clone() => new()
    {
        Enabled = Enabled,
        SourceConnectionString = SourceConnectionString,
        IntervalSeconds = ClampedIntervalSeconds,
        SyncPlans = SyncPlans,
        SyncMembers = SyncMembers,
        SyncFingerprints = SyncFingerprints,
        SyncFees = SyncFees,
        SyncAttendance = SyncAttendance,
        SyncLockers = SyncLockers
    };
}

public sealed record BornaSyncTickResultDto(
    bool Ok,
    bool ReadOnlyEnforced,
    bool BlockedByGuard,
    bool SkippedNoSource,
    string SourceLabel,
    int PlansUpserted,
    int MembersInserted,
    int MembersUpdated,
    int FingerprintsSynced,
    int FeesInserted,
    int FeesUpdated,
    int PaymentsSynced,
    int AttendancesInserted,
    int AttendancesUpdated,
    int LockersUpdated,
    int ActiveLockersChanged,
    long ElapsedMs,
    DateTime CheckedAtUtc,
    string Message)
{
    public int TotalChanges =>
        PlansUpserted +
        MembersInserted +
        MembersUpdated +
        FingerprintsSynced +
        FeesInserted +
        FeesUpdated +
        PaymentsSynced +
        AttendancesInserted +
        AttendancesUpdated +
        LockersUpdated +
        ActiveLockersChanged;
}

public sealed record BornaSyncRecentEventDto(
    DateTime AtUtc,
    string Kind, // sync | error | info | guard
    string Summary,
    int ChangesCount,
    long ElapsedMs);

public sealed record BornaRealtimeSyncStatusDto(
    bool IsRunning,
    bool Enabled,
    bool ReadOnlyEnforced,
    bool HasSourceConnection,
    string SourceLabel,
    bool RequiresLiveConfirmation,
    int IntervalSeconds,
    bool SyncPlans,
    bool SyncMembers,
    bool SyncFingerprints,
    bool SyncFees,
    bool SyncAttendance,
    bool SyncLockers,
    long TotalTicks,
    long TotalSuccessfulTicks,
    long TotalChangesSynced,
    int ConsecutiveFailures,
    int NextDelaySeconds,
    DateTime? LastTickUtc,
    DateTime? LastSuccessUtc,
    DateTime? LastChangeUtc,
    long LastElapsedMs,
    string LastState, // stopped | idle | syncing | synced | error | paused-guard
    string LastMessage,
    BornaSyncTickResultDto? LastTick,
    IReadOnlyList<BornaSyncRecentEventDto> RecentEvents);

/// <summary>
/// Strictly read-only, real-time incremental sync engine from a Borna SQL Server database into ClubOS.
/// - NEVER writes to Borna (forces ApplicationIntent=ReadOnly, READ UNCOMMITTED, BEGIN TRAN, unconditional ROLLBACK).
/// - Uses lightweight checksums/watermarks so idle ticks finish in a few milliseconds without pulling 498-byte BLOBs.
/// - Never deletes local ClubOS-only rows (rows without Legacy* IDs).
/// - Uses single-flight SemaphoreSlim and exponential backoff on transient errors.
/// </summary>
public sealed class BornaRealtimeSyncEngine : IDisposable
{
    private const int MaxRecentEvents = 30;
    private const int MaxBackoffSeconds = 60;
    private const int RecentFeesWindow = 250;
    private const int RecentAttendanceWindow = 300;

    private readonly IDbContextFactory<ClubOsDbContext> _targetDbFactory;
    private readonly SemaphoreSlim _tickLock = new(1, 1);
    private readonly object _stateGate = new();
    private readonly Queue<BornaSyncRecentEventDto> _recentEvents = new();

    private BornaRealtimeSyncOptions _options;
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private bool _loopLiveConfirmed;
    private bool _resetPending;
    private bool _disposed;

    // Lightweight in-memory delta trackers (mutated strictly under single-flight _tickLock)
    private string _trackedSourceLabel = string.Empty;
    private int _lastSeenPlanHash;
    private Dictionary<int, MemberSignature> _memberSignatures = new();
    private Dictionary<int, ExtraFingerSignature> _extraFingerSignatures = new();
    private Dictionary<int, FeeSignature> _feeSignatures = new();
    private Dictionary<int, LockerSignature> _lockerSignatures = new();
    private HashSet<int> _bornaManagedLockerNumbers = new();
    private long _lastEntranceIdWatermark;
    private bool _initialSyncCompleted;

    // Live telemetry
    private long _totalTicks;
    private long _totalSuccessfulTicks;
    private long _totalChangesSynced;
    private int _consecutiveFailures;
    private int _nextDelaySeconds;
    private DateTime? _lastTickUtc;
    private DateTime? _lastSuccessUtc;
    private DateTime? _lastChangeUtc;
    private long _lastElapsedMs;
    private string _lastState = "stopped";
    private string _lastMessage = "سینک لحظه‌ای با برنا غیرفعال است.";
    private BornaSyncTickResultDto? _lastTick;

    public event Action<BornaSyncTickResultDto>? SyncChanged;

    public BornaRealtimeSyncEngine(
        IDbContextFactory<ClubOsDbContext> targetDbFactory,
        BornaRealtimeSyncOptions? initialOptions = null)
    {
        _targetDbFactory = targetDbFactory;
        _options = (initialOptions ?? new BornaRealtimeSyncOptions()).Clone();
        _nextDelaySeconds = _options.ClampedIntervalSeconds;
    }

    public static string BuildReadOnlyConnectionString(string rawConnectionString)
    {
        var raw = new SqlConnectionStringBuilder(rawConnectionString);
        var builder = new SqlConnectionStringBuilder(rawConnectionString)
        {
            ApplicationIntent = ApplicationIntent.ReadOnly,
            TrustServerCertificate = true,
            ConnectTimeout = Math.Clamp(raw.ConnectTimeout, 2, 5),
            ApplicationName = "ClubOS_BornaRealtimeSync",
            Pooling = false
        };
        return builder.ConnectionString;
    }

    /// <summary>
    /// Returns true if the source connection string targets a non-isolated database (such as live Borna "club"
    /// or .\SQLEXPRESS2022). Such targets require explicit operator confirmation before starting continuous sync.
    /// </summary>
    public static bool IsLikelyProductionBornaSource(string? rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            return false;
        }

        try
        {
            var b = new SqlConnectionStringBuilder(rawConnectionString);
            var db = (b.InitialCatalog ?? string.Empty).Trim();
            var server = (b.DataSource ?? string.Empty).Trim();

            if (string.Equals(db, "club", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (server.Contains("SQLEXPRESS2022", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }
        catch
        {
            return true;
        }
    }

    public static int ComputeBackoffDelaySeconds(int baseIntervalSeconds, int consecutiveFailures)
    {
        var baseSec = Math.Clamp(baseIntervalSeconds, 2, 300);
        if (consecutiveFailures <= 0)
        {
            return baseSec;
        }

        var factor = 1 << Math.Min(consecutiveFailures, 4);
        var candidate = baseSec * factor;
        return Math.Min(Math.Max(baseSec, MaxBackoffSeconds), candidate);
    }

    public BornaRealtimeSyncOptions GetOptionsSnapshot()
    {
        lock (_stateGate)
        {
            return _options.Clone();
        }
    }

    public BornaRealtimeSyncStatusDto GetStatus()
    {
        lock (_stateGate)
        {
            var hasSource = !string.IsNullOrWhiteSpace(_options.SourceConnectionString);
            var label = hasSource ? BornaLiveReadOnlyProbe.SanitizeTargetLabel(_options.SourceConnectionString) : "(تنظیم نشده)";
            var requiresConfirm = IsLikelyProductionBornaSource(_options.SourceConnectionString);
            return new BornaRealtimeSyncStatusDto(
                IsRunning: _loopCts is not null && !_loopCts.IsCancellationRequested,
                Enabled: _options.Enabled,
                ReadOnlyEnforced: true,
                HasSourceConnection: hasSource,
                SourceLabel: label,
                RequiresLiveConfirmation: requiresConfirm,
                IntervalSeconds: _options.ClampedIntervalSeconds,
                SyncPlans: _options.SyncPlans,
                SyncMembers: _options.SyncMembers,
                SyncFingerprints: _options.SyncFingerprints,
                SyncFees: _options.SyncFees,
                SyncAttendance: _options.SyncAttendance,
                SyncLockers: _options.SyncLockers,
                TotalTicks: _totalTicks,
                TotalSuccessfulTicks: _totalSuccessfulTicks,
                TotalChangesSynced: _totalChangesSynced,
                ConsecutiveFailures: _consecutiveFailures,
                NextDelaySeconds: _nextDelaySeconds,
                LastTickUtc: _lastTickUtc,
                LastSuccessUtc: _lastSuccessUtc,
                LastChangeUtc: _lastChangeUtc,
                LastElapsedMs: _lastElapsedMs,
                LastState: _lastState,
                LastMessage: _lastMessage,
                LastTick: _lastTick,
                RecentEvents: _recentEvents.Reverse().ToList());
        }
    }

    public void UpdateOptions(BornaRealtimeSyncOptions newOptions, bool confirmLiveSync = false)
    {
        var cloned = newOptions.Clone();
        var newLabel = string.IsNullOrWhiteSpace(cloned.SourceConnectionString)
            ? string.Empty
            : BornaLiveReadOnlyProbe.SanitizeTargetLabel(cloned.SourceConnectionString);
        var shouldStopForGuard = false;

        lock (_stateGate)
        {
            var sourceChanged = !string.Equals(_trackedSourceLabel, newLabel, StringComparison.OrdinalIgnoreCase);
            _options = cloned;
            _nextDelaySeconds = cloned.ClampedIntervalSeconds;
            if (sourceChanged)
            {
                _resetPending = true;
                _loopLiveConfirmed = confirmLiveSync;
                // C1: Never allow an already-running loop to silently switch onto an unconfirmed production DB.
                if (IsLikelyProductionBornaSource(cloned.SourceConnectionString) && !confirmLiveSync)
                {
                    shouldStopForGuard = true;
                }
            }
            else if (confirmLiveSync)
            {
                _loopLiveConfirmed = true;
            }
        }

        if (shouldStopForGuard)
        {
            Stop("محافظ ایمنی: پس از تغییر منبع به دیتابیس زنده برنا، سینک متوقف شد و نیازمند تأیید صریح کاربر است.");
        }
    }

    public void ResetDeltaCache()
    {
        lock (_stateGate)
        {
            _resetPending = true;
        }
    }

    public bool Start(bool confirmLiveSync = false)
    {
        BornaRealtimeSyncOptions opts;
        lock (_stateGate)
        {
            if (_disposed)
            {
                return false;
            }

            if (_loopCts is not null && !_loopCts.IsCancellationRequested)
            {
                return true;
            }

            opts = _options.Clone();
            if (string.IsNullOrWhiteSpace(opts.SourceConnectionString))
            {
                _lastState = "paused-guard";
                _lastMessage = "رشته اتصال دیتابیس برنا تنظیم نشده است.";
                RecordEventNoLock("guard", _lastMessage, 0, 0);
                return false;
            }

            if (IsLikelyProductionBornaSource(opts.SourceConnectionString) && !confirmLiveSync)
            {
                _lastState = "paused-guard";
                _lastMessage = "برای فعال‌سازی سینک لحظه‌ای روی دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveSync=true) الزامی است.";
                RecordEventNoLock("guard", _lastMessage, 0, 0);
                return false;
            }

            _options.Enabled = true;
            _loopLiveConfirmed = confirmLiveSync;
            _consecutiveFailures = 0;
            _nextDelaySeconds = opts.ClampedIntervalSeconds;
            var cts = new CancellationTokenSource();
            _loopCts = cts;
            var ct = cts.Token;
            _lastState = "idle";
            _lastMessage = $"سینک لحظه‌ای هر {opts.ClampedIntervalSeconds} ثانیه فعال شد (فقط‌خواندنی).";
            RecordEventNoLock("info", _lastMessage, 0, 0);
            _loopTask = Task.Run(() => RunLoopAsync(cts, ct));
            return true;
        }
    }

    public void Stop(string? reason = null)
    {
        CancellationTokenSource? cts;
        lock (_stateGate)
        {
            _options.Enabled = false;
            _loopLiveConfirmed = false;
            cts = _loopCts;
            _loopCts = null;
            _lastState = "stopped";
            _lastMessage = string.IsNullOrWhiteSpace(reason)
                ? "سینک لحظه‌ای با برنا متوقف شد."
                : reason!;
            RecordEventNoLock("info", _lastMessage, 0, 0);
        }

        // Cancel only; RunLoopAsync disposes its own CancellationTokenSource in finally to avoid ObjectDisposedException (W2).
        try { cts?.Cancel(); } catch { }
    }

    private async Task RunLoopAsync(CancellationTokenSource ownedCts, CancellationToken ct)
    {
        try
        {
            // Immediate first tick on start so data catches up right away.
            while (!ct.IsCancellationRequested)
            {
                bool confirmedForCurrentSource;
                lock (_stateGate)
                {
                    confirmedForCurrentSource = _loopLiveConfirmed;
                }

                var result = await RunSingleTickAsync(confirmLiveSync: confirmedForCurrentSource, forceFullRescan: false, ct).ConfigureAwait(false);
                if (result.BlockedByGuard)
                {
                    Stop(result.Message);
                    break;
                }

                int delaySec;
                lock (_stateGate)
                {
                    delaySec = result.Ok
                        ? _options.ClampedIntervalSeconds
                        : ComputeBackoffDelaySeconds(_options.ClampedIntervalSeconds, _consecutiveFailures);
                    _nextDelaySeconds = delaySec;
                }

                await Task.Delay(TimeSpan.FromSeconds(delaySec), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown.
        }
        finally
        {
            try { ownedCts.Dispose(); } catch { }
        }
    }

    public async Task<BornaSyncTickResultDto> RunSingleTickAsync(
        bool confirmLiveSync = false,
        bool forceFullRescan = false,
        CancellationToken ct = default)
    {
        var opts = GetOptionsSnapshot();
        var rawConn = opts.SourceConnectionString?.Trim() ?? string.Empty;
        var sourceLabel = string.IsNullOrWhiteSpace(rawConn)
            ? "(تنظیم نشده)"
            : BornaLiveReadOnlyProbe.SanitizeTargetLabel(rawConn);

        if (string.IsNullOrWhiteSpace(rawConn))
        {
            var skipped = new BornaSyncTickResultDto(
                Ok: false, ReadOnlyEnforced: true, BlockedByGuard: false, SkippedNoSource: true,
                SourceLabel: sourceLabel,
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                ElapsedMs: 0, CheckedAtUtc: DateTime.UtcNow,
                Message: "رشته اتصال دیتابیس برنا هنوز تنظیم نشده است.");
            StoreTickResult(skipped, isError: false, state: "paused-guard");
            return skipped;
        }

        if (IsLikelyProductionBornaSource(rawConn) && !confirmLiveSync)
        {
            var blocked = new BornaSyncTickResultDto(
                Ok: false, ReadOnlyEnforced: true, BlockedByGuard: true, SkippedNoSource: false,
                SourceLabel: sourceLabel,
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                ElapsedMs: 0, CheckedAtUtc: DateTime.UtcNow,
                Message: "محافظ ایمنی: برای خواندن فقط‌خواندنی از دیتابیس زنده برنا، تأیید صریح کاربر (confirmLiveSync=true) لازم است.");
            StoreTickResult(blocked, isError: false, state: "paused-guard");
            return blocked;
        }

        if (!await _tickLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return new BornaSyncTickResultDto(
                Ok: true, ReadOnlyEnforced: true, BlockedByGuard: false, SkippedNoSource: false,
                SourceLabel: sourceLabel,
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                ElapsedMs: 0, CheckedAtUtc: DateTime.UtcNow,
                Message: "یک چرخه همگام‌سازی هم‌اکنون در حال اجرا است.");
        }

        var sw = Stopwatch.StartNew();
        try
        {
            bool shouldReset;
            lock (_stateGate)
            {
                shouldReset = forceFullRescan || _resetPending || !string.Equals(_trackedSourceLabel, sourceLabel, StringComparison.OrdinalIgnoreCase);
                _resetPending = false;
                _lastState = "syncing";
            }

            if (shouldReset)
            {
                ResetTrackersNoLock(sourceLabel);
            }

            string safeConnStr;
            try
            {
                safeConnStr = BuildReadOnlyConnectionString(rawConn);
            }
            catch
            {
                var badConn = new BornaSyncTickResultDto(
                    Ok: false, ReadOnlyEnforced: true, BlockedByGuard: false, SkippedNoSource: false,
                    SourceLabel: sourceLabel,
                    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                    ElapsedMs: sw.ElapsedMilliseconds, CheckedAtUtc: DateTime.UtcNow,
                    Message: "فرمت رشته اتصال دیتابیس برنا معتبر نیست (برای امنیت، جزئیات خام نمایش داده نمی‌شود).");
                StoreTickResult(badConn, isError: true, state: "error");
                return badConn;
            }

            int plansUpserted = 0;
            int membersInserted = 0;
            int membersUpdated = 0;
            int fpsSynced = 0;
            int feesInserted = 0;
            int feesUpdated = 0;
            int paymentsSynced = 0;
            int attendancesInserted = 0;
            int attendancesUpdated = 0;
            int lockersUpdated = 0;
            int activeLockersChanged = 0;

            await using var src = new SqlConnection(safeConnStr);
            await src.OpenAsync(ct).ConfigureAwait(false);

            await using var tran = (SqlTransaction)await src.BeginTransactionAsync(
                IsolationLevel.ReadUncommitted,
                ct).ConfigureAwait(false);

            try
            {
                await using var db = await _targetDbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

                var planByLegacyId = await db.MembershipPlans
                    .Where(p => p.LegacyPlanId.HasValue)
                    .ToDictionaryAsync(p => p.LegacyPlanId!.Value, p => p, ct)
                    .ConfigureAwait(false);

                // 1. Plans (tbl_Sport)
                if (opts.SyncPlans && await TableExistsAsync(src, tran, "tbl_Sport", ct).ConfigureAwait(false))
                {
                    plansUpserted = await SyncPlansAsync(src, tran, db, planByLegacyId, ct).ConfigureAwait(false);
                }

                // 2. Members + Fingerprints (tbl_Members + optional tbl_memberFinger)
                if (opts.SyncMembers && await TableExistsAsync(src, tran, "tbl_Members", ct).ConfigureAwait(false))
                {
                    (membersInserted, membersUpdated, fpsSynced) =
                        await SyncMembersAndFingerprintsAsync(src, tran, db, opts.SyncFingerprints, ct).ConfigureAwait(false);
                }

                var memberIdByLegacyId = await db.Members
                    .AsNoTracking()
                    .Where(m => m.LegacyMemberId.HasValue)
                    .Select(m => new { LegacyId = m.LegacyMemberId!.Value, m.Id })
                    .ToDictionaryAsync(x => x.LegacyId, x => x.Id, ct)
                    .ConfigureAwait(false);

                // 3. Subscriptions & Payments (tbl_Fees)
                if (opts.SyncFees && await TableExistsAsync(src, tran, "tbl_Fees", ct).ConfigureAwait(false))
                {
                    (feesInserted, feesUpdated, paymentsSynced) =
                        await SyncFeesAndPaymentsAsync(src, tran, db, memberIdByLegacyId, planByLegacyId, forceFullRescan, ct).ConfigureAwait(false);
                }

                // 4. Attendance (tbl_Entrance)
                if (opts.SyncAttendance && await TableExistsAsync(src, tran, "tbl_Entrance", ct).ConfigureAwait(false))
                {
                    (attendancesInserted, attendancesUpdated) =
                        await SyncAttendancesAsync(src, tran, db, memberIdByLegacyId, ct).ConfigureAwait(false);
                }

                // 5. Lockers (tbl_Locker — DB-only mirror, never sends network packets to hardware boards)
                if (opts.SyncLockers && await TableExistsAsync(src, tran, "tbl_Locker", ct).ConfigureAwait(false))
                {
                    (lockersUpdated, activeLockersChanged) =
                        await SyncLockersAsync(src, tran, db, memberIdByLegacyId, ct).ConfigureAwait(false);
                }

                sw.Stop();
                var totalChanges =
                    plansUpserted + membersInserted + membersUpdated + fpsSynced +
                    feesInserted + feesUpdated + paymentsSynced +
                    attendancesInserted + attendancesUpdated +
                    lockersUpdated + activeLockersChanged;

                lock (_stateGate)
                {
                    _initialSyncCompleted = true;
                }

                var msg = totalChanges == 0
                    ? $"همگام و به‌روز ({sw.ElapsedMilliseconds}ms) — تغییری در برنا نبود."
                    : $"سینک لحظه‌ای انجام شد: {BuildChangesSummary(plansUpserted, membersInserted, membersUpdated, fpsSynced, feesInserted, feesUpdated, paymentsSynced, attendancesInserted, attendancesUpdated, lockersUpdated, activeLockersChanged)} ({sw.ElapsedMilliseconds}ms).";

                var okResult = new BornaSyncTickResultDto(
                    Ok: true, ReadOnlyEnforced: true, BlockedByGuard: false, SkippedNoSource: false,
                    SourceLabel: sourceLabel,
                    PlansUpserted: plansUpserted,
                    MembersInserted: membersInserted,
                    MembersUpdated: membersUpdated,
                    FingerprintsSynced: fpsSynced,
                    FeesInserted: feesInserted,
                    FeesUpdated: feesUpdated,
                    PaymentsSynced: paymentsSynced,
                    AttendancesInserted: attendancesInserted,
                    AttendancesUpdated: attendancesUpdated,
                    LockersUpdated: lockersUpdated,
                    ActiveLockersChanged: activeLockersChanged,
                    ElapsedMs: sw.ElapsedMilliseconds,
                    CheckedAtUtc: DateTime.UtcNow,
                    Message: msg);

                StoreTickResult(okResult, isError: false, state: totalChanges > 0 ? "synced" : "idle");

                if (totalChanges > 0)
                {
                    try { SyncChanged?.Invoke(okResult); } catch { }
                }

                return okResult;
            }
            finally
            {
                try { await tran.RollbackAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            var errResult = new BornaSyncTickResultDto(
                Ok: false, ReadOnlyEnforced: true, BlockedByGuard: false, SkippedNoSource: false,
                SourceLabel: sourceLabel,
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                ElapsedMs: sw.ElapsedMilliseconds,
                CheckedAtUtc: DateTime.UtcNow,
                Message: $"خطا در سینک لحظه‌ای با برنا ({sourceLabel}): {SanitizeExceptionMessage(ex)}");
            StoreTickResult(errResult, isError: true, state: "error");
            return errResult;
        }
        finally
        {
            _tickLock.Release();
        }
    }

    private async Task<int> SyncPlansAsync(
        SqlConnection src,
        SqlTransaction tran,
        ClubOsDbContext db,
        Dictionary<int, MembershipPlan> planByLegacyId,
        CancellationToken ct)
    {
        var activeCol = await ResolveActiveColumnAsync(src, tran, "tbl_Sport", ct).ConfigureAwait(false);
        var activeExpr = activeCol is not null ? $"[{activeCol}]" : "CAST(1 AS bit)";

        var rows = new List<(int SportId, string SportName, decimal MonthCostToman, double DurationMonths, int SessionsInMonth, bool Active)>();
        var sigHash = 17;
        await using (var cmd = src.CreateCommand())
        {
            cmd.Transaction = tran;
            cmd.CommandTimeout = 5;
            cmd.CommandText = $"SELECT sportID, SportName, MonthCost, duration, SessionInMonth, {activeExpr} FROM dbo.tbl_Sport ORDER BY sportID";
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var item = (
                    r.GetInt32(0),
                    r.IsDBNull(1) ? "" : r.GetString(1),
                    r.IsDBNull(2) ? 0m : Convert.ToDecimal(r.GetValue(2), CultureInfo.InvariantCulture),
                    r.IsDBNull(3) ? 1.0 : Convert.ToDouble(r.GetValue(3), CultureInfo.InvariantCulture),
                    r.IsDBNull(4) ? 26 : Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture),
                    !r.IsDBNull(5) && Convert.ToBoolean(r.GetValue(5), CultureInfo.InvariantCulture));
                rows.Add(item);
                sigHash = HashCode.Combine(sigHash, item.Item1, item.Item2, item.Item3, item.Item4, item.Item5, item.Item6);
            }
        }

        if (_initialSyncCompleted && sigHash == _lastSeenPlanHash && rows.Count > 0)
        {
            return 0;
        }

        var existingAll = await db.MembershipPlans.ToListAsync(ct).ConfigureAwait(false);
        var changed = 0;

        foreach (var sp in rows)
        {
            var title = Truncate(PersianDateHelper.NormalizePersianText(sp.SportName), 140);
            if (string.IsNullOrWhiteSpace(title)) title = $"پلن {sp.SportId}";
            var durationDays = Math.Max(1, (int)Math.Round(sp.DurationMonths * 30.0));
            var totalSessions = sp.SessionsInMonth > 0 ? sp.SessionsInMonth : 26;
            var priceIrr = (long)Math.Round(Math.Max(0m, sp.MonthCostToman) * 10m);

            if (planByLegacyId.TryGetValue(sp.SportId, out var existing))
            {
                if (existing.Title != title ||
                    existing.DurationDays != durationDays ||
                    existing.TotalSessions != totalSessions ||
                    existing.PriceIrr != priceIrr ||
                    existing.IsActive != sp.Active)
                {
                    existing.Title = title;
                    existing.DurationDays = durationDays;
                    existing.TotalSessions = totalSessions;
                    existing.PriceIrr = priceIrr;
                    existing.IsActive = sp.Active;
                    changed++;
                }
                continue;
            }

            var matchByTitle = existingAll.FirstOrDefault(p =>
                !p.LegacyPlanId.HasValue &&
                string.Equals(PersianDateHelper.NormalizePersianText(p.Title), title, StringComparison.OrdinalIgnoreCase));

            if (matchByTitle is not null)
            {
                matchByTitle.LegacyPlanId = sp.SportId;
                matchByTitle.DurationDays = durationDays;
                matchByTitle.TotalSessions = totalSessions;
                matchByTitle.PriceIrr = priceIrr;
                matchByTitle.IsActive = sp.Active;
                planByLegacyId[sp.SportId] = matchByTitle;
                changed++;
                continue;
            }

            var newPlan = new MembershipPlan
            {
                LegacyPlanId = sp.SportId,
                Title = title,
                DurationDays = durationDays,
                TotalSessions = totalSessions,
                PriceIrr = priceIrr,
                IsActive = sp.Active
            };
            db.MembershipPlans.Add(newPlan);
            existingAll.Add(newPlan);
            planByLegacyId[sp.SportId] = newPlan;
            changed++;
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        _lastSeenPlanHash = sigHash;
        return changed;
    }

    private async Task<(int Inserted, int Updated, int FingerprintsSynced)> SyncMembersAndFingerprintsAsync(
        SqlConnection src,
        SqlTransaction tran,
        ClubOsDbContext db,
        bool syncFingerprints,
        CancellationToken ct)
    {
        var activeCol = await ResolveActiveColumnAsync(src, tran, "tbl_Members", ct).ConfigureAwait(false);
        var hasFpCol = await ColumnExistsAsync(src, tran, "tbl_Members", "FingerPrintFeature", ct).ConfigureAwait(false);
        var hasFpIdCol = await ColumnExistsAsync(src, tran, "tbl_Members", "FingerPrintID", ct).ConfigureAwait(false);
        var hasExtraFingerTable = syncFingerprints && await TableExistsAsync(src, tran, "tbl_memberFinger", ct).ConfigureAwait(false);

        var activeExpr = activeCol is not null ? $"[{activeCol}]" : "CAST(1 AS bit)";
        var fpLenExpr = hasFpCol ? "ISNULL(DATALENGTH(FingerPrintFeature), 0)" : "0";
        var fpHashExpr = hasFpCol
            ? "ISNULL(BINARY_CHECKSUM(CAST(SUBSTRING(CAST(FingerPrintFeature AS varbinary(max)), 1, 512) AS varbinary(512))), 0)"
            : "0";
        var fpIdExpr = hasFpIdCol ? "ISNULL(FingerPrintID, 0)" : "0";

        // Phase A: Lightweight signature scan (never pulls 498-byte BLOBs for unchanged members!)
        var currentSigs = new Dictionary<int, MemberSignature>();
        var changedIds = new List<int>();

        await using (var sigCmd = src.CreateCommand())
        {
            sigCmd.Transaction = tran;
            sigCmd.CommandTimeout = 8;
            sigCmd.CommandText = $"""
                SELECT MemberID_int,
                       {activeExpr},
                       {fpIdExpr},
                       {fpLenExpr},
                       ISNULL(BINARY_CHECKSUM(
                           LEFT(CAST(ISNULL(Fname_nvc, N'') AS nvarchar(max)), 120),
                           LEFT(CAST(ISNULL(Lname_nvc, N'') AS nvarchar(max)), 120),
                           LEFT(CAST(ISNULL(Phone_nvc, N'') AS nvarchar(max)), 40),
                           LEFT(CAST(ISNULL(Mobile, N'') AS nvarchar(max)), 40),
                           LEFT(CAST(ISNULL(NationalID, N'') AS nvarchar(max)), 30),
                           sex, BirthDate, Insurance_bit, InsuranceStartDate,
                           LEFT(CAST(ISNULL(Description, N'') AS nvarchar(max)), 256),
                           LEFT(CAST(ISNULL(MemberCardNumber, N'') AS nvarchar(max)), 64),
                           {activeExpr}, {fpIdExpr}, {fpHashExpr}
                       ), 0)
                FROM dbo.tbl_Members
                ORDER BY MemberID_int
                """;
            await using var r = await sigCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var id = r.GetInt32(0);
                var sig = new MemberSignature(
                    Active: r.IsDBNull(1) || Convert.ToBoolean(r.GetValue(1), CultureInfo.InvariantCulture),
                    FingerPrintId: r.IsDBNull(2) ? 0 : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture),
                    FingerPrintByteLen: r.IsDBNull(3) ? 0 : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture),
                    Checksum: r.IsDBNull(4) ? 0 : Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture));
                currentSigs[id] = sig;

                if (!_memberSignatures.TryGetValue(id, out var prev) || prev != sig)
                {
                    changedIds.Add(id);
                }
            }
        }

        // Phase B: Lightweight signature scan for tbl_memberFinger
        var currentExtraSigs = new Dictionary<int, ExtraFingerSignature>();
        var extraChangedIds = new List<int>();
        if (hasExtraFingerTable)
        {
            await using var exSigCmd = src.CreateCommand();
            exSigCmd.Transaction = tran;
            exSigCmd.CommandTimeout = 8;
            exSigCmd.CommandText = """
                SELECT MemberID_int,
                       COUNT(*),
                       ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(LEFT(CAST(ISNULL(Description, N'') AS nvarchar(max)), 80), DATALENGTH(FingerPrint), CAST(SUBSTRING(CAST(FingerPrint AS varbinary(max)), 1, 512) AS varbinary(512)))), 0)
                FROM dbo.tbl_memberFinger
                WHERE MemberID_int IS NOT NULL AND FingerPrint IS NOT NULL AND DATALENGTH(FingerPrint) > 0
                GROUP BY MemberID_int
                """;
            await using var r = await exSigCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var id = r.GetInt32(0);
                var sig = new ExtraFingerSignature(r.GetInt32(1), r.GetInt32(2));
                currentExtraSigs[id] = sig;

                if (!_extraFingerSignatures.TryGetValue(id, out var prev) || prev != sig)
                {
                    extraChangedIds.Add(id);
                }
            }
        }

        if (changedIds.Count == 0 && extraChangedIds.Count == 0)
        {
            return (0, 0, 0);
        }

        var fetchIds = changedIds.Union(extraChangedIds).Distinct().ToList();
        var memberRows = await FetchMembersByIdsAsync(src, tran, fetchIds, activeExpr, hasFpCol, hasFpIdCol, syncFingerprints, ct).ConfigureAwait(false);
        var extraFingers = (hasExtraFingerTable && extraChangedIds.Count > 0)
            ? await FetchExtraFingersByIdsAsync(src, tran, extraChangedIds, ct).ConfigureAwait(false)
            : new Dictionary<int, List<(string Label, byte[] Bytes)>>();

        var targetMembers = new List<Member>(fetchIds.Count);
        foreach (var chunk in fetchIds.Chunk(500))
        {
            var chunkIds = chunk.ToList();
            var batch = await db.Members
                .Include(m => m.Fingerprints)
                .Where(m => m.LegacyMemberId.HasValue && chunkIds.Contains(m.LegacyMemberId.Value))
                .ToListAsync(ct)
                .ConfigureAwait(false);
            targetMembers.AddRange(batch);
        }

        var memberByLegacyId = targetMembers.ToDictionary(m => m.LegacyMemberId!.Value, m => m);
        var usedCodes = new HashSet<string>(
            await db.Members.AsNoTracking().Select(m => m.MemberCode).ToListAsync(ct).ConfigureAwait(false),
            StringComparer.OrdinalIgnoreCase);

        // Phase C: Release stale/reassigned legacy slot-1 TerminalFingerprintIds first to avoid unique index collisions.
        if (syncFingerprints)
        {
            var needFlushRelease = false;
            foreach (var mr in memberRows)
            {
                if (!memberByLegacyId.TryGetValue(mr.LegacyId, out var existing)) continue;
                var hasFp = (mr.FingerPrintFeature is { Length: > 0 }) || (mr.FingerPrintId is > 0);
                int? desiredId = mr.FingerPrintId is > 0 ? mr.FingerPrintId : null;
                var slot1 = existing.Fingerprints.FirstOrDefault(f => f.SlotIndex == 1);

                if (!hasFp)
                {
                    if (slot1 is not null)
                    {
                        db.MemberFingerprints.Remove(slot1);
                        existing.Fingerprints.Remove(slot1);
                        needFlushRelease = true;
                    }
                    var remaining = existing.Fingerprints.OrderBy(f => f.SlotIndex).FirstOrDefault();
                    if (existing.FingerprintSlotId != remaining?.TerminalFingerprintId ||
                        existing.FingerprintTemplate != remaining?.TemplateBytes)
                    {
                        existing.FingerprintSlotId = remaining?.TerminalFingerprintId;
                        existing.FingerprintTemplate = remaining?.TemplateBytes;
                        needFlushRelease = true;
                    }
                }
                else if (slot1 is not null && slot1.TerminalFingerprintId.HasValue && slot1.TerminalFingerprintId != desiredId)
                {
                    slot1.TerminalFingerprintId = null;
                    existing.FingerprintSlotId = null;
                    needFlushRelease = true;
                }
            }

            if (needFlushRelease)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
        }

        var usedTerminalFpIds = syncFingerprints
            ? new HashSet<int>(
                await db.MemberFingerprints
                    .AsNoTracking()
                    .Where(f => f.TerminalFingerprintId.HasValue)
                    .Select(f => f.TerminalFingerprintId!.Value)
                    .ToListAsync(ct)
                    .ConfigureAwait(false))
            : new HashSet<int>();

        var inserted = 0;
        var updated = 0;
        var fpSynced = 0;

        foreach (var mr in memberRows)
        {
            var first = Truncate(PersianDateHelper.NormalizePersianText(mr.FirstName), 100);
            var last = Truncate(PersianDateHelper.NormalizePersianText(mr.LastName), 100);
            if (string.IsNullOrWhiteSpace(first)) first = "عضو";
            if (string.IsNullOrWhiteSpace(last)) last = mr.LegacyId.ToString(CultureInfo.InvariantCulture);

            var phone = TruncateNullable(CleanDigits(mr.Mobile) ?? CleanDigits(mr.Phone), 32);
            var national = TruncateNullable(CleanDigits(mr.NationalId), 20);
            var card = TruncateNullable(CleanDigits(mr.CardNumber), 64);
            var gender = mr.Sex == 2 ? Gender.Female : Gender.Male;
            var status = mr.Active ? MemberStatus.Active : MemberStatus.Archived;
            var notes = string.IsNullOrWhiteSpace(mr.Description) ? null : TruncateNullable(PersianDateHelper.NormalizePersianText(mr.Description), 1000);

            if (memberByLegacyId.TryGetValue(mr.LegacyId, out var existing))
            {
                var rowChanged = false;
                if (existing.FirstName != first) { existing.FirstName = first; rowChanged = true; }
                if (existing.LastName != last) { existing.LastName = last; rowChanged = true; }
                if (existing.PhoneNumber != phone) { existing.PhoneNumber = phone; rowChanged = true; }
                if (existing.NationalCode != national) { existing.NationalCode = national; rowChanged = true; }
                if (existing.CardNumber != card) { existing.CardNumber = card; rowChanged = true; }
                if (existing.Gender != gender) { existing.Gender = gender; rowChanged = true; }
                if (existing.BirthDate != mr.BirthDate) { existing.BirthDate = mr.BirthDate; rowChanged = true; }
                if (existing.Status != status) { existing.Status = status; rowChanged = true; }
                if (existing.HasInsurance != mr.HasInsurance) { existing.HasInsurance = mr.HasInsurance; rowChanged = true; }
                if (existing.InsuranceStartDate != mr.InsuranceStartDate) { existing.InsuranceStartDate = mr.InsuranceStartDate; rowChanged = true; }
                if (existing.Notes != notes) { existing.Notes = notes; rowChanged = true; }

                if (syncFingerprints)
                {
                    if (SyncSlot1Fingerprint(existing, mr.FingerPrintId, mr.FingerPrintFeature, usedTerminalFpIds))
                    {
                        fpSynced++;
                    }
                    if (extraFingers.TryGetValue(mr.LegacyId, out var extra))
                    {
                        fpSynced += AttachExtraFingers(existing, extra);
                    }
                }

                if (rowChanged)
                {
                    existing.UpdatedAtUtc = DateTime.UtcNow;
                    updated++;
                }
                continue;
            }

            // New member
            var baseNum = mr.MemberNumber > 0 ? mr.MemberNumber : mr.LegacyId;
            var code = Truncate($"M-{baseNum:D5}", 32);
            if (!usedCodes.Add(code))
            {
                var attempt = 1;
                do
                {
                    code = Truncate(attempt == 1 ? $"M-{mr.LegacyId:D5}-L" : $"M-{mr.LegacyId:D5}-L{attempt}", 32);
                    attempt++;
                }
                while (!usedCodes.Add(code));
            }

            int? cleanFpId = null;
            if (syncFingerprints && mr.FingerPrintId is > 0 && usedTerminalFpIds.Add(mr.FingerPrintId.Value))
            {
                cleanFpId = mr.FingerPrintId.Value;
            }

            var mem = new Member
            {
                LegacyMemberId = mr.LegacyId,
                MemberCode = code,
                FirstName = first,
                LastName = last,
                PhoneNumber = phone,
                NationalCode = national,
                CardNumber = card,
                Gender = gender,
                BirthDate = mr.BirthDate,
                FingerprintSlotId = cleanFpId,
                FingerprintTemplate = syncFingerprints ? mr.FingerPrintFeature : null,
                Status = status,
                HasInsurance = mr.HasInsurance,
                InsuranceStartDate = mr.InsuranceStartDate,
                Notes = notes,
                CreatedAtUtc = mr.CreatedDate.HasValue
                    ? (mr.CreatedDate.Value.Kind == DateTimeKind.Utc ? mr.CreatedDate.Value : ToUtcFromTehran(mr.CreatedDate.Value))
                    : DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };

            if (syncFingerprints)
            {
                if (mr.FingerPrintFeature is { Length: > 0 } || cleanFpId.HasValue)
                {
                    mem.Fingerprints.Add(new MemberFingerprint
                    {
                        SlotIndex = 1,
                        FingerLabel = "شست راست (برنا)",
                        TerminalFingerprintId = cleanFpId,
                        TemplateBytes = mr.FingerPrintFeature,
                        EnrolledAtUtc = mem.CreatedAtUtc
                    });
                    fpSynced++;
                }

                if (extraFingers.TryGetValue(mr.LegacyId, out var extra))
                {
                    fpSynced += AttachExtraFingers(mem, extra);
                }
            }

            db.Members.Add(mem);
            memberByLegacyId[mr.LegacyId] = mem;
            inserted++;
        }

        if (inserted > 0 || updated > 0 || fpSynced > 0)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        _memberSignatures = currentSigs;
        _extraFingerSignatures = currentExtraSigs;
        return (inserted, updated, fpSynced);
    }

    private async Task<(int Inserted, int Updated, int PaymentsSynced)> SyncFeesAndPaymentsAsync(
        SqlConnection src,
        SqlTransaction tran,
        ClubOsDbContext db,
        Dictionary<int, int> memberIdByLegacyId,
        Dictionary<int, MembershipPlan> planByLegacyId,
        bool forceFullRescan,
        CancellationToken ct)
    {
        var currentSigs = new Dictionary<int, FeeSignature>();
        var changedIds = new List<int>();

        await using (var sigCmd = src.CreateCommand())
        {
            sigCmd.Transaction = tran;
            sigCmd.CommandTimeout = 8;
            sigCmd.CommandText = """
                SELECT FeesID_int,
                       ISNULL(BINARY_CHECKSUM(MemberID_int, ReceiptDate_nvc, ReceiptDate_en, FeesApplyDate, totalFees, takhfif, Baghimandeh, SessionInMonth, duration, AdditionalDays, PayWithPos, Sport, sportName), 0)
                FROM dbo.tbl_Fees
                ORDER BY FeesID_int
                """;
            await using var r = await sigCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var feeId = r.GetInt32(0);
                var sig = new FeeSignature(r.IsDBNull(1) ? 0 : r.GetInt32(1));
                currentSigs[feeId] = sig;

                if (!_feeSignatures.TryGetValue(feeId, out var prev) || prev != sig)
                {
                    changedIds.Add(feeId);
                }
            }
        }

        if (changedIds.Count == 0)
        {
            return (0, 0, 0);
        }

        // On initial catch-up if target already has fees, still fetch only missing/changed ones in clean batches.
        var existingFeeIds = new HashSet<int>(
            await db.MemberSubscriptions
                .AsNoTracking()
                .Where(s => s.LegacyFeeId.HasValue)
                .Select(s => s.LegacyFeeId!.Value)
                .ToListAsync(ct)
                .ConfigureAwait(false));

        // On normal startup catch-up against an already-synced DB, skip untouched historical rows unless missing or in recent window.
        // On explicit Full Rescan, inspect all changed/missing fees including historical debt settlements (W8).
        var isFirstTickAfterStart = !_initialSyncCompleted && !forceFullRescan;
        var recentCutoffIds = new HashSet<int>(changedIds.OrderByDescending(x => x).Take(RecentFeesWindow));
        var idsToFetch = isFirstTickAfterStart
            ? changedIds.Where(id => !existingFeeIds.Contains(id) || recentCutoffIds.Contains(id)).ToList()
            : changedIds;

        if (idsToFetch.Count == 0)
        {
            _feeSignatures = currentSigs;
            return (0, 0, 0);
        }

        var rows = await FetchFeesByIdsAsync(src, tran, idsToFetch, ct).ConfigureAwait(false);
        var usedByFee = await FetchAttendanceCountsForFeesAsync(src, tran, idsToFetch, ct).ConfigureAwait(false);

        var existingSubs = new Dictionary<int, MemberSubscription>(idsToFetch.Count);
        foreach (var chunk in idsToFetch.Chunk(500))
        {
            var chunkIds = chunk.ToList();
            var batch = await db.MemberSubscriptions
                .Where(s => s.LegacyFeeId.HasValue && chunkIds.Contains(s.LegacyFeeId.Value))
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var s in batch) existingSubs[s.LegacyFeeId!.Value] = s;
        }

        var existingPayments = new Dictionary<long, PaymentTransaction>(idsToFetch.Count);
        foreach (var chunk in idsToFetch.Chunk(500))
        {
            var feeLongIds = chunk.Select(i => (long)i).ToList();
            var batch = await db.PaymentTransactions
                .Where(p => p.LegacyTransactionId.HasValue && feeLongIds.Contains(p.LegacyTransactionId.Value))
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var p in batch) existingPayments[p.LegacyTransactionId!.Value] = p;
        }

        var inserted = 0;
        var updated = 0;
        var paymentsSynced = 0;
        var newlyAdded = new List<(int FeeId, MemberSubscription Sub, long PaidIrr, PaymentMethod Method, string Desc, DateTime PaidAtUtc)>();

        foreach (var f in rows)
        {
            if (!memberIdByLegacyId.TryGetValue(f.LegacyMemberId, out var memberId)) continue;

            var startDate = ParseLegacyDate(f.FeesApplyDate, f.ReceiptDateShamsi, f.ReceiptDateEn);
            var days = Math.Max(1, (int)Math.Round(Math.Max(0.1, f.DurationMonths) * 30.0)) + Math.Max(0, f.AdditionalDays);
            var endDate = startDate.AddDays(days);

            planByLegacyId.TryGetValue(f.SportId, out var matchedPlan);
            var totalSessions = f.SessionInMonth > 0 ? f.SessionInMonth : (matchedPlan?.TotalSessions ?? 26);
            var used = Math.Min(totalSessions, usedByFee.GetValueOrDefault(f.FeeId, 0));

            var paidIrr = (long)Math.Round(Math.Max(0m, f.TotalFeesToman) * 10m);
            var discountIrr = (long)Math.Round(Math.Max(0m, f.DiscountToman) * 10m);
            var debtIrr = (long)Math.Round(Math.Max(0m, f.RemainingToman) * 10m);
            var totalIrr = paidIrr + discountIrr + debtIrr;

            var status = SubscriptionStatus.Active;
            if (used >= totalSessions) status = SubscriptionStatus.Completed;
            else if (endDate.Date < PersianDateHelper.TehranToday) status = SubscriptionStatus.Expired;

            var method = f.PayWithPos ? PaymentMethod.CardPos : PaymentMethod.Cash;
            var desc = string.IsNullOrWhiteSpace(f.SportName)
                ? "شهریه همگام از برنا"
                : Truncate(PersianDateHelper.NormalizePersianText(f.SportName), 300);

            if (existingSubs.TryGetValue(f.FeeId, out var sub))
            {
                var subChanged = false;
                if (sub.MemberId != memberId) { sub.MemberId = memberId; subChanged = true; }
                if (sub.PlanId != matchedPlan?.Id) { sub.PlanId = matchedPlan?.Id; subChanged = true; }
                if (sub.StartDate != startDate) { sub.StartDate = startDate; subChanged = true; }
                if (sub.EndDate != endDate) { sub.EndDate = endDate; subChanged = true; }
                if (sub.TotalSessions != totalSessions) { sub.TotalSessions = totalSessions; subChanged = true; }
                if (sub.UsedSessions != used) { sub.UsedSessions = used; subChanged = true; }
                if (sub.TotalAmountIrr != totalIrr) { sub.TotalAmountIrr = totalIrr; subChanged = true; }
                if (sub.PaidAmountIrr != paidIrr) { sub.PaidAmountIrr = paidIrr; subChanged = true; }
                if (sub.DiscountIrr != discountIrr) { sub.DiscountIrr = discountIrr; subChanged = true; }
                if (sub.Status != status) { sub.Status = status; subChanged = true; }

                if (subChanged)
                {
                    updated++;
                }

                if (paidIrr > 0)
                {
                    if (existingPayments.TryGetValue(f.FeeId, out var pay))
                    {
                        if (pay.AmountIrr != paidIrr || pay.Method != method || pay.Description != desc)
                        {
                            pay.AmountIrr = paidIrr;
                            pay.Method = method;
                            pay.Description = desc;
                            paymentsSynced++;
                        }
                    }
                    else
                    {
                        var newPay = new PaymentTransaction
                        {
                            LegacyTransactionId = f.FeeId,
                            MemberId = memberId,
                            SubscriptionId = sub.Id,
                            AmountIrr = paidIrr,
                            Method = method,
                            Category = PaymentCategory.MembershipFee,
                            Description = desc,
                            PaidAtUtc = ToUtcFromTehran(startDate)
                        };
                        db.PaymentTransactions.Add(newPay);
                        existingPayments[f.FeeId] = newPay;
                        paymentsSynced++;
                    }
                }
                continue;
            }

            var newSub = new MemberSubscription
            {
                LegacyFeeId = f.FeeId,
                MemberId = memberId,
                PlanId = matchedPlan?.Id,
                StartDate = startDate,
                EndDate = endDate,
                TotalSessions = totalSessions,
                UsedSessions = used,
                TotalAmountIrr = totalIrr,
                PaidAmountIrr = paidIrr,
                DiscountIrr = discountIrr,
                Status = status,
                CreatedAtUtc = ToUtcFromTehran(startDate)
            };
            db.MemberSubscriptions.Add(newSub);
            newlyAdded.Add((f.FeeId, newSub, paidIrr, method, desc, ToUtcFromTehran(startDate)));
            inserted++;
        }

        if (inserted > 0 || updated > 0 || paymentsSynced > 0)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (newlyAdded.Count > 0)
        {
            var addedPays = 0;
            foreach (var item in newlyAdded)
            {
                if (item.PaidIrr > 0 && !existingPayments.ContainsKey(item.FeeId))
                {
                    db.PaymentTransactions.Add(new PaymentTransaction
                    {
                        LegacyTransactionId = item.FeeId,
                        MemberId = item.Sub.MemberId,
                        SubscriptionId = item.Sub.Id,
                        AmountIrr = item.PaidIrr,
                        Method = item.Method,
                        Category = PaymentCategory.MembershipFee,
                        Description = item.Desc,
                        PaidAtUtc = item.PaidAtUtc
                    });
                    addedPays++;
                }
            }

            if (addedPays > 0)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                paymentsSynced += addedPays;
            }
        }

        _feeSignatures = currentSigs;
        return (inserted, updated, paymentsSynced);
    }

    private async Task<(int Inserted, int Updated)> SyncAttendancesAsync(
        SqlConnection src,
        SqlTransaction tran,
        ClubOsDbContext db,
        Dictionary<int, int> memberIdByLegacyId,
        CancellationToken ct)
    {
        if (_lastEntranceIdWatermark == 0)
        {
            _lastEntranceIdWatermark = await db.AttendanceRecords
                .AsNoTracking()
                .Where(a => a.LegacyEntranceId.HasValue)
                .Select(a => a.LegacyEntranceId!.Value)
                .OrderByDescending(x => x)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);
        }

        var inserted = 0;
        var updated = 0;
        var affectedFeeIds = new HashSet<int>();

        // Part 1: New entrances after watermark
        var newRows = new List<LegacyEntranceRow>();
        await using (var cmd = src.CreateCommand())
        {
            cmd.Transaction = tran;
            cmd.CommandTimeout = 15;
            cmd.CommandText = """
                SELECT EnterID, MemberID_Int, EnterDate, EnterTime, ExitTime, LockerNumber, feesID, EnterType
                FROM dbo.tbl_Entrance
                WHERE EnterID > @Watermark
                ORDER BY EnterID
                """;
            cmd.Parameters.AddWithValue("@Watermark", _lastEntranceIdWatermark);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                newRows.Add(ReadEntranceRow(r));
            }
        }

        if (newRows.Count > 0)
        {
            var newFeeIds = newRows.Where(x => x.FeeId.HasValue).Select(x => x.FeeId!.Value).Distinct().ToList();
            var subIdByLegacyFee = newFeeIds.Count > 0
                ? await db.MemberSubscriptions
                    .AsNoTracking()
                    .Where(s => s.LegacyFeeId.HasValue && newFeeIds.Contains(s.LegacyFeeId.Value))
                    .ToDictionaryAsync(s => s.LegacyFeeId!.Value, s => s.Id, ct)
                    .ConfigureAwait(false)
                : new Dictionary<int, int>();

            var batchCount = 0;
            var pendingMaxEnterId = _lastEntranceIdWatermark;
            var skippedMissingMember = false;
            foreach (var row in newRows)
            {
                if (!memberIdByLegacyId.TryGetValue(row.LegacyMemberId, out var memId))
                {
                    skippedMissingMember = true;
                    continue;
                }

                var dateLocal = PersianDateHelper.TryParsePersianDate(row.EnterDateStr, out var d) ? d : PersianDateHelper.TehranToday;
                var enteredAtUtc = CombineTehranDateAndTimeToUtc(dateLocal, row.EnterTimeStr);
                DateTime? exitedAtUtc = !string.IsNullOrWhiteSpace(row.ExitTimeStr)
                    ? CombineTehranDateAndTimeToUtc(dateLocal, row.ExitTimeStr)
                    : null;
                if (exitedAtUtc.HasValue && exitedAtUtc.Value < enteredAtUtc)
                {
                    exitedAtUtc = exitedAtUtc.Value.AddDays(1);
                }

                int? subId = row.FeeId.HasValue && subIdByLegacyFee.TryGetValue(row.FeeId.Value, out var mapped)
                    ? mapped
                    : null;

                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    LegacyEntranceId = row.EnterId,
                    MemberId = memId,
                    SubscriptionId = subId,
                    LockerNumber = row.LockerNumber is > 0 ? row.LockerNumber : null,
                    EnteredAtUtc = enteredAtUtc,
                    ExitedAtUtc = exitedAtUtc,
                    Direction = row.EnterType == 2 ? AttendanceDirection.Exit : AttendanceDirection.Entry,
                    IsBlocked = false
                });

                if (row.FeeId.HasValue) affectedFeeIds.Add(row.FeeId.Value);
                if (!skippedMissingMember && row.EnterId > pendingMaxEnterId)
                {
                    pendingMaxEnterId = row.EnterId;
                }
                inserted++;
                batchCount++;

                if (batchCount >= 1000)
                {
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    db.ChangeTracker.Clear();
                    // C2: Only advance watermark after SaveChangesAsync succeeds (and never skip unresolved members).
                    if (!skippedMissingMember && pendingMaxEnterId > _lastEntranceIdWatermark)
                    {
                        _lastEntranceIdWatermark = pendingMaxEnterId;
                    }
                    batchCount = 0;
                }
            }

            if (batchCount > 0)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                if (!skippedMissingMember && pendingMaxEnterId > _lastEntranceIdWatermark)
                {
                    _lastEntranceIdWatermark = pendingMaxEnterId;
                }
            }
        }

        // Part 2: Check open recent entrances so exits recorded in Borna reflect in ClubOS in real time
        var openRecent = await db.AttendanceRecords
            .Where(a => a.LegacyEntranceId.HasValue && a.ExitedAtUtc == null)
            .OrderByDescending(a => a.LegacyEntranceId)
            .Take(RecentAttendanceWindow)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (openRecent.Count > 0)
        {
            var openIds = openRecent.Select(x => x.LegacyEntranceId!.Value).ToList();
            var srcExits = new Dictionary<long, (string? EnterDateStr, string? EnterTimeStr, string? ExitTimeStr, int? LockerNumber)>();

            await using (var cmd = src.CreateCommand())
            {
                cmd.Transaction = tran;
                cmd.CommandTimeout = 8;
                var paramNames = BuildInt64Params(cmd, "@E", openIds);
                cmd.CommandText = $"SELECT EnterID, EnterDate, EnterTime, ExitTime, LockerNumber FROM dbo.tbl_Entrance WHERE EnterID IN ({paramNames}) AND ExitTime IS NOT NULL AND LTRIM(RTRIM(CAST(ExitTime AS nvarchar(max)))) <> N''";
                await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    srcExits[Convert.ToInt64(r.GetValue(0))] = (
                        r.IsDBNull(1) ? null : r.GetString(1),
                        r.IsDBNull(2) ? null : r.GetString(2),
                        r.IsDBNull(3) ? null : r.GetString(3),
                        r.IsDBNull(4) ? (int?)null : Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture));
                }
            }

            foreach (var rec in openRecent)
            {
                if (!srcExits.TryGetValue(rec.LegacyEntranceId!.Value, out var exInfo)) continue;
                var dateLocal = PersianDateHelper.TryParsePersianDate(exInfo.EnterDateStr, out var d)
                    ? d
                    : PersianDateHelper.ToTehranTime(rec.EnteredAtUtc).Date;
                var exitedAtUtc = CombineTehranDateAndTimeToUtc(dateLocal, exInfo.ExitTimeStr);
                if (exitedAtUtc < rec.EnteredAtUtc) exitedAtUtc = exitedAtUtc.AddDays(1);
                rec.ExitedAtUtc = exitedAtUtc;
                if (!rec.LockerNumber.HasValue && exInfo.LockerNumber is > 0)
                {
                    rec.LockerNumber = exInfo.LockerNumber;
                }
                updated++;
            }

            if (updated > 0)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
        }

        // Part 3: Refresh UsedSessions for subscriptions that received new entrances
        if (affectedFeeIds.Count > 0)
        {
            var feeIdList = affectedFeeIds.ToList();
            var counts = await FetchAttendanceCountsForFeesAsync(src, tran, feeIdList, ct).ConfigureAwait(false);
            var subsToUpdate = new List<MemberSubscription>(feeIdList.Count);
            foreach (var chunk in feeIdList.Chunk(500))
            {
                var chunkIds = chunk.ToList();
                var batch = await db.MemberSubscriptions
                    .Where(s => s.LegacyFeeId.HasValue && chunkIds.Contains(s.LegacyFeeId.Value))
                    .ToListAsync(ct)
                    .ConfigureAwait(false);
                subsToUpdate.AddRange(batch);
            }

            var subDirty = false;
            foreach (var s in subsToUpdate)
            {
                if (!s.LegacyFeeId.HasValue) continue;
                var used = Math.Min(s.TotalSessions, counts.GetValueOrDefault(s.LegacyFeeId.Value, s.UsedSessions));
                if (s.UsedSessions != used)
                {
                    s.UsedSessions = used;
                    if (used >= s.TotalSessions) s.Status = SubscriptionStatus.Completed;
                    subDirty = true;
                }
            }

            if (subDirty)
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
        }

        return (inserted, updated);
    }

    private async Task<(int LockersUpdated, int ActiveChanged)> SyncLockersAsync(
        SqlConnection src,
        SqlTransaction tran,
        ClubOsDbContext db,
        Dictionary<int, int> memberIdByLegacyId,
        CancellationToken ct)
    {
        var rows = new List<LegacyLockerRow>();
        var currentSigs = new Dictionary<int, LockerSignature>();
        var anyChanged = false;

        await using (var cmd = src.CreateCommand())
        {
            cmd.Transaction = tran;
            cmd.CommandTimeout = 5;
            cmd.CommandText = "SELECT lockerId, isActive, ReservedFor, memberId, allocateDate, allocateTime, releaseTime FROM dbo.tbl_Locker ORDER BY lockerId";
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var num = r.GetInt32(0);
                var active = r.IsDBNull(1) || Convert.ToBoolean(r.GetValue(1), CultureInfo.InvariantCulture);
                var resFor = r.IsDBNull(2) ? (int?)null : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture);
                if (resFor <= 0) resFor = null;
                var occMem = r.IsDBNull(3) ? (int?)null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture);
                if (occMem <= 0) occMem = null;
                var allocDate = r.IsDBNull(4) ? (DateTime?)null : Convert.ToDateTime(r.GetValue(4), CultureInfo.InvariantCulture);
                var allocTime = r.IsDBNull(5) ? null : r.GetString(5);
                var releaseTime = r.IsDBNull(6) ? null : r.GetString(6);

                var row = new LegacyLockerRow(num, active, resFor, occMem, allocDate, allocTime, releaseTime);
                rows.Add(row);

                var sig = new LockerSignature(active, resFor ?? 0, occMem ?? 0, allocDate?.Date ?? DateTime.MinValue, allocTime ?? string.Empty, releaseTime ?? string.Empty);
                currentSigs[num] = sig;
                if (!_lockerSignatures.TryGetValue(num, out var prev) || prev != sig)
                {
                    anyChanged = true;
                }
            }
        }

        if (!anyChanged && _initialSyncCompleted)
        {
            return (0, 0);
        }

        var targetLockers = await db.Lockers
            .ToDictionaryAsync(l => l.LockerNumber, l => l, ct)
            .ConfigureAwait(false);

        var activeAssignments = await db.LockerAssignments
            .Where(a => a.IsActive)
            .ToDictionaryAsync(a => a.LockerId, a => a, ct)
            .ConfigureAwait(false);

        var lockersUpdated = 0;
        var activeChanged = 0;
        var toCreate = new List<(int LockerId, int MemberId, DateTime AssignedAtUtc)>();
        var releasedAny = false;

        foreach (var lk in rows)
        {
            if (!targetLockers.TryGetValue(lk.LockerNumber, out var target)) continue;
            var metaChanged = false;

            if (target.IsEnabled != lk.IsActive)
            {
                target.IsEnabled = lk.IsActive;
                metaChanged = true;
            }

            int? desiredReservedId = null;
            if (lk.ReservedForLegacyMemberId.HasValue &&
                memberIdByLegacyId.TryGetValue(lk.ReservedForLegacyMemberId.Value, out var resMemId))
            {
                desiredReservedId = resMemId;
            }
            if (target.ReservedForMemberId != desiredReservedId)
            {
                target.ReservedForMemberId = desiredReservedId;
                metaChanged = true;
            }

            if (metaChanged) lockersUpdated++;

            var isOccupiedInBorna =
                lk.IsActive &&
                lk.OccupiedLegacyMemberId.HasValue &&
                string.IsNullOrWhiteSpace(lk.ReleaseTime) &&
                memberIdByLegacyId.TryGetValue(lk.OccupiedLegacyMemberId.Value, out _);

            activeAssignments.TryGetValue(target.Id, out var currentAssignment);

            if (isOccupiedInBorna)
            {
                var occMemberId = memberIdByLegacyId[lk.OccupiedLegacyMemberId!.Value];
                var assignedUtc = CombineTehranDateAndTimeToUtc(lk.AllocateDate?.Date ?? PersianDateHelper.TehranToday, lk.AllocateTime);
                _bornaManagedLockerNumbers.Add(lk.LockerNumber);

                if (currentAssignment is null)
                {
                    toCreate.Add((target.Id, occMemberId, assignedUtc));
                }
                else if (currentAssignment.MemberId != occMemberId)
                {
                    currentAssignment.IsActive = false;
                    currentAssignment.ReleasedAtUtc = DateTime.UtcNow;
                    currentAssignment.ReleaseReason = "جابه‌جایی همگام از برنا";
                    releasedAny = true;
                    activeChanged++;
                    toCreate.Add((target.Id, occMemberId, assignedUtc));
                }
            }
            else if (currentAssignment is not null)
            {
                // W4: Only release when this locker was previously synced from Borna or Borna explicitly transitioned from occupied -> released.
                var prevSigFound = _lockerSignatures.TryGetValue(lk.LockerNumber, out var prevSig);
                var bornaReportedRelease =
                    _bornaManagedLockerNumbers.Contains(lk.LockerNumber) ||
                    (prevSigFound && prevSig.OccupiedMemberId != 0) ||
                    !string.IsNullOrWhiteSpace(lk.ReleaseTime);

                if (bornaReportedRelease)
                {
                    currentAssignment.IsActive = false;
                    currentAssignment.ReleasedAtUtc = !string.IsNullOrWhiteSpace(lk.ReleaseTime)
                        ? CombineTehranDateAndTimeToUtc(lk.AllocateDate?.Date ?? PersianDateHelper.TehranToday, lk.ReleaseTime)
                        : DateTime.UtcNow;
                    currentAssignment.ReleaseReason = "آزادسازی همگام از برنا";
                    _bornaManagedLockerNumbers.Remove(lk.LockerNumber);
                    releasedAny = true;
                    activeChanged++;
                }
            }
        }

        // Flush metadata + releases FIRST so IX_LockerAssignments_LockerId ([IsActive]=1) never collides!
        if (lockersUpdated > 0 || releasedAny)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (toCreate.Count > 0)
        {
            foreach (var item in toCreate)
            {
                db.LockerAssignments.Add(new LockerAssignment
                {
                    LockerId = item.LockerId,
                    MemberId = item.MemberId,
                    AssignedAtUtc = item.AssignedAtUtc,
                    IsActive = true
                });
                activeChanged++;
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        _lockerSignatures = currentSigs;
        return (lockersUpdated, activeChanged);
    }

    private static bool SyncSlot1Fingerprint(
        Member member,
        int? desiredId,
        byte[]? featureBytes,
        HashSet<int> usedTerminalFpIds)
    {
        var hasFpBytes = featureBytes is { Length: > 0 };
        int? cleanId = desiredId is > 0 ? desiredId : null;
        if (!hasFpBytes && !cleanId.HasValue) return false;

        var slot1 = member.Fingerprints.FirstOrDefault(f => f.SlotIndex == 1);
        int? syncedId = null;
        if (cleanId.HasValue)
        {
            if (slot1?.TerminalFingerprintId == cleanId.Value || usedTerminalFpIds.Add(cleanId.Value))
            {
                syncedId = cleanId.Value;
            }
        }

        var changed = false;
        if (syncedId.HasValue && member.FingerprintSlotId != syncedId)
        {
            member.FingerprintSlotId = syncedId;
            changed = true;
        }

        if (hasFpBytes && (member.FingerprintTemplate is null || !member.FingerprintTemplate.AsSpan().SequenceEqual(featureBytes!)))
        {
            member.FingerprintTemplate = featureBytes;
            changed = true;
        }

        if (slot1 is null)
        {
            member.Fingerprints.Add(new MemberFingerprint
            {
                SlotIndex = 1,
                FingerLabel = "شست راست (برنا)",
                TerminalFingerprintId = syncedId,
                TemplateBytes = featureBytes,
                EnrolledAtUtc = member.CreatedAtUtc
            });
            return true;
        }

        if (syncedId.HasValue && slot1.TerminalFingerprintId != syncedId)
        {
            slot1.TerminalFingerprintId = syncedId;
            changed = true;
        }
        if (hasFpBytes && (slot1.TemplateBytes is null || !slot1.TemplateBytes.AsSpan().SequenceEqual(featureBytes!)))
        {
            slot1.TemplateBytes = featureBytes;
            changed = true;
        }

        return changed;
    }

    private static int AttachExtraFingers(Member member, List<(string Label, byte[] Bytes)> extra)
    {
        var added = 0;
        foreach (var (lbl, bytes) in extra)
        {
            if (bytes.Length == 0) continue;
            if (member.Fingerprints.Any(f => f.TemplateBytes is { Length: > 0 } b && b.AsSpan().SequenceEqual(bytes)))
                continue;

            int? freeSlot = null;
            for (var s = 1; s <= 3; s++)
            {
                if (!member.Fingerprints.Any(f => f.SlotIndex == s))
                {
                    freeSlot = s;
                    break;
                }
            }
            if (!freeSlot.HasValue) break;

            var defaultLbl = freeSlot.Value switch
            {
                1 => "شست راست (برنا)",
                2 => "اشاره راست (برنا)",
                _ => "اشاره چپ (برنا)"
            };

            member.Fingerprints.Add(new MemberFingerprint
            {
                SlotIndex = freeSlot.Value,
                FingerLabel = string.IsNullOrWhiteSpace(lbl) ? defaultLbl : lbl,
                TerminalFingerprintId = null,
                TemplateBytes = bytes,
                EnrolledAtUtc = member.CreatedAtUtc
            });
            added++;
        }
        return added;
    }

    private static async Task<List<LegacyMemberRow>> FetchMembersByIdsAsync(
        SqlConnection src,
        SqlTransaction tran,
        List<int> ids,
        string activeExpr,
        bool hasFpCol,
        bool hasFpIdCol,
        bool includeBlob,
        CancellationToken ct)
    {
        var list = new List<LegacyMemberRow>(ids.Count);
        var fpExpr = (hasFpCol && includeBlob) ? "FingerPrintFeature" : "CAST(NULL AS varbinary(max))";
        var fpIdExpr = hasFpIdCol ? "FingerPrintID" : "CAST(NULL AS int)";

        foreach (var chunk in ids.Chunk(400))
        {
            await using var cmd = src.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandTimeout = 15;
            var pList = BuildInt32Params(cmd, "@M", chunk);
            cmd.CommandText = $"""
                SELECT MemberID_int, MemberNumber, Fname_nvc, Lname_nvc, Phone_nvc, Mobile, NationalID,
                       sex, BirthDate, CreateDate_nvc, Insurance_bit, InsuranceStartDate, Description,
                       {activeExpr}, MemberCardNumber, {fpExpr}, {fpIdExpr}
                FROM dbo.tbl_Members
                WHERE MemberID_int IN ({pList})
                ORDER BY MemberID_int
                """;
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                list.Add(new LegacyMemberRow(
                    LegacyId: r.GetInt32(0),
                    MemberNumber: r.IsDBNull(1) ? 0 : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture),
                    FirstName: r.IsDBNull(2) ? "" : r.GetString(2),
                    LastName: r.IsDBNull(3) ? "" : r.GetString(3),
                    Phone: r.IsDBNull(4) ? null : r.GetString(4),
                    Mobile: r.IsDBNull(5) ? null : r.GetString(5),
                    NationalId: r.IsDBNull(6) ? null : r.GetString(6),
                    Sex: r.IsDBNull(7) ? 1 : Convert.ToInt32(r.GetValue(7), CultureInfo.InvariantCulture),
                    BirthDate: ReadNullableDateTime(r, 8),
                    CreatedDate: ReadNullableDateTime(r, 9),
                    HasInsurance: !r.IsDBNull(10) && Convert.ToBoolean(r.GetValue(10), CultureInfo.InvariantCulture),
                    InsuranceStartDate: ReadNullableDateTime(r, 11),
                    Description: r.IsDBNull(12) ? null : r.GetString(12),
                    Active: r.IsDBNull(13) || Convert.ToBoolean(r.GetValue(13), CultureInfo.InvariantCulture),
                    CardNumber: r.IsDBNull(14) ? null : r.GetString(14),
                    FingerPrintFeature: r.IsDBNull(15) ? null : (byte[])r.GetValue(15),
                    FingerPrintId: r.IsDBNull(16) ? null : Convert.ToInt32(r.GetValue(16), CultureInfo.InvariantCulture)));
            }
        }
        return list;
    }

    private static async Task<Dictionary<int, List<(string Label, byte[] Bytes)>>> FetchExtraFingersByIdsAsync(
        SqlConnection src,
        SqlTransaction tran,
        List<int> ids,
        CancellationToken ct)
    {
        var map = new Dictionary<int, List<(string Label, byte[] Bytes)>>();
        foreach (var chunk in ids.Chunk(400))
        {
            await using var cmd = src.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandTimeout = 10;
            var pList = BuildInt32Params(cmd, "@F", chunk);
            cmd.CommandText = $"""
                SELECT MemberID_int, Description, FingerPrint
                FROM dbo.tbl_memberFinger
                WHERE MemberID_int IN ({pList}) AND FingerPrint IS NOT NULL AND DATALENGTH(FingerPrint) > 0
                ORDER BY MemberID_int
                """;
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var mid = r.GetInt32(0);
                var lbl = r.IsDBNull(1) ? string.Empty : PersianDateHelper.NormalizePersianText(r.GetString(1));
                var bytes = (byte[])r.GetValue(2);
                if (!map.TryGetValue(mid, out var items))
                {
                    items = [];
                    map[mid] = items;
                }
                items.Add((lbl, bytes));
            }
        }
        return map;
    }

    private static async Task<List<LegacyFeeRow>> FetchFeesByIdsAsync(
        SqlConnection src,
        SqlTransaction tran,
        List<int> ids,
        CancellationToken ct)
    {
        var list = new List<LegacyFeeRow>(ids.Count);
        foreach (var chunk in ids.Chunk(400))
        {
            await using var cmd = src.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandTimeout = 15;
            var pList = BuildInt32Params(cmd, "@Fee", chunk);
            cmd.CommandText = $"""
                SELECT FeesID_int, MemberID_int, ReceiptDate_nvc, ReceiptDate_en, FeesApplyDate,
                       totalFees, takhfif, Baghimandeh, SessionInMonth, duration, AdditionalDays,
                       PayWithPos, Sport, sportName
                FROM dbo.tbl_Fees
                WHERE FeesID_int IN ({pList})
                ORDER BY FeesID_int
                """;
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                list.Add(new LegacyFeeRow(
                    FeeId: r.GetInt32(0),
                    LegacyMemberId: r.GetInt32(1),
                    ReceiptDateShamsi: r.IsDBNull(2) ? null : r.GetString(2),
                    ReceiptDateEn: r.IsDBNull(3) ? null : Convert.ToDateTime(r.GetValue(3), CultureInfo.InvariantCulture),
                    FeesApplyDate: r.IsDBNull(4) ? null : r.GetString(4),
                    TotalFeesToman: r.IsDBNull(5) ? 0m : Convert.ToDecimal(r.GetValue(5), CultureInfo.InvariantCulture),
                    DiscountToman: r.IsDBNull(6) ? 0m : Convert.ToDecimal(r.GetValue(6), CultureInfo.InvariantCulture),
                    RemainingToman: r.IsDBNull(7) ? 0m : Convert.ToDecimal(r.GetValue(7), CultureInfo.InvariantCulture),
                    SessionInMonth: r.IsDBNull(8) ? 26 : Convert.ToInt32(r.GetValue(8), CultureInfo.InvariantCulture),
                    DurationMonths: r.IsDBNull(9) ? 1.0 : Convert.ToDouble(r.GetValue(9), CultureInfo.InvariantCulture),
                    AdditionalDays: r.IsDBNull(10) ? 0 : Convert.ToInt32(r.GetValue(10), CultureInfo.InvariantCulture),
                    PayWithPos: !r.IsDBNull(11) && Convert.ToBoolean(r.GetValue(11), CultureInfo.InvariantCulture),
                    SportId: r.IsDBNull(12) ? 0 : Convert.ToInt32(r.GetValue(12), CultureInfo.InvariantCulture),
                    SportName: r.IsDBNull(13) ? null : r.GetString(13)));
            }
        }
        return list;
    }

    private static async Task<Dictionary<int, int>> FetchAttendanceCountsForFeesAsync(
        SqlConnection src,
        SqlTransaction tran,
        List<int> feeIds,
        CancellationToken ct)
    {
        var map = new Dictionary<int, int>();
        if (!await TableExistsAsync(src, tran, "tbl_Entrance", ct).ConfigureAwait(false)) return map;

        foreach (var chunk in feeIds.Chunk(400))
        {
            await using var cmd = src.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandTimeout = 10;
            var pList = BuildInt32Params(cmd, "@CF", chunk);
            cmd.CommandText = $"SELECT feesID, COUNT(*) FROM dbo.tbl_Entrance WHERE feesID IN ({pList}) GROUP BY feesID";
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                map[r.GetInt32(0)] = r.GetInt32(1);
            }
        }
        return map;
    }

    private static LegacyEntranceRow ReadEntranceRow(SqlDataReader r)
        => new(
            EnterId: Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture),
            LegacyMemberId: r.IsDBNull(1) ? 0 : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture),
            EnterDateStr: r.IsDBNull(2) ? null : r.GetString(2),
            EnterTimeStr: r.IsDBNull(3) ? null : r.GetString(3),
            ExitTimeStr: r.IsDBNull(4) ? null : r.GetString(4),
            LockerNumber: r.IsDBNull(5) ? null : Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture),
            FeeId: r.IsDBNull(6) ? null : Convert.ToInt32(r.GetValue(6), CultureInfo.InvariantCulture),
            EnterType: r.IsDBNull(7) ? 1 : Convert.ToInt32(r.GetValue(7), CultureInfo.InvariantCulture));

    private static string BuildInt32Params(SqlCommand cmd, string prefix, IReadOnlyList<int> ids)
    {
        var names = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            var n = $"{prefix}{i}";
            names[i] = n;
            cmd.Parameters.Add(n, SqlDbType.Int).Value = ids[i];
        }
        return string.Join(",", names);
    }

    private static string BuildInt64Params(SqlCommand cmd, string prefix, IReadOnlyList<long> ids)
    {
        var names = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            var n = $"{prefix}{i}";
            names[i] = n;
            cmd.Parameters.Add(n, SqlDbType.BigInt).Value = ids[i];
        }
        return string.Join(",", names);
    }

    private static async Task<string?> ResolveActiveColumnAsync(SqlConnection conn, SqlTransaction tran, string tableName, CancellationToken ct)
    {
        if (await ColumnExistsAsync(conn, tran, tableName, "Active", ct).ConfigureAwait(false)) return "Active";
        if (await ColumnExistsAsync(conn, tran, tableName, "active", ct).ConfigureAwait(false)) return "active";
        if (await ColumnExistsAsync(conn, tran, tableName, "IsActive", ct).ConfigureAwait(false)) return "IsActive";
        return null;
    }

    private static async Task<bool> TableExistsAsync(SqlConnection conn, SqlTransaction tran, string tableName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tran;
        cmd.CommandTimeout = 5;
        cmd.CommandText = "SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = @Table) THEN 1 ELSE 0 END";
        cmd.Parameters.AddWithValue("@Table", tableName);
        var val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(val) == 1;
    }

    private static async Task<bool> ColumnExistsAsync(SqlConnection conn, SqlTransaction tran, string tableName, string columnName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tran;
        cmd.CommandTimeout = 5;
        cmd.CommandText = "SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = @Table AND COLUMN_NAME = @Col) THEN 1 ELSE 0 END";
        cmd.Parameters.AddWithValue("@Table", tableName);
        cmd.Parameters.AddWithValue("@Col", columnName);
        var val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(val) == 1;
    }

    private void StoreTickResult(BornaSyncTickResultDto res, bool isError, string state)
    {
        lock (_stateGate)
        {
            _totalTicks++;
            _lastTickUtc = res.CheckedAtUtc;
            _lastElapsedMs = res.ElapsedMs;
            _lastTick = res;
            _lastMessage = res.Message;

            if (res.Ok)
            {
                _totalSuccessfulTicks++;
                _consecutiveFailures = 0;
                _lastSuccessUtc = res.CheckedAtUtc;
                if (res.TotalChanges > 0)
                {
                    _totalChangesSynced += res.TotalChanges;
                    _lastChangeUtc = res.CheckedAtUtc;
                    RecordEventNoLock("sync", res.Message, res.TotalChanges, res.ElapsedMs);
                }
            }
            else if (isError)
            {
                _consecutiveFailures++;
                RecordEventNoLock("error", res.Message, 0, res.ElapsedMs);
            }
            else
            {
                RecordEventNoLock("guard", res.Message, 0, res.ElapsedMs);
            }

            // Preserve "stopped" label if loop was stopped while tick was running.
            _lastState = (_loopCts is null && state == "idle") ? "stopped" : state;
        }
    }

    private void RecordEventNoLock(string kind, string summary, int changesCount, long elapsedMs)
    {
        _recentEvents.Enqueue(new BornaSyncRecentEventDto(DateTime.UtcNow, kind, summary, changesCount, elapsedMs));
        while (_recentEvents.Count > MaxRecentEvents)
        {
            _recentEvents.Dequeue();
        }
    }

    private void ResetTrackersNoLock(string newLabel)
    {
        _trackedSourceLabel = newLabel;
        _lastSeenPlanHash = 0;
        _memberSignatures.Clear();
        _extraFingerSignatures.Clear();
        _feeSignatures.Clear();
        _lockerSignatures.Clear();
        _bornaManagedLockerNumbers.Clear();
        _lastEntranceIdWatermark = 0;
        _initialSyncCompleted = false;
    }

    private static string BuildChangesSummary(
        int plans, int memIn, int memUp, int fps,
        int feeIn, int feeUp, int pays,
        int attIn, int attUp, int lkMeta, int lkActive)
    {
        var parts = new List<string>();
        if (plans > 0) parts.Add($"{plans} پلن");
        if (memIn > 0) parts.Add($"{memIn} عضو جدید");
        if (memUp > 0) parts.Add($"{memUp} عضو به‌روز");
        if (fps > 0) parts.Add($"{fps} اثرانگشت");
        if (feeIn > 0) parts.Add($"{feeIn} اشتراک جدید");
        if (feeUp > 0) parts.Add($"{feeUp} اشتراک به‌روز");
        if (pays > 0) parts.Add($"{pays} پرداخت");
        if (attIn > 0) parts.Add($"{attIn} تردد جدید");
        if (attUp > 0) parts.Add($"{attUp} خروج به‌روز");
        if (lkMeta > 0 || lkActive > 0) parts.Add($"{lkActive} تغییر کمد");
        return string.Join(" • ", parts);
    }

    private static DateTime ParseLegacyDate(string? applyShamsi, string? receiptShamsi, DateTime? receiptEn)
    {
        if (PersianDateHelper.TryParsePersianDate(applyShamsi, out var d1)) return d1;
        if (PersianDateHelper.TryParsePersianDate(receiptShamsi, out var d2)) return d2;
        if (receiptEn.HasValue && receiptEn.Value.Year >= 1990) return receiptEn.Value.Date;
        return PersianDateHelper.TehranToday;
    }

    private static DateTime ToUtcFromTehran(DateTime tehranLocal)
        => DateTime.SpecifyKind(tehranLocal, DateTimeKind.Unspecified).AddHours(-3.5);

    private static DateTime CombineTehranDateAndTimeToUtc(DateTime tehranDate, string? timeStr)
    {
        if (!string.IsNullOrWhiteSpace(timeStr))
        {
            var norm = PersianDateHelper.NormalizeDigits(timeStr.Trim());
            if (TimeSpan.TryParse(norm, CultureInfo.InvariantCulture, out var ts))
            {
                return DateTime.SpecifyKind(tehranDate.Date.Add(ts), DateTimeKind.Unspecified).AddHours(-3.5);
            }
        }
        return ToUtcFromTehran(tehranDate.Date);
    }

    private static string? CleanDigits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var norm = PersianDateHelper.NormalizeDigits(raw.Trim());
        return string.IsNullOrWhiteSpace(norm) ? null : norm;
    }

    private static string Truncate(string value, int maxLen)
        => string.IsNullOrEmpty(value) || value.Length <= maxLen ? value : value[..maxLen];

    private static string? TruncateNullable(string? value, int maxLen)
        => string.IsNullOrEmpty(value) ? value : (value.Length <= maxLen ? value : value[..maxLen]);

    private static DateTime? ReadNullableDateTime(SqlDataReader r, int ordinal)
    {
        if (r.IsDBNull(ordinal)) return null;
        var val = r.GetValue(ordinal);
        if (val is DateTime dt) return dt;
        var text = val?.ToString();
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return parsed;
        if (PersianDateHelper.TryParsePersianDate(text, out var shamsi)) return shamsi;
        return null;
    }

    private static string SanitizeExceptionMessage(Exception ex)
    {
        if (ex is SqlException sqlEx)
        {
            return sqlEx.Number switch
            {
                18456 => "احراز هویت SQL ناموفق بود (کد ۱۸۴۵۶).",
                4060 => "دیتابیس مقصد در دسترس نیست (کد ۴۰۶۰).",
                -2 or 258 => "تایم‌اوت اتصال به SQL Server.",
                53 or 10061 => "سرور SQL برنا در دسترس نیست.",
                _ => $"خطای SQL Server (کد {sqlEx.Number})."
            };
        }

        if (ex is TimeoutException) return "زمان انتظار پاسخ به پایان رسید.";
        if (ex is OperationCanceledException) return "عملیات لغو شد.";
        return $"خطای داخلی ({ex.GetType().Name}).";
    }

    public void Dispose()
    {
        Task? loopTask;
        lock (_stateGate)
        {
            if (_disposed) return;
            _disposed = true;
            loopTask = _loopTask;
        }

        Stop();
        if (loopTask is not null)
        {
            try { loopTask.Wait(TimeSpan.FromSeconds(3)); } catch { }
        }

        // Only dispose _tickLock if no tick is currently holding it (W2).
        if (_tickLock.Wait(TimeSpan.FromSeconds(2)))
        {
            _tickLock.Release();
            _tickLock.Dispose();
        }
    }

    private readonly record struct MemberSignature(bool Active, int FingerPrintId, int FingerPrintByteLen, int Checksum);
    private readonly record struct ExtraFingerSignature(int Count, int AggChecksum);
    private readonly record struct FeeSignature(int Checksum);
    private readonly record struct LockerSignature(bool IsActive, int ReservedFor, int OccupiedMemberId, DateTime AllocateDate, string AllocateTime, string ReleaseTime);

    private sealed record LegacyMemberRow(
        int LegacyId, int MemberNumber, string FirstName, string LastName,
        string? Phone, string? Mobile, string? NationalId, int Sex,
        DateTime? BirthDate, DateTime? CreatedDate, bool HasInsurance,
        DateTime? InsuranceStartDate, string? Description, bool Active,
        string? CardNumber, byte[]? FingerPrintFeature, int? FingerPrintId);

    private sealed record LegacyFeeRow(
        int FeeId, int LegacyMemberId, string? ReceiptDateShamsi, DateTime? ReceiptDateEn,
        string? FeesApplyDate, decimal TotalFeesToman, decimal DiscountToman, decimal RemainingToman,
        int SessionInMonth, double DurationMonths, int AdditionalDays, bool PayWithPos,
        int SportId, string? SportName);

    private sealed record LegacyEntranceRow(
        long EnterId, int LegacyMemberId, string? EnterDateStr, string? EnterTimeStr,
        string? ExitTimeStr, int? LockerNumber, int? FeeId, int EnterType);

    private sealed record LegacyLockerRow(
        int LockerNumber, bool IsActive, int? ReservedForLegacyMemberId,
        int? OccupiedLegacyMemberId, DateTime? AllocateDate, string? AllocateTime, string? ReleaseTime);
}
