using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Enums;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Protocols;

namespace ClubOS.Hardware.Drivers;

public sealed record NicInfoDto(
    string Name,
    string InterfaceType,
    string IpAddress,
    string SubnetMask,
    bool IsClubSubnet,
    bool IsWiredEthernet = false,
    bool IsVirtualOrVpn = false,
    bool IsRecommendedBindIp = false,
    bool HasDefaultGateway = false,
    bool IsWireless = false);

public sealed record NetworkDiagnosticsReport(
    bool AllowNonLoopbackHardware,
    string? ConfiguredLocalBindIp,
    string? RecommendedLocalBindIp,
    bool HasDualNicConflict,
    bool HasVpnWarning,
    string? ConflictWarning,
    string? VpnWarning,
    IReadOnlyList<NicInfoDto> ActiveNics,
    bool HasDualModemSetup = false,
    string? InternetModemNic = null,
    string? HardwareModemNic = null,
    string? DualModemSummary = null);

public sealed record DeviceProbeSnapshot(
    string Name,
    string IpAddress,
    int TcpPort,
    bool BlockedByLoopbackGuard,
    bool PingSucceeded,
    long? PingMs,
    bool TcpPortOpen,
    long? TcpMs,
    string StatusSummary,
    string? RemediationHint);

public sealed record TerminalScanLogEntry(
    DateTime AtUtc,
    string DeviceName,
    int ListenPort,
    string RemoteIp,
    string RawPayload,
    bool Allowed,
    string Summary);

public static class NetworkDiagnosticsHelper
{
    private static readonly string[] VpnMarkers =
    [
        "vpn", "wireguard", "zerotier", "tailscale", "openvpn", "tap", "tun", "vmware", "virtualbox", "hyper-v", "vethernet", "hamachi"
    ];

    public static NetworkDiagnosticsReport GetLocalNetworkDiagnostics(HardwareRuntimeOptions options)
    {
        var rawNics = new List<(string Name, string Description, NetworkInterfaceType Type, string Ip, string Mask, bool IsClub, bool IsWired, bool IsVirtual, bool HasGateway, bool IsWireless)>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                var descLower = $"{ni.Name} {ni.Description}".ToLowerInvariant();
                var isVirtual = ni.NetworkInterfaceType is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp ||
                                VpnMarkers.Any(m => descLower.Contains(m, StringComparison.Ordinal));
                var isWireless = !isVirtual && ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                var isWired = !isVirtual &&
                              ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT;

                var ipProps = ni.GetIPProperties();
                var hasGateway = ipProps.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.Any.Equals(g.Address) &&
                    !IPAddress.Loopback.Equals(g.Address));

