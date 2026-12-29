namespace Toykhan.Hattat.Reports;

/// <summary>What lies under and over a piece of a vertical line in its own section, as the places in the section of the elements that do.</summary>
/// <param name="LastUnder">The last element before the piece that has paint across or beside it, or letters over it; -1 if there is none.</param>
/// <param name="FirstAcross">The first element after the piece that has paint or letters across it; <see cref="int.MaxValue"/> if none.</param>
/// <param name="LastBeside">The last element after the piece that has paint or letters beside it; -1 if there is none.</param>
internal readonly record struct PieceFacts(int LastUnder, int FirstAcross, int LastBeside)
{
    /// <summary>A piece that has nothing under it or over it.</summary>
    internal static readonly PieceFacts None = new(-1, int.MaxValue, -1);
}

/// <summary>
/// What the elements of one section paint, as areas on the page, and where their letters are, so that a piece of a vertical line can be asked what
/// lies under it (the elements before it in its section) and what lies over it (the elements after it). The areas are those of the section as it is
/// printed (the elements slide and stretch), and nothing outside the section is looked at.
/// </summary>
/// <remarks>
/// <para>
/// What paints is what the page shows: a line (of either direction) whose color is not fully transparent, as its box; a rectangle's fill, as its
/// box, and its outline as the four bands along its edges, inside the rectangle (the inside of a rectangle that has only an outline paints nothing);
/// the box of a text that has a background that is not fully transparent, as it is printed; and the box of a picture that is drawn (all of the box,
/// also where the picture does not fill it). Paint that is opaque and of the color of the piece is not counted: it cannot be told from the piece,
/// whichever comes first. Along a piece, areas that only touch it do not meet it: the common length must be above 0 units.
/// </para>
/// <para>
/// Sideways, paint that meets a piece is beside it or across it. A stroke (a line of either direction, or one of the four bands of an outline) that
/// overlaps the piece, or lies anywhere within a point of a side of it, is across it: it is a stroke that the piece must not cut, and the page shows
/// where one ends on the piece, even where it stops a hair short. Any other paint is across it when it lies wholly inside the piece, however thin,
/// or overlaps it by more than half of its thickness or more than a point, whichever is less (a unit more is allowed, for rounding). Else it is
/// beside it, as the cells of a table are where the piece is centred on the border of two cells: they reach to within a point of a side edge of
/// the piece, or overlap it by no more than that. An element is across a piece if any of its areas is, and beside it if not.
/// </para>
/// <para>
/// The letters of a text that has no background are the lines that it prints, from their first letter to their last, taken half a point in from
/// each end, and from the top of the ink of the line to the bottom of it (see <see cref="TextLetters"/>). They are looked at where they overlap the
/// piece by more than the page can tell from none (two steps of 1/64 pt), and are across it when they overlap it by more than paint beside it does
/// or lie wholly inside it (a narrow letter on a thick rule), and beside it when they do not. A text that has a background paints it, and its letters
/// are not looked at. The sections of a page do not overlap, so only the section of a piece is looked at (a section that is higher than the body of a
/// page may run into the next one, which is not handled), and the cost is that of the elements of the section for each piece.
/// </para>
/// </remarks>
internal sealed class SectionPaint
{
    // How far from a side edge of a piece paint that is beside it is looked at as meeting it: a point, which is a whole pixel at 72 dpi and more at
    // any finer grid.
    private const long Reach = ReportUnits.PerPoint;

    // How far in from each end of a line the letters are taken to be: half a point, for the room that the shape of a letter does not fill.
    private const long Margin = ReportUnits.PerPoint / 2;

    // How far letters must overlap a piece to be looked at: two steps of the page, 1/64 pt each, for the rounding that puts them where they are.
    private const long Slack = 2 * ReportUnits.PerPoint / 64;

    // A stroke is an area that a piece of a vertical line must not be drawn over: a line, or one of the bands of an outline.
    private readonly record struct Area(int Element, long Left, long Right, long Top, long Bottom, Color Color, bool Stroke);

    // In the order of the template, and so in the order of the index of the element that they come from (an element has none, one or five).
    private readonly List<Area> _areas = [];

    // The letters of the texts that have no background, in the same order (a text has one for each of its lines that has letters).
    private readonly List<Area> _letters = [];

    /// <summary>Collects what the elements of a section paint and where their letters are.</summary>
    /// <param name="section">The section as it is put on its page.</param>
    internal SectionPaint(PageSection section)
    {
        var laid = section.Layout;
        for (var i = 0; i < laid.Elements.Count; i++)
        {
            var element = laid.Elements[i];
            var y = section.Top + element.Top;
            switch (element.Element)
            {
                case ReportTextElement { Background.Alpha: > 0 } text:
                    Add(_areas, i, ReportUnits.Of(text.X), ReportUnits.Of(text.Width), y, element.Height, text.Background);
                    break;
                case ReportTextElement text:
                    AddLetters(i, text, element, section);
                    break;
                case LineElement { Color.Alpha: > 0 } line when line.Orientation == LineOrientation.Vertical:
                    Add(_areas, i, ReportUnits.Of(line.X), ReportUnits.Of(line.Thickness), y, element.Height, line.Color, true);
                    break;
                case LineElement { Color.Alpha: > 0 } line:
                    Add(_areas, i, ReportUnits.Of(line.X), ReportUnits.Of(line.Length), y, element.Height, line.Color, true);
                    break;
                case RectangleElement rectangle:
                    AddRectangle(i, rectangle, y, element.Height);
                    break;
                // An opacity that rounds to 0 of 255 draws nothing (Page.AddImage), so such an image is no paint.
                case ImageElement { Opacity: >= 0.5 / 255 } image when section.Images is { } images && images[i] is not null:
                    // The box that is drawn: a size that is less than a unit is a unit.
                    var width = Math.Max(1, ReportUnits.Of(image.Width));
                    Add(_areas, i, ReportUnits.Of(image.X), width, y, Math.Max(1, element.Height), Color.Transparent);
                    break;
            }
        }
    }

