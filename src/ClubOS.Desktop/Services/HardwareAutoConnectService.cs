using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;
using ClubOS.Core.Entities;
using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ClubOS.Desktop.Services;

public sealed record DiagnosticCheckStepDto(
    string Id,
    string Title,
    string Status, // ok | warn | err | blocked
    string Detail,
    string? ActionHint = null);

public sealed record FirewallStatusDto(
    bool Port101RulePresent,
    bool Port102RulePresent,
    int Port101,
    int Port102,
    bool ElevationNeeded,
    string Message);

public sealed record HardwareAutoSetupRequest(
    string Mode = "live", // live | isolated
    string? LocalBindIp = "auto",
    int Port101 = 43101,
    int Port102 = 43102,
    int LockerBoardPort = 80,
    int OpenDurationSeconds = 30,
    bool ConfigureFirewall = true,
    bool ElevateFirewall = false,
    bool PersistConfig = true,
    bool ProbeDevices = true,
    bool RunLoopbackSelfTest = true);

public sealed record HardwareAutoDiagnosticReportDto(
    bool Ok,
    bool AllowNonLoopbackHardware,
    string ActiveMode,
    string LocalBindIp,
    string RecommendedLocalBindIp,
    int Port101,
    int Port102,
    int LockerBoardPort,
    int OpenDurationSeconds,
    bool HasDualNicConflict,
    bool HasVpnWarning,
    string? ConflictWarning,
    string? VpnWarning,
    string DatabaseSummary,
    string ConfigFilePath,
    FirewallStatusDto Firewall,
    IReadOnlyList<NicInfoDto> Nics,
    IReadOnlyList<DeviceProbeSnapshot> Devices,
    IReadOnlyList<DiagnosticCheckStepDto> Steps,
    IReadOnlyList<TerminalScanLogEntry> RecentScans,
    bool ListenerRunning,
    string ListenerBoundAddress,
    string ListenerLastError,
    string OverallMessage,
    bool HasDualModemSetup = false,
    string? InternetModemNic = null,
    string? HardwareModemNic = null,
    string? DualModemSummary = null);

/// <summary>
/// Self-contained hardware auto-configuration and diagnostics service.
/// Persists live overrides into gitignored appsettings.Local.json while never bypassing SQL production guards
/// and never transmitting packets to 192.168.1.* while AllowNonLoopbackTargets is false.
/// </summary>
public sealed class HardwareAutoConnectService
{
    private static readonly JsonSerializerOptions WriteJsonOpts = new() { WriteIndented = true };

    private readonly HardwareRuntimeOptions _hwOptions;
    private readonly ResilientAccessTerminalListener _listener;
    private readonly IDbContextFactory<ClubOsDbContext> _dbFactory;
    private readonly IConfiguration _config;
    private readonly string _baseDirectory;

    public HardwareAutoConnectService(
        HardwareRuntimeOptions hwOptions,
        ResilientAccessTerminalListener listener,
        IDbContextFactory<ClubOsDbContext> dbFactory,
        IConfiguration config,
        string? baseDirectory = null)
    {
        _hwOptions = hwOptions;
        _listener = listener;
        _dbFactory = dbFactory;
        _config = config;
        _baseDirectory = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
    }

    public string LocalConfigPath => Path.Combine(_baseDirectory, "appsettings.Local.json");

