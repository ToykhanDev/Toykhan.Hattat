using System.Reflection;
using System.Runtime.CompilerServices;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>The style of a piece of text: what it has when nothing is said, what has to be said, and that it is a value.</summary>
public class TextStyleTests
{
    [Fact]
    public void A_style_that_says_only_the_family_has_the_defaults()
    {
        var style = new TextStyle { FontFamily = "Noto Sans" };

        Assert.Equal("Noto Sans", style.FontFamily);
        Assert.Equal(10, style.Size);
        Assert.Equal(400, style.Weight);
        Assert.False(style.Italic);
        Assert.Equal(Color.Black, style.Color);
        Assert.Null(style.LineHeight);
        Assert.Null(style.Language);
    }

    [Fact]
    public void The_family_has_to_be_said()
    {
        var property = typeof(TextStyle).GetProperty(nameof(TextStyle.FontFamily))!;

        Assert.NotNull(property.GetCustomAttribute<RequiredMemberAttribute>());
        Assert.Null(typeof(TextStyle).GetProperty(nameof(TextStyle.Size))!.GetCustomAttribute<RequiredMemberAttribute>());
    }

    [Fact]
    public void A_style_is_a_value_that_another_can_be_made_from()
    {
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 12, Weight = 700, Italic = true, Color = Color.FromHex("#336699"), LineHeight = 1.5, Language = "tr" };

        var bigger = style with { Size = 14 };
        var same = style with { };

        Assert.Equal(12, style.Size);
        Assert.Equal(14, bigger.Size);
        Assert.Equal("tr", bigger.Language);
        Assert.Equal(style, same);
        Assert.NotEqual(style, bigger);
        Assert.Equal(style.GetHashCode(), same.GetHashCode());
        Assert.True(typeof(TextStyle).IsSealed);
    }
}
