using System.Globalization;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat;

// The lines and rectangles of a page.
public sealed partial class Page
{
    // The most dashes that a line or a side of an outline may be made of: more make a file and a drawing of a size that a slip of a number would
    // give.
    private const long MostDashes = 100_000;

    /// <summary>
    /// Puts a straight line on the page, with flat ends. A line that cannot be seen (it has no thickness or a fully transparent colour) is accepted
    /// and draws nothing.
    /// </summary>
    /// <param name="x1">The x of the first end.</param>
    /// <param name="y1">The y of the first end.</param>
    /// <param name="x2">The x of the second end.</param>
    /// <param name="y2">The y of the second end.</param>
    /// <param name="thickness">The thickness; 0 or more.</param>
    /// <param name="color">The colour.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is negative.</exception>
    public void AddLine(Length x1, Length y1, Length x2, Length y2, Length thickness, Color color) =>
        AddLine(x1, y1, x2, y2, thickness, color, LinePattern.Solid);

    /// <summary>
    /// Puts a straight line of a pattern on the page, with flat ends. The pattern starts at the first end, and the last dash ends at the second
    /// one, where it may be cut. A line that cannot be seen (it has no thickness or a fully transparent colour) is accepted and draws nothing.
    /// </summary>
    /// <param name="x1">The x of the first end.</param>
    /// <param name="y1">The y of the first end.</param>
    /// <param name="x2">The x of the second end.</param>
    /// <param name="y2">The y of the second end.</param>
    /// <param name="thickness">The thickness; 0 or more.</param>
    /// <param name="color">The colour.</param>
    /// <param name="pattern">The pattern of dashes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is negative.</exception>
    /// <exception cref="ArgumentException">The line would be made of more than 100 000 dashes.</exception>
    public void AddLine(Length x1, Length y1, Length x2, Length y2, Length thickness, Color color, LinePattern pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (!(thickness.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(thickness), thickness, "The thickness of a line must not be negative.");
        }

        var thicknessFixed = Fx(thickness);
        if (color.Alpha == 0 || thicknessFixed == 0)
        {
            return;
        }

        var (dash, gap) = pattern.Lengths(thicknessFixed);
        var (fromX, fromY, toX, toY) = (Fx(x1), Fx(y1), Fx(x2), Fx(y2));
        if (dash > 0)
        {
            double across = toX - fromX;
            double down = toY - fromY;
            var length = Math.Sqrt((across * across) + (down * down));
            if (length > (double)MostDashes * (dash + gap))
            {
                throw TooManyDashes("A line", length, dash, gap, nameof(pattern));
            }
        }

        _entries.Add(new LineEntry(fromX, fromY, toX, toY, thicknessFixed, color, dash, gap));
    }

    /// <summary>
    /// Puts a rectangle on the page. A rectangle that cannot be seen (no fill, and no outline or an outline that has no width) is accepted
    /// and draws nothing. The outline is drawn inside the rectangle.
    /// </summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rectangle"/>, or its stroke pattern, is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width, the height or the stroke width of the rectangle is negative.</exception>
    /// <exception cref="ArgumentException">A side of the outline would be made of more than 100 000 dashes.</exception>
    public void AddRectangle(Rectangle rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);
        if (!(rectangle.Width.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.Width, "The width of a rectangle must not be negative.");
        }

        if (!(rectangle.Height.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.Height, "The height of a rectangle must not be negative.");
        }

        if (!(rectangle.StrokeWidth.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.StrokeWidth, "The stroke width of a rectangle must not be negative.");
        }

        if (rectangle.StrokePattern is null)
        {
            throw new ArgumentNullException(nameof(rectangle), "The stroke pattern of the rectangle is null.");
        }

        var strokeWidth = Fx(rectangle.StrokeWidth);
        var fillSeen = rectangle.Fill.Alpha > 0;
        var strokeSeen = rectangle.Stroke.Alpha > 0 && strokeWidth > 0;
        if (!fillSeen && !strokeSeen)
        {
            return;
        }

        var (width, height) = (Fx(rectangle.Width), Fx(rectangle.Height));