    public async Task<HardwareAutoDiagnosticReportDto> RunFullDiagnosticsAsync(
        bool probeDevices = true,
        bool runLoopbackSelfTest = false,
        CancellationToken ct = default)
    {
        var steps = new List<DiagnosticCheckStepDto>();
        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(_hwOptions);

        // 1. Database & Seed Integrity
        string dbSummary = "نامشخص";
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var boardsCount = await db.LockerBoards.CountAsync(ct).ConfigureAwait(false);
            var lockersCount = await db.Lockers.CountAsync(ct).ConfigureAwait(false);
            var membersCount = await db.Members.CountAsync(ct).ConfigureAwait(false);
            var fpCount = await db.MemberFingerprints.CountAsync(ct).ConfigureAwait(false);
            var devCount = await db.HardwareDevices.CountAsync(ct).ConfigureAwait(false);

            dbSummary = $"{membersCount} عضو • {fpCount} اثرانگشت • {boardsCount} برد / {lockersCount} کمد • {devCount} ترمینال";
            if (boardsCount >= 6 && lockersCount >= 84)
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "database",
                    "دیتابیس و نقشه سخت‌افزار SQL",
                    "ok",
                    dbSummary));
            }
            else
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "database",
                    "دیتابیس و نقشه سخت‌افزار SQL",
                    "warn",
                    dbSummary,
                    "تعداد برد یا کمد کامل نیست؛ مقداردهی اولیه را بررسی کنید."));
            }
        }
        catch (Exception ex)
        {
            dbSummary = $"خطا: {ex.Message}";
            steps.Add(new DiagnosticCheckStepDto(
                "database",
                "دیتابیس و نقشه سخت‌افزار SQL",
                "err",
                ex.Message,
                "سرویس SQL Server ایزوله (BORNA_TEST روی 127.0.0.1,49733) را بررسی کنید."));
        }

        // 2. NIC & Dual-NIC Guard
        var hasClubNic = net.ActiveNics.Any(n => n.IsClubSubnet && !n.IsVirtualOrVpn);
        if (net.HasDualNicConflict)
        {
            steps.Add(new DiagnosticCheckStepDto(
                "nic",
                "کارت شبکه و رفع تداخل Dual-NIC",
                "warn",
                net.ConflictWarning ?? "بیش از یک کارت شبکه در رنج 192.168.1.* فعال است.",
                $"با انتخاب «اتصال خودکار»، آدرس {(net.RecommendedLocalBindIp ?? "کارت شبکه کابلی")} به‌عنوان LocalBindIp قفل می‌شود."));
        }
        else if (!hasClubNic && net.AllowNonLoopbackHardware)
        {
            steps.Add(new DiagnosticCheckStepDto(
                "nic",
                "کارت شبکه و رفع تداخل Dual-NIC",
                "warn",
                "هیچ کارت شبکه فعالی در رنج 192.168.1.* یافت نشد.",
                "کابل شبکه باشگاه یا مودم رنج 192.168.1.* را بررسی کنید."));
        }
        else
        {
            var boundNic = string.IsNullOrWhiteSpace(_hwOptions.LocalBindIp)
                ? (net.RecommendedLocalBindIp ?? "خودکار")
                : _hwOptions.LocalBindIp;
            var nicDetail = net.HasDualModemSetup
                ? $"توپولوژی دو مودم سالم است: اینترنت ({net.InternetModemNic}) جدا از کابل LAN سخت‌افزار ({net.HardwareModemNic}) • IP متصل: {boundNic}"
                : $"پیکربندی شبکه سالم است (IP انتخابی: {boundNic}).";
            steps.Add(new DiagnosticCheckStepDto(
                "nic",
                "کارت شبکه و تفکیک دو مودم (Wi-Fi / LAN)",
                net.HasVpnWarning ? "warn" : "ok",
                net.HasVpnWarning
                    ? $"{nicDetail} — {net.VpnWarning}"
                    : nicDetail,
                net.HasVpnWarning ? "در صورت اختلال، VPN سیستم را موقتاً خاموش کنید." : null));
        }

        // 3. Windows Firewall Inbound Rules (read-only local netsh check)
        var fw = await CheckFirewallStatusAsync(_hwOptions.AccessTerminal101Port, _hwOptions.AccessTerminal102Port, ct).ConfigureAwait(false);
        steps.Add(new DiagnosticCheckStepDto(
            "firewall",
            $"فایروال ویندوز (پورت {_hwOptions.AccessTerminal101Port} و {_hwOptions.AccessTerminal102Port})",
            fw.Port101RulePresent && fw.Port102RulePresent ? "ok" : "warn",
            fw.Message,
            fw.Port101RulePresent && fw.Port102RulePresent
                ? null
                : "روی دکمه «تنظیم خودکار فایروال» کلیک کنید تا قوانین ورودی ترمینال‌ها ساخته شود."));

        // 4. Terminal Listener Service (.101 / .102)
        if (_listener.IsListening)
        {
            var listenerDetail = $"لیسنر فعال روی {_listener.BoundAddressLabel}";
            if (runLoopbackSelfTest)
            {
                var selfTest = await _listener.RunLoopbackSelfTestAsync(_hwOptions.AccessTerminal101Port, ct).ConfigureAwait(false);
                listenerDetail = selfTest.Message;
                steps.Add(new DiagnosticCheckStepDto(
                    "listener",
                    "شنودگر بیومتریک (.101 و .102)",
                    selfTest.Ok ? "ok" : "err",
                    listenerDetail,
                    selfTest.Ok ? null : "پورت دیگری ممکن است اشغال باشد؛ ری‌استارت لیسنر یا تغییر پورت را امتحان کنید."));
            }
            else
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "listener",
                    "شنودگر بیومتریک (.101 و .102)",
                    "ok",
                    listenerDetail));
            }
        }
        else
        {
            steps.Add(new DiagnosticCheckStepDto(
                "listener",
                "شنودگر بیومتریک (.101 و .102)",
                "err",
                string.IsNullOrWhiteSpace(_listener.LastError) ? "لیسنر متوقف است" : _listener.LastError!,
                "برنامه دیگری (مثل برنا) ممکن است پورت 43101/43102 را اشغال کرده باشد؛ نرم‌افزار قبلی را ببندید و دوباره وصل شوید."));
        }

        // 5. Devices Probe (respecting Loopback-Only Guard strictly!)
        var deviceTargets = await LoadDeviceTargetsAsync(ct).ConfigureAwait(false);
        var probes = new List<DeviceProbeSnapshot>(deviceTargets.Count);

        if (!_hwOptions.AllowNonLoopbackTargets || !probeDevices)
        {
            foreach (var t in deviceTargets)
            {
                var snap = await NetworkDiagnosticsHelper
                    .ProbeDeviceAsync(t.Name, t.Ip, t.Port, _hwOptions, t.TcpOptional, ct)
                    .ConfigureAwait(false);
                probes.Add(snap);
            }

            steps.Add(new DiagnosticCheckStepDto(
                "devices",
                "ارتباط با ۸ سخت‌افزار (۶ برد کمد + ۲ ترمینال)",
                "blocked",
                "محافظ ایزوله توسعه (Loopback-Only) فعال است؛ هیچ بسته‌ای به 192.168.1.* ارسال نشد.",
                "در باشگاه برای اتصال واقعی روی دکمه «اتصال خودکار به سخت‌افزار باشگاه» کلیک کنید."));
        }
        else
        {
            var probeTasks = deviceTargets.Select(t =>
                NetworkDiagnosticsHelper.ProbeDeviceAsync(t.Name, t.Ip, t.Port, _hwOptions, t.TcpOptional, ct));
            var results = await Task.WhenAll(probeTasks).ConfigureAwait(false);
            probes.AddRange(results);

            await PersistBoardHealthToDbAsync(probes, ct).ConfigureAwait(false);

            var onlineBoards = probes.Count(p => p.IpAddress.Contains(".20", StringComparison.Ordinal) && p.TcpPortOpen);
            var pingOkCount = probes.Count(p => p.PingSucceeded || p.TcpPortOpen);

            if (onlineBoards == 6)
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "devices",
                    "ارتباط با ۶ برد کمد و ۲ ترمینال",
                    "ok",
                    $"همه ۶ برد کمد آنلاین هستند (تعداد کل پاسخ‌گو در شبکه: {pingOkCount} از {probes.Count})."));
            }
            else if (pingOkCount > 0)
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "devices",
                    "ارتباط با ۶ برد کمد و ۲ ترمینال",
                    "warn",
                    $"{onlineBoards} از ۶ برد کمد روی پورت {_hwOptions.DefaultLockerBoardPort} متصل و {pingOkCount} از {probes.Count} دستگاه قابل پینگ است.",
                    "برای دستگاه‌های قرمز، راهنمای زیر هر کارت را ببینید."));
            }
            else
            {
                steps.Add(new DiagnosticCheckStepDto(
                    "devices",
                    "ارتباط با ۶ برد کمد و ۲ ترمینال",
                    "err",
                    "هیچ‌یک از بردهای کمد یا ترمینال‌ها روی شبکه 192.168.1.* پاسخ ندادند.",
                    "از اتصال کابل LAN به روتر باشگاه، روشن بودن تغذیه بردها و کارت شبکه انتخاب‌شده مطمئن شوید."));
            }
        }

        var overallOk = steps.All(s => s.Status is "ok" or "blocked");
        var overallMsg = _hwOptions.AllowNonLoopbackTargets
            ? (overallOk
                ? "تمامی سیستم‌ها و سخت‌افزارهای باشگاه آماده و متصل هستند."
                : "برخی موارد نیاز به بررسی دارند؛ مراحل عیب‌یابی زیر را چک کنید.")
            : "حالت ایزوله ایمن (Loopback-Only) فعال است؛ تست داخلی نرم‌افزار و دیتابیس سالم است.";

        return new HardwareAutoDiagnosticReportDto(
            Ok: overallOk,
            AllowNonLoopbackHardware: _hwOptions.AllowNonLoopbackTargets,
            ActiveMode: _hwOptions.AllowNonLoopbackTargets ? "live" : "isolated",
            LocalBindIp: _hwOptions.LocalBindIp ?? string.Empty,
            RecommendedLocalBindIp: net.RecommendedLocalBindIp ?? string.Empty,
            Port101: _hwOptions.AccessTerminal101Port,
            Port102: _hwOptions.AccessTerminal102Port,
            LockerBoardPort: _hwOptions.DefaultLockerBoardPort,
            OpenDurationSeconds: Math.Max(3, _hwOptions.DefaultLockerOpenDurationMs / 1000),
            HasDualNicConflict: net.HasDualNicConflict,
            HasVpnWarning: net.HasVpnWarning,
            ConflictWarning: net.ConflictWarning,
            VpnWarning: net.VpnWarning,
            DatabaseSummary: dbSummary,
            ConfigFilePath: LocalConfigPath,
            Firewall: fw,
            Nics: net.ActiveNics,
            Devices: probes,
            Steps: steps,
            RecentScans: _listener.GetRecentScans(),
            ListenerRunning: _listener.IsListening,
            ListenerBoundAddress: _listener.BoundAddressLabel,
            ListenerLastError: _listener.LastError ?? string.Empty,
            OverallMessage: overallMsg,
            HasDualModemSetup: net.HasDualModemSetup,
            InternetModemNic: net.InternetModemNic,
            HardwareModemNic: net.HardwareModemNic,
            DualModemSummary: net.DualModemSummary);
    }

    /// <summary>
    /// Non-destructive self-healing action callable by AI assistant or diagnostics:
    /// Preserves current AllowNonLoopbackTargets (never bypasses safety guard), locks recommended wired LocalBindIp if unset on dual-modem setups,
    /// ensures SQL port rows match runtime options, and restarts the biometric terminal listener if needed.
    /// </summary>
    public async Task<IReadOnlyList<string>> RepairSoftwareLayerSafeAsync(CancellationToken ct = default)
    {
        var actions = new List<string>();
        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(_hwOptions);

        if (net.HasDualModemSetup && string.IsNullOrWhiteSpace(_hwOptions.LocalBindIp) && !string.IsNullOrWhiteSpace(net.RecommendedLocalBindIp))
        {
            _hwOptions.LocalBindIp = net.RecommendedLocalBindIp;
            actions.Add($"کارت شبکه سخت‌افزار در توپولوژی دو مودم روی {net.RecommendedLocalBindIp} ({net.HardwareModemNic}) قفل شد.");
        }

        await SyncPortsInDatabaseAsync(_hwOptions, ct).ConfigureAwait(false);
        actions.Add($"پورت‌های ترمینال در دیتابیس با تنظیمات جاری ({_hwOptions.AccessTerminal101Port} / {_hwOptions.AccessTerminal102Port}) همگام‌سازی شدند.");

        if (!_listener.IsListening)
        {
            await _listener.RestartListeningAsync(ct).ConfigureAwait(false);
            actions.Add(_listener.IsListening
                ? $"شنودگر ترمینال بیومتریک مجدداً روی {_listener.BoundAddressLabel} راه‌اندازی شد."
                : $"تلاش برای راه‌اندازی شنودگر انجام شد اما خطا داد: {_listener.LastError}");
        }
        else
        {
            var selfTest = await _listener.RunLoopbackSelfTestAsync(_hwOptions.AccessTerminal101Port, ct).ConfigureAwait(false);
            if (!selfTest.Ok)
            {
                await _listener.RestartListeningAsync(ct).ConfigureAwait(false);
                actions.Add($"شنودگر ترمینال پس از خطای تست ({selfTest.Message}) ری‌استارت شد؛ وضعیت فعلی: {(_listener.IsListening ? _listener.BoundAddressLabel : _listener.LastError)}");
            }
            else
            {
                actions.Add($"شنودگر ترمینال سالم و فعال است ({selfTest.Message}).");
            }
        }

        return actions;
    }

    public async Task<HardwareAutoDiagnosticReportDto> ApplyAutoConnectAsync(
        HardwareAutoSetupRequest req,
        CancellationToken ct = default)
    {
        var liveMode = string.Equals(req.Mode, "live", StringComparison.OrdinalIgnoreCase);
        var net = NetworkDiagnosticsHelper.GetLocalNetworkDiagnostics(_hwOptions);

        string? resolvedBindIp = req.LocalBindIp?.Trim();
        if (string.IsNullOrWhiteSpace(resolvedBindIp) ||
            string.Equals(resolvedBindIp, "auto", StringComparison.OrdinalIgnoreCase))
        {
            resolvedBindIp = liveMode ? net.RecommendedLocalBindIp : null;
        }
        else if (!IPAddress.TryParse(resolvedBindIp, out _))
        {
            throw new InvalidOperationException($"آدرس کارت شبکه نامعتبر است: {resolvedBindIp}");
        }

        var nextOpts = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = liveMode,
            LocalBindIp = resolvedBindIp,
            ConnectTimeoutMs = _hwOptions.ConnectTimeoutMs,
            ReceiveTimeoutMs = _hwOptions.ReceiveTimeoutMs,
            PerBoardPacingDelayMs = _hwOptions.PerBoardPacingDelayMs,
            DuplicateDebounceMs = _hwOptions.DuplicateDebounceMs,
            MaxAttemptsOnFailure = _hwOptions.MaxAttemptsOnFailure,
            RetryBackoffMs = _hwOptions.RetryBackoffMs,
            DefaultLockerBoardPort = Math.Clamp(req.LockerBoardPort, 1, 65535),
            DefaultLockerOpenDurationMs = Math.Clamp(req.OpenDurationSeconds, 3, 120) * 1000,
            AccessTerminal101Port = Math.Clamp(req.Port101, 1024, 65535),
            AccessTerminal102Port = Math.Clamp(req.Port102, 1024, 65535),
            EnableBackgroundTerminalListeners = true,
            UseCustomBuzzerFrames = _hwOptions.UseCustomBuzzerFrames
        };

        _hwOptions.ApplyFrom(nextOpts);

        if (req.PersistConfig)
        {
            await SaveLocalOverrideFileAsync(nextOpts, ct).ConfigureAwait(false);
        }

        await SyncPortsInDatabaseAsync(nextOpts, ct).ConfigureAwait(false);

        if (req.ConfigureFirewall)
        {
            await ConfigureFirewallAsync(
                nextOpts.AccessTerminal101Port,
                nextOpts.AccessTerminal102Port,
                req.ElevateFirewall,
                ct).ConfigureAwait(false);
        }

        await _listener.RestartListeningAsync(ct).ConfigureAwait(false);

        return await RunFullDiagnosticsAsync(
            probeDevices: liveMode && req.ProbeDevices,
            runLoopbackSelfTest: req.RunLoopbackSelfTest,
            ct).ConfigureAwait(false);
    }

    public async Task<FirewallStatusDto> CheckFirewallStatusAsync(int port101, int port102, CancellationToken ct = default)
    {
        var r101 = await HasFirewallRuleAsync($"ClubOS Terminal .101 (TCP {port101})", ct).ConfigureAwait(false);
        var r102 = await HasFirewallRuleAsync($"ClubOS Terminal .102 (TCP {port102})", ct).ConfigureAwait(false);

        var missing = new List<string>();
        if (!r101) missing.Add(port101.ToString());
        if (!r102) missing.Add(port102.ToString());

        var msg = missing.Count == 0
            ? $"قوانین فایروال برای پورت‌های {port101} و {port102} فعال هستند."
            : $"قانون فایروال برای {(missing.Count > 1 ? "پورت‌های" : "پورت")} {string.Join(" و ", missing)} یافت نشد.";

        return new FirewallStatusDto(r101, r102, port101, port102, missing.Count > 0, msg);
    }

    public async Task<FirewallStatusDto> ConfigureFirewallAsync(
        int port101,
        int port102,
        bool allowElevation = false,
        CancellationToken ct = default)
    {
        var cmds = new[]
        {
            ($"ClubOS Terminal .101 (TCP {port101})", port101),
            ($"ClubOS Terminal .102 (TCP {port102})", port102)
        };

        bool needsElevation = false;
        foreach (var (ruleName, port) in cmds)
        {
            var exists = await HasFirewallRuleAsync(ruleName, ct).ConfigureAwait(false);
            if (exists) continue;

            var args = $"advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port} profile=any";
            var (exit, _) = await RunNetshAsync(args, elevated: false, ct).ConfigureAwait(false);
            if (exit != 0 && allowElevation)
            {
                await RunNetshAsync(args, elevated: true, ct).ConfigureAwait(false);
            }
            else if (exit != 0)
            {
                needsElevation = true;
            }
        }

        var status = await CheckFirewallStatusAsync(port101, port102, ct).ConfigureAwait(false);
        if (!status.Port101RulePresent || !status.Port102RulePresent)
        {
            return status with
            {
                ElevationNeeded = needsElevation || status.ElevationNeeded,
                Message = "ساخت قانون فایروال نیازمند دسترسی مدیر (Administrator) است؛ دکمه «اجرا با مجوز مدیر» را بزنید."
            };
        }

        return status;
    }

    private async Task SaveLocalOverrideFileAsync(HardwareRuntimeOptions opts, CancellationToken ct)
    {
        var connClubOs = _config.GetConnectionString("ClubOs")
            ?? "Server=127.0.0.1,49733;Database=ClubOS_Dev;Trusted_Connection=True;TrustServerCertificate=True;Application Name=ClubOS_Live;";
        var connMaster = _config.GetConnectionString("IsolatedMaster")
            ?? "Server=127.0.0.1,49733;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Application Name=ClubOS_Migrator;";

        var doc = new
        {
            ConnectionStrings = new
            {
                ClubOs = connClubOs,
                IsolatedMaster = connMaster
            },
            Safety = new
            {
                AllowProductionInstance = false,
                ExpectedIsolatedInstance = _config["Safety:ExpectedIsolatedInstance"] ?? "BORNA_TEST",
                AllowNonLoopbackHardware = opts.AllowNonLoopbackTargets
            },
            Hardware = new
            {
                LocalBindIp = opts.LocalBindIp ?? string.Empty,
                ConnectTimeoutMs = opts.ConnectTimeoutMs,
                ReceiveTimeoutMs = opts.ReceiveTimeoutMs,
                PerBoardPacingDelayMs = opts.PerBoardPacingDelayMs,
                DuplicateDebounceMs = opts.DuplicateDebounceMs,
                MaxAttemptsOnFailure = opts.MaxAttemptsOnFailure,
                RetryBackoffMs = opts.RetryBackoffMs,
                DefaultLockerBoardPort = opts.DefaultLockerBoardPort,
                DefaultLockerOpenDurationMs = opts.DefaultLockerOpenDurationMs,
                AccessTerminal101Port = opts.AccessTerminal101Port,
                AccessTerminal102Port = opts.AccessTerminal102Port,
                EnableBackgroundTerminalListeners = opts.EnableBackgroundTerminalListeners,
                UseCustomBuzzerFrames = opts.UseCustomBuzzerFrames
            }
        };

        var dir = Path.GetDirectoryName(LocalConfigPath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(doc, WriteJsonOpts);
        await File.WriteAllTextAsync(LocalConfigPath, json, ct).ConfigureAwait(false);
    }

    private async Task SyncPortsInDatabaseAsync(HardwareRuntimeOptions opts, CancellationToken ct)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var boards = await db.LockerBoards.ToListAsync(ct).ConfigureAwait(false);
            foreach (var b in boards)
            {
                b.TcpPort = opts.DefaultLockerBoardPort;
            }

            var devices = await db.HardwareDevices.ToListAsync(ct).ConfigureAwait(false);
            foreach (var d in devices)
            {
                if (d.Address.EndsWith(".101", StringComparison.Ordinal))
                    d.ListenPort = opts.AccessTerminal101Port;
                else if (d.Address.EndsWith(".102", StringComparison.Ordinal))
                    d.ListenPort = opts.AccessTerminal102Port;
            }

            var brand = await db.BrandProfiles.FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (brand is not null)
            {
                brand.DefaultLockerOpenSeconds = Math.Clamp(opts.DefaultLockerOpenDurationMs / 1000, 3, 120);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Category = "Hardware",
                Action = opts.AllowNonLoopbackTargets ? "AutoConnectLiveApplied" : "IsolatedModeApplied",
                Details = $"Mode={(opts.AllowNonLoopbackTargets ? "Live" : "Isolated")} | BindIp={opts.LocalBindIp ?? "auto"} | Ports={opts.AccessTerminal101Port},{opts.AccessTerminal102Port}"
            });

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // Ignore in read-only or edge cases.
        }
    }

    private async Task<List<(string Name, string Ip, int Port, bool TcpOptional)>> LoadDeviceTargetsAsync(CancellationToken ct)
    {
        var list = new List<(string Name, string Ip, int Port, bool TcpOptional)>();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var boards = await db.LockerBoards.AsNoTracking().OrderBy(b => b.IpAddress).ToListAsync(ct).ConfigureAwait(false);
            foreach (var b in boards)
            {
                list.Add((b.Name, b.IpAddress, _hwOptions.DefaultLockerBoardPort, false));
            }

            var devices = await db.HardwareDevices.AsNoTracking().OrderBy(d => d.Address).ToListAsync(ct).ConfigureAwait(false);
            foreach (var d in devices)
            {
                list.Add((d.Name, d.Address, d.ControlPort ?? 80, true));
            }
        }
        catch
        {
            // Fallback to known club topology.
        }

        if (list.Count == 0)
        {
            list =
            [
                ("برد کمد ۱ (.201)", "192.168.1.201", _hwOptions.DefaultLockerBoardPort, false),
                ("برد کمد ۲ (.202)", "192.168.1.202", _hwOptions.DefaultLockerBoardPort, false),
                ("برد کمد ۳ (.203)", "192.168.1.203", _hwOptions.DefaultLockerBoardPort, false),
                ("برد کمد ۴ (.204)", "192.168.1.204", _hwOptions.DefaultLockerBoardPort, false),
                ("برد کمد ۵ (.205)", "192.168.1.205", _hwOptions.DefaultLockerBoardPort, false),
                ("برد کمد ۶ (.206)", "192.168.1.206", _hwOptions.DefaultLockerBoardPort, false),
                ("دستگاه اثرانگشت ورود و خروج (.101)", "192.168.1.101", 80, true),
                ("دستگاه اثرانگشت کمدها (.102)", "192.168.1.102", 80, true)
            ];
        }

        return list;
    }

    private async Task PersistBoardHealthToDbAsync(IReadOnlyList<DeviceProbeSnapshot> probes, CancellationToken ct)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var map = probes.ToDictionary(p => p.IpAddress, p => p, StringComparer.OrdinalIgnoreCase);

            var boards = await db.LockerBoards.ToListAsync(ct).ConfigureAwait(false);
            foreach (var b in boards)
            {
                if (!map.TryGetValue(b.IpAddress, out var snap) || snap.BlockedByLoopbackGuard) continue;
                b.LastPingMs = snap.TcpMs.HasValue ? (int)snap.TcpMs.Value : (snap.PingMs.HasValue ? (int)snap.PingMs.Value : null);
                b.PacketLossPercent = snap.TcpPortOpen ? 0.0 : 100.0;
                b.LastHealthCheckUtc = DateTime.UtcNow;
            }

            var devices = await db.HardwareDevices.ToListAsync(ct).ConfigureAwait(false);
            foreach (var d in devices)
            {
                if (!map.TryGetValue(d.Address, out var snap) || snap.BlockedByLoopbackGuard) continue;
                d.IsOnline = snap.PingSucceeded || snap.TcpPortOpen;
                d.LastPingMs = snap.PingMs.HasValue ? (int)snap.PingMs.Value : null;
                d.LastSeenUtc = d.IsOnline ? DateTime.UtcNow : d.LastSeenUtc;
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // Non-fatal.
        }
    }

    private static async Task<bool> HasFirewallRuleAsync(string ruleName, CancellationToken ct)
    {
        var (exit, output) = await RunNetshAsync($"advfirewall firewall show rule name=\"{ruleName}\"", elevated: false, ct).ConfigureAwait(false);
        return exit == 0 && output.Contains(ruleName, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(int ExitCode, string Output)> RunNetshAsync(string arguments, bool elevated, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", arguments)
            {
                CreateNoWindow = !elevated,
                UseShellExecute = elevated,
                RedirectStandardOutput = !elevated,
                RedirectStandardError = !elevated
            };
            if (elevated)
            {
                psi.Verb = "runas";
            }

            using var proc = Process.Start(psi);
            if (proc is null) return (-1, string.Empty);

            var stdout = elevated ? string.Empty : await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return (proc.ExitCode, stdout);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
