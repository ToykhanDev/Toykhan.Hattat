using System.Globalization;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>The colours of SVG.</summary>
public class SvgColorsTests
{
    // The named colours of CSS Color Module Level 4: the 147 of SVG 1.1 and rebeccapurple.
    private const string NamedColours =
        """
        aliceblue F0F8FF
        antiquewhite FAEBD7
        aqua 00FFFF
        aquamarine 7FFFD4
        azure F0FFFF
        beige F5F5DC
        bisque FFE4C4
        black 000000
        blanchedalmond FFEBCD
        blue 0000FF
        blueviolet 8A2BE2
        brown A52A2A
        burlywood DEB887
        cadetblue 5F9EA0
        chartreuse 7FFF00
        chocolate D2691E
        coral FF7F50
        cornflowerblue 6495ED
        cornsilk FFF8DC
        crimson DC143C
        cyan 00FFFF
        darkblue 00008B
        darkcyan 008B8B
        darkgoldenrod B8860B
        darkgray A9A9A9
        darkgreen 006400
        darkgrey A9A9A9
        darkkhaki BDB76B
        darkmagenta 8B008B
        darkolivegreen 556B2F
        darkorange FF8C00
        darkorchid 9932CC
        darkred 8B0000
        darksalmon E9967A
        darkseagreen 8FBC8F
        darkslateblue 483D8B
        darkslategray 2F4F4F
        darkslategrey 2F4F4F
        darkturquoise 00CED1
        darkviolet 9400D3
        deeppink FF1493
        deepskyblue 00BFFF
        dimgray 696969
        dimgrey 696969
        dodgerblue 1E90FF
        firebrick B22222
        floralwhite FFFAF0
        forestgreen 228B22
        fuchsia FF00FF
        gainsboro DCDCDC
        ghostwhite F8F8FF
        gold FFD700
        goldenrod DAA520
        gray 808080
        green 008000
        greenyellow ADFF2F
        grey 808080
        honeydew F0FFF0
        hotpink FF69B4
        indianred CD5C5C
        indigo 4B0082
        ivory FFFFF0
        khaki F0E68C
        lavender E6E6FA
        lavenderblush FFF0F5
        lawngreen 7CFC00
        lemonchiffon FFFACD
        lightblue ADD8E6
        lightcoral F08080
        lightcyan E0FFFF
        lightgoldenrodyellow FAFAD2
        lightgray D3D3D3
        lightgreen 90EE90
        lightgrey D3D3D3
        lightpink FFB6C1
        lightsalmon FFA07A
        lightseagreen 20B2AA
        lightskyblue 87CEFA
        lightslategray 778899
        lightslategrey 778899
        lightsteelblue B0C4DE
        lightyellow FFFFE0
        lime 00FF00
        limegreen 32CD32
        linen FAF0E6
        magenta FF00FF
        maroon 800000
        mediumaquamarine 66CDAA
        mediumblue 0000CD
        mediumorchid BA55D3
        mediumpurple 9370DB
        mediumseagreen 3CB371
        mediumslateblue 7B68EE
        mediumspringgreen 00FA9A
        mediumturquoise 48D1CC
        mediumvioletred C71585
        midnightblue 191970
        mintcream F5FFFA
        mistyrose FFE4E1
        moccasin FFE4B5
        navajowhite FFDEAD
        navy 000080
        oldlace FDF5E6
        olive 808000
        olivedrab 6B8E23
        orange FFA500
        orangered FF4500
        orchid DA70D6
        palegoldenrod EEE8AA
        palegreen 98FB98
        paleturquoise AFEEEE
        palevioletred DB7093
        papayawhip FFEFD5
        peachpuff FFDAB9
        peru CD853F
        pink FFC0CB
        plum DDA0DD
        powderblue B0E0E6
        purple 800080
        rebeccapurple 663399
        red FF0000
        rosybrown BC8F8F
        royalblue 4169E1
        saddlebrown 8B4513
        salmon FA8072
        sandybrown F4A460
        seagreen 2E8B57
        seashell FFF5EE
        sienna A0522D
        silver C0C0C0
        skyblue 87CEEB
        slateblue 6A5ACD
        slategray 708090
        slategrey 708090
        snow FFFAFA
        springgreen 00FF7F
        steelblue 4682B4
        tan D2B48C
        teal 008080
        thistle D8BFD8
        tomato FF6347
        turquoise 40E0D0
        violet EE82EE
        wheat F5DEB3
        white FFFFFF
        whitesmoke F5F5F5
        yellow FFFF00
        yellowgreen 9ACD32
        """;