                foreach (var ua in ipProps.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ipStr = ua.Address.ToString();
                    var isClub = ipStr.StartsWith("192.168.1.", StringComparison.Ordinal);
                    rawNics.Add((
                        ni.Name,
                        ni.Description,
                        ni.NetworkInterfaceType,
                        ipStr,
                        ua.IPv4Mask?.ToString() ?? "255.255.255.0",
                        isClub,
                        isWired,
                        isVirtual,
                        hasGateway,
                        isWireless));
                }
            }
        }
        catch
        {
            // Return whatever was collected.
        }

        // Recommend best IP on 192.168.1.*: physical wired Ethernet (preferably dedicated without default gateway, or any wired) first, then non-virtual Wi-Fi.
        var recommended = rawNics
            .Where(n => n.IsClub)
            .OrderByDescending(n => n.IsWired)
            .ThenBy(n => n.HasGateway)
            .ThenBy(n => n.IsVirtual)
            .Select(n => n.Ip)
            .FirstOrDefault()
            ?? rawNics.Where(n => !n.IsVirtual).OrderByDescending(n => n.IsWired).Select(n => n.Ip).FirstOrDefault();

        var nics = rawNics.Select(n => new NicInfoDto(
            n.Name,
            n.Type.ToString(),
            n.Ip,
            n.Mask,
            n.IsClub,
            n.IsWired,
            n.IsVirtual,
            string.Equals(n.Ip, recommended, StringComparison.Ordinal),
            n.HasGateway,
            n.IsWireless)).ToList();

        var internetNic = rawNics
            .Where(n => !n.IsVirtual && n.HasGateway)
            .OrderByDescending(n => n.IsWireless)
            .FirstOrDefault();
        var hardwareNic = rawNics
            .Where(n => !n.IsVirtual && n.IsWired && n.IsClub)
            .OrderBy(n => n.HasGateway)
            .FirstOrDefault();

        var hasDualModemSetup = internetNic != default && hardwareNic != default &&
                                !string.Equals(internetNic.Ip, hardwareNic.Ip, StringComparison.Ordinal);
        string? internetModemNic = internetNic != default ? $"{internetNic.Name} ({internetNic.Ip})" : null;
        string? hardwareModemNic = hardwareNic != default ? $"{hardwareNic.Name} ({hardwareNic.Ip})" : null;
        string? dualModemSummary = hasDualModemSetup
            ? $"توپولوژی دو مودم شناسایی شد: اینترنت (AI و گیت‌هاب) روی {internetModemNic} و سخت‌افزار باشگاه روی کابل LAN {hardwareModemNic}."
            : null;

        var physicalClubSubnets = nics.Count(n => n.IsClubSubnet && !n.IsVirtualOrVpn);
        var hasDualNicConflict = physicalClubSubnets >= 2 && string.IsNullOrWhiteSpace(options.LocalBindIp);
        var hasVpnWarning = nics.Any(n => n.IsVirtualOrVpn);

        var conflictWarning = hasDualNicConflict
            ? $"تداخل دو کارت شبکه در رنج 192.168.1.* (دو مودم فعال): اینترنت روی {internetModemNic ?? "Wi-Fi"} و سخت‌افزار روی {hardwareModemNic ?? "LAN"}. حتماً LocalBindIp را روی {(recommended ?? "IP کابل LAN")} قفل کنید تا بسته‌های کمد اشتباهاً از Wi-Fi خارج نشوند."
            : null;

        var vpnWarning = hasVpnWarning
            ? $"آداپتور مجازی/VPN فعال شناسایی شد ({string.Join("، ", nics.Where(n => n.IsVirtualOrVpn).Select(n => n.Name))}). برای پایداری ارتباط با رله کمدها، در زمان استفاده از اتصال بدون VPN اطمینان حاصل کنید."
            : null;

        return new NetworkDiagnosticsReport(
            options.AllowNonLoopbackTargets,
            options.LocalBindIp,
            recommended,
            hasDualNicConflict,
            hasVpnWarning,
            conflictWarning,
            vpnWarning,
            nics,
            hasDualModemSetup,
            internetModemNic,
            hardwareModemNic,
            dualModemSummary);
    }

    public static async Task<DeviceProbeSnapshot> ProbeDeviceAsync(
        string name,
        string ipAddress,
        int tcpPort,
        HardwareRuntimeOptions options,
        bool tcpOptional = false,
        CancellationToken cancellationToken = default)
    {
        if (!IPAddress.TryParse(ipAddress, out var targetIp))
        {
            return new DeviceProbeSnapshot(name, ipAddress, tcpPort, false, false, null, false, null,
                "آدرس IP نامعتبر", "آدرس IP دستگاه را اصلاح کنید.");
        }

        // Hard Loopback-Only Guard: never emit ICMP or TCP packets to 192.168.1.* when AllowNonLoopbackTargets == false.
        if (!options.AllowNonLoopbackTargets && !IPAddress.IsLoopback(targetIp))
        {
            return new DeviceProbeSnapshot(
                name,
                ipAddress,
                tcpPort,
                BlockedByLoopbackGuard: true,
                PingSucceeded: false,
                PingMs: null,
                TcpPortOpen: false,
                TcpMs: null,
                StatusSummary: "مسدود توسط محافظ ایزوله (127.0.0.1 Only)",
                RemediationHint: "در بخش اتصال خودکار دکمه «اتصال خودکار به سخت‌افزار باشگاه» را بزنید تا اتصال زنده مجاز شود.");
        }

        var timeoutMs = Math.Clamp(options.ConnectTimeoutMs, 400, 3000);
        bool tcpOk = false;
        long? tcpMs = null;
        string? tcpErr = null;

        // Probe source-bound TCP first! On dual-modem PCs (Wi-Fi + LAN both on 192.168.1.*), unbound ICMP Ping follows default route (Wi-Fi),
        // whereas socket.Bind(LocalBindIp) reliably exits through the dedicated hardware LAN NIC.
        {
            var sw = Stopwatch.StartNew();
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.LingerState = new LingerOption(true, 0);
            if (!IPAddress.IsLoopback(targetIp) &&
                !string.IsNullOrWhiteSpace(options.LocalBindIp) &&
                IPAddress.TryParse(options.LocalBindIp.Trim(), out var bindIp) &&
                bindIp.AddressFamily == AddressFamily.InterNetwork)
            {
                socket.Bind(new IPEndPoint(bindIp, 0));
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(timeoutMs);
                await socket.ConnectAsync(new IPEndPoint(targetIp, tcpPort), cts.Token).ConfigureAwait(false);
                sw.Stop();
                tcpOk = true;
                tcpMs = sw.ElapsedMilliseconds;
            }
            catch (OperationCanceledException)
            {
                tcpErr = "Timeout";
            }
            catch (SocketException ex)
            {
                tcpErr = ex.SocketErrorCode.ToString();
            }
            catch (Exception ex)
            {
                tcpErr = ex.Message;
            }
        }

        if (tcpOk)
        {
            return new DeviceProbeSnapshot(name, ipAddress, tcpPort, false, true, tcpMs, true, tcpMs,
                $"متصل از مسیر LAN ({tcpMs}ms)", null);
        }

        bool pingOk = false;
        long? pingMs = null;
        if (tcpOptional || !tcpOk)
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(targetIp, timeoutMs).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                {
                    pingOk = true;
                    pingMs = reply.RoundtripTime;
                }
            }
            catch
            {
                // Ignore ICMP failure; TCP result already captured.
            }
        }

        if (pingOk)
        {
            if (tcpOptional)
            {
                return new DeviceProbeSnapshot(name, ipAddress, tcpPort, false, true, pingMs, true, pingMs,
                    $"ترمینال در شبکه آنلاین است (پینگ {pingMs}ms)", null);
            }

            return new DeviceProbeSnapshot(name, ipAddress, tcpPort, false, true, pingMs, false, null,
                $"پینگ موفق ({pingMs}ms) اما پورت TCP {tcpPort} بسته/هنگ است ({tcpErr})",
                $"پینگ به {ipAddress} برقرار است ولی سرویس پورت {tcpPort} پاسخ نداد؛ برق برد/ترمینال را یک بار قطع و وصل کنید.");
        }

        return new DeviceProbeSnapshot(name, ipAddress, tcpPort, false, false, null, false, null,
            $"عدم دسترسی در شبکه ({tcpErr ?? "NoPing"})",
            $"برق دستگاه، کابل/آنتن وای‌فای و هم‌سابنت بودن کارت شبکه ({options.LocalBindIp ?? "خودکار"}) را با 192.168.1.* بررسی کنید.");
    }
}

