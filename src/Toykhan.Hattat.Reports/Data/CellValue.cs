using System.Globalization;
using System.Numerics;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The class that a value of a cell is in. Values of different classes are put in this order (an empty value first, text last); the values of one
/// class are put in order by the rule of the class.
/// </summary>
internal enum CellClass : byte
{
    /// <summary>No value: null and <see cref="DBNull"/>. All the empty values are equal.</summary>
    Empty,

    /// <summary>A <see cref="bool"/>; false comes before true.</summary>
    Boolean,

    /// <summary>A number of any of the types of numbers (see <see cref="DataNumber"/>); the numbers are one kind whatever their type.</summary>
    Number,

    /// <summary>A <see cref="DateTime"/>, a <see cref="DateTimeOffset"/> or a <see cref="DateOnly"/>.</summary>
    Date,

    /// <summary>A <see cref="string"/>, and every other value as the text that it writes (invariant culture).</summary>
    Text,
}

/// <summary>Where a number is among the numbers: the numbers that a decimal can hold are in the middle, in the order of their digits.</summary>
internal enum NumberRank : byte
{
    /// <summary>NaN (of any floating point type): one value, before every number.</summary>
    NotANumber,

    /// <summary>A number that is less than the least decimal (a minus infinity is here).</summary>
    BelowDecimals,

    /// <summary>A number that a decimal holds; it is compared as a decimal.</summary>
    Decimal,

    /// <summary>A number that is more than the greatest decimal (a plus infinity is here).</summary>
    AboveDecimals,
}

/// <summary>
/// A value of a cell, read once into what the comparison needs, so that putting rows in order does not look at the type of a value again. A number
/// is one decimal if a decimal holds it (a floating point number by its shortest digits, not by the digits that its bits hold), and otherwise a
/// double beyond the decimals; so numbers of every type are put in order as one kind, and the order is transitive. The default value is an empty
/// value.
/// </summary>
internal readonly struct CellValue
{
    private readonly string? _text;

    private CellValue(CellClass cellClass, bool flag, NumberRank rank, decimal exact, double large, long ticks, string? text)
    {
        Class = cellClass;
        Flag = flag;
        Rank = rank;
        Exact = exact;
        Large = large;
        Ticks = ticks;
        _text = text;
    }

    /// <summary>The class of the value.</summary>
    internal CellClass Class { get; }

    /// <summary>The value of a <see cref="CellClass.Boolean"/>.</summary>
    internal bool Flag { get; }

    /// <summary>The place of a <see cref="CellClass.Number"/> among the numbers.</summary>
    internal NumberRank Rank { get; }

    /// <summary>The number, for the rank <see cref="NumberRank.Decimal"/>.</summary>
    internal decimal Exact { get; }

    /// <summary>The number as a double, for the ranks <see cref="NumberRank.BelowDecimals"/> and <see cref="NumberRank.AboveDecimals"/>.</summary>
    internal double Large { get; }

    /// <summary>The clock and the calendar of a <see cref="CellClass.Date"/>, as ticks; the kind and the offset are not in it.</summary>
    internal long Ticks { get; }

    /// <summary>The text of a <see cref="CellClass.Text"/>.</summary>
    internal string Text => _text ?? string.Empty;

    /// <summary>Reads a value of a cell.</summary>
    /// <param name="value">The value: null and <see cref="DBNull"/> are empty; a <see cref="bool"/>, a number of any type, a date, and text.</param>
    internal static CellValue Of(object? value)
    {
        switch (value)
        {
            case null or DBNull:
                return default;
            case string text:
                return new CellValue(CellClass.Text, false, default, 0m, 0, 0, text);
            case bool flag:
                return new CellValue(CellClass.Boolean, flag, default, 0m, 0, 0, null);
            case DateTime dateTime:
                return Date(dateTime.Ticks);
            case DateTimeOffset offset:
                // The date of the clock that the value has: 10:00 at +03:00 is 10:00, not 07:00.
                return Date(offset.DateTime.Ticks);
            case DateOnly date:
                return Date(date.DayNumber * TimeSpan.TicksPerDay);
        }

        return DataNumber.TryRead(value, out var rank, out var exact, out var large)
            ? new CellValue(CellClass.Number, false, rank, exact, large, 0, null)
            : new CellValue(CellClass.Text, false, default, 0m, 0, 0, DataText.Of(value));

        static CellValue Date(long ticks) => new(CellClass.Date, false, default, 0m, 0, ticks, null);
    }
}

/// <summary>
/// The numbers of a report: every integer type, <see cref="decimal"/> and the floating point types. A value of any of these types is one number,
/// and is read the same way for the order, the groups, the sums and the text that it is written as.
/// </summary>
internal static class DataNumber
{
    private static readonly BigInteger DecimalMin = new(decimal.MinValue);
    private static readonly BigInteger DecimalMax = new(decimal.MaxValue);
    private static readonly Int128 Int128DecimalMin = (Int128)decimal.MinValue;
    private static readonly Int128 Int128DecimalMax = (Int128)decimal.MaxValue;
    private static readonly UInt128 UInt128DecimalMax = (UInt128)decimal.MaxValue;

