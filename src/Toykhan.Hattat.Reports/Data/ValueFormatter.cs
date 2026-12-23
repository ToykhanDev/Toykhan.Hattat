using System.Globalization;
using System.Numerics;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// Writes a value of a cell, a parameter or an aggregate as the text that is printed, with the format and the culture that it is given and with no
/// other source: the culture of the machine and of the thread is never read, so a value is the same text on every machine.
/// </summary>
/// <remarks>
/// <para>
/// <b>Numbers.</b> A number of any type is written through the decimal that it is (<see cref="DataNumber"/>): with
/// <see cref="ReportFormat.Decimals"/> it is rounded to that many digits, away from zero at the middle; without it the value is written with its
/// own digits (1.50 is "1.5") and never with an exponent. A number that no decimal holds is written with all its digits if it is a whole
/// number of an integer type, and a floating point number is written with its shortest digits, which have an exponent when it is large
/// ("1E+300"), or without one if <c>Decimals</c> is given. <see cref="ReportFormat.UseGrouping"/> uses the groups of digits that the culture
/// has. Zero has no sign. NaN and the infinities are written with the symbols of the culture.
/// </para>
/// <para>
/// <b>Dates.</b> A date is its clock and its calendar, with no offset and no zone, written with the pattern, or with the short date pattern, in the
/// calendar of the culture. A date that this calendar does not have (the Persian calendar begins in the year 622, the Umm al-Qura calendar ends
/// in 2077, and a day that the era data of the system does not cover: on some systems the days of the Japanese calendar before 1868-10-23) is
/// written with the same pattern in the Gregorian calendar and the invariant culture, and is never an error.
/// </para>
/// <para><b>Other values.</b> A text is as it is, a boolean is "True" or "False", and any other value is its text in the invariant culture. No
/// format of a number or of a date is applied to them.</para>
/// </remarks>
internal static class ValueFormatter
{
    private const decimal TrimZeros = 1.0000000000000000000000000000m;

    /// <summary>Writes a value.</summary>
    /// <param name="value">The value; null is the empty text.</param>
    /// <param name="format">The format, with every field that is to be used given or null.</param>
    /// <param name="culture">The culture of the separators and of the patterns.</param>
    internal static string Write(object? value, ReportFormat format, CultureInfo culture)
    {
        switch (value)
        {
            case null or DBNull:
                return string.Empty;
            case string text:
                return text;
            case bool flag:
                return flag ? "True" : "False";
            case DateTime dateTime:
                return WriteDate(dateTime.Ticks, format, culture);
            case DateTimeOffset offset:
                return WriteDate(offset.DateTime.Ticks, format, culture);
            case DateOnly date:
                return WriteDate(date.DayNumber * TimeSpan.TicksPerDay, format, culture);
        }

        return DataNumber.TryRead(value, out var rank, out var exact, out var large)
            ? WriteNumber(value, rank, exact, large, format, culture)
            : DataText.Of(value);
    }

    /// <summary>Writes a value as the key of an image: as a value is written that has no format, with the invariant culture.</summary>
    /// <param name="value">The value; not null.</param>
    internal static string Key(object value) => Write(value, new ReportFormat(), CultureInfo.InvariantCulture);

    private static string WriteDate(long ticks, ReportFormat format, CultureInfo culture)
    {
        var date = new DateTime(ticks, DateTimeKind.Unspecified);

        // A calendar does not have every date (the Persian one begins in the year 622, the Umm al-Qura one ends in 2077), and .NET throws for one
        // that it has not, with the ticks of the date in the message. The same pattern is written in the Gregorian calendar of the invariant culture
        // then, so that a date of the data never stops a report.
        var calendar = culture.DateTimeFormat.Calendar;
        var pattern = format.DatePattern ?? "d";
        if (date < calendar.MinSupportedDateTime || date > calendar.MaxSupportedDateTime)
        {
            return date.ToString(pattern, CultureInfo.InvariantCulture);
        }

        try
        {
            return date.ToString(pattern, culture);
        }
        catch (ArgumentException)
        {
            // The range that a calendar says is wider than what it can write: the Japanese calendar begins on 1868-09-08 but its first era on
            // 1868-10-23, and on a system whose ICU has no era for a day between, .NET throws for it. A pattern that is not valid is a
            // FormatException and not an ArgumentException, so what is refused here is the date.
            return date.ToString(pattern, CultureInfo.InvariantCulture);
        }
    }

    private static string WriteNumber(object value, NumberRank rank, decimal exact, double large, ReportFormat format, CultureInfo culture)
    {
        var numbers = culture.NumberFormat;
        switch (rank)
        {
            case NumberRank.NotANumber:
                return numbers.NaNSymbol;
            case NumberRank.Decimal:
                return WriteDecimal(exact, format, culture);
        }

        // A number beyond the decimals. A floating point number has its shortest digits; an integer type has all its digits.
        switch (value)
        {
            case double or float or Half:
                if (double.IsInfinity(large))
                {
                    return large < 0 ? numbers.NegativeInfinitySymbol : numbers.PositiveInfinitySymbol;
                }

                var shortest = value switch
                {
                    double number => number.ToString("R", CultureInfo.InvariantCulture),
                    float number => number.ToString("R", CultureInfo.InvariantCulture),
                    _ => ((Half)value).ToString("R", CultureInfo.InvariantCulture),
                };
                if (format.Decimals is null)
                {
                    return value switch
                    {
                        double number => number.ToString("R", culture),
                        float number => number.ToString("R", culture),
                        _ => ((Half)value).ToString("R", culture),
                    };
                }

                // The digits that .NET gives, without the exponent: a number that no decimal holds has no digits after the point.
                return WriteBig(BigInteger.Parse(shortest, NumberStyles.Float, CultureInfo.InvariantCulture), format, culture);
            case Int128 number:
                return WriteBig(number, format, culture);
            case UInt128 number:
                return WriteBig(number, format, culture);
            default:
                return WriteBig((BigInteger)value, format, culture);
        }
    }

    private static string WriteDecimal(decimal number, ReportFormat format, CultureInfo culture)
    {
        int digits;
        if (format.Decimals is { } decimals)
        {
            number = Math.Round(number, decimals, MidpointRounding.AwayFromZero);
            digits = decimals;
        }
        else
        {
            // The digits of the value, not of its scale: 1.50 is "1.5".
            digits = (decimal.GetBits(number / TrimZeros)[3] >> 16) & 0xFF;
        }

        return number.ToString(Pattern(format, digits), culture);
    }

    private static string WriteBig(BigInteger number, ReportFormat format, CultureInfo culture) =>
        number.ToString(Pattern(format, format.Decimals ?? 0), culture);

    // The standard format string of a number: grouped (N) or not (F), with a count of digits after the separator.
    private static string Pattern(ReportFormat format, int digits) =>
        (format.UseGrouping == true ? "N" : "F") + digits.ToString(CultureInfo.InvariantCulture);
}
