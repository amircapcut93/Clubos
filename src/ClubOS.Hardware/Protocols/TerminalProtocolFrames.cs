namespace ClubOS.Hardware.Protocols;

/// <summary>
/// سازنده فریم‌های پروتکل ترمینال‌های بیومتریک (ZK / Anviz / یا سازگار) برای کنترل بوق و رله.
/// نکته: پروتکل دقیق باید با دیتاشیت ترمینال klub هم‌خوانی شود.
/// این کلاس یک لایه انتزاعی ارائه می‌دهد که در صورت تغییر پروتکل، فقط اینجا اصلاح می‌شود.
/// </summary>
public static class TerminalProtocolFrames
{
    /// <summary>
    /// کدهای دستور بوق رایج در ترمینال‌های ZKTeco/Anviz (مثال).
    /// در ترمینال‌های واقعی این کدها ممکن است متفاوت باشند و باید با دیتاشیت تطبیق داده شوند.
    /// </summary>
    private static readonly Dictionary<ClubOS.Core.Enums.BuzzerPattern, byte[]> BuzzerCommandMap = new()
    {
        // هر آرایه بایت یک فریم کامل دستور بوق است (شامل هدر، کد دستور، پارامترها، چک‌سام).
        // نمونه‌های فرضی - باید با پروتکل واقعی جایگزین شوند.
        [ClubOS.Core.Enums.BuzzerPattern.None] = [],
        [ClubOS.Core.Enums.BuzzerPattern.SuccessEntry] = [0x55, 0xAA, 0x01, 0x00, 0x01, 0xC8, 0x00, 0x00, 0x00], // بوق کوتاه 200ms
        [ClubOS.Core.Enums.BuzzerPattern.SuccessExit] = [0x55, 0xAA, 0x01, 0x00, 0x02, 0x64, 0x00, 0x32, 0x00, 0x64, 0x00], // دو بوق 100ms + 50ms وقفه
        [ClubOS.Core.Enums.BuzzerPattern.DoubleScanCooldown] = [0x55, 0xAA, 0x01, 0x00, 0x01, 0x96, 0x00], // بوق 150ms
        [ClubOS.Core.Enums.BuzzerPattern.LockerReopen] = [0x55, 0xAA, 0x01, 0x00, 0x01, 0x64, 0x00], // بوق 100ms
        [ClubOS.Core.Enums.BuzzerPattern.WarningDebtOrExpiry] = [0x55, 0xAA, 0x01, 0x00, 0x03, 0xC8, 0x00, 0xC8, 0x00, 0xC8, 0x00], // 3×200ms
        [ClubOS.Core.Enums.BuzzerPattern.ErrorDenied] = [0x55, 0xAA, 0x01, 0x00, 0x01, 0xE8, 0x03], // بوق طولانی 1000ms
        [ClubOS.Core.Enums.BuzzerPattern.ErrorNoLocker] = [0x55, 0xAA, 0x01, 0x00, 0x03, 0x32, 0x00, 0x32, 0x00, 0x32, 0x00] // 3 بوق سریع 50ms
    };

    /// <summary>
    /// فریم دستور بوق را بر اساس الگو برمی‌گرداند.
    /// اگر الگو در نقشه نباشد یا خالی باشد، آرایه خالی برمی‌گرداند (بدون ارسال).
    /// </summary>
    public static byte[] BuildBuzzerFrame(ClubOS.Core.Enums.BuzzerPattern pattern)
    {
        return BuzzerCommandMap.TryGetValue(pattern, out var frame) ? frame : [];
    }

    /// <summary>
    /// فریم باز کردن رله گیت (درب ورودی) را می‌سازد.
    /// ترمینال‌های بسیاری رله داخلی برای کنترل درب دارند.
    /// </summary>
    public static byte[] BuildGateRelayFrame(int relayNumber, int durationSeconds)
    {
        // نمونه فریم: هدر + کد رله + شماره رله + مدت (ثانیه) + چک‌سام
        // باید با پروتکل واقعی تطبیق داده شود.
        var durationBytes = BitConverter.GetBytes((ushort)durationSeconds);
        var frame = new List<byte> { 0x55, 0xAA, 0x02, 0x00, (byte)relayNumber };
        frame.AddRange(durationBytes);
        frame.Add(CalculateChecksum(frame));
        return frame.ToArray();
    }

