namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// Moves a line that was made without a width into a width. <see cref="LineBuilder"/> aligns the lines that it wraps; this is for the
/// lines that it did not align because they were not wrapped (a paragraph that is one line whatever its length) or that were made
/// again afterwards (a line that is cut, see <see cref="Ellipsizer"/>). The result is what the line builder gives for the same line
/// when it is told the width. The class has no state and can be used from several threads.
/// </summary>
internal static class LineAlignment
{
    /// <summary>
    /// The line moved to where <paramref name="align"/> puts it in a width of <paramref name="widthFixed"/>: the letters of the line
    /// (its width without the spaces that hang) start at the left edge, at what is left of the width, or at half of that rounded down
    /// (also when it is negative: the line is wider than the width, and moves to the left of the edge that it is aligned to).
    /// <see cref="TextAlign.Start"/> and <see cref="TextAlign.End"/> are the left and the right edge of a left-to-right line, and the
    /// right and the left edge of a right-to-left one. The width <see cref="int.MaxValue"/> is no width, and nothing moves.
    /// </summary>
    /// <param name="line">A line made without a width: its first letter is at 0, or after the spaces that hang at its left in right-to-left text.</param>
    /// <param name="widthFixed">The width in 1/64 of a point.</param>
    /// <param name="align">The alignment.</param>
    /// <param name="rightToLeft">Whether the paragraph of the line runs from right to left.</param>
    /// <returns>The line itself if it does not move; else a copy that has the same glyph runs and other positions, which saturate at the largest and the smallest number.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="line"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="align"/> is not one of the defined values.</exception>
    public static LayoutLine Align(LayoutLine line, int widthFixed, TextAlign align, bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (align is not (TextAlign.Start or TextAlign.End or TextAlign.Left or TextAlign.Right or TextAlign.Center))
        {
            throw new ArgumentOutOfRangeException(nameof(align), align, "The alignment is not one of the defined values.");
        }

        if (widthFixed == int.MaxValue)
        {
            return line;
        }

        var edge = align switch
        {
            TextAlign.Start => rightToLeft ? TextAlign.Right : TextAlign.Left,
            TextAlign.End => rightToLeft ? TextAlign.Left : TextAlign.Right,
            _ => align,
        };
        long free = (long)widthFixed - line.WidthFixed;
        var shift = edge switch
        {
            TextAlign.Right => free,
            TextAlign.Center => free >> 1,
            _ => 0L,
        };
        if (shift == 0)
        {
            return line;
        }

        var fragments = new LineFragment[line.Fragments.Count];
        for (var i = 0; i < fragments.Length; i++)
        {
            var fragment = line.Fragments[i];
            fragments[i] = fragment with { XFixed = (int)Math.Clamp(fragment.XFixed + shift, int.MinValue, int.MaxValue) };
        }

        return line with { Fragments = Array.AsReadOnly(fragments) };
    }
}
