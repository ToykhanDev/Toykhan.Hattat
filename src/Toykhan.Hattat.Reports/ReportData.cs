using System.Collections.ObjectModel;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The rows of a report: the names of the columns and the rows, each with a value for every column, in the order of the columns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> The rows are not read when the data is made. <see cref="Report.Render"/> reads them once, after it has checked the template, so a
/// report whose template is wrong does not read the rows at all, and rows that come from a source that is read once (a database reader) are read by
/// the report and by nothing else. A value that is null or <see cref="DBNull"/> is empty.
/// </para>
/// <para>
/// <b>Names.</b> A column is found by its name, which is compared by its UTF-16 code units: the case of letters matters, and no culture is read.
/// </para>
/// </remarks>
public sealed class ReportData
{
    private readonly ReadOnlyCollection<string> _columns;

    /// <summary>Makes the data of a report.</summary>
    /// <param name="columns">The names of the columns. They are copied: a change of the list afterwards does not change the data.</param>
    /// <param name="rows">The rows. A row has a value for each column, in the order of <paramref name="columns"/>. They are read when the report is
    /// made, not now.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> or <paramref name="rows"/> is null.</exception>
    /// <exception cref="ArgumentException">A name of a column is null or empty, or two columns have the same name.</exception>
    public ReportData(IReadOnlyList<string> columns, IEnumerable<IReadOnlyList<object?>> rows)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        var names = columns.ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < names.Length; i++)
        {
            if (string.IsNullOrEmpty(names[i]))
            {
                throw new ArgumentException($"The name of column {i} is null or empty.", nameof(columns));
            }

            if (!seen.Add(names[i]))
            {
                throw new ArgumentException($"The name of column {i} ('{names[i]}') is the name of an earlier column.", nameof(columns));
            }
        }

        _columns = Array.AsReadOnly(names);
        Rows = rows;
    }

    /// <summary>The names of the columns, in the order in which the values of a row are given.</summary>
    public IReadOnlyList<string> Columns => _columns;

    // The rows as they were given. Nothing reads them but the report.
    internal IEnumerable<IReadOnlyList<object?>> Rows { get; }
}
