namespace Toykhan.Hattat.Reports;

/// <summary>
/// The order of the values of a cell: by class (empty, boolean, number, date, text), and inside a class by its own rule. The answer is -1, 0 or 1.
/// Texts are put in order by the comparer of the application if there is one, and otherwise by their UTF-16 code units; no culture is read.
/// </summary>
internal sealed class CellComparer : IComparer<CellValue>
{
    private readonly IComparer<string>? _text;

    /// <summary>Makes a comparer.</summary>
    /// <param name="text">The comparer of the texts (<see cref="ReportOptions.TextComparer"/>), or null for the order of the code units.</param>
    internal CellComparer(IComparer<string>? text) => _text = text;

    /// <inheritdoc />
    public int Compare(CellValue x, CellValue y)
    {
        if (x.Class != y.Class)
        {
            return x.Class < y.Class ? -1 : 1;
        }

        return x.Class switch
        {
            CellClass.Empty => 0,
            CellClass.Boolean => x.Flag == y.Flag ? 0 : y.Flag ? -1 : 1,
            CellClass.Number => CompareNumbers(x, y),
            CellClass.Date => Math.Sign(x.Ticks.CompareTo(y.Ticks)),
            _ => Math.Sign(_text is null ? string.CompareOrdinal(x.Text, y.Text) : _text.Compare(x.Text, y.Text)),
        };
    }

    private static int CompareNumbers(CellValue x, CellValue y)
    {
        if (x.Rank != y.Rank)
        {
            return x.Rank < y.Rank ? -1 : 1;
        }

        return x.Rank switch
        {
            NumberRank.NotANumber => 0,
            NumberRank.Decimal => Math.Sign(decimal.Compare(x.Exact, y.Exact)),
            _ => Math.Sign(x.Large.CompareTo(y.Large)),
        };
    }
}
