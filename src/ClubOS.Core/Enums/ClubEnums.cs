namespace ClubOS.Core.Enums;

public enum Gender
{
    Unknown = 0,
    Male = 1,
    Female = 2
}

public enum MemberStatus
{
    Active = 1,
    Expired = 2,
    Suspended = 3,
    Archived = 4
}

public enum SubscriptionStatus
{
    Active = 1,
    Completed = 2,
    Expired = 3,
    Frozen = 4,
    Cancelled = 5
}

public enum AttendanceDirection
{
    Entry = 1,
    Exit = 2,
    LockerOnly = 3
}

public enum LockerState
{
    Available = 1,
    Occupied = 2,
    Overdue = 3,
    Maintenance = 4,
    Disabled = 5,
    Reserved = 6
}

public enum DeviceKind
{
    AccessTerminal = 1,
    LockerOnlyTerminal = 2,
    WifiLockerBoard = 3,
    GateRelay = 4,
    Webcam = 5
}

public enum DeviceProtocol
{
    TcpRawPort80 = 1,
    TcpListenerWithPort80Control = 2,
    HttpGetLegacy = 3,
    SerialCom = 4,
    LocalUsbVideo = 5
}

public enum PaymentMethod
{
    Cash = 1,
    CardPos = 2,
    BankTransfer = 3,
    Credit = 4
}

public enum PaymentCategory
{
    MembershipFee = 1,
    PersonalTraining = 2,
    BuffetOrStore = 3,
    Expense = 4,
    Refund = 5
}
