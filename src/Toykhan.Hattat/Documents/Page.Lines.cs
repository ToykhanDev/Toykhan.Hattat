namespace Toykhan.Hattat;

// The lines and rectangles of a page.
public sealed partial class Page
{
    /// <summary>Puts a straight line on the page, with flat ends. A line that cannot be seen (it has no thickness or a fully transparent colour) is accepted and draws nothing.</summary>
    /// <param name="x1">The x of the first end.</param>
    /// <param name="y1">The y of the first end.</param>
    /// <param name="x2">The x of the second end.</param>
    /// <param name="y2">The y of the second end.</param>
    /// <param name="thickness">The thickness; 0 or more.</param>
    /// <param name="color">The colour.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is negative.</exception>
    public void AddLine(Length x1, Length y1, Length x2, Length y2, Length thickness, Color color)
    {
        if (!(thickness.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(thickness), thickness, "The thickness of a line must not be negative.");
        }

        var thicknessFixed = Fx(thickness);
        if (color.Alpha == 0 || thicknessFixed == 0)
        {
            return;
        }

        _entries.Add(new LineEntry(Fx(x1), Fx(y1), Fx(x2), Fx(y2), thicknessFixed, color));
    }

    /// <summary>
    /// Puts a rectangle on the page. A rectangle that cannot be seen (no fill, and no outline or an outline that has no width) is accepted
    /// and draws nothing. The outline is drawn inside the rectangle.
    /// </summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rectangle"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width, the height or the stroke width of the rectangle is negative.</exception>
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

        var strokeWidth = Fx(rectangle.StrokeWidth);
        var fillSeen = rectangle.Fill.Alpha > 0;
        var strokeSeen = rectangle.Stroke.Alpha > 0 && strokeWidth > 0;
        if (!fillSeen && !strokeSeen)
        {
            return;
        }

        _entries.Add(new RectEntry(
            Fx(rectangle.X),
            Fx(rectangle.Y),
            Fx(rectangle.Width),
            Fx(rectangle.Height),
            fillSeen ? rectangle.Fill : Color.Transparent,
            strokeSeen ? rectangle.Stroke : Color.Transparent,
            strokeSeen ? strokeWidth : 0));
    }
}