    /// <summary>Reads a value as a number, if its type is the type of a number.</summary>
    /// <param name="value">The value.</param>
    /// <param name="rank">Where the number is among the numbers.</param>
    /// <param name="exact">The number as a decimal, when <paramref name="rank"/> is <see cref="NumberRank.Decimal"/>; otherwise 0.</param>
    /// <param name="large">The number as a double, when it is beyond the decimals; otherwise 0.</param>
    /// <returns>false if the value is not of the type of a number (a <see cref="char"/> and an enumeration are not: they are text).</returns>
    internal static bool TryRead(object value, out NumberRank rank, out decimal exact, out double large)
    {
        rank = NumberRank.Decimal;
        exact = 0m;
        large = 0;
        switch (value)
        {
            case int number:
                exact = number;
                return true;
            case long number:
                exact = number;
                return true;
            case decimal number:
                exact = number;
                return true;
            case short number:
                exact = number;
                return true;
            case byte number:
                exact = number;
                return true;
            case sbyte number:
                exact = number;
                return true;
            case ushort number:
                exact = number;
                return true;
            case uint number:
                exact = number;
                return true;
            case ulong number:
                exact = number;
                return true;
            case nint number:
                exact = (long)number;
                return true;
            case nuint number:
                exact = (ulong)number;
                return true;
            case double number:
                return FromFloatingPoint(number, number.ToString("R", CultureInfo.InvariantCulture), out rank, out exact, out large);
            case float number:
                return FromFloatingPoint((double)number, number.ToString("R", CultureInfo.InvariantCulture), out rank, out exact, out large);
            case Half number:
                return FromFloatingPoint((double)number, number.ToString("R", CultureInfo.InvariantCulture), out rank, out exact, out large);
            case Int128 number:
                if (number >= Int128DecimalMin && number <= Int128DecimalMax)
                {
                    exact = (decimal)number;
                }
                else
                {
                    rank = number < 0 ? NumberRank.BelowDecimals : NumberRank.AboveDecimals;
                    large = Nearest(number.ToString(CultureInfo.InvariantCulture));
                }

                return true;
            case UInt128 number:
                if (number <= UInt128DecimalMax)
                {
                    exact = (decimal)number;
                }
                else
                {
                    rank = NumberRank.AboveDecimals;
                    large = Nearest(number.ToString(CultureInfo.InvariantCulture));
                }

                return true;
            case BigInteger number:
                if (number >= DecimalMin && number <= DecimalMax)
                {
                    exact = (decimal)number;
                }
                else
                {
                    rank = number.Sign < 0 ? NumberRank.BelowDecimals : NumberRank.AboveDecimals;
                    large = Nearest(number.ToString(CultureInfo.InvariantCulture));
                }

                return true;
            default:
                return false;
        }
    }

    // The double that is nearest to a whole number, from its digits. The conversions of .NET do not agree: that of a BigInteger cuts the digits
    // that do not fit, and those of an Int128 and a UInt128 cut or round to the nearest by the version of .NET, so the same number would be two
    // doubles. The parsing of the digits rounds to the nearest everywhere, so a number is one double whatever its type and the runtime.
    private static double Nearest(string digits) => double.Parse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    // A floating point number is the decimal that its shortest digits make, and not the decimal that the conversion of .NET makes (which keeps 15
    // digits): 0.1 + 0.2 is 0.30000000000000004, and 0.1f is 0.1. A number that has no decimal (more than a decimal holds) is beyond the decimals, in
    // the order of the double of its digits; one that has more than 28 digits after the point is rounded to 28 (6E-29 is
    // 0.0000000000000000000000000001 and 5E-29 is 0).
    private static bool FromFloatingPoint(double approximate, string shortest, out NumberRank rank, out decimal exact, out double large)
    {
        exact = 0m;
        large = 0;
        if (double.IsNaN(approximate))
        {
            rank = NumberRank.NotANumber;
            return true;
        }

        if (!double.IsInfinity(approximate) && decimal.TryParse(shortest, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            rank = NumberRank.Decimal;
            exact = parsed;
            return true;
        }

        // Beyond the decimals the number is the double of its shortest digits too: a float of 1E+30 is the double 1E+30 that its text says, and
        // not the 1.0000000150474662E+30 that its bits hold, so that a float, a double and a whole number that are written the same are one number.
        rank = approximate < 0 ? NumberRank.BelowDecimals : NumberRank.AboveDecimals;
        large = double.IsInfinity(approximate) ? approximate : double.Parse(shortest, NumberStyles.Float, CultureInfo.InvariantCulture);
        return true;
    }
}

/// <summary>The text of a value that is not text: written the same way whatever the culture of the machine.</summary>
internal static class DataText
{
    /// <summary>
    /// The text of a value: a string as it is, a time of the day with its seconds when it has any, a value that the invariant culture can format, and
    /// any other by its own text.
    /// </summary>
    /// <param name="value">The value; not null.</param>
    internal static string Of(object value) => value switch
    {
        string text => text,

        // 10:30 when the seconds and their fraction are zero, and else 10:30:45 with the fraction that it has and no zero at its end: the text of a
        // time of .NET has no seconds, so two times that differ by a second would be one value. The texts are in the order of the clock.
        TimeOnly time => time.Ticks % TimeSpan.TicksPerMinute == 0
            ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
            : time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
        _ => value.ToString() ?? string.Empty,
    };
}
