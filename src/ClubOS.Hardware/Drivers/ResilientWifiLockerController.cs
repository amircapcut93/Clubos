using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Options;

namespace ClubOS.Hardware.Drivers;

/// <summary>
/// Clean-room Wi-Fi locker board controller designed for single-socket ESP8266/ESP32 controllers.
/// Enforces per-IP serialization, hard connect/receive timeouts with immediate RST close,
/// duplicate-click debouncing, smart retry on failure only, and loopback safety isolation.
/// </summary>
public sealed class ResilientWifiLockerController : ILockerController, IDisposable
{
    private readonly HardwareRuntimeOptions _options;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _boardGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _boardLastCommandUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<int, DateTime> _lockerDebounceUntilUtc = new();
    private readonly ConcurrentDictionary<int, byte> _lockerInFlight = new();
    private readonly ConcurrentDictionary<string, int> _consecutiveFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _boardCircuitOpenUntilUtc = new(StringComparer.OrdinalIgnoreCase);
    private const int CircuitBreakerFailureThreshold = 5;
    private static readonly TimeSpan CircuitBreakerCooldown = TimeSpan.FromSeconds(30);

    public ResilientWifiLockerController(HardwareRuntimeOptions? options = null)
    {
        _options = options ?? new HardwareRuntimeOptions();
    }

    public async Task<LockerCommandResult> OpenLockerAsync(
        int lockerNumber,
        string boardIp,
        int boardPortZeroBased,
        int openDurationMs = 30000,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();

        if (lockerNumber <= 0)
        {
            return new LockerCommandResult(false, lockerNumber, boardIp, boardPortZeroBased, 0, sw.ElapsedMilliseconds, false, "شماره کمد نامعتبر است.");
        }

        if (boardPortZeroBased < 0 || boardPortZeroBased > 15)
        {
            return new LockerCommandResult(false, lockerNumber, boardIp, boardPortZeroBased, 0, sw.ElapsedMilliseconds, false, "شماره پورت برد باید بین 0 تا 15 باشد.");
        }

        if (!TryValidateTargetIp(boardIp, out var targetAddress, out var validationError))
        {
            return new LockerCommandResult(false, lockerNumber, boardIp, boardPortZeroBased, 0, sw.ElapsedMilliseconds, false, validationError);
        }

        var now = DateTime.UtcNow;

        // Circuit breaker check: fail fast if board recently suffered consecutive failures
        if (_boardCircuitOpenUntilUtc.TryGetValue(boardIp, out var circuitUntil) && now < circuitUntil)
        {
            var waitSec = Math.Max(1, (int)Math.Ceiling((circuitUntil - now).TotalSeconds));
            return new LockerCommandResult(
                false,
                lockerNumber,
                boardIp,
                boardPortZeroBased,
                0,
                sw.ElapsedMilliseconds,
                false,
                $"مدار حفاظتی برد {boardIp} به‌دلیل خطاهای متوالی موقتاً باز است (تلاش مجدد تا {waitSec} ثانیه دیگر).",
                "CircuitOpen");
        }

        if (_lockerDebounceUntilUtc.TryGetValue(lockerNumber, out var debounceUntil) && now < debounceUntil)
        {
            return new LockerCommandResult(
                false,
                lockerNumber,
                boardIp,
                boardPortZeroBased,
                0,
                sw.ElapsedMilliseconds,
                true,
                "فرمان باز کردن این کمد لحظاتی پیش ارسال شده است (محافظت ضدتکرار).",
                "Debounced");
        }

        if (!_lockerInFlight.TryAdd(lockerNumber, 0))
        {
            return new LockerCommandResult(
                false,
                lockerNumber,
                boardIp,
                boardPortZeroBased,
                0,
                sw.ElapsedMilliseconds,
                true,
                "درخواست باز کردن این کمد هم‌اکنون در صف ارسال است.",
                "Debounced");
        }

        var gate = _boardGates.GetOrAdd(boardIp, _ => new SemaphoreSlim(1, 1));
        var gateAcquired = false;

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false);
            gateAcquired = true;

            // مدار ممکن است هنگام انتظار در صف باز شده باشد؛ بدون این، هر فرمان صف‌شده ۱.۵ ثانیه دیگر به برد مرده می‌کوبد.
            if (_boardCircuitOpenUntilUtc.TryGetValue(boardIp, out circuitUntil) && DateTime.UtcNow < circuitUntil)
            {
                return new LockerCommandResult(
                    false, lockerNumber, boardIp, boardPortZeroBased, 0, sw.ElapsedMilliseconds, false,
                    $"مدار حفاظتی برد {boardIp} باز است؛ فرمان ارسال نشد.",
                    "CircuitOpen");
            }

