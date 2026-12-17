using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The values of a report (<see cref="IReportValues"/>): the text of the elements of the sections and the keys of the images, from the rows that
/// are in order, the parameters and the options. What the contract says of a value that is wrong is done here: a warning for a column that the data
/// does not have, a parameter that is not given and a value that is not a number, and an error of the data for a value or a sum that a decimal does
/// not hold.
/// </summary>
internal sealed class ReportValues : IReportValues
{
    private readonly SortedRows _rows;
    private readonly ReportOptions _options;
    private readonly WarningCollector _warnings;
    private readonly CultureInfo _culture;

    // The format of an element with what it leaves out taken from the default format, kept for each format that is met. A count has formats of its
    // own: it takes no decimals from the default format.
    private readonly Dictionary<ReportFormat, ReportFormat> _formats = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ReportFormat, ReportFormat> _countFormats = new(ReferenceEqualityComparer.Instance);
    private ReportFormat? _defaultOnly;
    private ReportFormat? _countDefaultOnly;

    // The result of a sum or a count of a column over a range is worked out once, whatever the number of the elements that ask for it.
    private readonly Dictionary<(string Column, AggregateFunction Function, int First, int Last), Total> _totals = [];

    // A path and a range whose values that are not numbers are told already.
    private readonly HashSet<(string Path, int First, int Last)> _told = [];

    private readonly record struct Total(decimal? Sum, int Count, int Skipped);

    /// <summary>The number of the times that the rows of a range were read for a total (the tests tell that a total is worked out once).</summary>
    internal int Scans { get; private set; }

    /// <summary>Makes the values of a report.</summary>
    /// <param name="rows">The rows that are in order.</param>
    /// <param name="options">The options: the culture, the parameters, the default format and the formatter.</param>
    /// <param name="warnings">Where what is not right with a value is told.</param>
    internal ReportValues(SortedRows rows, ReportOptions options, WarningCollector warnings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(warnings);
        _rows = rows;
        _options = options;
        _warnings = warnings;
        _culture = options.Culture ?? CultureInfo.InvariantCulture;
    }