    /// <summary>
    /// فریم ترکیبی: بوق + رله (برای ارسال در یک تراکنش)
    /// </summary>
    public static byte[] BuildCombinedFrame(ClubOS.Core.Enums.BuzzerPattern buzzerPattern, int? gateRelayNumber, int? gateDurationSeconds)
    {
        var buzzer = BuildBuzzerFrame(buzzerPattern);
        if (gateRelayNumber.HasValue && gateDurationSeconds.HasValue)
        {
            var relay = BuildGateRelayFrame(gateRelayNumber.Value, gateDurationSeconds.Value);
            var combined = new byte[buzzer.Length + relay.Length];
            Buffer.BlockCopy(buzzer, 0, combined, 0, buzzer.Length);
            Buffer.BlockCopy(relay, 0, combined, buzzer.Length, relay.Length);
            return combined;
        }
        return buzzer;
    }

    /// <summary>
    /// محاسبه چک‌سام ساده (XOR یا جمع ماژولار) - نمونه
    /// </summary>
    private static byte CalculateChecksum(IEnumerable<byte> data)
    {
        byte sum = 0;
        foreach (var b in data) sum += b;
        return (byte)(~sum + 1); // Two's complement
    }

    /// <summary>
    /// برای ترمینال‌هایی که فقط بایت واحد پاسخ می‌خواهند (1=مجاز، 0=مسدود)،
    /// این متد بایت پاسخ را برمی‌گرداند.
    /// </summary>
    public static byte BuildLegacyAllowedByte(bool allowed) => allowed ? (byte)'1' : (byte)'0';

    /// <summary>
    /// تلاش برای تشخیص پروتکل ترمینال بر اساس پاسخ اولیه (فingerprinting).
    /// می‌تواند در استارتاپ برای انتخاب نقشه صحیح دستور بوق استفاده شود.
    /// </summary>
    public static TerminalProtocolVariant DetectProtocolVariant(byte[] initialResponse)
    {
        // در آینده: بررسی هدر پاسخ، نسخه فیرموير، و غیره
        return TerminalProtocolVariant.Unknown;
    }
}

/// <summary>
/// متغیرهای شناخته‌شده پروتکل ترمینال.
/// </summary>
public enum TerminalProtocolVariant
{
    Unknown = 0,
    ZKTecoStandard = 1,
    AnvizStandard = 2,
    CustomClubOS = 3
}

/// <summary>
/// وضعیت مراحل ثبت‌نام ۳مرحله‌ای اثر انگشت.
/// </summary>
public enum EnrollmentStep
{
    /// <summary>آماده برای شروع (مرحله ۱: اولین اسکن)</summary>
    Step1_FirstScan = 1,
    
    /// <summary>مرحله ۲: دومین اسکن برای تأیید</summary>
    Step2_SecondScan = 2,
    
    /// <summary>مرحله ۳: اسکن نهایی و تولید قالب</summary>
    Step3_FinalScan = 3,
    
    /// <summary>تکمیل شده - قالب نهایی تولید شده</summary>
    Completed = 4,
    
    /// <summary>لغو یا خطا</summary>
    Cancelled = 5,
    
    /// <summary>اسکن تکراری/نمی‌پذیرد - باید تکرار شود</summary>
    DuplicateOrRejected = 6
}

/// <summary>
/// نتیجه یک مرحله از ثبت‌نام.
/// </summary>
public sealed record EnrollmentStepResult(
    EnrollmentStep Step,
    bool Success,
    byte[]? PartialTemplate,
    string? Message,
    int? Score);

/// <summary>
/// دستورات ثبت‌نام ترمینال (ZKTeco/Anviz-like).
/// نکته: کدهای واقعی باید با دیتاشیت ترمینال باشگاه تطبیق داده شوند.
/// </summary>
public static class EnrollmentCommands
{
    // کدهای فرمان نمونه (باید با دیتاشیت واقعی جایگزین شوند)
    public const byte CMD_START_ENROLL = 0x10;
    public const byte CMD_CONTINUE_ENROLL = 0x11;
    public const byte CMD_CANCEL_ENROLL = 0x12;
    public const byte CMD_GET_ENROLL_RESULT = 0x13;
    
    // کدهای پاسخ
    public const byte RESP_OK = 0x00;
    public const byte RESP_NEED_MORE = 0x01;
    public const byte RESP_DUPLICATE = 0x02;
    public const byte RESP_FAILED = 0x03;
    public const byte RESP_COMPLETE = 0x04;

    /// <summary>
    /// ساخت فریم شروع ثبت‌نام: هدر + CMD_START_ENROLL + UserID (4 بایت) + FingerIndex (1 بایت) + چک‌سام
    /// </summary>
    public static byte[] BuildStartEnrollFrame(uint userId, byte fingerIndex)
    {
        var frame = new List<byte> { 0x55, 0xAA, CMD_START_ENROLL, 0x00 };
        var uidBytes = BitConverter.GetBytes(userId); // Little-endian
        frame.AddRange(uidBytes);
        frame.Add(fingerIndex);
        frame.Add(CalculateChecksum(frame));
        return frame.ToArray();
    }

