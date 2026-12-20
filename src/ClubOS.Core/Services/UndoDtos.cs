namespace ClubOS.Core.Services;

public sealed record UndoStackItem(
    int Id,
    string ActionType,
    string Description,
    string EntityType,
    int EntityId,
    DateTime CreatedAtUtc);

public static class UndoOperationTypes
{
    // Revertible operations
    public const string MemberCreated = "MemberCreated";
    public const string MemberUpdated = "MemberUpdated";
    public const string MemberDeleted = "MemberDeleted";
    public const string SubscriptionAssigned = "SubscriptionAssigned";
    public const string SubscriptionRenewed = "SubscriptionRenewed";
    public const string DebtSettled = "DebtSettled";
    public const string GraceGranted = "GraceGranted";
    public const string GraceSettled = "GraceSettled";
    public const string InsuranceUpdated = "InsuranceUpdated";
    public const string FingerprintEnrolled = "FingerprintEnrolled";
    public const string FingerprintRemoved = "FingerprintRemoved";
    public const string LockerCheckIn = "LockerCheckIn";
    public const string LockerCheckOut = "LockerCheckOut";
    public const string LockerReserved = "LockerReserved";
    public const string LockerUnreserved = "LockerUnreserved";
    public const string LockerReleased = "LockerReleased";
    public const string LockerEnabled = "LockerEnabled";
    public const string LockerDisabled = "LockerDisabled";
    public const string BrandUpdated = "BrandUpdated";
    public const string LayoutUpdated = "LayoutUpdated";
    public const string BackupCreated = "BackupCreated";
    public const string MigrationImported = "MigrationImported";

    // Non-revertible operations (hardware, external, etc.)
    public const string HardwarePulse = "HardwarePulse";
    public const string HardwareBuzzer = "HardwareBuzzer";
    public const string LockerOpenPhysical = "LockerOpenPhysical";
    public const string BiometricScan = "BiometricScan";
    public const string ExternalApiCall = "ExternalApiCall";
    public const string PrintReceipt = "PrintReceipt";
    public const string EmailSent = "EmailSent";
    public const string SmsSent = "SmsSent";
}