using System.Globalization;
using Toykhan.Hattat.Reports;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// The smallest <see cref="IReportValues"/> that keeps to what the contract says of the values that are wrong: an executable form of the text of the
/// interface, for the tests of the contract and as the standard that the real object is read against. It has no default format, no grouping and no
/// formatter, and a number is written with the invariant culture; the one format that it knows is the decimals that the element of a count gives
/// (a count takes none from a default format). What it has is what the contract is about: the rows, the parameters, the sum and the count over a
/// range, and the warnings with their counts. The rows are in the order in which the layout asks for them; <c>dataOrder</c> gives, for each of
/// them, its place in the data as the application gave it (the error of a value says that place, not the one of the row among the rows that
/// were put in order), and is the order itself when it is not given.
/// </summary>
internal sealed class ReferenceValues(
    IReadOnlyDictionary<string, object?[]> columns,
    IReadOnlyDictionary<string, string> parameters,
    int rowCount,
    WarningCollector warnings,
    IReadOnlyList<int>? dataOrder = null) : IReportValues
{
    // A sum is worked out once for a path and a range, so that what is not a number in it is a warning once.
    private readonly Dictionary<(string Path, int First, int Last), string> _sums = [];

    public string GetText(ReportTextElement element, string path, int valueRow, int firstRow, int lastRow)
    {
        switch (element)
        {
            case StaticTextElement text:
                return text.Text;
            case ColumnElement column:
                return Value(column.Column, path, valueRow) is { } value ? Write(value) : string.Empty;
            case ParameterElement parameter:
                if (!parameters.TryGetValue(parameter.Name, out var given))
                {
                    warnings.Add(ReportWarningKind.MissingParameter, path, parameter.Name);
                    return string.Empty;
                }

                return given;
            case AggregateElement aggregate:
                return Aggregate(aggregate, path, firstRow, lastRow);
            default:
                throw new InvalidOperationException("The layout does not ask for the text of this element.");
        }
    }

    public string? GetImageKey(ImageElement element, string path, int valueRow)
    {
        if (element.Key is not null)
        {
            return element.Key;
        }

        return element.Column is null || Value(element.Column, path, valueRow) is not { } value ? null : Write(value);
    }

    // A value as it is written without a format, with the invariant culture. A decimal is written with the digits of its value, not of its scale
    // (1.50 is "1.5"); a floating point number is the decimal of its shortest digits, which has no exponent (1E+20 is "100000000000000000000"), and
    // is written with its shortest digits and an exponent only when it does not fit a decimal; a negative zero is "0"; a date is read as a clock and
    // a calendar (the offset of a DateTimeOffset is not applied) and is written with the short pattern and without the time.
    private static string Write(object value) => value switch
    {
        decimal number => (number / 1.0000000000000000000000000000m).ToString(null, CultureInfo.InvariantCulture),
        double number => WriteShortest(number.ToString("R", CultureInfo.InvariantCulture)),
        float number => WriteShortest(number.ToString("R", CultureInfo.InvariantCulture)),
        Half number => WriteShortest(number.ToString("R", CultureInfo.InvariantCulture)),
        DateTime date => date.ToString("d", CultureInfo.InvariantCulture),
        DateTimeOffset date => date.DateTime.ToString("d", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("d", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    // The shortest digits of a floating point number that read back as the same number, as the decimal that they are if one holds them, and else
    // as they are: with an exponent (1E+300), or NaN and an infinity.
    private static string WriteShortest(string digits) => decimal.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
        ? Write(number)
        : digits;

    // A count is a whole number, written with as many zeros after the point as the decimals of its element say, and none if it says none (the
    // reference has no default format to take decimals from, and a count would not take them from it).
    private static string WriteCount(int count, AggregateElement element)
    {
        var whole = count.ToString(CultureInfo.InvariantCulture);
        return element.Format?.Decimals is > 0 and var decimals ? whole + "." + new string('0', decimals) : whole;
    }

    private int PlaceInData(int row) => dataOrder is null ? row : dataOrder[row];

    // Empty is null and DBNull and nothing else: an empty string is a text.
    private static bool IsEmpty(object? value) => value is null || value is DBNull;

    // A number: any integer type, decimal, double, float and Half; NaN and an infinity are not numbers.
    private static bool TryNumber(object value, out decimal number)
    {
        number = 0;
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return true;
            case nint native:
                number = native;
                return true;
            case nuint native:
                number = native;
                return true;
            case Int128 big:
                number = (decimal)big;
                return true;
            case UInt128 big:
                number = (decimal)big;
                return true;
            case System.Numerics.BigInteger big:
                number = (decimal)big;
                return true;
            case double real when double.IsFinite(real):
                number = Shortest(real.ToString("R", CultureInfo.InvariantCulture));
                return true;
            case float real when float.IsFinite(real):
                number = Shortest(real.ToString("R", CultureInfo.InvariantCulture));
                return true;
            case Half real when Half.IsFinite(real):
                number = Shortest(real.ToString("R", CultureInfo.InvariantCulture));
                return true;
            default:
                return false;
        }
    }

    // The decimal of the shortest digits of a floating point number (not the conversion of .NET, which keeps 15 digits). A finite number that is
    // too large for a decimal is an OverflowException, as it is for an integer; one that is too small is 0.
    private static decimal Shortest(string digits) => decimal.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
        ? number
        : throw new OverflowException("The number does not fit a decimal.");

    // The value of a column in a row: null for none (no row, an empty value) and a warning for a column that the data does not have.
    private object? Value(string column, string path, int row)
    {
        if (!columns.TryGetValue(column, out var values))
        {
            warnings.Add(ReportWarningKind.MissingColumn, path, column);
            return null;
        }

        return row >= 0 && row < rowCount && !IsEmpty(values[row]) ? values[row] : null;
    }

    private string Aggregate(AggregateElement aggregate, string path, int firstRow, int lastRow)
    {
        var rows = Math.Max(0, lastRow - firstRow + 1);
        if (aggregate.Function == AggregateFunction.Count && aggregate.Column is null)
        {
            return WriteCount(rows, aggregate);
        }

        if (aggregate.Column is not { } name)
        {
            return string.Empty;
        }

        if (!columns.TryGetValue(name, out var values))
        {
            warnings.Add(ReportWarningKind.MissingColumn, path, name);
            return aggregate.Function == AggregateFunction.Count ? WriteCount(0, aggregate) : string.Empty;
        }

        var range = Enumerable.Range(firstRow, rows)
            .Where(row => row >= 0 && row < rowCount && !IsEmpty(values[row]))
            .ToArray();
        if (aggregate.Function == AggregateFunction.Count)
        {
            return WriteCount(range.Length, aggregate);
        }

        if (_sums.TryGetValue((path, firstRow, lastRow), out var known))
        {
            return known;
        }

        decimal sum = 0;
        var any = false;
        foreach (var row in range)
        {
            // A value that is a number but does not fit in a decimal, and a sum that does not, are errors of the data: the column and the row are in
            // the message, and the value is not.
            bool isNumber;
            decimal number;
            try
            {
                isNumber = TryNumber(values[row]!, out number);
            }
            catch (OverflowException)
            {
                var place = PlaceInData(row);
                throw new ReportDataException(
                    $"A value in row {place.ToString(CultureInfo.InvariantCulture)} of the column '{name}' is too large to be added.", place, name);
            }

            if (!isNumber)
            {
                warnings.Add(ReportWarningKind.NotANumber, path, name);
                continue;
            }

            try
            {
                sum += number;
            }
            catch (OverflowException)
            {
                throw new ReportDataException($"The sum of the column '{name}' is too large.", null, name);
            }

            any = true;
        }

        var text = any ? Write(sum) : string.Empty;
        _sums.Add((path, firstRow, lastRow), text);
        return text;
    }
}
