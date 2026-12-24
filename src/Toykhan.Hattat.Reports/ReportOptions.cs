using System.Collections.ObjectModel;
using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>Where a <see cref="ReportValue"/> comes from.</summary>
public enum ReportValueSource
{
    /// <summary>The value of a column in a row.</summary>
    Column,

    /// <summary>The value of a parameter of the report.</summary>
    Parameter,

    /// <summary>The result of an <see cref="AggregateElement"/>.</summary>
    Aggregate,
}

/// <summary>
/// A value of the report that is to be written as a text, as it is given to <see cref="ReportOptions.Formatter"/>.
/// </summary>
/// <param name="Source">Where the value comes from.</param>
/// <param name="Name">The name of the column or of the parameter, or the name of the column that an aggregate works on (null for a count of
/// rows).</param>
/// <param name="Function">The function of an aggregate, or null for the other sources.</param>
/// <param name="Value">The value: null if it is empty. A number, a date and a text are as the data gives them; the result of an aggregate is a
/// number.</param>
/// <param name="Format">The format that the engine would write it with: that of the element, with what it leaves out taken from the default
/// format. The decimals of a count are those of its element alone, and are not taken from the default format.</param>
public sealed record ReportValue(ReportValueSource Source, string? Name, AggregateFunction? Function, object? Value, ReportFormat Format);

/// <summary>
/// What a report is made with besides its template and its rows: the fonts, the culture, the parameters, the images and the ways of the application
/// to write values and to compare texts.
/// </summary>
/// <remarks>
/// <b>Threads.</b> <see cref="Images"/>, <see cref="Formatter"/> and <see cref="TextComparer"/> are called by the thread that calls
/// <see cref="Report.Render"/>, one call at a time; an exception that one of them throws comes out of <c>Render</c> as it is. The options are read
/// while the report is made: <see cref="Parameters"/> is not copied, so it is not changed by another thread until <c>Render</c> returns.
/// </remarks>
public sealed record ReportOptions
{
    private static readonly IReadOnlyDictionary<string, object?> NoParameters =
        new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(StringComparer.Ordinal));

    /// <summary>
    /// The fonts of the report: every text is laid out with them, and the template is checked against them. The collection is frozen when the
    /// template is checked (see <see cref="FontCollection"/>).
    /// </summary>
    public required FontCollection Fonts { get; init; }

    /// <summary>
    /// The title of the document, written in the PDF. This and the other fields of the information of the document (<see cref="Author"/>,
    /// <see cref="Subject"/>, <see cref="Keywords"/>, <see cref="Creator"/> and <see cref="Created"/>) are those of
    /// <see cref="DocumentOptions"/> and are given to the document of the report as they are: a field that is null is not written, the clock is not
    /// read, and a text that the document refuses (a surrogate that has no pair) is refused by <see cref="Report.Render"/> with its
    /// <see cref="ArgumentException"/>.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>The name of the person who wrote the document, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Author { get; init; }

    /// <summary>What the document is about, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Subject { get; init; }

    /// <summary>The words that the document can be found by, written in the PDF as one text; see <see cref="Title"/>.</summary>
    public string? Keywords { get; init; }

    /// <summary>The program that the document was made with, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Creator { get; init; }

    /// <summary>The moment the document was made, written in the PDF in UTC; see <see cref="Title"/>.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>
    /// The culture that gives the separators of numbers and dates, or null for the invariant culture. The culture of the thread is never read, so the
    /// same report is the same on every machine. A date is written in the calendar of the culture; a date that this calendar does not have is
    /// written in the Gregorian calendar (the Persian calendar, for example, begins in the year 622).
    /// </summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    /// The parameters of the report by name: what <see cref="ParameterElement"/> prints. The default has none. The names are compared as the
    /// dictionary compares them.
    /// The dictionary is not copied and may not be changed while the report is made.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Parameters { get; init; } = NoParameters;

    /// <summary>
    /// Gives the image for a key (<see cref="ImageElement.Key"/>, or the value of <see cref="ImageElement.Column"/>), or null when there is none. A
    /// key is asked for once. An image is a picture (<see cref="DocumentImage.Load"/>) or an SVG drawing (<see cref="DocumentImage.LoadSvg"/>).
    /// </summary>
    public Func<string, DocumentImage?>? Images { get; init; }

    /// <summary>
    /// Writes a value as a text, for a column, a parameter and an aggregate. The text it gives is printed as it is. When it gives null the engine
    /// writes the value with the format that is in the <see cref="ReportValue"/>.
    /// </summary>
    public Func<ReportValue, string?>? Formatter { get; init; }

    /// <summary>The order of texts when rows are put in order and groups are told apart, or null for the order of the UTF-16 code units.</summary>
    public IComparer<string>? TextComparer { get; init; }

    /// <summary>What the format of an element leaves out is taken from here. The default leaves everything out. It is checked like the format of an
    /// element. The decimals of this format are not taken for a count (see <see cref="ReportFormat.Decimals"/>).</summary>
    public ReportFormat DefaultFormat { get; init; } = new();

    /// <summary>What is done when no font has a character of a text. The default is to draw the placeholder of the font and to put a warning in the
    /// document.</summary>
    public MissingGlyphBehavior MissingGlyphs { get; init; } = MissingGlyphBehavior.WarnAndUsePlaceholder;
}