    /// <summary>Says what lies under and over a piece of a vertical line.</summary>
    /// <param name="index">The place of the line in the section.</param>
    /// <param name="left">The left edge of the line, in units.</param>
    /// <param name="thickness">The thickness of the line, in units.</param>
    /// <param name="color">The color of the line.</param>
    /// <param name="top">Where the piece begins on the page, in units from the top of the content area.</param>
    /// <param name="bottom">Where the piece ends, in the same units.</param>
    /// <returns>The elements of the section that are under the piece, and those that are over it.</returns>
    internal PieceFacts Of(int index, long left, long thickness, Color color, long top, long bottom)
    {
        var right = left + thickness;
        var facts = PieceFacts.None;

        // The areas of one element come together, and an element that has any area across the piece is across it, whatever else of it is beside it.
        var (element, across, beside) = (-1, false, false);
        foreach (var area in _areas)
        {
            if (area.Element == index
                || (area.Color.Alpha == byte.MaxValue && area.Color.Equals(color))
                || Math.Min(bottom, area.Bottom) <= Math.Max(top, area.Top)
                || Math.Min(right + Reach, area.Right) <= Math.Max(left - Reach, area.Left))
            {
                continue;
            }

            if (area.Element != element)
            {
                facts = Note(facts, index, element, across, beside);
                (element, across, beside) = (area.Element, false, false);
            }

            var overlap = Math.Min(right, area.Right) - Math.Max(left, area.Left);
            var inside = overlap > 1 && area.Left >= left && area.Right <= right;
            var over = area.Stroke || inside || IsAcross(overlap, thickness);
            (across, beside) = (across || over, beside || !over);
        }

        facts = Note(facts, index, element, across, beside);
        (element, across, beside) = (-1, false, false);
        foreach (var area in _letters)
        {
            var overlap = Math.Min(right, area.Right) - Math.Max(left, area.Left);
            if (area.Element == index || overlap <= Slack || Math.Min(bottom, area.Bottom) <= Math.Max(top, area.Top))
            {
                continue;
            }

            // Letters that overlap the piece are under it if they come before it, and over it if they come after it: across it, or beside it.
            if (area.Element != element)
            {
                facts = Note(facts, index, element, across, beside);
                (element, across, beside) = (area.Element, false, false);
            }

            // A letter that lies wholly inside the piece is across it, however narrow: the piece would hide it, as it hides paint that is as thin.
            var over = IsAcross(overlap, thickness) || (area.Left >= left && area.Right <= right);
            (across, beside) = (across || over, beside || !over);
        }

        return Note(facts, index, element, across, beside);
    }

    // Across a piece is more than half of its thickness or more than a point, whichever is less, with a unit for rounding.
    private static bool IsAcross(long overlap, long thickness) => overlap > Math.Min(thickness / 2, Reach) + 1;

    private static PieceFacts Note(PieceFacts facts, int index, int element, bool across, bool beside)
    {
        if (element < 0)
        {
            return facts;
        }

        if (element < index)
        {
            return facts with { LastUnder = Math.Max(facts.LastUnder, element) };
        }

        if (across)
        {
            return facts with { FirstAcross = Math.Min(facts.FirstAcross, element) };
        }

        return beside ? facts with { LastBeside = Math.Max(facts.LastBeside, element) } : facts;
    }

    // The letters of a text that has no background: the lines that it prints, each taken in from its ends.
    private void AddLetters(int index, ReportTextElement text, LaidOutElement element, PageSection section)
    {
        var layout = element.Text;
        var top = section.Top + element.TextTop;
        if (text is PageNumberElement)
        {
            // The text of a page number is known when the pages are counted, and is put in its box as the page says.
            var placed = section.Numbers?[index];
            layout = placed?.Layout;
            top = section.Top + element.Top + (placed?.Offset ?? 0);
        }

        if (layout is null)
        {
            return;
        }

        var lines = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(lines, text, layout, top);
        foreach (var (left, right, lineTop, lineBottom) in lines)
        {
            if (right - left > 2 * Margin)
            {
                _letters.Add(new Area(index, left + Margin, right - Margin, lineTop, lineBottom, Color.Transparent, false));
            }
        }
    }

    private static void Add(List<Area> areas, int element, long left, long width, long top, long height, Color color, bool stroke = false)
    {
        if (width > 0 && height > 0)
        {
            areas.Add(new Area(element, left, left + width, top, top + height, color, stroke));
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
            Add(_areas, element, left, width, top, height, rectangle.Fill);
        }

        var stroke = ReportUnits.Of(rectangle.StrokeWidth);
        if (rectangle.Stroke.Alpha > 0 && stroke > 0)
        {
            var across = Math.Min(stroke, height);
            var along = Math.Min(stroke, width);
            Add(_areas, element, left, width, top, across, rectangle.Stroke, true);
            Add(_areas, element, left, width, top + height - across, across, rectangle.Stroke, true);
            Add(_areas, element, left, along, top, height, rectangle.Stroke, true);
            Add(_areas, element, left + width - along, along, top, height, rectangle.Stroke, true);
        }
    }
}
