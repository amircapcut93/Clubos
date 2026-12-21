using ClubOS.Core.Enums;

namespace ClubOS.Core.Entities;

public sealed class LockerBoard
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public int TcpPort { get; set; } = 80;
    public int Capacity { get; set; } = 16;
    public DeviceProtocol Protocol { get; set; } = DeviceProtocol.TcpRawPort80;
    public bool IsEnabled { get; set; } = true;
    public int? LastPingMs { get; set; }
    public double PacketLossPercent { get; set; }
    public DateTime? LastHealthCheckUtc { get; set; }

    public ICollection<Locker> Lockers { get; set; } = new List<Locker>();
}

public sealed class Locker
{
    public int Id { get; set; }
    public int LockerNumber { get; set; }
    public string? LockerLabel { get; set; }
    public int BoardId { get; set; }
    public LockerBoard? Board { get; set; }
    public int BoardPortZeroBased { get; set; }
    public int? LockerZoneId { get; set; }
    public string ZoneName { get; set; } = "سالن اصلی";
    public bool IsEnabled { get; set; } = true;
    public bool IsMaintenance { get; set; }
    public int? ReservedForMemberId { get; set; }
    public Member? ReservedForMember { get; set; }
    public string? Notes { get; set; }

    public ICollection<LockerAssignment> Assignments { get; set; } = new List<LockerAssignment>();
}

public sealed class LockerAssignment
{
    public long Id { get; set; }
    public int LockerId { get; set; }
    public Locker? Locker { get; set; }
    public int MemberId { get; set; }
    public Member? Member { get; set; }
    public long? AttendanceId { get; set; }
    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReleasedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public string? ReleaseReason { get; set; }
}

public sealed class PaymentTransaction
{
    public long Id { get; set; }
    public long? LegacyTransactionId { get; set; }
    public int? MemberId { get; set; }
    public Member? Member { get; set; }
    public int? SubscriptionId { get; set; }
    public long AmountIrr { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.CardPos;
    public PaymentCategory Category { get; set; } = PaymentCategory.MembershipFee;
    public string? ReferenceNumber { get; set; }
    public string? Description { get; set; }
    public DateTime PaidAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class HardwareDevice
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DeviceKind Kind { get; set; }
    public DeviceProtocol Protocol { get; set; }
    public string Address { get; set; } = string.Empty;
    public int? ListenPort { get; set; }
    public int? ControlPort { get; set; }
    public string? DoorId { get; set; }
    public bool TriggersGate { get; set; }
    public bool TriggersLockerOnly { get; set; }
    public bool JustForShow { get; set; }
    public bool DoNotOpenLocker { get; set; }
    public int? LockerZoneId { get; set; }
    public bool SupportsEnrollment { get; set; }
    public string? LegacyExternalId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool IsOnline { get; set; }
    public int? LastPingMs { get; set; }
    public DateTime? LastSeenUtc { get; set; }
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Actor { get; set; } = "Reception";
    public string? Details { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class BackupPolicySettings
{
    public int Id { get; set; }
    public bool AutoBackupEnabled { get; set; } = true;
    public int AutoBackupHour { get; set; } = 22;
    public string PrimaryDirectory { get; set; } = @"C:\Users\alpha\OpenBot\Shared\ClubOS\backups";
    public string? SecondaryMirrorDirectory { get; set; } = @"C:\Users\alpha\OpenBot\Shared\ClubOS\backups-mirror";
    public int RetentionCount { get; set; } = 14;
    public DateTime? LastAutoBackupUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
