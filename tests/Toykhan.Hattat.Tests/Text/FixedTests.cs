using Toykhan.Hattat.Text.Layout;
using Xunit;

namespace Toykhan.Hattat.Tests.Text;

public class FixedTests
{
    [Fact]
    public void One_is_64()
    {
        Assert.Equal(64, Fixed.One);
    }

    [Fact]
    public void FromPoints_scales_by_64()
    {
        Assert.Equal(64, Fixed.FromPoints(1));
        Assert.Equal(0, Fixed.FromPoints(0));
        Assert.Equal(768, Fixed.FromPoints(12));
    }

    [Fact]
    public void FromPoints_rounds_half_away_from_zero()
    {
        Assert.Equal(1, Fixed.FromPoints(0.0078125));
        Assert.Equal(-1, Fixed.FromPoints(-0.0078125));
        Assert.Equal(0, Fixed.FromPoints(0.0078124));
        Assert.Equal(2, Fixed.FromPoints(0.0234375));
        Assert.Equal(-2, Fixed.FromPoints(-0.0234375));
    }

    [Fact]
    public void FromFontUnits_scales_by_size_and_units_per_em()
    {
        Assert.Equal(768, Fixed.FromFontUnits(1000, 12f, 1000));
        Assert.Equal(0, Fixed.FromFontUnits(1, 12f, 2048));
        Assert.Equal(-768, Fixed.FromFontUnits(-1000, 12f, 1000));
    }

    [Fact]
    public void FromFontUnits_rounds_half_away_from_zero()
    {
        // 1 * 1 pt * 64 / 128 = 0.5 and -0.5.
        Assert.Equal(1, Fixed.FromFontUnits(1, 1f, 128));
        Assert.Equal(-1, Fixed.FromFontUnits(-1, 1f, 128));
    }

    [Fact]
    public void ToPoints_divides_by_64()
    {
        Assert.Equal(1.5f, Fixed.ToPoints(96));
        Assert.Equal(-0.5f, Fixed.ToPoints(-32));
        Assert.Equal(0f, Fixed.ToPoints(0));
    }

    [Fact]
    public void FromPoints_then_ToPoints_is_exact_for_multiples_of_one_sixty_fourth()
    {
        for (var value = -1000; value <= 1000; value++)
        {
            Assert.Equal(value, Fixed.FromPoints(Fixed.ToPoints(value)));
        }
    }

    [Fact]
    public void FromFontUnits_rejects_a_units_per_em_that_is_not_positive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Fixed.FromFontUnits(1, 12f, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fixed.FromFontUnits(1, 12f, -1000));
    }

    [Fact]
    public void Results_that_do_not_fit_in_an_int_throw_instead_of_wrapping()
    {
        Assert.Throws<OverflowException>(() => Fixed.FromPoints(double.NaN));
        Assert.Throws<OverflowException>(() => Fixed.FromPoints(1e12));
        Assert.Throws<OverflowException>(() => Fixed.FromFontUnits(long.MaxValue, 12f, 1000));
    }

    // A size that is not a finite number has no result, whatever the units are: the product with zero units is not a number
    // either, so even then the size is not taken for something that could be ignored.
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void FromFontUnits_throws_for_a_size_that_is_not_a_finite_number(float sizePt)
    {
        Assert.Throws<OverflowException>(() => Fixed.FromFontUnits(1, sizePt, 1000));
        Assert.Throws<OverflowException>(() => Fixed.FromFontUnits(-1, sizePt, 1000));
        Assert.Throws<OverflowException>(() => Fixed.FromFontUnits(0, sizePt, 1000));
    }
}
