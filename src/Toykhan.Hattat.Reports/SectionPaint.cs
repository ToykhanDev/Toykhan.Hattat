namespace Toykhan.Hattat.Reports;

/// <summary>
/// What the elements of one section paint, as areas on the page, so that the end of a vertical line can be asked whether an element that comes
/// after the line paints over it. The areas are those of the section as it is printed (the elements slide and stretch), and nothing outside the
/// section is looked at, so the cost of a page is that of its sections.
/// </summary>
/// <remarks>
/// <para>
/// What paints is what the page shows: a line (of either direction) whose color is not fully transparent, as its box; a rectangle's fill, as its
/// box, and its outline as the four bands along its edges, inside the rectangle (the inside of a rectangle that has only an outline paints nothing);
/// the box of a text that has a background that is not fully transparent, as it is printed; and the box of a picture that is drawn (all of the
/// box, also where the picture does not fill it). The letters of a text paint nothing here: the boxes of texts often lie over column lines, and the
/// join must stay there.
/// </para>
/// <para>
/// Paint that is opaque and of the color of the line is not counted: the line cannot cut it. Areas that only touch do not meet; the common area must
/// be above 0 units.
/// </para>
/// </remarks>
internal sealed class SectionPaint
{
    private readonly record struct Area(int Element, long Left, long Right, long Top, long Bottom, Color Color);

    // In the order of the template, and so in the order of the index of the element that they come from (an element has none, one or five).
    private readonly List<Area> _areas = [];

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

    /// <summary>
    /// Says whether an element that comes after a vertical line, in its section, paints over the end of the line: its last point, or all of it if it
    /// is shorter.
    /// </summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the line begins on the page, in units from the top of the content area.</param>
    /// <param name="length">The length of the line as it is printed, in units.</param>
    /// <returns>True if the end of the line is painted over.</returns>
    internal bool IsPaintedOver(int index, long left, long thickness, Color color, long top, long length)
    {
        var bottom = top + length;
        var endTop = bottom - Math.Min(VerticalLineJoins.Overlap, length);
        var right = left + thickness;
        var from = FirstAfter(index);
        for (var i = from; i < _areas.Count; i++)
        {
            var area = _areas[i];
            if (area.Color.Alpha == byte.MaxValue && area.Color.Equals(color))
            {
                continue;
            }

            if (Math.Min(right, area.Right) > Math.Max(left, area.Left) && Math.Min(bottom, area.Bottom) > Math.Max(endTop, area.Top))
            {
                return true;
            }
        }

        return false;
    }

    // The first area of an element that comes after the one at a place: a binary search, as the areas are in the order of the elements.
    private int FirstAfter(int index)
    {
        int low = 0, high = _areas.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (_areas[middle].Element > index)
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
