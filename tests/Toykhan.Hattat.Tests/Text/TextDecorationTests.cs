using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Underlined and struck through text: the rectangles that the page has for them, where they are and what they leave as it was. The values of
/// the fonts are written out here from their tables (see FontLineMetricsTests), and the places are worked out from them and from the measures
/// of the lines, not taken from the code under test.
/// </summary>
public class TextDecorationTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const string Arabic = TestCollections.ArabicFamily;
    private const double Size = 12;
    private const double Width = 200;
    private const int Margin = 10 * 64;

    // Noto Sans has 1000 units per em; the top of the underline is at -100, that of the strikeout at 322, and both are 50 thick. At 12 pt one unit
    // is 0.768 of 1/64 pt: the underline starts 76.8 (77) under the baseline, the strikeout 247.296 (247) above it, and both are 38.4 (38) thick.
    private const int UnderlineBelow = 77;
    private const int StrikeoutAbove = 247;
    private const int Thickness = 38;

    private const string Books = "The paperbacks of the order stand on the second shelf of the bookshop by the window";

    private static readonly Color Ink = Color.FromHex("#102030");

    private static TextStyle Style(bool underline = false, bool strikethrough = false, string family = Latin, double size = Size, int weight = 400) =>
        new() { FontFamily = family, Size = size, Weight = weight, Color = Ink, Underline = underline, Strikethrough = strikethrough };

    private static TextBox Box(string text, TextStyle style, double width = Width, TextAlign align = TextAlign.Start, int? maxLines = null) =>
        new() { Width = Length.Pt(width), Text = text, Style = style, Align = align, MaxLines = maxLines };

    private static int F(double points) => (int)Math.Round(points * 64, MidpointRounding.AwayFromZero);

    private static int F(Length length) => F(length.Points);

    private static (TextLayout Layout, IReadOnlyList<DisplayItem> Items) Draw(FontCollection fonts, TextBox box)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var layout = document.AddPage(PageSize.A4, Length.Pt(10)).AddText(box);
        return (layout, document.BuildDisplayLists()[0].Items);
    }

    // The place and the size of the rectangle that is expected for a line: from the left edge of the box, below (or above) its baseline.
    private static (int, int, int, int) Under(TextLine line, int left, int below = UnderlineBelow, int thickness = Thickness) =>
        (Margin + left, Margin + F(line.Baseline) + below, F(line.Width), thickness);

    private static (int, int, int, int) Through(TextLine line, int left, int above = StrikeoutAbove, int thickness = Thickness) =>
        (Margin + left, Margin + F(line.Baseline) - above, F(line.Width), thickness);

    private static List<(int, int, int, int)> Rectangles(IEnumerable<DisplayItem> items) =>
        items.OfType<RectItem>().Select(r => (r.XFixed, r.YFixed, r.WidthFixed, r.HeightFixed)).ToList();

    private static string TextOf(GlyphRunItem item) => Encoding.UTF8.GetString(item.Run.Utf8Text);

    [Fact]
    public void A_style_has_no_line_unless_it_asks_for_one()
    {
        var style = new TextStyle { FontFamily = Latin };

        Assert.False(style.Underline);
        Assert.False(style.Strikethrough);

        using var fonts = TestFonts.Collection();
        var (_, items) = Draw(fonts, Box(Books, Style()));
        Assert.All(items, item => Assert.IsType<GlyphRunItem>(item));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Each_line_has_its_rectangles_before_its_letters(bool underline, bool strikethrough)
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(Books, Style(underline, strikethrough)));

        Assert.True(layout.LineCount >= 3);
        var expected = new List<(int, int, int, int)>();
        foreach (var line in layout.Lines)
        {
            if (underline)
            {
                expected.Add(Under(line, 0)); // the underline is first when a line has both
            }

            if (strikethrough)
            {
                expected.Add(Through(line, 0));
            }
        }

        Assert.Equal(expected, Rectangles(items));
        Assert.All(items.OfType<RectItem>(), rect =>
        {
            Assert.Equal(Ink, rect.Fill);
            Assert.Equal(Color.Transparent, rect.Stroke);
            Assert.Equal(0, rect.StrokeWidthFixed);
        });

        // Line by line: the rectangles of a line, then its letters.
        var perLine = (underline ? 1 : 0) + (strikethrough ? 1 : 0);
        var index = 0;
        foreach (var line in layout.Lines)
        {
            for (var i = 0; i < perLine; i++)
            {
                Assert.IsType<RectItem>(items[index++]);
            }

            var letters = 0;
            while (index < items.Count && items[index] is GlyphRunItem run)
            {
                Assert.Equal(Margin + F(line.Baseline), run.BaselineYFixed);
                index++;
                letters++;
            }

            Assert.True(letters > 0);
        }

        Assert.Equal(items.Count, index);
    }

    [Theory]
    [InlineData(TextAlign.Start, 0)]
    [InlineData(TextAlign.Center, 1)]
    [InlineData(TextAlign.Right, 2)]
    [InlineData(TextAlign.End, 2)]
    public void A_line_is_underlined_where_the_alignment_puts_it(TextAlign align, int halves)
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box("Second shelf", Style(underline: true), align: align));

        var line = Assert.Single(layout.Lines);
        var free = F(Width) - F(line.Width);
        var left = halves == 2 ? free : halves == 1 ? free >> 1 : 0;
        Assert.Equal([Under(line, left)], Rectangles(items));
        Assert.Equal(Margin + left, items.OfType<GlyphRunItem>().Min(run => run.XFixed));
    }

    [Fact]
    public void A_right_to_left_line_is_underlined_from_its_last_letter_to_the_right_edge()
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(TestText.ArabicNoLigature, Style(underline: true, family: Arabic), width: 60));

        Assert.True(layout.LineCount >= 2);
        Assert.All(layout.Lines, line => Assert.True(line.IsRightToLeft));
        Assert.Equal(
            layout.Lines.Select(line => (Margin + F(60) - F(line.Width), F(line.Width))),
            items.OfType<RectItem>().Select(rect => (rect.XFixed, rect.WidthFixed)));
    }

    [Fact]
    public void A_line_of_both_directions_has_one_rectangle_across_all_of_it()
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(TestText.MixedParagraph, Style(underline: true), width: 400));

        var line = Assert.Single(layout.Lines);
        Assert.True(items.OfType<GlyphRunItem>().Count() > 2);
        Assert.Equal([Under(line, 0)], Rectangles(items));
        Assert.IsType<RectItem>(items[0]);
    }

    [Fact]
    public void The_spaces_at_the_start_are_underlined_and_those_at_the_end_are_not()
    {
        using var fonts = TestFonts.Collection();
        using var face = TestFonts.Latin();
        var advance = RawShaping.Shape(face, "  Shelf", false).Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm));

        var (layout, items) = Draw(fonts, Box("  Shelf   ", Style(underline: true)));

        var line = Assert.Single(layout.Lines);
        Assert.Equal(advance, F(line.Width));
        Assert.Equal([(Margin, Margin + F(line.Baseline) + UnderlineBelow, advance, Thickness)], Rectangles(items));
    }

    [Fact]
    public void The_spaces_that_hang_at_the_left_of_a_right_to_left_line_are_not_underlined()
    {
        using var fonts = TestFonts.Collection();
        var style = Style(underline: true, family: Arabic);
        var withoutTrailing = TextLayout.Create("  " + TestText.ArabicNoLigature, style, fonts).Lines[0].Width;
        var word = TextLayout.Create(TestText.ArabicNoLigature, style, fonts).Lines[0].Width;

        var (layout, items) = Draw(fonts, Box("  " + TestText.ArabicNoLigature + "   ", style));

        var line = Assert.Single(layout.Lines);
        Assert.True(line.IsRightToLeft);
        Assert.True(F(withoutTrailing) > F(word)); // the spaces that start the line are a part of its width
        Assert.Equal(F(withoutTrailing), F(line.Width));
        var rect = Assert.Single(items.OfType<RectItem>());
        Assert.Equal((Margin + F(Width) - F(line.Width), F(line.Width)), (rect.XFixed, rect.WidthFixed));
        Assert.True(items.OfType<GlyphRunItem>().Min(run => run.XFixed) < rect.XFixed); // the spaces that hang are left of it
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("\n\n", 0)]
    [InlineData("Shelf\n\nBook", 2)]
    [InlineData("Shelf\n   \nBook\n", 2)]
    public void A_line_without_letters_has_no_rectangle(string text, int expected)
    {
        using var fonts = TestFonts.Collection();

        var (_, items) = Draw(fonts, Box(text, Style(underline: true, strikethrough: true)));

        Assert.Equal(2 * expected, items.OfType<RectItem>().Count());
    }

    // A tab and a no-break space do not hang: they are a part of the width of their line, so the line runs under them.
    [Theory]
    [InlineData("\t")]
    [InlineData("\U000000A0")]
    [InlineData("Shelf\t")]
    public void A_tab_and_a_no_break_space_are_underlined(string text)
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(text, Style(underline: true)));

        var line = Assert.Single(layout.Lines);
        Assert.True(line.Width.Points > 0);
        Assert.Equal([Under(line, 0)], Rectangles(items));
        if (text.StartsWith('S'))
        {
            Assert.True(line.Width.Points > TextLayout.Create("Shelf", Style(), fonts).Lines[0].Width.Points);
        }
    }

    // The side on which the spaces hang is that of the paragraph, not that of the letters at the left end of the line.
    [Theory]
    [InlineData(TextDirection.LeftToRight, "كتاب")]
    [InlineData(TextDirection.LeftToRight, "كتاب Shelf")]
    [InlineData(TextDirection.LeftToRight, "Shelf كتاب")]
    [InlineData(TextDirection.RightToLeft, "Shelf")]
    [InlineData(TextDirection.RightToLeft, "كتاب Shelf")]
    [InlineData(TextDirection.RightToLeft, "Shelf كتاب")]
    public void The_spaces_hang_on_the_side_that_the_direction_of_the_paragraph_gives(TextDirection direction, string text)
    {
        using var fonts = TestFonts.Collection();
        var box = Box(text, Style(underline: true)) with { Direction = direction };

        var (_, expected) = Draw(fonts, box);
        var (layout, items) = Draw(fonts, box with { Text = text + "   " });

        Assert.Equal(direction == TextDirection.RightToLeft, Assert.Single(layout.Lines).IsRightToLeft);
        Assert.Single(Rectangles(expected));
        Assert.Equal(Rectangles(expected), Rectangles(items));
    }

    [Fact]
    public void The_underline_of_a_cut_line_reaches_under_the_ellipsis()
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(Books, Style(underline: true), width: 100, maxLines: 1));

        Assert.True(layout.IsTruncated);
        var rect = Assert.Single(items.OfType<RectItem>());
        var mark = Assert.Single(items.OfType<GlyphRunItem>(), run => string.Equals(TextOf(run), "\U00002026", StringComparison.Ordinal));
        Assert.Equal((Margin, F(layout.Lines[0].Width)), (rect.XFixed, rect.WidthFixed));
        Assert.Equal(rect.XFixed + rect.WidthFixed, mark.XFixed + mark.Run.AdvancesFixed.Sum());
    }

    [Fact]
    public void The_underline_of_a_cut_right_to_left_line_starts_at_the_ellipsis()
    {
        using var fonts = TestFonts.Collection();
        var text = string.Join(" ", Enumerable.Repeat(TestText.ArabicNoLigature, 3));

        var (layout, items) = Draw(fonts, Box(text, Style(underline: true, family: Arabic), width: 87, maxLines: 1));

        Assert.True(layout.IsTruncated);
        var rect = Assert.Single(items.OfType<RectItem>());
        var mark = Assert.Single(items.OfType<GlyphRunItem>(), run => string.Equals(TextOf(run), "\U00002026", StringComparison.Ordinal));
        Assert.Equal(mark.XFixed, rect.XFixed);
        Assert.Equal(F(layout.Lines[0].Width), rect.WidthFixed);
        Assert.Equal(Margin + F(87), rect.XFixed + rect.WidthFixed);
    }

    [Theory]
    [InlineData("中文物单上中文物单")] // drawn by the CJK font, whose underline is at -125
    [InlineData("كتاب")]
    [InlineData("Shelf 中文 كتاب")]
    public void The_place_of_a_line_is_that_of_the_font_of_the_style_whatever_draws_the_letters(string text)
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box(text, Style(underline: true, strikethrough: true)));

        var line = Assert.Single(layout.Lines);
        var rectangles = items.OfType<RectItem>().ToList();
        Assert.Equal(2, rectangles.Count);
        var baseline = Margin + F(line.Baseline);
        Assert.Equal((baseline + UnderlineBelow, Thickness), (rectangles[0].YFixed, rectangles[0].HeightFixed));
        Assert.Equal((baseline - StrikeoutAbove, Thickness), (rectangles[1].YFixed, rectangles[1].HeightFixed));
    }

    [Fact]
    public void The_place_of_a_line_is_that_of_the_face_of_the_weight()
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box("Shelf", Style(strikethrough: true, weight: 700)));

        // Noto Sans Bold has the strikeout at 328: 251.9 (252) of 1/64 pt at 12 pt.
        var rect = Assert.Single(items.OfType<RectItem>());
        Assert.Equal(Margin + F(layout.Lines[0].Baseline) - 252, rect.YFixed);
    }

    [Fact]
    public void A_family_that_is_not_registered_takes_the_place_from_the_first_fallback_family()
    {
        using var fonts = TestCollections.Of("DejaVuSans.ttf", "NotoSans-Regular.ttf");
        fonts.SetFallback("DejaVu Sans", Latin);

        var (layout, items) = Draw(fonts, Box("Shelf", Style(underline: true, family: "No Such Family")));

        // DejaVu Sans has 2048 units per em, the top of the underline at -130 and 90 thick: -48.75 (49) and 33.75 (34) of 1/64 pt at 12 pt.
        var rect = Assert.Single(items.OfType<RectItem>());
        Assert.Equal((Margin + F(layout.Lines[0].Baseline) + 49, 34), (rect.YFixed, rect.HeightFixed));
    }

    [Theory]
    [InlineData(1.171875, 8, 4, 24)] // the underline is 7.5 of 1/64 pt under the baseline: a half goes away from zero
    [InlineData(0.1, 1, 1, 2)] // the thickness is 0.32 of 1/64 pt, and a line is at least one unit thick
    public void Each_value_is_rounded_on_its_own(double size, int below, int thickness, int above)
    {
        using var fonts = TestFonts.Collection();

        var (layout, items) = Draw(fonts, Box("Shelf", Style(underline: true, strikethrough: true, size: size)));

        var line = Assert.Single(layout.Lines);
        Assert.Equal([Under(line, 0, below, thickness), Through(line, 0, above, thickness)], Rectangles(items));
    }

    [Fact]
    public void The_lines_have_the_colour_that_the_text_is_drawn_with()
    {
        using var fonts = TestFonts.Collection();
        var layout = TextLayout.Create("Shelf", Style(underline: true), fonts);
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4, Length.Pt(10));
        var red = Color.FromRgb(200, 0, 0);
        var faint = Color.FromRgb(0, 0, 200, 64);

        page.AddText(layout, Length.Zero, Length.Zero, red);
        page.AddText(layout, Length.Zero, Length.Pt(40), faint);
        page.AddText(layout, Length.Zero, Length.Pt(80), Color.Transparent);

        var items = document.BuildDisplayLists()[0].Items;
        Assert.Equal([red, faint], items.OfType<RectItem>().Select(rect => rect.Fill));
        // Text that cannot be seen is still in the file; a rectangle that cannot be seen is not put there.
        Assert.Equal(3, items.OfType<GlyphRunItem>().Count());
    }

    [Fact]
    public void A_layout_that_is_put_on_a_page_is_decorated_as_the_box_is()
    {
        using var fonts = TestFonts.Collection();
        var (layout, fromBox) = Draw(fonts, Box(Books, Style(underline: true, strikethrough: true)));
        var document = new Document(new DocumentOptions { Fonts = fonts });

        document.AddPage(PageSize.A4, Length.Pt(10)).AddText(layout, Length.Zero, Length.Zero, Ink);

        Assert.Equal(Rectangles(fromBox), Rectangles(document.BuildDisplayLists()[0].Items));
    }

    [Theory]
    [InlineData(Books, 100, null, true)]
    [InlineData(Books, 100, 2, true)]
    [InlineData(Books, 100, 1, false)]
    [InlineData("Paperback كتاب النثر Reading 123", 90, null, true)]
    [InlineData("中文 Shelf", 200, null, true)] // the font of the style is bold and draws only a part; the fallback font is a substitute
    [InlineData("中文物单", 200, null, true)] // the font of the style draws nothing, and there is no warning about it
    [InlineData("Shelf 🕮 \n\n  Book  ", 50, null, true)] // a character that no font has
    public void The_layout_is_the_same_with_and_without_a_line(string text, double width, int? maxLines, bool wrap)
    {
        using var fonts = TestFonts.Collection();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(width), MaxLines = maxLines, Wrap = wrap };

        var plain = TextLayout.Create(text, Style(weight: 600), fonts, options);
        var decorated = TextLayout.Create(text, Style(underline: true, strikethrough: true, weight: 600), fonts, options);

        Assert.Equal(
            (plain.Width, plain.Height, plain.LineCount, plain.IsTruncated),
            (decorated.Width, decorated.Height, decorated.LineCount, decorated.IsTruncated));
        Assert.Equal(plain.Lines.Select(Measures), decorated.Lines.Select(Measures));
        OrdinalAssert.Equal(plain.Warnings.Select(w => w.ToString()), decorated.Warnings.Select(w => w.ToString()));

        static (int, int, Length, Length, Length, Length, Length, bool) Measures(TextLine line) => (
            line.TextStart, line.TextLength, line.Width, line.Baseline, line.Height, line.InkTop, line.InkBottom, line.IsRightToLeft);
    }
}
