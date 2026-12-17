using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The areas of the letters of a text, held to where the page puts the glyphs: the same layout is given to <see cref="TextLetters"/> and put on a
/// page, and the area of each line must be from the first glyph of the line to the end of its last (to the step of the page, 1/64 pt) and have the
/// baseline of the line in it, and the ink of the letters must be inside the areas.
/// </summary>
public sealed class TextLettersTests
{
    private const double Left = 30;
    private const double Top = 40;

    // A step of the page, 1/64 pt, in units.
    private const long Step = ReportUnits.PerPoint / 64;

    private sealed record Case(string Text, double Width, TextAlign Align, TextDirection Direction = TextDirection.Auto, int? MaxLines = null);

    private static Dictionary<string, Case> Cases => new()
    {
        ["left"] = new("Shelf", 200, TextAlign.Left),
        ["right"] = new("Shelf", 200, TextAlign.Right),
        ["centred"] = new("Shelf", 200, TextAlign.Center),
        ["start of a left-to-right text"] = new("Shelf", 200, TextAlign.Start),
        ["end of a left-to-right text"] = new("Shelf", 200, TextAlign.End),
        ["start of a right-to-left text"] = new("Shelf", 200, TextAlign.Start, TextDirection.RightToLeft),
        ["end of a right-to-left text"] = new("Shelf", 200, TextAlign.End, TextDirection.RightToLeft),
        ["left in a right-to-left text"] = new("Shelf", 200, TextAlign.Left, TextDirection.RightToLeft),
        ["lines that are not as wide as one another, to the right"] = new("Aa\nBbbbbb\nCcc", 120, TextAlign.Right),
        ["lines that are not as wide as one another, centred"] = new("Aa\nBbbbbb\nCcc", 120, TextAlign.Center),
        ["a paragraph that is put in lines, centred"] = new("Shelf Shelf Shelf Shelf Shelf Shelf Shelf", 80, TextAlign.Center),
        ["a line that has no letters between two that have"] = new("A\n\nB", 120, TextAlign.Center),
        ["a line that is cut and ends in the ellipsis"] = new("Shelf Shelf Shelf Shelf", 70, TextAlign.Right, MaxLines: 1),
        ["a number"] = new("12", 50, TextAlign.Right),
    };

    public static TheoryData<string> Names => new(Cases.Keys);

