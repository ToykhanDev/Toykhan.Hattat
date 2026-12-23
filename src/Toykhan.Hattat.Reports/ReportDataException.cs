namespace Toykhan.Hattat.Reports;

/// <summary>
/// The data of a report cannot be made into a report: a row does not have a value for each column, or a value cannot be worked with. The message has
/// the number of the row and the name of the column, and no value.
/// </summary>
public sealed class ReportDataException : Exception
{
    internal ReportDataException(string message, int? rowIndex, string? column)
        : base(message)
    {
        RowIndex = rowIndex;
        Column = column;
    }

    /// <summary>The number of the row, counted from 0 in the order in which the data gives the rows, or null when the error is not of one
    /// row.</summary>
    public int? RowIndex { get; }

    /// <summary>The name of the column that the error is about, or null.</summary>
    public string? Column { get; }
}
