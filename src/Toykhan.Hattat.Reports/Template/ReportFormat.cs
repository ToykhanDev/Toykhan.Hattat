using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// How a number or a date is written. A field that is not given (null) is taken from <see cref="ReportOptions.DefaultFormat"/>, and a field
/// that is not given there either leaves the value as it is: a number is written with its own digits and without a separator of
/// thousands, a date with the short pattern of the culture of the report, without the time.
/// </summary>
public sealed record ReportFormat
{
    /// <summary>The digits after the decimal separator of a number: 0 to 10.</summary>
    public int? Decimals { get; init; }

    /// <summary>Whether the digits of a number are grouped in thousands, with the separator of the culture of the report.</summary>
    public bool? UseGrouping { get; init; }

    /// <summary>The pattern of a date, a standard or a custom format string of .NET. The text is not empty, and the pattern is one that .NET
    /// accepts.</summary>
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
                }
                catch (FormatException)
                {
                    problems.Add("Format.DatePattern is not a date pattern that .NET accepts.");
                }
            }
        }

        return problems;
    }
}
