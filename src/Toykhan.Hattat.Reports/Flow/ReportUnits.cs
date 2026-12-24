namespace Toykhan.Hattat.Reports;

/// <summary>
/// The unit in which the engine measures and adds: 1/65,536 of a point, in a <see cref="long"/>. Every length of the layout is turned into it once,
/// downward, and the layout adds and compares whole numbers, so the same report has the same pages on every system (a sum of <see cref="double"/>
/// values would not). A <see cref="Length"/> is used at the edges only: what the template says, and what is put on a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Margins of the comparisons.</b> A length that is a whole number of tenths of a millimetre does not come out as a whole number of units, and the
/// rounding of many lengths that are added is more than a unit. Two margins, which only this class applies, take it: a section that passes the place
/// that is left by at most <see cref="FitTolerance"/> (0.1 mm) fits (<see cref="Fits"/>), and an element whose bottom edge passes the top edge of
/// another by at most <see cref="OrderTolerance"/> (0.05 mm) is above it (<see cref="IsAbove"/>). The code that lays out and divides into pages does
/// not write the margins, so there is one place to read them.
/// </para>
/// <para>
/// <b>Limit.</b> A length of more than <see cref="Limit"/> units (about 6.1e10 points, which is the range of the positions that a page keeps) is the
/// same as the limit, so the sum of the lengths of any template, even of thousands of them that are all at the limit, does not overflow a
/// <see cref="long"/>, and every number that is made here is held by a <see cref="double"/> without a loss.
/// </para>
/// </remarks>
internal static class ReportUnits
{
    /// <summary>The number of units in a point.</summary>
    internal const long PerPoint = 65_536;

    /// <summary>0.1 mm in units (18,577.13, as the whole units of it): how much a section may pass the place that is left and still fit.</summary>
    internal const long FitTolerance = 18_577;

    /// <summary>
    /// 0.05 mm in units (9,288.57, to the nearest unit): how much the bottom edge of an element may pass the top edge of another that it is still
    /// above it.
    /// </summary>
    internal const long OrderTolerance = 9_289;

    /// <summary>
    /// The most units that a length has, in either direction: 4e15, which is about 6.1e10 points. A <see cref="double"/> holds it exactly.
    /// </summary>
    internal const long Limit = 4_000_000_000_000_000;

    /// <summary>The length in units, rounded down (a negative length goes to the smaller number: -0.5 unit is -1).</summary>
    /// <param name="value">The length.</param>
    /// <returns>The number of units; between <c>-</c><see cref="Limit"/> and <see cref="Limit"/>.</returns>
    internal static long Of(Length value) => (long)Math.Clamp(Math.Floor(value.Points * PerPoint), -(double)Limit, Limit);

    /// <summary>
    /// The length that a number of units is: exactly, for any number that a <see cref="double"/> holds without a loss (up to 2^53, and so every
    /// number that <see cref="Of"/> gives).
    /// </summary>
    /// <param name="units">The number of units.</param>
    /// <returns>The length.</returns>
    internal static Length ToLength(long units) => Length.Pt((double)units / PerPoint);

    /// <summary>
    /// The longest that a vertical line or side of a pattern is drawn on a page of this size, from its top: the height of the page, in units. What is
    /// beyond it is off the page, and its dashes would be counted against the limit of a line. The check of the template tries such a line at this
    /// length and the drawing cuts it there.
    /// </summary>
    /// <param name="page">The size of the page of the template.</param>
    /// <returns>The number of units.</returns>
    internal static long PatternCut(PageSize page) => Of(page.Height);

    /// <summary>
    /// Whether what is needed fits in what is available: <paramref name="needed"/> passes <paramref name="available"/> by at most
    /// <see cref="FitTolerance"/>.
    /// </summary>
    /// <param name="needed">The units that are needed.</param>
    /// <param name="available">The units that are left.</param>
    /// <returns>True if it fits.</returns>
    internal static bool Fits(long needed, long available) => needed <= available + FitTolerance;

    /// <summary>
    /// Whether an element is above another, as far as places go: its bottom edge passes the top edge of the other by at most
    /// <see cref="OrderTolerance"/>, or does not reach it. Whether the element is before the other in the order of the calculation (the same place is
    /// told by the order of the template) is for the caller.
    /// </summary>
    /// <param name="bottomOfUpper">The bottom edge of the element that may be above, in units from the same place as the other edge.</param>
    /// <param name="topOfLower">The top edge of the other element.</param>
    /// <returns>True if the first is above the second.</returns>
    internal static bool IsAbove(long bottomOfUpper, long topOfLower) => bottomOfUpper <= topOfLower + OrderTolerance;
}
