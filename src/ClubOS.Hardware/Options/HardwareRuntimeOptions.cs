namespace ClubOS.Hardware.Options;

public sealed class HardwareRuntimeOptions
{
    /// <summary>
    /// Safety guard: stays false during isolated development/testing so no packet ever leaves 127.0.0.1.
    /// Set to true only when explicitly switching to live club hardware.
    /// </summary>
    public bool AllowNonLoopbackTargets { get; set; } = false;

    /// <summary>
    /// Optional local NIC IPv4 address (e.g., "192.168.1.50") to bind outgoing locker & terminal sockets
    /// when both Ethernet and Wi-Fi exist on the same subnet (prevents Dual-NIC packet misrouting).
    /// </summary>
    public string? LocalBindIp { get; set; }

    public int ConnectTimeoutMs { get; set; } = 1500;
    public int SendTimeoutMs { get; set; } = 1500;
    public int ReceiveTimeoutMs { get; set; } = 1500;
    public int PerBoardPacingDelayMs { get; set; } = 60;
    public int DuplicateDebounceMs { get; set; } = 1500;
    public int MaxAttemptsOnFailure { get; set; } = 3;
    public int RetryBackoffMs { get; set; } = 150;
    public int DefaultLockerBoardPort { get; set; } = 80;
    public int DefaultLockerOpenDurationMs { get; set; } = 30000;

    public int AccessTerminal101Port { get; set; } = 43101;
    public int AccessTerminal102Port { get; set; } = 43102;
    public bool EnableBackgroundTerminalListeners { get; set; } = true;

    /// <summary>
    /// Safety guard: when false (default), legacy '1'/'0' buzzer bytes are sent for compatibility.
    /// Set to true only after the real club terminal protocol (0x55 0xAA ...) is verified with live hardware.
    /// </summary>
    public bool UseCustomBuzzerFrames { get; set; } = false;

    // Borna LockerPatch TTL cache durations
    public int SettingsCacheTtlSeconds { get; set; } = 30;
    public int MappingCacheTtlSeconds { get; set; } = 60;

    public void ApplyFrom(HardwareRuntimeOptions source)
    {
        AllowNonLoopbackTargets = source.AllowNonLoopbackTargets;
        LocalBindIp = string.IsNullOrWhiteSpace(source.LocalBindIp) ? null : source.LocalBindIp.Trim();
        ConnectTimeoutMs = Math.Clamp(source.ConnectTimeoutMs, 300, 10000);
        SendTimeoutMs = Math.Clamp(source.SendTimeoutMs, 300, 10000);
        ReceiveTimeoutMs = Math.Clamp(source.ReceiveTimeoutMs, 300, 10000);
        PerBoardPacingDelayMs = Math.Clamp(source.PerBoardPacingDelayMs, 0, 2000);
        DuplicateDebounceMs = Math.Clamp(source.DuplicateDebounceMs, 0, 10000);
        MaxAttemptsOnFailure = Math.Clamp(source.MaxAttemptsOnFailure, 1, 5);
        RetryBackoffMs = Math.Clamp(source.RetryBackoffMs, 0, 2000);
        DefaultLockerBoardPort = Math.Clamp(source.DefaultLockerBoardPort, 1, 65535);
        DefaultLockerOpenDurationMs = Math.Clamp(source.DefaultLockerOpenDurationMs, 1000, 120000);
        AccessTerminal101Port = Math.Clamp(source.AccessTerminal101Port, 1024, 65535);
        AccessTerminal102Port = Math.Clamp(source.AccessTerminal102Port, 1024, 65535);
        EnableBackgroundTerminalListeners = source.EnableBackgroundTerminalListeners;
        UseCustomBuzzerFrames = source.UseCustomBuzzerFrames;
        SettingsCacheTtlSeconds = Math.Clamp(source.SettingsCacheTtlSeconds, 5, 300);
        MappingCacheTtlSeconds = Math.Clamp(source.MappingCacheTtlSeconds, 5, 300);
    }
}
