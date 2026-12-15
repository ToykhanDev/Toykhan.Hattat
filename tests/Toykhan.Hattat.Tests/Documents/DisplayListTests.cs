using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// What a document gives for drawing: the items of each page in the order they were added, in coordinates of the page (the margin
/// added), the order of the glyph runs of a line, the shapes that are left out because nothing of them can be seen, and the text dump
/// of the display lists that the golden file holds. Numbers in 1/64 of a point are worked out here from the lengths that were given,
/// not taken from the code under test.
/// </summary>
public class DisplayListTests
{
    private const string Ellipsis = "…";

    private static readonly Color Red = Color.FromHex("#FF0000");
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };
    private static readonly TextStyle ArabicStyle = new() { FontFamily = TestCollections.ArabicFamily, Size = 12 };

    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    // 1/64 of a point, as the model rounds a length: to the nearest, a half away from zero (written out here, not taken from Fixed).
    private static int F(double points) => (int)Math.Round(points * 64, MidpointRounding.AwayFromZero);

    private static string TextOf(GlyphRunItem item) => Encoding.UTF8.GetString(item.Run.Utf8Text);

    private static string Joined(IEnumerable<DisplayItem> items) => string.Concat(items.OfType<GlyphRunItem>().Select(TextOf));

    // What the shaper is given for a text of a run (the text of the source): a space for a tab, and the zero width space for any other control
    // character and for the line and paragraph separators. Written out here, not taken from the library, for the checks that shape the text again.
    private static string ShapingText(string text) => string.Concat(text.Select(c =>
        c == '\t' ? ' ' : c < ' ' || c is >= '\u007F' and <= '\u009F' || c is '\u2028' or '\u2029' ? '\u200B' : c));

    private static TextBox TextBoxOf(string text, TextStyle? style = null, double width = 400) =>
        new() { Width = Length.Pt(width), Text = text, Style = style ?? Style };

    // ---- order and coordinates -------------------------------------------------------------------------------------

    [Fact]
    public void Items_keep_insertion_order()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Red });
        page.AddText(TextBoxOf("Novels"));
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(20), Length.Pt(20), Length.Pt(1), Red);

        var items = Assert.Single(document.BuildDisplayLists()).Items;
        Assert.IsType<RectItem>(items[0]);
        Assert.All(items.Skip(1).Take(items.Count - 2), item => Assert.IsType<GlyphRunItem>(item));
        Assert.IsType<LineItem>(items[^1]);
        Assert.True(items.Count >= 3);
    }

    [Fact]
    public void Items_added_in_another_order_come_in_that_order()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddLine(Length.Zero, Length.Zero, Length.Pt(20), Length.Pt(20), Length.Pt(1), Red);
        page.AddText(TextBoxOf("a"));
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Red });
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(30), Length.Pt(30), Length.Pt(1), Red);

        var items = Assert.Single(document.BuildDisplayLists()).Items;
        Assert.Equal(new[] { typeof(LineItem), typeof(GlyphRunItem), typeof(RectItem), typeof(LineItem) }, items.Select(item => item.GetType()));
        Assert.Equal(F(30 + Length.Mm(10).Points), ((LineItem)items[3]).X2Fixed);
    }

    [Fact]
    public void Coordinates_include_the_margin()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddRectangle(new Rectangle { X = Length.Zero, Y = Length.Zero, Width = Length.Mm(50), Height = Length.Mm(20), Fill = Red });

        var rect = Assert.IsType<RectItem>(Assert.Single(Assert.Single(document.BuildDisplayLists()).Items));
        Assert.Equal(Fixed.FromPoints(Length.Mm(10).Points), rect.XFixed);
        Assert.Equal(Fixed.FromPoints(Length.Mm(10).Points), rect.YFixed);
        Assert.Equal(F(Length.Mm(50).Points), rect.WidthFixed);
        Assert.Equal(F(Length.Mm(20).Points), rect.HeightFixed);
    }

    [Fact]
    public void Each_edge_has_its_own_margin()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10), Length.Pt(20), Length.Pt(30), Length.Pt(40));

        page.AddRectangle(new Rectangle { X = Length.Pt(1), Y = Length.Pt(2), Width = Length.Pt(3), Height = Length.Pt(4), Fill = Red });
        page.AddLine(Length.Pt(5), Length.Pt(6), Length.Pt(7), Length.Pt(8), Length.Pt(1), Red);

        var items = Assert.Single(document.BuildDisplayLists()).Items;
        var rect = Assert.IsType<RectItem>(items[0]);
        Assert.Equal((11 * 64, 22 * 64, 3 * 64, 4 * 64), (rect.XFixed, rect.YFixed, rect.WidthFixed, rect.HeightFixed));
        var line = Assert.IsType<LineItem>(items[1]);
        Assert.Equal((15 * 64, 26 * 64, 17 * 64, 28 * 64, 64), (line.X1Fixed, line.Y1Fixed, line.X2Fixed, line.Y2Fixed, line.ThicknessFixed));
    }

    [Fact]
    public void Positions_are_the_margin_and_the_position_each_rounded()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(0.4)); // 25.6 of 1/64: 26

        page.AddRectangle(new Rectangle { X = Length.Pt(0.4), Width = Length.Pt(1), Height = Length.Pt(1), Fill = Red });

        var rect = Assert.IsType<RectItem>(Assert.Single(Assert.Single(document.BuildDisplayLists()).Items));
        Assert.Equal(26 + 26, rect.XFixed); // not 51.2 rounded to 51: every item of the page moves by the same whole number
    }

    [Fact]
    public void Text_is_placed_by_the_box_and_the_baseline_of_its_line()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10), Length.Pt(20), Length.Pt(30), Length.Pt(40));

        var layout = page.AddText(new TextBox
        {
            X = Length.Pt(7),
            Y = Length.Pt(9),
            Width = Length.Pt(60),
            Text = "Book Corner reading room",
            Style = Style with { Color = Color.FromHex("#336699") },
        });

        Assert.True(layout.LineCount > 1);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        var expected = new List<(int X, int Y)>();
        for (var i = 0; i < layout.LineCount; i++)
        {
            foreach (var fragment in layout.LayoutLines[i].Fragments.OrderBy(fragment => fragment.TextStart))
            {
                expected.Add(((17 * 64) + fragment.XFixed, (29 * 64) + F(layout.Lines[i].Baseline.Points)));
            }
        }

        Assert.Equal(expected, items.Select(item => (item.XFixed, item.BaselineYFixed)));
        Assert.All(items, item => Assert.Equal(Color.FromHex("#336699"), item.Color));
        Assert.Equal(layout.Text, Joined(items));
    }

    [Fact]
    public void A_page_has_the_size_of_the_page_in_1_over_64_of_a_point()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Mm(10));
        document.AddPage(PageSize.A5, Length.Mm(10));

        var lists = document.BuildDisplayLists();

        Assert.Equal(2, lists.Count);
        Assert.Equal((F(Length.Mm(210).Points), F(Length.Mm(297).Points)), (lists[0].WidthFixed, lists[0].HeightFixed));
        Assert.Equal((F(Length.Mm(148).Points), F(Length.Mm(210).Points)), (lists[1].WidthFixed, lists[1].HeightFixed));
    }

    [Fact]
    public void Positions_outside_what_a_number_holds_stop_at_the_largest_and_the_smallest()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddRectangle(new Rectangle { X = Length.Pt(1e12), Y = Length.Pt(-1e12), Width = Length.Pt(1e300), Height = Length.Pt(1e12), Fill = Red });
        page.AddLine(Length.Pt(-1e300), Length.Pt(1e300), Length.Pt(1e12), Length.Pt(-1e12), Length.Pt(1e12), Red);
        page.AddText(new TextBox { X = Length.Pt(1e12), Y = Length.Pt(-1e12), Width = Length.Pt(100), Text = "a", Style = Style });

        var items = Assert.Single(document.BuildDisplayLists()).Items;
        var rect = Assert.IsType<RectItem>(items[0]);
        Assert.Equal((int.MaxValue, int.MinValue, int.MaxValue, int.MaxValue), (rect.XFixed, rect.YFixed, rect.WidthFixed, rect.HeightFixed));
        var line = Assert.IsType<LineItem>(items[1]);
        Assert.Equal((int.MinValue, int.MaxValue, int.MaxValue, int.MinValue, int.MaxValue), (line.X1Fixed, line.Y1Fixed, line.X2Fixed, line.Y2Fixed, line.ThicknessFixed));
        var text = Assert.IsType<GlyphRunItem>(items[2]);
        Assert.Equal((int.MaxValue, int.MinValue), (text.XFixed, text.BaselineYFixed));
    }

    [Fact]
    public void The_display_lists_are_made_again_from_what_the_pages_hold()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Red });

        var before = document.BuildDisplayLists();
        Assert.Equal(DisplayListWriter.Write(before), DisplayListWriter.Write(document.BuildDisplayLists()));
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(5), Length.Pt(5), Length.Pt(1), Red);
        document.AddPage(PageSize.A5, Length.Zero);

        Assert.Single(before[0].Items); // a list that was made does not change
        var after = document.BuildDisplayLists();
        Assert.Equal(2, after.Count);
        Assert.Equal(2, after[0].Items.Count);
    }

    // ---- what is left out ------------------------------------------------------------------------------------------

    [Fact]
    public void Transparent_shapes_are_not_emitted()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        // Nothing to see: no fill and no stroke, or no stroke colour, or a stroke without width.
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10) });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), StrokeWidth = Length.Pt(2) });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Stroke = Red });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Color.FromRgb(1, 2, 3, 0), Stroke = Color.FromRgb(4, 5, 6, 0), StrokeWidth = Length.Pt(2) });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Stroke = Red, StrokeWidth = Length.Pt(0.001) }); // 0.064 of 1/64
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(10), Length.Pt(10), Length.Pt(1), Color.Transparent);
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(10), Length.Pt(10), Length.Zero, Red);

        Assert.Empty(Assert.Single(document.BuildDisplayLists()).Items);
    }

    [Fact]
    public void Shapes_that_can_be_seen_are_emitted_even_when_nearly_transparent()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var faint = Color.FromRgb(10, 20, 30, 1);

        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = faint });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Stroke = faint, StrokeWidth = Length.Pt(1) });
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(10), Length.Pt(10), Length.Pt(1), faint);

        Assert.Equal(3, Assert.Single(document.BuildDisplayLists()).Items.Count);
    }

    [Fact]
    public void A_stroke_that_cannot_be_seen_is_not_in_the_item()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Red, Stroke = Color.FromHex("#0000FF"), StrokeWidth = Length.Zero });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Red, Stroke = Color.Transparent, StrokeWidth = Length.Pt(3) });
        page.AddRectangle(new Rectangle { Width = Length.Pt(10), Height = Length.Pt(10), Fill = Color.Transparent, Stroke = Color.FromHex("#0000FF"), StrokeWidth = Length.Pt(3) });

        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<RectItem>().ToArray();
        Assert.Equal((Red, Color.Transparent, 0), (items[0].Fill, items[0].Stroke, items[0].StrokeWidthFixed));
        Assert.Equal((Red, Color.Transparent, 0), (items[1].Fill, items[1].Stroke, items[1].StrokeWidthFixed));
        Assert.Equal((Color.Transparent, Color.FromHex("#0000FF"), 3 * 64), (items[2].Fill, items[2].Stroke, items[2].StrokeWidthFixed));
    }

    [Fact]
    public void Text_is_emitted_whatever_its_colour_and_an_empty_text_has_no_glyphs()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddText(TextBoxOf("a", Style with { Color = Color.Transparent })); // invisible, and still there to be read
        page.AddText(TextBoxOf(string.Empty));

        var item = Assert.IsType<GlyphRunItem>(Assert.Single(Assert.Single(document.BuildDisplayLists()).Items));
        Assert.Equal(Color.Transparent, item.Color);
    }

    // ---- the order of the glyph runs of a line ---------------------------------------------------------------------

    [Fact]
    public void Rtl_line_is_put_in_logical_order()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(TextBoxOf(TestText.RtlParagraph, ArabicStyle));

        Assert.Equal(1, layout.LineCount); // the three parts of the line: Arabic, the number, Arabic
        Assert.True(layout.Lines[0].IsRightToLeft);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();

        // The runs in the order of the text read aloud: the first of the text is the first run, though it is seen at the right.
        Assert.Equal(TestText.RtlParagraph, Joined(items));
        Assert.True(items.Length >= 3);
        Assert.Equal(items.Max(item => item.XFixed), items[0].XFixed);
        Assert.Equal(items.Min(item => item.XFixed), items[^1].XFixed);
        Assert.All(items, item => Assert.Equal(item.BaselineYFixed, items[0].BaselineYFixed));
    }

    [Fact]
    public void Rtl_line_that_is_seen_in_another_order_has_the_same_positions_as_the_layout()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(TextBoxOf(TestText.RtlParagraph, ArabicStyle));

        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        var margin = F(Length.Mm(10).Points);
        var positions = layout.LayoutLines[0].Fragments.Select(fragment => margin + fragment.XFixed).OrderBy(x => x);
        Assert.Equal(positions, items.Select(item => item.XFixed).OrderBy(x => x)); // the same set of positions: only the order of the items differs
    }

    [Fact]
    public void Mixed_line_is_put_in_logical_order()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(TextBoxOf(TestText.MixedParagraph));

        Assert.Equal(1, layout.LineCount);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        Assert.Equal(TestText.MixedParagraph, Joined(items));
    }

    [Fact]
    public void Each_line_has_its_runs_in_order_and_the_lines_follow_each_other()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var text = TestText.MixedParagraph + " " + TestText.RtlParagraph;

        var layout = page.AddText(new TextBox { Width = Length.Pt(110), Text = text, Style = Style });

        Assert.True(layout.LineCount >= 3);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        Assert.Equal(text, Joined(items)); // lines in order, each line in logical order, and nothing twice
        Assert.Equal(items.Select(item => item.BaselineYFixed).OrderBy(y => y), items.Select(item => item.BaselineYFixed));
        Assert.Equal(layout.LineCount, items.Select(item => item.BaselineYFixed).Distinct().Count());
    }

    [Fact]
    public void The_ellipsis_comes_last_in_its_line()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(new TextBox { Width = Length.Pt(100), MaxLines = 2, Text = SampleDocument.LongEnglish, Style = Style });

        Assert.True(layout.IsTruncated);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        Assert.EndsWith(Ellipsis, Joined(items), StringComparison.Ordinal);
        Assert.Equal(Ellipsis, TextOf(items[^1]));
    }

    [Fact]
    public void The_ellipsis_of_a_right_to_left_line_is_last_in_the_order_though_seen_at_the_left()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var text = string.Join(" ", Enumerable.Repeat(TestText.ArabicNoLigature, 3));

        var layout = page.AddText(new TextBox { Width = Length.Pt(87), MaxLines = 2, Text = text, Style = ArabicStyle }); // as wide as the sample of the golden text layout: the line is cut inside its last word

        Assert.True(layout.IsTruncated);
        Assert.True(layout.Lines[0].IsRightToLeft);
        var items = Assert.Single(document.BuildDisplayLists()).Items.Cast<GlyphRunItem>().ToArray();
        var last = items[^1];
        Assert.Equal(Ellipsis, TextOf(last));
        var sameLine = items.Where(item => item.BaselineYFixed == last.BaselineYFixed).ToArray();
        Assert.True(sameLine.Length > 1);
        Assert.Equal(sameLine.Min(item => item.XFixed), last.XFixed); // the mark is at the end of the line as it is read: the left of this one
    }

    // ---- the text dump -----------------------------------------------------------------------------------------------

    [Fact]
    public void The_dump_of_shapes_is_one_line_for_each_item_in_numbers_of_1_over_64_of_a_point()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(200), Length.Pt(100)), Length.Pt(10));

        page.AddRectangle(new Rectangle { X = Length.Pt(5), Y = Length.Pt(6), Width = Length.Pt(50), Height = Length.Pt(20), Fill = Red, Stroke = Color.FromHex("#0000FF80"), StrokeWidth = Length.Pt(2) });
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(100), Length.Pt(50), Length.Pt(1.5), Color.Black);
        document.AddPage(new PageSize(Length.Pt(100), Length.Pt(100)), Length.Zero);

        var dump = DisplayListWriter.Write(document.BuildDisplayLists());

        Assert.Equal(
            "display-list v1\n" +
            "page 1 width=12800 height=6400\n" +
            "rect x=960 y=1024 width=3200 height=1280 fill=#FF0000FF stroke=#0000FF80 strokeWidth=128\n" +
            "line x1=640 y1=640 x2=7040 y2=3840 thickness=96 color=#000000FF\n" +
            "page 2 width=6400 height=6400\n",
            dump);
    }

    [Fact]
    public void The_dump_of_no_pages_is_the_header()
    {
        Assert.Equal("display-list v1\n", DisplayListWriter.Write([]));
        Assert.Throws<ArgumentNullException>(() => DisplayListWriter.Write(null!));
    }

    [Fact]
    public void The_dump_of_a_glyph_run_has_the_family_size_direction_glyphs_and_text()
    {
        using var fonts = TestFonts.Collection();
        using var face = TestFonts.Latin();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        var layout = page.AddText(TextBoxOf("A", Style with { Color = Color.FromHex("#112233") }));

        var glyph = RawShaping.Nominal(face, 'A');
        var baseline = F(layout.Lines[0].Baseline.Points);
        var lines = DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n');
        Assert.Equal(
            $"glyphs x=640 y={640 + baseline} color=#112233FF family=\"Noto Sans\" size=768 dir=ltr ids=[{glyph}] gx=[0] gy=[0] clusters=[0] text=\"A\"",
            lines[2]);
    }

    [Fact]
    public void The_dump_of_a_right_to_left_run_says_so_and_has_the_glyphs_in_the_order_of_sight()
    {
        using var fonts = TestFonts.Collection();
        using var face = TestFonts.Arabic();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        page.AddText(TextBoxOf("با", ArabicStyle)); // beh, alef: shaped as final alef after beh, seen from the right

        var line = DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n')[2];
        Assert.Contains(" family=\"Noto Sans Arabic\" size=768 dir=rtl ", line, StringComparison.Ordinal);
        Assert.EndsWith(" text=\"\\u0628\\u0627\"", line, StringComparison.Ordinal);
        var raw = RawShaping.Shape(face, "با", rightToLeft: true, language: "und", script: 0x41726162);
        Assert.Contains($" ids=[{string.Join(",", raw.Select(glyph => glyph.Id))}] ", line, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_of_a_run_is_written_with_escapes_of_json()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        // A quote, a backslash, a letter beyond ASCII, a character of a plane above 0 (two escapes), a tab and a control character: the text of
        // a run is the text of the source (the shaper is given a space for the tab and the zero width space for the control character, which the file
        // does not have for them: see RunText), so the tab and the control character are written as they are in the text, with the escapes of JSON.
        page.AddText(TextBoxOf("a\"b\\c\td\u00E9\U0001F600\u0001e"));

        var dump = DisplayListWriter.Write(document.BuildDisplayLists());
        var texts = dump.Split('\n').Where(line => line.StartsWith("glyphs ", StringComparison.Ordinal)).Select(line => line[(line.IndexOf(" text=\"", StringComparison.Ordinal) + 7)..^1]);
        Assert.Equal("a\\\"b\\\\c\\td\\u00e9\\ud83d\\ude00\\u0001e", string.Concat(texts));
        Assert.DoesNotContain('\t', dump);
        Assert.DoesNotContain('\r', dump);
    }

    [Fact]
    public void Strings_are_escaped_as_in_JSON()
    {
        Assert.Equal("plain ~ text", DisplayListWriter.Escape("plain ~ text"));
        Assert.Equal("\\\"quoted\\\" and \\\\ slash", DisplayListWriter.Escape("\"quoted\" and \\ slash"));
        Assert.Equal("\\n\\r\\t\\b\\f", DisplayListWriter.Escape("\n\r\t\b\f"));
        Assert.Equal("\\u0000\\u0001\\u001f\\u007f", DisplayListWriter.Escape("\u0000\u0001\u001F\u007F"));
        Assert.Equal("\\u00e9\\u0627\\u4e2d\\u2026", DisplayListWriter.Escape("\u00E9\u0627\u4E2D\u2026"));
        Assert.Equal("\\ud83d\\ude00", DisplayListWriter.Escape("\U0001F600"));
        Assert.Equal("\\ud800x", DisplayListWriter.Escape("\uD800x")); // a surrogate without its pair is written as it is: one unit
        Assert.Equal(string.Empty, DisplayListWriter.Escape(string.Empty));
    }

    [Fact]
    public void The_dump_is_in_ASCII_with_lines_that_end_with_a_line_feed()
    {
        using var fonts = TestFonts.Collection();
        var dump = DisplayListWriter.Write(SampleDocument.Build(fonts).BuildDisplayLists());

        Assert.EndsWith("\n", dump, StringComparison.Ordinal);
        Assert.All(dump, c => Assert.True(c == '\n' || (c >= ' ' && c <= '~'), $"U+{(int)c:X4} is not ASCII text"));
    }

    [Fact]
    public void Numbers_of_the_dump_do_not_depend_on_the_culture()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var expected = DisplayListWriter.Write(document.BuildDisplayLists());
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            // A culture that writes the minus sign as another character, and one that groups thousands.
            foreach (var name in new[] { "sv-SE", "ar-SA", "de-DE" })
            {
                Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(name);
                Assert.Equal(expected, DisplayListWriter.Write(document.BuildDisplayLists()));
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Sample_document_display_list_matches_golden_on_every_platform()
    {
        const string fileName = "display-list-sample-v1.txt";
        using var fonts = TestFonts.Collection();
        var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(SampleDocument.Build(fonts).BuildDisplayLists()));
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), actual);
            Golden.FailAfterUpdate(fileName);
        }

        // Byte by byte: the line ends are not normalised (.gitattributes gives eol=lf for the files of the repository).
        var expected = File.ReadAllBytes(Golden.OutputPath(fileName));
        if (!expected.AsSpan().SequenceEqual(actual))
        {
            var want = Encoding.UTF8.GetString(expected).Split('\n');
            var got = Encoding.UTF8.GetString(actual).Split('\n');
            var at = Enumerable.Range(0, Math.Min(want.Length, got.Length)).FirstOrDefault(i => want[i] != got[i], Math.Min(want.Length, got.Length));
            Assert.Fail($"The display list differs from {fileName} at line {at + 1}.\nexpected: {(at < want.Length ? want[at] : "(end)")}\nactual:   {(at < got.Length ? got[at] : "(end)")}");
        }
    }

    // The glyphs of every run of the sample document are what HarfBuzz gives for the text of the run when it is called directly
    // (RawShaping: no code of the library), with the positions worked out here: the advances added up in font units, the offset of the
    // glyph added, all taken to the size of the font and then to the nearest 1/64 of a point. The golden file is thus not made of what
    // the code under test says about itself.
    [Fact]
    public void Glyph_runs_of_the_sample_document_are_what_HarfBuzz_gives_for_their_text()
    {
        using var fonts = TestFonts.Collection();
        var runs = SampleDocument.Build(fonts).BuildDisplayLists().SelectMany(list => list.Items).OfType<GlyphRunItem>().ToArray();

        Assert.True(runs.Length > 10);
        foreach (var item in runs)
        {
            var run = item.Run;
            var text = TextOf(item);
            Assert.Equal(text, ShapingText(text)); // the sample has no tab and no control character: what is shaped is the text of the run, and so are its clusters
            var raw = RawShaping.Shape(run.Face, text, run.Direction == RunDirection.RightToLeft);
            var scale = (double)run.SizePt / run.Face.UnitsPerEm;
            var label = $"run \"{text}\" of {run.Face.FaceIndex}";

            Assert.True(raw.Select(glyph => (ushort)glyph.Id).SequenceEqual(run.GlyphIds), $"{label}: the glyph ids differ");
            Assert.True(raw.Select(glyph => glyph.Cluster).SequenceEqual(run.Clusters), $"{label}: the clusters differ");
            var pen = 0L;
            for (var i = 0; i < raw.Length; i++)
            {
                Assert.True(F((pen + raw[i].XOffset) * scale) == F(run.X[i]), $"{label}: the x of glyph {i} differs ({F((pen + raw[i].XOffset) * scale)} against {F(run.X[i])})");
                Assert.True(F(raw[i].YOffset * scale) == F(run.Y[i]), $"{label}: the y of glyph {i} differs");
                pen += raw[i].XAdvance;
            }
        }
    }

    // The same check for a text that has the characters that the shaper is given other characters for: the glyphs and their places are what HarfBuzz
    // gives for the text that was shaped, and the clusters are places in the text of the run (the text of the source), which are those of HarfBuzz moved
    // by what the text has in place of what the shaper had. (No U+0000 here: it is not in the text of the run, so the text could not be shaped again.)
    [Fact]
    public void Glyph_runs_of_a_text_with_a_tab_and_control_characters_are_what_HarfBuzz_gives_for_the_text_that_is_shaped()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        page.AddText(TextBoxOf("Book\tof Novels\u0001 24.300\u007F pp\u0085 and a line end\nsecond \u0645\u0001\u0631\t\u0645\u0631 line\u2028end"));

        var runs = Assert.Single(document.BuildDisplayLists()).Items.OfType<GlyphRunItem>().ToArray();

        Assert.True(runs.Length >= 6);
        var changed = 0;
        foreach (var item in runs)
        {
            var run = item.Run;
            var text = TextOf(item);
            var shaped = ShapingText(text);
            changed += shaped != text ? 1 : 0;
            var raw = RawShaping.Shape(run.Face, shaped, run.Direction == RunDirection.RightToLeft);
            var scale = (double)run.SizePt / run.Face.UnitsPerEm;
            var label = $"run \"{text}\"";

            Assert.True(raw.Select(glyph => (ushort)glyph.Id).SequenceEqual(run.GlyphIds), $"{label}: the glyph ids differ");
            var pen = 0L;
            for (var i = 0; i < raw.Length; i++)
            {
                Assert.True(F((pen + raw[i].XOffset) * scale) == F(run.X[i]), $"{label}: the x of glyph {i} differs");
                Assert.True(F(raw[i].YOffset * scale) == F(run.Y[i]), $"{label}: the y of glyph {i} differs");
                pen += raw[i].XAdvance;

                // The characters of the text that the shaper had before the one of the glyph, and the bytes that the text of the run has for them.
                var before = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(shaped), 0, (int)raw[i].Cluster).Length;
                Assert.True((uint)Encoding.UTF8.GetByteCount(text[..before]) == run.Clusters[i], $"{label}: the cluster of glyph {i} is {run.Clusters[i]}");
            }
        }

        Assert.True(changed >= 4, $"{changed} runs have a tab or a control character");
        Assert.Equal("Book", TextOf(runs[0])[..4]);
    }

    [Fact]
    public void The_sample_document_has_what_the_golden_file_is_meant_to_lock()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var lists = document.BuildDisplayLists();

        Assert.Equal(2, lists.Count);
        Assert.Equal((F(Length.Mm(297).Points), F(Length.Mm(210).Points)), (lists[0].WidthFixed, lists[0].HeightFixed));
        Assert.Equal((F(Length.Mm(148).Points), F(Length.Mm(210).Points)), (lists[1].WidthFixed, lists[1].HeightFixed));
        Assert.Single(lists[0].Items.OfType<RectItem>());
        Assert.Single(lists[0].Items.OfType<LineItem>());
        Assert.Empty(document.Warnings);

        // The text of the first page, box by box, in the order of the boxes, each in the order in which it is read.
        var text = Joined(lists[0].Items);
        Assert.Contains(TestText.Turkish.Replace(" ", string.Empty, StringComparison.Ordinal), text.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains(TestText.ArabicNoLigature.Replace(" ", string.Empty, StringComparison.Ordinal), text.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains(TestText.Chinese, text, StringComparison.Ordinal);
        Assert.Contains(TestText.MixedParagraph.Replace(" ", string.Empty, StringComparison.Ordinal), text.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains(TestText.RtlParagraph.Replace(" ", string.Empty, StringComparison.Ordinal), text.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains(Ellipsis, text, StringComparison.Ordinal);
        Assert.Contains("Bestseller list", text, StringComparison.Ordinal);
    }
}
