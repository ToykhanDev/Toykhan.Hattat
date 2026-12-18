namespace Toykhan.Hattat;

/// <summary>One line of a <see cref="TextLayout"/>: where its text is, and its measures. A line does not change.</summary>
public sealed class TextLine
{
    internal TextLine(
        int textStart,
        int textLength,
        Length width,
        Length baseline,
        Length height,
        Length inkTop,
        Length inkBottom,
        bool isRightToLeft)
    {
        TextStart = textStart;
        TextLength = textLength;
        Width = width;
        Baseline = baseline;
        Height = height;
        InkTop = inkTop;
        InkBottom = inkBottom;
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

    /// <summary>
    /// The distance from the top edge of the <see cref="TextLayout"/> to the top of the highest ink of the line. The ink of a glyph is the box
    /// that the font gives for it (the box that a TrueType font stores with the glyph; for a CFF font, the box of the points of its outline), at
    /// the size of the text and where the line puts the glyph: a mark above a letter is counted where it stands, every font that the line uses
    /// is counted, and so is the ellipsis of a line that is cut. The value is taken outward to a whole 1/64 of a point (a box that is past a whole
    /// step by less than 1/1024 of a step is taken to that step, as the sums that give it are not exact), so a box of a glyph is above it by no
    /// more than that. The box is mostly within a step of the outline, but it can be somewhat larger; and where the box that a font gives is
    /// smaller than its outline, the part of the outline that is out of the box is above the value. It is not tied to the box of the line: with
    /// a <see cref="TextStyle.LineHeight"/> that is less than the font needs it can be above the top of the layout. A line that has no ink (it
    /// is empty, or has only spaces) has it at <see cref="Baseline"/>.
    /// </summary>
    public Length InkTop { get; }

    /// <summary>
    /// The distance from the top edge of the <see cref="TextLayout"/> to the bottom of the lowest ink of the line, counted as <see
    /// cref="InkTop"/> is: from the box that the font gives for each glyph, taken outward to a whole 1/64 of a point (a box that is past a whole
    /// step by less than 1/1024 of a step is taken to that step), so a box of a glyph is below it by no more than that. As with <see
    /// cref="InkTop"/>, the box is mostly within a step of the outline but can be somewhat larger, and the part of
    /// an outline that is out of a font's box is under the value. Letters that hang (g, p, y), marks under a letter, the overshoot of round
    /// capitals and the ellipsis put it below <see cref="Baseline"/>, and it can be below the box of the line. A line that has no ink has it
    /// at <see cref="Baseline"/>.
    /// </summary>
    public Length InkBottom { get; }

    /// <summary>Whether the paragraph of the line runs from right to left.</summary>
    public bool IsRightToLeft { get; }
}
