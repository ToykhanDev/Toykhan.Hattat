using Xunit;

namespace Toykhan.Hattat.Tests.Documents;

public class ColorTests
{
    [Fact]
    public void FromHex_reads_six_digits()
    {
        var color = Color.FromHex("#1F3A5F");

        Assert.Equal((31, 58, 95, 255), (color.Red, color.Green, color.Blue, color.Alpha));
    }

    [Fact]
    public void FromHex_reads_three_digits_without_a_hash()
    {
        var color = Color.FromHex("abc");

        Assert.Equal((170, 187, 204, 255), (color.Red, color.Green, color.Blue, color.Alpha));
    }

    [Fact]
    public void FromHex_reads_eight_digits_with_alpha()
    {
        var color = Color.FromHex("#11223380");

        Assert.Equal((17, 34, 51, 128), (color.Red, color.Green, color.Blue, color.Alpha));
    }

    [Fact]
    public void FromHex_accepts_lower_and_upper_case()
    {
        Assert.Equal(Color.FromHex("#abcdef"), Color.FromHex("#ABCDEF"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#1234")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#123456789")]
    [InlineData("#GGGGGG")]
    [InlineData("#12 456")]
    [InlineData(" #123456")]
    [InlineData("##123456")]
    [InlineData("#+12345")]
    public void FromHex_rejects_malformed_text(string text)
    {
        Assert.Throws<FormatException>(() => Color.FromHex(text));
    }

    [Fact]
    public void FromHex_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => Color.FromHex(null!));
    }

    [Fact]
    public void FromRgb_defaults_to_opaque()
    {
        var color = Color.FromRgb(1, 2, 3);

        Assert.Equal((1, 2, 3, 255), (color.Red, color.Green, color.Blue, color.Alpha));
        Assert.Equal(Color.FromRgb(1, 2, 3, 255), color);
    }

    [Fact]
    public void Named_colors_have_the_expected_channels()
    {
        Assert.Equal(Color.FromRgb(0, 0, 0), Color.Black);
        Assert.Equal(Color.FromRgb(255, 255, 255), Color.White);
        Assert.Equal(Color.FromRgb(0, 0, 0, 0), Color.Transparent);
    }

    [Fact]
    public void ToString_omits_alpha_when_opaque()
    {
        Assert.Equal("#1F3A5F", Color.FromRgb(31, 58, 95).ToString());
    }

    [Fact]
    public void ToString_includes_alpha_when_not_opaque()
    {
        Assert.Equal("#11223380", Color.FromRgb(17, 34, 51, 128).ToString());
        Assert.Equal("#00000000", Color.Transparent.ToString());
    }

    [Theory]
    [InlineData("#1F3A5F")]
    [InlineData("#11223380")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#FFFFFF00")]
    public void ToString_round_trips_through_FromHex(string text)
    {
        Assert.Equal(text, Color.FromHex(text).ToString());
    }

    [Fact]
    public void Equality_compares_all_four_channels()
    {
        var a = Color.FromRgb(1, 2, 3, 4);

        Assert.True(a == Color.FromRgb(1, 2, 3, 4));
        Assert.True(a != Color.FromRgb(1, 2, 3, 5));
        Assert.False(a == Color.FromRgb(0, 2, 3, 4));
        Assert.False(a == Color.FromRgb(1, 0, 3, 4));
        Assert.False(a == Color.FromRgb(1, 2, 0, 4));
        Assert.True(a.Equals((object)Color.FromRgb(1, 2, 3, 4)));
        Assert.False(a.Equals((object)"#01020304"));
        Assert.Equal(a.GetHashCode(), Color.FromRgb(1, 2, 3, 4).GetHashCode());
    }

    [Fact]
    public void Default_color_is_transparent_black()
    {
        Assert.Equal(Color.Transparent, default(Color));
    }
}
