namespace Toykhan.Hattat;

/// <summary>
/// A box of text on a page: where it is, the width that its lines are wrapped in, and the text with its style. The box is
/// given to <see cref="Page.AddText(TextBox)"/>, which lays the text out at once. All of the text has one style.
/// </summary>
public sealed record TextBox
{
    /// <summary>The distance of the left edge of the box from the left edge of the content area of the page.</summary>
    public Length X { get; init; }

    /// <summary>The distance of the top edge of the box from the top edge of the content area of the page (it grows downward).</summary>
    public Length Y { get; init; }

    /// <summary>The width in which the lines are wrapped and aligned. It must be greater than 0.</summary>
    public required Length Width { get; init; }

    /// <summary>
    /// The height of the box, or <see langword="null"/> for no limit. With a height only as many lines are printed as fit in it
    /// (the height divided by the height of the first line, without the remainder, and at least one: a box that is lower than a line
    /// prints one line), and the last of them is cut with an ellipsis if there is more text and <see cref="Ellipsis"/> is on. If
    /// <see cref="MaxLines"/> is also set, the smaller number counts. The height must not be negative.
    /// </summary>
    /// <remarks>
    /// A box that a height cuts is a box that <see cref="MaxLines"/> cuts, to the number of lines that the height fits: a character that no font
    /// has is reported (the warning of the document, or the error of <see cref="MissingGlyphBehavior.ThrowException"/>) only if it is in a
    /// paragraph that has a line that is printed, and not if it is in a paragraph that starts after the last printed line. The height of a line is
    /// found with a layout of one line, so the paragraphs that are cut off are not laid out.
    /// </remarks>
    public Length? Height { get; init; }

    /// <summary>The text. A line feed, a carriage return and the other characters that end a line start a new paragraph.</summary>
    public required string Text { get; init; }

    /// <summary>The style of the text: its font family, size, weight, colour and line height.</summary>
    public required TextStyle Style { get; init; }

    /// <summary>Where the lines stand in the width. The default is the start of the paragraph: the left for left-to-right text, the right for the other.</summary>
    public TextAlign Align { get; init; } = TextAlign.Start;

    /// <summary>The direction of the paragraphs. The default is to take it from the first strong character of each paragraph.</summary>
    public TextDirection Direction { get; init; } = TextDirection.Auto;

    /// <summary>Whether the lines are wrapped in <see cref="Width"/>. Without it a paragraph is one line, cut where it is wider than the width.</summary>
    public bool Wrap { get; init; } = true;

    /// <summary>The most lines to print, or <see langword="null"/> for no limit. If it is set it must be 1 or more.</summary>
    public int? MaxLines { get; init; }

    /// <summary>Whether an ellipsis takes the place of the text that is cut (by <see cref="MaxLines"/>, <see cref="Height"/>, or a line that is not wrapped and is too wide).</summary>
    public bool Ellipsis { get; init; } = true;
}
