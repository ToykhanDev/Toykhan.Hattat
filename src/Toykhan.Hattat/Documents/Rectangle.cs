namespace Toykhan.Hattat;

/// <summary>
/// A rectangle on a page, filled, outlined or both. A colour that is fully transparent draws nothing, and so does an outline of no
/// width; a rectangle that would draw nothing is left out of what is drawn.
/// </summary>
public sealed record Rectangle
{
    /// <summary>The distance of the left edge from the left edge of the content area of the page.</summary>
    public Length X { get; init; }

    /// <summary>The distance of the top edge from the top edge of the content area of the page (it grows downward).</summary>
    public Length Y { get; init; }

    /// <summary>The width; 0 or more.</summary>
    public required Length Width { get; init; }

    /// <summary>The height; 0 or more.</summary>
    public required Length Height { get; init; }

    /// <summary>The colour of the inside. The default is fully transparent: no fill.</summary>
    public Color Fill { get; init; } = Color.Transparent;

    /// <summary>The colour of the outline. The default is fully transparent: no outline.</summary>
    public Color Stroke { get; init; } = Color.Transparent;

    /// <summary>The width of the outline; 0 or more. The outline is drawn inside the rectangle: the size of the rectangle does not grow with it.</summary>
    public Length StrokeWidth { get; init; }
}
