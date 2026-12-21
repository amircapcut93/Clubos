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
    Cancelled = 5,
    Refunded = 6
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
    Webcam = 5,
    BiometricZKTeco = 6,
    BiometricSuprema = 7,
    RfidReader = 8,
    LcdDisplay = 9
}

public enum DeviceProtocol
{
    TcpRawPort80 = 1,
    TcpListenerWithPort80Control = 2,
    HttpGetLegacy = 3,
    SerialCom = 4,
    LocalUsbVideo = 5,
    LocalBridgeWebSocket = 6,
    RfmWirelessRelay = 7
}

public enum PaymentMethod
{
    Cash = 1,
    CardPos = 2,
    BankTransfer = 3,
    Credit = 4,
    Wallet = 5,
    Contract = 6
}

public enum PaymentCategory
{
    MembershipFee = 1,
    PersonalTraining = 2,
    BuffetOrStore = 3,
    Expense = 4,
    Refund = 5
}

/// <summary>
/// الگوهای بوق ترمینال‌های بیومتریک برای بازخورد شنیداری متمایز در حالت‌های مختلف.
/// مقادیر می‌توانند مستقیماً به پروتکل ترمینال نگاشت شوند (مثلاً کد دستور بوق).
/// </summary>
public enum BuzzerPattern
{
    /// <summary>پیش‌فرض / بدون بوق</summary>
    None = 0,

    /// <summary>ورود موفق: بوق کوتاه واحد (مثلاً ۲۰۰ms، فرکانس بالا) - تایید مجوز</summary>
    SuccessEntry = 1,

    /// <summary>خروج موفق: بوق دو‌گانه کوتاه (مثلاً ۲×۱۰۰ms با وقفه ۵۰ms) - تایید خروج</summary>
    SuccessExit = 2,

    /// <summary>تردد اخیر/دوبله در کول‌داون: بوق ملایم تک‌ضربه (مثلاً ۱۵۰ms) - یادآوری</summary>
    DoubleScanCooldown = 3,

    /// <summary>باز کردن مجدد کمد از ترمینال .102: بوق بسیار کوتاه (۱۰۰ms) - تأیید عملیات کمد</summary>
    LockerReopen = 4,

    /// <summary>هشدار (بدهی، نزدیک انقضا، مهلت فعال): بوق طولانی‌تر با تکرار (مثلاً ۳×۲۰۰ms) - توجه عضو</summary>
    WarningDebtOrExpiry = 5,

    /// <summary>خطا/ناشناخته/مسدود: بوق پیوسته/طويلة (مثلاً ۱۰۰۰ms) یا بوق descend - انکار دسترسی</summary>
    ErrorDenied = 6,

    /// <summary>کمد یافت نشد / خطای سیستمی: بوق پترن خاص (مثلاً ۳ بوق سریع) - خطای عملیاتی</summary>
    ErrorNoLocker = 7
}

public enum LedgerEntryType
{
    Payment = 1,
    Refund = 2,
    FeeAdjustment = 3
}

public enum CredentialType
{
    Rfid = 1,
    Barcode = 2,
    Fingerprint = 3,
    Face = 4,
    Pin = 5,
    MagnetCard = 6
}

public enum DeviceSyncAction
{
    Enroll = 1,
    PushUser = 2,
    RemoveUser = 3,
    CleanOrphanUsers = 4,
    CopyUserBetweenDevices = 5
}

public enum DeviceSyncStatus
{
    Pending = 1,
    Running = 2,
    Success = 3,
    Failed = 4
}

public enum BridgeCommandStatus
{
    Queued = 1,
    Dispatched = 2,
    Acknowledged = 3,
    TimedOut = 4,
    Failed = 5
}

public enum LockerEventType
{
    Opened = 1,
    OpenFailed = 2,
    Debounced = 3,
    Assigned = 4,
    Released = 5,
    Reserved = 6,
    BulkReleased = 7,
    BulkOpened = 8
}
