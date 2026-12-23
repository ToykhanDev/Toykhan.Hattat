using System.Text;
using SkiaSharp;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// GlyphRun.Slice: a part of a run that is a run in its own right, which is what a line of text is made of when a run goes
/// over more than one line. The expected parts are worked out in the tests from the whole run, which is shaped once, and the
/// text of a part from the clusters of the glyphs, which are the starts of the characters they stand for.
/// </summary>
public class GlyphRunTests
{
    private const float Size = 12;

    private static GlyphRun Shape(FontFace face, string text, bool rightToLeft) =>
        HarfBuzzShaper.Shape(face, text.AsSpan(), Size, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight, 0, null);

    // The glyph indices where one cluster ends and another one begins: the places where a run can be cut.
    private static List<int> Boundaries(GlyphRun run)
    {
        var boundaries = new List<int> { 0 };
        for (var glyph = 1; glyph < run.Clusters.Length; glyph++)
        {
            if (run.Clusters[glyph] != run.Clusters[glyph - 1])
            {
                boundaries.Add(glyph);
            }
        }

        boundaries.Add(run.Clusters.Length);
        return boundaries;
    }

    // The runs of the texts below: Latin text, a ligature, a mark that is one glyph with its base, an Arabic word (in which a letter
    // is several glyphs of one cluster) and the same with the letters joined and a mark.
    public static TheoryData<string, string, bool> Runs => new()
    {
        { "NotoSans-Regular.ttf", "Hello office world, e\u0301x", false },
        { "NotoSans-Regular.ttf", "H", false },
        { "NotoSansArabic-Regular.ttf", "كتاب النثر", true },
        { "NotoSansArabic-Regular.ttf", "ش\u064Eببلا", true },
        { "HattatTestCJK-Regular.otf", TestText.CjkParagraph, false },
    };

    private static FontFace Load(string file) => FontFace.Load(TestFonts.Bytes(file));

    // ---- cutting a run into parts and putting them together again -----------------------------------------------------------

    [Theory]
    [MemberData(nameof(Runs))]
    public void The_parts_of_a_run_are_the_run(string file, string text, bool rightToLeft)
    {
        using var face = Load(file);
        var run = Shape(face, text, rightToLeft);
        var boundaries = Boundaries(run);

        foreach (var step in new[] { 1, 2, 3, 5 })
        {
            // Cut after every step-th boundary.
            var cuts = boundaries.Where((_, index) => index % step == 0).Append(run.GlyphIds.Length).Distinct().OrderBy(cut => cut).ToList();
            var parts = cuts.Zip(cuts.Skip(1), (first, next) => (First: first, Run: run.Slice(first, next - first))).ToList();

            AssertPartsMakeTheRun(run, parts);
        }
    }

