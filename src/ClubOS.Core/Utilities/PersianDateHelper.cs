using System.Globalization;

namespace ClubOS.Core.Utilities;

public static class PersianDateHelper
{
    private static readonly PersianCalendar Calendar = new();
    private static readonly TimeSpan TehranFixedOffset = TimeSpan.FromHours(3.5);
    private static readonly TimeZoneInfo TehranTimeZone = ResolveTehranTimeZone();

    private static readonly string[] PersianWeekDays =
    [
        "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"
    ];

    private static TimeZoneInfo ResolveTehranTimeZone()
    {
        // Iran permanently abolished DST in 1401/2022; always use fixed UTC+03:30
        // so offline or unpatched Windows PCs never drift by +1 hour.
        return TimeZoneInfo.CreateCustomTimeZone(
            "TehranFixed",
            TehranFixedOffset,
            "Iran Standard Time (UTC+03:30 Fixed)",
            "Iran Standard Time (UTC+03:30 Fixed)");
    }

    public static DateTime TehranNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TehranTimeZone);

    public static DateTime TehranToday => TehranNow.Date;

    public static DateTime TehranTodayStartUtc =>
        DateTime.SpecifyKind(TehranToday - TehranFixedOffset, DateTimeKind.Utc);

    public static DateTime ToTehranTime(DateTime dateTime)
    {
        var utc = dateTime.Kind switch
        {
            DateTimeKind.Utc => dateTime,
            DateTimeKind.Local => dateTime.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
        };

        return TimeZoneInfo.ConvertTimeFromUtc(utc, TehranTimeZone);
    }

    /// <summary>
    /// برچسب ساعت مثل برنا: اگر در «امروزِ تهران» باشد فقط HH:mm، وگرنه «ماه/روز HH:mm» شمسی
    /// تا ورود چندروزه با ساعت امروز اشتباه گرفته نشود. ورودی UTC (یا Unspecified که UTC فرض می‌شود).
    /// </summary>
    public static string ToClockLabel(DateTime storedUtc)
    {
        var tehran = ToTehranTime(storedUtc);
        return tehran.Date == TehranToday
            ? tehran.ToString("HH:mm", CultureInfo.InvariantCulture)
            : $"{Calendar.GetMonth(tehran):00}/{Calendar.GetDayOfMonth(tehran):00} {tehran.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// ساعت خروج نسبت به ورود: هم‌روز با ورود فقط HH:mm (مثل ستون ExitTime برنا)، وگرنه با تاریخ شمسی کوتاه.
    /// </summary>
    public static string ToExitLabel(DateTime enteredUtc, DateTime exitedUtc)
    {
        var enter = ToTehranTime(enteredUtc);
        var exit = ToTehranTime(exitedUtc);
        var hhmm = exit.ToString("HH:mm", CultureInfo.InvariantCulture);
        return exit.Date == enter.Date
            ? hhmm
            : $"{Calendar.GetMonth(exit):00}/{Calendar.GetDayOfMonth(exit):00} {hhmm}";
    }

    /// <summary>ISO-8601 با پسوند Z تا مرورگر ساعت UTC را به‌اشتباه محلی تفسیر نکند.</summary>
    public static string ToUtcIso(DateTime storedUtc)
    {
        var utc = storedUtc.Kind switch
        {
            DateTimeKind.Utc => storedUtc,
            DateTimeKind.Local => storedUtc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(storedUtc, DateTimeKind.Utc)
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    public static DateTime? GetInsuranceExpiryDate(DateTime? startDate) =>
        startDate.HasValue ? Calendar.AddYears(startDate.Value.Date, 1) : null;

    public static bool IsInsuranceValid(bool hasInsurance, DateTime? startDate)
    {
        var expiry = GetInsuranceExpiryDate(startDate);
        return hasInsurance && expiry.HasValue && expiry.Value >= TehranToday;
    }

    /// <summary>
    /// Validates a 10-digit Iranian National Code (کد ملی) using the official Mod-11 checksum.
    /// </summary>
    public static bool IsValidIranianNationalCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var code = NormalizeDigits(raw.Trim()).Replace("-", string.Empty).Replace(" ", string.Empty);
        if (code.Length != 10 || !code.All(char.IsDigit))
        {
            return false;
        }

        // Reject trivial repeated digits (0000000000 .. 9999999999)
        if (code.Distinct().Count() == 1)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (code[i] - '0') * (10 - i);
        }

        var remainder = sum % 11;
        var checkDigit = code[9] - '0';
        return remainder < 2 ? checkDigit == remainder : checkDigit == 11 - remainder;
    }

    public static string ToPersianDate(DateTime dateTime)
    {
        var year = Calendar.GetYear(dateTime);
        var month = Calendar.GetMonth(dateTime);
        var day = Calendar.GetDayOfMonth(dateTime);
        return $"{year:0000}/{month:00}/{day:00}";
    }

    public static string ToPersianDateTime(DateTime dateTime)
    {
        return $"{ToPersianDate(dateTime)} {dateTime:HH:mm}";
    }

    public static string GetPersianDayName(DateTime dateTime)
    {
        return PersianWeekDays[(int)dateTime.DayOfWeek];
    }

    public static bool TryParsePersianDate(string? persianDate, out DateTime gregorianDate)
    {
        gregorianDate = default;
        if (string.IsNullOrWhiteSpace(persianDate))
        {
            return false;
        }

        var normalized = NormalizeDigits(persianDate.Trim()).Replace('-', '/');
        var datePart = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var parts = datePart.Split('/');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day))
        {
            return false;
        }

        if (year < 1300 || year > 1500 || month < 1 || month > 12 || day < 1 || day > 31)
        {
            return false;
        }

        try
        {
            gregorianDate = Calendar.ToDateTime(year, month, day, 0, 0, 0, 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var chars = input.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (chars[i] - '\u06F0')),
                >= '\u0660' and <= '\u0669' => (char)('0' + (chars[i] - '\u0660')),
                _ => chars[i]
            };
        }

        return new string(chars);
    }

    public static string ToPersianDigits(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var chars = input.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '0' and <= '9')
            {
                chars[i] = (char)('\u06F0' + (chars[i] - '0'));
            }
        }

        return new string(chars);
    }

    /// <summary>
    /// Normalizes Arabic Yeh/Kaf variants to standard Persian (ی / ک), normalizes digits to ASCII,
    /// and collapses extraneous whitespace so searches match regardless of keyboard layout.
    /// </summary>
    public static string NormalizePersianText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var normalizedDigits = NormalizeDigits(input.Trim());
        var chars = normalizedDigits.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                '\u064A' or '\u0649' or '\u06D2' => '\u06CC', // ي / ى / ے -> ی
                '\u0643' => '\u06A9',                         // ك -> ک
                _ => chars[i]
            };
        }

        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static string ToArabicLegacyVariant(string normalizedPersian)
    {
        if (string.IsNullOrEmpty(normalizedPersian))
        {
            return normalizedPersian;
        }

        return normalizedPersian
            .Replace('\u06CC', '\u064A') // ی -> ي
            .Replace('\u06A9', '\u0643'); // ک -> ك
    }
}
