using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The rows of a report, read once and put in order by the keys of the groups and then by the keys of the sorting, with the place where each group
/// starts. A row of the data is copied when it is read, so the values do not change if the source uses one list again for the next row.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The values of a key are put in order by <see cref="CellComparer"/> (descending if the key says so). Rows that are equal by every key
/// stay in the order in which the data gave them, and a text that the comparer of the application calls equal to another is equal for that key: the
/// next key goes on, and the group is not split.
/// </para>
/// <para>
/// <b>Groups.</b> A group of a level starts at a row whose key of that level, or of a level above it, is not equal to that of the row before. Row 0
/// starts every group.
/// </para>
/// </remarks>
internal sealed class SortedRows
{
    private readonly Dictionary<string, int> _columns;
    private readonly object?[][] _rows;
    private readonly int[] _order;
    private readonly byte[] _change;

    private SortedRows(Dictionary<string, int> columns, object?[][] rows, int[] order, byte[] change)
    {
        _columns = columns;
        _rows = rows;
        _order = order;
        _change = change;
    }

    /// <summary>The number of the rows.</summary>
    internal int Count => _order.Length;

    /// <summary>Reads the rows of the data once, and puts them in order.</summary>
    /// <param name="data">The data. Its rows are read once, here.</param>
    /// <param name="template">The template: its groups and its sorting are the keys.</param>
    /// <param name="options">The options: the comparer of the texts.</param>
    /// <param name="warnings">Where a key that names a column that the data does not have is told, once for each place that names it, before the
    /// first row is read.</param>
    /// <param name="token">The token that stops the reading; it is looked at for each row that is read and for each part that is put in
    /// order.</param>
    /// <returns>The rows in order.</returns>
    /// <exception cref="ReportDataException">A row is null, or does not have a value for each column.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled.</exception>
    internal static SortedRows Read(
        ReportData data,
        ReportTemplate template,
        ReportOptions options,
        WarningCollector warnings,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(warnings);
        token.ThrowIfCancellationRequested();

        var names = data.Columns;
        var columns = new Dictionary<string, int>(names.Count, StringComparer.Ordinal);
        for (var i = 0; i < names.Count; i++)
        {
            columns.Add(names[i], i);
        }

        // The keys, groups first. A key whose column is not in the data is empty in every row; it is told before any row is read.
        var keyColumns = new List<int>();
        var descending = new List<bool>();
        for (var i = 0; i < template.Groups.Count; i++)
        {
            keyColumns.Add(KeyColumn(template.Groups[i], ReportPaths.Group(i)));
            descending.Add(template.Groups[i].Descending);
        }

        for (var i = 0; i < template.Sorting.Count; i++)
        {
            keyColumns.Add(KeyColumn(template.Sorting[i], ReportPaths.Sorting(i)));
            descending.Add(template.Sorting[i].Descending);
        }

        var rows = ReadRows(data, names, token);

        var comparer = new CellComparer(options.TextComparer);
        var keys = new CellValue[keyColumns.Count][];
        for (var key = 0; key < keys.Length; key++)
        {
            var column = keyColumns[key];
            var cells = new CellValue[rows.Length];
            if (column >= 0)
            {
                for (var row = 0; row < rows.Length; row++)
                {
                    cells[row] = CellValue.Of(rows[row][column]);
                }
            }

            keys[key] = cells;
        }

        var order = RowSorter.Order(
            rows.Length,
            (left, right) =>
            {
                for (var key = 0; key < keys.Length; key++)
                {
                    var answer = comparer.Compare(keys[key][left], keys[key][right]);
                    if (answer != 0)
                    {
                        return descending[key] ? -answer : answer;
                    }
                }

                return 0;
            },
            token);

        var groups = template.Groups.Count;
        var change = new byte[rows.Length];
        for (var row = 0; row < rows.Length && groups > 0; row++)
        {
            change[row] = row == 0 ? (byte)1 : ChangeAt(order[row - 1], order[row]);
        }

        return new SortedRows(columns, rows, order, change);

        int KeyColumn(ReportSortKey key, string path)
        {
            if (columns.TryGetValue(key.Column, out var index))
            {
                return index;
            }

            warnings.Add(ReportWarningKind.MissingColumn, path, key.Column);
            return -1;
        }

        // The lowest level (from 1) of the groups whose key differs between two rows; 0 if the groups are the same.
        byte ChangeAt(int before, int after)
        {
            for (var level = 0; level < groups; level++)
            {
                if (comparer.Compare(keys[level][before], keys[level][after]) != 0)
                {
                    return (byte)(level + 1);
                }
            }

            return 0;
        }
    }