    private static void AssertPartsMakeTheRun(GlyphRun run, List<(int First, GlyphRun Run)> parts)
    {
        var clusters = run.Clusters.Distinct().OrderBy(cluster => cluster).ToList(); // the starts of the clusters, as bytes
        var advance = 0f;
        foreach (var (first, part) in parts)
        {
            var count = part.GlyphIds.Length;
            Assert.Same(run.Face, part.Face);
            Assert.Equal(run.SizePt, part.SizePt);
            Assert.Equal(run.Direction, part.Direction);
            Assert.Equal(run.GlyphIds.Skip(first).Take(count), part.GlyphIds);
            Assert.Equal(run.Y.Skip(first).Take(count), part.Y);
            Assert.Equal(run.AdvancesFixed.Skip(first).Take(count), part.AdvancesFixed);
            Assert.Equal(run.UnsafeToBreak.Skip(first).Take(count), part.UnsafeToBreak);

            // Positions are from the start of the part: those of the run less where the part starts (the pen before its first glyph).
            var origin = run.PenX[first];
            for (var glyph = 0; glyph < count; glyph++)
            {
                Assert.Equal(run.X[first + glyph] - origin, part.X[glyph], 4);
                Assert.Equal(run.PenX[first + glyph] - origin, part.PenX[glyph], 4);
            }

            // The text of the part runs from the first of its clusters (or the start of the text, for the part that has the first
            // character of the text) to the cluster that follows its last one (or the end of the text).
            var partClusters = run.Clusters.Skip(first).Take(count).ToList();
            var lowest = partClusters.Min();
            var highest = partClusters.Max();
            var start = lowest == clusters[0] ? 0 : (int)lowest;
            var highestAt = clusters.IndexOf(highest);
            var end = highestAt == clusters.Count - 1 ? run.Utf8Text.Length : (int)clusters[highestAt + 1];
            Assert.Equal(run.Utf8Text[start..end], part.Utf8Text);
            Assert.Equal(run.Clusters.Skip(first).Take(count).Select(cluster => (uint)(cluster - start)), part.Clusters);
            Assert.All(part.Clusters, cluster => Assert.True(cluster < part.Utf8Text.Length));

            var end2 = first + count == run.GlyphIds.Length ? run.Advance : run.PenX[first + count];
            Assert.Equal(end2 - origin, part.Advance, 4);
            advance += part.Advance;
        }

        Assert.Equal(run.Advance, advance, 3);
        Assert.Equal(run.GlyphIds, parts.SelectMany(part => part.Run.GlyphIds));

        // The text of the parts, put together: in the order of the text. For a run that goes from right to left the parts are in
        // the visual order, which is the reverse of it.
        var inTextOrder = run.Direction == RunDirection.RightToLeft ? parts.AsEnumerable().Reverse() : parts;
        Assert.Equal(run.Utf8Text, inTextOrder.SelectMany(part => part.Run.Utf8Text));
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void A_part_can_keep_the_positions_of_the_run_and_is_the_same_part_in_all_else(string file, string text, bool rightToLeft)
    {
        using var face = Load(file);
        var run = Shape(face, text, rightToLeft);

        foreach (var step in new[] { 1, 2, 3 })
        {
            var cuts = Boundaries(run).Where((_, index) => index % step == 0).Append(run.GlyphIds.Length).Distinct().OrderBy(cut => cut).ToList();
            for (var i = 0; i + 1 < cuts.Count; i++)
            {
                var (first, count) = (cuts[i], cuts[i + 1] - cuts[i]);
                var counted = run.Slice(first, count);
                var kept = run.Slice(first, count, keepPositions: true);

                // The positions are those of the run, to the bit, from the start of the run and not of the part...
                Assert.Equal(run.X.Skip(first).Take(count).Select(BitConverter.SingleToInt32Bits), kept.X.Select(BitConverter.SingleToInt32Bits));
                Assert.Equal(run.PenX.Skip(first).Take(count).Select(BitConverter.SingleToInt32Bits), kept.PenX.Select(BitConverter.SingleToInt32Bits));

                // ...and the part is the same in all else, as one whose positions are counted from its start.
                Assert.Equal(counted.GlyphIds, kept.GlyphIds);
                Assert.Equal(counted.Y, kept.Y);
                Assert.Equal(counted.Clusters, kept.Clusters);
                Assert.Equal(counted.Utf8Text, kept.Utf8Text);
                Assert.Equal(counted.AdvancesFixed, kept.AdvancesFixed);
                Assert.Equal(counted.UnsafeToBreak, kept.UnsafeToBreak);
                Assert.Equal(counted.Advance, kept.Advance);
                Assert.Equal(run.Direction, kept.Direction);
                Assert.Same(run.Face, kept.Face);
            }
        }

        // Where the part starts at the start of the run, the two are the same.
        Assert.Equal(run.Slice(0, run.GlyphIds.Length).X, run.Slice(0, run.GlyphIds.Length, keepPositions: true).X);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void The_whole_run_is_a_part_of_itself(string file, string text, bool rightToLeft)
    {
        using var face = Load(file);
        var run = Shape(face, text, rightToLeft);

        var whole = run.Slice(0, run.GlyphIds.Length);

        Assert.Equal(run.GlyphIds, whole.GlyphIds);
        Assert.Equal(run.X, whole.X);
        Assert.Equal(run.Y, whole.Y);
        Assert.Equal(run.PenX, whole.PenX);
        Assert.Equal(run.Clusters, whole.Clusters);
        Assert.Equal(run.Utf8Text, whole.Utf8Text);
        Assert.Equal(run.AdvancesFixed, whole.AdvancesFixed);
        Assert.Equal(run.UnsafeToBreak, whole.UnsafeToBreak);
        Assert.Equal(run.Advance, whole.Advance);
        Assert.Same(run.Face, whole.Face);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void A_part_with_no_glyph_is_an_empty_run(string file, string text, bool rightToLeft)
    {
        using var face = Load(file);
        var run = Shape(face, text, rightToLeft);

        foreach (var first in new[] { 0, run.GlyphIds.Length / 2, run.GlyphIds.Length })
        {
            var empty = run.Slice(first, 0);

            Assert.Empty(empty.GlyphIds);
            Assert.Empty(empty.X);
            Assert.Empty(empty.Y);
            Assert.Empty(empty.PenX);
            Assert.Empty(empty.Clusters);
            Assert.Empty(empty.Utf8Text);
            Assert.Empty(empty.AdvancesFixed);
            Assert.Empty(empty.UnsafeToBreak);
            Assert.Equal(0f, empty.Advance);
            Assert.Same(run.Face, empty.Face);
        }
    }

    // ---- where a run cannot be cut -----------------------------------------------------------------------------------------------

    // A letter with a mark is three glyphs of one cluster in this font: a cut between them is a cut inside a character.
    [Fact]
    public void A_cut_inside_a_cluster_is_refused()
    {
        using var face = Load("NotoSansArabic-Regular.ttf");
        var run = Shape(face, "ش\u064E", rightToLeft: true);
        Assert.Equal(3, run.GlyphIds.Length);
        Assert.Single(run.Clusters.Distinct());

        Assert.Throws<ArgumentException>(() => run.Slice(0, 1));
        Assert.Throws<ArgumentException>(() => run.Slice(1, 1));
        Assert.Throws<ArgumentException>(() => run.Slice(1, 2));
        Assert.Throws<ArgumentException>(() => run.Slice(0, 2));
        Assert.Equal(3, run.Slice(0, 3).GlyphIds.Length);
    }

    [Fact]
    public void A_cut_between_two_clusters_is_allowed()
    {
        using var face = Load("NotoSansArabic-Regular.ttf");
        var run = Shape(face, "ش\u064Eب", rightToLeft: true);
        var boundary = Boundaries(run)[1];

        var left = run.Slice(0, boundary);
        var right = run.Slice(boundary, run.GlyphIds.Length - boundary);

        Assert.Equal(run.GlyphIds.Length, left.GlyphIds.Length + right.GlyphIds.Length);
    }

    [Fact]
    public void A_range_that_is_not_in_the_run_is_refused()
    {
        using var face = Load("NotoSans-Regular.ttf");
        var run = Shape(face, "Hello", rightToLeft: false);
        var count = run.GlyphIds.Length;

        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(count + 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(0, count + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(2, count));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(int.MaxValue, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Slice(1, int.MaxValue));
        Assert.Empty(run.Slice(count, 0).GlyphIds);
    }

    // ---- what a part is good for --------------------------------------------------------------------------------------------------

    // The painter takes a run with its text and clusters, and refuses a cluster that is outside the text: a part is drawn.
    [Theory]
    [MemberData(nameof(Runs))]
    public void Every_part_can_be_drawn(string file, string text, bool rightToLeft)
    {
        using var face = Load(file);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        var run = Shape(face, text, rightToLeft);
        var boundaries = Boundaries(run);
        using var bitmap = new SKBitmap(64, 64);
        using var canvas = new SKCanvas(bitmap);

        for (var i = 0; i + 1 < boundaries.Count; i++)
        {
            var part = run.Slice(boundaries[i], boundaries[i + 1] - boundaries[i]);

            SkiaGlyphRunPainter.Draw(canvas, part, typeface, 0, 32, SKColors.Black);
        }
    }

    [Fact]
    public void The_text_of_a_part_is_the_text_of_its_characters()
    {
        using var face = Load("NotoSans-Regular.ttf");
        var run = Shape(face, "Hello w\u00F6rld", rightToLeft: false);

        // Cut after "Hello " (6 glyphs): the second part has "w\u00F6rld" as its text and its clusters from 0, and the letter
        // with a diaeresis (two bytes) is why the clusters go from 1 to 3.
        var left = run.Slice(0, 6);
        var right = run.Slice(6, run.GlyphIds.Length - 6);

        Assert.Equal("Hello ", Encoding.UTF8.GetString(left.Utf8Text));
        Assert.Equal("w\u00F6rld", Encoding.UTF8.GetString(right.Utf8Text));
        Assert.Equal(new uint[] { 0, 1, 3, 4, 5 }, right.Clusters);
    }
}
