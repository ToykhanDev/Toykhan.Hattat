using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// The document model: pages and their content area, the boxes of text that are laid out when they are added, the shapes, the
/// checks of what is given, and the warnings of the document. What the display list holds is in <see cref="DisplayListTests"/>.
/// </summary>
public class DocumentTests
{
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };

    private static Document NewDocument(FontCollection fonts, MissingGlyphBehavior missing = MissingGlyphBehavior.WarnAndUsePlaceholder) =>
        new(new DocumentOptions { Fonts = fonts, MissingGlyphs = missing });

    private static TextBox Box(string text, double widthPt = 200, Length? height = null, int? maxLines = null) =>
        new() { Width = Length.Pt(widthPt), Height = height, Text = text, Style = Style, MaxLines = maxLines };

    // Ten lines of text (ten paragraphs).
    private static readonly string TenLines = string.Join("\n", Enumerable.Range(1, 10).Select(n => $"Line {n}"));

    // The height of one line of the style: what a layout of a single line says.
    private static Length LineHeight(FontCollection fonts) => TextLayout.Create("X", Style, fonts).Lines[0].Height;

    // ---- pages -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Page_content_area()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        var page = document.AddPage(PageSize.A4.Landscape(), Length.Mm(10));

        Assert.Equal(277, page.ContentWidth.Millimetres, 6);
        Assert.Equal(190, page.ContentHeight.Millimetres, 6);
        Assert.Equal(PageSize.A4.Landscape(), page.Size);
        Assert.Same(page, Assert.Single(document.Pages));
    }

    [Fact]
    public void Page_content_area_with_four_different_margins()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        var page = document.AddPage(PageSize.A4, Length.Mm(5), Length.Mm(7), Length.Mm(11), Length.Mm(13));

        Assert.Equal(210 - 5 - 11, page.ContentWidth.Millimetres, 6);
        Assert.Equal(297 - 7 - 13, page.ContentHeight.Millimetres, 6);
    }

    [Fact]
    public void Pages_are_kept_in_the_order_they_were_added()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        var first = document.AddPage(PageSize.A4, Length.Mm(10));
        var second = document.AddPage(PageSize.A5, Length.Mm(10));
        var third = document.AddPage(PageSize.Letter, Length.Mm(10));

        Assert.Equal(new[] { first, second, third }, document.Pages);
        Assert.Equal(PageSize.A5, document.Pages[1].Size);
    }

    [Fact]
    public void Margins_larger_than_the_page_are_rejected()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var a4 = PageSize.A4; // 210 x 297 mm

        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(a4, Length.Mm(150))); // left + right = 300 mm
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(a4, Length.Mm(105))); // left + right = the width: no content area
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(a4, Length.Mm(10), Length.Mm(10), Length.Mm(200), Length.Mm(10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(a4, Length.Mm(10), Length.Mm(148.5), Length.Mm(10), Length.Mm(148.5))); // top + bottom = the height
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(a4, Length.Mm(10), Length.Mm(10), Length.Mm(10), Length.Mm(300)));
        Assert.Empty(document.Pages);
    }

    [Fact]
    public void Margins_just_inside_the_page_are_accepted()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        var page = document.AddPage(PageSize.A4, Length.Pt(0.5), Length.Pt(0.5), Length.Pt(0.5), Length.Pt(0.5));

        Assert.True(page.ContentWidth.Points > 0);
        Assert.Single(document.Pages);
    }

    [Fact]
    public void Negative_margins_are_rejected_and_zero_margins_are_accepted()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(PageSize.A4, Length.Mm(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(PageSize.A4, Length.Mm(1), Length.Mm(-1), Length.Mm(1), Length.Mm(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(PageSize.A4, Length.Mm(1), Length.Mm(1), Length.Mm(-1), Length.Mm(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(PageSize.A4, Length.Mm(1), Length.Mm(1), Length.Mm(1), Length.Mm(-1)));
        Assert.Empty(document.Pages);

        var page = document.AddPage(PageSize.A4, Length.Zero);
        Assert.Equal(210, page.ContentWidth.Millimetres, 6);
    }

    [Fact]
    public void A_page_size_that_was_never_set_is_rejected()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddPage(default, Length.Zero));
        Assert.Empty(document.Pages);
    }

    [Fact]
    public void Options_are_checked_when_the_document_is_made()
    {
        using var fonts = TestFonts.Collection();

        Assert.Throws<ArgumentNullException>(() => new Document(null!));
        Assert.Throws<ArgumentNullException>(() => new Document(new DocumentOptions { Fonts = null! }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Document(new DocumentOptions { Fonts = fonts, MissingGlyphs = (MissingGlyphBehavior)99 }));
    }

    [Fact]
    public void Empty_document_and_empty_page()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);

        Assert.Empty(document.Pages);
        Assert.Empty(document.Warnings);
        Assert.Empty(document.BuildDisplayLists());

        document.AddPage(PageSize.A4, Length.Mm(10));
        var lists = document.BuildDisplayLists();

        var list = Assert.Single(lists);
        Assert.Empty(list.Items);
        Assert.Equal(Fixed.FromPoints(PageSize.A4.Width.Points), list.WidthFixed);
        Assert.Equal(Fixed.FromPoints(PageSize.A4.Height.Points), list.HeightFixed);
    }

    // ---- text ------------------------------------------------------------------------------------------------------

    [Fact]
    public void AddText_returns_the_layout()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(Box("Book Corner"));

        Assert.True(layout.LineCount > 0);
        Assert.Equal("Book Corner", layout.Text);
        Assert.False(layout.IsTruncated);
    }

    [Fact]
    public void A_box_is_laid_out_in_its_width_with_its_options()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var text = "Order TEST 481 listed at Book Corner";

        var wrapped = page.AddText(Box(text, widthPt: 90));
        var notWrapped = page.AddText(new TextBox { Width = Length.Pt(90), Text = text, Style = Style, Wrap = false, Ellipsis = false });
        var expected = TextLayout.Create(text, Style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(90) });

        Assert.True(wrapped.LineCount > 1);
        Assert.Equal(expected.LineCount, wrapped.LineCount);
        Assert.Equal(expected.Width, wrapped.Width);
        Assert.Equal(1, notWrapped.LineCount);
        Assert.True(notWrapped.IsTruncated);
    }

    [Fact]
    public void The_direction_and_the_alignment_of_a_box_reach_the_layout()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));

        var rtl = page.AddText(new TextBox { Width = Length.Pt(200), Text = "ab", Style = Style, Direction = TextDirection.RightToLeft });
        var ltr = page.AddText(new TextBox { Width = Length.Pt(200), Text = "ab", Style = Style });

        Assert.True(rtl.Lines[0].IsRightToLeft);
        Assert.False(ltr.Lines[0].IsRightToLeft);

        var right = page.AddText(new TextBox { Width = Length.Pt(200), Text = "ab", Style = Style, Align = TextAlign.Right });
        var firstX = right.LayoutLines[0].Fragments[0].XFixed;
        Assert.Equal(Fixed.FromPoints(200) - right.LayoutLines[0].WidthFixed, firstX);
    }

    [Fact]
    public void Text_box_height_limits_lines()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        var layout = page.AddText(Box(TenLines, height: line * 3.5));

        Assert.Equal(3, layout.LineCount);
        Assert.True(layout.IsTruncated);
    }

    [Fact]
    public void Text_box_height_is_counted_in_whole_lines()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);
        var oneSixtyFourth = Length.Pt(1.0 / 64);

        Assert.Equal(3, page.AddText(Box(TenLines, height: line * 3)).LineCount); // exactly three lines fit
        Assert.Equal(2, page.AddText(Box(TenLines, height: (line * 3) - oneSixtyFourth)).LineCount); // a hair less: two
        Assert.Equal(10, page.AddText(Box(TenLines, height: line * 10)).LineCount);
        Assert.Equal(10, page.AddText(Box(TenLines, height: line * 50)).LineCount);
        Assert.False(page.AddText(Box(TenLines, height: line * 50)).IsTruncated);
    }

    [Fact]
    public void Text_box_shorter_than_one_line_prints_one_line()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));

        var tiny = page.AddText(Box(TenLines, height: Length.Pt(1)));
        var zero = page.AddText(Box(TenLines, height: Length.Zero));

        Assert.Equal(1, tiny.LineCount);
        Assert.True(tiny.IsTruncated);
        Assert.Equal(1, zero.LineCount);
    }

    [Fact]
    public void The_smaller_of_the_height_and_MaxLines_counts()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        Assert.Equal(2, page.AddText(Box(TenLines, height: line * 5.5, maxLines: 2)).LineCount);
        Assert.Equal(5, page.AddText(Box(TenLines, height: line * 5.5, maxLines: 8)).LineCount);
        Assert.Equal(4, page.AddText(Box(TenLines, maxLines: 4)).LineCount);
    }

    [Fact]
    public void A_text_that_fits_the_height_is_not_cut()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        var layout = page.AddText(Box("one\ntwo", height: line * 5));

        Assert.Equal(2, layout.LineCount);
        Assert.False(layout.IsTruncated);
    }

    [Fact]
    public void A_height_that_no_number_of_lines_can_reach_is_accepted()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));

        var layout = page.AddText(Box(TenLines, height: Length.Pt(1e300)));

        Assert.Equal(10, layout.LineCount);
    }

    [Fact]
    public void Text_cut_by_the_height_gets_the_ellipsis()
    {
        using var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        var layout = page.AddText(Box(SampleDocument.LongEnglish, widthPt: 120, height: line * 2.5));

        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        var last = layout.LayoutLines[1].Fragments[^1];
        Assert.Equal(0, last.TextLength); // the mark of the ellipsis has no text of the source
    }

    // ---- what is rejected ------------------------------------------------------------------------------------------

    [Fact]
    public void Invalid_shapes_are_rejected()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var red = Color.FromHex("#FF0000");

        // A rectangle: a negative width, height or stroke width, or none at all.
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddRectangle(new Rectangle { Width = Length.Pt(-1), Height = Length.Pt(1), Fill = red }));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddRectangle(new Rectangle { Width = Length.Pt(1), Height = Length.Pt(-1), Fill = red }));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddRectangle(new Rectangle { Width = Length.Pt(1), Height = Length.Pt(1), Fill = red, StrokeWidth = Length.Pt(-1) }));
        Assert.Throws<ArgumentNullException>(() => page.AddRectangle(null!));

        // A line: a negative thickness.
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddLine(Length.Zero, Length.Zero, Length.Pt(10), Length.Pt(10), Length.Pt(-0.5), red));

        // A box of text: a width that is not above 0, no text, no style, a negative height, fewer than one line, undefined values.
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(Box("a", widthPt: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(Box("a", widthPt: -5)));
        Assert.Throws<ArgumentNullException>(() => page.AddText(new TextBox { Width = Length.Pt(10), Text = null!, Style = Style }));
        Assert.Throws<ArgumentNullException>(() => page.AddText(new TextBox { Width = Length.Pt(10), Text = "a", Style = null! }));
        Assert.Throws<ArgumentNullException>(() => page.AddText(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(Box("a", height: Length.Pt(-1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(Box("a", maxLines: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(new TextBox { Width = Length.Pt(10), Text = "a", Style = Style, Align = (TextAlign)99 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(new TextBox { Width = Length.Pt(10), Text = "a", Style = Style, Direction = (TextDirection)99 }));

        // The style is checked by the layout.
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddText(new TextBox { Width = Length.Pt(10), Text = "a", Style = Style with { Size = 0 } }));

        // Nothing of what was rejected stays on the page.
        Assert.Empty(document.BuildDisplayLists()[0].Items);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void A_zero_rectangle_and_a_zero_thickness_line_are_not_errors()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var red = Color.FromHex("#FF0000");

        page.AddRectangle(new Rectangle { Width = Length.Zero, Height = Length.Zero, Fill = red });
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(10), Length.Pt(10), Length.Zero, red);

        // They are valid, though a line of no thickness draws nothing and is not in the display list (see DisplayListTests).
        Assert.IsType<RectItem>(Assert.Single(document.BuildDisplayLists()[0].Items));
    }

    [Fact]
    public void Content_outside_the_content_area_and_outside_the_page_is_not_an_error()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var red = Color.FromHex("#FF0000");

        page.AddRectangle(new Rectangle { X = Length.Mm(-50), Y = Length.Mm(1000), Width = Length.Mm(2000), Height = Length.Mm(10), Fill = red });
        page.AddLine(Length.Mm(-5), Length.Mm(-5), Length.Mm(5000), Length.Mm(5000), Length.Mm(1), red);
        page.AddText(new TextBox { X = Length.Mm(400), Y = Length.Mm(-30), Width = Length.Mm(50), Text = "off the page", Style = Style });

        var items = document.BuildDisplayLists()[0].Items;
        Assert.Contains(items, item => item is RectItem);
        Assert.Contains(items, item => item is LineItem);
        Assert.Contains(items, item => item is GlyphRunItem);
    }

    // ---- warnings and fonts ----------------------------------------------------------------------------------------

    [Fact]
    public void Warnings_are_collected_once()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts);
        var first = document.AddPage(PageSize.A4, Length.Mm(10));
        var second = document.AddPage(PageSize.A4, Length.Mm(10));

        var one = first.AddText(Box("a 中 b"));
        var two = first.AddText(Box("c 中 d"));
        var three = second.AddText(Box("中"));

        // Each layout has the warning, the document has it once.
        Assert.Single(one.Warnings);
        Assert.Single(two.Warnings);
        Assert.Single(three.Warnings);
        Assert.Equal(one.Warnings[0], two.Warnings[0]);
        var warning = Assert.Single(document.Warnings);
        Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind);
        Assert.Contains("U+4E2D", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_missing_character_is_another_warning()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddText(Box("中"));
        page.AddText(Box("文"));
        page.AddText(Box("中"));

        Assert.Equal(2, document.Warnings.Count);
        Assert.Contains("U+4E2D", document.Warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("U+6587", document.Warnings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_characters_follow_the_option_of_the_document()
    {
        using var fonts = TestFonts.LatinOnlyCollection();

        var silent = NewDocument(fonts, MissingGlyphBehavior.UsePlaceholderSilently);
        silent.AddPage(PageSize.A4, Length.Mm(10)).AddText(Box("中"));
        Assert.Empty(silent.Warnings);

        var strict = NewDocument(fonts, MissingGlyphBehavior.ThrowException);
        var page = strict.AddPage(PageSize.A4, Length.Mm(10));
        Assert.Throws<HattatFontException>(() => page.AddText(Box("a中b")));
        Assert.Empty(strict.Warnings);
        Assert.Empty(strict.BuildDisplayLists()[0].Items);
    }

    [Fact]
    public void A_box_that_is_cut_reports_only_what_it_draws()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        // The Chinese character is in the second line; the box has one line.
        page.AddText(Box("first\n中", maxLines: 1));

        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void A_box_that_is_cut_by_its_height_reports_only_what_it_draws()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        // The Chinese character is in the second line, and the height has room for one line and a half: the line that has it is not printed, so
        // neither the layout that the box gives back nor the document says that a font has not got the character. (The height of a line is found
        // with a layout of one line, and what that layout says is not what is kept.)
        var cut = page.AddText(Box("first\n中", height: line * 1.5));

        Assert.Equal(1, cut.LineCount);
        Assert.True(cut.IsTruncated);
        Assert.Empty(cut.Warnings);
        Assert.Empty(document.Warnings);

        // The same text with room for both lines draws the character, and says so (the box is not silent for the height, it is for what it leaves out).
        var whole = page.AddText(Box("first\n中", height: line * 2.5));

        Assert.Equal(2, whole.LineCount);
        Assert.Contains("U+4E2D", Assert.Single(whole.Warnings).Message, StringComparison.Ordinal);
        Assert.Contains("U+4E2D", Assert.Single(document.Warnings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_character_that_a_height_cuts_off_does_not_count_for_ThrowException()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts, MissingGlyphBehavior.ThrowException);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var line = LineHeight(fonts);

        // The rule of TextBox.Height is that of MaxLines: only the lines that are printed can be an error. The character is in the second line and
        // the box has room for one line and a half, so it is not printed and is no error.
        var cut = page.AddText(Box("first\n中", height: line * 1.5));
        Assert.Equal(1, cut.LineCount);
        Assert.True(cut.IsTruncated);
        Assert.Empty(document.Warnings);
        var drawn = document.BuildDisplayLists()[0].Items.Count;

        // With room for both lines the character is printed, and is an error; nothing of that box is left behind.
        Assert.Throws<HattatFontException>(() => page.AddText(Box("first\n中", height: line * 2.5)));
        Assert.Empty(document.Warnings);
        Assert.Equal(drawn, document.BuildDisplayLists()[0].Items.Count);

        // A text that has no missing character is as good as ever.
        Assert.Equal(1, page.AddText(Box("first\nsecond", height: line * 1.5)).LineCount);
    }

    // One paragraph that wraps to several lines at this width; the character that no font has is at its end, in the lines that are cut.
    private const string WrappedThenMissing = "aaa bbb ccc ddd eee fff ggg hhh \u4E2D";
    private const string NextParagraphMissing = "first\n\u4E2D";

    [Fact]
    public void A_character_in_the_cut_part_of_the_last_printed_paragraph_is_reported()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var line = LineHeight(fonts);

        // The paragraph is reported as a whole: its lines that are cut off are looked at, as the paragraph is shaped before it is cut.
        foreach (var box in new[] { Box(WrappedThenMissing, widthPt: 40, maxLines: 1), Box(WrappedThenMissing, widthPt: 40, height: line * 1.5) })
        {
            var document = NewDocument(fonts);
            var cut = document.AddPage(PageSize.A4, Length.Mm(10)).AddText(box);
            Assert.Equal(1, cut.LineCount);
            Assert.True(cut.IsTruncated);
            Assert.Contains("U+4E2D", Assert.Single(document.Warnings).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_character_in_the_cut_part_of_the_last_printed_paragraph_is_an_error_for_ThrowException()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var line = LineHeight(fonts);

        foreach (var box in new[] { Box(WrappedThenMissing, widthPt: 40, maxLines: 1), Box(WrappedThenMissing, widthPt: 40, height: line * 1.5) })
        {
            var document = NewDocument(fonts, MissingGlyphBehavior.ThrowException);
            var page = document.AddPage(PageSize.A4, Length.Mm(10));
            Assert.Throws<HattatFontException>(() => page.AddText(box));
            Assert.Empty(document.Warnings);
            Assert.Empty(document.BuildDisplayLists()[0].Items);
        }
    }

    [Fact]
    public void A_character_in_a_paragraph_after_the_last_printed_one_is_neither_reported_nor_an_error()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var line = LineHeight(fonts);

        foreach (var box in new[] { Box(NextParagraphMissing, maxLines: 1), Box(NextParagraphMissing, height: line * 1.5) })
        {
            foreach (var missing in new[] { MissingGlyphBehavior.WarnAndUsePlaceholder, MissingGlyphBehavior.ThrowException })
            {
                var document = NewDocument(fonts, missing);
                var cut = document.AddPage(PageSize.A4, Length.Mm(10)).AddText(box);
                Assert.Equal(1, cut.LineCount);
                Assert.True(cut.IsTruncated);
                Assert.Empty(document.Warnings);
            }
        }
    }

    [Fact]
    public void A_character_in_the_one_line_that_a_height_prints_is_an_error_for_ThrowException()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var document = NewDocument(fonts, MissingGlyphBehavior.ThrowException);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        // A box that is lower than a line prints one line, and the character is in it.
        Assert.Throws<HattatFontException>(() => page.AddText(Box("中\nsecond", height: Length.Pt(1))));
        Assert.Throws<HattatFontException>(() => page.AddText(Box("中", height: Length.Zero)));
        Assert.Empty(document.Warnings);
        Assert.Empty(document.BuildDisplayLists()[0].Items);
    }

    [Fact]
    public void A_box_that_a_height_does_not_cut_needs_no_ellipsis_for_ThrowException()
    {
        // A font that has the letters of the text and nothing else: no ellipsis, and no full stop to be put in its place.
        using var source = TestFonts.Latin();
        using var fonts = new FontCollection();
        fonts.Add(FontSubsetter.Subset(source, TestFonts.GlyphIds(source, "abcd")));
        var family = Assert.Single(fonts.Families);
        fonts.SetFallback(family);
        var style = Style with { FontFamily = family };
        var document = NewDocument(fonts, MissingGlyphBehavior.ThrowException);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var line = TextLayout.Create("a", style, fonts).Lines[0].Height;

        // The height finds the height of a line with a layout of one line, which is cut where the text goes on, and needs no mark for that: the
        // text fits the box, nothing is cut, and so no mark is wanted.
        var whole = page.AddText(new TextBox { Width = Length.Pt(200), Height = line * 5, Text = "ab\ncd", Style = style });
        Assert.Equal(2, whole.LineCount);
        Assert.False(whole.IsTruncated);

        // Where the text is cut the mark is wanted, and there is none to be had: the error that a box cut by MaxLines has.
        Assert.Throws<HattatFontException>(() => page.AddText(new TextBox { Width = Length.Pt(200), MaxLines = 1, Text = "ab\ncd", Style = style }));
        Assert.Throws<HattatFontException>(() => page.AddText(new TextBox { Width = Length.Pt(200), Height = line * 1.5, Text = "ab\ncd", Style = style }));
    }

    // What a box that a height cuts gives is what a box that MaxLines cuts to the same number of lines gives: the same layout, the same lines
    // drawn, the same warnings of the document, whatever is missing and wherever it is.
    [Theory]
    [InlineData("one\ntwo\nthree\nfour", 2)]
    [InlineData("one\n中\nthree\nfour", 1)] // the missing character is cut off
    [InlineData("one\n中\nthree\nfour", 2)] // and now it is printed
    [InlineData("one\ntwo\n中\nfour", 2)]
    [InlineData("中 one\ntwo\nthree", 1)]
    [InlineData("a long first paragraph that wraps over several lines of a box that is not wide, with 中 in it\nsecond", 2)]
    [InlineData("a long first paragraph that wraps over several lines of a box that is not wide, with the end of it cut\nsecond", 3)]
    public void A_box_cut_by_a_height_is_the_box_cut_by_the_lines_that_fit(string text, int lines)
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var line = LineHeight(fonts);

        foreach (var missing in new[] { MissingGlyphBehavior.WarnAndUsePlaceholder, MissingGlyphBehavior.ThrowException, MissingGlyphBehavior.UsePlaceholderSilently })
        {
            var byHeight = NewDocument(fonts, missing);
            var byLines = NewDocument(fonts, missing);
            var heightPage = byHeight.AddPage(PageSize.A4, Length.Mm(10));
            var linesPage = byLines.AddPage(PageSize.A4, Length.Mm(10));

            TextLayout? cutByHeight = null, cutByLines = null;
            Exception? heightFailure = null, linesFailure = null;
            try
            {
                cutByHeight = heightPage.AddText(Box(text, widthPt: 90, height: line * (lines + 0.5)));
            }
            catch (HattatFontException ex)
            {
                heightFailure = ex;
            }

            try
            {
                cutByLines = linesPage.AddText(Box(text, widthPt: 90, maxLines: lines));
            }
            catch (HattatFontException ex)
            {
                linesFailure = ex;
            }

            var label = $"{missing}, {lines} lines of \"{text}\"";
            Assert.True((heightFailure is null) == (linesFailure is null), $"{label}: one box failed and the other did not ({heightFailure?.Message} / {linesFailure?.Message})");
            Assert.Equal(linesFailure?.Message, heightFailure?.Message);
            if (cutByHeight is null || cutByLines is null)
            {
                continue;
            }

            Assert.Equal(cutByLines.LineCount, cutByHeight.LineCount);
            Assert.Equal(cutByLines.IsTruncated, cutByHeight.IsTruncated);
            Assert.Equal(cutByLines.Warnings, cutByHeight.Warnings);
            Assert.Equal(byLines.Warnings, byHeight.Warnings);
            Assert.Equal(DisplayListWriter.Write(byLines.BuildDisplayLists()), DisplayListWriter.Write(byHeight.BuildDisplayLists()));
        }
    }

    [Fact]
    public void A_disposed_collection_stops_the_next_box()
    {
        var fonts = TestFonts.Collection();
        var page = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10));
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => page.AddText(Box("a")));
    }

    // Only text needs the fonts, so what the documentation of Dispose says of drawing and saving is said of a document that has text.
    [Fact]
    public void A_document_that_has_no_text_is_drawn_and_saved_after_the_collection_is_disposed()
    {
        var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        page.AddLine(Length.Pt(0), Length.Pt(0), Length.Pt(10), Length.Pt(10), Length.Pt(1), Color.Black);
        fonts.Dispose();
        using var stream = new MemoryStream();

        document.SavePdf(stream);

        Assert.NotEqual(0, stream.Length);
        Assert.NotEmpty(document.RenderPage(0));
    }

    // ---- a layout that is made already -----------------------------------------------------------------------------

    [Fact]
    public void A_disposed_collection_stops_a_layout_that_is_made_already_as_it_stops_a_box()
    {
        var fonts = TestFonts.LatinOnlyCollection();
        // The layout has a warning of its own (a character that no font has), which the page would add to the document if it did not stop.
        var layout = TextLayout.Create("a\u4E2D", Style, fonts);
        Assert.NotEmpty(layout.Warnings);
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => page.AddText(layout, Length.Pt(1), Length.Pt(2), Color.Black));

        // Nothing of it is added: not to the page and no warning to the document.
        Assert.Empty(document.Warnings);
        Assert.Empty(document.BuildDisplayLists()[0].Items);
    }

    // The boxes of the text that a layout that is placed has to draw as the box draws it: lines that are aligned in the width, text of both
    // directions, a text that is cut, a place far outside the page and a place that is not a whole number of 1/64 of a point.
    public static TheoryData<string> PlacedBoxes() =>
    [
        "plain",
        "right",
        "centre",
        "right to left",
        "wrapped",
        "cut by lines",
        "far away",
        "between sixty-fourths",
    ];

    private static TextBox PlacedBox(string name) => name switch
    {
        "plain" => new TextBox { X = Length.Pt(30.5), Y = Length.Mm(12), Width = Length.Pt(200), Text = "Book Corner", Style = Style },
        "right" => new TextBox
        {
            X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(200), Text = "Right", Style = Style, Align = TextAlign.Right,
        },
        "centre" => new TextBox
        {
            X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(200), Text = "Centre\nTwo", Style = Style, Align = TextAlign.Center,
        },
        "right to left" => new TextBox
        {
            X = Length.Pt(40), Y = Length.Pt(5), Width = Length.Pt(150), Text = "ab cd", Style = Style, Direction = TextDirection.RightToLeft,
        },
        "wrapped" => new TextBox { X = Length.Pt(7), Y = Length.Pt(9), Width = Length.Pt(90), Text = SampleDocument.LongEnglish, Style = Style },
        "cut by lines" => new TextBox
        {
            X = Length.Pt(7), Y = Length.Pt(9), Width = Length.Pt(90), Text = SampleDocument.LongEnglish, Style = Style, MaxLines = 2,
        },
        "far away" => new TextBox { X = Length.Pt(1e6), Y = Length.Pt(-1e6), Width = Length.Pt(100), Text = "Away", Style = Style },
        "between sixty-fourths" => new TextBox
        {
            X = Length.Pt(1.0 / 3), Y = Length.Pt(2.0 / 3), Width = Length.Pt(100), Text = "Between", Style = Style,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static string[] ListOf(Document document) => DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n');

    [Theory]
    [MemberData(nameof(PlacedBoxes))]
    public void A_layout_that_is_placed_draws_what_the_box_draws(string name)
    {
        using var fonts = TestFonts.Collection();
        var box = PlacedBox(name);
        var byBox = NewDocument(fonts);
        var layout = byBox.AddPage(PageSize.A4, Length.Mm(10), Length.Mm(7), Length.Mm(10), Length.Mm(7)).AddText(box);

        var byLayout = NewDocument(fonts);
        byLayout.AddPage(PageSize.A4, Length.Mm(10), Length.Mm(7), Length.Mm(10), Length.Mm(7)).AddText(layout, box.X, box.Y, box.Style.Color);

        Assert.NotEmpty(byBox.BuildDisplayLists()[0].Items);
        OrdinalAssert.Equal(ListOf(byBox), ListOf(byLayout));
    }

    [Fact]
    public void A_layout_is_drawn_in_the_colour_that_is_given_and_not_in_that_of_its_style()
    {
        using var fonts = TestFonts.Collection();
        var red = Color.FromRgb(200, 20, 10);
        var byBox = NewDocument(fonts);
        byBox.AddPage(PageSize.A4, Length.Mm(10)).AddText(PlacedBox("wrapped") with { Style = Style with { Color = red } });
        var black = NewDocument(fonts);
        var layout = black.AddPage(PageSize.A4, Length.Mm(10)).AddText(PlacedBox("wrapped"));
        var byLayout = NewDocument(fonts);

        byLayout.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(7), Length.Pt(9), red);

        OrdinalAssert.Equal(ListOf(byBox), ListOf(byLayout));
        Assert.All(byLayout.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>(), item => Assert.Equal(red, item.Color));
        Assert.All(black.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>(), item => Assert.Equal(Color.Black, item.Color));
    }

    [Fact]
    public void A_layout_may_be_put_on_any_number_of_pages_and_documents_that_have_its_fonts()
    {
        using var fonts = TestFonts.Collection();
        var made = NewDocument(fonts);
        var layout = made.AddPage(PageSize.A4, Length.Mm(10)).AddText(PlacedBox("wrapped"));
        var lines = layout.LineCount;
        var width = layout.Width;
        var expected = ListOf(made);

        var first = NewDocument(fonts);
        var second = NewDocument(fonts);
        var box = PlacedBox("wrapped");
        first.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, box.X, box.Y, box.Style.Color);
        first.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, box.X, box.Y, box.Style.Color);
        first.Pages[1].AddText(layout, box.X, box.Y, box.Style.Color);
        second.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, box.X, box.Y, box.Style.Color);

        OrdinalAssert.Equal(expected, ListOf(second));
        Assert.Equal(2, first.BuildDisplayLists()[1].Items.Count / made.BuildDisplayLists()[0].Items.Count);
        OrdinalAssert.Equal(expected, DisplayListWriter.Write([first.BuildDisplayLists()[0]]).Split('\n'));
        Assert.Equal(lines, layout.LineCount); // a layout does not change when it is put somewhere
        Assert.Equal(width, layout.Width);
    }

    [Fact]
    public void A_layout_that_is_placed_is_where_the_position_says_and_not_where_it_was_made()
    {
        using var fonts = TestFonts.Collection();
        var layout = NewDocument(fonts).AddPage(PageSize.A4, Length.Mm(10)).AddText(PlacedBox("plain"));
        var here = NewDocument(fonts);
        var there = NewDocument(fonts);

        here.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(100), Length.Pt(200), Color.Black);
        there.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(110), Length.Pt(230), Color.Black);

        var moved = Assert.Single(here.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>());
        var other = Assert.Single(there.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>());
        Assert.Equal(10 * Fixed.One, other.XFixed - moved.XFixed);
        Assert.Equal(30 * Fixed.One, other.BaselineYFixed - moved.BaselineYFixed);
    }

    [Fact]
    public void A_layout_of_another_collection_is_refused()
    {
        using var fonts = TestFonts.Collection();
        using var others = TestFonts.LatinOnlyCollection();
        var layout = TextLayout.Create("a \u4E2D b", Style, others); // it has a warning too: nothing of it may reach the document
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var refused = Assert.Throws<ArgumentException>(() => page.AddText(layout, Length.Pt(1), Length.Pt(2), Color.Black));

        OrdinalAssert.Equal(["layout"], [refused.ParamName]);
        Assert.NotEmpty(layout.Warnings);
        Assert.Empty(document.Warnings);
        Assert.Empty(document.BuildDisplayLists()[0].Items);
    }

    [Fact]
    public void A_layout_of_the_same_collection_is_taken_by_a_document_of_other_options()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var layout = TextLayout.Create("a \u4E2D b", Style, fonts);
        var strict = NewDocument(fonts, MissingGlyphBehavior.ThrowException);

        // The layout says what it has to say; what the document does about a missing character is for the boxes that it lays out itself.
        strict.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(1), Length.Pt(2), Color.Black);

        Assert.Contains("U+4E2D", Assert.Single(strict.Warnings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_layout_that_is_null_is_refused()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var refused = Assert.Throws<ArgumentNullException>(() => page.AddText(null!, Length.Pt(1), Length.Pt(2), Color.Black));

        OrdinalAssert.Equal(["layout"], [refused.ParamName]);
        Assert.Empty(document.BuildDisplayLists()[0].Items);
    }

    [Fact]
    public void The_warnings_of_a_placed_layout_reach_the_document()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var layout = TextLayout.Create("a \u4E2D b", Style, fonts);
        var document = NewDocument(fonts);
        var first = document.AddPage(PageSize.A4, Length.Mm(10));
        var second = document.AddPage(PageSize.A4, Length.Mm(10));
        Assert.Empty(document.Warnings);

        first.AddText(layout, Length.Pt(1), Length.Pt(2), Color.Black);
        second.AddText(layout, Length.Pt(1), Length.Pt(2), Color.Black);
        first.AddText(Box("c \u4E2D d")); // the same warning of a box of the document

        var warning = Assert.Single(document.Warnings); // once, however many layouts and boxes have it
        Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind);
        Assert.Contains("U+4E2D", warning.Message, StringComparison.Ordinal);
        Assert.Equal(layout.Warnings[0], warning);

        second.AddText(TextLayout.Create("\u6587", Style, fonts), Length.Pt(1), Length.Pt(2), Color.Black);

        Assert.Equal(2, document.Warnings.Count); // another character is another warning, in the order in which they came
        Assert.Contains("U+6587", document.Warnings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_layout_that_cannot_be_seen_is_kept_like_a_box_that_cannot_be_seen()
    {
        using var fonts = TestFonts.Collection();
        var byBox = NewDocument(fonts);
        var layout = byBox.AddPage(PageSize.A4, Length.Mm(10)).AddText(PlacedBox("plain") with { Style = Style with { Color = Color.Transparent } });
        var byLayout = NewDocument(fonts);

        byLayout.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(30.5), Length.Mm(12), Color.Transparent);

        Assert.NotEmpty(byLayout.BuildDisplayLists()[0].Items);
        OrdinalAssert.Equal(ListOf(byBox), ListOf(byLayout));
    }

    // ---- the types of the images -----------------------------------------------------------------------------------

    [Fact]
    public void An_image_box_is_in_the_middle_of_its_box_and_in_colour_until_it_is_told_otherwise()
    {
        var box = new ImageBox { Width = Length.Mm(10), Height = Length.Mm(5), Image = null! };

        Assert.Equal(ImageAlign.Center, box.Align);
        Assert.False(box.Grayscale);
        Assert.Equal(Length.Zero, box.X);
        Assert.Equal(Length.Zero, box.Y);
        Assert.Equal(ImageAlign.BottomRight, (box with { Align = ImageAlign.BottomRight }).Align);
    }

    [Fact]
    public void The_nine_places_of_an_image_are_numbered_row_by_row()
    {
        string[] names = ["TopLeft", "Top", "TopRight", "Left", "Center", "Right", "BottomLeft", "Bottom", "BottomRight"];

        OrdinalAssert.Equal(names, Enum.GetValues<ImageAlign>().Select(place => place.ToString()));
        Assert.Equal(Enumerable.Range(0, 9), Enum.GetValues<ImageAlign>().Select(place => (int)place));
    }

    [Fact]
    public void The_exception_of_an_image_keeps_its_message_and_its_cause()
    {
        var inner = new InvalidOperationException("inner");

        OrdinalAssert.Equal(["one"], [new HattatImageException("one").Message]);
        var withCause = new HattatImageException("two", inner);
        OrdinalAssert.Equal(["two"], [withCause.Message]);
        Assert.Same(inner, withCause.InnerException);
        Assert.IsAssignableFrom<Exception>(withCause);
    }

    // ---- threads ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Two_documents_built_in_parallel_from_one_collection_match()
    {
        using var fonts = TestFonts.Collection();
        var expected = DisplayListWriter.Write(SampleDocument.Build(fonts).BuildDisplayLists());
        var texts = new string[8];

        ConcurrentWork.Run(8, worker => texts[worker] = DisplayListWriter.Write(SampleDocument.Build(fonts).BuildDisplayLists()));

        Assert.All(texts, text => Assert.Equal(expected, text));
    }

    [Fact]
    public void The_warnings_of_documents_built_in_parallel_match()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var warnings = new IReadOnlyList<HattatWarning>[8];

        ConcurrentWork.Run(8, worker =>
        {
            var document = NewDocument(fonts);
            var page = document.AddPage(PageSize.A4, Length.Mm(10));
            page.AddText(Box("中 文"));
            warnings[worker] = document.Warnings.ToArray();
        });

        Assert.All(warnings, list => Assert.Equal(warnings[0], list));
        Assert.Equal(2, warnings[0].Count);
    }

    // ---- a layout that has no width -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Latin", TextAlign.Start)]
    [InlineData("Latin", TextAlign.End)]
    [InlineData("Latin", TextAlign.Left)]
    [InlineData("Latin", TextAlign.Right)]
    [InlineData("Latin", TextAlign.Center)]
    [InlineData("Arabic", TextAlign.Start)]
    [InlineData("Arabic", TextAlign.End)]
    [InlineData("Arabic", TextAlign.Left)]
    [InlineData("Arabic", TextAlign.Right)]
    [InlineData("Arabic", TextAlign.Center)]
    public void The_lines_of_a_layout_that_has_no_width_start_at_x_whatever_its_alignment_is(string script, TextAlign align)
    {
        // There is no width to align the lines in, so the alignment moves nothing (the documentation of AddText says so): each of the lines, which
        // are not of one width, starts at the x that was given, for a text that goes from left to right and for one that goes from right to left.
        using var fonts = TestFonts.Collection();
        var style = new TextStyle { FontFamily = script == "Latin" ? TestCollections.LatinFamily : TestCollections.ArabicFamily, Size = 12 };
        const string latin = "Short\nA second line that is much longer than the first\nMid line";
        var beh = "\u0628\u0627"; // beh, alef: a word of two letters that goes from right to left
        var arabic = beh + "\n" + string.Join(' ', Enumerable.Repeat(beh, 10)) + "\n" + string.Join(' ', Enumerable.Repeat(beh, 3));
        var text = script == "Latin" ? latin : arabic;
        var layout = TextLayout.Create(text, style, fonts, new TextLayoutOptions { Align = align });
        var document = NewDocument(fonts);
        var margin = Length.Mm(13);
        document.AddPage(PageSize.A4, margin).AddText(layout, Length.Pt(20), Length.Pt(30), Color.Black);

        var runs = document.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>().ToList();

        var lines = runs.GroupBy(run => run.BaselineYFixed).ToList();
        Assert.Equal(3, lines.Count);
        var expected = (int)Math.Round((margin.Points + 20) * 64, MidpointRounding.AwayFromZero);
        Assert.All(lines, line => Assert.Equal(expected, line.Min(run => run.XFixed)));
    }

    [Fact]
    public void A_layout_that_has_no_width_is_drawn_the_same_whatever_its_alignment_is()
    {
        using var fonts = TestFonts.Collection();
        var lists = new List<string[]>();
        foreach (var align in Enum.GetValues<TextAlign>())
        {
            var layout = TextLayout.Create(
                "Short\nA second line that is much longer than the first", Style, fonts, new TextLayoutOptions { Align = align });
            var document = NewDocument(fonts);
            document.AddPage(PageSize.A4, Length.Mm(10)).AddText(layout, Length.Pt(20), Length.Pt(30), Color.Black);
            lists.Add(ListOf(document));
        }

        Assert.All(lists, list => OrdinalAssert.Equal(lists[0], list));
    }

    [Fact]
    public void A_layout_that_has_a_width_is_aligned_in_it_so_that_the_lines_of_a_layout_without_one_are_the_exception()
    {
        // The other side of the same rule: with a width the alignment does move the line (the first line starts at x + the width that is over).
        using var fonts = TestFonts.Collection();
        var layout = TextLayout.Create("Short", Style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(200), Align = TextAlign.Right });
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Zero).AddText(layout, Length.Pt(20), Length.Pt(30), Color.Black);

        var run = Assert.Single(document.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>());

        Assert.True(run.XFixed > 20 * 64 + (100 * 64), $"a line aligned to the right of 200 pt starts well to the right of x: {run.XFixed / 64.0}");
    }
}