    private static List<(string Name, Color Colour)> Table() =>
        NamedColours.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' '))
            .Select(parts => (parts[0], Color.FromHex(parts[1])))
            .ToList();

    private static Color Parsed(string text)
    {
        Assert.True(SvgColors.TryParse(text, out var colour), text);
        return colour;
    }

    private static Color Rgba(int red, int green, int blue, int alpha = 255) =>
        Color.FromRgb((byte)red, (byte)green, (byte)blue, (byte)alpha);

    [Fact]
    public void Every_named_colour()
    {
        var table = Table();

        Assert.Equal(148, table.Count);
        foreach (var (name, colour) in table)
        {
            Assert.True(SvgColors.TryParse(name, out var read), name);
            Assert.True(colour == read, $"{name}: {read} instead of {colour}");
        }

        OrdinalAssert.Equal(
            table.Select(entry => entry.Name).Append("transparent").Order(StringComparer.Ordinal),
            SvgColors.Names.Order(StringComparer.Ordinal));
    }

    // The colours that the runtime knows by the same names are a second source for the table. It has no spellings with "grey".
    [Fact]
    public void The_named_colours_are_those_of_the_runtime()
    {
        var known = 0;
        foreach (var (name, _) in Table())
        {
            var other = System.Drawing.Color.FromName(name);
            if (!other.IsKnownColor)
            {
                continue;
            }

            known++;
            Assert.True(Parsed(name) == Rgba(other.R, other.G, other.B), name);
        }

        Assert.True(known >= 140, known.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Transparent_is_a_colour_that_is_not_seen() => Assert.Equal(Color.Transparent, Parsed("transparent"));

    [Theory]
    [InlineData("RED")]
    [InlineData("Red")]
    [InlineData("  red\t")]
    [InlineData("\r\n\fred\n")]
    public void Names_are_read_in_any_case_and_with_space_around(string text) => Assert.Equal(Rgba(255, 0, 0), Parsed(text));

    [Theory]
    [InlineData("currentColor")]
    [InlineData("currentcolor")]
    [InlineData(" CURRENTCOLOR ")]
    public void The_current_colour_is_black(string text) => Assert.Equal(Color.Black, Parsed(text));

    [Theory]
    [InlineData("none", true)]
    [InlineData(" None ", true)]
    [InlineData("NONE", true)]
    [InlineData("", false)]
    [InlineData("no ne", false)]
    [InlineData("transparent", false)]
    [InlineData("black", false)]
    public void None_is_told_apart_from_a_colour(string text, bool expected)
    {
        Assert.Equal(expected, SvgColors.IsNone(text));
        if (expected)
        {
            Assert.False(SvgColors.TryParse(text, out _));
        }
    }

    [Theory]
    [InlineData("#f80", 255, 136, 0, 255)]
    [InlineData("#F80", 255, 136, 0, 255)]
    [InlineData("#f808", 255, 136, 0, 136)]
    [InlineData("#12abEF", 18, 171, 239, 255)]
    [InlineData("#12abef80", 18, 171, 239, 128)]
    [InlineData(" #000000 ", 0, 0, 0, 255)]
    public void Hexadecimal_colours(string text, int red, int green, int blue, int alpha) =>
        Assert.Equal(Rgba(red, green, blue, alpha), Parsed(text));

    [Theory]
    [InlineData("rgb(1,2,3)", 1, 2, 3, 255)]
    [InlineData("RGB( 1 , 2 , 3 )", 1, 2, 3, 255)]
    [InlineData("rgb(1 2 3)", 1, 2, 3, 255)]
    [InlineData("rgb(\n1\t2\r\n3 )", 1, 2, 3, 255)]
    [InlineData("rgba(1,2,3,0.5)", 1, 2, 3, 128)]
    [InlineData("rgba(1,2,3,50%)", 1, 2, 3, 128)]
    [InlineData("rgb(1,2,3,.2)", 1, 2, 3, 51)]
    [InlineData("rgba(1,2,3)", 1, 2, 3, 255)]
    [InlineData("rgb(1 2 3 / 0.5)", 1, 2, 3, 128)]
    [InlineData("rgb(1 2 3/25%)", 1, 2, 3, 64)]
    [InlineData("rgb(100%,0%,50%)", 255, 0, 128, 255)]
    [InlineData("rgb(100% 20% 0%)", 255, 51, 0, 255)]
    [InlineData("rgb(300,-20,255.4)", 255, 0, 255, 255)]
    [InlineData("rgb(200%, -5%, 1e2%)", 255, 0, 255, 255)]
    [InlineData("rgb(1.5,2.49,2.5)", 2, 2, 3, 255)]
    [InlineData("rgba(0,0,0,7)", 0, 0, 0, 255)]
    [InlineData("rgba(0,0,0,-1)", 0, 0, 0, 0)]
    [InlineData("rgba(0,0,0,101%)", 0, 0, 0, 255)]
    public void Functions_of_red_green_and_blue(string text, int red, int green, int blue, int alpha) =>
        Assert.Equal(Rgba(red, green, blue, alpha), Parsed(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#123456789")]
    [InlineData("#ggg")]
    [InlineData("# fff")]
    [InlineData("123456")]
    [InlineData("reddish")]
    [InlineData("inherit")]
    [InlineData("url(#a)")]
    [InlineData("hsl(0,0%,0%)")]
    [InlineData("rgb")]
    [InlineData("rgb (1,2,3)")]
    [InlineData("rgb()")]
    [InlineData("rgb(1,2)")]
    [InlineData("rgb(1 2)")]
    [InlineData("rgb(1,2,3,4,5)")]
    [InlineData("rgb(1,2 3)")]
    [InlineData("rgb(1 2,3)")]
    [InlineData("rgb(1 2 3 4)")]
    [InlineData("rgb(1,2,3 / 4)")]
    [InlineData("rgb(1 2 3 /)")]
    [InlineData("rgb(1-2-3)")]
    [InlineData("rgb(1,2,3")]
    [InlineData("rgb(1,2,3) x")]
    [InlineData("rgb(1,2,3))")]
    [InlineData("rgb(,1,2,3)")]
    [InlineData("rgb(1,2,3,)")]
    [InlineData("rgb(1,2,x)")]
    [InlineData("rgb(1 %,2,3)")]
    [InlineData("rgb(1e999,0,0)")]
    [InlineData("rgba(0,0,0,NaN)")]
    public void Anything_else_is_not_a_colour(string text) => Assert.False(SvgColors.TryParse(text, out _));

    [Fact]
    public void The_culture_of_the_thread_does_not_change_what_is_read()
    {
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");

            // Under the rules of this culture the upper case of "i" is another letter.
            Assert.Equal(Color.FromHex("#4B0082"), Parsed("INDIGO"));
            Assert.Equal(Color.FromHex("#FFFFF0"), Parsed("IVORY"));
            Assert.Equal(Rgba(1, 2, 3, 128), Parsed("rgba(1,2,3,0.5)"));
            Assert.Equal(Rgba(2, 2, 3), Parsed("RGB(1.5 2.4 2.5)"));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }
}
