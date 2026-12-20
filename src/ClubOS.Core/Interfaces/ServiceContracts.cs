namespace ClubOS.Core.Interfaces;

public sealed record LockerCommandResult(
    bool Succeeded,
    int LockerNumber,
    string BoardIp,
    int BoardPortZeroBased,
    int AttemptsUsed,
    long ElapsedMs,
    bool WasDebounced,
    string? ErrorMessage = null,
    string CommandOutcome = "Unknown");

public sealed record BoardHealthSnapshot(
    string BoardIp,
    bool Reachable,
    int? RoundtripMs,
    double PacketLossPercent,
    int ConsecutiveFailures,
    DateTime CheckedAtUtc);

public interface ILockerController
{
    Task<LockerCommandResult> OpenLockerAsync(
        int lockerNumber,
        string boardIp,
        int boardPortZeroBased,
        int openDurationMs = 30000,
        CancellationToken cancellationToken = default);

    Task<BoardHealthSnapshot> CheckBoardHealthAsync(
        string boardIp,
        int tcpPort = 80,
        CancellationToken cancellationToken = default);
}

public sealed record AccessScanEvent(
    string DeviceName,
    int ListenPort,
    string? CardNumber,
    int? FingerprintSlotId,
    DateTime ReceivedAtUtc);

public sealed record AccessDecisionResponse(
    bool Allowed,
    int MemberNumber,
    int LockerNumber,
    int GateRelayNumber,
    int RemainingSessions,
    int? DeleteOrphanFingerprintSlotId = null,
    ClubOS.Core.Enums.BuzzerPattern BuzzerPattern = ClubOS.Core.Enums.BuzzerPattern.None);

public sealed record BuzzerToneSegment(
    int FrequencyHz,
    int DurationMs,
    int PauseAfterMs = 0);

public sealed record BuzzerPatternProfile(
    ClubOS.Core.Enums.BuzzerPattern Pattern,
    string Key,
    string Title,
    string TriggerDescription,
    string ToneSummary,
    int TotalDurationMs,
    int BeepCount,
    IReadOnlyList<BuzzerToneSegment> Segments);

public interface IBuzzerService
{
    IReadOnlyList<BuzzerPatternProfile> GetPatterns();
    BuzzerPatternProfile GetProfile(ClubOS.Core.Enums.BuzzerPattern pattern);
    ClubOS.Core.Enums.BuzzerPattern ResolveForEntry(
        long totalDebtIrr,
        bool isGraceActive,
        int daysUntilExpiry,
        int remainingSessionsAfterEntry);
}

public interface IAccessReader
{
    event Func<AccessScanEvent, Task<AccessDecisionResponse>>? OnScanReceived;

    Task StartListeningAsync(CancellationToken cancellationToken = default);
    Task StopListeningAsync(CancellationToken cancellationToken = default);
    Task<bool> TriggerGateRelayAsync(string deviceIp, int relayNumber, int durationSeconds, CancellationToken cancellationToken = default);
}

public sealed record CameraInfo(string DeviceId, string FriendlyName);

public interface IWebcamService
{
    Task<IReadOnlyList<CameraInfo>> GetAvailableCamerasAsync(CancellationToken cancellationToken = default);
    Task<byte[]?> CaptureJpegAsync(string cameraDeviceId, CancellationToken cancellationToken = default);
}

public sealed record BackupExecutionResult(
    bool Succeeded,
    string? BackupFilePath,
    string? SecondaryCopyPath,
    long FileSizeBytes,
    string? Sha256Hash,
    bool ChecksumVerified,
    bool RestoreVerifyOnlyPassed,
    int PrunedOldBackupsCount,
    string? ErrorMessage = null);

public sealed record BackupFileItem(
    string FileName,
    string FullPath,
    long FileSizeBytes,
    DateTime CreatedAtLocal,
    string? Sha256Short);

public sealed record BackupPolicyDto(
    bool AutoBackupEnabled,
    int AutoBackupHour,
    string PrimaryDirectory,
    string? SecondaryMirrorDirectory,
    int RetentionCount,
    DateTime? LastAutoBackupUtc);

public interface IBackupService
{
    Task<BackupPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default);
    Task<BackupPolicyDto> SavePolicyAsync(BackupPolicyDto policy, CancellationToken cancellationToken = default);

    Task<BackupExecutionResult> CreateVerifiedBackupAsync(
        string? targetDirectory = null,
        string? secondaryMirrorDirectory = null,
        int? retentionCount = null,
        CancellationToken cancellationToken = default);

    Task<bool> VerifyBackupAsync(
        string backupFilePath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackupFileItem>> ListBackupsAsync(
        string? directory = null,
        CancellationToken cancellationToken = default);
}

public sealed record LegacyBackupInspection(
    string BackupFilePath,
    bool IsValid,
    string? LogicalDataName,
    string? LogicalLogName,
    long EstimatedSizeBytes,
    string? ErrorMessage = null);

public sealed record MigrationSummaryReport(
    bool IsDryRun,
    bool Succeeded,
    int MembersProcessed,
    int SubscriptionsProcessed,
    int AttendancesProcessed,
    int LockersProcessed,
    int PaymentsProcessed,
    IReadOnlyList<string> Warnings,
    string? ErrorMessage = null);

public interface ILegacyBakMigrator
{
    Task<LegacyBackupInspection> InspectBackupAsync(
        string backupFilePath,
        CancellationToken cancellationToken = default);

    Task<MigrationSummaryReport> ImportFromBackupAsync(
        string backupFilePath,
        bool dryRun,
        CancellationToken cancellationToken = default);
}