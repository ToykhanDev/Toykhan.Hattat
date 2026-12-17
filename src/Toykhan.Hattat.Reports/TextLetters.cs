namespace Toykhan.Hattat.Reports;

/// <summary>
/// Where the letters of a printed text are: one area for each printed line that has letters, from where its first letter is to where its last is.
/// The box of a text is often wider than its letters, so what the letters cover is not what the box covers.
/// </summary>
/// <remarks>
/// A line is put in the width of the box as the alignment says, by its letters: the spaces that end it hang over the edge and are not in its width.
/// The page counts across in whole 1/64 of a point, and a line that does not fill the box has half of what is left taken down to a whole one, so
/// the same steps are used here and the areas are where the glyphs are. Down, a line begins where the lines before it end, and goes up from its
/// baseline by 1.1 times the size of the text and down by 0.35 times it if that is more than the height of the line: the letters of a line that is
/// lower than its font go out of its box (a height of 1.0 or less is the case), and what they cover there is covered by the area. Only what a
/// layout and an element say is read: the width, the height, the baseline and the direction of a line, the size of the text, and the alignment of
/// the element.
/// </remarks>
internal static class TextLetters
{
    // The size of a step across, in units: 1/64 pt.
    private const long Step = ReportUnits.PerPoint / 64;

    // How far the letters of a line go above its baseline and under it, in tenths and hundredths of the size of the text: more than the tallest
    // capital with a mark over it, and than the longest tail of a letter.
    private const long AboveTenths = 11;
    private const long BelowHundredths = 35;

    /// <summary>Adds the areas of the lines of a text; a line that has no letters has none.</summary>
    /// <param name="areas">Where the areas are added, as left, right, top and bottom in units from the top left corner of the content area.</param>
    /// <param name="text">The element; its left edge, its width, its size and its alignment are read.</param>
    /// <param name="layout">The lines that are printed.</param>
    /// <param name="top">The top of the first line, in units from the top of the content area.</param>
    internal static void Add(List<(long Left, long Right, long Top, long Bottom)> areas, ReportTextElement text, TextLayout layout, long top)
    {
        var left = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.X)));
        var box = Fixed(ReportUnits.ToLength(ReportUnits.Of(text.Width)));
        var size = ReportUnits.Of(Length.Pt(text.Style.Size));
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
                    Math.Min(top, baseline - (size * AboveTenths / 10)),
                    Math.Max(top + (height * Step), baseline + (size * BelowHundredths / 100))));
            }

            top += height * Step;
        }
    }

    // A length in whole 1/64 of a point, as the page takes it.
    private static long Fixed(Length length) => (long)Math.Round(length.Points * 64, MidpointRounding.AwayFromZero);
}
