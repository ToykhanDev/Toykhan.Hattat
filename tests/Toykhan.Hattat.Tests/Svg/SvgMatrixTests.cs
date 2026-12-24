using System.Globalization;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>The transforms of SVG. A matrix takes (x, y) to (ax + cy + e, bx + dy + f).</summary>
public class SvgMatrixTests
{
    private static SvgMatrix Parsed(string text)
    {
        Assert.True(SvgMatrix.TryParse(text, out var matrix), text);
        return matrix;
    }

    private static void Takes(string transform, double x, double y, double toX, double toY)
    {
        var point = Parsed(transform).Apply(new SvgPoint(x, y));
        Assert.Equal(toX, point.X, 1e-9);
        Assert.Equal(toY, point.Y, 1e-9);
    }

    [Theory]
    [InlineData("matrix(1 2 3 4 5 6)", 1, 1, 9, 12)]
    [InlineData("translate(10)", 1, 2, 11, 2)]
    [InlineData("translate(10 20)", 1, 2, 11, 22)]
    [InlineData("scale(2)", 1, 3, 2, 6)]
    [InlineData("scale(2,-1)", 1, 3, 2, -3)]
    [InlineData("rotate(90)", 1, 0, 0, 1)]
    [InlineData("rotate(-90)", 1, 0, 0, -1)]
    [InlineData("rotate(90 10 20)", 11, 20, 10, 21)]
    [InlineData("rotate(180,1,1)", 0, 0, 2, 2)]
    [InlineData("skewX(45)", 0, 1, 1, 1)]
    [InlineData("skewY(45)", 1, 0, 1, 1)]
    public void Every_transform(string transform, double x, double y, double toX, double toY) => Takes(transform, x, y, toX, toY);

    [Fact]
    public void The_last_transform_of_a_list_is_applied_first()
    {
        Takes("translate(10) scale(2)", 1, 1, 12, 2);
        Takes("scale(2) translate(10)", 1, 1, 22, 2);
        Takes("translate(1 2) rotate(90) scale(2)", 1, 0, 1, 4);
    }

    [Fact]
    public void The_product_applies_the_right_matrix_first()
    {
        var outer = new SvgMatrix(1, 2, 3, 4, 5, 6);
        var inner = new SvgMatrix(7, 8, 9, 10, 11, 12);
        var point = new SvgPoint(3, -2);

        Assert.Equal(outer.Apply(inner.Apply(point)), (outer * inner).Apply(point));
        Assert.Equal(new SvgMatrix(31, 46, 39, 58, 52, 76), outer * inner);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t\r\n\f ")]
    public void An_empty_list_changes_nothing(string text) => Assert.Equal(SvgMatrix.Identity, Parsed(text));

    [Theory]
    [InlineData("translate(1)scale(2)")]
    [InlineData("translate(1) , scale(2)")]
    [InlineData("translate(1),,scale(2)")]
    [InlineData("  translate ( 1 , 0 )  scale( 2 )  ")]
    [InlineData("translate(1-0)\r\nscale(2 2)")]
    [InlineData("translate(1.+0e0)scale(.2e1,200e-2)")]
    public void Separators(string text) => Assert.Equal(new SvgMatrix(2, 0, 0, 2, 1, 0), Parsed(text));

    [Theory]
    [InlineData("translate()")]
    [InlineData("translate(1,2,3)")]
    [InlineData("scale(1,2,3)")]
    [InlineData("rotate(1,2)")]
    [InlineData("rotate(1,2,3,4)")]
    [InlineData("skewX(1,2)")]
    [InlineData("skewY()")]
    [InlineData("matrix(1 2 3 4 5)")]
    [InlineData("matrix(1 2 3 4 5 6 7)")]
    [InlineData("foo(1)")]
    [InlineData("skewx(1)")]
    [InlineData("Translate(1)")]
    [InlineData("translate")]
    [InlineData("translate 1")]
    [InlineData("translate(1")]
    [InlineData("translate(1,)")]
    [InlineData("translate(,1)")]
    [InlineData("translate(1,,2)")]
    [InlineData(",translate(1)")]
    [InlineData("translate(1),")]
    [InlineData("translate(1) x")]
    [InlineData("none")]
    [InlineData("translate(1e999)")]
    [InlineData("translate(NaN)")]
    [InlineData("scale(1e200) scale(1e200)")]
    [InlineData("translate(1) scale(2) rotate(")]
    public void A_list_with_a_broken_part_is_refused(string text)
    {
        Assert.False(SvgMatrix.TryParse(text, out var matrix));
        Assert.Equal(SvgMatrix.Identity, matrix);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("translate(5 6)", 1)]
    [InlineData("rotate(30)", 1)]
    [InlineData("rotate(30) scale(2)", 2)]
    [InlineData("scale(3) rotate(-117 4 5)", 3)]
    [InlineData("scale(-1,1)", 1)]
    [InlineData("scale(2,-2) rotate(10)", 2)]
    [InlineData("scale(1,1.0000005)", 1)]
    [InlineData("scale(0)", 0)]
    [InlineData("scale(1e200)", 1e200)]
    [InlineData("scale(1e-200)", 1e-200)]
    public void A_uniform_scale_turned_or_mirrored_is_one(string text, double factor)
    {
        var matrix = Parsed(text);

        Assert.True(matrix.IsUniformScale);
        Assert.Equal(factor, matrix.ScaleFactor, factor * 1e-6);
    }

    [Theory]
    [InlineData("scale(2,3)", 2.449489742783178)]
    [InlineData("scale(1,1.00001)", 1.000005)]
    [InlineData("skewX(10)", 1)]
    [InlineData("skewY(-0.001)", 1)]
    [InlineData("matrix(1 0 1 1 0 0)", 1)]
    [InlineData("matrix(1 0 0.6 0.8 0 0)", 0.8944271909999159)]
    [InlineData("scale(1,0)", 0)]
    [InlineData("matrix(1 1 1 1 0 0)", 0)]
    [InlineData("scale(1e200,2e200)", 1.4142135623730951e200)]
    public void Another_matrix_is_not_and_its_factor_is_the_root_of_its_area(string text, double factor)
    {
        var matrix = Parsed(text);

        Assert.False(matrix.IsUniformScale);
        Assert.Equal(factor, matrix.ScaleFactor, factor * 1e-9);
    }

    [Fact]
    public void The_culture_of_the_thread_does_not_change_the_numbers()
    {
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal(new SvgMatrix(2.5, 0, 0, 2.5, 0, 0), Parsed("scale(2.5)"));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }
}

/// <summary>The time of reading a list of transforms grows with its length.</summary>
[Collection(LinearTime.CollectionName)]
public class SvgMatrixTimeTests
{
    [Fact]
    public void Reading_a_list_of_transforms_takes_time_in_step_with_its_length() => LinearTime.AssertLinear(
        "a list of transforms",
        150_000,
        count => string.Concat(Enumerable.Repeat("translate(1) ", count)),
        text => SvgMatrix.TryParse(text, out _));
}
