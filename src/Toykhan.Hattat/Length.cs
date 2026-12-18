using System.Globalization;

namespace Toykhan.Hattat;

/// <summary>
/// A length. It is stored in points (1 pt = 1/72 inch) as a finite number and compares by that value.
/// </summary>
public readonly struct Length : IEquatable<Length>, IComparable<Length>
{
    private const double MillimetresPerInch = 25.4;
    private const double PointsPerInch = 72;

    private Length(double points)
    {
        Points = points;
    }

    /// <summary>The length of zero.</summary>
    public static Length Zero => default;

    /// <summary>The length in points (1 pt = 1/72 inch).</summary>
    public double Points { get; }

    /// <summary>The length in millimetres (1 mm = 72 / 25.4 pt).</summary>
    public double Millimetres => Points * MillimetresPerInch / PointsPerInch;

    /// <summary>Creates a length from points.</summary>
    /// <param name="points">The length in points. It must be a finite number.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is NaN or infinite.</exception>
    public static Length Pt(double points)
    {
        if (!double.IsFinite(points))
        {
            throw new ArgumentOutOfRangeException(nameof(points), points, "A length must be a finite number.");
        }

        return new Length(points);
    }

    /// <summary>Creates a length from millimetres.</summary>
    /// <param name="millimetres">The length in millimetres. It must be a finite number.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="millimetres"/> is NaN or infinite.</exception>
    public static Length Mm(double millimetres)
    {
        if (!double.IsFinite(millimetres))
        {
            throw new ArgumentOutOfRangeException(nameof(millimetres), millimetres, "A length must be a finite number.");
        }

        return Pt(millimetres * PointsPerInch / MillimetresPerInch);
    }

    /// <summary>Adds two lengths.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is not a finite number.</exception>
    public static Length operator +(Length left, Length right) => Pt(left.Points + right.Points);

    /// <summary>Subtracts a length from another.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is not a finite number.</exception>
    public static Length operator -(Length left, Length right) => Pt(left.Points - right.Points);

    /// <summary>Negates a length.</summary>
    public static Length operator -(Length value) => Pt(-value.Points);

    /// <summary>Multiplies a length by a factor.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is not a finite number.</exception>
    public static Length operator *(Length value, double factor) => Pt(value.Points * factor);

    /// <summary>Divides a length by a divisor.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is not a finite number, for example when the divisor is zero.</exception>
    public static Length operator /(Length value, double divisor) => Pt(value.Points / divisor);

    /// <summary>Tells whether two lengths are equal.</summary>
    public static bool operator ==(Length left, Length right) => left.Equals(right);

    /// <summary>Tells whether two lengths differ.</summary>
    public static bool operator !=(Length left, Length right) => !left.Equals(right);

    /// <summary>Tells whether the left length is shorter than the right one.</summary>
    public static bool operator <(Length left, Length right) => left.Points < right.Points;

    /// <summary>Tells whether the left length is longer than the right one.</summary>
    public static bool operator >(Length left, Length right) => left.Points > right.Points;

    /// <summary>Tells whether the left length is not longer than the right one.</summary>
    public static bool operator <=(Length left, Length right) => left.Points <= right.Points;

    /// <summary>Tells whether the left length is not shorter than the right one.</summary>
    public static bool operator >=(Length left, Length right) => left.Points >= right.Points;

    /// <inheritdoc />
    public bool Equals(Length other) => Points == other.Points;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Length other && Equals(other);

    /// <inheritdoc />
    // Adding 0.0 turns negative zero into zero, so that equal lengths have equal hash codes.
    public override int GetHashCode() => (Points + 0.0).GetHashCode();

    /// <inheritdoc />
    public int CompareTo(Length other) => Points.CompareTo(other.Points);

    /// <summary>Returns the length in points with the invariant culture, for example "12.5pt".</summary>
    public override string ToString() => Points.ToString(CultureInfo.InvariantCulture) + "pt";
}
