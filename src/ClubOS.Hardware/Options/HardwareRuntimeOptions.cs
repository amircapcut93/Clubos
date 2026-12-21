namespace ClubOS.Hardware.Options;

public sealed class HardwareRuntimeOptions
{
    /// <summary>
    /// Safety guard: stays false during isolated development/testing so no packet ever leaves 127.0.0.1.
    /// Set to true only when explicitly switching to live club hardware.
    /// </summary>
    public bool AllowNonLoopbackTargets { get; set; } = false;

    public int ConnectTimeoutMs { get; set; } = 1500;
    public int SendTimeoutMs { get; set; } = 1500;
    public int ReceiveTimeoutMs { get; set; } = 1500;
    public int PerBoardPacingDelayMs { get; set; } = 60;
    public int DuplicateDebounceMs { get; set; } = 1500;
    public int MaxAttemptsOnFailure { get; set; } = 3;
    public int RetryBackoffMs { get; set; } = 150;
    public int DefaultLockerBoardPort { get; set; } = 80;
    public int DefaultLockerOpenDurationMs { get; set; } = 30000;

    // Borna LockerPatch TTL cache durations
    public int SettingsCacheTtlSeconds { get; set; } = 30;
    public int MappingCacheTtlSeconds { get; set; } = 60;
}
