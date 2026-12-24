using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// A line that is drawn along one line of text: an underline or a strikeout, a filled rectangle in the color of the text. All four are in 1/64
/// of a point.
/// </summary>
/// <param name="XFixed">The left end, from the left edge of the width of the line of text, as the positions of its fragments are.</param>
/// <param name="WidthFixed">How long it is; above 0.</param>
/// <param name="AboveFixed">How far its top edge is above the baseline of the line of text; below 0 if it is under the baseline.</param>
/// <param name="ThicknessFixed">How thick it is; at least 1.</param>
internal readonly record struct TextDecoration(int XFixed, int WidthFixed, int AboveFixed, int ThicknessFixed);

/// <summary>
/// Makes the underline and the strikeout of the lines of a text of one style. Their height and thickness are those of one font for the whole
/// text, so that a line that has letters of several fonts has one straight line, and they are worked out once; how far they run is asked line
/// by line. It has no state that changes.
/// </summary>
internal sealed class TextDecorator
{
    private readonly (int Above, int Thickness)? _underline;
    private readonly (int Above, int Thickness)? _strikeout;

    private TextDecorator((int Above, int Thickness)? underline, (int Above, int Thickness)? strikeout)
    {
        _underline = underline;
        _strikeout = strikeout;
    }

    /// <summary>
    /// The decorator of a style, or <see langword="null"/> for a style that has neither an underline nor a strikeout. The font is the face that the
    /// style asks for (of the first family of the fallback chain if its family is not registered), whether or not it draws any of the text; looking
    /// at it makes no warning, as the lines of a text do not depend on it.
    /// </summary>
    /// <exception cref="HattatFontException">The family is not registered and there is no fallback chain.</exception>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public static TextDecorator? Create(TextStyle style, FontMatcher fonts)
    {
        if (!style.Underline && !style.Strikethrough)
        {
            return null;
        }

        var face = fonts.MatchPrimary(style.FontFamily, style.Weight, style.Italic, out _, out _);
        var metrics = FontLineMetrics.Read(face);
        var size = ShapedItem.SizeOf(style);

        // Each value is taken to a whole step on its own; a line that is thinner than a step would not be seen at all.
        (int, int) Place(int top, int thickness) =>
            (Fixed.FromFontUnits(top, size, face.UnitsPerEm), Math.Max(1, Fixed.FromFontUnits(thickness, size, face.UnitsPerEm)));

        return new TextDecorator(
            style.Underline ? Place(metrics.UnderlineTop, metrics.UnderlineThickness) : null,
            style.Strikethrough ? Place(metrics.StrikeoutTop, metrics.StrikeoutThickness) : null);
    }

    /// <summary>
    /// The lines of one line of text, in the order in which they are drawn (the underline first). They run from the first letter of the line to
    /// its last: over the spaces that start it and the ellipsis of a line that is cut, and not over the spaces that hang at its end. A tab or a
    /// no-break space does not hang and is run under like a letter. A line that has no width (it is empty, or has only spaces) has none.
    /// </summary>
    /// <param name="line">The line, with its fragments where they are drawn.</param>
    /// <param name="rightToLeft">Whether the paragraph of the line runs from right to left: what hangs is then left of the letters.</param>
    public TextDecoration[] For(LayoutLine line, bool rightToLeft)
    {
        if (line.WidthFixed <= 0 || line.Fragments.Count == 0)
        {
            return [];
        }

        // The fragments are in the order of sight, so the first is the leftmost: the letters, or the spaces that hang left of them.
        var left = line.Fragments[0].XFixed + (rightToLeft ? (long)line.TrailingWhitespaceFixed : 0);
        var x = (int)Math.Clamp(left, int.MinValue, int.MaxValue);
        var count = (_underline is null ? 0 : 1) + (_strikeout is null ? 0 : 1);
        var lines = new TextDecoration[count];
        var next = 0;
        if (_underline is { } underline)
        {
            lines[next++] = new TextDecoration(x, line.WidthFixed, underline.Above, underline.Thickness);
        }

        if (_strikeout is { } strikeout)
        {
            lines[next] = new TextDecoration(x, line.WidthFixed, strikeout.Above, strikeout.Thickness);
        }

        return lines;
    }
}
