using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// The text that the file has for a glyph run: the text of the source and not what the shaper was given (a tab for a space, a control character for the
/// zero width space), without U+0000. The glyphs of the run stay as they are, and the clusters (where in the text each glyph's text is, in bytes of UTF-8)
/// follow the text: where a character has a width in the source other than the one that it had for the shaper, what comes after it moves.
/// </summary>
public class RunTextTests
{
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };
    private static readonly TextStyle ArabicStyle = new() { FontFamily = TestCollections.ArabicFamily, Size = 12 };

    private const string Mark = "\u2026";

    // The run that the layout makes for a text that is one item: shaped as the paragraph shapes it, a tab as a space and a control character as the zero
    // width space. The text may go on after the source with the mark of an ellipsis, which the source does not have.
    private static GlyphRun Shaped(FontFace face, string text, bool arabic = false) =>
        ShapedItem.Create(new TextItem(0, text.Length, (sbyte)(arabic ? 1 : 0), arabic ? UnicodeScript.Arabic : UnicodeScript.Latin, face), text, face, arabic ? ArabicStyle : Style).Run;

    private static string TextOf(GlyphRun run) => Encoding.UTF8.GetString(run.Utf8Text);

    // ---- what is left as it is ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Hello, world")]
    [InlineData("caf\u00E9 \u0130nceleme \u0131")]
    [InlineData("a \U0001F600 b")] // a pair of surrogates
    [InlineData("a\u200Bb\u200C\u200D\u200E\uFEFF\u00ADc")] // the characters that the shaper hides are given as they are
    [InlineData("")]
    public void A_run_whose_text_is_the_source_is_the_same_run(string text)
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, text);

        Assert.Same(run, RunText.OfSource(run, text));
    }

    [Fact]
    public void A_surrogate_without_its_pair_is_the_replacement_character_that_the_shaper_was_given()
    {
        using var face = TestFonts.Latin();
        var source = "a\uD800b\uDC00c";
        var run = Shaped(face, source);
        Assert.Equal("a\uFFFDb\uFFFDc", TextOf(run)); // what the shaper made of them

        // The file is made of UTF-8 as the shaper is, and cannot have a half of a pair: the run is the same.
        Assert.Same(run, RunText.OfSource(run, source));
    }

    [Fact]
    public void The_ellipsis_has_the_mark_and_nothing_of_the_source()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, Mark);

        Assert.Same(run, RunText.OfSource(run, string.Empty));
    }

    // ---- what changes ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_tab_is_a_tab_and_stays_where_it_was()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "a\tb");
        Assert.Equal("a b", TextOf(run));

        var fileRun = RunText.OfSource(run, "a\tb");

        Assert.NotNull(fileRun);
        Assert.Equal("a\tb", TextOf(fileRun));
        Assert.Equal(run.Clusters, fileRun.Clusters); // a tab and a space are a byte each
        AssertGlyphsAreThoseOf(run, fileRun);
    }

    [Fact]
    public void A_control_character_is_itself_and_what_comes_after_it_moves()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "a\u0001b\u007Fc\u0085d");
        Assert.Equal("a\u200Bb\u200Bc\u200Bd", TextOf(run)); // the shaper is given the zero width space, three bytes
        Assert.Equal(new uint[] { 0, 1, 4, 5, 8, 9, 12 }, run.Clusters.Take(7)); // a glyph for each character

        var fileRun = RunText.OfSource(run, "a\u0001b\u007Fc\u0085d");

        Assert.NotNull(fileRun);
        Assert.Equal("a\u0001b\u007Fc\u0085d", TextOf(fileRun));
        // a (1 byte), U+0001 (1), b (1), U+007F (1), c (1), U+0085 (2), d (1)
        Assert.Equal(new uint[] { 0, 1, 2, 3, 4, 5, 7 }, fileRun.Clusters);
        AssertGlyphsAreThoseOf(run, fileRun);
    }

    [Fact]
    public void A_line_separator_is_three_bytes_for_the_shaper_and_for_the_file()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "a\u2028b");

        var fileRun = RunText.OfSource(run, "a\u2028b");

        Assert.NotNull(fileRun);
        Assert.Equal("a\u2028b", TextOf(fileRun));
        Assert.Equal(run.Clusters, fileRun.Clusters);
    }

    [Theory]
    [InlineData("a\0b", "ab", new uint[] { 0, 1, 1 })] // the glyph of U+0000 has the cluster of what follows it
    [InlineData("ab\0", "ab", new uint[] { 0, 1, 1 })] // there is nothing after it: the cluster of what is before it
    [InlineData("\0ab", "ab", new uint[] { 0, 0, 1 })]
    [InlineData("a\0\0b", "ab", new uint[] { 0, 1, 1, 1 })]
    [InlineData("ab\0\0", "ab", new uint[] { 0, 1, 1, 1 })]
    [InlineData("\0\0ab", "ab", new uint[] { 0, 0, 0, 1 })]
    [InlineData("\0a\0b\0", "ab", new uint[] { 0, 0, 1, 1, 1 })]
    public void U0000_is_left_out_and_its_glyph_goes_with_a_cluster_that_has_text(string source, string expected, uint[] clusters)
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, source);
        Assert.Equal(source.Length, run.GlyphIds.Length); // a glyph for each, the zero width space for U+0000

        var fileRun = RunText.OfSource(run, source);

        Assert.NotNull(fileRun);
        Assert.Equal(expected, TextOf(fileRun));
        Assert.Equal(clusters, fileRun.Clusters);
        Assert.All(fileRun.Clusters, cluster => Assert.True(cluster < fileRun.Utf8Text.Length)); // each is a place in the text
        AssertGlyphsAreThoseOf(run, fileRun);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData("\0\0\0")]
    public void A_run_of_nothing_but_U0000_has_no_text_and_is_not_in_the_file(string source)
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, source);

        Assert.Null(RunText.OfSource(run, source));
    }

    [Fact]
    public void A_character_of_two_bytes_next_to_U0000_and_a_character_of_three()
    {
        using var face = TestFonts.Latin();
        // \u00E9 is two bytes, the zero width space that is given for U+0000 is three, \u20AC is three.
        var run = Shaped(face, "\u00E9\0\u20AC\0\u00E9");
        Assert.Equal(new uint[] { 0, 2, 5, 8, 11 }, run.Clusters.Take(5));

        var fileRun = RunText.OfSource(run, "\u00E9\0\u20AC\0\u00E9");

        Assert.NotNull(fileRun);
        Assert.Equal("\u00E9\u20AC\u00E9", TextOf(fileRun));
        // \u00E9 at 0, U+0000 where the euro sign is (at 2), the euro sign at 2, U+0000 where the second \u00E9 is (at 5), \u00E9 at 5
        Assert.Equal(new uint[] { 0, 2, 2, 5, 5 }, fileRun.Clusters);
    }

    [Fact]
    public void The_mark_of_an_ellipsis_that_follows_the_source_is_in_the_text_as_it_is()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "a\u0001b" + Mark);
        Assert.Equal(new uint[] { 0, 1, 4, 5 }, run.Clusters);

        // The source is a\u0001b, and the run goes on with the mark that the ellipsis puts at the end of what is kept.
        var fileRun = RunText.OfSource(run, "a\u0001b");

        Assert.NotNull(fileRun);
        Assert.Equal("a\u0001b" + Mark, TextOf(fileRun));
        Assert.Equal(new uint[] { 0, 1, 2, 3 }, fileRun.Clusters); // the mark is three bytes, and begins where b ends
    }

    [Fact]
    public void A_tab_before_the_mark_is_a_tab()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "a\tb" + Mark);

        var fileRun = RunText.OfSource(run, "a\tb");

        Assert.NotNull(fileRun);
        Assert.Equal("a\tb" + Mark, TextOf(fileRun));
        Assert.Equal(run.Clusters, fileRun.Clusters);
    }

    [Fact]
    public void U0000_before_the_mark_is_left_out()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "ab\0" + Mark);

        var fileRun = RunText.OfSource(run, "ab\0");

        Assert.NotNull(fileRun);
        Assert.Equal("ab" + Mark, TextOf(fileRun));
        // U+0000 stands where the mark begins, and goes with the mark
        Assert.Equal(new uint[] { 0, 1, 2, 2 }, fileRun.Clusters);
    }

    [Fact]
    public void A_surrogate_pair_and_a_missing_character_are_kept_with_their_clusters()
    {
        using var face = TestFonts.Latin(); // no emoji in it, nor the CJK character: glyph 0 for each
        var run = Shaped(face, "a\U0001F600\0\u4E2D\u0001b");
        Assert.Equal("a\U0001F600\u200B\u4E2D\u200Bb", TextOf(run));

        var fileRun = RunText.OfSource(run, "a\U0001F600\0\u4E2D\u0001b");

        Assert.NotNull(fileRun);
        Assert.Equal("a\U0001F600\u4E2D\u0001b", TextOf(fileRun));
        Assert.Equal(new uint[] { 0, 1, 5, 5, 8, 9 }, fileRun.Clusters); // a, the emoji (4 bytes), U+0000 and the CJK character (3), U+0001 (1), b
    }

    // ---- the other direction ----------------------------------------------------------------------------------------------

    [Fact]
    public void In_a_run_that_goes_from_right_to_left_the_clusters_go_down_and_follow_the_text()
    {
        using var face = TestFonts.Arabic();
        var run = Shaped(face, "\u0645\u0001\u0631", arabic: true); // meem, U+0001, reh: 2 + 3 (for the shaper) + 2 bytes (letters that the font draws in one glyph: the dots of others are glyphs of their own)
        Assert.Equal(RunDirection.RightToLeft, run.Direction);
        Assert.Equal(new uint[] { 5, 2, 0 }, run.Clusters); // in the order of sight: reh, the zero width space, meem

        var fileRun = RunText.OfSource(run, "\u0645\u0001\u0631");

        Assert.NotNull(fileRun);
        Assert.Equal("\u0645\u0001\u0631", TextOf(fileRun));
        Assert.Equal(new uint[] { 3, 2, 0 }, fileRun.Clusters);
        AssertGlyphsAreThoseOf(run, fileRun);
    }

    [Theory]
    [InlineData("\u0645\0\u0631", "\u0645\u0631", new uint[] { 2, 2, 0 })]
    [InlineData("\0\u0645\u0631", "\u0645\u0631", new uint[] { 2, 0, 0 })]
    [InlineData("\u0645\u0631\0", "\u0645\u0631", new uint[] { 2, 2, 0 })] // the last in the text is the first in the order of sight
    [InlineData("\u0645\u0631\0\0", "\u0645\u0631", new uint[] { 2, 2, 2, 0 })]
    public void U0000_in_a_run_that_goes_from_right_to_left(string source, string expected, uint[] clusters)
    {
        using var face = TestFonts.Arabic();
        var run = Shaped(face, source, arabic: true);
        Assert.Equal(source.Length, run.GlyphIds.Length);

        var fileRun = RunText.OfSource(run, source);

        Assert.NotNull(fileRun);
        Assert.Equal(expected, TextOf(fileRun));
        Assert.Equal(clusters, fileRun.Clusters);
    }

    // ---- what does not fit ------------------------------------------------------------------------------------------------

    [Fact]
    public void A_source_that_is_not_the_text_of_the_run_is_refused()
    {
        using var face = TestFonts.Latin();
        var run = Shaped(face, "abc");

        Assert.Throws<ArgumentException>(() => RunText.OfSource(run, "abd")); // another character
        Assert.Throws<ArgumentException>(() => RunText.OfSource(run, "abcd")); // longer than the text of the run
        Assert.Throws<ArgumentException>(() => RunText.OfSource(run, "a\tc")); // a tab is not what the shaper was given for b
        Assert.Throws<ArgumentNullException>(() => RunText.OfSource(null!, "abc"));
    }

    // ---- a layout, whatever the text --------------------------------------------------------------------------------------

    // The pieces that texts are made of at random: letters of two scripts and one that is missing, pairs that are kerned and letters that make a ligature (a
    // line may end between them, and then the parts of the text are shaped again), the characters that are not drawn and those that end a paragraph,
    // U+0000, characters of two and three bytes, a pair of surrogates and the two halves of one on their own, a mark that goes with the letter before it, a
    // ligature of Arabic, and the mark of an ellipsis itself.
    private static readonly string[] Pieces =
    [
        "a", "b", "c", "d", "AVATAR", "To", "fi", "ffi", "waffle", " ", " ", " ", "\t", "\n", "\r\n", "\0", "\0", "\u0001", "\u007F", "\u0085", "\u2028", "\u00E9", "\u0130", "\u0131", "\u20AC",
        "\u0645", "\u0631", "\u0628", "\u0644\u0627", "\u200C", "\u200B", "\u0301", "\u4E2D", "\U0001F600", "\uD800", "\uDC00", "\u2026", "\u00AD",
    ];

    // The text of the source as the file has it, worked out with the string functions of the platform: without U+0000, a surrogate that has no pair as
    // U+FFFD.
    private static string FileText(ReadOnlySpan<char> source)
    {
        var text = new StringBuilder(source.Length);
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] == '\0')
            {
                continue;
            }

            if (char.IsHighSurrogate(source[i]) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
            {
                text.Append(source[i]).Append(source[i + 1]);
                i++;
            }
            else
            {
                text.Append(char.IsSurrogate(source[i]) ? '\uFFFD' : source[i]);
            }
        }

        return text.ToString();
    }

    // The run that the file has, checked against what its definition says: the text is the text of the source without U+0000 (and the mark after it),
    // and the cluster of a glyph is the number of bytes of the text before the character that its cluster was at in the text that the shaper was given.
    private static int AssertTheRunIsRightForItsSource(GlyphRun run, string source, string label)
    {
        var shaped = TextOf(run);
        var n = source.Length;
        Assert.True(shaped.Length >= n, label);
        var expectedText = FileText(source) + shaped[n..];

        var fileRun = RunText.OfSource(run, source);

        if (expectedText.Length == 0)
        {
            Assert.Null(fileRun);
            return 0;
        }

        Assert.NotNull(fileRun);
        Assert.Equal(expectedText, TextOf(fileRun));
        AssertGlyphsAreThoseOf(run, fileRun);
        var fileLength = Encoding.UTF8.GetByteCount(expectedText);
        uint? before = null; // the cluster of the glyph before in the text
        for (var step = 0; step < run.GlyphIds.Length; step++)
        {
            var glyph = run.Direction == RunDirection.RightToLeft ? run.GlyphIds.Length - 1 - step : step;
            var characters = Encoding.UTF8.GetString(run.Utf8Text, 0, (int)run.Clusters[glyph]).Length; // the characters before the one of the glyph
            var kept = FileText(source.AsSpan(0, Math.Min(characters, n))) + (characters > n ? shaped[n..characters] : string.Empty);
            var expected = (uint)Encoding.UTF8.GetByteCount(kept);
            if (expected >= fileLength)
            {
                expected = before ?? 0; // at the end of the text, which is not a place in it: with the glyph before
            }
            else
            {
                before = expected;
            }

            Assert.True(expected == fileRun.Clusters[glyph], $"{label}: glyph {glyph} has the cluster {fileRun.Clusters[glyph]}, and {expected} is right");
        }

        return ReferenceEquals(fileRun, run) ? 0 : 1;
    }

    [Fact]
    public void The_runs_of_any_layout_have_the_text_of_their_source_and_the_clusters_that_go_with_it()
    {
        using var fonts = TestFonts.Collection();
        var random = new Random(20261214);
        int runs = 0, changed = 0, withoutText = 0, withMark = 0, rightToLeft = 0;

        for (var round = 0; round < 500; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 40)).Select(_ => Pieces[random.Next(Pieces.Length)]));
            var options = new TextLayoutOptions
            {
                MaxWidth = Length.Pt(random.Next(15, 200)),
                MaxLines = random.Next(3) == 0 ? random.Next(1, 3) : null,
                Wrap = random.Next(4) != 0,
                Direction = (TextDirection)random.Next(3),
                MissingGlyphs = MissingGlyphBehavior.UsePlaceholderSilently,
            };
            var layout = TextLayout.Create(text, Style, fonts, options);

            foreach (var line in layout.LayoutLines)
            {
                foreach (var fragment in line.Fragments)
                {
                    if (fragment.Run.GlyphIds.Length == 0)
                    {
                        continue;
                    }

                    var source = text.Substring(fragment.TextStart, fragment.TextLength);
                    var label = $"round {round}, \"{text.Replace("\0", "<NUL>", StringComparison.Ordinal)}\", the part \"{source.Replace("\0", "<NUL>", StringComparison.Ordinal)}\"";
                    changed += AssertTheRunIsRightForItsSource(fragment.Run, source, label);
                    runs++;
                    withoutText += FileText(source).Length == 0 && TextOf(fragment.Run).Length == source.Length ? 1 : 0;
                    withMark += TextOf(fragment.Run).Length > source.Length ? 1 : 0;
                    rightToLeft += fragment.Run.Direction == RunDirection.RightToLeft ? 1 : 0;
                }
            }
        }

        // The texts are not all alike: some of the runs are changed, some are nothing but U+0000, some end in the mark of an ellipsis, some go from right to left.
        Assert.True(runs > 800, $"{runs} runs");
        Assert.True(changed > 150, $"{changed} runs are changed");
        Assert.True(withoutText > 5, $"{withoutText} runs are nothing but U+0000");
        Assert.True(withMark > 30, $"{withMark} runs have the mark of an ellipsis");
        Assert.True(rightToLeft > 100, $"{rightToLeft} runs go from right to left");
    }

    private static void AssertGlyphsAreThoseOf(GlyphRun run, GlyphRun fileRun)
    {
        Assert.Same(run.Face, fileRun.Face);
        Assert.Equal(run.SizePt, fileRun.SizePt);
        Assert.Equal(run.Direction, fileRun.Direction);
        Assert.Equal(run.GlyphIds, fileRun.GlyphIds);
        Assert.Equal(run.X, fileRun.X);
        Assert.Equal(run.Y, fileRun.Y);
        Assert.Equal(run.Advance, fileRun.Advance);
        Assert.Equal(run.AdvancesFixed, fileRun.AdvancesFixed);
        Assert.Equal(run.UnsafeToBreak, fileRun.UnsafeToBreak);
        Assert.Equal(run.PenX, fileRun.PenX);
    }
}
