namespace Toykhan.Hattat.Reports;

/// <summary>
/// How far the letters of a text style go above its baseline and under it: what the font of the style asks for, as the engine measures it. A line
/// of a text that has a line height has a box that has no relation to the letters, so its letters are placed from the baseline.
/// </summary>
/// <remarks>
/// The measure is that of a line of an empty text with no line height, which is as high as the font asks (its ascent, its descent and its line
/// gap, half of the gap above and half below) and has the baseline where the ascent ends. It is made once for each style and kept. A text
/// that has the letters of another font in it (a fallback) may go beyond it, which is not looked at.
/// </remarks>
internal sealed class FontExtents(FontCollection fonts)
{
    private readonly Dictionary<TextStyle, (long Above, long Below)> _known = [];

    /// <summary>Says how far the letters of a style go above the baseline and under it.</summary>
    /// <param name="style">The style of the text.</param>
    /// <returns>The distances, in units: above the baseline, and under it.</returns>
    internal (long Above, long Below) Of(TextStyle style)
    {
        var key = style with { LineHeight = null };
        if (!_known.TryGetValue(key, out var extents))
        {
            var line = TextLayout.Create(string.Empty, key, fonts).Lines[0];
            var above = ReportUnits.Of(line.Baseline);
            extents = (above, Math.Max(0, ReportUnits.Of(line.Height) - above));
            _known[key] = extents;
        }

        return extents;
    }
}
