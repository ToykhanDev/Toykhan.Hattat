namespace Toykhan.Hattat.Reports;

/// <summary>Where the lines of a text that is shorter than its box stand in the height of the box.</summary>
public enum VerticalAlign
{
    /// <summary>The lines start at the top edge of the box. This is the default.</summary>
    Top,

    /// <summary>The lines that fit the designed height of the box are put in the middle of it, together.</summary>
    Middle,
}

/// <summary>The direction of a line.</summary>
public enum LineOrientation
{
    /// <summary>From left to right. <see cref="LineElement.Length"/> is its width and <see cref="LineElement.Thickness"/> its height.</summary>
    Horizontal,

    /// <summary>From top to bottom. <see cref="LineElement.Length"/> is its height and <see cref="LineElement.Thickness"/> its width.</summary>
    Vertical,
}

/// <summary>What an <see cref="AggregateElement"/> works out from the rows it covers.</summary>
public enum AggregateFunction
{
    /// <summary>The sum of the numbers of a column.</summary>
    Sum,

    /// <summary>The number of the rows, or of the values of a column that are not empty.</summary>
    Count,
}

/// <summary>
/// A thing that is put in a section: a text, a line, a rectangle or an image. Its place is that of its top left corner in the section. The
/// types of elements are those of this library; no other type derives from this one.
/// </summary>
/// <remarks>An element that is not one of them is an error of the check of the template, with the path of the element.</remarks>
public abstract record ReportElement
{
    private protected ReportElement()
    {
    }

    /// <summary>The distance of the left edge from the left edge of the content area of the page. The element lies inside the area, to 0.1
    /// mm.</summary>
    public Length X { get; init; }

    /// <summary>The distance of the top edge from the top edge of the section. The element lies inside the section, to 0.1 mm.</summary>
    public Length Y { get; init; }
}

/// <summary>An element that is a text in a box. The text comes from the derived type.</summary>
public abstract record ReportTextElement : ReportElement
{
    private protected ReportTextElement()
    {
    }

    /// <summary>The width of the box; above 0.</summary>
    public required Length Width { get; init; }

    /// <summary>The designed height of the box; above 0.</summary>
    public required Length Height { get; init; }

    /// <summary>The style of the text. The font family has to be registered in the fonts of the report, and the size and the weight have to be those
    /// that <see cref="TextStyle"/> allows.</summary>
    public required TextStyle Style { get; init; }

    /// <summary>Where the lines stand in the width of the box. The default is the start of the paragraph.</summary>
    public TextAlign Align { get; init; } = TextAlign.Start;

    /// <summary>The direction of the paragraphs. The default is to take it from the first strong character of each.</summary>
    public TextDirection Direction { get; init; } = TextDirection.Auto;

    /// <summary>Where the lines stand in the height of the box.</summary>
    public VerticalAlign VerticalAlign { get; init; } = VerticalAlign.Top;

    /// <summary>The colour that the box is filled with, before the text. The default is fully transparent: no fill.</summary>
    public Color Background { get; init; } = Color.Transparent;

    /// <summary>
    /// Whether the box grows downward when the text has more lines than the designed height has room for. A page header, a page footer and a
    /// page number cannot grow. A box that cannot grow does not wrap its words: a line that is wider than the box is cut with an ellipsis, and a
    /// <see cref="ReportWarningKind.TextCut"/> warning is given. The lines that it does not print are a cut too, unless they are all blank
    /// (empty, white space, or only characters that print nothing, such as a zero width space).
    /// </summary>
    public bool CanGrow { get; init; }

    /// <summary>
    /// The most lines that are printed, or null for no limit. If it is given it is 1 or more. Lines that it leaves out are a cut
    /// (<see cref="ReportWarningKind.TextCut"/>) unless they are all blank (empty, white space, or only characters that
    /// print nothing, such as a zero width space).
    /// </summary>
    public int? MaxLines { get; init; }
}

/// <summary>A text that is the same in every report.</summary>
public sealed record StaticTextElement : ReportTextElement
{
    /// <summary>The text. It may be empty; a line end in it starts a new line.</summary>
    public required string Text { get; init; }
}

/// <summary>A text that is the value of a column in a row of the section.</summary>
public sealed record ColumnElement : ReportTextElement
{
    /// <summary>The name of the column, as it is in <see cref="ReportData.Columns"/>. It may not be empty. A column that the data does not have is
    /// printed empty, with a warning.</summary>
    public required string Column { get; init; }

    /// <summary>How a number or a date is written, or null for <see cref="ReportOptions.DefaultFormat"/>.</summary>
    public ReportFormat? Format { get; init; }
}

