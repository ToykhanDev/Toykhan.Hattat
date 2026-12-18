namespace Toykhan.Hattat.Reports;

/// <summary>
/// Where the letters of a printed text are: one area for each printed line that has letters, from where its first letter is to where its last is,
/// and from the top of its ink to the bottom of it. The box of a text is often wider than its letters, and taller, so what the letters cover is not
/// what the box covers.
/// </summary>
/// <remarks>
/// A line is put in the width of the box as the alignment says, by its letters: the spaces that end it hang over the edge and are not in its width.
/// The page counts across in whole 1/64 of a point, and a line that does not fill the box has half of what is left taken down to a whole one, so
/// the same steps are used here and the areas are where the glyphs are. Down, the letters of a line are where the ink of its glyphs is (see
/// <see cref="TextLine.InkTop"/>), whatever the height of its box and its line height: the room that a font asks for above and below its letters is
/// not where they are. A line that has a width and no ink (spaces) has no letters. Only what a layout and an element say is read: the width, the
/// ink, the baseline and the direction of a line, and the alignment of the element.
/// </remarks>
internal static class TextLetters
{
    // The size of a step across, in units: 1/64 pt.
    private const long Step = ReportUnits.PerPoint / 64;

    /// <summary>Adds the areas of the lines of a text; a line that has no letters has none.</summary>
    /// <param name="areas">Where the areas are added, as left, right, top and bottom in units from the top left corner of the content area.</param>
    /// <param name="text">The element; its left edge, its width and its alignment are read.</param>
    /// <param name="layout">The lines that are printed.</param>
    /// <param name="top">The top of the first line, in units from the top of the content area.</param>
    internal static void Add(List<(long Left, long Right, long Top, long Bottom)> areas, ReportTextElement text, TextLayout layout, long top)
    {
        var left = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.X)));
        var box = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.Width)));
        foreach (var line in layout.Lines)
        {
            var width = Fixed(line.Width);
            var inkTop = Fixed(line.InkTop);
            var inkBottom = Fixed(line.InkBottom);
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
            if (width > 0 && inkBottom > inkTop)
            {
                var start = (left + shift) * Step;
                areas.Add((start, start + (width * Step), top + (inkTop * Step), top + (inkBottom * Step)));
            }
        }
    }

    // A length in whole 1/64 of a point, as the page takes it.
    private static long Fixed(Length length) => (long)Math.Round(length.Points * 64, MidpointRounding.AwayFromZero);
}