            if (_lockerDebounceUntilUtc.TryGetValue(lockerNumber, out debounceUntil) && DateTime.UtcNow < debounceUntil)
            {
                return new LockerCommandResult(
                    false,
                    lockerNumber,
                    boardIp,
                    boardPortZeroBased,
                    0,
                    sw.ElapsedMilliseconds,
                    true,
                    "فرمان باز کردن این کمد لحظاتی پیش ارسال شده است (محافظت ضدتکرار).",
                    "Debounced");
            }

            var duration = openDurationMs > 0 ? openDurationMs : _options.DefaultLockerOpenDurationMs;
            var maxAttempts = Math.Max(1, _options.MaxAttemptsOnFailure);
            string? lastError = null;
            var lastOutcome = "Failed";

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                await EnforcePerBoardPacingAsync(boardIp, cancellationToken).ConfigureAwait(false);

                var (ok, outcome, error) = await SendSingleAttemptAsync(
                    targetAddress!,
                    _options.DefaultLockerBoardPort,
                    boardPortZeroBased,
                    duration,
                    cancellationToken).ConfigureAwait(false);

                _boardLastCommandUtc[boardIp] = DateTime.UtcNow;

                if (ok)
                {
                    _consecutiveFailures[boardIp] = 0;
                    _boardCircuitOpenUntilUtc.TryRemove(boardIp, out _);
                    _lockerDebounceUntilUtc[lockerNumber] = DateTime.UtcNow.AddMilliseconds(_options.DuplicateDebounceMs);
                    return new LockerCommandResult(
                        true,
                        lockerNumber,
                        boardIp,
                        boardPortZeroBased,
                        attempt,
                        sw.ElapsedMilliseconds,
                        false,
                        null,
                        outcome);
                }

                lastError = error;
                lastOutcome = outcome;
                var fails = _consecutiveFailures.AddOrUpdate(boardIp, 1, (_, count) => count + 1);
                if (fails >= CircuitBreakerFailureThreshold)
                {
                    _boardCircuitOpenUntilUtc[boardIp] = DateTime.UtcNow.Add(CircuitBreakerCooldown);
                    break;
                }

