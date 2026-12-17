namespace Toykhan.Hattat.Reports;

/// <summary>
/// What the elements of one section paint, as areas on the page, so that a piece of a vertical line can be asked whether an element that comes after
/// it in its section paints some of it (and so lies over it), and whether one that comes before it does (and so lies under it). The areas are those
/// of the section as it is printed (the elements slide and stretch), and nothing outside the section is looked at, so the cost of a page is that of
/// its sections.
/// </summary>
/// <remarks>
/// <para>
/// What paints is what the page shows: a line (of either direction) whose color is not fully transparent, as its box; a rectangle's fill, as its
/// box, and its outline as the four bands along its edges, inside the rectangle (the inside of a rectangle that has only an outline paints nothing);
/// the box of a text that has a background that is not fully transparent, as it is printed; and the box of a picture that is drawn (all of the
/// box, also where the picture does not fill it). The letters of a text paint nothing here: the boxes of texts often lie over column lines, and the
/// line must stay one there.
/// </para>
/// <para>
/// The letters of a text are looked at apart from paint, and never keep the pieces of a rule from being one line. A text that is drawn before a
/// piece, over its area, has its letters under the piece, and one that is drawn after it has them over it; where the one line of a run is drawn
/// is chosen, among the places that keep what paints, so as to keep this too, if some place does. The place of the letters is the box of the text
/// as it is printed, whether or not the text has letters in it.
/// </para>
/// <para>
/// Paint that is opaque and of the color of the line is not counted: it cannot be told from the line, whichever comes first. The whole of the piece
/// is looked at, and not only an end of it. Along the piece, areas that only touch it do not meet it: the common length must be above 0 units. Across
/// it, an area that reaches to within a point of a side edge of the piece does meet it, because a side edge of a line is hardly ever on a pixel:
/// the pixel that it shares with the area beside it is the colors of both, and the one that is drawn last is the one that shows. A cell that is
/// filled up to the rule is so drawn on each side of it, and if the rule is drawn before the fill in one row and after it in the next, the rule is
/// thin in one and not in the other.
/// </para>
/// <para>
/// A section is looked at on its own: the sections of a page do not overlap, so an element of one does not paint over a piece of another. A section
/// that is higher than the body of a page is printed anyway and may run into the next one; that is not handled.
/// </para>
/// </remarks>
internal sealed class SectionPaint
{
    // How far from a side edge of a piece an area that is beside it is looked at as painting some of it: a point, which is a whole pixel at 72 dpi
    // and more at any finer grid, so that the pixel that the edge is in, and the one beside it, are the pixels of the area as well.
    private const long Reach = ReportUnits.PerPoint;

    private readonly record struct Area(int Element, long Left, long Right, long Top, long Bottom, Color Color);

    // In the order of the template, and so in the order of the index of the element that they come from (an element has none, one or five).
    private readonly List<Area> _areas = [];

    // The boxes of the texts, in the same order (an element has none or one).
    private readonly List<Area> _letters = [];

    /// <summary>Collects what the elements of a section paint.</summary>
    /// <param name="laid">The section as it is printed.</param>
    /// <param name="top">The top of the section, in units from the top of the content area.</param>
    /// <param name="images">The pictures of the elements, by their place in the section, or null if the section has none; a place that is null
    /// draws nothing.</param>
    internal SectionPaint(LaidOutSection laid, long top, DocumentImage?[]? images)
    {
        for (var i = 0; i < laid.Elements.Count; i++)
        {
            var element = laid.Elements[i];
            var y = top + element.Top;
            if (element.Element is ReportTextElement box && ReportUnits.Of(box.Width) > 0 && element.Height > 0)
            {
                var left = ReportUnits.Of(box.X);
                _letters.Add(new Area(i, left, left + ReportUnits.Of(box.Width), y, y + element.Height, Color.Transparent));
            }

            switch (element.Element)
            {
                case ReportTextElement { Background.Alpha: > 0 } text:
                    Add(i, ReportUnits.Of(text.X), ReportUnits.Of(text.Width), y, element.Height, text.Background);
                    break;
                case LineElement { Color.Alpha: > 0 } line when line.Orientation == LineOrientation.Vertical:
                    Add(i, ReportUnits.Of(line.X), ReportUnits.Of(line.Thickness), y, element.Height, line.Color);
                    break;
                case LineElement { Color.Alpha: > 0 } line:
                    Add(i, ReportUnits.Of(line.X), ReportUnits.Of(line.Length), y, element.Height, line.Color);
                    break;
                case RectangleElement rectangle:
                    AddRectangle(i, rectangle, y, element.Height);
                    break;
                case ImageElement image when images is not null && images[i] is not null:
                    // The box that is drawn: a size that is less than a unit is a unit.
                    Add(i, ReportUnits.Of(image.X), Math.Max(1, ReportUnits.Of(image.Width)), y, Math.Max(1, element.Height), Color.Transparent);
                    break;
            }
        }
    }