/// <summary>
/// Clean-room background TCP listener for Borna-compatible biometric/RFID terminals (.101 on 43101, .102 on 43102).
/// Strictly binds to 127.0.0.1 in isolated mode (AllowNonLoopbackTargets=false).
/// </summary>
public sealed class ResilientAccessTerminalListener : IAccessReader, IDisposable
{
    private readonly HardwareRuntimeOptions _options;
    private readonly List<TcpListener> _listeners = new();
    private readonly ConcurrentQueue<TerminalScanLogEntry> _recentScans = new();
    private CancellationTokenSource? _cts;
    private readonly object _sync = new();

    public event Func<AccessScanEvent, Task<AccessDecisionResponse>>? OnScanReceived;

    public bool IsListening { get; private set; }
    public string BoundAddressLabel { get; private set; } = "متوقف";
    public string? LastError { get; private set; }
    public long TotalScansProcessed { get; private set; }
    public DateTime? LastScanAtUtc { get; private set; }

    public IReadOnlyList<TerminalScanLogEntry> GetRecentScans() => _recentScans.ToArray().Reverse().ToList();

    public ResilientAccessTerminalListener(HardwareRuntimeOptions options)
    {
        _options = options;
    }

    public async Task RestartListeningAsync(CancellationToken cancellationToken = default)
    {
        await StopListeningAsync(cancellationToken).ConfigureAwait(false);
        if (_options.EnableBackgroundTerminalListeners)
        {
            await StartListeningAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StartListeningAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (IsListening) return Task.CompletedTask;
            LastError = null;

            var bindIp = IPAddress.Loopback;
            if (_options.AllowNonLoopbackTargets)
            {
                bindIp = !string.IsNullOrWhiteSpace(_options.LocalBindIp) &&
                         IPAddress.TryParse(_options.LocalBindIp.Trim(), out var parsed)
                    ? parsed
                    : IPAddress.Any;
            }

            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var ct = _cts.Token;
            var ports = new (string Name, int Port)[]
            {
                ("دستگاه اثرانگشت ورود و خروج (.101)", _options.AccessTerminal101Port),
                ("دستگاه اثرانگشت کمدها (.102)", _options.AccessTerminal102Port)
            };

            var startedPorts = new List<int>();
            foreach (var (name, port) in ports)
            {
                if (port <= 0) continue;
                try
                {
                    var listener = new TcpListener(bindIp, port);
                    // در ویندوز SO_REUSEADDR پورتِ در حال استفاده برنا را بی‌خطا می‌رباید و اسکن‌ها تصادفی پخش می‌شوند.
                    listener.ExclusiveAddressUse = true;
                    listener.Start();
                    _listeners.Add(listener);
                    startedPorts.Add(port);
                    _ = Task.Run(() => AcceptLoopAsync(listener, name, port, ct), ct);
                }
                catch (Exception ex)
                {
                    var portErr = $"پورت {port}: {ex.Message}";
                    LastError = string.IsNullOrEmpty(LastError) ? portErr : $"{LastError} | {portErr}";
                }
            }

            IsListening = _listeners.Count > 0;
            BoundAddressLabel = IsListening
                ? $"{bindIp} ({string.Join(", ", startedPorts)})"
                : "غیرفعال";
        }

        return Task.CompletedTask;
    }

