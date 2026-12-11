using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// How the clusters of a shaped item come from the glyphs of its run. HarfBuzz gives the clusters of a run in the order of its
/// direction and the first at the start of the text, and the shaped paragraphs in ShapedParagraphTests have only those. Here
/// the runs are made by hand, to show what an item does with a run that is not like that (it never was in the fonts of the tests,
/// and the cases that need it, a font without a glyph for the space, are not in them).
/// </summary>
public class ShapedItemTests
{
    private static GlyphRun Run(FontFace face, string text, RunDirection direction, uint[] clusters, int[]? advances = null, bool[]? unsafeToBreak = null)
    {
        var count = clusters.Length;
        return new GlyphRun(
            face,
            12,
            direction,
            new ushort[count],
            new float[count],
            new float[count],
            clusters,
            Encoding.UTF8.GetBytes(text),
            0,
            advances ?? Enumerable.Repeat(100, count).ToArray(),
            unsafeToBreak ?? new bool[count],
            new float[count]);
    }

    private static TextItem ItemOf(int start, int length, sbyte level = 0) => new(start, length, level, UnicodeScript.Latin, null);

    // A text that HarfBuzz keeps no glyph of (a font that has no glyph for the space cannot hide the invisible characters, and drops
    // them): the item is still one cluster, of no width, from its start.
    [Fact]
    public void A_run_with_no_glyph_is_one_cluster_without_width()
    {
        using var face = TestFonts.Latin();

        var item = ShapedItem.FromRun(ItemOf(5, 3), Run(face, "\u200B\u200B\u200B", RunDirection.LeftToRight, []), "\u200B\u200B\u200B");

        Assert.Equal(new[] { 5 }, item.ClusterStarts);
        Assert.Equal(new[] { 0 }, item.ClusterAdvancesFixed);
        Assert.Equal(new[] { false }, item.UnsafeToBreak);
        Assert.Equal(0, item.AdvanceFixed);
    }

    // The first glyph is of the second character: the first character was dropped, and goes with the first cluster that there is.
    [Fact]
    public void The_first_cluster_starts_at_the_start_of_the_item()
    {
        using var face = TestFonts.Latin();

        var item = ShapedItem.FromRun(ItemOf(10, 3), Run(face, "abc", RunDirection.LeftToRight, [1, 2], [30, 50]), "abc");

        Assert.Equal(new[] { 10, 12 }, item.ClusterStarts);
        Assert.Equal(new[] { 30, 50 }, item.ClusterAdvancesFixed);
        Assert.Equal(80, item.AdvanceFixed);
    }

    [Fact]
    public void The_first_cluster_starts_at_the_start_of_a_right_to_left_item()
    {
        using var face = TestFonts.Latin();

        // Visual order: the glyphs of the last character come first. The first character has no glyph of its own.
        var item = ShapedItem.FromRun(ItemOf(0, 3, 1), Run(face, "abc", RunDirection.RightToLeft, [2, 1], [30, 50]), "abc");

        Assert.Equal(new[] { 0, 2 }, item.ClusterStarts);
        Assert.Equal(new[] { 50, 30 }, item.ClusterAdvancesFixed);
    }

    // Clusters that are not in the order of the direction are put in order, and each glyph is still in its own cluster.
    [Fact]
    public void Clusters_that_are_out_of_order_are_sorted()
    {
        using var face = TestFonts.Latin();

        var item = ShapedItem.FromRun(
            ItemOf(0, 3),
            Run(face, "abc", RunDirection.LeftToRight, [2, 0, 1, 0], [10, 20, 30, 40], [true, false, false, false]),
            "abc");

        Assert.Equal(new[] { 0, 1, 2 }, item.ClusterStarts);
        Assert.Equal(new[] { 60, 30, 10 }, item.ClusterAdvancesFixed);
        Assert.Equal(new[] { false, false, true }, item.UnsafeToBreak);
        Assert.Equal(100, item.AdvanceFixed);
    }