    /// <summary>Says whether an element that comes after a piece of a vertical line, in its section, paints some of the area of the piece.</summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the piece begins on the page, in units from the top of the content area.</param>
    /// <param name="bottom">Where the piece ends, in the same units.</param>
    /// <returns>True if something that comes after the line paints some of it.</returns>
    internal bool PaintsOver(int index, long left, long thickness, Color color, long top, long bottom) =>
        Meets(_areas, FirstAfter(_areas, index), _areas.Count, left, left + thickness, color, top, bottom, Reach);

    /// <summary>Says whether an element that comes before a piece of a vertical line, in its section, paints some of the area of the piece.</summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the piece begins on the page, in units from the top of the content area.</param>
    /// <param name="bottom">Where the piece ends, in the same units.</param>
    /// <returns>True if something that comes before the line paints some of it.</returns>
    internal bool PaintsUnder(int index, long left, long thickness, Color color, long top, long bottom) =>
        Meets(_areas, 0, FirstAfter(_areas, index - 1), left, left + thickness, color, top, bottom, Reach);

    /// <summary>Says whether the box of a text that comes after a piece of a vertical line, in its section, has some of the piece.</summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="top">Where the piece begins on the page, in units from the top of the content area.</param>
    /// <param name="bottom">Where the piece ends, in the same units.</param>
    /// <returns>True if the letters of a text that comes after the line are over some of it.</returns>
    internal bool LettersOver(int index, long left, long thickness, long top, long bottom) =>
        Meets(_letters, FirstAfter(_letters, index), _letters.Count, left, left + thickness, null, top, bottom, 0);

    /// <summary>Says whether the box of a text that comes before a piece of a vertical line, in its section, has some of the piece.</summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="top">Where the piece begins on the page, in units from the top of the content area.</param>
    /// <param name="bottom">Where the piece ends, in the same units.</param>
    /// <returns>True if the letters of a text that comes before the line are under some of it.</returns>
    internal bool LettersUnder(int index, long left, long thickness, long top, long bottom) =>
        Meets(_letters, 0, FirstAfter(_letters, index - 1), left, left + thickness, null, top, bottom, 0);

    // Whether one of the areas from one place up to another has some of the area of a piece, with the piece as wide as the reach is on each side of
    // it, and, if there is a color, not counting what is opaque and of that color.
    private static bool Meets(List<Area> areas, int from, int to, long left, long right, Color? color, long top, long bottom, long reach)
    {
        for (var i = from; i < to; i++)
        {
            var area = areas[i];
            if (color is { } same && area.Color.Alpha == byte.MaxValue && area.Color.Equals(same))
            {
                continue;
            }

            if (Math.Min(right + reach, area.Right) > Math.Max(left - reach, area.Left) && Math.Min(bottom, area.Bottom) > Math.Max(top, area.Top))
            {
                return true;
            }
        }

        return false;
    }

    // The first area of an element that comes after the one at a place (the areas before it are those of the elements up to it): a binary search, as
    // the areas are in the order of the elements.
    private static int FirstAfter(List<Area> areas, int index)
    {
        int low = 0, high = areas.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (areas[middle].Element > index)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    private void Add(int element, long left, long width, long top, long height, Color color)
    {
        if (width > 0 && height > 0)
        {
            _areas.Add(new Area(element, left, left + width, top, top + height, color));
        }
    }

    // The fill is the whole box. The outline is drawn inside the box, so its four bands are as wide as the outline and are cut at the box; a band
    // that is wider than the box is the box.
    private void AddRectangle(int element, RectangleElement rectangle, long top, long height)
    {
        var left = ReportUnits.Of(rectangle.X);
        var width = ReportUnits.Of(rectangle.Width);
        if (rectangle.Fill.Alpha > 0)
        {
            Add(element, left, width, top, height, rectangle.Fill);
        }

        var stroke = ReportUnits.Of(rectangle.StrokeWidth);
        if (rectangle.Stroke.Alpha > 0 && stroke > 0)
        {
            var across = Math.Min(stroke, height);
            var along = Math.Min(stroke, width);
            Add(element, left, width, top, across, rectangle.Stroke);
            Add(element, left, width, top + height - across, across, rectangle.Stroke);
            Add(element, left, along, top, height, rectangle.Stroke);
            Add(element, left + width - along, along, top, height, rectangle.Stroke);
        }
    }
}
