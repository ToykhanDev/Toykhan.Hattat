namespace Toykhan.Hattat.Reports;

/// <summary>
/// A piece of a vertical line, as it is on a page: an opaque vertical line that is printed with a height above 0. The lines of a template that go
/// from the top of a section to the bottom of it, one under the other in sections that lie one under the other, are pieces of one rule.
/// </summary>
/// <param name="Section">The place of the section in the sections of the page, in the order of drawing.</param>
/// <param name="Element">The place of the line in its section.</param>
/// <param name="Left">The left edge, in units.</param>
/// <param name="Thickness">The thickness, in units.</param>
/// <param name="Color">The color.</param>
/// <param name="Pattern">The pattern of the line.</param>
/// <param name="Top">Where the piece begins, in units from the top of the content area.</param>
/// <param name="Bottom">Where the piece ends, in the same units.</param>
internal readonly record struct LinePiece(
    int Section, int Element, long Left, long Thickness, Color Color, LinePattern Pattern, long Top, long Bottom);
