using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The ellipsizer cuts a line at the end of its text and puts the ellipsis there. What the cut must be is worked out here from
/// HarfBuzz itself (RawShaping, which calls HarfBuzzSharp and nothing of the library): for every place where the line may end,
/// the width of the text before it and the ellipsis shaped as one text; the line must end at the last of those places that fits.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class EllipsizerTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const double Size = 12;
    private const string Ellipsis = "\U00002026";
    private const string ThreeDots = "...";
    private const uint LatinScript = 0x4C61746E; // Latn
    private const uint ArabicScript = 0x41726162; // Arab

    private static readonly TextAlign[] Alignments = [TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center];

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private sealed record Whole(ShapedParagraph Paragraph, LayoutLine Line, string Text);

    private static TextStyle StyleOf(string family = Latin) => new() { FontFamily = family, Size = Size };

    // The paragraph of the text (all of it, from the start of the text) and its one line, made without a width.
    private static Whole Single(FontCollection fonts, string text, TextDirection direction = TextDirection.Auto, string family = Latin)
    {
        var style = StyleOf(family);
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, direction, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var lines = LineBuilder.Build(paragraph, text, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        return new Whole(paragraph, Assert.Single(lines), text);
    }

    private static LayoutLine Cut(
        FontCollection fonts,
        Whole whole,
        int width,
        TextAlign align = TextAlign.Start,
        bool withMark = true,
        string family = Latin,
        MissingGlyphBehavior missing = MissingGlyphBehavior.ThrowException,
        List<HattatWarning>? warnings = null)
    {
        var ellipsizer = new Ellipsizer(StyleOf(family), fonts.Matcher, missing, warnings ?? []);
        return HangGuard.Run("Ellipsizer.Cut", () => ellipsizer.Cut(whole.Paragraph, whole.Text, whole.Line, width, align, withMark));
    }

    // The advance in 1/64 of a point of the text shaped as one, as HarfBuzz gives it, each glyph to the nearest 1/64 point.
    private static int RawAdvance(FontFace face, string text, bool rightToLeft = false, uint? script = null) =>
        RawShaping.Shape(face, text, rightToLeft, script: script).Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm));

    // The same without the spaces that end the text (the text is ASCII): the advance of the glyphs of the characters before them.
    private static int RawInk(FontFace face, string text, uint script)
    {
        var inkBytes = text.TrimEnd(' ').Length;
        return RawShaping.Shape(face, text, false, script: script)
            .Where(glyph => glyph.Cluster < inkBytes)
            .Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm));
    }

    // The places in the text of the paragraph where a cluster starts, and its end.
    private static HashSet<int> ClusterPlaces(Whole whole)
    {
        var places = new HashSet<int>(whole.Paragraph.Items.SelectMany(item => item.ClusterStarts)) { whole.Paragraph.Length };
        return places;
    }

    // What the shaper is given for a text (a tab is a space, a control character is the zero width space).
    private static string ShapedText(string text)
    {
        var shaped = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];
            if (char.IsHighSurrogate(character) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                shaped.Append(character).Append(text[++i]);
            }
            else if (char.IsSurrogate(character))
            {
                shaped.Append((char)0xFFFD);
            }
            else
            {
                shaped.Append((char)TextCharacters.ShapingCodePoint(character));
            }
        }

        return shaped.ToString();
    }

    private static string Utf8(LineFragment fragment) => Encoding.UTF8.GetString(fragment.Run.Utf8Text);

    // What holds for the line that a cut makes. It starts where the line started and holds the text that was kept; the fragments follow
    // each other with no gap; those of the kept text cover the kept range with no gap and no overlap, and hold its text; the mark is a
    // fragment of its own that has no text of the source; the widths add up.
    private static void AssertCut(Whole whole, LayoutLine cut, string? mark)
    {
        Assert.Equal(whole.Line.TextStart, cut.TextStart);
        Assert.True(cut.TextLength >= 0 && cut.TextLength <= whole.Line.TextLength);
        Assert.False(cut.EndsWithMandatoryBreak);

        long advance = 0;
        for (var f = 0; f < cut.Fragments.Count; f++)
        {
            var fragment = cut.Fragments[f];
            if (f > 0)
            {
                Assert.Equal(cut.Fragments[f - 1].XFixed + (long)cut.Fragments[f - 1].AdvanceFixed, fragment.XFixed);
            }

            advance += fragment.AdvanceFixed;
            Assert.Equal(fragment.AdvanceFixed, fragment.Run.AdvancesFixed.Sum(value => (long)value));
            Assert.NotEmpty(fragment.Run.GlyphIds);
        }

        Assert.Equal(cut.WidthFixed + (long)cut.TrailingWhitespaceFixed, advance);

        var marks = cut.Fragments.Where(fragment => fragment.TextLength == 0).ToList();
        if (mark is null)
        {
            Assert.Empty(marks);
        }
        else
        {
            var only = Assert.Single(marks);
            Assert.Equal(cut.TextStart + cut.TextLength, only.TextStart);
            Assert.Equal(mark, Utf8(only));
        }

        var at = cut.TextStart;
        var kept = new StringBuilder();
        foreach (var fragment in cut.Fragments.Where(fragment => fragment.TextLength > 0).OrderBy(fragment => fragment.TextStart))
        {
            Assert.Equal(at, fragment.TextStart);
            at += fragment.TextLength;
            kept.Append(Utf8(fragment));
            Assert.Equal(
                ShapedText(whole.Text.Substring(whole.Paragraph.Start + fragment.TextStart, fragment.TextLength)),
                Utf8(fragment));
        }

        Assert.Equal(cut.TextStart + cut.TextLength, at);
        Assert.Equal(ShapedText(whole.Text.Substring(whole.Paragraph.Start + cut.TextStart, cut.TextLength)), kept.ToString());
    }

    private static string KeptText(Whole whole, LayoutLine cut) =>
        whole.Text.Substring(whole.Paragraph.Start + cut.TextStart, cut.TextLength);

    // ---- the mark ---------------------------------------------------------------------------------------------------

    [Fact]
    public void The_mark_is_the_ellipsis_character_when_a_font_of_the_chain_has_it()
    {
        using var latin = TestCollections.Of("NotoSans-Regular.ttf");
        Assert.Equal(Ellipsis, new Ellipsizer(StyleOf(), latin.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);

        // The family that is asked for has none, a font of the fallback chain has it.
        using var chain = TestCollections.LatinArabic();
        Assert.Equal(Ellipsis, new Ellipsizer(StyleOf(TestCollections.ArabicFamily), chain.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);

        using var cjkThenLatin = TestCollections.Of("HattatTestCJK-Regular.otf", "NotoSans-Regular.ttf");
        cjkThenLatin.SetFallback(TestCollections.LatinFamily);
        Assert.Equal(Ellipsis, new Ellipsizer(StyleOf(TestCollections.CjkFamily), cjkThenLatin.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);
    }

    [Fact]
    public void The_mark_is_three_full_stops_when_no_font_has_the_ellipsis_character()
    {
        using var face = TestFonts.Cjk();
        Assert.False(face.TryGetGlyph(0x2026, out _));
        Assert.True(face.TryGetGlyph('.', out _));

        using var cjk = TestCollections.Of("HattatTestCJK-Regular.otf");
        Assert.Equal(ThreeDots, new Ellipsizer(StyleOf(TestCollections.CjkFamily), cjk.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);

        // Noto Sans Arabic, in the same way: the ellipsis is not in the font.
        using var arabic = TestCollections.Of("NotoSansArabic-Regular.ttf");
        Assert.Equal(ThreeDots, new Ellipsizer(StyleOf(TestCollections.ArabicFamily), arabic.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);
    }

    // ---- where the line is cut ----------------------------------------------------------------------------------------

    [Fact]
    public void A_line_that_fits_keeps_all_its_text_and_gets_the_mark()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "Book Corner";
        var whole = Single(fonts, text);

        foreach (var width in new[] { int.MaxValue, 100_000, RawAdvance(latin, text + Ellipsis, script: LatinScript) })
        {
            var cut = Cut(fonts, whole, width);

            AssertCut(whole, cut, Ellipsis);
            Assert.Equal((0, text.Length), (cut.TextStart, cut.TextLength));
            Assert.Equal(RawAdvance(latin, text + Ellipsis, script: LatinScript), cut.WidthFixed);
            Assert.Equal(0, cut.TrailingWhitespaceFixed);
        }
    }

    [Fact]
    public void The_longest_prefix_that_fits_with_the_mark_is_kept()
    {
        // Kerned pairs (AV, VA, AT, TA, To) are at the places where the line is cut: the text before the cut is shaped again with the
        // ellipsis, and its width is not the sum of the advances that the characters had in the whole line.
        const string text = "Book Corner 24.300 pp AVATAR To";
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var places = ClusterPlaces(whole);

        // The places where the line may end: before a cluster, and not after a space; and the width there.
        var ends = Enumerable.Range(0, text.Length + 1).Where(k => k == 0 || (places.Contains(k) && text[k - 1] != ' ')).ToArray();
        var widthAt = ends.ToDictionary(k => k, k => RawAdvance(latin, text[..k] + Ellipsis, script: LatinScript));
        Assert.Equal(text.Length, ends[^1]);

        var widths = ends.SelectMany(k => new[] { widthAt[k] - 1, widthAt[k], widthAt[k] + 1 }).Concat([0, 1, int.MaxValue]).Distinct().ToList();
        foreach (var width in widths)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(0).Max();

            var cut = Cut(fonts, whole, width);

            AssertCut(whole, cut, Ellipsis);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
        }
    }

    [Theory]
    [InlineData("كتاب النثر للقراءة كتاب النثر للقراءة")]
    [InlineData(TestText.ArabicLamAlef)] // lam and alef: two glyphs in Noto Sans Arabic
    public void The_longest_prefix_that_fits_with_the_mark_is_kept_in_a_right_to_left_line(string text)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        var whole = Single(fonts, text);
        Assert.True((whole.Paragraph.Bidi.ParagraphLevel & 1) == 1);
        var places = ClusterPlaces(whole);

        // The text is in Noto Sans Arabic; the ellipsis that Noto Sans Arabic does not have is in Noto Sans, as an item of its own.
        var mark = RawAdvance(latin, Ellipsis, rightToLeft: true, script: ArabicScript);
        var ends = Enumerable.Range(0, text.Length + 1).Where(k => k == 0 || (places.Contains(k) && text[k - 1] != ' ')).ToArray();
        var widthAt = ends.ToDictionary(k => k, k => RawAdvance(arabic, text[..k], rightToLeft: true, script: ArabicScript) + mark);
        Assert.True(ends.Length > 20);

        var widths = ends.SelectMany(k => new[] { widthAt[k] - 1, widthAt[k], widthAt[k] + 1 }).Concat([0, 1, int.MaxValue]).Distinct().ToList();
        foreach (var width in widths)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(0).Max();

            var cut = Cut(fonts, whole, width);

            AssertCut(whole, cut, Ellipsis);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
        }
    }

    [Fact]
    public void The_mark_of_a_font_that_has_it_is_cut_off_the_run_of_right_to_left_text_and_the_longest_prefix_is_kept()
    {
        // DejaVu Sans has the Arabic letters, true lam-alef ligature glyphs, and the ellipsis: the text and the mark are one run, which is
        // cut where the mark starts. The mark is the first glyphs of the run, the text that is kept follows it at its right.
        const string family = "DejaVu Sans";
        const string text = TestText.ArabicLamAlef;
        using var fonts = TestCollections.Of("DejaVuSans.ttf");
        using var dejavu = TestFonts.ArabicLigature();
        var whole = Single(fonts, text, family: family);
        Assert.Single(whole.Paragraph.Items);
        var places = ClusterPlaces(whole);
        Assert.True(places.Count < text.Length + 1, "The sample has no ligature: it does not show what it should.");

        var ends = Enumerable.Range(0, text.Length + 1).Where(k => k == 0 || (places.Contains(k) && text[k - 1] != ' ')).ToArray();
        var widthAt = ends.ToDictionary(k => k, k => RawAdvance(dejavu, text[..k] + Ellipsis, rightToLeft: true, script: ArabicScript));

        var widths = ends.SelectMany(k => new[] { widthAt[k] - 1, widthAt[k], widthAt[k] + 1 }).Concat([0, 1, int.MaxValue]).Distinct().ToList();
        foreach (var width in widths)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(0).Max();

            var cut = Cut(fonts, whole, width, family: family);

            AssertCut(whole, cut, Ellipsis);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
            Assert.Equal(0, cut.Fragments[0].TextLength); // the mark is at the left
            Assert.Equal(1, cut.Fragments.Count(fragment => fragment.TextLength == 0));
        }
    }

    [Fact]
    public void A_line_never_ends_inside_a_cluster()
    {
        // fi, ffi and fl are single glyphs in Noto Sans: no cut falls between their letters.
        const string text = "waffle fi ffi fl office chaffinch";
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var places = ClusterPlaces(whole);
        Assert.True(places.Count < text.Length + 1, "The sample has no ligature: it does not show what it should.");

        var ends = Enumerable.Range(0, text.Length + 1).Where(k => k == 0 || (places.Contains(k) && text[k - 1] != ' ')).ToArray();
        var widthAt = ends.ToDictionary(k => k, k => RawAdvance(latin, text[..k] + Ellipsis, script: LatinScript));

        for (var width = 0; width <= widthAt[text.Length] + 64; width += 23)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(0).Max();

            var cut = Cut(fonts, whole, width);

            AssertCut(whole, cut, Ellipsis);
            Assert.Contains(cut.TextLength, ends);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
        }
    }

    [Fact]
    public void The_text_before_the_mark_is_shaped_again_and_is_not_cut_out_of_the_line()
    {
        // The V of AVATAR has the advance that it gets from the pair VA in the line; before the ellipsis it has the one of the pair V and
        // the ellipsis. The width of the cut line is what the shaper gives for the text that is kept with the mark, not the sum of the
        // advances that its clusters had.
        const string text = "Book Corner 24.300 pp AVATAR To";
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var kept = text.IndexOf("AV", StringComparison.Ordinal) + 2;
        var width = RawAdvance(latin, text[..kept] + Ellipsis, script: LatinScript);

        var cut = Cut(fonts, whole, width);

        Assert.Equal(kept, cut.TextLength);
        Assert.Equal(width, cut.WidthFixed);
        var inTheLine = whole.Paragraph.Items.SelectMany(item => item.ClusterAdvancesFixed.Take(kept)).Sum() + RawAdvance(latin, Ellipsis, script: LatinScript);
        Assert.NotEqual(inTheLine, cut.WidthFixed);

        // The glyphs of the kept text are those of the text shaped alone with the mark.
        var raw = RawShaping.Shape(latin, text[..kept] + Ellipsis, false, script: LatinScript);
        var shown = cut.Fragments.SelectMany(fragment => fragment.Run.GlyphIds).Select(id => (uint)id).ToArray();
        Assert.Equal(raw.Select(glyph => glyph.Id).ToArray(), shown);
    }

    [Fact]
    public void An_arabic_letter_that_was_in_the_middle_of_a_word_takes_the_form_that_it_has_at_the_end_of_one()
    {
        var text = TestText.ArabicNoLigature;
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);

        // Keep "كتاب ال": its last letter, the lam, began a word that went on in the line, and ends the text that is kept.
        const int kept = 7;
        var mark = RawAdvance(latin, Ellipsis, rightToLeft: true, script: ArabicScript);
        var width = RawAdvance(arabic, text[..kept], rightToLeft: true, script: ArabicScript) + mark;

        var cut = Cut(fonts, whole, width);

        Assert.Equal(kept, cut.TextLength);
        var lastLetter = (uint)Encoding.UTF8.GetByteCount(text[..(kept - 1)]); // its position in the UTF-8 text
        var alone = RawShaping.Shape(arabic, text[..kept], true, script: ArabicScript);
        var inTheLine = RawShaping.Shape(arabic, text, true, script: ArabicScript);
        var formAlone = alone.Where(glyph => glyph.Cluster == lastLetter).Select(glyph => glyph.Id).ToArray();
        var formInTheLine = inTheLine.Where(glyph => glyph.Cluster == lastLetter).Select(glyph => glyph.Id).ToArray();
        Assert.False(formAlone.SequenceEqual(formInTheLine), "The sample does not show a letter that changes its form.");

        var shown = cut.Fragments.Where(fragment => fragment.TextLength > 0).Single().Run;
        Assert.Equal(alone.Select(glyph => glyph.Id).ToArray(), shown.GlyphIds.Select(id => (uint)id).ToArray());
        Assert.Equal(formAlone, Enumerable.Range(0, shown.GlyphIds.Length).Where(i => shown.Clusters[i] == lastLetter).Select(i => (uint)shown.GlyphIds[i]).ToArray());
    }

    [Fact]
    public void A_longer_text_may_be_narrower_and_then_it_is_the_one_that_is_kept()
    {
        // "كت" ends in the form that the teh has at the end of a word, with a long tail, which is wider than the form that it has inside a word and the alef after it
        // in "كتا": the longer text with the mark is narrower than the shorter one. The longest that fits is kept, which is the longer.
        var text = TestText.ArabicNoLigature;
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var mark = RawAdvance(latin, Ellipsis, rightToLeft: true, script: ArabicScript);
        var two = RawAdvance(arabic, text[..2], rightToLeft: true, script: ArabicScript) + mark;
        var three = RawAdvance(arabic, text[..3], rightToLeft: true, script: ArabicScript) + mark;
        Assert.True(three <= two, "The sample does not show a longer text that is narrower.");

        var cut = Cut(fonts, whole, two);

        Assert.True(cut.TextLength >= 3);
        Assert.True(cut.WidthFixed <= two);
    }

    // ---- what is not kept -------------------------------------------------------------------------------------------

    [Fact]
    public void Spaces_before_the_mark_are_not_kept()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        // The spaces at the end of the line.
        var trailing = Single(fonts, "Hello world   ");
        var cut = Cut(fonts, trailing, int.MaxValue);
        AssertCut(trailing, cut, Ellipsis);
        Assert.Equal(11, cut.TextLength);
        Assert.Equal(RawAdvance(latin, "Hello world" + Ellipsis, script: LatinScript), cut.WidthFixed);

        // Spaces that the cut would leave before the mark: the line goes back to the letter before them.
        var inside = Single(fonts, "alpha   beta");
        var width = RawAdvance(latin, "alpha   " + Ellipsis, script: LatinScript) + 5; // "alpha   " and the mark fit, "alpha   b" and the mark do not
        Assert.True(width < RawAdvance(latin, "alpha   b" + Ellipsis, script: LatinScript));
        var shortened = Cut(fonts, inside, width);
        AssertCut(inside, shortened, Ellipsis);
        Assert.Equal(5, shortened.TextLength);
        Assert.Equal(RawAdvance(latin, "alpha" + Ellipsis, script: LatinScript), shortened.WidthFixed);

        // A line of spaces and nothing else: only the mark.
        var blank = Single(fonts, "     ");
        var empty = Cut(fonts, blank, int.MaxValue);
        AssertCut(blank, empty, Ellipsis);
        Assert.Equal(0, empty.TextLength);
    }

    // The characters that a wrapped line lets hang at its end are not kept before the mark: the rule is the line builder's (spaces, the
    // characters that take no room, and the characters that are not drawn whatever their bidirectional class). Those that are not drawn
    // are of two kinds: the first four are of a class that does not hang (L, R, AL and S), and are not spaces for the bidirectional
    // algorithm, though they take no room and are not seen; the others are of a class that hangs. (The joiners are not here: HarfBuzz
    // makes one cluster of a letter and the joiner after it, and a cluster that has a letter does not hang.)
    public static TheoryData<int> CharactersThatAreNotDrawn => new()
    {
        0x200E, // left-to-right mark
        0x200F, // right-to-left mark
        0x061C, // Arabic letter mark
        0x001F, // information separator one (a control character of the class S, which the shaper is given as a zero width space)
        0x200B, // zero width space (class BN)
        0x2060, // word joiner (class BN)
        0x2066, // left-to-right isolate
    };

    [Theory]
    [MemberData(nameof(CharactersThatAreNotDrawn))]
    public void Characters_that_are_not_drawn_at_the_end_of_the_line_are_not_kept_before_the_mark(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var hidden = char.ConvertFromUtf32(codePoint);

        // After the spaces, before the spaces, and both, at the end of the line: the line goes back to the letter before all of them.
        foreach (var text in new[] { "Hello world  " + hidden, "Hello world" + hidden + "  ", "Hello world" + hidden, "Hello world " + hidden + " " + hidden })
        {
            var whole = Single(fonts, text);

            var cut = Cut(fonts, whole, int.MaxValue);

            AssertCut(whole, cut, Ellipsis);
            Assert.True(11 == cut.TextLength, $"U+{codePoint:X4} in \"{text}\": the line keeps {cut.TextLength} code units and should keep 11.");
            Assert.Equal(RawAdvance(latin, "Hello world" + Ellipsis, script: LatinScript), cut.WidthFixed);
        }
    }

    // A cut that lands right after the characters that are not drawn, which are followed by spaces, is one that a wrapped line does not
    // end at: at the width of the letters the line builder holds all of them on the line of the letters, and hangs them. So the line
    // that is cut goes back to the letter before them, and what it keeps is where the hanging part of the wrapped line starts.
    [Theory]
    [MemberData(nameof(CharactersThatAreNotDrawn))]
    public void A_cut_after_characters_that_are_not_drawn_and_before_spaces_goes_back_to_the_letter(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var hidden = char.ConvertFromUtf32(codePoint);
        var text = "alpha" + hidden + "   beta";
        var whole = Single(fonts, text);
        var width = RawAdvance(latin, "alpha" + Ellipsis, script: LatinScript) + 5; // "alpha" and the mark fit, "alpha   b" and the mark do not
        Assert.True(width < RawAdvance(latin, "alpha   b" + Ellipsis, script: LatinScript));

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.True(5 == cut.TextLength, $"U+{codePoint:X4}: the line keeps {cut.TextLength} code units and should keep 5.");
        Assert.Equal(RawAdvance(latin, "alpha" + Ellipsis, script: LatinScript), cut.WidthFixed);

        // The line builder, at the width of the letters, ends its line where the characters that hang end, and these are the characters that
        // the cut does not keep.
        var wrapped = LineBuilder.Build(whole.Paragraph, text, StyleOf(), RawAdvance(latin, "alpha", script: LatinScript), TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        Assert.Equal(5 + hidden.Length + 3, wrapped[0].TextLength);
        Assert.Equal(RawAdvance(latin, "alpha", script: LatinScript), wrapped[0].WidthFixed);
        Assert.Equal(cut.TextLength, wrapped[0].TextLength - hidden.Length - 3);
    }

    // Without a mark the characters that hang after the last letter that fits stay on the line, as they do on a wrapped line: the spaces,
    // and the characters that are not drawn after them, however many. (The search for a longer cut that fits goes on for MaxProbes ways of
    // cutting only, so more of them than that are kept only if the first estimate takes them for what hangs.)
    [Theory]
    [MemberData(nameof(CharactersThatAreNotDrawn))]
    public void A_cut_without_a_mark_keeps_the_characters_that_are_not_drawn_that_hang_after_the_spaces(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var hidden = new string((char)codePoint, Ellipsizer.MaxProbes + 4);
        var whole = Single(fonts, "alpha  " + hidden + "beta");
        var ink = RawAdvance(latin, "alpha", script: LatinScript);

        var cut = Cut(fonts, whole, ink, withMark: false);

        AssertCut(whole, cut, null);
        Assert.True(7 + hidden.Length == cut.TextLength, $"U+{codePoint:X4}: the line keeps {cut.TextLength} code units and should keep {7 + hidden.Length}.");
        Assert.Equal(ink, cut.WidthFixed);
        Assert.Equal(RawAdvance(latin, "alpha  ", script: LatinScript) - ink, cut.TrailingWhitespaceFixed);
    }

    [Theory]
    [InlineData("Hello\n")]
    [InlineData("Hello\r\n")]
    [InlineData("Hello\r")]
    [InlineData("Hello\U0000000B")] // line tabulation: a mandatory break that is not a space for the bidirectional algorithm
    [InlineData("Hello\U0000000C")]
    [InlineData("Hello\U00000085")]
    [InlineData("Hello\U00002028")]
    [InlineData("Hello\U00002029")]
    [InlineData("Hello  \n")]
    public void The_end_of_the_paragraph_is_not_kept(string text)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        Assert.True(whole.Line.EndsWithMandatoryBreak);

        var cut = Cut(fonts, whole, int.MaxValue);

        AssertCut(whole, cut, Ellipsis);
        Assert.Equal(5, cut.TextLength);
        Assert.Equal(RawAdvance(latin, "Hello" + Ellipsis, script: LatinScript), cut.WidthFixed);
        Assert.Equal(0, cut.TrailingWhitespaceFixed);
    }

    [Fact]
    public void An_empty_line_gets_the_mark_alone()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        foreach (var text in new[] { "", "\n", "\r\n" })
        {
            var whole = Single(fonts, text);

            var cut = Cut(fonts, whole, 100 * 64);

            AssertCut(whole, cut, Ellipsis);
            Assert.Equal((0, 0), (cut.TextStart, cut.TextLength));
            Assert.Equal(RawAdvance(latin, Ellipsis, script: LatinScript), cut.WidthFixed);
            var only = Assert.Single(cut.Fragments);
            Assert.Equal(0, only.TextLength);
        }
    }

    // ---- when nothing fits ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(int.MinValue)]
    public void The_mark_is_put_even_when_it_does_not_fit_and_alone(int width)
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, "Hello world");

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.Equal((0, 0), (cut.TextStart, cut.TextLength));
        var mark = RawAdvance(latin, Ellipsis, script: LatinScript);
        Assert.Equal(mark, cut.WidthFixed);
        Assert.True(mark > Math.Max(width, 0));
        Assert.Single(cut.Fragments);
    }

    [Fact]
    public void When_only_the_mark_fits_the_line_is_the_mark_alone()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, "Hello world");
        var mark = RawAdvance(latin, Ellipsis, script: LatinScript);

        var cut = Cut(fonts, whole, mark); // "H" and the mark are wider

        AssertCut(whole, cut, Ellipsis);
        Assert.Equal(0, cut.TextLength);
        Assert.Equal(mark, cut.WidthFixed);
        Assert.Single(cut.Fragments);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void The_three_full_stops_stay_on_one_line_when_nothing_fits(int width)
    {
        using var fonts = TestCollections.Of("HattatTestCJK-Regular.otf");
        using var face = TestFonts.Cjk();
        var whole = Single(fonts, "Hello world", family: TestCollections.CjkFamily);

        var cut = Cut(fonts, whole, width, family: TestCollections.CjkFamily);

        AssertCut(whole, cut, ThreeDots);
        Assert.Equal(0, cut.TextLength);
        var dots = Assert.Single(cut.Fragments);
        Assert.Equal(3, dots.Run.GlyphIds.Length);
        Assert.All(dots.Run.GlyphIds, id => Assert.Equal(RawShaping.Nominal(face, '.'), (uint)id));
        Assert.Equal(RawAdvance(face, ThreeDots), cut.WidthFixed);
    }

    [Fact]
    public void The_three_full_stops_replace_the_ellipsis_character_in_the_cut()
    {
        using var fonts = TestCollections.Of("HattatTestCJK-Regular.otf");
        using var face = TestFonts.Cjk();
        const string text = "Hello world Hello world";
        var whole = Single(fonts, text, family: TestCollections.CjkFamily);
        var kept = 10;
        var width = RawAdvance(face, text[..kept] + ThreeDots, script: LatinScript);

        var cut = Cut(fonts, whole, width, family: TestCollections.CjkFamily);

        AssertCut(whole, cut, ThreeDots);
        Assert.Equal(kept, cut.TextLength);
        Assert.Equal(width, cut.WidthFixed);
        var glyphs = cut.Fragments.SelectMany(fragment => fragment.Run.GlyphIds).ToArray();
        Assert.All(glyphs[^3..], id => Assert.Equal(RawShaping.Nominal(face, '.'), (uint)id));
    }

    // ---- a cut that has no mark -----------------------------------------------------------------------------------

    [Fact]
    public void A_cut_without_a_mark_keeps_the_longest_prefix_that_fits_and_the_spaces_that_hang_after_it()
    {
        const string text = "Book Corner 24.300 pp AVATAR To";
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var places = ClusterPlaces(whole);

        // A line may end after a space, whose width does not count: that is where wrapping lets a line end too.
        var ends = Enumerable.Range(1, text.Length).Where(places.Contains).ToArray();
        var widthAt = ends.ToDictionary(k => k, k => RawInk(latin, text[..k], LatinScript));

        var widths = ends.SelectMany(k => new[] { widthAt[k] - 1, widthAt[k], widthAt[k] + 1 }).Concat([0, 1, int.MaxValue]).Distinct().ToList();
        foreach (var width in widths)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(1).Max();

            var cut = Cut(fonts, whole, width, withMark: false);

            AssertCut(whole, cut, null);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
        }
    }

    [Fact]
    public void A_cut_without_a_mark_keeps_the_longest_prefix_that_fits_in_a_right_to_left_line()
    {
        const string text = TestText.ArabicLamAlef;
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        var whole = Single(fonts, text);
        var places = ClusterPlaces(whole);

        // The width of the letters of the first k characters shaped as one text, without the spaces that end it (they hang, at the left).
        int Ink(int k)
        {
            var inkBytes = Encoding.UTF8.GetByteCount(text[..k].TrimEnd(' '));
            return RawShaping.Shape(arabic, text[..k], true, script: ArabicScript)
                .Where(glyph => glyph.Cluster < inkBytes)
                .Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, arabic.UnitsPerEm));
        }

        var ends = Enumerable.Range(1, text.Length).Where(places.Contains).ToArray();
        var widthAt = ends.ToDictionary(k => k, Ink);

        var widths = ends.SelectMany(k => new[] { widthAt[k] - 1, widthAt[k], widthAt[k] + 1 }).Concat([0, 1, int.MaxValue]).Distinct().ToList();
        foreach (var width in widths)
        {
            var expected = ends.Where(k => widthAt[k] <= width).DefaultIfEmpty(1).Max();

            var cut = Cut(fonts, whole, width, withMark: false);

            AssertCut(whole, cut, null);
            Assert.True(
                (expected, widthAt[expected]) == (cut.TextLength, cut.WidthFixed),
                $"For the width {width}: the line should keep {expected} characters and be {widthAt[expected]} wide, and keeps {cut.TextLength} and is {cut.WidthFixed} wide.");
        }
    }

    [Fact]
    public void A_cut_without_a_mark_keeps_a_cluster_at_least()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "Hello world");

        var cut = Cut(fonts, whole, 1, withMark: false);

        AssertCut(whole, cut, null);
        Assert.Equal(1, cut.TextLength);
        Assert.True(cut.WidthFixed > 1);
    }

    [Fact]
    public void A_cut_without_a_mark_of_a_line_that_is_cut_inside_a_joined_word_shapes_it_again()
    {
        var text = TestText.ArabicNoLigature;
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        var whole = Single(fonts, text);
        var kept = 7;
        var width = RawAdvance(arabic, text[..kept], rightToLeft: true, script: ArabicScript);

        var cut = Cut(fonts, whole, width, withMark: false);

        AssertCut(whole, cut, null);
        Assert.Equal(kept, cut.TextLength);
        Assert.Equal(width, cut.WidthFixed);
    }

    // ---- structure --------------------------------------------------------------------------------------------------

    [Fact]
    public void In_a_left_to_right_line_the_mark_is_a_fragment_of_its_own_at_the_right()
    {
        // The mark is in the font of the text, and the script and the level of the text: it would be in the same item as the letters
        // before it, and the line is made of one fragment; the cut puts it in a fragment of its own, without text of the source.
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "Hello wonderful world";
        var whole = Single(fonts, text);
        Assert.Single(whole.Paragraph.Items);
        var width = RawAdvance(latin, "Hello wonder" + Ellipsis, script: LatinScript);

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.Equal(2, cut.Fragments.Count);
        var (kept, mark) = (cut.Fragments[0], cut.Fragments[1]);
        Assert.Equal((0, 12, 0, 0), (kept.TextStart, kept.TextLength, (int)kept.Level, kept.XFixed));
        Assert.Equal((12, 0, 0), (mark.TextStart, mark.TextLength, (int)mark.Level));
        Assert.Equal(kept.AdvanceFixed, mark.XFixed);
        Assert.Equal("Hello wonder", Utf8(kept));
        Assert.Equal(Ellipsis, Utf8(mark));
        Assert.Equal([(ushort)RawShaping.Nominal(latin, 0x2026)], mark.Run.GlyphIds);
        Assert.Equal(RawAdvance(latin, Ellipsis), mark.AdvanceFixed);
        Assert.Equal(RawAdvance(latin, "Hello wonder" + Ellipsis, script: LatinScript), kept.AdvanceFixed + mark.AdvanceFixed);
        Assert.Equal(new uint[] { 0 }, mark.Run.Clusters);
    }

    [Fact]
    public void In_a_right_to_left_line_the_mark_is_the_leftmost_fragment_and_is_the_end_of_the_text()
    {
        var text = TestText.ArabicNoLigature + " " + TestText.ArabicNoLigature;
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var whole = Single(fonts, text);
        var width = 80 * 64;

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.True(cut.TextLength > 0 && cut.TextLength < text.Length);
        var mark = cut.Fragments[0]; // the leftmost
        Assert.Equal(0, mark.TextLength);
        Assert.Equal(cut.TextStart + cut.TextLength, mark.TextStart);
        Assert.Equal(1, mark.Level);
        Assert.Equal(Ellipsis, Utf8(mark));
        Assert.Equal(cut.Fragments.Min(fragment => fragment.XFixed), mark.XFixed);
        Assert.All(cut.Fragments.Skip(1), fragment => Assert.Equal(1, fragment.Level));
        Assert.Equal(1, cut.Fragments.Count(fragment => fragment.TextLength == 0));

        // The start of the text is at the right: the first character of the line is in the rightmost fragment.
        Assert.Equal(cut.TextStart, cut.Fragments[^1].TextStart);
        Assert.Equal(RawShaping.Nominal(latin, 0x2026), (uint)mark.Run.GlyphIds[0]);
    }

    [Fact]
    public void After_text_that_runs_the_other_way_the_mark_follows_it_in_the_direction_of_the_paragraph()
    {
        // A left-to-right paragraph that ends in Arabic: the mark is a neutral between the Arabic letters and the end of the paragraph,
        // so it goes the way of the paragraph and is at the right of the Arabic, which is itself a fragment of level 1.
        const string text = "Paperback كتاب النثر للقراءة";
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, text);
        Assert.Equal(0, whole.Paragraph.Bidi.ParagraphLevel);
        var width = whole.Line.WidthFixed - (25 * 64);

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.True(cut.TextLength > "Paperback ".Length && cut.TextLength < text.Length);
        var order = cut.Fragments.Select(fragment => (int)fragment.Level).ToArray();
        Assert.Equal([0, 1, 0], order);
        Assert.Equal(0, cut.Fragments[^1].TextLength);
        Assert.Equal(Ellipsis, Utf8(cut.Fragments[^1]));
        Assert.True(cut.WidthFixed <= width);
    }

    [Fact]
    public void A_right_to_left_paragraph_that_ends_in_latin_keeps_the_mark_at_the_left()
    {
        const string text = "كتاب النثر Reading Room";
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, text);
        Assert.Equal(1, whole.Paragraph.Bidi.ParagraphLevel);
        var width = whole.Line.WidthFixed - (30 * 64);

        var cut = Cut(fonts, whole, width);

        AssertCut(whole, cut, Ellipsis);
        Assert.True(cut.TextLength < text.Length);
        Assert.Equal(0, cut.Fragments[0].TextLength);
        Assert.Equal(1, cut.Fragments[0].Level);
        Assert.Equal(Ellipsis, Utf8(cut.Fragments[0]));
        Assert.True(cut.WidthFixed <= width);
    }

    [Fact]
    public void A_line_that_is_not_the_first_of_its_paragraph_is_cut_in_its_own_text()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "alpha beta gamma delta epsilon zeta";
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var lines = LineBuilder.Build(paragraph, text, style, RawAdvance(latin, "alpha beta ", script: LatinScript) + 1, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        Assert.True(lines.Count >= 3);
        var line = lines[1];
        Assert.True(line.TextStart > 0);
        var lineText = text.Substring(line.TextStart, line.TextLength).TrimEnd();
        var kept = lineText.Length - 2;
        var width = RawAdvance(latin, lineText[..kept] + Ellipsis, script: LatinScript);

        var cut = new Ellipsizer(style, fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Cut(paragraph, text, line, width, TextAlign.Start, true);

        Assert.Equal(line.TextStart, cut.TextStart);
        Assert.Equal(kept, cut.TextLength);
        Assert.Equal(width, cut.WidthFixed);
        Assert.Equal(lineText[..kept], text.Substring(cut.TextStart, cut.TextLength));
        Assert.Equal(line.TextStart + kept, cut.Fragments.Single(fragment => fragment.TextLength == 0).TextStart);
        Assert.Equal(lineText[..kept], string.Concat(cut.Fragments.Where(fragment => fragment.TextLength > 0).Select(Utf8)));
    }

    [Fact]
    public void A_paragraph_that_does_not_start_the_text_is_cut_at_the_right_place()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string before = "first paragraph\n";
        const string own = "second paragraph is cut here";
        var text = before + own + "\nthird";
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape(text, before.Length, own.Length + 1, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var line = Assert.Single(LineBuilder.Build(paragraph, text, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        var width = RawAdvance(latin, "second para" + Ellipsis, script: LatinScript);

        var cut = new Ellipsizer(style, fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Cut(paragraph, text, line, width, TextAlign.Start, true);

        // The indices count from the start of the paragraph; the text that is kept is the text of the paragraph.
        Assert.Equal((0, 11), (cut.TextStart, cut.TextLength));
        Assert.Equal("second para", Utf8(cut.Fragments[0]));
        Assert.Equal((11, 0), (cut.Fragments[^1].TextStart, cut.Fragments[^1].TextLength));
        Assert.Equal(width, cut.WidthFixed);
    }

    [Fact]
    public void The_cut_does_not_change_its_arguments()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "Hello wonderful world");
        var fragments = whole.Line.Fragments.ToArray();
        var snapshot = (whole.Line.TextStart, whole.Line.TextLength, whole.Line.WidthFixed, whole.Line.TrailingWhitespaceFixed, whole.Line.EndsWithMandatoryBreak);

        var cut = Cut(fonts, whole, 50 * 64);

        Assert.NotSame(whole.Line, cut);
        Assert.Equal(snapshot, (whole.Line.TextStart, whole.Line.TextLength, whole.Line.WidthFixed, whole.Line.TrailingWhitespaceFixed, whole.Line.EndsWithMandatoryBreak));
        Assert.Equal(fragments, whole.Line.Fragments);
    }

    // ---- alignment --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Hello wonderful world", false)]
    [InlineData("كتاب النثر للقراءة كتاب النثر", true)]
    public void The_line_that_is_cut_is_aligned_in_the_width(string text, bool rightToLeft)
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, text);
        Assert.Equal(rightToLeft, (whole.Paragraph.Bidi.ParagraphLevel & 1) == 1);
        const int width = 70 * 64;

        foreach (var align in Alignments)
        {
            var cut = Cut(fonts, whole, width, align);

            AssertCut(whole, cut, Ellipsis);
            Assert.True(cut.WidthFixed <= width);
            var edge = align switch
            {
                TextAlign.Start => rightToLeft ? TextAlign.Right : TextAlign.Left,
                TextAlign.End => rightToLeft ? TextAlign.Left : TextAlign.Right,
                _ => align,
            };
            var free = width - cut.WidthFixed;
            var inkLeft = edge switch
            {
                TextAlign.Right => free,
                TextAlign.Center => free >> 1,
                _ => 0,
            };
            Assert.Equal(inkLeft, cut.Fragments.Min(fragment => fragment.XFixed));
            Assert.Equal(inkLeft + (long)cut.WidthFixed, cut.Fragments.Max(fragment => fragment.XFixed + (long)fragment.AdvanceFixed));
        }
    }

    [Fact]
    public void Without_a_width_the_cut_line_is_not_moved()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "Hello world\n");

        foreach (var align in Alignments)
        {
            var cut = Cut(fonts, whole, int.MaxValue, align);

            Assert.Equal(0, cut.Fragments[0].XFixed);
        }
    }

    [Fact]
    public void A_cut_without_a_mark_is_aligned_with_its_spaces_that_hang_outside_the_letters()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "alpha   beta gamma";
        var whole = Single(fonts, text);
        var ink = RawInk(latin, "alpha   ", LatinScript);
        const int width = 400 * 64;

        // "alpha   " is the longest text that fits in the width of its letters: the spaces hang.
        var cut = Cut(fonts, whole, ink, TextAlign.Right, withMark: false);
        Assert.Equal(8, cut.TextLength);
        Assert.Equal(ink, cut.WidthFixed);
        Assert.True(cut.TrailingWhitespaceFixed > 0);
        Assert.Equal(0, cut.Fragments.Min(fragment => fragment.XFixed)); // no space is left: the line is at the left edge as the width is its own

        var wide = Cut(fonts, whole, width, TextAlign.Right, withMark: false);
        Assert.Equal(text.Length, wide.TextLength);
        Assert.Equal(width, wide.Fragments.Sum(fragment => (long)fragment.AdvanceFixed) + wide.Fragments[0].XFixed - wide.TrailingWhitespaceFixed);
    }

    // ---- fonts, warnings --------------------------------------------------------------------------------------------

    [Fact]
    public void A_character_that_no_font_has_is_reported_again_in_the_same_words_and_the_placeholder_is_kept()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "Hello \U0001F600 world";
        var warnings = new List<HattatWarning>();
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, warnings);
        var line = Assert.Single(LineBuilder.Build(paragraph, text, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, warnings));
        var reported = warnings.ToList();
        Assert.Single(reported);

        var cut = new Ellipsizer(style, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, warnings).Cut(paragraph, text, line, int.MaxValue, TextAlign.Start, true);

        // Everything that the cut reports was reported by the paragraph, in the same words: the application removes what is the same.
        Assert.All(warnings, warning => Assert.Contains(warning, reported));
        Assert.Equal(reported, warnings.Distinct().ToList());
        Assert.Equal(text.Length, cut.TextLength);
        Assert.Contains((ushort)0, cut.Fragments.SelectMany(fragment => fragment.Run.GlyphIds));
    }

    [Fact]
    public void A_missing_mark_is_reported_or_throws_as_any_missing_character_is()
    {
        // A font that has neither the ellipsis nor the full stop: a subset of Noto Sans with a few letters.
        using var source = TestFonts.Latin();
        var subset = FontSubsetter.Subset(source, TestFonts.GlyphIds(source, "Helo wrd"));
        using var fonts = new FontCollection();
        fonts.Add(subset);
        var family = Assert.Single(fonts.Families);
        const string text = "Hello world";
        var whole = Single(fonts, text, family: family);

        var warnings = new List<HattatWarning>();
        var cut = Cut(fonts, whole, 20 * 64, family: family, missing: MissingGlyphBehavior.WarnAndUsePlaceholder, warnings: warnings);

        Assert.Equal(ThreeDots, new Ellipsizer(StyleOf(family), fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Mark);
        AssertCut(whole, cut, ThreeDots);
        var warning = Assert.Single(warnings.Distinct());
        Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind);
        Assert.Contains("U+002E", warning.Message, StringComparison.Ordinal);

        var thrown = Assert.Throws<HattatFontException>(() => Cut(fonts, whole, 20 * 64, family: family, missing: MissingGlyphBehavior.ThrowException));
        Assert.Contains("U+002E", thrown.Message, StringComparison.Ordinal);

        var silent = new List<HattatWarning>();
        Cut(fonts, whole, 20 * 64, family: family, missing: MissingGlyphBehavior.UsePlaceholderSilently, warnings: silent);
        Assert.Empty(silent);
    }

    // ---- the fragment of the mark -----------------------------------------------------------------------------------

    // A run made by hand: the glyphs are in visual order, the advances are given in 1/64 of a point, the clusters are byte positions in
    // the text (a mark that is 3 bytes: the ellipsis).
    private static GlyphRun HandMade(FontFace face, bool rightToLeft, uint[] clusters, string text, int[] advances)
    {
        var pen = new float[advances.Length];
        var running = 0f;
        for (var i = 0; i < advances.Length; i++)
        {
            pen[i] = running;
            running += advances[i] / 64f;
        }

        return new GlyphRun(
            face,
            (float)Size,
            rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight,
            Enumerable.Range(10, advances.Length).Select(id => (ushort)id).ToArray(),
            pen.ToArray(),
            new float[advances.Length],
            clusters,
            Encoding.UTF8.GetBytes(text),
            running,
            advances,
            new bool[advances.Length],
            pen);
    }

    private static LineFragment Fragment(GlyphRun run, int x, int start, int length, sbyte level) =>
        new(run, x, run.AdvancesFixed.Sum(), start, length, level);

    [Fact]
    public void A_fragment_that_holds_the_text_and_the_mark_is_cut_into_two_in_a_left_to_right_run()
    {
        using var face = TestFonts.Latin();
        var run = HandMade(face, false, [0, 1, 2], "ab" + Ellipsis, [100, 200, 300]);
        var fragment = Fragment(run, 40, 7, 3, 0); // the text of the fragment is 7..10 of the text and the mark starts at 9 of it

        var parts = Ellipsizer.Separate(fragment, 9, 3);

        Assert.Equal(2, parts.Length);
        Assert.Equal((40, 300, 7, 2, 0), (parts[0].XFixed, parts[0].AdvanceFixed, parts[0].TextStart, parts[0].TextLength, (int)parts[0].Level));
        Assert.Equal((340, 300, 9, 0, 0), (parts[1].XFixed, parts[1].AdvanceFixed, parts[1].TextStart, parts[1].TextLength, (int)parts[1].Level));
        Assert.Equal("ab", Encoding.UTF8.GetString(parts[0].Run.Utf8Text));
        Assert.Equal(Ellipsis, Encoding.UTF8.GetString(parts[1].Run.Utf8Text));
        Assert.Equal<ushort>([10, 11], parts[0].Run.GlyphIds);
        Assert.Equal<ushort>([12], parts[1].Run.GlyphIds);
        Assert.Equal<uint>([0], parts[1].Run.Clusters);
        Assert.Equal(0f, parts[1].Run.X[0]);
        Assert.Equal(300 / 64f, parts[1].Run.Advance);
    }

    [Fact]
    public void A_fragment_that_holds_the_text_and_the_mark_is_cut_into_two_in_a_right_to_left_run()
    {
        using var face = TestFonts.Latin();

        // Right to left: the glyphs are in visual order, the first is the last of the text, which is the mark.
        var run = HandMade(face, true, [2, 1, 0], "ab" + Ellipsis, [300, 200, 100]);
        var fragment = Fragment(run, 40, 7, 3, 1);

        var parts = Ellipsizer.Separate(fragment, 9, 3);

        Assert.Equal(2, parts.Length);
        Assert.Equal((40, 300, 9, 0, 1), (parts[0].XFixed, parts[0].AdvanceFixed, parts[0].TextStart, parts[0].TextLength, (int)parts[0].Level));
        Assert.Equal((340, 300, 7, 2, 1), (parts[1].XFixed, parts[1].AdvanceFixed, parts[1].TextStart, parts[1].TextLength, (int)parts[1].Level));
        Assert.Equal(Ellipsis, Encoding.UTF8.GetString(parts[0].Run.Utf8Text));
        Assert.Equal("ab", Encoding.UTF8.GetString(parts[1].Run.Utf8Text));
        Assert.Equal<ushort>([10], parts[0].Run.GlyphIds);
        Assert.Equal<ushort>([11, 12], parts[1].Run.GlyphIds);
    }

    [Fact]
    public void A_fragment_that_is_only_the_mark_or_has_no_mark_is_not_cut()
    {
        using var face = TestFonts.Latin();

        var onlyMark = Fragment(HandMade(face, false, [0], Ellipsis, [300]), 5, 9, 1, 0);
        var parts = Ellipsizer.Separate(onlyMark, 9, 3);
        var part = Assert.Single(parts);
        Assert.Same(onlyMark.Run, part.Run);
        Assert.Equal((5, 300, 9, 0), (part.XFixed, part.AdvanceFixed, part.TextStart, part.TextLength));

        var noMark = Fragment(HandMade(face, false, [0, 1], "ab", [100, 200]), 5, 7, 2, 0);
        var same = Assert.Single(Ellipsizer.Separate(noMark, 9, 3));
        Assert.Same(noMark, same);
    }

    [Fact]
    public void A_mark_that_the_font_joins_with_the_letter_before_it_stays_in_the_fragment_and_the_text_of_the_fragment_is_the_kept_part()
    {
        using var face = TestFonts.Latin();

        // One glyph for the last letter and the mark: no glyph starts the mark, so the fragment cannot be cut between them.
        var run = HandMade(face, false, [0, 1], "ab" + Ellipsis, [100, 500]);
        var fragment = Fragment(run, 40, 7, 3, 0);

        var part = Assert.Single(Ellipsizer.Separate(fragment, 9, 3));

        Assert.Same(run, part.Run);
        Assert.Equal((40, 600, 7, 2), (part.XFixed, part.AdvanceFixed, part.TextStart, part.TextLength));

        // The same in a run that goes from right to left.
        var backwards = HandMade(face, true, [1, 0], "ab" + Ellipsis, [500, 100]);
        var other = Assert.Single(Ellipsizer.Separate(Fragment(backwards, 40, 7, 3, 1), 9, 3));
        Assert.Same(backwards, other.Run);
        Assert.Equal((7, 2), (other.TextStart, other.TextLength));

        // A run of one glyph, for the letter and the mark.
        var single = HandMade(face, false, [0], "a" + Ellipsis, [500]);
        var one = Assert.Single(Ellipsizer.Separate(Fragment(single, 40, 7, 2, 0), 8, 3));
        Assert.Same(single, one.Run);
        Assert.Equal((40, 500, 7, 1), (one.XFixed, one.AdvanceFixed, one.TextStart, one.TextLength));
    }

    [Fact]
    public void Three_full_stops_are_cut_off_as_a_whole()
    {
        using var face = TestFonts.Latin();
        var run = HandMade(face, false, [0, 1, 2, 3, 4], "ab...", [100, 200, 70, 70, 70]);
        var fragment = Fragment(run, 0, 0, 5, 0);

        var parts = Ellipsizer.Separate(fragment, 2, 3);

        Assert.Equal(2, parts.Length);
        Assert.Equal((0, 2), (parts[0].TextStart, parts[0].TextLength));
        Assert.Equal((2, 0), (parts[1].TextStart, parts[1].TextLength));
        Assert.Equal("...", Encoding.UTF8.GetString(parts[1].Run.Utf8Text));
        Assert.Equal(3, parts[1].Run.GlyphIds.Length);
        Assert.Equal(300, parts[0].AdvanceFixed);
        Assert.Equal(210, parts[1].AdvanceFixed);
    }

    // ---- invalid arguments ------------------------------------------------------------------------------------------

    [Fact]
    public void Invalid_arguments()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "Hello");
        var style = StyleOf();
        var matcher = fonts.Matcher;
        var ellipsizer = new Ellipsizer(style, matcher, MissingGlyphBehavior.ThrowException, []);

        Assert.Throws<ArgumentNullException>(() => new Ellipsizer(null!, matcher, MissingGlyphBehavior.ThrowException, []));
        Assert.Throws<ArgumentNullException>(() => new Ellipsizer(style, null!, MissingGlyphBehavior.ThrowException, []));
        Assert.Throws<ArgumentNullException>(() => new Ellipsizer(style, matcher, MissingGlyphBehavior.ThrowException, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Ellipsizer(style, matcher, (MissingGlyphBehavior)9, []));

        Assert.Throws<ArgumentNullException>(() => ellipsizer.Cut(null!, "Hello", whole.Line, 100, TextAlign.Start, true));
        Assert.Throws<ArgumentNullException>(() => ellipsizer.Cut(whole.Paragraph, null!, whole.Line, 100, TextAlign.Start, true));
        Assert.Throws<ArgumentNullException>(() => ellipsizer.Cut(whole.Paragraph, "Hello", null!, 100, TextAlign.Start, true));
        Assert.Equal("align", Assert.Throws<ArgumentOutOfRangeException>(() => ellipsizer.Cut(whole.Paragraph, "Hello", whole.Line, 100, (TextAlign)77, true)).ParamName);

        // The text is not the text of the paragraph, or the line is not a line of it.
        Assert.Throws<ArgumentException>(() => ellipsizer.Cut(whole.Paragraph, "Hel", whole.Line, 100, TextAlign.Start, true));
        var outside = whole.Line with { TextLength = whole.Line.TextLength + 1 };
        Assert.Throws<ArgumentException>(() => ellipsizer.Cut(whole.Paragraph, "Hello", outside, 100, TextAlign.Start, true));
        var before = whole.Line with { TextStart = -1 };
        Assert.Throws<ArgumentException>(() => ellipsizer.Cut(whole.Paragraph, "Hello", before, 100, TextAlign.Start, true));
        Assert.Throws<ArgumentNullException>(() => Ellipsizer.Separate(null!, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ellipsizer.Separate(whole.Line.Fragments[0], 0, -1));
    }

    // ---- how many times the line is made again ----------------------------------------------------------------------

    [Fact]
    public void The_line_is_made_again_only_a_few_times_whatever_its_length()
    {
        // A line of 19,000 characters, cut at widths from one point to the whole line. What is counted is not time: it is the number
        // of times that the text that is kept is shaped with the mark. It is the estimate, the steps back to the first that fits, and the
        // next that does not.
        using var fonts = TestCollections.LatinArabic();
        var text = string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", 400));
        var whole = Single(fonts, text);
        var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        int[] widths = [64, 1000, 5 * 64, 100 * 64, 200 * 64, 1000 * 64, whole.Line.WidthFixed / 2, whole.Line.WidthFixed - 1000, whole.Line.WidthFixed - 1, whole.Line.WidthFixed, int.MaxValue];

        var most = 0;
        foreach (var width in widths)
        {
            foreach (var withMark in new[] { true, false })
            {
                var cut = ellipsizer.Cut(whole.Paragraph, text, whole.Line, width, TextAlign.Start, withMark);

                Assert.True(cut.WidthFixed <= width || cut.TextLength <= 1, $"At {width}.");
                most = Math.Max(most, ellipsizer.Attempts);
            }
        }

        Assert.InRange(most, 2, 6);
    }

    [Fact]
    public void A_line_that_is_far_wider_when_it_is_shaped_again_than_its_clusters_said_is_cut_by_halves()
    {
        // The paragraph is made of narrow letters and the text that is shaped is of wide ones, as if a font made the text that is kept
        // much wider than the advances in the line said: the estimate is far too high. After MaxProbes single steps back the steps are
        // as long as half of what is kept, so that the number of attempts does not grow with the number of clusters that are dropped.
        using var fonts = TestCollections.LatinArabic();
        var narrow = new string('i', 3000);
        var wide = new string('W', 3000);
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape(narrow, 0, narrow.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var line = Assert.Single(LineBuilder.Build(paragraph, narrow, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        var ellipsizer = new Ellipsizer(style, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        const int width = 150 * 64;

        var cut = ellipsizer.Cut(paragraph, wide, line, width, TextAlign.Start, true);

        // About 45 clusters of 'i' fit the width (3.3 pt each) and about 12 of 'W' (11.7 pt each): going back one at a time would make the line 35 times.
        Assert.True(cut.WidthFixed <= width);
        Assert.InRange(cut.TextLength, 6, 14);
        Assert.InRange(ellipsizer.Attempts, 10, (2 * Ellipsizer.MaxProbes) + 4);
        Assert.Equal(new string('W', cut.TextLength), string.Concat(cut.Fragments.Where(fragment => fragment.TextLength > 0).Select(Utf8)));
    }

    [Fact]
    public void A_line_that_fits_is_made_again_only_once()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "Book Corner";
        var whole = Single(fonts, text);
        var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);

        // No width, and the width that the text and the mark take exactly: the estimate is the whole line, and nothing is left to try.
        foreach (var width in new[] { int.MaxValue, RawAdvance(latin, text + Ellipsis, script: LatinScript) })
        {
            var cut = ellipsizer.Cut(whole.Paragraph, text, whole.Line, width, TextAlign.Start, true);

            Assert.Equal(text.Length, cut.TextLength);
            Assert.Equal(1, ellipsizer.Attempts);
        }
    }

    [Fact]
    public void A_line_that_is_narrower_when_it_is_shaped_again_than_its_clusters_said_gets_more_than_the_estimate_up_to_MaxProbes()
    {
        // The paragraph is made of wide letters and the text that is shaped is of narrow ones, so that the estimate is low: after the
        // first line that fits, the search goes on to the next cuts while they fit, but only MaxProbes of them.
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var wide = new string('W', 40);
        var paragraph = ShapedParagraph.Shape(wide, 0, wide.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var line = Assert.Single(LineBuilder.Build(paragraph, wide, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        var ellipsizer = new Ellipsizer(style, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        const int width = 150 * 64;
        var advances = paragraph.Items.Single().ClusterAdvancesFixed;
        var estimate = 0;
        for (var sum = 0; estimate < advances.Length && sum + advances[estimate] <= width; estimate++)
        {
            sum += advances[estimate];
        }

        Assert.InRange(estimate, 8, 20);

        // The narrow text of 40 letters fits whole (40 'i' are 132 pt and the mark is 9.5): the cut goes on from the estimate by MaxProbes.
        var narrow = new string('i', 40);
        var far = ellipsizer.Cut(paragraph, narrow, line, width, TextAlign.Start, true);
        Assert.Equal(estimate + Ellipsizer.MaxProbes, far.TextLength);
        Assert.Equal(1 + Ellipsizer.MaxProbes, ellipsizer.Attempts);

        // The same with fewer letters than the estimate and MaxProbes: all of them are kept, and it is the end of the line that stops it.
        var fewLetters = new string('W', estimate + 3);
        var shortParagraph = ShapedParagraph.Shape(fewLetters, 0, fewLetters.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var shortLine = Assert.Single(LineBuilder.Build(shortParagraph, fewLetters, style, int.MaxValue, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        var all = ellipsizer.Cut(shortParagraph, new string('i', fewLetters.Length), shortLine, width, TextAlign.Start, true);
        Assert.Equal(fewLetters.Length, all.TextLength);
    }

    [Fact]
    public void A_cut_without_a_mark_of_a_line_that_has_no_cluster_is_the_line()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, string.Empty);
        var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);

        var same = ellipsizer.Cut(whole.Paragraph, whole.Text, whole.Line, 100, TextAlign.Start, false);

        Assert.Same(whole.Line, same);
        Assert.Equal(0, ellipsizer.Attempts);
    }

    [Fact]
    public void A_line_that_does_not_start_and_end_where_clusters_do_is_refused()
    {
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "waffle fi ffi fl office");
        var places = ClusterPlaces(whole);
        var inside = Enumerable.Range(1, whole.Text.Length - 1).First(index => !places.Contains(index)); // between the letters of a ligature
        var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);

        var starts = whole.Line with { TextStart = inside, TextLength = whole.Text.Length - inside };
        var ends = whole.Line with { TextLength = inside };

        Assert.Equal("line", Assert.Throws<ArgumentException>(() => ellipsizer.Cut(whole.Paragraph, whole.Text, starts, 100, TextAlign.Start, true)).ParamName);
        Assert.Equal("line", Assert.Throws<ArgumentException>(() => ellipsizer.Cut(whole.Paragraph, whole.Text, ends, 100, TextAlign.Start, true)).ParamName);
    }

    [Fact]
    public void A_text_that_is_more_than_one_line_is_an_error_and_not_a_wrong_layout()
    {
        // The text that is given is not the text of the paragraph (the contract is that it is): it has a line end where the paragraph
        // has a hyphen, so that the text that is kept with the mark ends a line in the middle. It is refused, and no layout is made of it.
        using var fonts = TestCollections.LatinArabic();
        var whole = Single(fonts, "abc-defgh");
        var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);

        var failure = Assert.Throws<InvalidOperationException>(() => ellipsizer.Cut(whole.Paragraph, "abc\ndefgh", whole.Line, int.MaxValue, TextAlign.Start, true));

        Assert.Contains("more than one line", failure.Message, StringComparison.Ordinal);
    }

    // ---- time -------------------------------------------------------------------------------------------------------

    // A line that is a hundred thousand characters long is cut to the width of a few words. The work is on the clusters of the line, once
    // each, and on the text that is kept, which is short: not on the text of the line for each cluster that is dropped.
    [Fact]
    public void A_long_line_is_cut_in_time_in_step_with_its_length()
    {
        using var fonts = TestCollections.LatinArabic();

        Whole Make(int size)
        {
            var text = string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", (size / 47) + 1))[..size];
            return Single(fonts, text);
        }

        int Work(Whole whole)
        {
            var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
            return ellipsizer.Cut(whole.Paragraph, whole.Text, whole.Line, 200 * 64, TextAlign.Start, true).TextLength;
        }

        var result = LinearTime.AssertLinear("a line cut to 200 pt", 100_000, Make, Work);

        Assert.Equal(result.Small, result.Large);
        Assert.InRange(result.Small, 20, 80);
    }

    // The same when the width allows most of the line: the text that is shaped again with the mark is long, and is shaped a few times.
    [Fact]
    public void A_long_line_that_is_cut_near_its_end_takes_time_in_step_with_its_length()
    {
        using var fonts = TestCollections.LatinArabic();

        Whole Make(int size)
        {
            var text = string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", (size / 47) + 1))[..size];
            return Single(fonts, text);
        }

        int Work(Whole whole)
        {
            var ellipsizer = new Ellipsizer(StyleOf(), fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
            return ellipsizer.Cut(whole.Paragraph, whole.Text, whole.Line, whole.Line.WidthFixed - (20 * 64), TextAlign.Start, true).TextLength;
        }

        var result = LinearTime.AssertLinear("a line cut near its end", 600_000, Make, Work);

        Assert.True(result.Large > 9 * result.Small);
        Assert.True(result.Large < 600_000);
    }
}