    // A cluster is unsafe to break if any glyph of it is, whichever of its glyphs that is: the first, the last or one in the middle.
    [Theory]
    [InlineData(false, new[] { true, false, false })]
    [InlineData(false, new[] { false, false, true })]
    [InlineData(false, new[] { false, true, false })]
    [InlineData(true, new[] { true, false, false })]
    [InlineData(true, new[] { false, false, true })]
    [InlineData(true, new[] { false, true, false })]
    public void A_cluster_is_unsafe_to_break_if_any_of_its_glyphs_is(bool rightToLeft, bool[] flags)
    {
        using var face = TestFonts.Latin();
        var direction = rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight;

        // Three glyphs of the first character, then one of the second, which is not unsafe.
        var clusters = rightToLeft ? new uint[] { 1, 0, 0, 0 } : new uint[] { 0, 0, 0, 1 };
        var glyphFlags = rightToLeft ? new[] { false, flags[0], flags[1], flags[2] } : new[] { flags[0], flags[1], flags[2], false };
        var item = ShapedItem.FromRun(ItemOf(0, 2, rightToLeft ? (sbyte)1 : (sbyte)0), Run(face, "ab", direction, clusters, null, glyphFlags), "ab");

        Assert.Equal(new[] { 0, 1 }, item.ClusterStarts);
        Assert.Equal(new[] { true, false }, item.UnsafeToBreak);
    }

    // Glyphs at two places inside one character (the second byte of an e with an acute) are of the same cluster.
    [Fact]
    public void Positions_inside_one_character_are_one_cluster()
    {
        using var face = TestFonts.Latin();

        var item = ShapedItem.FromRun(ItemOf(4, 2), Run(face, "éx", RunDirection.LeftToRight, [0, 1, 2], [10, 20, 30]), "éx");

        Assert.Equal(new[] { 4, 5 }, item.ClusterStarts);
        Assert.Equal(new[] { 30, 30 }, item.ClusterAdvancesFixed);
    }

    // The clusters of glyphs that are of two or more characters take the bytes of the characters as they are: a character of
    // four bytes is two code units, one of three or two bytes one.
    [Fact]
    public void The_start_of_a_cluster_counts_the_bytes_of_the_characters_before_it()
    {
        using var face = TestFonts.Latin();
        const string text = "aé中\U0001F600b\uD800c"; // 1, 2, 3, 4, 1, 3 (as U+FFFD), 1 bytes
        var clusters = new uint[] { 0, 1, 3, 6, 10, 11, 14 };

        var item = ShapedItem.FromRun(ItemOf(0, text.Length), Run(face, text.Replace('\uD800', '\uFFFD'), RunDirection.LeftToRight, clusters), text);

        Assert.Equal(new[] { 0, 1, 2, 3, 5, 6, 7 }, item.ClusterStarts);
    }

    [Fact]
    public void An_advance_that_does_not_fit_an_int_is_the_largest_one()
    {
        using var face = TestFonts.Latin();

        var item = ShapedItem.FromRun(ItemOf(0, 2), Run(face, "ab", RunDirection.LeftToRight, [0, 1], [int.MaxValue, int.MaxValue]), "ab");

        Assert.Equal(new[] { int.MaxValue, int.MaxValue }, item.ClusterAdvancesFixed);
        Assert.Equal(int.MaxValue, item.AdvanceFixed);

        var split = ShapedItem.FromRun(ItemOf(0, 1), Run(face, "a", RunDirection.LeftToRight, [0, 0], [int.MaxValue, int.MaxValue]), "a");
        Assert.Equal(new[] { int.MaxValue }, split.ClusterAdvancesFixed);
        Assert.Equal(int.MaxValue, split.AdvanceFixed);
    }

    // ---- Create --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Create_keeps_the_item_and_shapes_the_text_of_it_alone()
    {
        using var face = TestFonts.Latin();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        const string text = "xx Hello yy";

        var shaped = ShapedItem.Create(new TextItem(3, 5, 0, UnicodeScript.Latin, face), text, face, style);

        Assert.Equal(new TextItem(3, 5, 0, UnicodeScript.Latin, face), shaped.Item);
        Assert.Equal(new[] { 3, 4, 5, 6, 7 }, shaped.ClusterStarts);
        Assert.Equal("Hello", Encoding.UTF8.GetString(shaped.Run.Utf8Text));
    }

