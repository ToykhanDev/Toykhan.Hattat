namespace Toykhan.Hattat;

/// <summary>
/// How a line or the outline of a rectangle is made: solid, or of dashes with gaps between them. The dashes have flat ends and are cut square, so
/// those of <see cref="Dotted"/> are small squares. Two patterns are equal when they are of the same kind and have the same lengths.
/// </summary>
public sealed record LinePattern
{
    private readonly Kind _kind;

    // The lengths of a custom pattern in 1/64 pt; 0 in the other kinds, whose lengths follow the width of the line.
    private readonly long _dashFixed;
    private readonly long _gapFixed;

    private LinePattern(Kind kind, long dashFixed = 0, long gapFixed = 0)
    {
        _kind = kind;
        _dashFixed = dashFixed;
        _gapFixed = gapFixed;
    }

    private enum Kind
    {
        Solid,
        Dashed,
        Dotted,
        Custom,
    }

    /// <summary>A line without gaps.</summary>
    public static LinePattern Solid { get; } = new(Kind.Solid);

    /// <summary>Dashes of 3 widths of the line with gaps of 2 widths.</summary>
    public static LinePattern Dashed { get; } = new(Kind.Dashed);

    /// <summary>Dashes of 1 width of the line with gaps of 1 width.</summary>
    public static LinePattern Dotted { get; } = new(Kind.Dotted);

    /// <summary>Dashes and gaps of lengths of their own, whatever the width of the line is. A length is at least 1/64 pt.</summary>
    /// <param name="dash">The length of a dash; above 0.</param>
    /// <param name="gap">The length of a gap; above 0.</param>
    /// <returns>The pattern.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dash"/> or <paramref name="gap"/> is not above 0.</exception>
    public static LinePattern Custom(Length dash, Length gap)
    {
        if (!(dash.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(dash), dash, "The length of a dash must be greater than 0.");
        }

        if (!(gap.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(gap), gap, "The length of a gap must be greater than 0.");
        }

        return new LinePattern(Kind.Custom, Math.Max(1, Page.Fx(dash)), Math.Max(1, Page.Fx(gap)));
    }

    // The lengths of a dash and a gap for a line of the width given, in 1/64 pt; both 0 for a solid line. The width is above 0.
    internal (long Dash, long Gap) Lengths(long widthFixed) => _kind switch
    {
        Kind.Dashed => (3 * widthFixed, 2 * widthFixed),
        Kind.Dotted => (widthFixed, widthFixed),
        Kind.Custom => (_dashFixed, _gapFixed),
        _ => (0, 0),
    };
}