    // Where the last glyph of a run that is not a space (or the break that ends a line) ends: the spaces at the end of a line hang over its edge, and
    // the line is not as wide as they are.
    private static int InkEnd(GlyphRunItem glyphs)
    {
        var run = glyphs.Run;
        var end = glyphs.XFixed;
        var sum = glyphs.XFixed;
        for (var glyph = 0; glyph < run.GlyphIds.Length; glyph++)
        {
            sum += run.AdvancesFixed[glyph];
            if (run.Utf8Text[(int)run.Clusters[glyph]] is not ((byte)' ' or (byte)'\n'))
            {
                end = sum;
            }
        }

        return end;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_area_of_each_line_is_from_its_first_glyph_to_the_end_of_its_last(string name)
    {
        using var fonts = TestFonts.Collection();
        var tried = Cases[name];
        var style = BookshopOrder.Style();
        var layout = TextLayout.Create(
            tried.Text,
            style,
            fonts,
            new TextLayoutOptions
            {
                MaxWidth = Length.Pt(tried.Width),
                MaxLines = tried.MaxLines,
                Align = tried.Align,
                Direction = tried.Direction,
            });
        var element = new StaticTextElement
        {
            Text = tried.Text,
            X = Length.Pt(Left),
            Y = Length.Pt(Top),
            Width = Length.Pt(tried.Width),
            Height = Length.Pt(100),
            Align = tried.Align,
            Direction = tried.Direction,
            Style = style,
        };

        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, element, layout, ReportUnits.Of(Length.Pt(Top)), RunRig.Extents);

        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(new PageSize(Length.Pt(595), Length.Pt(842)), Length.Zero).AddText(layout, Length.Pt(Left), Length.Pt(Top), Color.Black);
        var lines = document.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>()
            .GroupBy(glyphs => glyphs.BaselineYFixed)
            .OrderBy(group => group.Key)
            .Where(group => group.Max(InkEnd) > group.Min(glyphs => glyphs.XFixed))
            .ToList();

        // The lines that have letters are the areas (a line that has none is drawn as nothing and has no area), and a line has its baseline in
        // its area.
        Assert.Equal(lines.Count, areas.Count);
        Assert.NotEmpty(areas);
        for (var i = 0; i < areas.Count; i++)
        {
            var first = lines[i].Min(glyphs => glyphs.XFixed);
            var end = lines[i].Max(InkEnd);
            Assert.Equal(first, areas[i].Left / Step);
            Assert.Equal(end, areas[i].Right / Step);
            Assert.InRange(lines[i].Key * (long)Step, areas[i].Top, areas[i].Bottom);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1.2)]
    [InlineData(1.0)]
    [InlineData(0.8)]
    [InlineData(0.6)]
    public void The_ink_of_the_letters_is_in_the_area_of_their_line_whatever_the_height_of_the_line(double? lineHeight)
    {
        using var fonts = TestFonts.Collection();
        const int dpi = 288;
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = lineHeight };
        const string text = "gjpqy \u00C5\u00C7 Shelf\nBpgQ 1.234,50";
        var layout = TextLayout.Create(text, style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150), Align = TextAlign.Left });
        var element = new StaticTextElement
        {
            Text = text,
            X = Length.Pt(Left),
            Y = Length.Pt(Top),
            Width = Length.Pt(150),
            Height = Length.Pt(60),
            Style = style,
        };

        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, element, layout, ReportUnits.Of(Length.Pt(Top)), RunRig.Extents);

        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(new PageSize(Length.Pt(250), Length.Pt(150)), Length.Zero).AddText(layout, Length.Pt(Left), Length.Pt(Top), Color.Black);
        using var bitmap = SKBitmap.Decode(document.RenderPage(0, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");

        // The ink of the page is in the areas, with a pixel to spare for the edge of a glyph: each pixel that is dark is in the area of a line.
        var scale = dpi / 72.0 * ReportUnits.PerPoint;
        var slack = (long)(1.5 * ReportUnits.PerPoint / (dpi / 72.0));
        var dark = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Red > 200)
                {
                    continue;
                }

                dark++;
                var (px, py) = ((long)((x + 0.5) * ReportUnits.PerPoint * 72.0 / dpi), (long)((y + 0.5) * ReportUnits.PerPoint * 72.0 / dpi));
                Assert.True(
                    areas.Any(area => px >= area.Left - slack && px <= area.Right + slack && py >= area.Top - slack && py <= area.Bottom + slack),
                    $"the dark pixel at ({x}, {y}) is in no area; line height {lineHeight}");
            }
        }

        Assert.True(dark > 500, $"only {dark} dark pixels were found");
        Assert.True(scale > 0);
    }

    [Theory]
    [InlineData(0.6)]
    [InlineData(1.0)]
    [InlineData(1.2)]
    [InlineData(3.0)]
    public void The_area_of_a_line_that_has_a_line_height_is_where_the_font_goes_up_and_down_from_the_baseline_and_not_the_box_of_the_line(
        double lineHeight)
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = lineHeight };
        var layout = TextLayout.Create("Shelf", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var element = Element(style);
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();

        TextLetters.Add(areas, element, layout, ReportUnits.Of(Length.Pt(Top)), RunRig.Extents);

        // The font is asked what it goes above the baseline and under it, with no line height, and the area is that from the baseline of the line.
        var (above, below) = RunRig.Extents.Of(style);
        var baseline = ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[0].Baseline);
        Assert.Single(areas);
        Assert.InRange(areas[0].Top, baseline - above - Step, baseline - above + Step);
        Assert.InRange(areas[0].Bottom, baseline + below - Step, baseline + below + Step);

        // The font of 10 pt goes about its size above the baseline, and a fifth of it under, whatever the line height: it is not 1.1 and 0.35.
        Assert.InRange(above, 9 * ReportUnits.PerPoint, 13 * ReportUnits.PerPoint);
        Assert.InRange(below, 2 * ReportUnits.PerPoint, 5 * ReportUnits.PerPoint);
    }

    [Fact]
    public void The_area_of_a_line_that_has_no_line_height_is_the_box_of_the_line()
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = null };
        var layout = TextLayout.Create("Shelf\nShelf", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();

        TextLetters.Add(areas, Element(style), layout, ReportUnits.Of(Length.Pt(Top)), RunRig.Extents);

        // The first line begins at the top of the text, and each line ends where the next begins: the lines are touching and not overlapping.
        Assert.Equal(2, areas.Count);
        Assert.Equal(ReportUnits.Of(Length.Pt(Top)), areas[0].Top);
        Assert.InRange(
            areas[0].Bottom,
            ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[0].Height) - Step,
            ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[0].Height) + Step);
        Assert.Equal(areas[0].Bottom, areas[1].Top);
    }

    [Fact]
    public void The_extents_of_a_font_are_the_same_for_a_style_whatever_its_line_height_and_are_not_made_again()
    {
        using var fonts = TestFonts.Collection();
        var extents = new FontExtents(fonts);
        var style = BookshopOrder.Style() with { Size = 10 };

        var a = extents.Of(style with { LineHeight = 0.6 });
        var b = extents.Of(style with { LineHeight = 3.0 });
        var bigger = extents.Of(style with { Size = 20 });

        Assert.Equal(a, b);
        Assert.True(a.Above > 0 && a.Below > 0);
        Assert.InRange(bigger.Above, (2 * a.Above) - Step, (2 * a.Above) + Step);
    }

    private static StaticTextElement Element(TextStyle style) => new()
    {
        Text = "Shelf",
        X = Length.Pt(Left),
        Y = Length.Pt(Top),
        Width = Length.Pt(150),
        Height = Length.Pt(60),
        Style = style,
    };
}
