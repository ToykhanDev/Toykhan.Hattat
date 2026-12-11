namespace Toykhan.Hattat;

/// <summary>The width and height of a page.</summary>
public readonly struct PageSize : IEquatable<PageSize>
{
    /// <summary>The largest side of a page: 14400 pt, which is 200 inches.</summary>
    private const double MaxSidePoints = 14400;

    /// <summary>Creates a page size.</summary>
    /// <param name="width">The width. It must be greater than zero and at most 14400 pt (200 inches).</param>
    /// <param name="height">The height. It must be greater than zero and at most 14400 pt (200 inches).</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is zero, negative or longer than 14400 pt.</exception>
    public PageSize(Length width, Length height)
    {
        Check(width, nameof(width));
        Check(height, nameof(height));
        Width = width;
        Height = height;
    }

    /// <summary>ISO A3: 297 x 420 mm.</summary>
    public static PageSize A3 => new(Length.Mm(297), Length.Mm(420));

    /// <summary>ISO A4: 210 x 297 mm.</summary>
    public static PageSize A4 => new(Length.Mm(210), Length.Mm(297));

    /// <summary>ISO A5: 148 x 210 mm.</summary>
    public static PageSize A5 => new(Length.Mm(148), Length.Mm(210));

    /// <summary>US Letter: 8.5 x 11 inches.</summary>
    public static PageSize Letter => new(Length.Pt(8.5 * 72), Length.Pt(11 * 72));

    /// <summary>US Legal: 8.5 x 14 inches.</summary>
    public static PageSize Legal => new(Length.Pt(8.5 * 72), Length.Pt(14 * 72));

    /// <summary>The width of the page.</summary>
    public Length Width { get; }

    /// <summary>The height of the page.</summary>
    public Length Height { get; }

    /// <summary>Returns the page turned so that the width is not less than the height.</summary>
    public PageSize Landscape() => Width >= Height ? this : new PageSize(Height, Width);

    /// <summary>Returns the page turned so that the height is not less than the width.</summary>
    public PageSize Portrait() => Height >= Width ? this : new PageSize(Height, Width);

    /// <summary>Tells whether two page sizes have the same width and height.</summary>
    public static bool operator ==(PageSize left, PageSize right) => left.Equals(right);

    /// <summary>Tells whether two page sizes differ in width or height.</summary>
    public static bool operator !=(PageSize left, PageSize right) => !left.Equals(right);

    /// <inheritdoc />
    public bool Equals(PageSize other) => Width == other.Width && Height == other.Height;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is PageSize other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Width, Height);

    /// <summary>Returns the size as "width x height" in points, for example "595.2755905511812pt x 841.8897637795276pt".</summary>
    public override string ToString() => $"{Width} x {Height}";

    private static void Check(Length side, string name)
    {
        if (!(side.Points > 0) || side.Points > MaxSidePoints)
        {
            throw new ArgumentOutOfRangeException(
                name,
                side,
                "A page side must be greater than zero and at most 14400 pt (200 inches).");
        }
    }
}