    /// <summary>The value of a cell of the rows that are in order.</summary>
    /// <param name="row">The row, from 0, in the order of the rows.</param>
    /// <param name="column">The name of the column.</param>
    /// <returns>The value, which is null if it is empty (<see cref="DBNull"/> is null here too) or if the data has no such column.</returns>
    internal object? Value(int row, string column) =>
        _columns.TryGetValue(column, out var index) ? _rows[_order[row]][index] : null;

    /// <summary>Whether the data has a column.</summary>
    /// <param name="column">The name of the column, compared by its UTF-16 code units.</param>
    internal bool HasColumn(string column) => _columns.ContainsKey(column);

    /// <summary>The place in the data of a row, from 0, as the data gave the rows (the number that an error tells).</summary>
    /// <param name="row">The row, from 0, in the order of the rows.</param>
    internal int DataIndex(int row) => _order[row];

    /// <summary>The lowest level of the groups that start at a row.</summary>
    /// <param name="row">The row, from 0, in the order of the rows.</param>
    /// <returns>The level from 1 of the outermost group that starts at the row (an inner group starts with it); 0 if the row is in the same groups as
    /// the row before it; and 1 for row 0 when the template has groups, 0 when it has none.</returns>
    internal int GroupChange(int row) => _change[row];

    // Reads the rows once, and copies them: a null or a DBNull is an empty value; a row of the wrong length is an error that names the row.
    private static object?[][] ReadRows(ReportData data, IReadOnlyList<string> names, CancellationToken token)
    {
        var rows = new List<object?[]>();
        foreach (var row in data.Rows)
        {
            token.ThrowIfCancellationRequested();
            var place = rows.Count;
            if (row is null)
            {
                throw new ReportDataException(string.Create(CultureInfo.InvariantCulture, $"Row {place} is null."), place, null);
            }

            var count = row.Count;
            if (count != names.Count)
            {
                var missing = count < names.Count ? names[count] : null;
                var reason = missing is null
                    ? "it has more values than columns"
                    : string.Create(CultureInfo.InvariantCulture, $"it has no value for the column '{missing}'");
                throw new ReportDataException(
                    string.Create(CultureInfo.InvariantCulture, $"Row {place} has {count} values and the data has {names.Count} columns: {reason}."),
                    place,
                    missing);
            }

            var copy = new object?[count];
            for (var i = 0; i < count; i++)
            {
                var value = row[i];
                copy[i] = value is DBNull ? null : value;
            }

            rows.Add(copy);
        }

        return rows.ToArray();
    }
}

/// <summary>Puts the places of rows in order: a stable merge sort that does not throw whatever the comparison answers; it can be cancelled.</summary>
internal static class RowSorter
{
    /// <summary>The places 0 to count - 1, put in order by a comparison; places that it calls equal stay in the order of their numbers.</summary>
    /// <param name="count">The number of the places.</param>
    /// <param name="compare">The comparison of two places: below 0 if the first is before the second, above 0 if after, and 0 if equal.</param>
    /// <param name="token">The token; it is looked at for each part that is merged.</param>
    internal static int[] Order(int count, Comparison<int> compare, CancellationToken token)
    {
        var source = new int[count];
        for (var i = 0; i < count; i++)
        {
            source[i] = i;
        }

        if (count < 2)
        {
            return source;
        }

        var target = new int[count];
        for (long width = 1; width < count; width *= 2)
        {
            for (long start = 0; start < count; start += 2 * width)
            {
                token.ThrowIfCancellationRequested();
                var middle = (int)Math.Min(start + width, count);
                var end = (int)Math.Min(start + (2 * width), count);
                Merge(source, target, (int)start, middle, end, compare);
            }

            (source, target) = (target, source);
        }

        return source;
    }

    // Merges the runs [start, middle) and [middle, end) of the source into the same places of the target. A place of the right run goes before
    // one of the left run only if it is less, never if it is equal: that is what keeps the order of the equal.
    private static void Merge(int[] source, int[] target, int start, int middle, int end, Comparison<int> compare)
    {
        if (middle >= end || compare(source[middle - 1], source[middle]) <= 0)
        {
            Array.Copy(source, start, target, start, end - start);
            return;
        }

        int left = start, right = middle, next = start;
        while (left < middle && right < end)
        {
            target[next++] = compare(source[right], source[left]) < 0 ? source[right++] : source[left++];
        }

        while (left < middle)
        {
            target[next++] = source[left++];
        }

        while (right < end)
        {
            target[next++] = source[right++];
        }
    }
}
