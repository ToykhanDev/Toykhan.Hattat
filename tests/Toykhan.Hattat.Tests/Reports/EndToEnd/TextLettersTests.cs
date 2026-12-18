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
        TextLetters.Add(areas, element, layout, ReportUnits.Of(Length.Pt(Top)));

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
        TextLetters.Add(areas, element, layout, ReportUnits.Of(Length.Pt(Top)));

        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(new PageSize(Length.Pt(250), Length.Pt(150)), Length.Zero).AddText(layout, Length.Pt(Left), Length.Pt(Top), Color.Black);
        using var bitmap = SKBitmap.Decode(document.RenderPage(0, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");

        // The ink of the page is in the areas, with a pixel to spare for the edge of a glyph: each pixel that is dark is in the area of a line. Down
        // and up the slack is 1.5 px, which is what this test is for (the top and the bottom of the ink). Across it is 1.5 px and half a point more:
        // a letter at either end of a line may hang past its advance by a side bearing, and each system draws the fringe of a glyph a little
        // differently. All the dark pixels are gone through, so a failure on one system shows the whole picture.
        var pxPerUnit = dpi / 72.0 / ReportUnits.PerPoint;
        var slack = (long)(1.5 * ReportUnits.PerPoint / (dpi / 72.0));
        var slackAcross = slack + ReportUnits.PerPoint / 2;
        var dark = 0;
        var outside = 0;
        (double Px, int X, int Y) worstAcross = (0, -1, -1);
        (double Px, int X, int Y) worstDown = (0, -1, -1);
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
                var inArea = false;
                var bestAcross = double.MaxValue;
                var bestDown = double.MaxValue;
                foreach (var area in areas)
                {
                    var across = Math.Max(0, Math.Max(area.Left - px, px - area.Right));
                    var down = Math.Max(0, Math.Max(area.Top - py, py - area.Bottom));
                    if (across <= slackAcross && down <= slack)
                    {
                        inArea = true;
                        break;
                    }

                    if (across + down < bestAcross + bestDown)
                    {
                        (bestAcross, bestDown) = (across, down);
                    }
                }

                if (inArea)
                {
                    continue;
                }

                outside++;
                var (acrossPx, downPx) = (bestAcross * pxPerUnit, bestDown * pxPerUnit);
                if (acrossPx > worstAcross.Px)
                {
                    worstAcross = (acrossPx, x, y);
                }

                if (downPx > worstDown.Px)
                {
                    worstDown = (downPx, x, y);
                }
            }
        }

        Assert.True(
            outside == 0,
            $"{outside} dark pixels are in no area; line height {lineHeight}; the worst across is {worstAcross.Px:0.00} px outside at "
            + $"({worstAcross.X}, {worstAcross.Y}), the worst down is {worstDown.Px:0.00} px outside at ({worstDown.X}, {worstDown.Y})");
        Assert.True(dark > 500, $"only {dark} dark pixels were found");
    }

    // A text of lines whose letters are tall, and one whose letters go under the baseline: the area of a line is from the top of its ink to the
    // bottom of it, which is not the box of the line and not the room of the font, whatever the line height. The ink of "Shelf" goes up about three
    // quarters of its size from the baseline and not under it (the S and the e are round, and go under it by a hair), and that of "gyp" goes up
    // about half of its size and down about a quarter of it. The text, the highest and the lowest that its ink may go above the baseline and below
    // it, in points at 10 pt.
    [Theory]
    [InlineData("Shelf", null, 7.4, 8.0, 0.0, 0.2)]
    [InlineData("Shelf", 0.6, 7.4, 8.0, 0.0, 0.2)]
    [InlineData("Shelf", 1.0, 7.4, 8.0, 0.0, 0.2)]
    [InlineData("Shelf", 1.2, 7.4, 8.0, 0.0, 0.2)]
    [InlineData("Shelf", 3.0, 7.4, 8.0, 0.0, 0.2)]
    [InlineData("gyp", null, 5.2, 5.8, 2.0, 2.6)]
    [InlineData("gyp", 0.6, 5.2, 5.8, 2.0, 2.6)]
    [InlineData("gyp", 1.0, 5.2, 5.8, 2.0, 2.6)]
    [InlineData("gyp", 3.0, 5.2, 5.8, 2.0, 2.6)]
    public void The_area_of_a_line_is_from_the_top_of_its_ink_to_the_bottom_of_it_whatever_the_line_height(
        string text,
        double? lineHeight,
        double mostUp,
        double leastUp,
        double leastDown,
        double mostDown)
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = lineHeight };
        var layout = TextLayout.Create(text, style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();

        TextLetters.Add(areas, Element(style), layout, ReportUnits.Of(Length.Pt(Top)));

        var baseline = ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[0].Baseline);
        Assert.Single(areas);
        Assert.InRange(baseline - areas[0].Top, mostUp * ReportUnits.PerPoint, leastUp * ReportUnits.PerPoint);
        Assert.InRange(areas[0].Bottom - baseline, leastDown * ReportUnits.PerPoint, mostDown * ReportUnits.PerPoint);
    }

    [Fact]
    public void The_area_of_each_of_several_lines_is_from_the_top_of_its_ink_to_the_bottom_of_it_from_the_top_of_the_text()
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = 1.4 };
        var layout = TextLayout.Create("Shelf\ngyp\nShelf", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();

        TextLetters.Add(areas, Element(style), layout, ReportUnits.Of(Length.Pt(Top)));

        // The ink of a line is measured from the top of the text, so the lines are where their baselines are, and the line that has letters
        // that go under the baseline goes lower than the one that has not.
        Assert.Equal(3, areas.Count);
        for (var i = 0; i < 3; i++)
        {
            var baseline = ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[i].Baseline);
            Assert.Equal(ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[i].InkTop), areas[i].Top);
            Assert.Equal(ReportUnits.Of(Length.Pt(Top)) + ReportUnits.Of(layout.Lines[i].InkBottom), areas[i].Bottom);
            Assert.True(areas[i].Top < baseline && areas[i].Bottom >= baseline);
        }

        Assert.True(areas[1].Bottom - ReportUnits.Of(layout.Lines[1].Baseline) > areas[0].Bottom - ReportUnits.Of(layout.Lines[0].Baseline));
    }

    [Fact]
    public void A_line_that_has_a_width_and_no_ink_has_no_area()
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style() with { Size = 10 };
        var layout = TextLayout.Create("\u00A0\u00A0\u00A0", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();

        TextLetters.Add(areas, Element(style), layout, ReportUnits.Of(Length.Pt(Top)));

        // Spaces that do not hang give the line a width, and no letter has any ink.
        Assert.True(layout.Lines[0].Width.Points > 0);
        Assert.Empty(areas);
    }

    // The ink is where the area says it is, to a pixel: the rows of the page that have ink in them are the rows of the area, give or take one.
    [Theory]
    [InlineData(null)]
    [InlineData(0.6)]
    [InlineData(1.2)]
    public void The_area_of_a_line_is_no_more_than_a_pixel_beyond_the_ink_whatever_the_height_of_the_line(double? lineHeight)
    {
        using var fonts = TestFonts.Collection();
        const int dpi = 288;
        var style = BookshopOrder.Style() with { Size = 10, LineHeight = lineHeight };
        const string text = "Shelf gyp";
        var layout = TextLayout.Create(text, style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, Element(style), layout, ReportUnits.Of(Length.Pt(Top)));

        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(new PageSize(Length.Pt(250), Length.Pt(150)), Length.Zero).AddText(layout, Length.Pt(Left), Length.Pt(Top), Color.Black);
        using var bitmap = SKBitmap.Decode(document.RenderPage(0, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        var rows = Enumerable.Range(0, bitmap.Height)
            .Where(y => Enumerable.Range(0, bitmap.Width).Any(x => bitmap.GetPixel(x, y).Red < 250))
            .ToList();

        var pixel = ReportUnits.PerPoint * 72L / dpi;
        Assert.Single(areas);
        Assert.InRange(areas[0].Top, (rows[0] - 1) * pixel, (rows[0] + 1) * pixel);
        Assert.InRange(areas[0].Bottom, rows[^1] * pixel, (rows[^1] + 2) * pixel);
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
