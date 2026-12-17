namespace Toykhan.Hattat.Reports;

/// <summary>
/// Where the letters of a printed text are: one area for each printed line that has letters, from where its first letter is to where its last is.
/// The box of a text is often wider than its letters, so what the letters cover is not what the box covers.
/// </summary>
/// <remarks>
/// A line is put in the width of the box as the alignment says, by its letters: the spaces that end it hang over the edge and are not in its width.
/// The page counts across in whole 1/64 of a point, and a line that does not fill the box has half of what is left taken down to a whole one, so
/// the same steps are used here and the areas are where the glyphs are. Down, the letters of a line are in its box, which is as high as the font
/// asks, when the style has no line height. When it has one, the box has no relation to the letters, which are as far from the baseline as the
/// font asks (see <see cref="FontExtents"/>), the line being lower or higher than that. Only what a layout and an element say is read: the width,
/// the height, the baseline and the direction of a line, the style and the alignment of the element.
/// </remarks>
internal static class TextLetters
{
    // The size of a step across, in units: 1/64 pt.
    private const long Step = ReportUnits.PerPoint / 64;

    /// <summary>Adds the areas of the lines of a text; a line that has no letters has none.</summary>
    /// <param name="areas">Where the areas are added, as left, right, top and bottom in units from the top left corner of the content area.</param>
    /// <param name="text">The element; its left edge, its width, its size and its alignment are read.</param>
    /// <param name="layout">The lines that are printed.</param>
    /// <param name="top">The top of the first line, in units from the top of the content area.</param>
    /// <param name="extents">How far the letters of a style go from the baseline, for a text that has a line height.</param>
    internal static void Add(
        List<(long Left, long Right, long Top, long Bottom)> areas,
        ReportTextElement text,
        TextLayout layout,
        long top,
        FontExtents extents)
    {
        var left = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.X)));
        var box = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.Width)));
        var (above, below) = text.Style.LineHeight is null ? (0, 0) : extents.Of(text.Style);
        var first = top;
        foreach (var line in layout.Lines)
        {
            var width = Fixed(line.Width);
            var height = Fixed(line.Height);
            var edge = text.Align switch
            {
                TextAlign.Start => line.IsRightToLeft ? TextAlign.Right : TextAlign.Left,
                TextAlign.End => line.IsRightToLeft ? TextAlign.Left : TextAlign.Right,
                var other => other,
            };
            var free = box - width;
            var shift = edge switch
            {
                TextAlign.Right => free,
                TextAlign.Center => free >> 1,
                _ => 0,
            };
            if (width > 0 && height > 0)
            {
                var start = (left + shift) * Step;
                var baseline = first + (Fixed(line.Baseline) * Step);
                areas.Add((
                    start,
                    start + (width * Step),
                    text.Style.LineHeight is null ? top : baseline - above,
                    text.Style.LineHeight is null ? top + (height * Step) : baseline + below));
            }

            top += height * Step;
        }
    }

    // A length in whole 1/64 of a point, as the page takes it.
    private static long Fixed(Length length) => (long)Math.Round(length.Points * 64, MidpointRounding.AwayFromZero);
}
