namespace Toykhan.Hattat.Reports;

/// <summary>What a <see cref="ReportWarning"/> says.</summary>
public enum ReportWarningKind
{
    /// <summary>The data has no column of a name that the template uses; its value is empty.</summary>
    MissingColumn,

    /// <summary>The parameters have no parameter of a name that the template uses; its value is empty.</summary>
    MissingParameter,

    /// <summary>A value that is summed is not a number, or is not a finite number; it is left out of the sum.</summary>
    NotANumber,

    /// <summary>The images of the report have no image for a key; nothing is drawn.</summary>
    MissingImage,

    /// <summary>
    /// A text is cut with an ellipsis, because it is wider than its box, or has more lines than may be printed. Lines that are left out at
    /// the end of a text and are all blank (empty, white space, or only characters that print nothing, such as a zero width space) are not
    /// a cut: nothing that can be seen is lost.
    /// </summary>
    TextCut,

    /// <summary>A section is higher than the body of a page; it is printed anyway, and may go beyond the body of the page.</summary>
    SectionTooTall,

    /// <summary>A header that is to be repeated on every page is not repeated on a page, because it does not fit.</summary>
    RepeatedHeaderDropped,

    /// <summary>An image has parts that are not drawn, or not as the file says (an SVG drawing with a feature that is not supported: it is left
    /// out or, where the message of the document says so, drawn in a simpler way); the warnings of the document
    /// (<see cref="Document.Warnings"/>) say which.</summary>
    ImagePartNotDrawn,
}

/// <summary>
/// A thing about a report that its maker has to know and that does not stop it: what was left out or cut. A warning says it once for a kind and an
/// element, and tells how many times it happened; a column or a parameter that is missing is one warning for its name, however many places use
/// it, and has the path of the first place that met it. A message has no value of any row in it.
/// </summary>
/// <param name="Kind">What the warning says.</param>
/// <param name="Path">The element or section of the template that it is about, as the check of the template writes a path
/// (<c>Sections[2].Elements[5]</c>); for a column that is missing it may also be a key of the groups or of the sorting (<c>Groups[2]</c>,
/// <c>Sorting[0]</c>).</param>
/// <param name="Name">The column, the parameter or the key that it is about, or null.</param>
/// <param name="Count">How many times it happened. At least 1.</param>
/// <param name="Message">A readable description in English.</param>
public sealed record ReportWarning(ReportWarningKind Kind, string Path, string? Name, int Count, string Message);