                if (attempt < maxAttempts && _options.RetryBackoffMs > 0)
                {
                    await Task.Delay(_options.RetryBackoffMs, cancellationToken).ConfigureAwait(false);
                }
            }

            return new LockerCommandResult(
                false,
                lockerNumber,
                boardIp,
                boardPortZeroBased,
                maxAttempts,
                sw.ElapsedMilliseconds,
                false,
                lastError ?? "ارتباط با برد کمد برقرار نشد.",
                lastOutcome);
        }
        finally
        {
            if (gateAcquired)
            {
                gate.Release();
            }

            _lockerInFlight.TryRemove(lockerNumber, out _);
        }
    }

    public async Task<BoardHealthSnapshot> CheckBoardHealthAsync(
        string boardIp,
        int tcpPort = 80,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateTargetIp(boardIp, out var targetAddress, out _))
        {
            return new BoardHealthSnapshot(
                boardIp,
                false,
                null,
                100.0,
                _consecutiveFailures.GetValueOrDefault(boardIp),
                DateTime.UtcNow);
        }

        // ESP8266 تک‌سوکت است: پروب سلامت هم باید از همان صف برد رد شود، نه موازی با فرمان باز کردن.
        var gate = _boardGates.GetOrAdd(boardIp, _ => new SemaphoreSlim(1, 1));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        await gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            await EnforcePerBoardPacingAsync(boardIp, linked.Token).ConfigureAwait(false);
            return await ProbeBoardAsync(boardIp, targetAddress!, tcpPort, linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _boardLastCommandUtc[boardIp] = DateTime.UtcNow;
            gate.Release();
        }
    }

    private async Task<BoardHealthSnapshot> ProbeBoardAsync(string boardIp, IPAddress targetAddress, int tcpPort, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.LingerState = new LingerOption(true, 0);
        TryBindLocalNic(socket, targetAddress);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_options.ConnectTimeoutMs);

        try
        {
            await socket.ConnectAsync(new IPEndPoint(targetAddress, tcpPort), cts.Token).ConfigureAwait(false);
            sw.Stop();
            _consecutiveFailures[boardIp] = 0;
            _boardCircuitOpenUntilUtc.TryRemove(boardIp, out _);
            return new BoardHealthSnapshot(boardIp, true, (int)sw.ElapsedMilliseconds, 0.0, 0, DateTime.UtcNow);
        }
        catch
        {
            var failures = _consecutiveFailures.AddOrUpdate(boardIp, 1, (_, count) => count + 1);
            return new BoardHealthSnapshot(boardIp, false, null, 100.0, failures, DateTime.UtcNow);
        }
    }

    private void TryBindLocalNic(Socket socket, IPAddress targetAddress)
    {
        if (IPAddress.IsLoopback(targetAddress) || string.IsNullOrWhiteSpace(_options.LocalBindIp))
        {
            return;
        }

        if (IPAddress.TryParse(_options.LocalBindIp.Trim(), out var localIp) &&
            localIp.AddressFamily == AddressFamily.InterNetwork)
        {
            socket.Bind(new IPEndPoint(localIp, 0));
        }
    }

    public static string BuildProtocolFrame(int boardPortZeroBased, int openDurationMs)
    {
        var nonce = Random.Shared.NextDouble().ToString("0.#######", CultureInfo.InvariantCulture);
        return $"?port={boardPortZeroBased};status=0;time={openDurationMs};rnd={nonce};\r";
    }

    private bool TryValidateTargetIp(string boardIp, out IPAddress? parsed, out string? error)
    {
        if (!IPAddress.TryParse(boardIp, out parsed))
        {
            error = $"آدرس IP نامعتبر است: {boardIp}";
            return false;
        }

        if (!_options.AllowNonLoopbackTargets && !IPAddress.IsLoopback(parsed))
        {
            error = $"حالت ایزوله توسعه فعال است؛ ارسال بسته به آدرس غیرمحلی ({boardIp}) مسدود شد.";
            return false;
        }

        error = null;
        return true;
    }

    private async Task EnforcePerBoardPacingAsync(string boardIp, CancellationToken cancellationToken)
    {
        if (_options.PerBoardPacingDelayMs <= 0)
        {
            return;
        }

        if (_boardLastCommandUtc.TryGetValue(boardIp, out var lastSent))
        {
            var elapsed = (DateTime.UtcNow - lastSent).TotalMilliseconds;
            var remaining = _options.PerBoardPacingDelayMs - elapsed;
            if (remaining > 1)
            {
                await Task.Delay((int)Math.Ceiling(remaining), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<(bool Ok, string Outcome, string? Error)> SendSingleAttemptAsync(
        IPAddress targetAddress,
        int tcpPort,
        int boardPortZeroBased,
        int openDurationMs,
        CancellationToken cancellationToken)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.NoDelay = true;
        socket.LingerState = new LingerOption(true, 0);
        TryBindLocalNic(socket, targetAddress);

        try
        {
            using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connectCts.CancelAfter(_options.ConnectTimeoutMs);
                await socket.ConnectAsync(new IPEndPoint(targetAddress, tcpPort), connectCts.Token).ConfigureAwait(false);
            }

            var frameBytes = Encoding.ASCII.GetBytes(BuildProtocolFrame(boardPortZeroBased, openDurationMs));
            using (var sendCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                sendCts.CancelAfter(_options.SendTimeoutMs);
                await socket.SendAsync(frameBytes, SocketFlags.None, sendCts.Token).ConfigureAwait(false);
            }

            using (var recvCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                recvCts.CancelAfter(_options.ReceiveTimeoutMs);
                var ackBuffer = new byte[64];
                var read = await socket.ReceiveAsync(ackBuffer, SocketFlags.None, recvCts.Token).ConfigureAwait(false);

                // Require explicit ACK byte from controller; clean FIN (0 bytes) is reported honestly as NoResponse.
                if (read > 0 && (ackBuffer[0] == 1 || ackBuffer[0] == (byte)'1'))
                {
                    return (true, "Acked", null);
                }

                if (read == 0)
                {
                    return (false, "NoResponse", "برد کمد بدون ارسال تاییدیه (ACK) اتصال را بست؛ لطفاً باز شدن کمد را بررسی کنید.");
                }

                var textAck = Encoding.ASCII.GetString(ackBuffer, 0, read).Trim();
                if (textAck.StartsWith("OK", StringComparison.OrdinalIgnoreCase) ||
                    textAck.StartsWith("HTTP/1.", StringComparison.OrdinalIgnoreCase) && textAck.Contains("200", StringComparison.Ordinal))
                {
                    return (true, "Acked", null);
                }

                return (false, "Failed", $"پاسخ غیرمنتظره از برد کمد (کد بایت: {ackBuffer[0]}).");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, "Timeout", $"مهلت زمانی اتصال یا پاسخ برد ({_options.ConnectTimeoutMs}ms) به پایان رسید.");
        }
        catch (SocketException ex)
        {
            return (false, "NetworkError", $"خطای شبکه در ارتباط با برد: {ex.SocketErrorCode}");
        }
        catch (Exception ex)
        {
            return (false, "Failed", $"خطای غیرمنتظره در کنترلر کمد: {ex.Message}");
        }
        finally
        {
            try
            {
                socket.Close(0);
            }
            catch
            {
                // Ignore close exceptions on already aborted sockets.
            }
        }
    }

    private readonly CancellationTokenSource _shutdown = new();

    public void Dispose()
    {
        try { _shutdown.Cancel(); } catch { /* already disposed */ }

        foreach (var gate in _boardGates.Values)
        {
            try
            {
                if (gate.CurrentCount == 1) gate.Dispose();
            }
            catch { /* semaphore may already be released by a finishing command */ }
        }

        _boardGates.Clear();
        _shutdown.Dispose();
    }
}
