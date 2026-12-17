using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The vertical lines that were drawn on one page, so that a line that goes on from another one is joined to it. A column rule of a report is a
/// vertical line in each of the sections that lie one under the other, and where one ends and the next begins is a place that no pixel of the page
/// has: the pixel row there is covered in part by the end of the first line and in part by the beginning of the second, and the two partial
/// coverages do not add up to a whole one, so a pale seam shows across the rule. A line that begins where an earlier one ended is drawn from a
/// little higher instead, and covers the end of the earlier one. Where a line ends, and where each line is in the layout, does not change.
/// </summary>
/// <remarks>
/// <para>
/// A line is joined to an earlier one that was drawn on the same page, is opaque, has the same left edge, the same thickness and the same color,
/// and ends exactly (in units) where this one begins; a gap or an overlap of one unit is no join. It goes up by <see cref="Overlap"/>, or by the
/// length of the earlier line if that is less. A line that is not opaque is drawn as it is, and is not kept: two layers of it would show as a
/// darker band. The overlap is worked out from the true ends and the true lengths of the lines, not from where they were drawn, so a row of
/// three sections, each with a line, is joined at both places by the same amount. Of several earlier lines that end at the same place, the
/// longest decides.
/// </para>
/// <para>
/// The state is one object for a page: the report header, the page header, the body and the page footer are all drawn with it, in the order in
/// which they are drawn, and a line of the next page is never joined to one of this page. A line is found by a dictionary, so the cost of a
/// line is a lookup, however many lines the page has.
/// </para>
/// </remarks>
internal sealed class VerticalLineJoins
{
    /// <summary>How much higher a line that goes on from another is drawn, in units: 1 point.</summary>
    internal const long Overlap = ReportUnits.PerPoint;

    // The lines that are drawn, by what a line that goes on from one must have the same: the left edge, the thickness, the color, and where the
    // line ends (the place at which the next begins). The value is the longest true length of the lines that end there.
    private readonly Dictionary<(long Left, long Thickness, Color Color, long End), long> _lengths = [];

    /// <summary>
    /// Says where a vertical line is drawn from, and keeps the line for the lines that go on from it.
    /// </summary>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the line begins in the layout, in units from the top of the content area.</param>
    /// <param name="length">The length of the line in the layout, in units.</param>
    /// <returns>Where to draw the line from, in the same units: <paramref name="top"/>, or a little above it.</returns>
    internal long Start(long left, long thickness, Color color, long top, long length)
    {
        if (color.Alpha != byte.MaxValue)
        {
            return top;
        }

        var start = top;
        if (_lengths.TryGetValue((left, thickness, color, top), out var earlier))
        {
            start = top - Math.Min(Overlap, earlier);
        }

        if (length > 0)
        {
            ref var longest = ref CollectionsMarshal.GetValueRefOrAddDefault(_lengths, (left, thickness, color, top + length), out _);
            longest = Math.Max(longest, length);
        }

        return start;
    }
}
