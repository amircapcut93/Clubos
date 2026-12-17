using System.Globalization;

namespace ClubOS.Core.Utilities;

public static class PersianDateHelper
{
    private static readonly PersianCalendar Calendar = new();
    private static readonly TimeZoneInfo TehranTimeZone = ResolveTehranTimeZone();

    private static readonly string[] PersianWeekDays =
    [
        "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"
    ];

    private static TimeZoneInfo ResolveTehranTimeZone()
    {
        foreach (var id in new[] { "Iran Standard Time", "Asia/Tehran" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("TehranFixed", TimeSpan.FromHours(3.5), "Iran Standard Time", "Iran Standard Time");
    }

    public static DateTime TehranNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TehranTimeZone);

    public static DateTime TehranToday => TehranNow.Date;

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

    public static DateTime? GetInsuranceExpiryDate(DateTime? startDate) =>
        startDate.HasValue ? startDate.Value.Date.AddYears(1) : null;

    public static bool IsInsuranceValid(bool hasInsurance, DateTime? startDate) =>
        hasInsurance && startDate.HasValue && startDate.Value.Date.AddYears(1) >= TehranToday;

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
