namespace Toykhan.Hattat.Reports;

/// <summary>
/// The values of a report as the layout and the drawing ask for them: the text that an element prints, and the key of the image that an image element
/// draws. The data side makes it (it knows the rows, the parameters, the formats and the formatter of the application); the layout and the drawing
/// only ask, and do not know what is behind it. Nothing of a row passes any other way.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> A row is a number among the rows that were put in order, from 0. <c>valueRow</c> is the row that the values of columns come from; the
/// range <c>firstRow</c> to <c>lastRow</c>, both included, is what a sum and a count cover. The block of the flow gives all three
/// (<see cref="FlowBlock"/>); for the page header and the page footer the layout gives them: the row of the first section of the page (or of its
/// last, for the footer), and the whole report. A report that has no row has -1 for the row and 0 and -1 for the range: every value of a column is
/// empty, a sum is empty and a count is 0.
/// </para>
/// <para>
/// <b>Dates.</b> A date that a column or a parameter holds, of any of the types that a date can be (<see cref="DateTime"/>,
/// <see cref="DateTimeOffset"/>, <see cref="DateOnly"/>), is first made a <see cref="DateTime"/> of the kind <see cref="DateTimeKind.Unspecified"/>
/// that has what the value reads as a clock and a calendar (a <see cref="DateTimeOffset"/> keeps its own reading: its offset is not applied, and
/// nothing is converted to the time zone of the machine; a <see cref="DateOnly"/> is midnight), and only then written with the date pattern. The
/// pattern is one that does not read a time zone (<see cref="ReportFormat.DatePattern"/> refuses 'U' and an unquoted 'z'), so a report of a value
/// is the same text on every machine.
/// </para>
/// <para>
/// <b>Warnings.</b> What is not right with a value (a column that the data does not have, a parameter that is not given, a value that is not a
/// number) is a warning that the object puts in the collector that it was made with, with the path that is given. A call that asks for the same value
/// again is another count of the warning, so a header that is printed on three pages has the warning of its missing column three times. A value is
/// never refused: the text of what is wrong is the empty text.
/// </para>
/// <para>
/// <b>Calls.</b> The calls come from the thread that makes the report, one at a time. The application's formatter is called from them, and what it
/// throws comes out as it is. A sum that does not fit in a number throws a <see cref="ReportDataException"/>.
/// </para>
/// </remarks>
internal interface IReportValues
{
    /// <summary>
    /// The text that an element prints: the text of a static element, the value of a column in the row, of a parameter, or the result of a sum or a
    /// count over the range, written with the format of the element, the default format, the culture and the formatter of the application. The text
    /// may have line ends (they start lines) and spaces at its ends (they are kept). It is never null: a value that is empty is the empty text.
    /// </summary>
    /// <param name="element">The element. Any text element but a <see cref="PageNumberElement"/>, whose text is made when the pages are
    /// counted.</param>
    /// <param name="path">The path of the element in the template (<see cref="ReportPaths.Element"/>), which the warnings that this call has are
    /// for.</param>
    /// <param name="valueRow">The row that the value of a column comes from, or -1 for none.</param>
    /// <param name="firstRow">The first row of the range that a sum or a count covers.</param>
    /// <param name="lastRow">The last row of the range; less than <paramref name="firstRow"/> for an empty range.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="element"/> is a <see cref="PageNumberElement"/>: the layout does not ask for
    /// it.</exception>
    /// <exception cref="ReportDataException">A sum is too large for a number.</exception>
    string GetText(ReportTextElement element, string path, int valueRow, int firstRow, int lastRow);

    /// <summary>
    /// The key of the image that an image element draws: its <see cref="ImageElement.Key"/> if it has one, or else the text of the value of its
    /// <see cref="ImageElement.Column"/> in the row. Null if there is none: the value is empty, the report has no row, or the column is not in the
    /// data (which is a warning). The key is given to <see cref="ImageResolver"/>, which finds the image and says that there is none.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="path">The path of the element in the template, which the warnings that this call has are for.</param>
    /// <param name="valueRow">The row that the value of the column comes from, or -1 for none.</param>
    /// <returns>The key, or null.</returns>
    string? GetImageKey(ImageElement element, string path, int valueRow);
}