/// <summary>A text that is the value of a parameter of the report.</summary>
public sealed record ParameterElement : ReportTextElement
{
    /// <summary>The name of the parameter, as it is in <see cref="ReportOptions.Parameters"/>. It may not be empty. A parameter that is not given is
    /// printed empty, with a warning.</summary>
    public required string Name { get; init; }

    /// <summary>How a number or a date is written, or null for <see cref="ReportOptions.DefaultFormat"/>.</summary>
    public ReportFormat? Format { get; init; }
}

/// <summary>A text that is worked out from the rows that the section covers: those of its group, or all the rows in a section of no group. A detail
/// cannot have one.</summary>
public sealed record AggregateElement : ReportTextElement
{
    /// <summary>What is worked out.</summary>
    public required AggregateFunction Function { get; init; }

    /// <summary>
    /// The column that the values are taken from. A sum needs one. A count of no column counts the rows, and a count of a column counts the values
    /// that are not empty. If it is given it is not empty.
    /// </summary>
    public string? Column { get; init; }

    /// <summary>
    /// How the result is written, or null for <see cref="ReportOptions.DefaultFormat"/>. The decimals of a count come from here only: the decimals
    /// of the default format are meant for amounts and are not taken for a count (its grouping and its date pattern are still taken from the
    /// default). A sum takes everything that is not given from the default.
    /// </summary>
    public ReportFormat? Format { get; init; }
}

/// <summary>A text that is the number of the page, or the number of the pages. It cannot grow.</summary>
public sealed record PageNumberElement : ReportTextElement
{
    /// <summary>The text, in which <c>{page}</c> is the number of the page and <c>{pages}</c> the number of all the pages. It may not be empty. The
    /// default is <c>{page} / {pages}</c>.</summary>
    public string Pattern { get; init; } = "{page} / {pages}";
}

/// <summary>
/// A straight line, horizontal or vertical.
/// </summary>
/// <remarks>
/// An opaque vertical line goes on from an earlier one of the same page that has the same <see cref="ReportElement.X"/>, <see cref="Thickness"/>,
/// <see cref="Color"/> and <see cref="Pattern"/>, when it begins where the earlier one ends or one unit (1/65,536 pt) below it, and lines that go on
/// from one another are drawn as one line, so that a rule that runs through several sections has no pale row of pixels where two of them meet. The
/// pattern of such a line starts once, at its top; where the rule is cut into more than one line, or goes on to a new page, each line starts the
/// pattern again at its own top. Only that line is moved: it is drawn at one place in the order of drawing, and what lies over or under each of its
/// pieces in its own section stays over or under it, including the letters of a text that has no background. The line is drawn right after what only
/// reaches its sides, as the cells of a table do (up to a point away, or over it by no more than half its thickness or a point, whichever is less),
/// so it is the same in every row. Where no place keeps all of that the rule is cut into more than one line, where one of these crosses it: a fill,
/// the background of a text or a picture that crosses it or lies wholly inside it, a line or an outline that overlaps it or comes within a point of
/// its side, and the letters of a printed line whose ink reaches it. The letters of a line are taken together, from its first letter to its last and
/// from its highest ink to its lowest, so a letter that hangs or rises to a rule anywhere on the line counts as crossing it, also where the rule
/// passes under other letters of the line. A line that is not opaque is drawn as it is.
/// </remarks>
public sealed record LineElement : ReportElement
{
    /// <summary>The direction of the line.</summary>
    public LineOrientation Orientation { get; init; } = LineOrientation.Horizontal;

    /// <summary>The length of the line, above 0: its width if it is horizontal and its height if it is vertical.</summary>
    public required Length Length { get; init; }

    /// <summary>The thickness of the line, 0 or more: its height if it is horizontal and its width if it is vertical. The place of the line is the
    /// top left corner of the rectangle that it covers.</summary>
    public required Length Thickness { get; init; }

    /// <summary>The colour of the line. The default is black.</summary>
    public Color Color { get; init; } = Color.Black;

    /// <summary>
    /// How the line is made. The default is <see cref="LinePattern.Solid"/>. The pattern starts at the left end of a horizontal line and at the top
    /// of a vertical one, and the last dash ends at the other end, where it may be cut. The lengths of <see cref="LinePattern.Dashed"/> and
    /// <see cref="LinePattern.Dotted"/> are widths of the line (<see cref="Thickness"/>). A pattern that would make more than 100,000 dashes is an
    /// error of the template: a horizontal line is tried at its length, a vertical one at the height of the page of the template, which it may
    /// reach when its section grows. A vertical line of a pattern is cut the height of the page below its top; what is below that is off the page.
    /// </summary>
    public LinePattern Pattern { get; init; } = LinePattern.Solid;

    /// <summary>Whether the bottom end of a vertical line goes down by as much as the section grows, when the section is higher than it is designed:
    /// the end keeps its designed distance from the bottom of the section. A horizontal line cannot have it.</summary>
    public bool StretchToSection { get; init; }
}