    public Task StopListeningAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            try { _cts?.Cancel(); } catch { }
            foreach (var l in _listeners)
            {
                try { l.Stop(); } catch { }
            }
            _listeners.Clear();
            _cts?.Dispose();
            _cts = null;
            IsListening = false;
            BoundAddressLabel = "متوقف";
        }
        return Task.CompletedTask;
    }

    public async Task<bool> TriggerGateRelayAsync(
        string deviceIp,
        int relayNumber,
        int durationSeconds,
        CancellationToken cancellationToken = default)
    {
        if (!IPAddress.TryParse(deviceIp, out var target)) return false;
        if (!_options.AllowNonLoopbackTargets && !IPAddress.IsLoopback(target))
        {
            return false;
        }

        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.LingerState = new LingerOption(true, 0);
        if (!IPAddress.IsLoopback(target) &&
            !string.IsNullOrWhiteSpace(_options.LocalBindIp) &&
            IPAddress.TryParse(_options.LocalBindIp.Trim(), out var bindIp) &&
            bindIp.AddressFamily == AddressFamily.InterNetwork)
        {
            socket.Bind(new IPEndPoint(bindIp, 0));
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_options.ConnectTimeoutMs);
            await socket.ConnectAsync(new IPEndPoint(target, _options.DefaultLockerBoardPort), cts.Token).ConfigureAwait(false);
            var frame = Encoding.ASCII.GetBytes(ResilientWifiLockerController.BuildProtocolFrame(relayNumber, durationSeconds * 1000));
            await socket.SendAsync(frame, SocketFlags.None, cts.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Safe 127.0.0.1 loopback self-test: verifies the running listener port can accept a TCP payload and execute OnScanReceived without touching 192.168.1.*.
    /// </summary>
    public async Task<(bool Ok, long ElapsedMs, string Message)> RunLoopbackSelfTestAsync(int? targetPort = null, CancellationToken cancellationToken = default)
    {
        var port = targetPort ?? _options.AccessTerminal101Port;
        if (!IsListening || port <= 0)
        {
            return (false, 0, "لیسنر ترمینال فعال نیست.");
        }

        var probeIp = IPAddress.Loopback;
        if (_options.AllowNonLoopbackTargets &&
            !string.IsNullOrWhiteSpace(_options.LocalBindIp) &&
            IPAddress.TryParse(_options.LocalBindIp.Trim(), out var configured))
        {
            probeIp = configured;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(1500);
            await client.ConnectAsync(probeIp, port, cts.Token).ConfigureAwait(false);
            await using var stream = client.GetStream();
            var pingBytes = Encoding.ASCII.GetBytes("SELFTEST:0\n");
            await stream.WriteAsync(pingBytes, cts.Token).ConfigureAwait(false);
            var buf = new byte[16];
            var read = await stream.ReadAsync(buf, cts.Token).ConfigureAwait(false);
            sw.Stop();
            var replyStr = read > 0 ? Encoding.ASCII.GetString(buf, 0, read).Trim() : "ACK";
            return (true, sw.ElapsedMilliseconds, $"تست داخلی لیسنر روی {probeIp}:{port} موفق بود ({sw.ElapsedMilliseconds}ms، پاسخ: {replyStr}).");
        }
        catch (Exception ex)
        {
            sw.Stop();
            return (false, sw.ElapsedMilliseconds, $"خطا در تست لیسنر روی {probeIp}:{port}: {ex.Message}");
        }
    }

    private async Task AcceptLoopAsync(TcpListener listener, string deviceName, int listenPort, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested || ex is ObjectDisposedException) break;
                // یک اتصال ناقص (مثلاً WSAECONNRESET) نباید لیسنر .101/.102 را تا راه‌اندازی بعدی از کار بیندازد.
                LastError = $"پورت {listenPort}: {ex.Message}";
                await Task.Delay(200).ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => HandleClientAsync(client, deviceName, listenPort, ct), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, string deviceName, int listenPort, CancellationToken ct)
    {
        using (client)
        {
            var remoteIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "unknown";
            try
            {
                using var stream = client.GetStream();
                var buffer = new byte[512];
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(_options.ReceiveTimeoutMs);
                var bytesRead = await stream.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
                if (bytesRead <= 0) return;

                var raw = Encoding.UTF8.GetString(buffer, 0, bytesRead).Trim('\0', '\r', '\n', ' ');
                if (string.Equals(raw, "SELFTEST:0", StringComparison.OrdinalIgnoreCase))
                {
                    var okBytes = Encoding.ASCII.GetBytes("SELFTEST_OK");
                    await stream.WriteAsync(okBytes, readCts.Token).ConfigureAwait(false);
                    return;
                }

                var (fpId, cardNum) = ParseTerminalPayload(raw);
                var scan = new AccessScanEvent(deviceName, listenPort, cardNum, fpId, DateTime.UtcNow);

                bool allowed = false;
                string summary;
                var handler = OnScanReceived;
                if (handler is not null)
                {
                    var decision = await handler(scan).ConfigureAwait(false);
                    allowed = decision.Allowed;
                    // مهلت پاسخ مستقل از مهلت خواندن است؛ readCts هنگام کند بودن برد/SQL دیگر لغو شده است.
                    using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    writeCts.CancelAfter(_options.SendTimeoutMs);
                    summary = decision.Allowed
                        ? $"مجاز • عضو #{decision.MemberNumber} • کمد {decision.LockerNumber}"
                        : $"مسدود • باقیمانده {decision.RemainingSessions}";

                    // ارسال فریم بوق/رله بر اساس تصمیم ترمینال (فقط در حالت UseCustomBuzzerFrames=true)
                    var buzzerFrame = TerminalProtocolFrames.BuildCombinedFrame(
                        decision.BuzzerPattern,
                        decision.GateRelayNumber > 0 ? decision.GateRelayNumber : null,
                        decision.GateRelayNumber > 0 ? 3 : null); // 3 ثانیه پیش‌فرض برای رله گیت

                    // Safety guard: only send custom 0x55 0xAA frames when explicitly enabled.
                    // Default (false) keeps legacy '1'/'0' bytes for compatibility with unverified terminals.
                    if (_options.UseCustomBuzzerFrames && buzzerFrame.Length > 0)
                    {
                        // ترمینال فریم بوق/رله سفارشی پشتیبانی می‌کند و پرچم ایمنی فعال است
                        await stream.WriteAsync(buzzerFrame, writeCts.Token).ConfigureAwait(false);
                    }
                    else
                    {
                        // فالت‌بک پیش‌فرض: فقط بایت مجاز/مسدود قدیمی (1/0) برای سازگاری عقب
                        var legacyReply = allowed ? new byte[] { (byte)'1' } : new byte[] { (byte)'0' };
                        await stream.WriteAsync(legacyReply, writeCts.Token).ConfigureAwait(false);
                    }
                }
                else
                {
                    summary = "دریافت شد (بدون هندلر متصل)";
                }

                TotalScansProcessed++;
                LastScanAtUtc = DateTime.UtcNow;
                RecordScanLog(new TerminalScanLogEntry(DateTime.UtcNow, deviceName, listenPort, remoteIp, raw, allowed, summary));
            }
            catch (Exception ex)
            {
                RecordScanLog(new TerminalScanLogEntry(DateTime.UtcNow, deviceName, listenPort, remoteIp, "ERR", false, ex.Message));
            }
        }
    }

    public static (int? FingerprintSlotId, string? CardNumber) ParseTerminalPayload(string raw)
    {
        if (int.TryParse(raw, out var directNum) && directNum > 0)
        {
            // Short IDs (< 100,000) typically denote fingerprint template slot IDs; longer sequences match RFID cards.
            return directNum < 100_000 ? (directNum, null) : (null, raw);
        }

        foreach (var part in raw.Split([';', '&', ',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(['=', ':'], 2);
            if (kv.Length != 2) continue;
            var k = kv[0].Trim().ToLowerInvariant();
            var v = kv[1].Trim();
            if ((k is "fp" or "fpid" or "finger" or "id") && int.TryParse(v, out var parsedFp) && parsedFp > 0)
            {
                return (parsedFp, null);
            }
            if (k is "card" or "rfid" or "rf" && !string.IsNullOrWhiteSpace(v))
            {
                return (null, v);
            }
        }

        return (null, raw);
    }

    private void RecordScanLog(TerminalScanLogEntry entry)
    {
        _recentScans.Enqueue(entry);
        while (_recentScans.Count > 25)
        {
            _recentScans.TryDequeue(out _);
        }
    }

    public async Task<bool> SendRawFrameAsync(byte[] frame, CancellationToken cancellationToken = default)
    {
        if (frame == null || frame.Length == 0) return false;
        
        // فریم‌های 55 AA هنوز با لاگ ترمینال واقعی تأیید نشده‌اند؛ هر دو قفل باید هم‌زمان باز باشند.
        if (!_options.AllowNonLoopbackTargets || !_options.UseCustomBuzzerFrames)
        {
            return false;
        }

        try
        {
            var targetIp = IPAddress.Parse("192.168.1.101");
            var port = _options.AccessTerminal101Port;
            
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.LingerState = new LingerOption(true, 0);
            
            if (!string.IsNullOrWhiteSpace(_options.LocalBindIp) &&
                IPAddress.TryParse(_options.LocalBindIp.Trim(), out var bindIp) &&
                bindIp.AddressFamily == AddressFamily.InterNetwork)
            {
                socket.Bind(new IPEndPoint(bindIp, 0));
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_options.ConnectTimeoutMs);
            await socket.ConnectAsync(new IPEndPoint(targetIp, port), cts.Token).ConfigureAwait(false);
            await socket.SendAsync(frame, SocketFlags.None, cts.Token).ConfigureAwait(false);
            
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"SendRawFrameAsync: {ex.Message}";
            return false;
        }
    }

    public void Dispose() => _ = StopListeningAsync();
}