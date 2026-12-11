namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// The internal unit of text layout: an <see cref="int"/> in 1/64 of a point. Layout decisions use whole numbers so that
/// the same input gives the same lines on every system.
/// </summary>
internal static class Fixed
{
    /// <summary>One point.</summary>
    public const int One = 64;

    /// <summary>Converts points to the internal unit, to the nearest value (a half goes away from zero).</summary>
    /// <exception cref="OverflowException">The value is NaN or does not fit in an <see cref="int"/>.</exception>
    public static int FromPoints(double points) => checked((int)Math.Round(points * One, MidpointRounding.AwayFromZero));

    /// <summary>Converts the internal unit to points.</summary>
    public static float ToPoints(int value) => value / (float)One;

    /// <summary>
    /// Converts a length in font design units to the internal unit at a font size, to the nearest value
    /// (a half goes away from zero): <c>units * sizePt * 64 / unitsPerEm</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unitsPerEm"/> is not positive.</exception>
    /// <exception cref="OverflowException">
    /// The result does not fit in an <see cref="int"/>, or <paramref name="sizePt"/> is NaN or infinite (such a size
    /// never gives a result, not even for zero units, whose product with it is not a number either).
    /// </exception>
    public static int FromFontUnits(long units, float sizePt, int unitsPerEm)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unitsPerEm);
        return checked((int)Math.Round(units * (double)sizePt * One / unitsPerEm, MidpointRounding.AwayFromZero));
    }
}
