using System.Globalization;
using Xunit;

namespace Toykhan.Hattat.Tests.Documents;

public class LengthTests
{
    [Fact]
    public void Millimetres_convert_to_points()
    {
        Assert.Equal(72d, Length.Mm(25.4).Points, 9);
    }

    [Fact]
    public void Points_convert_to_millimetres()
    {
        Assert.Equal(25.4d, Length.Pt(72).Millimetres, 9);
    }

    [Fact]
    public void Zero_is_zero_points()
    {
        Assert.Equal(0d, Length.Zero.Points);
        Assert.Equal(default, Length.Zero);
    }

    [Fact]
    public void Arithmetic_operators_work_on_points()
    {
        var a = Length.Pt(10);
        var b = Length.Pt(4);

        Assert.Equal(Length.Pt(14), a + b);
        Assert.Equal(Length.Pt(6), a - b);
        Assert.Equal(Length.Pt(-10), -a);
        Assert.Equal(Length.Pt(25), a * 2.5);
        Assert.Equal(Length.Pt(5), a / 2);
    }

    [Fact]
    public void Comparison_operators_compare_points()
    {
        var small = Length.Pt(1);
        var large = Length.Pt(2);

        Assert.True(small < large);
        Assert.True(large > small);
        Assert.True(small <= large);
        Assert.True(large >= small);
        Assert.True(small <= Length.Pt(1));
        Assert.True(small >= Length.Pt(1));
        Assert.False(small > large);
        Assert.False(large < small);
        Assert.True(small == Length.Pt(1));
        Assert.True(small != large);
        Assert.Equal(-1, Math.Sign(small.CompareTo(large)));
        Assert.Equal(1, Math.Sign(large.CompareTo(small)));
        Assert.Equal(0, small.CompareTo(Length.Pt(1)));
    }

    [Fact]
    public void Equal_lengths_have_equal_hash_codes_and_equals_agrees_with_the_operator()
    {
        Assert.Equal(Length.Pt(3).GetHashCode(), Length.Pt(3).GetHashCode());
        Assert.True(Length.Pt(3).Equals(Length.Pt(3)));
        Assert.True(Length.Pt(3).Equals((object)Length.Pt(3)));
        Assert.False(Length.Pt(3).Equals((object)"3pt"));
        Assert.False(Length.Pt(3).Equals(Length.Pt(4)));
    }

    [Fact]
    public void Negative_zero_equals_zero_and_hashes_the_same()
    {
        var negativeZero = Length.Pt(-0.0);

        Assert.Equal(Length.Zero, negativeZero);
        Assert.Equal(Length.Zero.GetHashCode(), negativeZero.GetHashCode());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Pt_rejects_non_finite_values(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Pt(value));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Mm_rejects_non_finite_values(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Mm(value));
    }

    [Fact]
    public void Operators_reject_results_that_are_not_finite()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Pt(1) / 0d);
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Pt(1) * double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Pt(double.MaxValue) + Length.Pt(double.MaxValue));
    }

    [Fact]
    public void ToString_uses_the_invariant_culture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal("12.5pt", Length.Pt(12.5).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void ToString_of_a_whole_number_has_no_decimal_part()
    {
        Assert.Equal("72pt", Length.Pt(72).ToString());
        Assert.Equal("-3.25pt", Length.Pt(-3.25).ToString());
    }
}