    /// <summary>
    /// ساخت فریم ادامه ثبت‌نام (برای مراحل ۲ و ۳)
    /// </summary>
    public static byte[] BuildContinueEnrollFrame(uint userId, byte fingerIndex, byte step)
    {
        var frame = new List<byte> { 0x55, 0xAA, CMD_CONTINUE_ENROLL, 0x00 };
        var uidBytes = BitConverter.GetBytes(userId);
        frame.AddRange(uidBytes);
        frame.Add(fingerIndex);
        frame.Add(step); // 2 یا 3
        frame.Add(CalculateChecksum(frame));
        return frame.ToArray();
    }

    /// <summary>
    /// ساخت فریم لغو ثبت‌نام
    /// </summary>
    public static byte[] BuildCancelEnrollFrame(uint userId)
    {
        var frame = new List<byte> { 0x55, 0xAA, CMD_CANCEL_ENROLL, 0x00 };
        var uidBytes = BitConverter.GetBytes(userId);
        frame.AddRange(uidBytes);
        frame.Add(CalculateChecksum(frame));
        return frame.ToArray();
    }

    /// <summary>
    /// ساخت فریم درخواست نتیجه نهایی ثبت‌نام
    /// </summary>
    public static byte[] BuildGetEnrollResultFrame(uint userId, byte fingerIndex)
    {
        var frame = new List<byte> { 0x55, 0xAA, CMD_GET_ENROLL_RESULT, 0x00 };
        var uidBytes = BitConverter.GetBytes(userId);
        frame.AddRange(uidBytes);
        frame.Add(fingerIndex);
        frame.Add(CalculateChecksum(frame));
        return frame.ToArray();
    }

    /// <summary>
    /// تجزیه پاسخ ترمینال برای مراحل ثبت‌نام.
    /// برمی‌گرداند (Step, Success, PartialTemplate, Message, Score).
    /// </summary>
    public static EnrollmentStepResult ParseEnrollmentResponse(byte[] response)
    {
        if (response == null || response.Length < 6)
            return new EnrollmentStepResult(EnrollmentStep.Cancelled, false, null, "پاسخ نامعتبر", null);

        // انتظار: هدر(2) + CMD(1) + RESP_CODE(1) + DATA... + CHECKSUM(1)
        var respCode = response[3];
        var step = response.Length > 4 ? response[4] : (byte)0;
        
        switch (respCode)
        {
            case RESP_OK:
            case RESP_NEED_MORE:
                var nextStep = step switch
                {
                    1 => EnrollmentStep.Step2_SecondScan,
                    2 => EnrollmentStep.Step3_FinalScan,
                    3 => EnrollmentStep.Completed,
                    _ => EnrollmentStep.Step1_FirstScan
                };
                
                // اگر داده قالب جزئی وجود دارد (از بایت ۵ تا قبل از چک‌سام)
                byte[]? partial = null;
                if (response.Length > 6)
                {
                    var dataLen = response.Length - 6;
                    partial = new byte[dataLen];
                    Array.Copy(response, 5, partial, 0, dataLen);
                }
                
                return new EnrollmentStepResult(nextStep, true, partial, 
                    nextStep == EnrollmentStep.Completed ? "ثبت‌نام کامل شد" : "مرحله انجام شد، ادامه دهید", null);

            case RESP_DUPLICATE:
                return new EnrollmentStepResult(EnrollmentStep.DuplicateOrRejected, false, null, 
                    "اثر انگشت تکراری است یا قبلاً ثبت شده", null);

            case RESP_FAILED:
                return new EnrollmentStepResult(EnrollmentStep.Cancelled, false, null, 
                    "ثبت‌نام ناموفق - دوباره تلاش کنید", null);

            case RESP_COMPLETE:
                // قالب نهایی ۴۹۸ بایتی در داده‌ها
                byte[]? finalTemplate = null;
                if (response.Length >= 5 + 498)
                {
                    finalTemplate = new byte[498];
                    Array.Copy(response, 5, finalTemplate, 0, 498);
                }
                return new EnrollmentStepResult(EnrollmentStep.Completed, true, finalTemplate, 
                    "قالب اثر انگشت با موفقیت تولید شد", null);

            default:
                return new EnrollmentStepResult(EnrollmentStep.Cancelled, false, null, 
                    $"کد پاسخ ناشناخته: 0x{respCode:X2}", null);
        }
    }

    private static byte CalculateChecksum(IEnumerable<byte> data)
    {
        byte sum = 0;
        foreach (var b in data) sum += b;
        return (byte)(~sum + 1);
    }
}