    /// <inheritdoc />
    public string GetText(ReportTextElement element, string path, int valueRow, int firstRow, int lastRow)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(path);
        switch (element)
        {
            case StaticTextElement text:
                return text.Text;
            case ColumnElement column:
                return ColumnText(column, path, valueRow);
            case ParameterElement parameter:
                return ParameterText(parameter, path);
            case AggregateElement aggregate:
                return AggregateText(aggregate, path, firstRow, lastRow);
            default:
                throw new InvalidOperationException(
                    "The text of an element that counts the pages is made when the pages are counted, and is not asked of the values.");
        }
    }

    /// <inheritdoc />
    public string? GetImageKey(ImageElement element, string path, int valueRow)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(path);
        if (element.Key is not null)
        {
            return element.Key;
        }

        if (element.Column is not { } column)
        {
            return null;
        }

        if (!_rows.HasColumn(column))
        {
            _warnings.Add(ReportWarningKind.MissingColumn, path, column);
            return null;
        }

        return CellOf(column, valueRow) is { } value ? ValueFormatter.Key(value) : null;
    }

    // The value of a column in a row: null for none (no row, an empty value).
    private object? CellOf(string column, int row) => row >= 0 && row < _rows.Count ? _rows.Value(row, column) : null;

    private string ColumnText(ColumnElement element, string path, int valueRow)
    {
        if (!_rows.HasColumn(element.Column))
        {
            _warnings.Add(ReportWarningKind.MissingColumn, path, element.Column);
            return string.Empty;
        }

        return Text(ReportValueSource.Column, element.Column, null, CellOf(element.Column, valueRow), element.Format);
    }

    private string ParameterText(ParameterElement element, string path)
    {
        if (!_options.Parameters.TryGetValue(element.Name, out var value))
        {
            _warnings.Add(ReportWarningKind.MissingParameter, path, element.Name);
            return string.Empty;
        }

        return Text(ReportValueSource.Parameter, element.Name, null, value is DBNull ? null : value, element.Format);
    }

    private string AggregateText(AggregateElement element, string path, int firstRow, int lastRow)
    {
        // The range, as rows that there are: a range that is empty, or has no row, is a range of no rows.
        var first = Math.Max(firstRow, 0);
        var last = Math.Min(lastRow, _rows.Count - 1);
        var count = element.Function == AggregateFunction.Count;
        if (count && element.Column is null)
        {
            return Text(ReportValueSource.Aggregate, null, element.Function, Math.Max(0, last - first + 1), element.Format, isCount: true);
        }

        if (element.Column is not { } column)
        {
            return string.Empty;
        }

        if (!_rows.HasColumn(column))
        {
            _warnings.Add(ReportWarningKind.MissingColumn, path, column);

            // The count of nothing is the number 0 and is written as a count is, with the decimals of its element; the formatter is not asked, as
            // it is not for any value of a column that is missing.
            return count ? ValueFormatter.Write(0, Merged(element.Format, isCount: true), _culture) : string.Empty;
        }

        var total = TotalOf(column, element.Function, path, first, last);
        object? value = count ? total.Count : (object?)total.Sum;
        return Text(ReportValueSource.Aggregate, column, element.Function, value, element.Format, count);
    }

    // The sum or the count of a column over a range: once for each column, function and range, with the values that are not numbers told once for
    // each path and range (the sum of a footer is asked for by each page that shows it, and by each element that names it).
    private Total TotalOf(string column, AggregateFunction function, string path, int first, int last)
    {
        var key = (column, function, first, last);
        var telling = _told.Add((path, first, last));
        if (_totals.TryGetValue(key, out var known))
        {
            if (telling)
            {
                Tell(path, column, known.Skipped);
            }

            return known;
        }

        Scans++;
        decimal sum = 0;
        var numbers = 0;
        var count = 0;
        var skipped = 0;
        for (var row = first; row <= last; row++)
        {
            var value = _rows.Value(row, column);
            if (value is null)
            {
                continue;
            }

            count++;
            if (function != AggregateFunction.Sum)
            {
                continue;
            }

            switch (NumberOf(value, out var number))
            {
                case Kind.NotANumber:
                    skipped++;
                    if (telling)
                    {
                        Tell(path, column, 1);
                    }

                    break;
                case Kind.TooLarge:
                    // The value is not in the message, and the row is told by its place in the data, as the application gave it.
                    var place = _rows.DataIndex(row);
                    throw new ReportDataException(
                        string.Create(CultureInfo.InvariantCulture, $"A value in row {place} of the column '{column}' is too large to be added."),
                        place,
                        column);
                default:
                    try
                    {
                        sum = checked(sum + number);
                    }
                    catch (OverflowException)
                    {
                        throw new ReportDataException($"The sum of the column '{column}' is too large.", null, column);
                    }

                    numbers++;
                    break;
            }
        }

        var total = new Total(numbers > 0 ? sum : null, count, skipped);
        _totals.Add(key, total);
        return total;
    }

    private void Tell(string path, string column, int times)
    {
        for (var i = 0; i < times; i++)
        {
            _warnings.Add(ReportWarningKind.NotANumber, path, column);
        }
    }

    private enum Kind
    {
        Number,
        NotANumber,
        TooLarge,
    }

    // What a value is to a sum: a number that is added, a value that is not a number (a text, a date, NaN and an infinity are not), or a finite
    // number that no decimal holds.
    private static Kind NumberOf(object value, out decimal number)
    {
        number = 0m;
        if (!DataNumber.TryRead(value, out var rank, out var exact, out var large) || rank == NumberRank.NotANumber)
        {
            return Kind.NotANumber;
        }

        if (rank == NumberRank.Decimal)
        {
            number = exact;
            return Kind.Number;
        }

        var infinite = value is double or float or Half && double.IsInfinity(large);
        return infinite ? Kind.NotANumber : Kind.TooLarge;
    }

    // The text of a value that is asked for: the formatter of the application first, and the format if it gives nothing.
    private string Text(
        ReportValueSource source,
        string? name,
        AggregateFunction? function,
        object? value,
        ReportFormat? elementFormat,
        bool isCount = false)
    {
        var format = Merged(elementFormat, isCount);
        if (_options.Formatter is { } formatter && formatter(new ReportValue(source, name, function, value, format)) is { } text)
        {
            return text;
        }

        return ValueFormatter.Write(value, format, _culture);
    }

    // The format of an element, field by field, with what it does not give taken from the default format. A count is a whole number, and the
    // decimals that the default format gives are meant for amounts: they are not taken for a count.
    private ReportFormat Merged(ReportFormat? element, bool isCount)
    {
        if (element is null)
        {
            return isCount ? _countDefaultOnly ??= Merge(null, isCount) : _defaultOnly ??= Merge(null, isCount);
        }

        var formats = isCount ? _countFormats : _formats;
        if (!formats.TryGetValue(element, out var merged))
        {
            merged = Merge(element, isCount);
            formats.Add(element, merged);
        }

        return merged;
    }

    private ReportFormat Merge(ReportFormat? element, bool isCount)
    {
        var fallback = _options.DefaultFormat;
        return new ReportFormat
        {
            Decimals = isCount ? element?.Decimals : element?.Decimals ?? fallback.Decimals,
            UseGrouping = element?.UseGrouping ?? fallback.UseGrouping,
            DatePattern = element?.DatePattern ?? fallback.DatePattern,
        };
    }
}