        // A frame that has no inside is all outline: there are no sides between corners to put dashes on.
        var (dash, gap) = strokeSeen && width > 2 * strokeWidth && height > 2 * strokeWidth
            ? rectangle.StrokePattern.Lengths(strokeWidth)
            : (0, 0);
        if (dash > 0)
        {
            var longest = Math.Max(width, height) - (2 * strokeWidth);
            if (longest > MostDashes * (dash + gap))
            {
                throw TooManyDashes("A side of a rectangle", longest, dash, gap, nameof(rectangle));
            }
        }

        _entries.Add(new RectEntry(
            Fx(rectangle.X),
            Fx(rectangle.Y),
            width,
            height,
            fillSeen ? rectangle.Fill : Color.Transparent,
            strokeSeen ? rectangle.Stroke : Color.Transparent,
            strokeSeen ? strokeWidth : 0,
            dash,
            gap));
    }

    private static ArgumentException TooManyDashes(string what, double lengthFixed, long dash, long gap, string parameter) => new(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{what} of {lengthFixed / Fixed.One} pt with dashes of {(double)dash / Fixed.One} pt and gaps of {(double)gap / Fixed.One} pt "
                + $"would have more than {MostDashes} dashes."),
        parameter);

    // The items of a rectangle. A dashed outline is one path of squares and dashes that do not lie over each other, filled with the colour of the
    // outline, over the fill if there is one.
    private void AddRectangleItems(List<DisplayItem> items, RectEntry rect)
    {
        var dashed = rect.Dash > 0;
        if (!dashed || rect.Fill.Alpha > 0)
        {
            items.Add(new RectItem(
                X(rect.X),
                Y(rect.Y),
                Saturate(rect.Width),
                Saturate(rect.Height),
                rect.Fill,
                dashed ? Color.Transparent : rect.Stroke,
                dashed ? 0 : Saturate(rect.StrokeWidth)));
        }

        if (dashed)
        {
            items.Add(new PathItem(Outline(rect), rect.Stroke, EvenOdd: false, Color.Transparent, Stroke: null));
        }
    }

    // The corner squares, then the dashes of the top and bottom sides from left to right, then those of the left and right ones from top to bottom.
    private PathShape Outline(RectEntry rect)
    {
        var verbs = new List<PathVerb>();
        var points = new List<int>();
        var stroke = rect.StrokeWidth;
        var (left, top) = (rect.X, rect.Y);
        var (right, bottom) = (left + rect.Width - stroke, top + rect.Height - stroke);

        void Add(long x, long y, long width, long height)
        {
            var (x0, y0, x1, y1) = (X(x), Y(y), X(x + width), Y(y + height));
            verbs.AddRange([PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close]);
            points.AddRange([x0, y0, x1, y0, x1, y1, x0, y1]);
        }

        Add(left, top, stroke, stroke);
        Add(right, top, stroke, stroke);
        Add(right, bottom, stroke, stroke);
        Add(left, bottom, stroke, stroke);
        foreach (var at in DashStarts(rect.Width - (2 * stroke), rect.Dash, rect.Gap))
        {
            Add(left + stroke + at, top, rect.Dash, stroke);
            Add(left + stroke + at, bottom, rect.Dash, stroke);
        }

        foreach (var at in DashStarts(rect.Height - (2 * stroke), rect.Dash, rect.Gap))
        {
            Add(left, top + stroke + at, stroke, rect.Dash);
            Add(right, top + stroke + at, stroke, rect.Dash);
        }

        return new PathShape(verbs, points);
    }

    // Where the dashes of a side start, counted from the corner before it. The side starts and ends with a gap. The number of dashes is the one
    // whose gaps are nearest to the gap of the pattern, but no more than leave every gap 1/64 pt; the room that is left is spread over the gaps,
    // the first of which take the units that do not divide.
    private static IEnumerable<long> DashStarts(long length, long dash, long gap)
    {
        var rounded = (long)Math.Round((double)(length - gap) / (dash + gap), MidpointRounding.AwayFromZero);
        var count = Math.Max(0, Math.Min(rounded, (length - 1) / (dash + 1)));
        var room = length - (count * dash);
        long at = 0;
        for (var i = 0; i < count; i++)
        {
            at += (room / (count + 1)) + (i < room % (count + 1) ? 1 : 0);
            yield return at;
            at += dash;
        }
    }
}
