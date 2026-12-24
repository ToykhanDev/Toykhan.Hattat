using System.Buffers.Binary;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// A paragraph as it comes out of ShapedParagraph.Shape: the items, each shaped, with the clusters, the advances in 1/64 of a
/// point and the metrics of the lines. What the shaper must give is taken from HarfBuzz itself (RawShaping), from the character
/// maps of the fonts and from the font tables, which the tests read, and not from the code under test.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class ShapedParagraphTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const string ArabicFamily = TestCollections.ArabicFamily;
    private const double Size = 12;

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static ShapedParagraph Shape(
        FontCollection fonts,
        string text,
        List<HattatWarning>? warnings = null,
        string family = Latin,
        TextDirection direction = TextDirection.Auto,
        MissingGlyphBehavior missing = MissingGlyphBehavior.WarnAndUsePlaceholder,
        string? language = null,
        int weight = 400,
        double size = Size)
    {
        var style = new TextStyle { FontFamily = family, Size = size, Weight = weight, Language = language };
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, direction, fonts.Matcher, missing, warnings ?? []);
        AssertInvariants(text, paragraph);
        return paragraph;
    }

    // The UTF-16 index of every position in the UTF-8 text that is the start of a character, worked out here from the text.
    private static Dictionary<int, int> ByteToUtf16(string shaped)
    {
        var map = new Dictionary<int, int>();
        var bytes = 0;
        var index = 0;
        foreach (var rune in shaped.EnumerateRunes())
        {
            map[bytes] = index;
            bytes += rune.Utf8SequenceLength;
            index += rune.Utf16SequenceLength;
        }

        map[bytes] = index;
        return map;
    }

    // What holds for any paragraph: the items cover it; the clusters of an item are the start of every group of glyphs that
    // stand for the same characters, in the order of the text, each at the start of a character (never inside a surrogate
    // pair); each cluster has the sum of the advances of its glyphs and is unsafe to break if any of its glyphs is; the advance
    // of an item is the sum of those of its clusters.
    private static void AssertInvariants(string text, ShapedParagraph paragraph)
    {
        Assert.Equal(0, paragraph.Start);
        Assert.Equal(text.Length, paragraph.Length);
        var position = 0;
        foreach (var shaped in paragraph.Items)
        {
            var item = shaped.Item;
            var run = shaped.Run;
            Assert.Equal(position, item.Start);
            Assert.True(item.Length > 0);
            position += item.Length;

            Assert.Equal((item.Level & 1) == 1 ? RunDirection.RightToLeft : RunDirection.LeftToRight, run.Direction);
            Assert.Equal(run.GlyphIds.Length, run.AdvancesFixed.Length);
            Assert.Equal(run.GlyphIds.Length, run.UnsafeToBreak.Length);
            Assert.Equal(run.GlyphIds.Length, run.X.Length);
            Assert.Equal(run.GlyphIds.Length, run.Clusters.Length);

            var copy = Encoding.UTF8.GetString(run.Utf8Text);
            Assert.Equal(item.Length, copy.Length);
            var map = ByteToUtf16(copy);

            // The clusters of the glyphs, as UTF-16 indices in the paragraph; the first cluster is at the start of the item.
            var starts = new SortedSet<int> { item.Start };
            foreach (var cluster in run.Clusters)
            {
                Assert.True(map.TryGetValue((int)cluster, out var index), $"The cluster {cluster} is not the start of a character.");
                starts.Add(item.Start + index);
            }

            Assert.Equal(starts.ToArray(), shaped.ClusterStarts);
            Assert.Equal(shaped.ClusterStarts.Length, shaped.ClusterAdvancesFixed.Length);
            Assert.Equal(shaped.ClusterStarts.Length, shaped.UnsafeToBreak.Length);
            Assert.All(shaped.ClusterStarts, start =>
            {
                Assert.InRange(start, item.Start, item.Start + item.Length - 1);
                Assert.False(char.IsLowSurrogate(text[start]) && start > 0 && char.IsHighSurrogate(text[start - 1]), $"A cluster starts inside a surrogate pair at {start}.");
            });

            var advances = new long[shaped.ClusterStarts.Length];
            var unsafeToBreak = new bool[shaped.ClusterStarts.Length];
            for (var glyph = 0; glyph < run.GlyphIds.Length; glyph++)
            {
                var cluster = Array.BinarySearch(shaped.ClusterStarts, item.Start + map[(int)run.Clusters[glyph]]);
                advances[cluster] += run.AdvancesFixed[glyph];
                unsafeToBreak[cluster] |= run.UnsafeToBreak[glyph];
            }

            Assert.Equal(advances, shaped.ClusterAdvancesFixed.Select(advance => (long)advance));
            Assert.Equal(unsafeToBreak, shaped.UnsafeToBreak);
            Assert.Equal(advances.Sum(), shaped.AdvanceFixed);
        }

        Assert.Equal(text.Length, position);
    }

    // The advance of every cluster of the paragraph, in the order of the text.
    private static (int Start, int Advance)[] Clusters(ShapedParagraph paragraph) =>
        paragraph.Items.SelectMany(shaped => shaped.ClusterStarts.Zip(shaped.ClusterAdvancesFixed)).OrderBy(pair => pair.First).ToArray();

    private static string Family(FontFace face) => FontMetadataReader.Read(face).Family;

    // ---- missing characters --------------------------------------------------------------------------------------------------

    [Fact]
    public void Missing_character_throws_when_asked()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var exception = Assert.Throws<HattatFontException>(() => Shape(fonts, "A中B", missing: MissingGlyphBehavior.ThrowException));

        Assert.Contains("U+4E2D", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_is_thrown_when_no_character_is_missing()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, TestText.MixedParagraph + "\n", missing: MissingGlyphBehavior.ThrowException);

        Assert.True(paragraph.Items.Count >= 3);
    }

    [Fact]
    public void The_first_missing_character_is_the_one_in_the_message()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var exception = Assert.Throws<HattatFontException>(() => Shape(fonts, "a文中", missing: MissingGlyphBehavior.ThrowException));

        Assert.Contains("U+6587", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("U+4E2D", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_character_warns_once_per_code_point()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "中中文", warnings);

        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, warning => Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind));
        Assert.Contains("U+4E2D", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("U+6587", warnings[1].Message, StringComparison.Ordinal);

        // Three clusters, each of the glyph 0 of the font asked for.
        var item = Assert.Single(paragraph.Items);
        Assert.Equal(new[] { 0, 1, 2 }, item.ClusterStarts);
        Assert.Equal(new ushort[] { 0, 0, 0 }, item.Run.GlyphIds);
        Assert.Equal(Latin, Family(item.Run.Face));
        Assert.All(item.ClusterAdvancesFixed, advance => Assert.True(advance > 0));
    }

    // The same character in two places, in items that are apart: one warning.
    [Fact]
    public void A_missing_character_is_reported_once_in_the_paragraph()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");
        var warnings = new List<HattatWarning>();

        Shape(fonts, "中a中b中", warnings);

        Assert.Equal(HattatWarningKind.MissingGlyph, Assert.Single(warnings).Kind);
    }

    // A mark that the font of its letter lacks is missing in that font: the placeholder is that font's, not that of the font asked for.
    [Fact]
    public void A_mark_that_the_fallback_font_of_its_letter_lacks_has_the_placeholder_of_that_font()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        // Noto Sans Arabic, which is asked for, has no 'a' and has the fatha; Noto Sans has the 'a' and not the fatha.
        var run = Assert.Single(Shape(fonts, "a\u064E", warnings, family: ArabicFamily).Items).Run;

        Assert.Equal(Latin, Family(run.Face));
        Assert.Contains((ushort)0, run.GlyphIds);
        Assert.Contains($"the placeholder glyph of '{Latin}' is used", Assert.Single(warnings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Silent_placeholder_adds_no_warning()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "中中文", warnings, missing: MissingGlyphBehavior.UsePlaceholderSilently);

        Assert.Empty(warnings);
        Assert.Equal(new ushort[] { 0, 0, 0 }, Assert.Single(paragraph.Items).Run.GlyphIds);
    }

    // The placeholder is the glyph 0 of the font that was asked for, which is the first of the chain if the family is not there.
    [Fact]
    public void The_placeholder_is_the_one_of_the_font_that_was_asked_for()
    {
        using var fonts = TestCollections.LatinArabic();

        var asked = Assert.Single(Shape(fonts, "中", family: ArabicFamily).Items);

        Assert.Equal(ArabicFamily, Family(asked.Run.Face));
        Assert.Equal(0, asked.Run.GlyphIds[0]);
        // Its advance is that of the glyph 0 of Noto Sans Arabic, which is read from the font here and not from the shaper.
        using var face = TestFonts.Arabic();
        var expected = RawShaping.Shape(face, "中", rightToLeft: false).Single().XAdvance;
        Assert.Equal(RawShaping.ToFixed(expected, Size, face.UnitsPerEm), asked.AdvanceFixed);
    }

    // A character that no font has but whose neighbours are in a font: items of the font, the placeholder in the font asked for.
    [Fact]
    public void A_missing_character_between_letters_is_shaped_in_the_font_asked_for()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, "a中b");

        Assert.Equal(3, paragraph.Items.Count);
        Assert.All(paragraph.Items, shaped => Assert.Equal(Latin, Family(shaped.Run.Face)));
        Assert.Equal(new ushort[] { 0 }, paragraph.Items[1].Run.GlyphIds);
        Assert.Null(paragraph.Items[1].Item.Face);
    }

    [Fact]
    public void A_mark_that_the_font_of_its_base_lacks_is_reported_as_missing()
    {
        // 'a' is in Noto Sans only and the fatha in Noto Sans Arabic only: no font has the cluster, and it is in the first that has
        // its base. The fatha has no glyph there.
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "a\u064E", warnings);

        var item = Assert.Single(paragraph.Items);
        Assert.Equal(Latin, Family(item.Run.Face));
        Assert.Equal(HattatWarningKind.MissingGlyph, Assert.Single(warnings).Kind);
        Assert.Contains("U+064E", warnings[0].Message, StringComparison.Ordinal);
        Assert.Single(item.ClusterStarts); // the mark goes with its base

        var exception = Assert.Throws<HattatFontException>(() => Shape(fonts, "a\u064E", missing: MissingGlyphBehavior.ThrowException));
        Assert.Contains("U+064E", exception.Message, StringComparison.Ordinal);
    }

    // A character that is drawn although it is of the category of the format characters is not silently dropped.
    [Fact]
    public void A_format_character_that_is_drawn_and_has_no_glyph_is_reported()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");
        var warnings = new List<HattatWarning>();

        Shape(fonts, "a\u0600b", warnings);

        Assert.Equal(HattatWarningKind.MissingGlyph, Assert.Single(warnings).Kind);
        Assert.Contains("U+0600", warnings[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_format_character_that_is_drawn_is_drawn_when_a_font_has_it()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "\u0600١", warnings);

        Assert.Empty(warnings);
        Assert.All(paragraph.Items, shaped => Assert.DoesNotContain((ushort)0, shaped.Run.GlyphIds));
    }

    // ---- characters that are not drawn ---------------------------------------------------------------------------------------

    [Fact]
    public void Tab_is_shaped_as_a_space()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var withTab = Shape(fonts, "a\tb", warnings);
        var withSpace = Shape(fonts, "a b");

        Assert.Empty(warnings);
        Assert.Equal(Clusters(withSpace), Clusters(withTab));
        var space = Clusters(withTab)[1];
        Assert.Equal(1, space.Start);
        Assert.True(space.Advance > 0);
        Assert.Equal("a b", Encoding.UTF8.GetString(Assert.Single(withTab.Items).Run.Utf8Text)); // the text of the paragraph is not changed: this is the copy that is shaped
        Assert.Equal(withSpace.Items[0].Run.GlyphIds, withTab.Items[0].Run.GlyphIds);
    }

    [Fact]
    public void Control_and_format_characters_are_invisible()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();
        const string text = "a\u0000b\u200Bc\uFEFFd\u202Ee";
        using var face = TestFonts.Latin();
        Assert.True(face.TryGetGlyph(' ', out var space));

        var paragraph = Shape(fonts, text, warnings);

        Assert.Empty(warnings);

        // Nine clusters, one for each character; the NUL (1), the zero width space (3), the byte order mark (5) and the override
        // (7) have no advance, and the letters have.
        var clusters = Clusters(paragraph);
        Assert.Equal(Enumerable.Range(0, 9), clusters.Select(cluster => cluster.Start));
        foreach (var (start, advance) in clusters)
        {
            Assert.Equal(start is 1 or 3 or 5 or 7, advance == 0);
        }

        // Not one glyph is the placeholder or draws anything: the four invisible characters have the glyph of the space.
        var glyphs = paragraph.Items.SelectMany(shaped => shaped.Run.GlyphIds).ToArray();
        Assert.Equal(9, glyphs.Length);
        Assert.DoesNotContain((ushort)0, glyphs);
        Assert.Equal(4, glyphs.Count(glyph => glyph == space));
        Assert.DoesNotContain((byte)0, paragraph.Items.SelectMany(shaped => shaped.Run.Utf8Text));
    }

    // The character that ends a paragraph or a line is part of the paragraph that the code which splits a text hands over, and has no advance.
    [Theory]
    [InlineData("abc\n")]
    [InlineData("abc\r\n")]
    [InlineData("abc\u2029")]
    [InlineData("abc\u2028")]
    [InlineData("abc\u0085")]
    [InlineData("abc\u000B")]
    [InlineData("abc\u000C")]
    public void A_line_end_has_no_width(string text)
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, text, warnings);
        var plain = Shape(fonts, "abc");

        Assert.Empty(warnings);
        Assert.Equal(Assert.Single(plain.Items).AdvanceFixed, Assert.Single(paragraph.Items).AdvanceFixed);
        Assert.Equal(text.Length, Clusters(paragraph).Length); // a cluster for each character
    }

    // The zero width non-joiner keeps the letters around it apart, the joiner joins them: the shaper is given both, and
    // hides them (the glyph of a joiner has no advance).
    [Fact]
    public void The_joiners_are_given_to_the_shaper()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Arabic();
        var joined = RawShaping.Shape(face, "بب", rightToLeft: true);
        var alone = RawShaping.Shape(face, "ب", rightToLeft: true);
        Assert.NotEqual(alone.Select(glyph => glyph.Id), joined.Select(glyph => glyph.Id).Take(alone.Length)); // joined letters have other glyphs

        var apart = Assert.Single(Shape(fonts, "ب\u200Cب").Items).Run.GlyphIds;
        var together = Assert.Single(Shape(fonts, "ب\u200Dب").Items).Run.GlyphIds;
        var space = RawShaping.Nominal(face, ' ');

        // With the non-joiner: the glyphs of the letter alone, twice, and the glyph of the space between. With the joiner:
        // the glyphs of the joined letters and the glyph of the space.
        var aloneIds = alone.Select(glyph => (ushort)glyph.Id).ToArray();
        Assert.Equal(aloneIds.Concat(new[] { (ushort)space }).Concat(aloneIds), apart);
        Assert.Equal(joined.Select(glyph => (ushort)glyph.Id).Take(2).Concat(new[] { (ushort)space }).Concat(joined.Select(glyph => (ushort)glyph.Id).Skip(2)), together);
    }

    // The characters that are not drawn are transparent for the joining of the letters: an Arabic word with one of them inside
    // has the same forms of its letters as the word has without it (HarfBuzz hides the zero width space, the directional marks and
    // the soft hyphen itself; the controls are given to it as the zero width space). The left-to-right mark is not among them:
    // it is a strong left-to-right character, which makes it a run of its own in Arabic text (see the test after this one).
    [Theory]
    [InlineData(0x200B)]
    [InlineData(0x200F)]
    [InlineData(0x061C)]
    [InlineData(0x00AD)]
    [InlineData(0x2060)]
    [InlineData(0x0001)]
    [InlineData(0x0000)]
    [InlineData(0x2028)]
    public void An_invisible_character_does_not_break_the_joining_of_the_letters_around_it(int codePoint)
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Arabic();
        var joined = RawShaping.Shape(face, "\u0628\u0628", rightToLeft: true).Select(glyph => (ushort)glyph.Id).ToArray();
        var space = (ushort)RawShaping.Nominal(face, ' ');
        Assert.Equal(4, joined.Length);

        var item = Assert.Single(Shape(fonts, "\u0628" + char.ConvertFromUtf32(codePoint) + "\u0628").Items);

        // Visual order: the second letter, the character, the first letter.
        Assert.Equal(new[] { joined[0], joined[1], space, joined[2], joined[3] }, item.Run.GlyphIds);
        Assert.Equal(new[] { 0, 1, 2 }, item.ClusterStarts);
    }

    // In right-to-left text a left-to-right mark has the level 2, and so it is an item of its own, which is shaped on its own: it
    // takes no room, and the letters around it are in items that are shaped one at a time.
    [Fact]
    public void A_left_to_right_mark_in_right_to_left_text_is_an_item_of_its_own()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, "\u0628\u200E\u0628");

        Assert.Equal(new[] { 1, 2, 1 }, paragraph.Items.Select(shaped => (int)shaped.Item.Level));
        Assert.Null(paragraph.Items[1].Item.Face);
        Assert.Equal(0, paragraph.Items[1].AdvanceFixed);
    }

    [Fact]
    public void A_collection_that_has_been_disposed_is_refused()
    {
        var fonts = TestCollections.LatinArabic();
        var matcher = fonts.Matcher;
        fonts.Dispose();
        var style = new TextStyle { FontFamily = Latin, Size = Size };

        Assert.Throws<ObjectDisposedException>(() => ShapedParagraph.Shape("Hello", 0, 5, style, TextDirection.Auto, matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, []));
    }

    [Fact]
    public void Unpaired_surrogate_is_a_placeholder()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "a\uD800b", warnings);

        Assert.Equal(new[] { 0, 1, 2 }, Clusters(paragraph).Select(cluster => cluster.Start));
        Assert.Equal(HattatWarningKind.MissingGlyph, Assert.Single(warnings).Kind);
        Assert.Contains("U+D800", warnings[0].Message, StringComparison.Ordinal);
        Assert.All(Clusters(paragraph), cluster => Assert.True(cluster.Advance > 0));
        // The text of the glyph run has U+FFFD for it, and no byte of an invalid sequence.
        var texts = paragraph.Items.Select(shaped => Encoding.UTF8.GetString(shaped.Run.Utf8Text)).ToArray();
        Assert.Equal("a\uFFFDb", string.Concat(texts));
    }

    [Fact]
    public void Each_unpaired_surrogate_is_reported_once()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        Shape(fonts, "𐀀 \uDC00x𐀀\uDC00", warnings);

        // A valid pair is a character (U+10000, which Noto Sans does not have); the low surrogate alone is U+DC00.
        Assert.Equal(2, warnings.Count);
        Assert.Contains("U+10000", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains("U+DC00", warnings[1].Message, StringComparison.Ordinal);

        var exception = Assert.Throws<HattatFontException>(() => Shape(fonts, "x\uD800", missing: MissingGlyphBehavior.ThrowException));
        Assert.Contains("U+D800", exception.Message, StringComparison.Ordinal);
    }

    // A character beyond the plane 0 is one character, of two code units: one cluster, and the next one starts after both.
    [Fact]
    public void A_supplementary_character_is_one_cluster_of_two_code_units()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, "a\U0001F600bé中");

        Assert.Equal(new[] { 0, 1, 3, 4, 5 }, Clusters(paragraph).Select(cluster => cluster.Start));
    }

    // ---- fonts and warnings ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Weight_substitution_warns_once()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf");
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "Hello world, hello again", warnings, weight: 600);

        Assert.Equal(HattatWarningKind.FontWeightSubstituted, Assert.Single(warnings).Kind);
        Assert.Equal(700, FontMetadataReader.Read(Assert.Single(paragraph.Items).Run.Face).Weight);
    }

    [Fact]
    public void Unknown_family_uses_fallback_and_warns()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var paragraph = Shape(fonts, "Hello", warnings, family: "Nope");

        Assert.Equal(HattatWarningKind.FontFamilyNotFound, Assert.Single(warnings).Kind);
        var item = Assert.Single(paragraph.Items);
        Assert.Equal(Latin, Family(item.Run.Face)); // the first family of the chain
        Assert.Same(fonts.Matcher.Match(Latin, 400, false, out _), item.Run.Face);
    }

    [Fact]
    public void An_unknown_family_without_a_chain_fails_before_anything_is_shaped()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var exception = Assert.Throws<HattatFontException>(() => Shape(fonts, "Hello", family: "Nope"));
        Assert.Contains("Nope", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_variable_font_warns_once()
    {
        using var fonts = TestCollections.Of("HattatTestVariable.ttf");
        var warnings = new List<HattatWarning>();

        Shape(fonts, "Hello world, hello again", warnings);

        Assert.Equal(HattatWarningKind.VariableFontDefaultInstance, Assert.Single(warnings).Kind);
    }

    // A font is reported (for its weight, or as a variable font) when it draws some of the text. When the text is empty, or has nothing
    // that is drawn (a line feed, a directional mark, a zero width space), no font draws it: the font that the style asks for, which
    // gives the line its height, is not reported.
    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("‎​")]
    public void A_text_that_no_font_draws_reports_no_weight_and_no_variable_font(string text)
    {
        using var substitute = TestCollections.LatinArabic();
        using var variable = TestCollections.Of("HattatTestVariable.ttf");
        var warnings = new List<HattatWarning>();

        Shape(substitute, text, warnings, weight: 700);
        Shape(variable, text, warnings);

        Assert.Empty(warnings);
    }

    // A character that no font has is drawn as the placeholder of the font that the style asks for and is reported as missing: that does
    // not make the font one that draws the text, so its weight is not reported as well.
    [Fact]
    public void A_character_that_no_font_has_is_reported_as_missing_and_not_as_a_substituted_weight()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        Shape(fonts, "中", warnings, weight: 700);

        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind);
        Assert.Contains("U+4E2D", warning.Message, StringComparison.Ordinal);
    }

    // The language reaches HarfBuzz: with Romanian text the font's localized forms are used (Noto Sans has the s and the t with a
    // comma below for it, in place of the ones with a cedilla), and with no language, an empty one, one of white space, and a
    // language that the font has no forms for (Turkish) the glyphs of the character map. Which glyphs are the right ones is read
    // from the character map of the font: U+0219 and U+021B for U+015F and U+0163.
    [Fact]
    public void Language_changes_shaping_when_the_font_supports_it()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var cedilla = new[] { (ushort)RawShaping.Nominal(face, 0x015F), (ushort)RawShaping.Nominal(face, 0x0163) };
        var comma = new[] { (ushort)RawShaping.Nominal(face, 0x0219), (ushort)RawShaping.Nominal(face, 0x021B) };
        Assert.NotEqual(cedilla, comma);

        ushort[] GlyphsFor(string? language) => Assert.Single(Shape(fonts, "şţ", language: language).Items).Run.GlyphIds;

        Assert.Equal(comma, GlyphsFor("ro"));
        Assert.Equal(comma, GlyphsFor("ro-RO"));
        Assert.Equal(cedilla, GlyphsFor(null));
        Assert.Equal(cedilla, GlyphsFor(string.Empty));
        Assert.Equal(cedilla, GlyphsFor("   "));
        Assert.Equal(cedilla, GlyphsFor("und"));
        Assert.Equal(cedilla, GlyphsFor("tr")); // Noto Sans has no forms for Turkish: the result is the same as for no language
        Assert.Equal(cedilla, GlyphsFor("de"));
    }

    // ---- clusters ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Cluster_advances_sum_to_run_advance()
    {
        using var fonts = TestCollections.LatinArabicCjk();

        foreach (var text in new[] { TestText.Turkish, TestText.ArabicNoLigature, TestText.MixedParagraph, TestText.CjkParagraph })
        {
            var paragraph = Shape(fonts, text);

            foreach (var shaped in paragraph.Items)
            {
                Assert.Equal(shaped.ClusterAdvancesFixed.Sum(), shaped.AdvanceFixed);
                Assert.Equal(shaped.Run.AdvancesFixed.Sum(), shaped.AdvanceFixed);
                for (var i = 1; i < shaped.ClusterStarts.Length; i++)
                {
                    Assert.True(shaped.ClusterStarts[i] > shaped.ClusterStarts[i - 1], $"{text}: the clusters are not in ascending order.");
                }

                Assert.True(shaped.ClusterStarts[^1] < shaped.Item.Start + shaped.Item.Length);
            }
        }
    }

    // The advances of the glyphs are what HarfBuzz gives in font units, as 1/64 point: the sum of the advances of the glyphs
    // of Latin text at 12 point is worked out here from the advances of HarfBuzz.
    [Fact]
    public void The_advance_of_an_item_is_the_sum_of_the_rounded_advances_of_its_glyphs()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var text = "Book Corner 24.300 pp";

        var item = Assert.Single(Shape(fonts, text).Items);

        var expected = RawShaping.Shape(face, text, rightToLeft: false).Select(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm)).ToArray();
        Assert.Equal(expected, item.Run.AdvancesFixed);
        Assert.Equal(expected.Sum(), item.AdvanceFixed);
        Assert.Equal(text.Length, item.ClusterStarts.Length);
    }

    // Ligatures and marks: HarfBuzz joins "ffi" into one glyph (Noto Sans has the ligature), which is one cluster of three
    // characters, and e with a combining acute is one glyph and one cluster of two characters.
    [Fact]
    public void A_ligature_and_a_mark_are_one_cluster()
    {
        using var fonts = TestCollections.LatinArabic();

        var office = Assert.Single(Shape(fonts, "office").Items);
        var acute = Assert.Single(Shape(fonts, "e\u0301x").Items);

        Assert.Equal(new[] { 0, 1, 4, 5 }, office.ClusterStarts); // o, ffi, c, e
        Assert.Equal(4, office.Run.GlyphIds.Length);
        Assert.Equal(new[] { 0, 2 }, acute.ClusterStarts);
    }

    // Arabic is shaped from right to left: the glyphs are in visual order and their clusters go down, while the clusters of the
    // item are in the order of the text.
    [Fact]
    public void The_clusters_of_a_right_to_left_item_are_in_the_order_of_the_text()
    {
        using var fonts = TestCollections.LatinArabic();

        var item = Assert.Single(Shape(fonts, TestText.ArabicNoLigature).Items);

        Assert.Equal(RunDirection.RightToLeft, item.Run.Direction);
        Assert.Equal(item.Run.Clusters.OrderByDescending(cluster => cluster), item.Run.Clusters);
        Assert.Equal(item.ClusterStarts.OrderBy(start => start), item.ClusterStarts);
        Assert.Equal(0, item.ClusterStarts[0]);
    }

    // Breaking between two joined letters needs both shaped again; between the words it does not. HarfBuzz says so for the
    // glyphs, and a cluster is unsafe if one of its glyphs is.
    [Fact]
    public void Unsafe_to_break_marks_the_clusters_where_a_break_changes_the_shaping()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Arabic();

        var joined = Assert.Single(Shape(fonts, "بب").Items);
        var latin = Assert.Single(Shape(fonts, "Hello").Items);

        var raw = RawShaping.Shape(face, "بب", rightToLeft: true);
        Assert.Contains(raw, glyph => glyph.UnsafeToBreak); // HarfBuzz marks the second letter
        Assert.Equal(new[] { false, true }, joined.UnsafeToBreak);
        Assert.All(latin.UnsafeToBreak, flag => Assert.False(flag));
    }

    // ---- bidirectional mirroring ---------------------------------------------------------------------------------------------------

    // The brackets in an item of the odd level are mirrored by HarfBuzz when it is given the right to left direction: the
    // glyph of the opening bracket is the one that the character map has for the closing one, and the other way round. In a left
    // to right paragraph they are not.
    [Fact]
    public void Mirrored_bracket_in_rtl_run()
    {
        using var fonts = TestCollections.LatinArabic();
        using var face = TestFonts.Latin();
        var opening = (ushort)RawShaping.Nominal(face, '(');
        var closing = (ushort)RawShaping.Nominal(face, ')');
        Assert.NotEqual(opening, closing);

        var rtl = Shape(fonts, "ب (a) ج");

        // The opening bracket is the item of index 2, the closing bracket starts the item at 4 ('a' at 3 is of level 2).
        var openingItem = Assert.Single(rtl.Items, shaped => shaped.Item.Start == 2);
        Assert.Equal(1, openingItem.Item.Level);
        Assert.Equal(new[] { closing }, openingItem.Run.GlyphIds); // the glyph of ')' for the character '('
        var closingItem = Assert.Single(rtl.Items, shaped => shaped.Item.Start == 4);
        Assert.Equal(1, closingItem.Item.Level);
        var closingGlyph = closingItem.Run.GlyphIds[Array.IndexOf(closingItem.Run.Clusters, 0u)];
        Assert.Equal(opening, closingGlyph); // the glyph of '(' for the character ')'

        var ltr = Shape(fonts, "a (b) c");
        var ltrOpening = Assert.Single(ltr.Items);
        Assert.Equal(new[] { opening, closing }, new[] { ltrOpening.Run.GlyphIds[2], ltrOpening.Run.GlyphIds[4] });
    }

    // ---- metrics ---------------------------------------------------------------------------------------------------------------------

    // The vertical metrics of a font as the tables give them: the horizontal header, which the fonts here have the same
    // values in as the typographic metrics of the OS/2 table that they ask to be used. At 12 point, 1/64 point.
    private static (int Ascent, int Descent, int LineGap) MetricsOf(string file)
    {
        var bytes = TestFonts.Bytes(file);
        var head = TestFonts.TableRange(bytes, "head").Offset;
        var unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(head + 18));
        var hhea = TestFonts.TableRange(bytes, "hhea").Offset;
        int ascender = BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(hhea + 4));
        int descender = BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(hhea + 6));
        int lineGap = BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(hhea + 8));
        return (RawShaping.ToFixed(ascender, Size, unitsPerEm), RawShaping.ToFixed(-descender, Size, unitsPerEm), RawShaping.ToFixed(lineGap, Size, unitsPerEm));
    }

    [Fact]
    public void The_metrics_are_those_of_the_font_that_is_used()
    {
        using var fonts = TestCollections.LatinArabic();
        var latin = MetricsOf("NotoSans-Regular.ttf");
        var arabic = MetricsOf("NotoSansArabic-Regular.ttf");
        Assert.NotEqual(latin, arabic);
        Assert.Equal((821, 225, 0), latin); // 1069, 293 and 0 font units of 1000 to the em at 12 point

        var paragraph = Shape(fonts, "Hello");
        var arabicParagraph = Shape(fonts, "ناشر");

        Assert.Equal(latin, (paragraph.AscentFixed, paragraph.DescentFixed, paragraph.LineGapFixed));
        Assert.Equal(arabic, (arabicParagraph.AscentFixed, arabicParagraph.DescentFixed, arabicParagraph.LineGapFixed));
    }

    // Each of the three is the largest of the fonts that the paragraph uses, on its own.
    [Fact]
    public void The_metrics_are_the_largest_of_the_fonts_that_are_used()
    {
        using var fonts = TestCollections.LatinArabic();
        var latin = MetricsOf("NotoSans-Regular.ttf");
        var arabic = MetricsOf("NotoSansArabic-Regular.ttf");

        var paragraph = Shape(fonts, TestText.MixedParagraph);

        Assert.Equal(
            (Math.Max(latin.Ascent, arabic.Ascent), Math.Max(latin.Descent, arabic.Descent), Math.Max(latin.LineGap, arabic.LineGap)),
            (paragraph.AscentFixed, paragraph.DescentFixed, paragraph.LineGapFixed));
        Assert.Equal(arabic, (paragraph.AscentFixed, paragraph.DescentFixed, paragraph.LineGapFixed)); // it is the Arabic one that is larger in all three here
    }

    // The metrics scale with the size, and are worked out by the rounding of Fixed (a half away from zero).
    [Theory]
    [InlineData(8.5)]
    [InlineData(12)]
    [InlineData(33.3)]
    [InlineData(100)]
    public void The_metrics_follow_the_size(double size)
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, "Hello", size: size);

        Assert.Equal(RawShaping.ToFixed(1069, size, 1000), paragraph.AscentFixed);
        Assert.Equal(RawShaping.ToFixed(293, size, 1000), paragraph.DescentFixed);
        Assert.Equal(0, paragraph.LineGapFixed);
    }

    [Fact]
    public void An_empty_paragraph_has_the_metrics_of_the_font_asked_for()
    {
        using var fonts = TestCollections.LatinArabic();
        var latin = MetricsOf("NotoSans-Regular.ttf");
        var arabic = MetricsOf("NotoSansArabic-Regular.ttf");

        var empty = Shape(fonts, string.Empty);
        var emptyArabic = Shape(fonts, string.Empty, family: ArabicFamily);
        var onlyALineEnd = Shape(fonts, "\n");

        Assert.Empty(empty.Items);
        Assert.Equal(latin, (empty.AscentFixed, empty.DescentFixed, empty.LineGapFixed));
        Assert.Equal(arabic, (emptyArabic.AscentFixed, emptyArabic.DescentFixed, emptyArabic.LineGapFixed));
        Assert.Equal(latin, (onlyALineEnd.AscentFixed, onlyALineEnd.DescentFixed, onlyALineEnd.LineGapFixed));
        Assert.Equal(0, onlyALineEnd.Items.Sum(shaped => shaped.AdvanceFixed));
    }

    // A font without usable vertical metrics (the table has zeros and the OS/2 table says not to use its typographic ones)
    // gives a line that has a height: 0.8 and 0.2 of the em.
    [Fact]
    public void A_font_without_vertical_metrics_gets_default_ones()
    {
        var bytes = TestFonts.Bytes("NotoSans-Regular.ttf");
        var hhea = TestFonts.TableRange(bytes, "hhea").Offset;
        bytes.AsSpan(hhea + 4, 6).Clear(); // ascender, descender, line gap
        var os2 = TestFonts.TableRange(bytes, "OS/2").Offset;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(os2 + 62), (ushort)(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(os2 + 62)) & ~0x80)); // USE_TYPO_METRICS off
        bytes.AsSpan(os2 + 68, 10).Clear(); // the typographic ascender, descender and line gap, and the ascent and descent of Windows
        using var fonts = new FontCollection();
        fonts.Add(bytes);

        var paragraph = Shape(fonts, "Hello");

        Assert.Equal(RawShaping.ToFixed(800, Size, 1000), paragraph.AscentFixed);
        Assert.Equal(RawShaping.ToFixed(200, Size, 1000), paragraph.DescentFixed);
        Assert.Equal(0, paragraph.LineGapFixed);
    }

    // ---- the paragraph ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_bidirectional_result_of_the_paragraph_is_given()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(0, Shape(fonts, TestText.MixedParagraph).Bidi.ParagraphLevel);
        Assert.Equal(1, Shape(fonts, TestText.RtlParagraph).Bidi.ParagraphLevel);
        Assert.Equal(1, Shape(fonts, "abc", direction: TextDirection.RightToLeft).Bidi.ParagraphLevel);
        Assert.Equal(TestText.RtlParagraph.Length, Shape(fonts, TestText.RtlParagraph).Bidi.Levels.Length);
    }

    // A paragraph is a range of a longer text: everything is counted from its start, and nothing before or after it counts.
    [Fact]
    public void A_range_of_a_text_is_shaped_as_the_text_alone_is()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = Size };
        var text = "xxبب" + TestText.MixedParagraph + "ب yy";
        var whole = Shape(fonts, TestText.MixedParagraph);

        var range = ShapedParagraph.Shape(text, 4, TestText.MixedParagraph.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, []);

        Assert.Equal(4, range.Start);
        Assert.Equal(TestText.MixedParagraph.Length, range.Length);
        Assert.Equal(whole.Items.Count, range.Items.Count);
        for (var i = 0; i < whole.Items.Count; i++)
        {
            Assert.Equal(whole.Items[i].Item, range.Items[i].Item);
            Assert.Equal(whole.Items[i].Run.GlyphIds, range.Items[i].Run.GlyphIds);
            Assert.Equal(whole.Items[i].ClusterStarts, range.Items[i].ClusterStarts);
            Assert.Equal(whole.Items[i].ClusterAdvancesFixed, range.Items[i].ClusterAdvancesFixed);
        }

        Assert.Equal((whole.AscentFixed, whole.DescentFixed, whole.LineGapFixed), (range.AscentFixed, range.DescentFixed, range.LineGapFixed));
    }

    [Fact]
    public void Shaped_items_keep_the_item_they_come_from_and_the_font_in_the_run()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, TestText.MixedParagraph);

        OrdinalAssert.Equal(
            new[] { Latin, ArabicFamily, Latin },
            paragraph.Items.Select(shaped => Family(shaped.Run.Face)).ToArray());
        Assert.All(paragraph.Items, shaped => Assert.Equal((float)Size, shaped.Run.SizePt));
        Assert.Equal(new[] { 0, 10, 20 }, paragraph.Items.Select(shaped => shaped.Item.Start).ToArray());
    }

    // Every item is what HarfBuzz gives for its text, shaped alone with the direction of the level of the item and the script
    // of the item (the script is left to HarfBuzz for an item that has none of its own): the glyphs, their advances in 1/64 of
    // a point and which of them are unsafe to break. The text that HarfBuzz is given is the one in the glyph run.
    [Fact]
    public void Every_item_is_what_HarfBuzz_gives_for_its_text()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var texts = new[] { TestText.Turkish, TestText.ArabicNoLigature, TestText.ArabicLamAlef, TestText.MixedParagraph, TestText.RtlParagraph, TestText.CjkParagraph, TestText.LongToken, "e\u0301 office \u0634\u064E 12" };
        var items = 0;

        foreach (var text in texts)
        {
            foreach (var shaped in Shape(fonts, text).Items)
            {
                var copy = Encoding.UTF8.GetString(shaped.Run.Utf8Text);
                var script = shaped.Item.Script is UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown
                    ? (uint?)null
                    : UnicodeProperties.ToHarfBuzzScript(shaped.Item.Script);

                var raw = RawShaping.Shape(shaped.Run.Face, copy, (shaped.Item.Level & 1) == 1, script: script);

                var label = $"{text}: item at {shaped.Item.Start}";
                Assert.True(raw.Select(glyph => (ushort)glyph.Id).SequenceEqual(shaped.Run.GlyphIds), label + ": glyphs");
                Assert.True(raw.Select(glyph => glyph.Cluster).SequenceEqual(shaped.Run.Clusters), label + ": clusters");
                Assert.True(raw.Select(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, shaped.Run.Face.UnitsPerEm)).SequenceEqual(shaped.Run.AdvancesFixed), label + ": advances");
                Assert.True(raw.Select(glyph => glyph.UnsafeToBreak).SequenceEqual(shaped.Run.UnsafeToBreak), label + ": unsafe to break");
                items++;
            }
        }

        Assert.True(items >= 12, $"Only {items} items were compared.");
    }

    // The numbers of the digit item are shaped left to right, although the text around them is right to left.
    [Fact]
    public void The_digits_in_right_to_left_text_are_an_item_that_runs_from_left_to_right()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, TestText.RtlParagraph);

        var digits = Assert.Single(paragraph.Items, shaped => shaped.Item.Level == 2);
        Assert.Equal(RunDirection.LeftToRight, digits.Run.Direction);
        Assert.Equal(new[] { 12, 13, 14, 15 }, digits.ClusterStarts);
        Assert.Equal(new[] { 0u, 1u, 2u, 3u }, digits.Run.Clusters); // ascending: from left to right
    }

    // ---- arguments ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_arguments_are_checked()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = Size };
        var matcher = fonts.Matcher;
        const MissingGlyphBehavior Warn = MissingGlyphBehavior.WarnAndUsePlaceholder;

        Assert.Throws<ArgumentNullException>(() => ShapedParagraph.Shape(null!, 0, 0, style, TextDirection.Auto, matcher, Warn, []));
        Assert.Throws<ArgumentNullException>(() => ShapedParagraph.Shape("abc", 0, 3, null!, TextDirection.Auto, matcher, Warn, []));
        Assert.Throws<ArgumentNullException>(() => ShapedParagraph.Shape("abc", 0, 3, style, TextDirection.Auto, null!, Warn, []));
        Assert.Throws<ArgumentNullException>(() => ShapedParagraph.Shape("abc", 0, 3, style, TextDirection.Auto, matcher, Warn, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedParagraph.Shape("abc", -1, 2, style, TextDirection.Auto, matcher, Warn, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedParagraph.Shape("abc", 0, 4, style, TextDirection.Auto, matcher, Warn, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedParagraph.Shape("abc", 2, 2, style, TextDirection.Auto, matcher, Warn, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedParagraph.Shape("abc", 0, 3, style, (TextDirection)9, matcher, Warn, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedParagraph.Shape("abc", 0, 3, style, TextDirection.Auto, matcher, (MissingGlyphBehavior)9, []));

        // A range that is empty is fine anywhere in the text, at its end too.
        Assert.Empty(ShapedParagraph.Shape("abc", 3, 0, style, TextDirection.Auto, matcher, Warn, []).Items);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(10000.001)]
    [InlineData(1e300)]
    public void A_size_that_cannot_be_shaped_is_refused(double size)
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Throws<ArgumentOutOfRangeException>(() => Shape(fonts, "abc", size: size));
        Assert.Throws<ArgumentOutOfRangeException>(() => Shape(fonts, string.Empty, size: size));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    [InlineData(-5)]
    public void A_weight_outside_the_range_is_refused(int weight)
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Throws<ArgumentOutOfRangeException>(() => Shape(fonts, "abc", weight: weight));
    }

    [Fact]
    public void The_largest_size_is_shaped()
    {
        using var fonts = TestCollections.LatinArabic();

        var paragraph = Shape(fonts, "abc", size: 10_000);

        Assert.Equal(3, Clusters(paragraph).Length);
        Assert.True(paragraph.AscentFixed > 0);
    }

    // ---- threads and time ----------------------------------------------------------------------------------------------------------------

    // Sixteen threads shape the same texts, with the same collection, at the same moment: the results are the same, and the same
    // as one thread gets.
    [Fact]
    public void Same_input_same_result_across_threads()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var texts = new[] { TestText.MixedParagraph, TestText.RtlParagraph, TestText.CjkParagraph, TestText.LongToken, "a中b\U0001F600\t\n" };
        var expected = texts.Select(text => Signature(Shape(fonts, text))).ToArray();
        var seen = new string[16][];

        ConcurrentWork.Run(16, worker =>
        {
            seen[worker] = new string[texts.Length];
            for (var round = 0; round < 40; round++)
            {
                for (var i = 0; i < texts.Length; i++)
                {
                    var style = new TextStyle { FontFamily = Latin, Size = Size };
                    seen[worker][i] = Signature(ShapedParagraph.Shape(texts[i], 0, texts[i].Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.UsePlaceholderSilently, []));
                }
            }
        });

        foreach (var result in seen)
        {
            OrdinalAssert.Equal(expected, result);
        }
    }

    private static string Signature(ShapedParagraph paragraph) =>
        string.Join(
            "|",
            paragraph.Items.Select(shaped =>
                $"{shaped.Item.Start},{shaped.Item.Length},{shaped.Item.Level},{shaped.Item.Script};{string.Join(",", shaped.Run.GlyphIds)};{string.Join(",", shaped.ClusterStarts)};{string.Join(",", shaped.ClusterAdvancesFixed)}"))
        + $"/{paragraph.AscentFixed},{paragraph.DescentFixed},{paragraph.LineGapFixed}";

    [Fact]
    public void Shaping_takes_time_in_step_with_the_text()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = Size };
        var unit = TestText.MixedParagraph + " " + TestText.RtlParagraph + " ";

        string Make(int size) => string.Concat(Enumerable.Repeat(unit, (size / unit.Length) + 1))[..size];
        int Work(string text) => ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, []).Items.Count;

        var result = LinearTime.AssertLinear("shaping", 800_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }

    // One item of two million characters, which is what a long paragraph of one script is.
    [Fact]
    public void A_long_item_takes_time_in_step_with_its_length()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = Size };

        string Make(int size) => string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, ", (size / 23) + 1))[..size];
        int Work(string text) => ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.WarnAndUsePlaceholder, []).Items[0].ClusterStarts.Length;

        var result = LinearTime.AssertLinear("shaping one item", 2_000_000, Make, Work);

        Assert.Equal(200_000, result.Small);
        Assert.Equal(2_000_000, result.Large);
    }

    // ---- the same on every system ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Shaped_items_are_identical_on_every_platform()
    {
        GoldenShapedItems.AssertMatches("shaped-items-v1.json");
    }
}
