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
/// and ends where this one begins, or one unit before it (a gap of one unit is a join; an overlap of one unit, and a gap of two units or more,
/// are not). It goes up by <see cref="Overlap"/>, or by the length of the earlier line if that is less. A line that is not opaque is drawn as it
/// is, and is not kept: two layers of it would show as a darker band. The overlap is worked out from the true ends and the true lengths of the
/// lines, not from where they were drawn, so a row of three sections, each with a line, is joined at both places by the same amount. Of several
/// earlier lines that end at the place or one unit before it, the longest decides.
/// </para>
/// <para>
/// A line whose end is painted over is not kept either (see <see cref="SectionPaint"/>): a line that went up over it would cut what an element
/// that comes after it in its section painted there, such as a black line along the bottom of a row under grey column lines. The line itself is
/// drawn as any other is, and is joined to the line above it; only the lines that would go on from it begin at their own tops.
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
    // line ends (the place at which the next begins, or one unit after it). The value is the longest true length of the lines that end there.
    private readonly Dictionary<(long Left, long Thickness, Color Color, long End), long> _lengths = [];

    /// <summary>
    /// Says where a vertical line is drawn from, and keeps the line for the lines that go on from it.
    /// </summary>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the line begins in the layout, in units from the top of the content area.</param>
    /// <param name="length">The length of the line in the layout, in units.</param>
    /// <param name="paintedOver">Whether an element that comes after the line paints over its end (see <see cref="SectionPaint"/>): the line is then
    /// not kept, so that a line that begins where it ends is drawn from its own top. The line itself is joined to an earlier one all the
    /// same.</param>
    /// <returns>Where to draw the line from, in the same units: <paramref name="top"/>, or a little above it.</returns>
    internal long Start(long left, long thickness, Color color, long top, long length, bool paintedOver = false)
    {
        if (color.Alpha != byte.MaxValue)
        {
            return top;
        }

        // Two lines that are meant to meet may be a unit apart: the Y, the length and the height of a design in millimetres are each rounded down
        // to a unit, so a line can end one unit short of its section. The page cannot tell one unit from none, so a line that ends one unit before
        // this one begins is joined as one that ends where it begins. A line that ends one unit after is not: that does not come of the rounding.
        var start = top;
        var earlier = Math.Max(LengthEndingAt(left, thickness, color, top), LengthEndingAt(left, thickness, color, top - 1));
        if (earlier > 0)
        {
            start = top - Math.Min(Overlap, earlier);
        }

        if (length > 0 && !paintedOver)
        {
            ref var longest = ref CollectionsMarshal.GetValueRefOrAddDefault(_lengths, (left, thickness, color, top + length), out _);
            longest = Math.Max(longest, length);
        }

        return start;
    }

    // The longest line that ends at a place, or 0 if there is none (a line that is kept has a length above 0).
    private long LengthEndingAt(long left, long thickness, Color color, long end) =>
        _lengths.TryGetValue((left, thickness, color, end), out var length) ? length : 0;
}
