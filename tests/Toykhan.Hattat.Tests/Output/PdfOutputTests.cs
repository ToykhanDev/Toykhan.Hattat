using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// The PDF of a document: what is read back from it (the text of every box, in its own order and line by line), its pages, the fonts that
/// it embeds, that it is the same bytes each time and has no time in it, the progress and the cancellation of a save, what a save does with a
/// stream that cannot be seeked or that fails and with a buffer that fails, and that saves of different documents at the same time do not disturb
/// each other.
/// </summary>
public class PdfOutputTests
{
    private const string Ellipsis = "\u2026";

    private static readonly TextStyle Latin = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };
    private static readonly TextStyle Arabic = new() { FontFamily = TestCollections.ArabicFamily, Size = 12 };

    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    private static byte[] Save(Document document)
    {
        using var stream = new MemoryStream();
        document.SavePdf(stream);
        return stream.ToArray();
    }

    // A document of one A4 page with one box of text of the given width.
    private static (Document Document, TextLayout Layout) OneBox(
        FontCollection fonts, string text, TextStyle? style = null, double widthPt = 500, int? maxLines = null, TextDirection direction = TextDirection.Auto)
    {
        var document = NewDocument(fonts);
        var layout = document.AddPage(PageSize.A4, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(widthPt), Text = text, Style = style ?? Latin, MaxLines = maxLines, Direction = direction });
        return (document, layout);
    }

    // A document of the given number of A5 pages with a short text on each.
    private static Document ManyPages(FontCollection fonts, int pages)
    {
        var document = NewDocument(fonts);
        for (var i = 1; i <= pages; i++)
        {
            document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(200), Text = $"Page number {i}", Style = Latin });
        }

        return document;
    }

    // The text of each line of a layout as the source has it: its range, without the spaces and the line end that end it.
    private static IEnumerable<string> SourceLines(TextLayout layout) =>
        layout.Lines.Select(line => layout.Text.Substring(line.TextStart, line.TextLength).TrimEnd());

    // The lines are the same, character for character. (Assert.Equal on two collections of strings compares the strings by the rules of a culture, and
    // in those a control character, such as U+0001, counts for nothing: "ab" and "a" + U+0001 + "b" are the same.)
    private static void AssertSameLines(IEnumerable<string> expected, IEnumerable<string> actual)
    {
        var (want, got) = (expected.ToList(), actual.ToList());
        Assert.Equal(want.Count, got.Count);
        for (var i = 0; i < want.Count; i++)
        {
            Assert.Equal(want[i], got[i]);
        }
    }

    // ---- the text that is read back -----------------------------------------------------------------------------------

    [Fact]
    public void Sample_document_text_reads_back_line_by_line()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = SampleDocument.BuildWithRegions(fonts);
        var pdf = Save(document);

        foreach (var page in new[] { 0, 1 })
        {
            // The box that is cut is the last of its page (it has a test of its own), so its lines come after those of the others.
            var boxes = regions.Where(region => region.Page == page && region.Layout is not null).ToList();
            var whole = boxes.Where(region => !region.Layout!.IsTruncated).SelectMany(region => SourceLines(region.Layout!)).ToList();
            var cutLines = boxes.Where(region => region.Layout!.IsTruncated).Sum(region => region.Layout!.LineCount);
            var lines = LogicalTextReader.ReadLines(pdf, page + 1).Select(line => line.TrimEnd()).ToList();

            Assert.Equal(whole.Count + cutLines, lines.Count);
            OrdinalAssert.Equal(whole, lines.Take(whole.Count));
        }
    }

    [Fact]
    public void Mixed_paragraph_reads_back_in_logical_order()
    {
        using var fonts = TestFonts.Collection();
        var (document, layout) = OneBox(fonts, TestText.MixedParagraph);

        Assert.Equal(1, layout.LineCount);
        var pdf = Save(document);
        Assert.Equal(TestText.MixedParagraph, LogicalTextReader.Read(pdf));
        OrdinalAssert.Equal([TestText.MixedParagraph], LogicalTextReader.ReadLines(pdf));
    }

    [Fact]
    public void Rtl_paragraph_with_digits_reads_back_in_logical_order()
    {
        using var fonts = TestFonts.Collection();
        var (document, layout) = OneBox(fonts, TestText.RtlParagraph, Arabic);

        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.Lines[0].IsRightToLeft);
        Assert.Equal(TestText.RtlParagraph, LogicalTextReader.Read(Save(document)));
    }

    [Theory]
    [InlineData(TextDirection.LeftToRight)]
    [InlineData(TextDirection.RightToLeft)]
    public void Wrapped_paragraphs_read_back_line_by_line_in_both_directions(TextDirection direction)
    {
        using var fonts = TestFonts.Collection();
        var text = string.Join(" ", TestText.MixedParagraph, TestText.RtlParagraph, TestText.Turkish, TestText.ArabicNoLigature, TestText.Chinese, TestText.ArabicLamAlef);
        var (document, layout) = OneBox(fonts, text, Latin, widthPt: 150, direction: direction);

        Assert.True(layout.LineCount >= 6);
        OrdinalAssert.Equal(SourceLines(layout), LogicalTextReader.ReadLines(Save(document)).Select(line => line.TrimEnd()));
    }

    [Fact]
    public void Ellipsized_line_reads_back_with_the_ellipsis()
    {
        using var fonts = TestFonts.Collection();
        var (document, layout) = OneBox(fonts, SampleDocument.LongEnglish, widthPt: 100, maxLines: 2);

        Assert.True(layout.IsTruncated);
        var last = layout.Lines[^1];
        Assert.True(last.TextStart + last.TextLength < layout.Text.Length); // there is text after the last line

        var pdf = Save(document);
        var lines = LogicalTextReader.ReadLines(pdf);

        Assert.Equal(layout.LineCount, lines.Count);
        OrdinalAssert.Equal(SourceLines(layout).SkipLast(1), lines.SkipLast(1).Select(line => line.TrimEnd()));
        Assert.Equal(layout.Text.Substring(last.TextStart, last.TextLength) + Ellipsis, lines[^1]); // the text that is kept, and the mark
        Assert.DoesNotContain("afternoon", LogicalTextReader.Read(pdf), StringComparison.Ordinal); // what was cut is not in the file
    }

    [Fact]
    public void Ellipsized_right_to_left_line_reads_back_with_the_ellipsis_at_the_end_of_the_text()
    {
        using var fonts = TestFonts.Collection();
        var text = string.Join(" ", Enumerable.Repeat(TestText.ArabicNoLigature, 3));
        var (document, layout) = OneBox(fonts, text, Arabic, widthPt: 87, maxLines: 2); // as wide as the sample of the golden text layout: the line is cut inside its last word

        Assert.True(layout.IsTruncated);
        Assert.True(layout.Lines[0].IsRightToLeft);
        var last = layout.Lines[^1];
        var lines = LogicalTextReader.ReadLines(Save(document));

        Assert.Equal(layout.Text.Substring(last.TextStart, last.TextLength) + Ellipsis, lines[^1]);
    }

    [Fact]
    public void Missing_character_reads_back_as_itself()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var (document, _) = OneBox(fonts, "A\u4E2DB");

        var text = LogicalTextReader.Read(Save(document));

        Assert.Equal("A\u4E2DB", text);
        Assert.DoesNotContain('\0', text);
        Assert.Single(document.Warnings); // and it is said that the character is missing
    }

    // Skia writes what a glyph stands for only where it does not know that already, and for glyph 0 (the glyph of a character that no font has) it never
    // knows it, but takes the first text that is drawn with that glyph for its text and writes nothing for it: the first missing character of a font is read
    // back as U+0000. What is read back from a cluster that is the first, the same text again, and another text, in a run of either direction, in
    // a font with TrueType outlines and in one with CFF outlines (a Type 3 font in the file), is checked here. U+263A, U+263B, U+1234 and U+1235 are
    // in none of the fonts of the collection, and U+4E2D is in the CJK font only.
    [Theory]
    [InlineData("Noto Sans", "A\u4E2DB")]
    [InlineData("Noto Sans", "\u4E2D\u4E2D\u4E2E\u4E2D")] // the same text twice, another, the first again
    [InlineData("Noto Sans", "\u4E2D")] // a line that is one missing character
    [InlineData("Noto Sans", "\u4E2D\u4E2E\u4E2D\u4E2E")]
    [InlineData("Noto Sans Arabic", "\u0628\u263A\u0627")] // a symbol between two Arabic letters: a missing character in the middle of a right-to-left run
    [InlineData("Noto Sans Arabic", "\u263A\u0628")] // at the start of it
    [InlineData("Noto Sans Arabic", "\u0628\u263A")] // at the end
    [InlineData("Noto Sans Arabic", "\u0628\u263A\u263B\u263A\u0627")] // several, one of them twice
    [InlineData("Noto Sans CJK SC", "\u4E0A\u1234\u6587")]
    [InlineData("Noto Sans CJK SC", "\u1234\u1234\u1235")]
    public void Missing_characters_read_back_as_themselves_in_every_kind_of_run(string family, string text)
    {
        // The collection has the fonts of the family and the fallback chain that these characters are missing in: for Latin, Noto Sans alone (the CJK font has U+4E2D).
        using var fonts = family switch
        {
            TestCollections.LatinFamily => TestFonts.LatinOnlyCollection(),
            TestCollections.ArabicFamily => TestCollections.LatinArabic(),
            _ => TestFonts.Collection(),
        };
        var (document, layout) = OneBox(fonts, text, new TextStyle { FontFamily = family, Size = 12 });

        var read = LogicalTextReader.Read(Save(document));

        Assert.Equal(text, read);
        Assert.DoesNotContain('\0', read);
        Assert.Equal(1, layout.LineCount);
        Assert.NotEmpty(document.Warnings);
    }

    [Fact]
    public void Missing_characters_read_back_when_the_font_has_no_space_to_draw_beside_them()
    {
        // A font made from Noto Sans that has the glyph of "A" and no other: no space, so the glyph that goes with the glyph 0 is glyph 0 again.
        using var source = TestFonts.Latin();
        var bare = FontSubsetter.Subset(source, TestFonts.GlyphIds(source, "A"));
        using (var face = FontFace.Load(bare))
        {
            Assert.False(face.TryGetGlyph(0x20, out _));
        }

        using var fonts = new FontCollection();
        fonts.Add(bare);
        var family = Assert.Single(fonts.Families);
        fonts.SetFallback(family);
        var (document, _) = OneBox(fonts, "A\u4E2DA\u4E2EA\u4E2D", new TextStyle { FontFamily = family, Size = 12 });

        Assert.Equal("A\u4E2DA\u4E2EA\u4E2D", LogicalTextReader.Read(Save(document)));
    }

    [Fact]
    public void Tab_and_control_characters_do_not_become_nul()
    {
        using var fonts = TestFonts.Collection();
        var (document, _) = OneBox(fonts, "a\tb\u200Bc");

        var text = LogicalTextReader.Read(Save(document));

        Assert.DoesNotContain('\0', text);
        var (a, b, c) = (text.IndexOf('a'), text.IndexOf('b'), text.IndexOf('c'));
        Assert.True(a >= 0 && a < b && b < c, $"a, b and c in this order in \"{text}\"");
    }

    // What each kind of character that is not drawn reads back as: the character that was put in, whatever the shaper was given for it (a space for the tab,
    // the zero width space for a control character). U+0000 is the one that the file does not have: most readers take it for the end of a string.
    [Theory]
    [InlineData("\t", "\t")]
    [InlineData("\0", "")]
    [InlineData("\u0001", "\u0001")]
    [InlineData("\u001F", "\u001F")]
    [InlineData("\u007F", "\u007F")]
    [InlineData("\u0080", "\u0080")] // a control character of the second block, of two bytes in UTF-8
    [InlineData("\u009F", "\u009F")]
    [InlineData("\n", "\n")] // the end of a paragraph, a character that the layout does not draw
    [InlineData("\r\n", "\r\n")]
    [InlineData("\r", "\r")]
    [InlineData("\u000B", "\u000B")] // the line tabulation and the form feed end a paragraph too
    [InlineData("\u000C", "\u000C")]
    [InlineData("\u2028", "\u2028")] // a line separator, which is three bytes as the zero width space is
    [InlineData("\u2029", "\u2029")]
    [InlineData("\u200B", "\u200B")]
    [InlineData("\u200C", "\u200C")]
    [InlineData("\u200D", "\u200D")]
    [InlineData("\u200E", "\u200E")]
    [InlineData("\u202A", "\u202A")]
    [InlineData("\u2060", "\u2060")]
    [InlineData("\uFEFF", "\uFEFF")]
    [InlineData("\u00AD", "\u00AD")]
    public void Characters_that_are_not_drawn_read_back_as_themselves_and_U0000_is_left_out(string character, string expected)
    {
        using var fonts = TestFonts.Collection();
        var (document, _) = OneBox(fonts, $"ab{character}cd");

        var text = LogicalTextReader.Read(Save(document));

        Assert.DoesNotContain('\0', text);
        Assert.Equal($"ab{expected}cd", text);
    }

    [Fact]
    public void A_space_reads_back_as_a_space_beside_the_characters_that_are_drawn_as_a_space_or_not_drawn()
    {
        // The tab is drawn with the glyph of the space, and a control character with the glyph of the zero width space, which is the glyph of the space too:
        // a space of the text, with the glyph that it is drawn with, has to read back as a space still.
        using var fonts = TestFonts.Collection();
        const string text = "a b\tc d\u0001e f\u007Fg h\u0000i j";
        var (document, _) = OneBox(fonts, text);

        Assert.Equal(text.Replace("\0", string.Empty, StringComparison.Ordinal), LogicalTextReader.Read(Save(document)));
    }

    // The place of U+0000 in a text: the file has what is around it, and the characters that are around it keep what they stand for (the glyph of a
    // missing character is the one that has no text of its own, which is a thing that a glyph next to it, taking the place of U+0000, could disturb).
    [Theory]
    [InlineData("\0", "")]
    [InlineData("\0\0\0", "")]
    [InlineData("a\0", "a")]
    [InlineData("\0a", "a")]
    [InlineData("a\0b", "ab")]
    [InlineData("a\0\0b", "ab")]
    [InlineData("\0a\0b\0", "ab")]
    [InlineData("ab\0\0", "ab")]
    [InlineData("\0\0ab", "ab")]
    [InlineData("a\0 \0b", "a b")]
    [InlineData("\u00E9\0\u00E9", "\u00E9\u00E9")] // a character of two bytes on both sides
    [InlineData("\u0130\0\u0131", "\u0130\u0131")]
    [InlineData("\u4E2D\0", "\u4E2D")] // a missing character, and U+0000 after it, before it, between two, and in the middle of letters
    [InlineData("\0\u4E2D", "\u4E2D")]
    [InlineData("\u4E2D\0\u4E2D", "\u4E2D\u4E2D")]
    [InlineData("A\u4E2D\0B", "A\u4E2DB")]
    [InlineData("A\0\u4E2DB", "A\u4E2DB")]
    [InlineData("\0\u4E2D\0\u4E2E\0\u4E2D\0", "\u4E2D\u4E2E\u4E2D")]
    public void U0000_is_left_out_of_the_text_of_the_file_wherever_it_is(string text, string expected)
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var (document, _) = OneBox(fonts, text);

        var read = LogicalTextReader.Read(Save(document));

        Assert.DoesNotContain('\0', read);
        Assert.Equal(expected, read);
    }

    // The same in a run that goes from right to left, where the glyphs are in the file in the order of sight and the text in the order of reading.
    [Theory]
    [InlineData("\u0628\t\u0627", "\u0628\t\u0627")]
    [InlineData("\u0628\u0001\u0627", "\u0628\u0001\u0627")]
    [InlineData("\u0628\u007F\u0627", "\u0628\u007F\u0627")]
    [InlineData("\u0628\0\u0627", "\u0628\u0627")]
    [InlineData("\0\u0628\u0627", "\u0628\u0627")]
    [InlineData("\u0628\u0627\0", "\u0628\u0627")]
    [InlineData("\0\u0628\0\u0627\0", "\u0628\u0627")]
    [InlineData("\u0645\u0631\n\u0645\0\u0631\r\n\t\u0645", "\u0645\u0631\n\u0645\u0631\r\n\t\u0645")] // paragraph ends, and U+0000, between lines that go from right to left
    [InlineData("\u0628\u0627 \t\u0628\u0627 \u0001 \u0628\u0627\0", "\u0628\u0627 \t\u0628\u0627 \u0001 \u0628\u0627")]
    [InlineData("\u0643\u062A\u0627\u0628\t\u0627\u0644\u0646\u062B\u0631\0 \u0644\u0644\u0642\u0631\u0627\u0621\u0629", "\u0643\u062A\u0627\u0628\t\u0627\u0644\u0646\u062B\u0631 \u0644\u0644\u0642\u0631\u0627\u0621\u0629")]
    public void Characters_that_are_not_drawn_read_back_in_a_run_that_goes_from_right_to_left(string text, string expected)
    {
        using var fonts = TestFonts.Collection();
        var (document, layout) = OneBox(fonts, text, Arabic, direction: TextDirection.RightToLeft);

        Assert.True(layout.Lines[0].IsRightToLeft);
        Assert.Equal(expected, LogicalTextReader.Read(Save(document)));
    }

    // A line that ends the paragraph keeps the character that ends it in the file, as a line of the text does, and the lines that follow come after it.
    [Fact]
    public void The_end_of_a_paragraph_is_in_the_file_as_it_is_in_the_text()
    {
        using var fonts = TestFonts.Collection();
        var (document, layout) = OneBox(fonts, "first\nsecond\r\nthird\u2029fourth");

        var pdf = Save(document);

        Assert.Equal(4, layout.LineCount);
        Assert.Equal("first\nsecond\r\nthird\u2029fourth", LogicalTextReader.Read(pdf));
        AssertSameLines(["first\n", "second\r\n", "third\u2029", "fourth"], LogicalTextReader.ReadLines(pdf));
    }

    // Skia cannot write half of a pair of surrogates: the file has the replacement character for it, as the shaper is given it, and a pair is kept.
    [Fact]
    public void A_surrogate_without_its_pair_is_the_replacement_character_and_a_pair_is_kept()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var (document, _) = OneBox(fonts, "a\uD800b\uDC00c\U0001F600d");

        Assert.Equal("a\uFFFDb\uFFFDc\U0001F600d", LogicalTextReader.Read(Save(document)));
    }

    // The text of a line that is cut is the text that is kept, with the characters in it as they are in the source, and the mark.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_line_that_is_cut_has_the_kept_text_as_it_is_in_the_source_and_the_ellipsis(bool rightToLeft)
    {
        using var fonts = TestFonts.Collection();
        var word = rightToLeft ? TestText.ArabicNoLigature : "alpha";
        var text = string.Join("\t", Enumerable.Repeat(word, 12));
        var (document, layout) = OneBox(fonts, text, rightToLeft ? Arabic : Latin, widthPt: 110, maxLines: 2);

        Assert.True(layout.IsTruncated);
        var last = layout.Lines[^1];
        var kept = layout.Text.Substring(last.TextStart, last.TextLength);
        Assert.Contains('\t', kept); // the tab is in what is kept
        var lines = LogicalTextReader.ReadLines(Save(document));

        Assert.Equal(layout.LineCount, lines.Count);
        Assert.Equal(kept + Ellipsis, lines[^1]);
        AssertSameLines(SourceLines(layout).SkipLast(1), lines.SkipLast(1).Select(line => line.TrimEnd()));
        Assert.DoesNotContain('\0', string.Concat(lines));
    }

    [Fact]
    public void Transparent_text_stays_in_the_file_where_it_can_be_read()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(300), Text = "Invisible but there", Style = Latin with { Color = Color.Transparent } });

        Assert.Equal("Invisible but there", LogicalTextReader.Read(Save(document)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_line_is_drawn_in_parts_and_is_read_back_in_order_and_where_it_was_put(bool rightToLeft)
    {
        // 14400 pt, the widest page, holds the line; 2000 glyphs are more than a run is drawn with at once.
        using var fonts = TestFonts.Collection();
        var text = rightToLeft ? string.Concat(Enumerable.Repeat("\u0643\u062A\u0627\u0628 \u0627\u0644\u0646\u062B\u0631 ", 160)).TrimEnd() : string.Concat(Enumerable.Repeat("abcdefghij", 200));
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(14400), Length.Pt(100)), Length.Zero);
        var layout = page.AddText(new TextBox { Width = Length.Pt(14000), Text = text, Style = rightToLeft ? Arabic : Latin });

        Assert.Equal(1, layout.LineCount);
        var item = Assert.Single(document.BuildDisplayLists()[0].Items.OfType<GlyphRunItem>(), i => i.Run.GlyphIds.Length > 1000);
        Assert.True(item.Run.GlyphIds.Length > 1000);

        var pdf = Save(document);

        Assert.Equal(text, LogicalTextReader.Read(pdf));
        using var read = PdfDocument.Open(pdf);
        var letters = read.GetPage(1).Letters.ToList();
        var run = item.Run;
        Assert.Equal(run.GlyphIds.Length, letters.Count);
        var heightPt = read.GetPage(1).Height; // the height of the page in the file: whole points; the drawing hangs from the top of it

        // The parts of a run are drawn in the order of the text, so for a run that goes from right to left the glyphs are not in the file in
        // the order of the run: the positions are compared as sets.
        var expectedX = Enumerable.Range(0, run.GlyphIds.Length).Select(i => item.XFixed / 64.0 + run.X[i]).Order().ToList();
        var actualX = letters.Select(letter => letter.StartBaseLine.X).Order().ToList();
        for (var i = 0; i < actualX.Count; i++)
        {
            Assert.True(Math.Abs(actualX[i] - expectedX[i]) <= 0.05, $"glyph {i} in the order of x: {actualX[i]} against {expectedX[i]}");
        }

        var expectedY = Enumerable.Range(0, run.GlyphIds.Length).Select(i => heightPt - (item.BaselineYFixed / 64.0 - run.Y[i])).Order().ToList();
        var actualY = letters.Select(letter => letter.StartBaseLine.Y).Order().ToList();
        for (var i = 0; i < actualY.Count; i++)
        {
            Assert.True(Math.Abs(actualY[i] - expectedY[i]) <= 0.05, $"glyph {i} in the order of y: {actualY[i]} against {expectedY[i]}");
        }
    }

    [Fact]
    public void Saving_does_not_change_the_document()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var before = DisplayListWriter.Write(document.BuildDisplayLists());
        var warnings = document.Warnings.ToList();

        Save(document);

        Assert.Equal(before, DisplayListWriter.Write(document.BuildDisplayLists()));
        Assert.Equal(warnings, document.Warnings);
        Assert.Equal(2, document.Pages.Count);
    }

    // ---- pages --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Page_count_and_sizes()
    {
        using var fonts = TestFonts.Collection();
        using var pdf = PdfDocument.Open(Save(SampleDocument.Build(fonts)));

        Assert.Equal(2, pdf.NumberOfPages);
        var (first, second) = (pdf.GetPage(1), pdf.GetPage(2));
        Assert.Equal(842, first.Width, 1);
        Assert.Equal(595, first.Height, 1);
        Assert.Equal(420, second.Width, 1);
        Assert.Equal(595, second.Height, 1);

        // The drawing library writes the size of a page in whole points, to the nearest: A4 landscape is 841.89 x 595.28 pt, and 842 x 595 in the file.
        Assert.Equal(Math.Round(PageSize.A4.Landscape().Width.Points), first.Width);
        Assert.Equal(Math.Round(PageSize.A4.Landscape().Height.Points), first.Height);
        Assert.Equal(Math.Round(PageSize.A5.Width.Points), second.Width);
        Assert.Equal(Math.Round(PageSize.A5.Height.Points), second.Height);
    }

    [Fact]
    public void A_page_without_content_is_a_page()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.Letter, Length.Mm(10));
        document.AddPage(PageSize.A3, Length.Zero);

        using var pdf = PdfDocument.Open(Save(document));

        Assert.Equal(2, pdf.NumberOfPages);
        Assert.Equal(612, pdf.GetPage(1).Width);
        Assert.Equal(792, pdf.GetPage(1).Height);
        Assert.Empty(pdf.GetPage(1).Letters);
        Assert.Equal(Math.Round(PageSize.A3.Width.Points), pdf.GetPage(2).Width);
        Assert.Equal(Math.Round(PageSize.A3.Height.Points), pdf.GetPage(2).Height);
    }

    // ---- fonts --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Each_truetype_font_is_embedded_once_as_a_subset()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var faces = document.BuildDisplayLists().SelectMany(list => list.Items).OfType<GlyphRunItem>().Select(item => item.Run.Face).Distinct().ToList();
        var truetype = faces.Where(face => face.HasTrueTypeOutlines).ToList();
        Assert.Equal(3, truetype.Count); // Noto Sans (regular and bold) and Noto Sans Arabic, which the two pages and many runs use
        Assert.Equal(4, faces.Count); // and the CFF font, which is not a font program in the file

        var pdf = Save(document);
        var lengths = PdfBytes.EmbeddedFontLengths(pdf);

        Assert.Equal(truetype.Count, lengths.Count);
        foreach (var (embedded, original) in lengths.Order().Zip(truetype.Select(face => face.Data.Length).Order()))
        {
            Assert.True(embedded < original / 4, $"{embedded} bytes of font program for a font file of {original} bytes");
        }

        Assert.True(PdfBytes.ContainsType3Font(pdf)); // the CFF font
    }

    [Fact]
    public void A_font_that_is_used_on_two_pages_is_one_subset_with_the_glyphs_of_both()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(300), Text = "Alpha", Style = Latin });
        document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(300), Text = "Zulu", Style = Latin });

        var pdf = Save(document);

        Assert.Single(PdfBytes.EmbeddedFontLengths(pdf));
        Assert.Equal("Alpha", LogicalTextReader.Read(pdf, 1));
        Assert.Equal("Zulu", LogicalTextReader.Read(pdf, 2));
    }

    // ---- the same file each time ----------------------------------------------------------------------------------------

    [Fact]
    public void Pdf_is_identical_when_saved_twice()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        var first = Save(document);
        var second = Save(document);

        Assert.Equal(first, second);
        Assert.Equal(first, Save(SampleDocument.Build(fonts))); // and of a document that is built again
    }

    [Fact]
    public void Pdf_is_identical_whatever_Skia_has_made_before()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var first = Save(document);

        // Skia numbers its typefaces in the order in which they are made, and a table of them could change the order of what it writes.
        var others = new List<SkiaSharp.SKTypeface>();
        try
        {
            for (var i = 0; i < 7; i++)
            {
                using var data = SkiaSharp.SKData.CreateCopy(TestFonts.Bytes("NotoSans-Italic.ttf"));
                others.Add(SkiaSharp.SKTypeface.FromData(data, 0));
            }

            Assert.Equal(first, Save(document));
        }
        finally
        {
            others.ForEach(typeface => typeface.Dispose());
        }
    }

    [Fact]
    public void Pdf_has_no_timestamps()
    {
        using var fonts = TestFonts.Collection();
        var text = Encoding.Latin1.GetString(Save(SampleDocument.Build(fonts)));

        foreach (var key in new[] { "/CreationDate", "/ModDate", "/Producer", "/Creator", "/Title", "/Author", "/Subject", "/Keywords" })
        {
            Assert.DoesNotContain(key, text, StringComparison.Ordinal);
        }
    }

    // ---- progress and cancellation --------------------------------------------------------------------------------------

    [Fact]
    public async Task Progress_reports_every_page()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 7);
        var progress = new InlineProgress();
        using var stream = new MemoryStream();

        await document.SavePdfAsync(stream, CancellationToken.None, progress);

        Assert.Equal(Enumerable.Range(1, 7), progress.Values);
        Assert.Equal(7, PdfDocument.Open(stream.ToArray()).NumberOfPages);
    }

    [Fact]
    public async Task Async_save_gives_the_same_bytes_as_save()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        using var stream = new MemoryStream();

        await document.SavePdfAsync(stream);

        Assert.Equal(Save(document), stream.ToArray());
    }

    [Fact]
    public async Task Cancellation_stops_between_pages()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 50);
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress(value =>
        {
            if (value == 3)
            {
                cancellation.Cancel();
            }
        });
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<OperationCanceledException>(() => document.SavePdfAsync(stream, cancellation.Token, progress));

        Assert.Equal([1, 2, 3], progress.Values); // no fourth page after the one that cancelled
        Assert.True(stream.Length > 0); // the pages that were done are in the stream: a part of a file
        Assert.DoesNotContain("%%EOF", Encoding.Latin1.GetString(stream.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_that_is_cancelled_before_the_save_writes_nothing()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 3);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var progress = new InlineProgress();
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<OperationCanceledException>(() => document.SavePdfAsync(stream, cancellation.Token, progress));

        Assert.Empty(progress.Values);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Progress_is_reported_where_the_save_was_called_even_when_the_stream_is_slow()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 4);
        using var context = new SingleThreadContext();
        var stream = new YieldingStream();
        var progress = new InlineProgress();

        context.Run(() => document.SavePdfAsync(stream, CancellationToken.None, progress));

        Assert.Equal([1, 2, 3, 4], progress.Values);
        Assert.All(progress.Threads, thread => Assert.Equal(context.ThreadId, thread)); // each in the context of the caller, none on the pool
        Assert.True(context.Posts >= 1); // the work did go back to the context after a write
        Assert.Equal(Save(document), stream.ToArray());
    }

    [Fact]
    public async Task Pages_added_after_the_call_are_not_in_the_file()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 3);
        var stream = new GatedStream();

        // The first page is drawn in the call, and the write of its bytes waits for the gate: the call returns with the save under way.
        var save = document.SavePdfAsync(stream);
        Assert.False(save.IsCompleted);
        Assert.Equal(1, stream.WritesBegun);
        document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(200), Text = "Too late", Style = Latin });
        stream.Open();
        await save;

        using var pdf = PdfDocument.Open(stream.ToArray());
        Assert.Equal(3, pdf.NumberOfPages); // the document had three pages when the save was called
        Assert.Equal(4, document.Pages.Count);
    }

    [Fact]
    public async Task Output_is_written_from_the_position_of_the_stream_and_leaves_it_open()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var pdf = Save(document);
        using var stream = new MemoryStream();
        stream.Write(new byte[10]);

        document.SavePdf(stream);
        await document.SavePdfAsync(stream);
        document.RenderPage(0, stream, 72);

        // After the ten bytes that were there: the file, the file again, and the image. The stream is still there to be written to.
        var bytes = stream.ToArray();
        Assert.Equal(pdf, bytes[10..(10 + pdf.Length)]);
        Assert.Equal(pdf, bytes[(10 + pdf.Length)..(10 + (2 * pdf.Length))]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[(10 + (2 * pdf.Length))..(14 + (2 * pdf.Length))]);
        Assert.True(stream.CanWrite);
        stream.WriteByte(1);
    }

    // ---- arguments ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Save_rejects_bad_arguments()
    {
        using var fonts = TestFonts.Collection();
        var document = ManyPages(fonts, 1);
        var empty = NewDocument(fonts);
        using var writable = new MemoryStream();
        using var readOnly = new MemoryStream(new byte[16], writable: false);

        Assert.Throws<ArgumentNullException>(() => document.SavePdf(null!));
        Assert.Throws<ArgumentException>(() => document.SavePdf(readOnly));
        var noPages = Assert.Throws<InvalidOperationException>(() => empty.SavePdf(writable));
        Assert.Equal("A document needs at least one page.", noPages.Message);

        // SavePdfAsync throws these three from the call, as it is documented to, and does not give back a task that has failed. The assertions are
        // the ones that take no task: ThrowsAsync catches a failed task as well as an exception from the call, so it could not tell the two apart.
        Assert.Throws<ArgumentNullException>(() => { _ = document.SavePdfAsync(null!); });
        Assert.Throws<ArgumentException>(() => { _ = document.SavePdfAsync(readOnly); });
        var noPagesAsync = Assert.Throws<InvalidOperationException>(() => { _ = empty.SavePdfAsync(writable); });
        Assert.Equal("A document needs at least one page.", noPagesAsync.Message);

        Assert.Equal(0, writable.Length); // none of them wrote anything
    }

    [Fact]
    public void A_document_whose_fonts_are_disposed_cannot_be_saved()
    {
        var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        fonts.Dispose();
        using var stream = new MemoryStream();

        Assert.Throws<ObjectDisposedException>(() => document.SavePdf(stream));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Disposing_the_fonts_while_documents_are_saved_ends_the_saves_and_not_the_process()
    {
        using var fonts = TestFonts.Collection();
        var expected = Save(SampleDocument.Build(fonts));
        var documents = Enumerable.Range(0, 4).Select(_ => SampleDocument.Build(fonts)).ToList();
        using var oneSaved = new CountdownEvent(documents.Count);
        using var disposed = new ManualResetEventSlim();
        var outcomes = new string[documents.Count];

        ConcurrentWork.Run(documents.Count + 1, worker =>
        {
            if (worker == documents.Count)
            {
                Assert.True(oneSaved.Wait(TimeSpan.FromSeconds(30)));
                fonts.Dispose(); // while the others are saving
                disposed.Set();
                return;
            }

            var (saved, afterDisposal) = (0, 0);
            try
            {
                while (true)
                {
                    Assert.Equal(expected, Save(documents[worker])); // a save that is not stopped is a whole one
                    if (++saved == 1)
                    {
                        oneSaved.Signal();
                    }

                    // One save may have been under way when the fonts were disposed and finish; the one after it has to fail.
                    if (disposed.IsSet && ++afterDisposal > 1)
                    {
                        Assert.Fail("A save went on after the fonts were disposed.");
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                outcomes[worker] = "disposed";
            }
        });

        Assert.All(outcomes, outcome => Assert.Equal("disposed", outcome));
    }

    // ---- streams ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Save_to_a_non_seekable_stream_writes_the_same_bytes()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var expected = Save(document);

        var sync = new NonSeekableStream();
        document.SavePdf(sync);
        var async = new NonSeekableStream();
        await document.SavePdfAsync(async);

        Assert.Equal(expected, sync.ToArray());
        Assert.Equal(expected, async.ToArray());
    }

    // The body of a response in ASP.NET Core refuses synchronous writes, so that docs/output.md tells a web application to use SavePdfAsync, and to write
    // the bytes of an image with WriteAsync: what is said there is what these calls do.
    [Fact]
    public async Task A_stream_that_refuses_synchronous_writes_takes_SavePdfAsync_and_the_bytes_of_an_image()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var expected = Save(document);

        var response = new AsynchronousOnlyStream();
        await document.SavePdfAsync(response);

        Assert.Equal(expected, response.ToArray());
        Assert.Equal(0, response.Refusals); // not a synchronous write, and not a flush, was tried

        var image = new AsynchronousOnlyStream();
        await image.WriteAsync(document.RenderPage(0));
        Assert.Equal(document.RenderPage(0), image.ToArray());

        // The calls that write with a synchronous write meet the refusal of the stream, which they let through as it is, with nothing of the file in it.
        var save = new AsynchronousOnlyStream();
        var saveRefusal = Assert.Throws<InvalidOperationException>(() => document.SavePdf(save));
        Assert.Contains("Synchronous operations are disallowed", saveRefusal.Message, StringComparison.Ordinal);
        Assert.Equal(1, save.Refusals);
        Assert.Empty(save.ToArray());

        var render = new AsynchronousOnlyStream();
        Assert.Throws<InvalidOperationException>(() => document.RenderPage(0, render));
        Assert.True(render.Refusals >= 1);
        Assert.Empty(render.ToArray());
    }

    [Fact]
    public async Task Stream_that_throws_on_write_surfaces_a_managed_IOException()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var expected = Save(document);

        // A stream that is full from the first byte, and one that takes the first pages and then fails.
        var full = new FailingStream(0);
        Assert.Throws<IOException>(() => document.SavePdf(full));
        Assert.Equal(1, full.FailedWrites);
        await Assert.ThrowsAsync<IOException>(() => document.SavePdfAsync(new FailingStream(0)));

        var manyPages = ManyPages(fonts, 20);
        var partial = new FailingStream(2500);
        var progress = new InlineProgress();
        await Assert.ThrowsAsync<IOException>(() => manyPages.SavePdfAsync(partial, CancellationToken.None, progress));
        Assert.InRange(progress.Values.Count, 1, 19); // some pages were written before the stream failed, not all
        Assert.True(partial.Taken > 0 && partial.Taken <= 2500);

        // The process is alive, and the next save is as good as any.
        using var next = new MemoryStream();
        document.SavePdf(next);
        Assert.Equal(expected, next.ToArray());
    }

    // ---- the memory that a save holds -------------------------------------------------------------------------------------------

    // The given number of A5 pages with 30 lines of text on each (each page has its own text).
    private static Document FullPages(FontCollection fonts, int pages)
    {
        var document = NewDocument(fonts);
        for (var i = 1; i <= pages; i++)
        {
            var text = string.Join("\n", Enumerable.Range(1, 30).Select(n => $"Page {i}, line {n}: Book Corner 24.300 pp, AVATAR To fi ffi waffle"));
            document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(380), Text = text, Style = Latin with { Size = 6 } });
        }

        return document;
    }

    [Fact]
    public async Task SavePdfAsync_lets_go_of_the_bytes_that_it_has_copied_to_the_stream()
    {
        using var fonts = TestFonts.Collection();
        const int pageCount = 60;
        var document = FullPages(fonts, pageCount);
        var pages = document.BuildDisplayLists();

        // The buffer that Skia writes to, seen from outside: what it holds at each write of Skia, when its bytes are copied to the stream, and after each page.
        SkiaPdfBuffer? buffer = null;
        long heldAtMost = 0;
        var heldWhenCopied = new List<long>();
        var heldAfterPage = new List<long>();
        Func<SkiaPdfBuffer> newBuffer = () => buffer = new SkiaPdfBuffer(beforeWrite: () => heldAtMost = Math.Max(heldAtMost, buffer!.Length));
        var stream = new WatchedStream(_ => heldWhenCopied.Add(buffer!.Length));
        var progress = new InlineProgress(_ => heldAfterPage.Add(buffer!.Length));

        await SkiaPdfWriter.WriteAsync(pages, stream, CancellationToken.None, progress, newBuffer);

        var file = stream.ToArray();
        Assert.Equal(Save(document), file);

        // A copy after each page and one when the file is closed (what is then written is the fonts and the table of the file).
        Assert.Equal(pageCount + 1, stream.Writes.Count);
        Assert.All(stream.Writes, count => Assert.True(count > 0));
        Assert.Equal(file.Length, stream.Writes.Sum(count => (long)count));

        // What the buffer holds when a copy is made is what is copied and no more: the bytes of that page, not those of the pages before it too.
        Assert.Equal(stream.Writes.Select(count => (long)count), heldWhenCopied);

        // And once it has been copied it is let go.
        Assert.Equal(Enumerable.Repeat(0L, pageCount), heldAfterPage);

        // So the most that the buffer held at any time is the largest of the parts of the file, and not the file: not a third of it, where all the
        // pages together are most of it.
        heldAtMost = Math.Max(heldAtMost, stream.Writes.Max());
        Assert.Equal(stream.Writes.Max(), heldAtMost);
        Assert.True(heldAtMost * 3 < file.Length, $"The buffer held {heldAtMost} bytes at most, and the file has {file.Length}.");
    }

    [Fact]
    public void SavePdf_gives_the_whole_file_to_the_stream_in_one_write_when_it_is_made()
    {
        using var fonts = TestFonts.Collection();
        var pages = FullPages(fonts, 5).BuildDisplayLists();
        var stream = new WatchedStream();

        SkiaPdfWriter.Write(pages, stream);

        // Nothing is written before the file is whole (the failure of a buffer leaves the stream as it was: see the tests of that).
        Assert.Equal(stream.Length, Assert.Single(stream.Writes));
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(stream.ToArray(), 0, 5), StringComparison.Ordinal);
    }

    // ---- a buffer that fails ----------------------------------------------------------------------------------------------

    // The writes that Skia makes to the buffer of a save, counted. The buffer that is made fails at the write whose number is `failAt` (counted from
    // 1), as a buffer does when there is no more memory for it; what Skia writes after that is not taken and not counted.
    private sealed class Writes
    {
        public int Count { get; private set; }

        public Func<SkiaPdfBuffer> Buffer(int failAt = int.MaxValue) =>
            () => new SkiaPdfBuffer(beforeWrite: () =>
            {
                if (++Count == failAt)
                {
                    throw new IOException("The buffer is full.");
                }
            });
    }

    [Fact]
    public void A_failure_of_the_buffer_reaches_the_caller_of_a_save_and_nothing_reaches_the_stream()
    {
        using var fonts = TestFonts.Collection();
        var pages = SampleDocument.Build(fonts).BuildDisplayLists();

        // A save that does not fail: how many writes Skia makes to the buffer.
        var all = new Writes();
        using (var whole = new MemoryStream())
        {
            SkiaPdfWriter.Write(pages, whole, all.Buffer());
            Assert.True(whole.Length > 0);
        }

        Assert.True(all.Count > 10, $"Skia made {all.Count} writes to the buffer: too few for the test to say where in the file it fails");

        // The first write, one in the middle and the last (made when the file is closed) fail.
        foreach (var failAt in new[] { 1, all.Count / 2, all.Count })
        {
            using var stream = new MemoryStream();
            var failing = new Writes();

            var exception = Assert.Throws<IOException>(() => SkiaPdfWriter.Write(pages, stream, failing.Buffer(failAt)));

            Assert.Equal("The buffer is full.", exception.Message);
            Assert.Equal(failAt, failing.Count); // what Skia wrote after the failure was not taken
            Assert.Equal(0, stream.Length); // not a byte of a file that is not whole
        }
    }

    [Fact]
    public async Task A_failure_of_the_buffer_ends_SavePdfAsync_before_the_page_that_it_hit_is_written_or_reported()
    {
        using var fonts = TestFonts.Collection();
        var pages = ManyPages(fonts, 3).BuildDisplayLists();

        // A save that does not fail: after each page, how many writes Skia has made and how much the stream has.
        var all = new Writes();
        var writesAfterPage = new List<int>();
        var lengthAfterPage = new List<long>();
        using (var whole = new MemoryStream())
        {
            var progress = new InlineProgress(_ =>
            {
                writesAfterPage.Add(all.Count);
                lengthAfterPage.Add(whole.Length);
            });
            await SkiaPdfWriter.WriteAsync(pages, whole, CancellationToken.None, progress, all.Buffer());
        }

        Assert.Equal(3, writesAfterPage.Count);
        Assert.True(
            writesAfterPage[0] > 0 && writesAfterPage[0] < writesAfterPage[1] && writesAfterPage[1] < writesAfterPage[2] && writesAfterPage[2] < all.Count,
            $"Each page and the closing of the file are expected to make writes of their own; the writes after the pages: {string.Join(", ", writesAfterPage)} of {all.Count}");

        async Task AssertFailsAt(int failAt, int pagesDone)
        {
            using var stream = new MemoryStream();
            var progress = new InlineProgress();

            var exception = await Assert.ThrowsAsync<IOException>(() => SkiaPdfWriter.WriteAsync(pages, stream, CancellationToken.None, progress, new Writes().Buffer(failAt)));

            Assert.Equal("The buffer is full.", exception.Message);
            Assert.Equal(Enumerable.Range(1, pagesDone), progress.Values); // the page that was hit is not reported
            Assert.Equal(pagesDone == 0 ? 0 : lengthAfterPage[pagesDone - 1], stream.Length); // and the stream has what the pages before it gave, not a byte more
        }

        await AssertFailsAt(1, 0); // the first write of the first page
        await AssertFailsAt(writesAfterPage[0] + 1, 1); // the first write of the second page
        await AssertFailsAt(writesAfterPage[1], 1); // the last write of the second page
        await AssertFailsAt(all.Count, 3); // the last write of the file, made when it is closed: all three pages were done
    }

    // ---- the PDF and the page image come from one drawing ----------------------------------------------------------------

    [Fact]
    public void Pdf_and_image_agree()
    {
        // The two outputs draw a display list with the same method (it is read from the IL of both); what the PDF holds is where the display
        // list puts each glyph of the sample document, to 0.05 pt (the file has the positions to 0.001).
        const string draw = "Toykhan.Hattat.Skia.SkiaDisplayListRenderer.Draw";
        Assert.Contains(draw, IlCalls.CalledBy(typeof(SkiaPdfWriter)));
        Assert.Contains(draw, IlCalls.CalledBy(typeof(SkiaImageRenderer)));

        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var lists = document.BuildDisplayLists();
        using var pdf = PdfDocument.Open(Save(document));

        for (var p = 0; p < lists.Count; p++)
        {
            var heightPt = pdf.GetPage(p + 1).Height; // in whole points in the file: the drawing hangs from the top of the page, as that of the image does
            var expected = new List<(double X, double Y)>();
            foreach (var item in lists[p].Items.OfType<GlyphRunItem>())
            {
                for (var i = 0; i < item.Run.GlyphIds.Length; i++)
                {
                    expected.Add((item.XFixed / 64.0 + item.Run.X[i], heightPt - (item.BaselineYFixed / 64.0 - item.Run.Y[i])));
                }
            }

            var letters = pdf.GetPage(p + 1).Letters.ToList();
            Assert.Equal(expected.Count, letters.Count);
            for (var i = 0; i < letters.Count; i++)
            {
                Assert.True(Math.Abs(letters[i].StartBaseLine.X - expected[i].X) <= 0.05, $"page {p + 1} glyph {i}: x {letters[i].StartBaseLine.X} against {expected[i].X}");
                Assert.True(Math.Abs(letters[i].StartBaseLine.Y - expected[i].Y) <= 0.05, $"page {p + 1} glyph {i}: y {letters[i].StartBaseLine.Y} against {expected[i].Y}");
            }
        }
    }

    [Fact]
    public void Pdf_and_image_agree_on_where_each_picture_is()
    {
        // The pictures are drawn by the same method as the glyphs: what the PDF holds is where the display list puts each picture, to 0.05 pt (the
        // file has the positions to 0.001), in the order of the list, and the page image has them in the same places (the golden image of the
        // pictures).
        using var fonts = TestFonts.Collection();
        var (document, _) = PictureSample.Build(fonts);
        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();
        using var pdf = PdfDocument.Open(Save(document));
        var page = pdf.GetPage(1);

        var images = page.GetImages().ToList();

        Assert.Equal(items.Count, images.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var box = images[i].BoundingBox;
            Assert.True(Math.Abs(box.Left - (items[i].XFixed / 64.0)) <= 0.05, $"picture {i}: left {box.Left} against {items[i].XFixed / 64.0}");
            Assert.True(Math.Abs(box.Right - ((items[i].XFixed + items[i].WidthFixed) / 64.0)) <= 0.05, $"picture {i}: right {box.Right}");
            Assert.True(Math.Abs(box.Top - (page.Height - (items[i].YFixed / 64.0))) <= 0.05, $"picture {i}: top {box.Top}");
            var bottom = page.Height - ((items[i].YFixed + items[i].HeightFixed) / 64.0);
            Assert.True(Math.Abs(box.Bottom - bottom) <= 0.05, $"picture {i}: bottom {box.Bottom}");
            Assert.Equal((items[i].Image.PixelWidth, items[i].Image.PixelHeight), (images[i].WidthInSamples, images[i].HeightInSamples));
        }
    }

    // ---- several threads --------------------------------------------------------------------------------------------------

    // A document whose setting up is done may be written and drawn from any number of threads at the same time (decision K25), and each call gives
    // what a call that is alone gives, to the byte. The eight threads begin each round together, and each does another of the five kinds of output
    // than the one next to it, so that the saves of one document, the saves page by page and the images of its two pages are all under way at once.
    [Fact]
    public void Output_of_one_finished_document_from_many_threads_gives_what_a_call_of_its_own_gives()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        static byte[] ToArray(Action<MemoryStream> write)
        {
            using var stream = new MemoryStream();
            write(stream);
            return stream.ToArray();
        }

        var operations = new (string Name, Func<byte[]> Run)[]
        {
            ("SavePdf", () => Save(document)),
            ("SavePdfAsync", () => ToArray(stream => document.SavePdfAsync(stream).GetAwaiter().GetResult())),
            ("RenderPage(0)", () => document.RenderPage(0)),
            ("RenderPage(1, 144)", () => document.RenderPage(1, 144)),
            ("RenderPage(0, stream, 72)", () => ToArray(stream => document.RenderPage(0, stream, 72))),
        };
        var alone = operations.Select(operation => operation.Run()).ToArray(); // each of them, with nothing else going on
        Assert.Equal(alone[0], alone[1]); // the two saves give one file
        Assert.NotEqual(alone[2], alone[3]);

        const int workers = 8;
        using var together = new Barrier(workers);
        ConcurrentWork.Run(workers, worker =>
        {
            try
            {
                for (var round = 0; round < operations.Length; round++)
                {
                    Assert.True(together.SignalAndWait(TimeSpan.FromSeconds(60)), "The other workers did not come to the round.");
                    var which = (worker + round) % operations.Length;

                    var bytes = operations[which].Run();

                    Assert.True(alone[which].AsSpan().SequenceEqual(bytes), $"{operations[which].Name}, by worker {worker} in round {round}: not the bytes of a call that is alone");
                }
            }
            finally
            {
                together.RemoveParticipant(); // a worker that fails, or is done, does not keep the others waiting for a round that it will not come to
            }
        });
    }

    [Fact]
    public void Concurrent_saves_of_separate_documents()
    {
        using var fonts = TestFonts.Collection();
        var expected = Save(SampleDocument.Build(fonts));

        ConcurrentWork.Run(8, _ =>
        {
            for (var round = 0; round < 3; round++)
            {
                Assert.Equal(expected, Save(SampleDocument.Build(fonts)));
            }
        });
    }

    // ---- the reference reader -----------------------------------------------------------------------------------------------

    // Poppler (pdftotext) is the reference reader (see PopplerReaderTests). What it adds to Arabic text, which is a space beside each letter that
    // the font draws as a base glyph and a mark glyph, is known; so Arabic lines are compared without their spaces.
    private static string NoSpaces(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal);

    private static bool HasArabic(string text) => text.Any(c => c is >= '\u0600' and <= '\u06FF');

    [RequiresPopplerFact]
    public void Poppler_reads_the_sample_document()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = SampleDocument.BuildWithRegions(fonts);
        var lines = PopplerText.PdfToText(Save(document));
        var withoutSpaces = lines.Select(NoSpaces).ToList();

        // Every line of every box, as the layout has it (the box that is cut ends in the mark), except the paragraph that has digits in right-to-left
        // text, whose parts the reader puts in the order that it likes (the next test).
        foreach (var region in regions.Where(region => region.Layout is not null && region.Name != "rtl"))
        {
            var layout = region.Layout!;
            for (var i = 0; i < layout.LineCount; i++)
            {
                var line = layout.Lines[i];
                var expected = layout.Text.Substring(line.TextStart, line.TextLength).TrimEnd();
                if (layout.IsTruncated && i == layout.LineCount - 1)
                {
                    expected += Ellipsis;
                }

                if (HasArabic(expected))
                {
                    Assert.True(withoutSpaces.Contains(NoSpaces(expected)), $"{region.Name}, line {i}: \"{expected}\" is not among the lines of the reader: {string.Join(" | ", lines)}");
                }
                else
                {
                    Assert.True(lines.Contains(expected), $"{region.Name}, line {i}: \"{expected}\" is not among the lines of the reader: {string.Join(" | ", lines)}");
                }
            }
        }
    }

    // A known limit of the reference reader (decision K22): for this paragraph poppler (pdftotext 26.01) gives, for the same file, the parts in the order of the
    // text at one time and in the order of sight at another, whichever its analysis of the page ends with. So both are accepted here, and what is pinned is what
    // does not vary: the letters are all there (spaces left out, as the reader adds one beside an Arabic letter that the font draws as a base glyph and a
    // mark) and the number is in one piece. The order of the text is what the records of the file say, and Rtl_paragraph_with_digits_reads_back_in_logical_order
    // locks that from the records themselves, without a reader. The limit is written in docs/output.md.
    [RequiresPopplerFact]
    public void Poppler_reads_the_right_to_left_paragraph_with_digits()
    {
        using var fonts = TestFonts.Collection();
        var (document, _) = OneBox(fonts, TestText.RtlParagraph, Arabic);

        var line = Assert.Single(PopplerText.PdfToText(Save(document)));

        // The three parts are the Arabic before the number, the number and the Arabic after it. The reader writes them in the order of the text
        // or in the order of sight, whichever its build does; the letters are right, and the number is in the order of its digits.
        var logical = NoSpaces(TestText.RtlParagraph);
        var parts = TestText.RtlParagraph.Split("4821", StringSplitOptions.TrimEntries);
        var visual = NoSpaces(parts[1]) + "4821" + NoSpaces(parts[0]);
        Assert.True(new[] { logical, visual }.Contains(NoSpaces(line)), $"\"{line}\" is neither \"{logical}\" nor \"{visual}\" (spaces left out)");
        Assert.Contains("4821", line, StringComparison.Ordinal);
    }

    [RequiresPopplerFact]
    public void Poppler_reads_missing_characters_as_themselves()
    {
        using var latin = TestFonts.LatinOnlyCollection();
        using var all = TestFonts.Collection();
        var (latinDocument, _) = OneBox(latin, "A\u4E2DB \u4E2E\u4E2D tail");
        var (cjkDocument, _) = OneBox(all, "\u4E0A\u1234\u6587 \u1234\u1235", new TextStyle { FontFamily = TestCollections.CjkFamily, Size = 12 });

        // A missing character is drawn as the placeholder and is read as itself: TrueType outlines and the Type 3 font of CFF outlines both.
        OrdinalAssert.Equal(["A\u4E2DB \u4E2E\u4E2D tail"], PopplerText.PdfToText(Save(latinDocument)));
        OrdinalAssert.Equal(["\u4E0A\u1234\u6587 \u1234\u1235"], PopplerText.PdfToText(Save(cjkDocument)));
    }

    [RequiresPopplerFact]
    public void Poppler_reads_characters_that_are_not_drawn_without_a_nul()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var (document, _) = OneBox(fonts, "ab\tcd\u0001ef\u007Fgh\0ij");

        // The lines that the reader gives, as one text (a reader may break a line where there is a tab).
        var text = string.Join("\n", PopplerText.PdfToText(Save(document)));

        // No NUL (U+0000 is not in the file), and the letters are all there in their order. The reader puts the tab where it was as white space (poppler 26.01
        // gives a space), and what it does with the control characters is its own: it keeps them or leaves them out. (The helper leaves out the format characters.)
        Assert.DoesNotContain('\0', text);
        Assert.Equal("abcdefghij", new string(text.Where(char.IsLetter).ToArray()));
        Assert.True(char.IsWhiteSpace(text[text.IndexOf('b') + 1]) && text.IndexOf('c') > text.IndexOf('b') + 1, "the tab is read as white space");
    }
}
