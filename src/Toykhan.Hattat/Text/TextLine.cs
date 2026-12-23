namespace Toykhan.Hattat;

/// <summary>One line of a <see cref="TextLayout"/>: where its text is, and its measures. A line does not change.</summary>
public sealed class TextLine
{
    internal TextLine(int textStart, int textLength, Length width, Length baseline, Length height, bool isRightToLeft)
    {
        TextStart = textStart;
        TextLength = textLength;
        Width = width;
        Baseline = baseline;
        Height = height;
        IsRightToLeft = isRightToLeft;
    }

    /// <summary>
    /// The index in <see cref="TextLayout.Text"/> of the first UTF-16 code unit of the line. The range is the text of the source that
    /// the line shows: with a line that is wrapped it includes the spaces that end it and the character that ends its paragraph; with a
    /// line that is cut (see <see cref="TextLayoutOptions.Ellipsis"/>) it is the text that is kept, without the ellipsis, which is not in the source.
    /// </summary>
    public int TextStart { get; }

    /// <summary>The number of UTF-16 code units of the line, counted from <see cref="TextStart"/>. See <see cref="TextStart"/> for what is in it.</summary>
    public int TextLength { get; }

    /// <summary>The width of the line from its first letter to its last, including the ellipsis of a line that is cut, and without the spaces that end the line and hang over its edge.</summary>
    public Length Width { get; }

    /// <summary>The distance from the top edge of the <see cref="TextLayout"/> to the baseline of the line.</summary>
    public Length Baseline { get; }

    /// <summary>
    /// The height of the line: the height that the fonts ask for (their ascent, descent and line gap, the largest that the paragraph uses
    /// of each), or the size of the text times <see cref="TextStyle.LineHeight"/> if the style has one.
    /// </summary>
    public Length Height { get; }

    /// <summary>Whether the paragraph of the line runs from right to left.</summary>
    public bool IsRightToLeft { get; }
}
