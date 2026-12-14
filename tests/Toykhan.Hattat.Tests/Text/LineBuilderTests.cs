using System.Globalization;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Lines as LineBuilder.Build makes them from a shaped paragraph: where they break, how they are reordered and aligned, and what
/// happens at the places where the text has to be shaped again. What the lines must be is worked out here from HarfBuzz itself
/// (RawShaping, which calls HarfBuzzSharp and nothing of the library) and from the rules of the task, never from the code under
/// test; every layout that a test makes is checked by AssertStructure for what holds for any line.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class LineBuilderTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const double Size = 12;
    private const int Unlimited = int.MaxValue;

    // hb_script_t values (ISO 15924), as the shaper gets them for an item.
    private const uint LatinScript = 0x4C61746E; // Latn
    private const uint ArabicScript = 0x41726162; // Arab
    private const uint HanScript = 0x48616E69; // Hani

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private sealed record Laid(string Text, ShapedParagraph Paragraph, List<LayoutLine> Lines);

    private static TextStyle StyleOf(string family = Latin) => new() { FontFamily = family, Size = Size };

    // The paragraph of the text from start for length code units (all of it by default), and its lines.
    private static Laid Lay(
        FontCollection fonts,
        string text,
        int max = Unlimited,
        TextAlign align = TextAlign.Start,
        TextDirection direction = TextDirection.Auto,
        string family = Latin,
        MissingGlyphBehavior missing = MissingGlyphBehavior.ThrowException,
        int start = 0,
        int? length = null,
        bool mandatoryInside = false,
        int? attempts = null)
    {
        var style = StyleOf(family);
        var warnings = new List<HattatWarning>();
        var paragraph = ShapedParagraph.Shape(text, start, length ?? text.Length - start, style, direction, fonts.Matcher, missing, warnings);
        var lines = HangGuard.Run(
            "LineBuilder.Build",
            () => attempts is { } given
                ? LineBuilder.Build(paragraph, text, style, max, align, fonts.Matcher, missing, warnings, given)
                : LineBuilder.Build(paragraph, text, style, max, align, fonts.Matcher, missing, warnings));
        AssertStructure(text, paragraph, lines, max, mandatoryInside);
        return new Laid(text, paragraph, lines);
    }

    private static string[] Texts(Laid laid) =>
        laid.Lines.Select(line => laid.Text.Substring(laid.Paragraph.Start + line.TextStart, line.TextLength)).ToArray();

    // The advance in 1/64 of a point of the characters from..to of a text that is of one font and one direction, as HarfBuzz shapes
    // the whole text: the glyphs of the clusters that start inside the range, each advance rounded to the nearest 1/64 point.
    private static int Advance(FontFace face, string text, int from, int to, bool rightToLeft = false, uint? script = null)
    {
        var fromByte = Encoding.UTF8.GetByteCount(text.AsSpan(0, from));
        var toByte = Encoding.UTF8.GetByteCount(text.AsSpan(0, to));
        return RawShaping.Shape(face, text, rightToLeft, script: script)
            .Where(glyph => glyph.Cluster >= fromByte && glyph.Cluster < toByte)
            .Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm));
    }

    private static bool IsInk(char character) =>
        !char.IsWhiteSpace(character) && !char.IsControl(character) && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format;

    // The number of clusters of the shaped paragraph that start in the line, take room, and have a character that is drawn.
    private static int InkClusters(string text, ShapedParagraph paragraph, LayoutLine line)
    {
        var count = 0;
        var end = line.TextStart + line.TextLength;
        foreach (var item in paragraph.Items)
        {
            for (var cluster = 0; cluster < item.ClusterStarts.Length; cluster++)
            {
                var start = item.ClusterStarts[cluster];
                if (start < line.TextStart || start >= end)
                {
                    continue;
                }

                var next = cluster + 1 < item.ClusterStarts.Length ? item.ClusterStarts[cluster + 1] : item.Item.Start + item.Item.Length;
                if (item.ClusterAdvancesFixed[cluster] > 0 && text.Substring(paragraph.Start + start, next - start).Any(IsInk))
                {
                    count++;
                }
            }
        }

        return count;
    }

    // The code point that the code unit is a part of (a surrogate pair is one code point; an unpaired surrogate is its own).
    private static int CodePointOf(string text, int index)
    {
        if (char.IsLowSurrogate(text[index]) && index > 0 && char.IsHighSurrogate(text[index - 1]))
        {
            return char.ConvertToUtf32(text[index - 1], text[index]);
        }

        if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            return char.ConvertToUtf32(text[index], text[index + 1]);
        }

        return text[index];
    }

    // What hangs at the end of a line, worked out from the characters and the glyphs of the line and from the rules, not from the
    // clusters of the items that the code works with. Counting back from the end of the line, a character hangs if it is of a class that
    // hangs (white space, the line and paragraph separators, the zero width characters, the embeddings, overrides and isolates) or is not
    // drawn and takes no room (the directional marks among them); the run of them ends at the first character that is neither. The part of
    // the run that counts is from its first space (a character that hangs and is drawn) to the end of the line; the marks that stand
    // between the letters and the first space stay with the letters. Gives where that part starts, counted from the start of the paragraph
    // (the end of the line if there is none), and the sum of the advances of the glyphs from there, which is the trailing whitespace.
    private static (int From, long Advance) HangingRun(string text, ShapedParagraph paragraph, LayoutLine line)
    {
        var classes = paragraph.Bidi.OriginalClasses;
        var paragraphText = text.Substring(paragraph.Start, paragraph.Length);
        var end = line.TextStart + line.TextLength;
        var from = end;
        for (var unit = end - 1; unit >= line.TextStart; unit--)
        {
            var invisible = TextCharacters.IsInvisible(CodePointOf(paragraphText, unit));
            var hangs = classes[unit] is BidiClass.WS or BidiClass.B or BidiClass.BN or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO
                or BidiClass.RLO or BidiClass.PDF or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI;
            if (!hangs && !invisible)
            {
                break;
            }

            if (!invisible)
            {
                from = unit;
            }
        }

        long advance = 0;
        foreach (var fragment in line.Fragments)
        {
            var run = fragment.Run;
            for (var glyph = 0; glyph < run.GlyphIds.Length; glyph++)
            {
                var unit = fragment.TextStart + Encoding.UTF8.GetString(run.Utf8Text, 0, (int)run.Clusters[glyph]).Length;
                if (unit >= from)
                {
                    advance += run.AdvancesFixed[glyph];
                }
            }
        }

        return (from, advance);
    }

    // The text that the shaper was given for a stretch of the text: the tab is a space, a control character is the zero width
    // space and an unpaired surrogate is the replacement character (the rules of ShapedParagraph).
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

    // What holds for the lines of any paragraph. The lines follow each other and cover the paragraph. Each fragment is a part of one
    // line, with a run whose text is that of the characters of the fragment; the fragments cover the line with no gap and no overlap,
    // follow each other from left to right without a gap, and are in the visual order that rules L1 and L2 give for the characters
    // of the line (worked out here for each character, where the code works with whole fragments). The advance of the line is that
    // of the fragments, ink and trailing spaces together. A line is at most as wide as the width, except one that has a single
    // cluster that is drawn (it has to have at least one).
    private static void AssertStructure(string text, ShapedParagraph paragraph, List<LayoutLine> lines, int max, bool mandatoryInside)
    {
        Assert.NotEmpty(lines);
        var position = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            Assert.Equal(position, line.TextStart);
            position += line.TextLength;
            if (paragraph.Length > 0)
            {
                Assert.True(line.TextLength > 0, $"Line {i} is empty.");
            }

            if (!mandatoryInside)
            {
                Assert.Equal(i == lines.Count - 1, line.EndsWithMandatoryBreak);
            }

            long advance = 0;
            for (var f = 0; f < line.Fragments.Count; f++)
            {
                var fragment = line.Fragments[f];
                if (f > 0)
                {
                    Assert.Equal(line.Fragments[f - 1].XFixed + line.Fragments[f - 1].AdvanceFixed, fragment.XFixed);
                }

                advance += fragment.AdvanceFixed;
                Assert.Equal(fragment.AdvanceFixed, fragment.Run.AdvancesFixed.Sum(value => (long)value));
                Assert.NotEmpty(fragment.Run.GlyphIds);
                Assert.All(fragment.Run.Clusters, cluster => Assert.True(cluster < fragment.Run.Utf8Text.Length));
                Assert.Equal(
                    ShapedText(text.Substring(paragraph.Start + fragment.TextStart, fragment.TextLength)),
                    Encoding.UTF8.GetString(fragment.Run.Utf8Text));
            }

            Assert.Equal(line.WidthFixed + (long)line.TrailingWhitespaceFixed, advance);

            // What hangs is what the rules say, whatever stands among it that is not drawn.
            Assert.Equal(HangingRun(text, paragraph, line).Advance, line.TrailingWhitespaceFixed);

            // The fragments cover the line.
            var at = line.TextStart;
            foreach (var fragment in line.Fragments.OrderBy(fragment => fragment.TextStart))
            {
                Assert.Equal(at, fragment.TextStart);
                Assert.True(fragment.TextLength > 0);
                at += fragment.TextLength;
            }

            if (paragraph.Length > 0)
            {
                Assert.Equal(line.TextStart + line.TextLength, at);
                AssertVisualOrder(text, paragraph, line);
            }

            if (max != Unlimited)
            {
                Assert.True(
                    line.WidthFixed <= max || InkClusters(text, paragraph, line) <= 1,
                    $"Line {i} is {line.WidthFixed} wide, the width is {max}, and the line has {InkClusters(text, paragraph, line)} clusters that are drawn.");
            }
        }

        Assert.Equal(paragraph.Length, position);
    }

    private static void AssertVisualOrder(string text, ShapedParagraph paragraph, LayoutLine line)
    {
        var bidi = paragraph.Bidi;
        var length = line.TextLength;
        var levels = bidi.Levels.Slice(line.TextStart, length).ToArray();
        BidiResolver.ResetWhitespaceLevels(bidi.OriginalClasses.Slice(line.TextStart, length), bidi.ParagraphLevel, 0, length, levels);

        // What hangs is at the end of the line in the direction of the paragraph, also where a mark that is not drawn stands in it: such a
        // mark is a letter for rule L1, which would stop at it and leave the spaces before it where they are.
        for (var unit = HangingRun(text, paragraph, line).From; unit < line.TextStart + length; unit++)
        {
            levels[unit - line.TextStart] = (sbyte)bidi.ParagraphLevel;
        }

        var order = new int[length];
        BidiResolver.ReorderVisual(levels, order);

        // The fragment that each character is in, as the characters follow each other from left to right.
        var fragmentOf = new int[length];
        for (var f = 0; f < line.Fragments.Count; f++)
        {
            var fragment = line.Fragments[f];
            for (var unit = fragment.TextStart; unit < fragment.TextStart + fragment.TextLength; unit++)
            {
                fragmentOf[unit - line.TextStart] = f;
            }

            Assert.Equal(levels[fragment.TextStart - line.TextStart], fragment.Level);
        }

        var sequence = new List<int>();
        foreach (var unit in order)
        {
            if (sequence.Count == 0 || sequence[^1] != fragmentOf[unit])
            {
                sequence.Add(fragmentOf[unit]);
            }
        }

        Assert.Equal(Enumerable.Range(0, line.Fragments.Count), sequence);
    }

    // ---- where the lines break --------------------------------------------------------------------------------------

    [Fact]
    public void Text_that_fits_stays_on_one_line()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "Mersin Port";

        var laid = Lay(fonts, text);

        var line = Assert.Single(laid.Lines);
        Assert.Equal((0, 11), (line.TextStart, line.TextLength));
        Assert.Equal(Advance(face, text, 0, 11, script: LatinScript), line.WidthFixed);
        Assert.Equal(laid.Paragraph.Items.Sum(item => (long)item.AdvanceFixed), line.WidthFixed);
        Assert.Equal(0, line.TrailingWhitespaceFixed);
        Assert.True(line.EndsWithMandatoryBreak);
        var fragment = Assert.Single(line.Fragments);
        Assert.Equal((0, 11, 0, 0), (fragment.TextStart, fragment.TextLength, (int)fragment.Level, fragment.XFixed));
        Assert.Same(laid.Paragraph.Items[0].Run, fragment.Run); // all of the item: the run is not cut
    }

    // A line as wide as the width fits (the test is "wider than", not "as wide as"); one unit less does not.
    [Fact]
    public void A_line_as_wide_as_the_width_fits_and_one_unit_less_does_not()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "Mersin Port";
        var width = Advance(face, text, 0, 11, script: LatinScript);

        Assert.Single(Lay(fonts, text, width).Lines);
        OrdinalAssert.Equal(["Mersin ", "Port"], Texts(Lay(fonts, text, width - 1)));
    }

    [Fact]
    public void Wraps_at_the_last_space_that_fits()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "alpha beta gamma delta";

        // The width of the second line, as it is shaped inside the text, and one unit more: "alpha beta gamma" is too wide for a
        // line, "alpha beta " is not, and the space after "beta" is where the line ends.
        var width = Advance(face, text, 11, 22, script: LatinScript) + 1;
        var laid = Lay(fonts, text, width);

        OrdinalAssert.Equal(["alpha beta ", "gamma delta"], Texts(laid));
        Assert.Equal(Advance(face, text, 0, 10, script: LatinScript), laid.Lines[0].WidthFixed);
        Assert.Equal(Advance(face, text, 10, 11, script: LatinScript), laid.Lines[0].TrailingWhitespaceFixed);
        Assert.False(laid.Lines[0].EndsWithMandatoryBreak);
        Assert.True(laid.Lines[1].EndsWithMandatoryBreak);
    }

    // The width of the plan's example ("alpha beta " and one unit) is narrower than the second line of it: that line breaks at its
    // space too, the space hangs at the end of "gamma ", and the width of exactly "gamma delta" less one unit does the same.
    [Fact]
    public void Each_line_breaks_at_the_last_space_that_fits_in_it()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "alpha beta gamma delta";

        var first = Advance(face, text, 0, 11, script: LatinScript) + 1;
        OrdinalAssert.Equal(["alpha beta ", "gamma ", "delta"], Texts(Lay(fonts, text, first)));

        var second = Advance(face, text, 11, 22, script: LatinScript);
        OrdinalAssert.Equal(["alpha beta ", "gamma delta"], Texts(Lay(fonts, text, second)));
        OrdinalAssert.Equal(["alpha beta ", "gamma ", "delta"], Texts(Lay(fonts, text, second - 1)));
    }

    [Fact]
    public void Trailing_spaces_hang_and_do_not_count()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "alpha   beta";
        var width = Advance(face, text, 0, 5, script: LatinScript);

        var laid = Lay(fonts, text, width);

        OrdinalAssert.Equal(["alpha   ", "beta"], Texts(laid));
        Assert.Equal(width, laid.Lines[0].WidthFixed);
        Assert.Equal(Advance(face, text, 5, 8, script: LatinScript), laid.Lines[0].TrailingWhitespaceFixed);
        Assert.True(laid.Lines[0].TrailingWhitespaceFixed > 0);
        Assert.Equal(Advance(face, text, 8, 12, script: LatinScript), laid.Lines[1].WidthFixed);
        Assert.Equal(0, laid.Lines[1].TrailingWhitespaceFixed);
    }

    // A line is never broken because of the spaces at its end, wherever it ends: before a word that does not fit, or at the end of
    // the paragraph.
    [Fact]
    public void A_line_does_not_overflow_for_the_sake_of_its_trailing_spaces()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "abc          ";
        var width = Advance(face, text, 0, 3, script: LatinScript);

        var laid = Lay(fonts, text, width);

        var line = Assert.Single(laid.Lines);
        Assert.Equal(width, line.WidthFixed);
        Assert.Equal(Advance(face, text, 3, 13, script: LatinScript), line.TrailingWhitespaceFixed);
        Assert.True(line.EndsWithMandatoryBreak);
    }

    [Fact]
    public void A_text_of_spaces_only_is_a_line_without_width()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "     ";

        var laid = Lay(fonts, text, 1);

        var line = Assert.Single(laid.Lines);
        Assert.Equal(0, line.WidthFixed);
        Assert.Equal(Advance(face, text, 0, 5, script: LatinScript), line.TrailingWhitespaceFixed);
    }

    [Fact]
    public void Long_token_breaks_at_cluster_boundaries()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var width = Advance(face, TestText.LongToken, 0, 10, script: LatinScript); // ten letters

        var laid = Lay(fonts, TestText.LongToken, width);

        Assert.All(laid.Lines, line => Assert.True(line.WidthFixed <= width));
        Assert.Equal(TestText.LongToken, string.Concat(Texts(laid)));
        Assert.True(laid.Lines.Count >= 6, $"{laid.Lines.Count} lines");
        Assert.All(laid.Lines.Take(laid.Lines.Count - 1), line => Assert.False(line.EndsWithMandatoryBreak));
    }

    [Fact]
    public void Width_narrower_than_one_glyph_still_advances()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "abc", 1);

        OrdinalAssert.Equal(["a", "b", "c"], Texts(laid));
        Assert.All(laid.Lines, line => Assert.Single(Assert.Single(line.Fragments).Run.GlyphIds));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(int.MinValue)]
    public void Zero_and_negative_width_behave_like_one_cluster_per_line(int width)
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "abc", width);

        OrdinalAssert.Equal(["a", "b", "c"], Texts(laid));
    }

    // A cluster that is wider than the line gets a line of its own, and the spaces that follow it hang at the end of that line.
    [Fact]
    public void A_cluster_wider_than_the_width_keeps_the_spaces_after_it()
    {
        using var fonts = TestCollections.LatinArabic();

        OrdinalAssert.Equal(["W ", "x", "y", "z"], Texts(Lay(fonts, "W xyz", 1)));
    }

    // A cluster that takes no room (here the line feed at the end of the paragraph) never starts a line of its own.
    [Fact]
    public void A_cluster_without_width_never_overflows()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "ab\n", 1);

        OrdinalAssert.Equal(["a", "b\n"], Texts(laid));
    }

    // A cluster that takes no room, and is not one of the characters that hang at the end of a line (the directional marks are not,
    // nor are the joiners, the word joiner and the soft hyphen), still never ends a line: it goes with the cluster before it, which
    // is wider than the width.
    [Theory]
    [InlineData(0x200E)] // left-to-right mark
    [InlineData(0x200F)] // right-to-left mark
    [InlineData(0x061C)] // Arabic letter mark
    [InlineData(0x200D)] // zero width joiner
    [InlineData(0x200C)] // zero width non-joiner
    [InlineData(0x2060)] // word joiner
    [InlineData(0x00AD)] // soft hyphen
    public void A_cluster_that_takes_no_room_does_not_start_a_line(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        var mark = char.ConvertFromUtf32(codePoint);

        var laid = Lay(fonts, "ab" + mark, 1);

        OrdinalAssert.Equal(["a", "b" + mark], Texts(laid));
    }

    // A mark that is not drawn and takes no room (a directional mark, the Arabic letter mark, a control character that the shaper hides)
    // after the spaces that end a line does not keep them from hanging: the mark is no letter of the line. At the width of the letters the
    // line holds the space and the mark, and is not broken before the mark, which would leave the mark alone on a second line; and what is
    // aligned is the letters, without the space.
    [Theory]
    [InlineData(0x200E)] // left-to-right mark
    [InlineData(0x200F)] // right-to-left mark
    [InlineData(0x061C)] // Arabic letter mark
    [InlineData(0x001F)] // information separator one (a control character of the class S, which the shaper is given as a zero width space)
    public void Spaces_before_a_mark_that_takes_no_room_hang_at_the_end_of_the_line(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const int hundredPoints = 100 * 64;
        var mark = char.ConvertFromUtf32(codePoint);
        var text = "abc " + mark;
        var ink = Advance(face, "abc ", 0, 3, script: LatinScript);
        var space = Advance(face, "abc ", 3, 4, script: LatinScript);

        var laid = Lay(fonts, text, ink);

        var line = Assert.Single(laid.Lines);
        OrdinalAssert.Equal([text], Texts(laid));
        Assert.Equal(ink, line.WidthFixed);
        Assert.Equal(space, line.TrailingWhitespaceFixed);
        Assert.True(line.EndsWithMandatoryBreak);

        // The letters do not fit by one unit: the word is broken, and the mark goes with the letter and the space before it.
        OrdinalAssert.Equal(["ab", "c " + mark], Texts(Lay(fonts, text, ink - 1)));

        // The letters, without the space, end at the right edge, or are in the middle.
        var right = Assert.Single(Lay(fonts, text, hundredPoints, TextAlign.Right).Lines);
        Assert.Equal((ink, space), (right.WidthFixed, right.TrailingWhitespaceFixed));
        Assert.Equal(hundredPoints - ink, right.Fragments.Min(fragment => fragment.XFixed));
        var center = Assert.Single(Lay(fonts, text, hundredPoints, TextAlign.Center).Lines);
        Assert.Equal((hundredPoints - ink) / 2, center.Fragments.Min(fragment => fragment.XFixed));
    }

    [Theory]
    [InlineData(0x200F)] // right-to-left mark
    [InlineData(0x200E)] // left-to-right mark
    public void Spaces_before_a_mark_that_takes_no_room_hang_over_the_left_edge_of_a_right_to_left_line(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        const string word = "شركة";
        var text = word + " " + char.ConvertFromUtf32(codePoint);
        var ink = Advance(arabic, word + " ", 0, 4, rightToLeft: true, script: ArabicScript);
        var space = Advance(arabic, word + " ", 4, 5, rightToLeft: true, script: ArabicScript);

        var laid = Lay(fonts, text, ink);

        var line = Assert.Single(laid.Lines);
        OrdinalAssert.Equal([text], Texts(laid));
        Assert.Equal(ink, line.WidthFixed);
        Assert.Equal(space, line.TrailingWhitespaceFixed);

        // The letters fill the width from the right edge to the left edge, and the space hangs over the left edge.
        Assert.Equal(-space, line.Fragments.Min(fragment => fragment.XFixed));
        Assert.Equal(ink, line.Fragments.Max(fragment => fragment.XFixed + fragment.AdvanceFixed));
    }

    // Several spaces before a mark do not make a line that has one letter wider than that letter, whatever the width is.
    [Theory]
    [InlineData(0x200E)] // left-to-right mark
    [InlineData(0x200F)] // right-to-left mark
    public void Spaces_before_a_mark_do_not_widen_a_line_that_has_one_letter(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var text = "x    " + char.ConvertFromUtf32(codePoint);
        var letter = Advance(face, "x    ", 0, 1, script: LatinScript);
        var spaces = Advance(face, "x    ", 1, 5, script: LatinScript);

        foreach (var width in new[] { 1, letter, letter + 1, letter + (spaces / 2), letter + spaces })
        {
            var line = Assert.Single(Lay(fonts, text, width).Lines);

            Assert.Equal((letter, spaces), (line.WidthFixed, line.TrailingWhitespaceFixed));
        }
    }

    // The spaces that hang are at the end of the line in the direction of the paragraph, also when the mark that follows them is a letter
    // for rule L1 (which would leave them in the direction that they are in, between two letters of the other direction). A paragraph that
    // is left to right and ends in Arabic and a mark of that direction: the space is in the right-to-left text, and is moved to the right
    // end of the line, after the word, so that the word and not the space is at the right edge. The other way for a right-to-left paragraph.
    [Fact]
    public void Spaces_that_hang_before_a_mark_are_at_the_end_of_the_line_in_the_direction_of_the_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        const int hundredPoints = 100 * 64;

        const string word = "شركة";
        var arabicText = word + " \u200F";
        var arabicInk = Advance(arabic, word + " ", 0, 4, rightToLeft: true, script: ArabicScript);
        var arabicSpace = Advance(arabic, word + " ", 4, 5, rightToLeft: true, script: ArabicScript);
        var leftToRight = Assert.Single(Lay(fonts, arabicText, hundredPoints, TextAlign.Right, TextDirection.LeftToRight).Lines);
        Assert.Equal((arabicInk, arabicSpace), (leftToRight.WidthFixed, leftToRight.TrailingWhitespaceFixed));
        var arabicLetters = leftToRight.Fragments.Single(fragment => fragment.TextStart == 0);
        Assert.Equal(hundredPoints, arabicLetters.XFixed + arabicLetters.AdvanceFixed);
        Assert.Equal(hundredPoints, leftToRight.Fragments.Where(fragment => fragment.TextStart > 0).Min(fragment => fragment.XFixed));

        const string latinText = "abc \u200E";
        var latinInk = Advance(latin, "abc ", 0, 3, script: LatinScript);
        var latinSpace = Advance(latin, "abc ", 3, 4, script: LatinScript);
        var rightToLeft = Assert.Single(Lay(fonts, latinText, hundredPoints, TextAlign.Left, TextDirection.RightToLeft).Lines);
        Assert.Equal((latinInk, latinSpace), (rightToLeft.WidthFixed, rightToLeft.TrailingWhitespaceFixed));
        var latinLetters = rightToLeft.Fragments.Single(fragment => fragment.TextStart == 0);
        Assert.Equal(0, latinLetters.XFixed);
        Assert.Equal(-latinSpace, rightToLeft.Fragments.Min(fragment => fragment.XFixed));
    }

    // A mark that is not drawn at the start of a line goes with the letter after it, also when that letter is wider than the width: the
    // line has the first cluster that takes room whatever its width, and what stands before it takes none, so it cannot be a line. Before,
    // the mark was the first cluster of the line, the letter did not fit after it, and the mark was a line of its own.
    [Theory]
    [InlineData(0x200E)] // left-to-right mark
    [InlineData(0x200F)] // right-to-left mark
    [InlineData(0x200B)] // zero width space, after which a line may be broken
    public void A_mark_that_is_not_drawn_goes_with_the_letter_after_it_when_that_does_not_fit(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        var mark = char.ConvertFromUtf32(codePoint);

        OrdinalAssert.Equal([mark + "a", "b"], Texts(Lay(fonts, mark + "ab", 1)));
        OrdinalAssert.Equal([mark + mark + "a", "b"], Texts(Lay(fonts, mark + mark + "ab", 1)));

        // A line that is only marks, because the text is nothing else, is the one line.
        OrdinalAssert.Equal([mark + mark], Texts(Lay(fonts, mark + mark, 1)));
        OrdinalAssert.Equal([mark], Texts(Lay(fonts, mark, 0)));
    }

    // The marks that are after a space do not make a line either: the space hangs on the line before, and the mark goes with the letter.
    [Theory]
    [InlineData(0x200E)] // left-to-right mark
    [InlineData(0x200F)] // right-to-left mark
    public void A_mark_after_a_space_goes_with_the_letter_after_it_when_that_does_not_fit(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        var mark = char.ConvertFromUtf32(codePoint);

        OrdinalAssert.Equal([" ", mark + "a"], Texts(Lay(fonts, " " + mark + "a", 1)));
        OrdinalAssert.Equal(["x ", mark + "a"], Texts(Lay(fonts, "x " + mark + "a", 1)));
    }

    // The spaces before the line feed hang as well as those at the end of a line: the line feed has no width, and does not end them.
    [Fact]
    public void Spaces_before_a_line_feed_hang()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var width = Advance(face, "ab   ", 0, 2, script: LatinScript);

        var laid = Lay(fonts, "ab   \n", width);

        var line = Assert.Single(laid.Lines);
        Assert.Equal(width, line.WidthFixed);
        Assert.Equal(Advance(face, "ab   ", 2, 5, script: LatinScript), line.TrailingWhitespaceFixed);
        Assert.Equal(6, line.TextLength);
    }

    // The spaces that hang go on through the characters that take no room, which can stand between them: a zero width space, and the
    // controls of the bidirectional algorithm (embeddings, overrides and isolates). The line ends after the second space, and both
    // are trailing spaces: with the width of the "a" only, the line holds nothing else.
    [Theory]
    [InlineData(0x200B)] // zero width space (class BN)
    [InlineData(0x2066)] // left-to-right isolate
    [InlineData(0x2067)] // right-to-left isolate
    [InlineData(0x2068)] // first strong isolate
    [InlineData(0x2069)] // pop directional isolate
    [InlineData(0x202A)] // left-to-right embedding
    [InlineData(0x202B)] // right-to-left embedding
    [InlineData(0x202C)] // pop directional formatting
    [InlineData(0x202D)] // left-to-right override
    [InlineData(0x202E)] // right-to-left override
    public void Spaces_that_hang_go_on_through_characters_that_take_no_room(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var control = char.ConvertFromUtf32(codePoint);
        var text = "a " + control + " b";
        var width = Advance(face, text, 0, 1, script: LatinScript);

        var laid = Lay(fonts, text, width);

        OrdinalAssert.Equal(["a " + control + " ", "b"], Texts(laid));
        Assert.Equal(width, laid.Lines[0].WidthFixed);
        Assert.Equal(Advance(face, text, 1, 4, script: LatinScript), laid.Lines[0].TrailingWhitespaceFixed);
        Assert.True(laid.Lines[0].TrailingWhitespaceFixed > width / 4);
    }

    // The one rule for what hangs, which the line builder and the ellipsizer both ask: a cluster hangs when each of its characters is of a
    // bidirectional class that hangs or is not drawn whatever its class.
    [Theory]
    [InlineData(" ", true)] // white space (class WS)
    [InlineData("\n", true)] // a paragraph separator (class B)
    [InlineData("​", true)] // zero width space (class BN)
    [InlineData("⁦", true)] // left-to-right isolate
    [InlineData("‎", true)] // left-to-right mark: class L, not drawn
    [InlineData("‏", true)] // right-to-left mark: class R, not drawn
    [InlineData("؜", true)] // Arabic letter mark: class AL, not drawn
    [InlineData("\u001F", true)] // a control character of the class S, not drawn
    [InlineData(" ‎​", true)] // a cluster of several characters that hang
    [InlineData("\U000E0001", true)] // a tag character, of two code units
    [InlineData("a", false)]
    [InlineData("a‎", false)] // a letter with a mark that is not drawn: the letter does not hang
    [InlineData("\t", false)] // a tab is seen
    [InlineData(" ", false)] // a no-break space is seen
    [InlineData("\U0001F600", false)] // a character of two code units that is drawn
    public void A_cluster_hangs_when_each_of_its_characters_hangs_or_is_not_drawn(string cluster, bool hangs)
    {
        var bidi = BidiParagraph.Analyze(cluster, TextDirection.Auto);

        Assert.Equal(hangs, LineBuilder.IsHangingCluster(cluster, bidi.OriginalClasses, 0, cluster.Length));
    }

    // The ellipsizer used to ask, as well, whether a character ends a paragraph, as one that is not a space for the bidirectional algorithm
    // (the line tabulation) does. Every character that ends a paragraph hangs by the rule: it is a separator of a class that hangs, or a
    // control character that is not drawn. So the question is one, and it is the line builder's.
    [Fact]
    public void Every_character_that_ends_a_paragraph_hangs()
    {
        var found = new List<int>();
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF
                || UnicodeProperties.GetLineBreakClass(codePoint) is not (LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL))
            {
                continue;
            }

            found.Add(codePoint);
            var text = "a" + char.ConvertFromUtf32(codePoint);
            var bidi = BidiParagraph.Analyze(text, TextDirection.Auto);
            Assert.True(LineBuilder.IsHangingCluster(text, bidi.OriginalClasses, 1, text.Length), $"U+{codePoint:X4} ends a paragraph and does not hang.");
        }

        // Line tabulation, form feed, line feed, carriage return, next line, line separator and paragraph separator.
        Assert.Equal([0x0A, 0x0B, 0x0C, 0x0D, 0x85, 0x2028, 0x2029], found);
    }

    // The characters of the data that are not drawn take no room and are not an end of the line (or its start), and a tab is as wide as
    // a space: the text that HarfBuzz shapes with a space for the tab, and the characters that it hides, gives the width.
    [Fact]
    public void Characters_that_are_not_drawn_take_no_room_and_a_tab_is_a_space()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "ab\tcd\U0000200Bef\U000000ADgh\U0000200Dij\U0000200Ckl\U00002060mn\U0000200Eop\U0000200Fqr";

        var laid = Lay(fonts, text);

        var line = Assert.Single(laid.Lines);
        Assert.Equal(Advance(face, text.Replace('\t', ' '), 0, text.Length, script: LatinScript), line.WidthFixed);
        Assert.Equal(0, line.TrailingWhitespaceFixed);

        // The control characters are never given to the shaper (a NUL would have a glyph of its own and a width): the digits are as
        // wide as they are without it.
        var digits = Assert.Single(Lay(fonts, "1\02\U00000001\U0000007F3").Lines);
        Assert.Equal(Advance(face, "123", 0, 3, script: LatinScript), digits.WidthFixed);
    }

    // A combining mark with no character before it and half of a pair of surrogates: no failure, and each is a cluster of its own.
    [Fact]
    public void A_lone_mark_and_a_lone_surrogate_are_clusters_of_their_own()
    {
        using var fonts = TestCollections.LatinArabic();

        OrdinalAssert.Equal(["\U00000301", "a"], Texts(Lay(fonts, "\U00000301a", 1)));
        OrdinalAssert.Equal(["a", "\uD800", "b"], Texts(Lay(fonts, "a\uD800b", 1, missing: MissingGlyphBehavior.UsePlaceholderSilently)));
    }

    // Only the spaces of the class WS hang. A tab (class S) is a space that is seen: it takes room, and a break is not allowed
    // before it, so a line that has no room for it ends before the letter that it follows is complete, not after the tab.
    [Fact]
    public void A_tab_does_not_hang_at_the_end_of_a_line()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "ab\tcd";
        var width = Advance(face, text, 0, 2, script: LatinScript);

        var laid = Lay(fonts, text, width);

        Assert.Equal("ab", Texts(laid)[0]);
        Assert.Equal(width, laid.Lines[0].WidthFixed);
        Assert.Equal(0, laid.Lines[0].TrailingWhitespaceFixed);
        Assert.StartsWith("\t", Texts(laid)[1], StringComparison.Ordinal);
    }

    // The text of the paragraph that a break opportunity is a place in: the one inside a cluster is not used.
    [Fact]
    public void A_break_opportunity_inside_a_cluster_is_not_used()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "ab \U00000301cdef"; // a space with a combining mark: UAX #14 allows a break between them, HarfBuzz makes one cluster of them

        var breaks = new BreakOpportunity[text.Length + 1];
        LineBreaker.FindBreaks(text, breaks);
        Assert.Equal(BreakOpportunity.Allowed, breaks[3]);

        var width = Advance(face, text, 0, 5, script: LatinScript);
        var laid = Lay(fonts, text, width);

        Assert.DoesNotContain(3, laid.Paragraph.Items.SelectMany(item => item.ClusterStarts));
        OrdinalAssert.Equal(["ab \U00000301c", "def"], Texts(laid));
    }

    // A character of two code units is one cluster: no line starts between them.
    [Fact]
    public void A_character_of_two_code_units_is_not_split()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "a\U0001D4B3b", 1, missing: MissingGlyphBehavior.UsePlaceholderSilently);

        OrdinalAssert.Equal(["a", "\U0001D4B3", "b"], Texts(laid));
    }

    // A glyph that stands for two or more characters is one cluster: no line starts inside the ligature.
    [Fact]
    public void A_ligature_is_not_split()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "office", 1);

        OrdinalAssert.Equal(["o", "ffi", "c", "e"], Texts(laid));
    }

    [Fact]
    public void A_mandatory_break_inside_the_paragraph_ends_the_line()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();

        var laid = Lay(fonts, "ab\ncd", mandatoryInside: true);

        OrdinalAssert.Equal(["ab\n", "cd"], Texts(laid));
        Assert.All(laid.Lines, line => Assert.True(line.EndsWithMandatoryBreak));
        Assert.Equal(Advance(face, "ab\ncd", 0, 2, script: LatinScript), laid.Lines[0].WidthFixed);
    }

    // ---- shaping again where a line breaks inside a shaped item ------------------------------------------------------

    private const string KernedWord = "AVATAR"; // the pairs AV, VA, AT and TA are kerned: a break between the letters of one is unsafe

    [Fact]
    public void A_break_inside_a_kerned_pair_shapes_both_lines_on_their_own()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var inside = Advance(face, KernedWord, 0, 3, script: LatinScript); // "AVA" as the clusters of the whole word
        var alone = Advance(face, "AVA", 0, 3, script: LatinScript);
        Assert.True(alone > inside, "The premise: the last A of the line has more room when nothing kerns it with the T after it.");

        var laid = Lay(fonts, KernedWord, alone);

        OrdinalAssert.Equal(["AVA", "TAR"], Texts(laid));
        Assert.Equal(alone, laid.Lines[0].WidthFixed);
        Assert.Equal(Advance(face, "TAR", 0, 3, script: LatinScript), laid.Lines[1].WidthFixed);
        var raw = RawShaping.Shape(face, "AVA", rightToLeft: false, script: LatinScript);
        Assert.Equal(raw.Select(glyph => (ushort)glyph.Id), Assert.Single(laid.Lines[0].Fragments).Run.GlyphIds);
        Assert.Equal(raw.Select(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm)), Assert.Single(laid.Lines[0].Fragments).Run.AdvancesFixed);
    }

    // The width is that of the text of the first line before it is shaped again; shaped again it is wider, does not fit, and the
    // line gives back its last cluster (rule 4: back to the opportunity before).
    [Fact]
    public void A_line_that_grows_when_it_is_shaped_again_gives_back_a_cluster()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var inside = Advance(face, KernedWord, 0, 3, script: LatinScript);
        Assert.True(Advance(face, "AVA", 0, 3, script: LatinScript) > inside, "The premise.");

        var laid = Lay(fonts, KernedWord, inside);

        Assert.Equal("AV", Texts(laid)[0]);
        Assert.Equal(Advance(face, "AV", 0, 2, script: LatinScript), laid.Lines[0].WidthFixed);
        Assert.True(laid.Lines[0].WidthFixed <= inside);
    }

    // The first line of "AVATAR" for a width that is that of its first clusters as the word shapes them: shaped again where the cut is
    // unsafe to break, a line is as wide as it is on its own, and gives back clusters until it is not wider than the width (a line of
    // one cluster stays, whatever its width). The boundary before the R is the only one that HarfBuzz does not flag.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void A_line_is_never_wider_than_the_width_when_it_is_shaped_again(int clusters)
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var raw = RawShaping.Shape(face, KernedWord, rightToLeft: false, script: LatinScript);
        bool Flagged(int boundary) => raw.Any(glyph => glyph.Cluster == boundary && glyph.UnsafeToBreak);
        int Measure(int count) => Flagged(count)
            ? Advance(face, KernedWord[..count], 0, count, script: LatinScript)
            : Advance(face, KernedWord, 0, count, script: LatinScript);
        var width = Advance(face, KernedWord, 0, clusters, script: LatinScript);
        var expected = Enumerable.Range(1, clusters).Where(count => Measure(count) <= width).DefaultIfEmpty(1).Max();

        var laid = Lay(fonts, KernedWord, width);

        Assert.Equal(KernedWord[..expected], Texts(laid)[0]);
        Assert.Equal(Measure(expected), laid.Lines[0].WidthFixed);
        Assert.True(laid.Lines[0].WidthFixed <= width || expected == 1);
    }

    // Rule 4 gives up after the attempts that it has (eight), and the line is then made from any cluster boundary; if that fails in
    // as many attempts, it is one cluster. "AVA" shaped again is wider than its width, "AV" is not: so with one attempt the line is
    // a cluster ("A"), with two it is "AV"; with no attempt every line is one cluster.
    [Fact]
    public void Rule_four_gives_up_after_the_attempts_that_it_has()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var width = Advance(face, KernedWord, 0, 3, script: LatinScript);
        Assert.True(Advance(face, "AVA", 0, 3, script: LatinScript) > width, "The premise.");

        Assert.Equal(8, LineBuilder.MaxReshapeAttempts);
        Assert.Equal("AV", Texts(Lay(fonts, KernedWord, width))[0]);
        Assert.Equal("AV", Texts(Lay(fonts, KernedWord, width, attempts: 8))[0]);
        Assert.Equal("AV", Texts(Lay(fonts, KernedWord, width, attempts: 2))[0]);
        Assert.Equal("A", Texts(Lay(fonts, KernedWord, width, attempts: 1))[0]);
        OrdinalAssert.Equal(["A", "V", "A", "T", "A", "R"], Texts(Lay(fonts, KernedWord, width, attempts: 0)));
    }

    // The same for rule 2, whose places are the break opportunities. Here they are after the zero width spaces, between the letters of
    // the kerned pairs, so each is unsafe to break. The line takes "AZVZA" (Z is the zero width space): the next cluster, the T, is the
    // first that does not fit, and the place before it is an opportunity, but with the T cut off the A is not kerned any more, "AZVZAZ"
    // is wider and does not fit, and the next opportunity before it is the one before the second A, where "AZVZ" fits. With one attempt
    // the line gives up there and is not made from any cluster boundary but is one cluster.
    [Fact]
    public void Rule_two_gives_up_after_the_attempts_that_it_has()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        const string text = "A\U0000200BV\U0000200BA\U0000200BT\U0000200BA";
        var width = Advance(face, text, 0, 5, script: LatinScript);
        Assert.True(Advance(face, text[..6], 0, 6, script: LatinScript) > width, "The premise: the place before the T.");
        Assert.True(Advance(face, text[..5], 0, 5, script: LatinScript) > width, "The premise: the place before the zero width space.");
        Assert.True(Advance(face, text[..4], 0, 4, script: LatinScript) <= width, "The premise: the place before the second A.");

        Assert.Equal(text[..4], Texts(Lay(fonts, text, width))[0]);
        Assert.Equal(text[..4], Texts(Lay(fonts, text, width, attempts: 2))[0]);
        Assert.Equal("A", Texts(Lay(fonts, text, width, attempts: 1))[0]);
        Assert.Equal("A", Texts(Lay(fonts, text, width, attempts: 0))[0]);
    }

    [Fact]
    public void A_negative_number_of_attempts_is_refused()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape("abc", 0, 3, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);

        Assert.Throws<ArgumentOutOfRangeException>(() => LineBuilder.Build(paragraph, "abc", style, 100, TextAlign.Left, fonts.Matcher, MissingGlyphBehavior.ThrowException, [], -1));
    }

    [Fact]
    public void Arabic_word_is_reshaped_when_broken()
    {
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        const string word = "بنتسلبنتسلبنتسلبنتسل"; // 20 letters, every one of which joins the next
        var whole = RawShaping.Shape(arabic, word, rightToLeft: true, script: ArabicScript);
        var total = whole.Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, arabic.UnitsPerEm));

        // Not exactly half: the second line is as long as what is left after the first has taken what fits, and would not fit.
        var width = (int)(total * 0.6);
        var laid = Lay(fonts, word, width);

        Assert.Equal(2, laid.Lines.Count);
        var item = Assert.Single(laid.Paragraph.Items);
        var glyphs = new List<ushort>();
        foreach (var line in laid.Lines)
        {
            // Each line is the shaping of its own text: the first letter has the form of the start of a word, the last that of its
            // end, and every glyph in between is what shaping that text on its own gives.
            var alone = RawShaping.Shape(arabic, word.Substring(line.TextStart, line.TextLength), rightToLeft: true, script: ArabicScript);
            var fragment = Assert.Single(line.Fragments);
            Assert.Equal(alone.Select(glyph => (ushort)glyph.Id), fragment.Run.GlyphIds);
            Assert.Equal(alone.Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, arabic.UnitsPerEm)), line.WidthFixed);
            Assert.True(line.WidthFixed <= width);
            glyphs.AddRange(fragment.Run.GlyphIds);
        }

        // Cut where the glyphs were joined, the letters at the cut are not the glyphs that the whole word had.
        Assert.NotEqual(item.Run.GlyphIds.Order(), glyphs.Order());
    }

    // ---- reordering -------------------------------------------------------------------------------------------------

    [Fact]
    public void Mixed_paragraph_visual_order()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();

        var laid = Lay(fonts, TestText.MixedParagraph);

        var line = Assert.Single(laid.Lines);
        var fragments = line.Fragments;
        OrdinalAssert.Equal(TestText.MixedPieces, fragments.Select(fragment => TestText.MixedParagraph.Substring(fragment.TextStart, fragment.TextLength)));
        Assert.Equal([0, 1, 0], fragments.Select(fragment => (int)fragment.Level));
        Assert.Equal([RunDirection.LeftToRight, RunDirection.RightToLeft, RunDirection.LeftToRight], fragments.Select(fragment => fragment.Run.Direction));

        // Each part is shaped on its own, with its own font: the advances are those of the three pieces.
        var advances = new[]
        {
            Advance(latin, TestText.MixedPieces[0], 0, TestText.MixedPieces[0].Length, script: LatinScript),
            Advance(arabic, TestText.MixedPieces[1], 0, TestText.MixedPieces[1].Length, rightToLeft: true, script: ArabicScript),
            Advance(latin, TestText.MixedPieces[2], 0, TestText.MixedPieces[2].Length, script: LatinScript),
        };
        Assert.Equal(advances, fragments.Select(fragment => fragment.AdvanceFixed));
        Assert.Equal([0, advances[0], advances[0] + advances[1]], fragments.Select(fragment => fragment.XFixed));
        Assert.Equal(advances.Sum(), line.WidthFixed);
    }

    [Fact]
    public void Rtl_paragraph_visual_order_and_alignment()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        const string text = TestText.RtlParagraph;
        var max = Fixed.FromPoints(400);

        var laid = Lay(fonts, text, max); // Start is the right edge of a right-to-left paragraph

        var line = Assert.Single(laid.Lines);
        var fragments = line.Fragments;

        // From the left: the last Arabic part, the space, the number (read from left to right inside the right-to-left text) and the
        // first Arabic part.
        Assert.Equal([17, 16, 12, 0], fragments.Select(fragment => fragment.TextStart));
        Assert.Equal([12, 1, 4, 12], fragments.Select(fragment => fragment.TextLength));
        Assert.Equal([1, 1, 2, 1], fragments.Select(fragment => (int)fragment.Level));
        var digits = fragments[2].Run;
        Assert.Equal(RunDirection.LeftToRight, digits.Direction);
        Assert.Equal("4821".Select(digit => (ushort)RawShaping.Nominal(latin, digit)), digits.GlyphIds);

        var advances = new[]
        {
            Advance(arabic, text[17..], 0, 12, rightToLeft: true, script: ArabicScript),
            Advance(latin, " ", 0, 1, script: LatinScript),
            Advance(latin, "4821", 0, 4, script: LatinScript),
            Advance(arabic, text[..12], 0, 12, rightToLeft: true, script: ArabicScript),
        };
        Assert.Equal(advances, fragments.Select(fragment => fragment.AdvanceFixed));
        Assert.Equal(advances.Sum(), line.WidthFixed);
        Assert.Equal(max - line.WidthFixed, fragments[0].XFixed);
        Assert.Equal(max, fragments[^1].XFixed + fragments[^1].AdvanceFixed);
    }

    [Fact]
    public void Rtl_paragraph_wraps_and_first_line_holds_the_start_of_the_text()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, TestText.RtlParagraph, Fixed.FromPoints(70));

        Assert.True(laid.Lines.Count > 1);
        Assert.Equal(0, laid.Lines[0].TextStart);

        // The start of the text of a line is its right edge.
        Assert.All(laid.Lines, line => Assert.Equal(line.TextStart, line.Fragments[^1].TextStart));
    }

    // L1: the spaces that end a line take the direction of the paragraph, so that the space after an Arabic word stays at the end
    // of the line (on the right in a left-to-right paragraph), and not inside the Arabic text.
    [Fact]
    public void Spaces_that_end_a_line_in_right_to_left_text_follow_the_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        const string arabicText = "شركة النور للتجارة";
        const string text = "Go " + arabicText;

        // The line has "Go ", and the Arabic of the first two words, that is up to the space after the second word.
        var width = Advance(latin, "Go ", 0, 3, script: LatinScript) + Advance(arabic, arabicText, 0, 10, rightToLeft: true, script: ArabicScript);
        var laid = Lay(fonts, text, width);

        OrdinalAssert.Equal(["Go شركة النور ", "للتجارة"], Texts(laid));
        var line = laid.Lines[0];
        Assert.Equal([0, 3, 13], line.Fragments.Select(fragment => fragment.TextStart));
        Assert.Equal([0, 1, 0], line.Fragments.Select(fragment => (int)fragment.Level)); // the space at the end is at level 0
        Assert.Equal(width, line.WidthFixed);
        var space = Advance(arabic, arabicText, 10, 11, rightToLeft: true, script: ArabicScript);
        Assert.Equal(space, line.TrailingWhitespaceFixed);
        Assert.Equal(line.WidthFixed, line.Fragments[2].XFixed); // after the ink
        Assert.Equal(space, line.Fragments[2].AdvanceFixed);
    }

    // The spaces that end a right-to-left line are at its left, outside the ink, and when the line is as wide as the width they
    // hang over the left edge.
    [Fact]
    public void Hanging_spaces_of_a_right_to_left_line_overflow_to_the_left()
    {
        using var fonts = TestCollections.LatinArabic();
        using var arabic = TestFonts.Arabic();
        const string text = "شركة   ";
        var ink = Advance(arabic, text, 0, 4, rightToLeft: true, script: ArabicScript);

        var laid = Lay(fonts, text, ink);

        var line = Assert.Single(laid.Lines);
        Assert.Equal(ink, line.WidthFixed);
        Assert.Equal(Advance(arabic, text, 4, 7, rightToLeft: true, script: ArabicScript), line.TrailingWhitespaceFixed);
        var fragment = Assert.Single(line.Fragments);
        Assert.Equal(-line.TrailingWhitespaceFixed, fragment.XFixed);
        Assert.Equal(ink + line.TrailingWhitespaceFixed, fragment.AdvanceFixed);
    }

    [Fact]
    public void Hanging_spaces_with_no_width_to_wrap_to_overflow_to_the_left_of_the_line_itself()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "شركة   ");

        var line = Assert.Single(laid.Lines);
        Assert.Equal(-line.TrailingWhitespaceFixed, Assert.Single(line.Fragments).XFixed);
    }

    // ---- alignment --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("abc", TextDirection.Auto, TextAlign.Left, 0)]
    [InlineData("abc", TextDirection.Auto, TextAlign.Right, 1)]
    [InlineData("abc", TextDirection.Auto, TextAlign.Center, 2)]
    [InlineData("abc", TextDirection.Auto, TextAlign.Start, 0)]
    [InlineData("abc", TextDirection.Auto, TextAlign.End, 1)]
    [InlineData("abc", TextDirection.RightToLeft, TextAlign.Start, 1)]
    [InlineData("abc", TextDirection.RightToLeft, TextAlign.End, 0)]
    [InlineData("abc", TextDirection.RightToLeft, TextAlign.Left, 0)]
    [InlineData("شركة", TextDirection.Auto, TextAlign.Start, 1)]
    [InlineData("شركة", TextDirection.Auto, TextAlign.End, 0)]
    [InlineData("شركة", TextDirection.Auto, TextAlign.Right, 1)]
    [InlineData("شركة", TextDirection.Auto, TextAlign.Center, 2)]
    public void Alignment_positions(string text, TextDirection direction, TextAlign align, int edge)
    {
        using var fonts = TestCollections.LatinArabic();
        const int hundredPoints = 100 * 64;

        // 0 is the left edge, 1 the right edge, 2 the middle, which is rounded down.
        foreach (var max in new[] { hundredPoints, hundredPoints + 1 })
        {
            var laid = Lay(fonts, text, max, align, direction);

            var line = Assert.Single(laid.Lines);
            var free = max - line.WidthFixed;
            var expected = edge switch
            {
                0 => 0,
                1 => free,
                _ => (int)Math.Floor(free / 2.0),
            };
            Assert.Equal(expected, line.Fragments.Min(fragment => fragment.XFixed));
            Assert.Equal(expected + line.WidthFixed, line.Fragments.Max(fragment => fragment.XFixed + fragment.AdvanceFixed));
        }
    }

    // The middle of a line that is wider than the width is rounded down too (towards the left): 1 less than a width that is as wide.
    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData("W")]
    public void The_middle_is_rounded_down_when_the_line_is_wider_than_the_width(string text)
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, text, 1, TextAlign.Center);

        var line = Assert.Single(laid.Lines);
        Assert.True(line.WidthFixed > 1);
        Assert.Equal((int)Math.Floor((1 - line.WidthFixed) / 2.0), Assert.Single(line.Fragments).XFixed);
    }

    // A position that does not fit an int is the largest or the smallest number, not one that has wrapped around to the other side.
    [Fact]
    public void Positions_do_not_wrap_around_for_extreme_widths()
    {
        using var fonts = TestCollections.LatinArabic();

        var narrow = Lay(fonts, "abc", int.MinValue, TextAlign.Right);
        Assert.All(narrow.Lines, line => Assert.Equal(int.MinValue, line.Fragments[0].XFixed));

        var wide = Lay(fonts, "abc", int.MaxValue - 1, TextAlign.Right);
        var line = Assert.Single(wide.Lines);
        Assert.Equal(int.MaxValue - 1 - line.WidthFixed, line.Fragments[0].XFixed);
    }

    // With no width to wrap to the alignment is made inside the line itself: nothing moves.
    [Theory]
    [InlineData(TextAlign.Left)]
    [InlineData(TextAlign.Right)]
    [InlineData(TextAlign.Center)]
    [InlineData(TextAlign.Start)]
    [InlineData(TextAlign.End)]
    public void Without_a_width_the_line_is_not_moved(TextAlign align)
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(0, Assert.Single(Lay(fonts, "Mersin Port", Unlimited, align).Lines).Fragments[0].XFixed);
        Assert.Equal(0, Assert.Single(Lay(fonts, "شركة", Unlimited, align).Lines).Fragments[0].XFixed);
    }

    // ---- scripts that break between letters ------------------------------------------------------------------------

    [Fact]
    public void Cjk_wraps_between_ideographs_but_not_before_closing_punctuation()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        using var cjk = TestFonts.Cjk();
        const string text = TestText.CjkParagraph;
        var ideograph = Advance(cjk, text, 0, 1, script: HanScript);
        Assert.All(Enumerable.Range(0, text.Length), index => Assert.Equal(ideograph, Advance(cjk, text, index, index + 1, script: HanScript)));

        // Seven ideographs wide: the comma after the seventh does not fit and may not start a line, so the seventh moves with it.
        var laid = Lay(fonts, text, 7 * ideograph);
        OrdinalAssert.Equal(["上海港货物舱", "单，中文货物舱", "单上海港。"], Texts(laid));
        Assert.Equal([(0, 6), (6, 7), (13, 5)], laid.Lines.Select(line => (line.TextStart, line.TextLength)));

        // Whatever the width, a line starts with a comma or a full stop only when nothing else can be done (a width of one ideograph).
        for (var ideographs = 2; ideographs <= 12; ideographs++)
        {
            var lines = Lay(fonts, text, ideographs * ideograph).Lines;
            Assert.All(lines, line => Assert.DoesNotContain(text[line.TextStart], "，。"));
            Assert.All(lines, line => Assert.True(line.WidthFixed <= ideographs * ideograph));
        }
    }

    // ---- an empty paragraph, and a paragraph that is a part of a text ------------------------------------------------

    [Fact]
    public void Empty_paragraph_yields_one_empty_line()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, string.Empty);

        var line = Assert.Single(laid.Lines);
        Assert.Empty(line.Fragments);
        Assert.Equal((0, 0, 0, 0), (line.TextStart, line.TextLength, line.WidthFixed, line.TrailingWhitespaceFixed));
        Assert.True(line.EndsWithMandatoryBreak);
        Assert.Single(Lay(fonts, string.Empty, 100, TextAlign.Center).Lines);
    }

    [Fact]
    public void A_paragraph_of_a_line_feed_is_one_line_without_width()
    {
        using var fonts = TestCollections.LatinArabic();

        var laid = Lay(fonts, "\n", 1);

        var line = Assert.Single(laid.Lines);
        Assert.Equal((0, 1, 0), (line.TextStart, line.TextLength, line.WidthFixed));
    }

    // The indices of the lines count from the start of the paragraph, not of the text it is a part of.
    [Fact]
    public void Indices_count_from_the_start_of_the_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "first line\nsecond line";

        using var face = TestFonts.Latin();
        var width = Advance(face, "second line", 0, 7, script: LatinScript); // "second " and a little more

        var laid = Lay(fonts, text, width + 1, start: 11, length: 11);

        OrdinalAssert.Equal(["second ", "line"], Texts(laid));
        Assert.Equal([(0, 7), (7, 4)], laid.Lines.Select(line => (line.TextStart, line.TextLength)));
        Assert.Equal([0, 7], laid.Lines.Select(line => line.Fragments.Min(fragment => fragment.TextStart)));
    }

    // ---- many layouts -----------------------------------------------------------------------------------------------

    private sealed class Random32(uint seed)
    {
        private uint _state = seed;

        public int Next(int exclusiveMax)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)(_state % (uint)exclusiveMax);
        }
    }

    private static readonly string[] Words =
    [
        "Mersin", "Port", "container", "24.300", "kg,", "AVATAR", "To", "office", "waffle", "Consignee", "Trading", "123", "-", "(x)",
        "شركة", "النور", "للتجارة", "ميناء", "جدة", "رقم", "الحاوية", "4821", "بنتسلبنتسل",
        "上海港", "货物", "舱单", "中文", "，", "。",
        " ", "  ", "\t", "\U000000A0", "\U0000200B", "e\U00000301", "\U00000301", "\uD800", "\0", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789",
        " \U0000200F", " \U0000200E", "\U0000200F", "\U0000061C", "  \U0000200E",
    ];

    [Fact]
    public void Lines_cover_the_paragraph_exactly()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var random = new Random32(20_261_211);
        int[] widths = [1, 30 * 64, 80 * 64, 150 * 64, 400 * 64];
        TextDirection[] directions = [TextDirection.Auto, TextDirection.LeftToRight, TextDirection.RightToLeft];
        TextAlign[] alignments = [TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center];

        var layouts = 0;
        for (var sample = 0; sample < 200; sample++)
        {
            var text = new StringBuilder();
            var words = 1 + random.Next(24);
            for (var word = 0; word < words; word++)
            {
                text.Append(Words[random.Next(Words.Length)]);
                if (random.Next(10) < 7)
                {
                    text.Append(' ');
                }
            }

            var direction = directions[sample % directions.Length];
            foreach (var width in widths)
            {
                var laid = Lay(fonts, text.ToString(), width, alignments[(sample + layouts) % alignments.Length], direction, missing: MissingGlyphBehavior.UsePlaceholderSilently);
                AssertOnlyEmergencyBreaksAtProhibitedPlaces(laid);
                layouts++;
            }
        }

        Assert.Equal(1000, layouts);
    }

    // Every text of up to four of a letter, a space, an Arabic letter, the two directional marks, the zero width space and a control
    // character that is not drawn, in both directions of paragraph and at five widths from nothing to two letters: the letters, the
    // spaces and the marks stand next to each other in every way, at the end of a line and not. AssertStructure checks each layout (what
    // hangs, the order, the cover, the width); besides it no line of a text of several lines is made of marks that take no room (a mark
    // is never left alone on a line).
    [Fact]
    public void Letters_spaces_and_marks_in_every_order_make_lines_that_have_what_a_line_has()
    {
        using var fonts = TestCollections.LatinArabic();
        string[] alphabet = ["a", " ", "\u0628", "\u200F", "\u200E", "\u200B", "\u001F"];
        int[] widths = [1, 300, 450, 700, 1100];
        var texts = new List<string> { string.Empty };
        for (var from = 0; from < texts.Count; from++)
        {
            if (texts[from].Length < 4)
            {
                texts.AddRange(alphabet.Select(piece => texts[from] + piece));
            }
        }

        var layouts = 0;
        foreach (var text in texts.Where(text => text.Length > 0))
        {
            foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
            {
                foreach (var width in widths)
                {
                    var laid = Lay(fonts, text, width, TextAlign.Left, direction);
                    layouts++;
                    if (laid.Lines.Count > 1 && laid.Lines.Any(line => line.Fragments.Sum(fragment => (long)fragment.AdvanceFixed) == 0))
                    {
                        var characters = string.Join(' ', text.Select(character => ((int)character).ToString("X4", CultureInfo.InvariantCulture)));
                        Assert.Fail($"A line that takes no room is a line of its own: text {characters}, {direction}, width {width}: {Describe(laid.Lines)}");
                    }
                }
            }
        }

        Assert.Equal(2800 * 2 * widths.Length, layouts);
    }

    // A line ends where the text may be broken, unless it had to end elsewhere: no place that it could have ended at before is allowed.
    private static void AssertOnlyEmergencyBreaksAtProhibitedPlaces(Laid laid)
    {
        var paragraph = laid.Paragraph;
        var breaks = new BreakOpportunity[paragraph.Length + 1];
        LineBreaker.FindBreaks(laid.Text.AsSpan(paragraph.Start, paragraph.Length), breaks);
        var starts = new HashSet<int>(paragraph.Items.SelectMany(item => item.ClusterStarts));
        foreach (var line in laid.Lines.Take(laid.Lines.Count - 1))
        {
            var end = line.TextStart + line.TextLength;
            if (breaks[end] == BreakOpportunity.Allowed)
            {
                continue;
            }

            for (var place = line.TextStart + 1; place < end; place++)
            {
                Assert.False(
                    breaks[place] == BreakOpportunity.Allowed && starts.Contains(place),
                    $"A line {line.TextStart}..{end} ends where the text may not be broken, with a place at {place} before it that it may be broken at: {laid.Text}");
            }
        }
    }

    [Fact]
    public void Layout_is_identical_on_every_platform()
    {
        GoldenLines.AssertMatches("lines-v1.json");
    }

    // ---- arguments and threads --------------------------------------------------------------------------------------

    [Fact]
    public void Build_checks_its_arguments()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape("abc", 0, 3, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var behavior = MissingGlyphBehavior.ThrowException;

        Assert.Throws<ArgumentNullException>(() => LineBuilder.Build(null!, "abc", style, 100, TextAlign.Left, fonts.Matcher, behavior, []));
        Assert.Throws<ArgumentNullException>(() => LineBuilder.Build(paragraph, null!, style, 100, TextAlign.Left, fonts.Matcher, behavior, []));
        Assert.Throws<ArgumentNullException>(() => LineBuilder.Build(paragraph, "abc", null!, 100, TextAlign.Left, fonts.Matcher, behavior, []));
        Assert.Throws<ArgumentNullException>(() => LineBuilder.Build(paragraph, "abc", style, 100, TextAlign.Left, null!, behavior, []));
        Assert.Throws<ArgumentNullException>(() => LineBuilder.Build(paragraph, "abc", style, 100, TextAlign.Left, fonts.Matcher, behavior, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => LineBuilder.Build(paragraph, "abc", style, 100, (TextAlign)99, fonts.Matcher, behavior, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => LineBuilder.Build(paragraph, "abc", style, 100, TextAlign.Left, fonts.Matcher, (MissingGlyphBehavior)99, []));

        // The text is not the one that the paragraph was made from: it ends before the paragraph does.
        Assert.Throws<ArgumentException>(() => LineBuilder.Build(paragraph, "ab", style, 100, TextAlign.Left, fonts.Matcher, behavior, []));
    }

    [Fact]
    public void Build_writes_no_warning_and_leaves_the_paragraph_as_it_was()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var warnings = new List<HattatWarning>();
        const string text = "AVATAR \U0000E000 AVATAR"; // a private use character, which none of the fonts has
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, warnings);
        Assert.Equal(HattatWarningKind.MissingGlyph, Assert.Single(warnings).Kind);
        string[] Snapshot() => paragraph.Items.Select(item => $"{item.Item}|{string.Join(',', item.ClusterStarts)}|{string.Join(',', item.ClusterAdvancesFixed)}|{item.AdvanceFixed}|{string.Join(',', item.Run.GlyphIds)}").ToArray();
        var before = Snapshot();

        // The words are broken inside, where their text is shaped again.
        var lines = HangGuard.Run("LineBuilder.Build", () => LineBuilder.Build(paragraph, text, style, 1, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, warnings));

        Assert.True(lines.Count > 10);
        Assert.Single(warnings);
        OrdinalAssert.Equal(before, Snapshot());
    }

    private static string Describe(List<LayoutLine> lines) => string.Join(
        "\n",
        lines.Select(line => $"{line.TextStart},{line.TextLength},{line.WidthFixed},{line.TrailingWhitespaceFixed},{line.EndsWithMandatoryBreak}: " +
            string.Join(" ", line.Fragments.Select(fragment => $"[{fragment.TextStart},{fragment.TextLength},{fragment.Level},{fragment.XFixed},{fragment.AdvanceFixed},{string.Join('.', fragment.Run.GlyphIds)}]"))));

    [Fact]
    public void Same_input_same_lines_across_threads()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var text = string.Join(" ", Enumerable.Repeat(TestText.MixedParagraph + " " + TestText.RtlParagraph + " AVATAR بنتسلبنتسلبنتسل", 4));
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        var width = 120 * 64;
        var baseline = Describe(LineBuilder.Build(paragraph, text, style, width, TextAlign.Center, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));

        ConcurrentWork.Run(16, _ =>
        {
            for (var round = 0; round < 40; round++)
            {
                Assert.Equal(baseline, Describe(LineBuilder.Build(paragraph, text, style, width, TextAlign.Center, fonts.Matcher, MissingGlyphBehavior.ThrowException, [])));
            }
        });
    }

    // ---- time -------------------------------------------------------------------------------------------------------

    // A paragraph of one script that is a hundred thousand characters long, which breaks at its spaces. The time of making the lines
    // grows in step with the length: no line looks at the lines before it, or at what comes after the line.
    [Fact]
    public void Lines_take_time_in_step_with_the_length_of_the_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var width = Fixed.FromPoints(200);

        (string Text, ShapedParagraph Paragraph) Make(int size)
        {
            var text = string.Concat(Enumerable.Repeat("Mersin Port 24.300 kg, AVATAR To fi ffi ", (size / 40) + 1))[..size];
            return (text, ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        }

        int Work((string Text, ShapedParagraph Paragraph) input) =>
            LineBuilder.Build(input.Paragraph, input.Text, style, width, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Count;

        var result = LinearTime.AssertLinear("lines of a paragraph that breaks at its spaces", 200_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }

    // A word of a joined script that has no place to break at and is four hundred thousand letters long: every line ends inside the
    // word, where the glyphs have to be shaped again. A line shapes only its own text, so the time is in step with the length.
    [Fact]
    public void Lines_that_are_shaped_again_take_time_in_step_with_the_length_of_the_word()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var width = Fixed.FromPoints(200);

        (string Text, ShapedParagraph Paragraph) Make(int size)
        {
            var text = string.Concat(Enumerable.Repeat("بنتسل", (size / 5) + 1))[..size];
            return (text, ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        }

        int Work((string Text, ShapedParagraph Paragraph) input) =>
            LineBuilder.Build(input.Paragraph, input.Text, style, width, TextAlign.Start, fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Count;

        var result = LinearTime.AssertLinear("lines of one long Arabic word", 400_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }

    // The same with a text whose script, direction and font change all the time: very many items, each short.
    [Fact]
    public void Lines_of_a_paragraph_of_many_items_take_time_in_step_with_the_length()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var width = Fixed.FromPoints(200);

        (string Text, ShapedParagraph Paragraph) Make(int size)
        {
            var text = string.Concat(Enumerable.Repeat("Consignee شركة النور Trading 123 ", (size / 33) + 1))[..size];
            return (text, ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
        }

        int Work((string Text, ShapedParagraph Paragraph) input) =>
            LineBuilder.Build(input.Paragraph, input.Text, style, width, TextAlign.Center, fonts.Matcher, MissingGlyphBehavior.ThrowException, []).Count;

        var result = LinearTime.AssertLinear("lines of a paragraph of many items", 100_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }
}
