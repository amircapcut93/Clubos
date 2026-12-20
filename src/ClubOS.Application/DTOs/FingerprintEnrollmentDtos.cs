namespace ClubOS.Application.DTOs;

/// <summary>
/// هم‌تراز با مراحل EnrollmentStep در لایه پروتکل ترمینال (بدون وابستگی Application به Hardware).
/// </summary>
public enum FingerprintEnrollmentStage
{
    Step1FirstScan = 1,
    Step2SecondScan = 2,
    Step3FinalScan = 3,
    Completed = 4,
    Cancelled = 5,
    DuplicateOrRejected = 6
}

public sealed record FingerprintEnrollmentStepDto(
    int StepNumber,
    string Title,
    string Status,
    string? CapturedAt,
    int? QualityScore,
    string? Source,
    string? Message);

public sealed record StartFingerprintEnrollmentRequest(
    int? MemberId = null,
    int SlotIndex = 1,
    string? FingerLabel = null,
    int? TerminalFingerprintId = null,
    string? Mode = "auto");

public sealed record AdvanceFingerprintEnrollmentRequest(
    string SessionId,
    int TimeoutSeconds = 12,
    bool AutoCommit = true,
    int? SimulatedFingerprintId = null,
    string? TemplateBase64 = null,
    bool ForceDuplicateTest = false);

public sealed record CommitFingerprintEnrollmentRequest(
    string SessionId,
    int MemberId);

public sealed record FingerprintEnrollmentSessionDto(
    bool Ok,
    string SessionId,
    int? MemberId,
    int SlotIndex,
    string FingerLabel,
    int? TerminalFingerprintId,
    int NextFreeFingerprintId,
    string Mode,
    bool IsSimulated,
    int CurrentStep,
    string StepKey,
    int TotalSteps,
    int CompletedSteps,
    string Status,
    string Message,
    bool HasFinalTemplate,
    int TemplateSizeBytes,
    string? TemplateSha256Short,
    bool SavedToMember,
    bool RequiresLiveHardware,
    string ExpiresAtUtc,
    IReadOnlyList<FingerprintEnrollmentStepDto> Steps);
