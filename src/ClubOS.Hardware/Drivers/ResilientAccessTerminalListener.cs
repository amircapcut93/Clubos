using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Options;

namespace ClubOS.Hardware.Drivers;

public sealed record NicInfoDto(
    string Name,
    string InterfaceType,
    string IpAddress,
    string SubnetMask,
    bool IsClubSubnet);

public sealed record NetworkDiagnosticsReport(
    bool AllowNonLoopbackHardware,
    string? ConfiguredLocalBindIp,
    bool HasDualNicConflict,
    string? ConflictWarning,
    IReadOnlyList<NicInfoDto> ActiveNics);

public static class NetworkDiagnosticsHelper
{
    public static NetworkDiagnosticsReport GetLocalNetworkDiagnostics(HardwareRuntimeOptions options)
    {
        var nics = new List<NicInfoDto>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                var ipProps = ni.GetIPProperties();
                foreach (var ua in ipProps.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ipStr = ua.Address.ToString();
                    var isClub = ipStr.StartsWith("192.168.1.", StringComparison.Ordinal);
                    nics.Add(new NicInfoDto(
                        ni.Name,
                        ni.NetworkInterfaceType.ToString(),
                        ipStr,
                        ua.IPv4Mask?.ToString() ?? "255.255.255.0",
                        isClub));
                }
            }
        }
        catch
        {
            // Return whatever was collected.
        }

        var clubSubnetCount = nics.Count(n => n.IsClubSubnet);
        var hasConflict = clubSubnetCount >= 2 && string.IsNullOrWhiteSpace(options.LocalBindIp);
        var warning = hasConflict
            ? "هشدار تداخل دو کارت شبکه (Dual-NIC): بیش از یک کارت شبکه در رنج 192.168.1.* فعال است؛ برای جلوگیری از گم‌شدن بسته‌های کمد، LocalBindIp را در appsettings.json تنظیم کنید."
            : null;

        return new NetworkDiagnosticsReport(
            options.AllowNonLoopbackTargets,
            options.LocalBindIp,
            hasConflict,
            warning,
            nics);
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
    private CancellationTokenSource? _cts;
    private readonly object _sync = new();

    public event Func<AccessScanEvent, Task<AccessDecisionResponse>>? OnScanReceived;

    public bool IsListening { get; private set; }
    public string BoundAddressLabel { get; private set; } = "متوقف";
    public string? LastError { get; private set; }

    public ResilientAccessTerminalListener(HardwareRuntimeOptions options)
    {
        _options = options;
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
                ("ترمینال ورودی و گیت (.101)", _options.AccessTerminal101Port),
                ("ترمینال کمد (.102)", _options.AccessTerminal102Port)
            };

            var startedPorts = new List<int>();
            foreach (var (name, port) in ports)
            {
                if (port <= 0) continue;
                try
                {
                    var listener = new TcpListener(bindIp, port);
                    listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    listener.Start();
                    _listeners.Add(listener);
                    startedPorts.Add(port);
                    _ = Task.Run(() => AcceptLoopAsync(listener, name, port, ct), ct);
                }
                catch (Exception ex)
                {
                    LastError = $"پورت {port}: {ex.Message}";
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

    private async Task AcceptLoopAsync(TcpListener listener, string deviceName, int listenPort, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleClientAsync(client, deviceName, listenPort, ct), ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, string deviceName, int listenPort, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                var buffer = new byte[512];
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(_options.ReceiveTimeoutMs);
                var bytesRead = await stream.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
                if (bytesRead <= 0) return;

                var raw = Encoding.ASCII.GetString(buffer, 0, bytesRead).Trim();
                int? fpId = int.TryParse(raw, out var parsedId) ? parsedId : null;
                var scan = new AccessScanEvent(deviceName, listenPort, fpId.HasValue ? null : raw, fpId, DateTime.UtcNow);

                var handler = OnScanReceived;
                if (handler is not null)
                {
                    var decision = await handler(scan).ConfigureAwait(false);
                    var reply = decision.Allowed ? new byte[] { (byte)'1' } : new byte[] { (byte)'0' };
                    await stream.WriteAsync(reply, readCts.Token).ConfigureAwait(false);
                }
            }
            catch
            {
                // Ignore transient terminal socket errors cleanly.
            }
        }
    }

    public void Dispose() => _ = StopListeningAsync();
}