/// <summary>A rectangle, filled, outlined or both.</summary>
public sealed record RectangleElement : ReportElement
{
    /// <summary>The width; above 0.</summary>
    public required Length Width { get; init; }

    /// <summary>The designed height; above 0.</summary>
    public required Length Height { get; init; }

    /// <summary>The colour of the inside. The default is fully transparent: no fill.</summary>
    public Color Fill { get; init; } = Color.Transparent;

    /// <summary>The colour of the outline. The default is fully transparent: no outline.</summary>
    public Color Stroke { get; init; } = Color.Transparent;

    /// <summary>The width of the outline, drawn inside the rectangle; 0 or more.</summary>
    public Length StrokeWidth { get; init; }

    /// <summary>
    /// How the outline is made. The default is <see cref="LinePattern.Solid"/>. With another pattern the four corners, squares of the width of the
    /// outline, are filled, and each side between them starts and ends with a gap; the dashes keep their length and the gaps are made equal (to
    /// 1/64 pt) so that whole dashes fit. The lengths of <see cref="LinePattern.Dashed"/> and <see cref="LinePattern.Dotted"/> are widths of the
    /// outline. A rectangle whose width or height is not above twice the width of the outline is all outline and is drawn solid. A pattern that
    /// would make more than 100,000 dashes in a side is an error of the template: the top and bottom sides are tried at the width of the rectangle,
    /// the left and right ones at the height of the page of the template, which they may reach when the section grows. A rectangle of a pattern that
    /// is higher than that is cut: its sides end that far below its top, and its bottom edge lies below that, off the page.
    /// </summary>
    public LinePattern StrokePattern { get; init; } = LinePattern.Solid;

    /// <summary>Whether the bottom edge of the rectangle goes down by as much as the section grows, when the section is higher than it is designed:
    /// the edge keeps its designed distance from the bottom of the section.</summary>
    public bool StretchToSection { get; init; }
}

/// <summary>
/// An image in a box. How it fits the box is told by <see cref="Fit"/>: by default it keeps its proportions and is as large as the box allows. The
/// image may be a picture or an SVG drawing (<see cref="DocumentImage.LoadSvg"/>); the parts of a drawing that are not drawn, or not as the file
/// says, are told by a <see cref="ReportWarningKind.ImagePartNotDrawn"/> warning.
/// </summary>
public sealed record ImageElement : ReportElement
{
    /// <summary>The width of the box; above 0.</summary>
    public required Length Width { get; init; }

    /// <summary>The height of the box; above 0.</summary>
    public required Length Height { get; init; }

    /// <summary>The key of an image that is the same in every row, given to <see cref="ReportOptions.Images"/>. Either this or <see cref="Column"/>
    /// is given, not both, and not empty.</summary>
    public string? Key { get; init; }

    /// <summary>The name of a column whose value is the key of the image. Either this or <see cref="Key"/> is given, not both, and not
    /// empty. The value is not printed, so it is not formatted: a text is the key as it is, and a value of another type is written as a value is
    /// that has no format, with the invariant culture, whatever the culture of the report: a number with its own digits, no separator of thousands
    /// and no exponent when a decimal holds it (1E+20 is "100000000000000000000", and a negative zero is "0"), and a date, as a clock and a
    /// calendar (a <see cref="DateTimeOffset"/> with its own clock reading, whatever its offset), with the short date pattern of the invariant
    /// culture and without the time ("12/03/2026" for December 3, 2026, at any hour).
    /// </summary>
    public string? Column { get; init; }

    /// <summary>
    /// Where the image stands in the box when the box has room over in one direction (it is wider or higher than the image), and, with
    /// <see cref="ImageFit.Cover"/>, which part of what reaches beyond the box is kept. It has no effect with <see cref="ImageFit.Stretch"/>. The
    /// default is the middle.
    /// </summary>
    public ImageAlign Align { get; init; } = ImageAlign.Center;

    /// <summary>
    /// How the image is made to fit the box. The default is <see cref="ImageFit.Contain"/>: the image keeps its proportions and all of it is seen.
    /// With <see cref="ImageFit.Stretch"/>, the lines of an SVG drawing that the box stretches unevenly are drawn with one width; this is told only
    /// by <see cref="Document.Warnings"/>, not by the warnings of the report.
    /// </summary>
    public ImageFit Fit { get; init; } = ImageFit.Contain;

    /// <summary>
    /// How opaque the image is, from 0 (it cannot be seen, and nothing is drawn) to 1 (as it is, the default). The transparency that the file has is
    /// kept, and the image is faded by this.
    /// </summary>
    public double Opacity { get; init; } = 1.0;

    /// <summary>Whether the image is drawn in shades of grey.</summary>
    public bool Grayscale { get; init; }
}
