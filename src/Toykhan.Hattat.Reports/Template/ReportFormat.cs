using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// How a number or a date is written. A field that is not given (null) is taken from <see cref="ReportOptions.DefaultFormat"/>, and a field
/// that is not given there either leaves the value as it is: a number is written with its own digits (never with an exponent when a decimal
/// holds it, and 1.50 is "1.5") and without a separator of thousands, a date with the short pattern of the culture of the report, without the time.
/// </summary>
public sealed record ReportFormat
{
    /// <summary>
    /// The digits after the decimal separator of a number: 0 to 10. A count is a whole number and takes no decimals from
    /// <see cref="ReportOptions.DefaultFormat"/>: its decimals are those that the format of its element gives.
    /// </summary>
    public int? Decimals { get; init; }

    /// <summary>Whether the digits of a number are grouped in thousands, with the separator of the culture of the report.</summary>
    public bool? UseGrouping { get; init; }

    /// <summary>
    /// The pattern of a date, a standard or a custom format string of .NET. The text is not empty, and the pattern is one that .NET accepts. A
    /// pattern that reads the time zone of the machine is not: the standard pattern <c>U</c> and the custom specifier <c>z</c> (outside quotes) would
    /// write the same date in two ways on two machines. A date is written as it is, with no zone and no conversion: a point in time (a
    /// <see cref="DateTimeOffset"/>) is written with its own clock reading, and a date without a time (a <see cref="DateOnly"/>) with the time 00:00.
    /// </summary>
    public string? DatePattern { get; init; }
}

// The rules of a format that the check of a template and the check of the options of a report share.
internal static class ReportFormatRules
{
    internal const int MaxDecimals = 10;

    // The date that a pattern is tried with. A pattern is tried with the invariant culture, so that the thread of the caller makes no difference.
    private static readonly DateTime SampleDate = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Unspecified);

    /// <summary>Everything that is wrong with a format, in the order of its fields; empty when it is right.</summary>
    internal static IReadOnlyList<string> Problems(ReportFormat format)
    {
        var problems = new List<string>();
        if (format.Decimals is { } decimals && (decimals < 0 || decimals > MaxDecimals))
        {
            problems.Add("Format.Decimals is not from 0 to 10.");
        }

        if (format.DatePattern is { } pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                problems.Add("Format.DatePattern is empty.");
            }
            else
            {
                try
                {
                    _ = SampleDate.ToString(pattern, CultureInfo.InvariantCulture);
                    if (ReadsTheTimeZone(pattern))
                    {
                        problems.Add("Format.DatePattern reads the time zone of the machine ('U' or 'z'), which a report does not.");
                    }
                }
                catch (FormatException)
                {
                    problems.Add("Format.DatePattern is not a date pattern that .NET accepts.");
                }
            }
        }

        return problems;
    }

    // Whether a pattern is the standard pattern 'U' (the date in the universal time of the machine's zone) or has the custom specifier 'z' (the
    // offset of the zone of the machine) outside of quotes. The text in quotes and the character after a backslash are not specifiers, as .NET reads
    // them; a single character is a standard pattern, and a longer pattern is a custom one.
    private static bool ReadsTheTimeZone(string pattern)
    {
        if (pattern.Length == 1)
        {
            return pattern[0] == 'U';
        }

        for (var i = 0; i < pattern.Length; i++)
        {
            switch (pattern[i])
            {
                case '\\':
                    i++;
                    break;
                case '\'' or '"':
                    var quote = pattern[i];
                    for (i++; i < pattern.Length && pattern[i] != quote; i++)
                    {
                        if (pattern[i] == '\\')
                        {
                            i++;
                        }
                    }

                    break;
                case 'z':
                    return true;
            }
        }

        return false;
    }
}
