namespace Toykhan.Hattat.Reports;

/// <summary>
/// The values of a report as the layout and the drawing ask for them: the text that an element prints, and the key of the image that an image element
/// draws. The data side makes it (it knows the rows, the parameters, the formats and the formatter of the application); the layout and the drawing
/// only ask, and do not know what is behind it. Nothing of a row passes any other way.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> A row is a number among the rows that were put in order, from 0 (which is not the place of the row in the data: an error of a value
/// tells that place). <c>valueRow</c> is the row that the values of columns come from; the range <c>firstRow</c> to <c>lastRow</c>, both included, is
/// what a sum and a count cover. The block of the flow gives all three (<see cref="FlowBlock"/>). A report that has no row has -1 for the row and 0
/// and -1 for the range: every value of a column is empty, a sum is empty and a count is 0.
/// </para>
/// <para>
/// <b>The page header and the page footer.</b> The layout gives the three for them, and they are asked on every page, so each page is one more call.
/// The range is the whole report. The row is that of the first section on the page for the header, and of the last for the footer. The sections
/// on a page are those of the body that are printed on it and, on the first page, the report header, which comes before the body; a section of a
/// repeated header is not one of them (it is not in the body of the page, it is a copy of the header of a group of an earlier page). A page that
/// has none of them has the row of the report header if the flow has one, or else 0 if the report has rows, or else -1.
/// </para>
/// <para>
/// <b>Dates.</b> A date that a column or a parameter holds, of any of the types that a date can be (<see cref="DateTime"/>,
/// <see cref="DateTimeOffset"/>, <see cref="DateOnly"/>), is first made a <see cref="DateTime"/> of the kind <see cref="DateTimeKind.Unspecified"/>
/// that has what the value reads as a clock and a calendar (a <see cref="DateTimeOffset"/> keeps its own reading: its offset is not applied, and
/// nothing is converted to the time zone of the machine; a <see cref="DateOnly"/> is midnight), and only then written with the date pattern. The
/// pattern is one that does not read a time zone (<see cref="ReportFormat.DatePattern"/> refuses 'U' and an unquoted 'z'), so a report of a value
/// is the same text on every machine. The date is written in the calendar of the culture of the report; a date that this calendar does not have
/// (the Persian calendar begins in the year 622, the Umm al-Qura calendar ends in 2077, and a day that the era data of the system does not cover:
/// on some systems the days of the Japanese calendar before 1868-10-23) is written with the same pattern in the Gregorian calendar, as the
/// invariant culture writes it, and is not an error.
/// </para>
/// <para>
/// <b>Times of the day.</b> A <see cref="TimeOnly"/> is a text, and keeps its seconds: it is "10:30" when its seconds and their fraction are
/// zero, and else "10:30:45", with the fraction that it has and no zero at the end of it ("10:30:45.5"), so two times that differ by a second
/// are two values.
/// </para>
/// <para>
/// <b>Numbers.</b> A <see cref="double"/>, a <see cref="float"/> or a <see cref="Half"/> is made a <see cref="decimal"/> by the shortest digits
/// that read back as the same number (the text that .NET writes for it with the format "R"), and not by the conversion of .NET to a decimal, which
/// keeps 15 digits and so changes the last digit of a number of 16 or 17: 9007199254740992.0 is that number and not 9007199254740990, and
/// 0.1 + 0.2 as doubles is 0.30000000000000004. It is the one conversion for the whole report: where numbers are put in order and rows are told to
/// be of one group, where numbers are added, and where a number is written. A number that fits a decimal is written with its digits and never with
/// an exponent (1E-05 is "0.00001" and 1E+20 is "100000000000000000000"), without a digit that its value does not have (1.50 is "1.5") and without
/// a sign when it is zero; one that has more than 28 digits after the point is rounded to 28 (6E-29 is 0.0000000000000000000000000001 and 5E-29
/// is 0). A whole number of an integer type that does not fit a decimal is written with all its digits. A floating point number that does not fit
/// a decimal is written with the shortest digits that .NET gives, which have an exponent when it is large ("1E+300"), unless the format gives the
/// digits after the separator (<see cref="ReportFormat.Decimals"/>): then it is written without one. <c>NaN</c> and the infinities are written as
/// the culture writes them.
/// </para>
/// <para>
/// <b>Warnings.</b> What is not right with a value (a column that the data does not have, a parameter that is not given, a value that is not a
/// number, an image that is not found) is a warning that the object puts in the collector that it was made with, with the path that is given. The
/// count of a warning (<see cref="ReportWarning.Count"/>) is the number of times that a value was asked for and was not right, and a value is asked
/// for by a call of <see cref="GetText"/> or <see cref="GetImageKey"/> (a sum and a count over a range are one call, whatever the number of rows):
/// </para>
/// <list type="bullet">
/// <item>A block of the flow is asked for once, however many pages it is printed on: the layout of a block is kept and used again on every page,
/// and so is the layout of a header that is repeated on a page (it is the header of its group, which was asked for once). A header that is printed
/// on three pages has the warning of its missing column once, not three times.</item>
/// <item>The page header and the page footer are asked for on every page, so a column that they use and the data does not have is one count a
/// page.</item>
/// <item>A missing column and a missing parameter count one for each call that needs the name. The data side adds the same for a key of
/// <see cref="ReportTemplate.Groups"/> or <see cref="ReportTemplate.Sorting"/> that names a column the data does not have: one for each key,
/// with the path of the key (<see cref="ReportPaths.Group"/>, <see cref="ReportPaths.Sorting"/>), whatever the number of rows, and before any row
/// is read. A column that a key of the groups names, and an element that is asked for once names too, is a count of 2, and the warning keeps the
/// path that was told first, which is that of a key.</item>
/// <item>A report that has no row warns of a missing column and of a missing parameter all the same: the names of the columns and of the
/// parameters are known without a row. The elements of the sections that are printed are asked for with -1 for the row, and each missing column or
/// parameter in them is told as it is told with rows; so are the keys of the groups and of the sorting.</item>
/// <item>A value that is not a number (<see cref="ReportWarningKind.NotANumber"/>) counts for each value, not for each call, and for a path and a
/// range only once: the sum that is asked for again with the same path and the same range adds nothing, whether or not the answer was kept. Three
/// values that are not numbers in the rows of a sum are a count of 3, in a group footer and in the page footers of a report of five pages
/// alike.</item>
/// <item>An image that is not found counts one for each time that <see cref="ImageResolver.Find"/> is called for it, which is once for each
/// printing of an element in a block of the flow, and once for each page for an element of the page header or the page footer; the repeated
/// header uses the answer of the first.</item>
/// </list>
/// <para>
/// <b>Empty and number.</b> A value of a column is empty when it is <see langword="null"/> or <see cref="DBNull"/>, and only then: an empty
/// string is a text, which a count counts and a sum does not add (it is not a number). A number is a value of any integer type of .NET,
/// <see cref="decimal"/>, <see cref="double"/>, <see cref="float"/> or <see cref="Half"/>; a <see cref="double"/>, a <see cref="float"/> or a
/// <see cref="Half"/> that is not a number (<c>NaN</c>) or is infinite is not one, and is a <see cref="ReportWarningKind.NotANumber"/> warning
/// in a sum. A text that reads as a number ("12") is a text.
/// </para>
/// <para>
/// <b>What is wrong.</b> A value is never refused, but for one that is too large to be added (see <b>Calls</b>). A column that the data does not
/// have, and a parameter that is not given, print the empty text; a sum over a column that the data does not have is empty and a count over it is "0"
/// (the count of a column is that of its values that are not empty, and there are none). In a sum, a value that is empty is left out without a
/// warning, a value that is not a number is left out with a <see cref="ReportWarningKind.NotANumber"/> warning, and the rest is added: the sum is the
/// sum of the numbers that there are, and it is empty when there are none. A count without a column is the number of rows of the range, and a count
/// is "0" for an empty range. A count is written as a whole number with the decimals of the format of its element alone (the decimals of the
/// default format are not taken for it), and "0" for a count over a column that the data does not have is written in the same way, without the
/// formatter being asked.
/// </para>
/// <para>
/// <b>Calls.</b> The calls come from the thread that makes the report, one at a time. The application's formatter is called from them, and what it
/// throws comes out as it is. A value that is too large to be added, and a sum that is too large, throw a
/// <see cref="ReportDataException"/> that names the column and has no value. <see cref="ReportDataException.RowIndex"/> is, for a value, the place
/// of its row in the data as the application gave it, counted from 0, whatever order the rows were put in and whatever range was asked for, and for
/// a sum it is <see langword="null"/>.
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
    /// <exception cref="ReportDataException">A value or a sum is too large for a number.</exception>
    string GetText(ReportTextElement element, string path, int valueRow, int firstRow, int lastRow);

    /// <summary>
    /// The key of the image that an image element draws: its <see cref="ImageElement.Key"/> if it has one, or else the value of its
    /// <see cref="ImageElement.Column"/> in the row. Null if there is none: the value is empty, the report has no row, or the column is not in the
    /// data (which is a warning). The key is given to <see cref="ImageResolver"/>, which finds the image and says that there is none.
    /// </summary>
    /// <remarks>
    /// The value of a column is a key, and not a text that is printed: the <see cref="ReportOptions.Formatter"/> is not asked, and neither the
    /// format of the element nor <see cref="ReportOptions.DefaultFormat"/> is applied, and the culture of the report is not used. A text is the
    /// key as it is (its spaces are kept). A value of any other type is written as a value is that no format is given for (see <b>Numbers</b> and
    /// <b>Dates</b> above), with the invariant culture, so that the same data has the same keys whatever the culture of the report or of the machine:
    /// 12 is "12", 1234567.5 is "1234567.5", 1E+20 is "100000000000000000000", a negative zero is "0", and December 3, 2026 is "12/03/2026" at any
    /// hour and for a <see cref="DateTimeOffset"/> of any offset (it has its own clock reading). There is no other rule for a number or a date.
    /// </remarks>
    /// <param name="element">The element.</param>
    /// <param name="path">The path of the element in the template, which the warnings that this call has are for.</param>
    /// <param name="valueRow">The row that the value of the column comes from, or -1 for none.</param>
    /// <returns>The key, or null.</returns>
    string? GetImageKey(ImageElement element, string path, int valueRow);
}