    // A part of an item shaped on its own: what a line does when it ends inside an item.
    [Fact]
    public void Create_shapes_a_part_of_an_item_as_an_item_of_its_own()
    {
        using var face = TestFonts.Latin();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        const string text = "Hello world";
        var whole = ShapedItem.Create(new TextItem(0, text.Length, 0, UnicodeScript.Latin, face), text, face, style);

        var part = ShapedItem.Create(new TextItem(6, 5, 0, UnicodeScript.Latin, face), text, face, style);
        var alone = ShapedItem.Create(new TextItem(0, 5, 0, UnicodeScript.Latin, face), "world", face, style);

        Assert.Equal(new[] { 6, 7, 8, 9, 10 }, part.ClusterStarts);
        Assert.Equal(alone.Run.GlyphIds, part.Run.GlyphIds);
        Assert.Equal(alone.ClusterAdvancesFixed, part.ClusterAdvancesFixed);
        Assert.Equal(whole.Run.Face, part.Run.Face);
    }

    // The script of the item is the one that HarfBuzz is given: the same two Arabic letters are joined as Arabic and are not as Latin.
    [Fact]
    public void Create_gives_the_script_of_the_item_to_the_shaper()
    {
        using var face = TestFonts.Arabic();
        var style = new TextStyle { FontFamily = TestCollections.ArabicFamily, Size = 12 };
        const string text = "\u0628\u0628";

        var arabic = ShapedItem.Create(new TextItem(0, 2, 1, UnicodeScript.Arabic, face), text, face, style);
        var latin = ShapedItem.Create(new TextItem(0, 2, 1, UnicodeScript.Latin, face), text, face, style);

        Assert.Equal(RawShaping.Shape(face, text, rightToLeft: true, script: 0x41726162u).Select(glyph => (ushort)glyph.Id), arabic.Run.GlyphIds);
        Assert.Equal(RawShaping.Shape(face, text, rightToLeft: true, script: 0x4C61746Eu).Select(glyph => (ushort)glyph.Id), latin.Run.GlyphIds);
        Assert.NotEqual(arabic.Run.GlyphIds, latin.Run.GlyphIds);
    }

    [Fact]
    public void Create_checks_its_arguments()
    {
        using var face = TestFonts.Latin();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        var item = new TextItem(0, 3, 0, UnicodeScript.Latin, null);

        Assert.Throws<ArgumentNullException>(() => ShapedItem.Create(item, "abc", null!, style));
        Assert.Throws<ArgumentNullException>(() => ShapedItem.Create(item, "abc", face, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item with { Start = -1 }, "abc", face, style));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item with { Start = 1 }, "abc", face, style));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item with { Length = 4 }, "abc", face, style));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item with { Length = -1 }, "abc", face, style));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item, "abc", face, style with { Size = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item, "abc", face, style with { Size = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShapedItem.Create(item, "abc", face, style with { Size = 10_000.5 }));
    }

    // The language that the style has goes to the shaper (ShapedParagraphTests show it with a paragraph).
    [Fact]
    public void Create_gives_the_language_of_the_style_to_the_shaper()
    {
        using var face = TestFonts.Latin();
        var comma = new[] { (ushort)RawShaping.Nominal(face, 0x0219), (ushort)RawShaping.Nominal(face, 0x021B) };
        var item = new TextItem(0, 2, 0, UnicodeScript.Latin, face);

        var romanian = ShapedItem.Create(item, "şţ", face, new TextStyle { FontFamily = TestCollections.LatinFamily, Language = "ro" });
        var none = ShapedItem.Create(item, "şţ", face, new TextStyle { FontFamily = TestCollections.LatinFamily });

        Assert.Equal(comma, romanian.Run.GlyphIds);
        Assert.NotEqual(comma, none.Run.GlyphIds);
    }
}
