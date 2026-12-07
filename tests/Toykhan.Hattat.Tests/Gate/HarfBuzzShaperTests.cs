using System.Collections.Concurrent;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

public class HarfBuzzShaperTests
{
    [Fact]
    public void Latin_text_maps_one_glyph_per_character()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "Mersin 24.300 kg", 12, RunDirection.LeftToRight);
        Assert.Equal(16, run.GlyphIds.Length);
        Assert.DoesNotContain((ushort)0, run.GlyphIds);
        Assert.True(run.Advance > 0);
        Assert.Equal(run.Clusters.OrderBy(c => c), run.Clusters);
    }

    [Fact]
    public void Turkish_letters_are_all_present_in_the_font()
    {
        using var face = TestFonts.Latin();
        Assert.DoesNotContain((ushort)0, HarfBuzzShaper.Shape(face, TestText.Turkish, 12, RunDirection.LeftToRight).GlyphIds);
    }

    [Fact]
    public void Arabic_run_is_in_visual_order_with_descending_clusters()
    {
        using var face = TestFonts.Arabic();
        var run = HarfBuzzShaper.Shape(face, TestText.ArabicNoLigature, 12, RunDirection.RightToLeft);
        Assert.DoesNotContain((ushort)0, run.GlyphIds);
        Assert.Equal(run.Clusters.OrderByDescending(c => c), run.Clusters);

        // This font draws dots as separate mark glyphs placed over their base, so glyph positions are
        // not monotonic one by one; the leftmost position of each cluster is.
        var clusterStarts = run.Clusters.Zip(run.X).GroupBy(p => p.First).Select(g => g.Min(p => p.Second)).ToArray();
        Assert.True(run.GlyphIds.Length > clusterStarts.Length, "expected clusters with more than one glyph");
        Assert.Equal(clusterStarts.OrderBy(x => x), clusterStarts);
    }

    [Fact]
    public void Lam_alef_becomes_a_single_glyph_in_a_font_with_ligatures()
    {
        using var face = TestFonts.ArabicLigature();
        var run = HarfBuzzShaper.Shape(face, "\u0644\u0627", 12, RunDirection.RightToLeft);
        Assert.Single(run.GlyphIds);
        Assert.Equal(0u, run.Clusters[0]);
    }

    [Fact]
    public void Lam_alef_stays_two_glyphs_in_a_font_without_ligatures()
    {
        using var face = TestFonts.Arabic();
        var run = HarfBuzzShaper.Shape(face, "\u0644\u0627", 12, RunDirection.RightToLeft);
        Assert.Equal(2, run.GlyphIds.Length);
        Assert.Equal(new uint[] { 2, 0 }, run.Clusters);
    }

    [Fact]
    public void Chinese_text_maps_one_glyph_per_character()
    {
        using var face = TestFonts.Cjk();
        var run = HarfBuzzShaper.Shape(face, TestText.Chinese, 12, RunDirection.LeftToRight);
        Assert.Equal(9, run.GlyphIds.Length);
        Assert.DoesNotContain((ushort)0, run.GlyphIds);
    }

    [Fact]
    public void Advance_scales_linearly_with_size()
    {
        using var face = TestFonts.Latin();
        var a = HarfBuzzShaper.Shape(face, "Hattat", 10, RunDirection.LeftToRight).Advance;
        var b = HarfBuzzShaper.Shape(face, "Hattat", 20, RunDirection.LeftToRight).Advance;
        Assert.Equal(a * 2, b, 3);
    }

    [Fact]
    public void Empty_text_yields_an_empty_run()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "", 12, RunDirection.LeftToRight);
        Assert.Empty(run.GlyphIds);
        Assert.Equal(0f, run.Advance);
    }

    [Fact]
    public void Unpaired_surrogate_does_not_crash_and_keeps_clusters_inside_the_text()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "A\uD800B", 12, RunDirection.LeftToRight);
        Assert.Equal(3, run.GlyphIds.Length);
        Assert.All(run.Clusters, c => Assert.True(c < run.Utf8Text.Length));
    }

    [Fact]
    public void Very_long_text_is_shaped()
    {
        using var face = TestFonts.Latin();
        var text = string.Concat(Enumerable.Repeat("Hattat ", 20_000));
        Assert.Equal(text.Length, HarfBuzzShaper.Shape(face, text, 12, RunDirection.LeftToRight).GlyphIds.Length);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void Rejects_non_positive_size(float size)
    {
        using var face = TestFonts.Latin();
        Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, "a", size, RunDirection.LeftToRight));
    }

    [Theory]
    [InlineData(10000.5f)]
    [InlineData(float.MaxValue)]
    [InlineData(float.PositiveInfinity)]
    public void Rejects_size_above_the_limit(float size)
    {
        using var face = TestFonts.Latin();
        Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, "a", size, RunDirection.LeftToRight));
    }

    [Fact]
    public void Accepts_the_largest_size()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "a", 10_000f, RunDirection.LeftToRight);
        Assert.Single(run.GlyphIds);
        Assert.True(run.Advance > 0);
    }

    // The empty text case matters: it returns early, and the direction must be checked before that.
    [Theory]
    [InlineData(7, "a")]
    [InlineData(-1, "a")]
    [InlineData(7, "")]
    public void Rejects_undefined_direction(int direction, string text)
    {
        using var face = TestFonts.Latin();
        Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, text, 12, (RunDirection)direction));
    }

    [Fact]
    public void Shaping_the_same_face_from_many_threads_gives_identical_runs()
    {
        using var face = TestFonts.ArabicLigature();
        var expected = HarfBuzzShaper.Shape(face, TestText.ArabicLamAlef, 12, RunDirection.RightToLeft);
        Parallel.For(0, 256, _ =>
        {
            var run = HarfBuzzShaper.Shape(face, TestText.ArabicLamAlef, 12, RunDirection.RightToLeft);
            Assert.Equal(expected.GlyphIds, run.GlyphIds);
            Assert.Equal(expected.X, run.X);
        });
    }

    // Nothing here warms a face up: each face is shaped and subset for the first time by 16 threads at once, which
    // is when HarfBuzz builds the tables it loads lazily. Plain threads with a barrier, not the thread pool: a barrier
    // of 16 opens only when 16 workers run at the same moment, and the pool may start fewer than that.
    [Fact]
    public void Cold_face_shaped_from_many_threads_at_once()
    {
        const int Faces = 50;
        const int Workers = 16;
        var bytes = TestFonts.Bytes("DejaVuSans.ttf");

        using var reference = FontFace.Load(bytes);
        var expected = HarfBuzzShaper.Shape(reference, TestText.ArabicLamAlef, 12, RunDirection.RightToLeft);
        var expectedSubset = FontSubsetter.Subset(reference, expected.GlyphIds);

        for (var n = 0; n < Faces; n++)
        {
            using var face = FontFace.Load(bytes);
            using var barrier = new Barrier(Workers);
            var runs = new GlyphRun?[Workers];
            var subsets = new byte[Workers][];
            var failures = new ConcurrentQueue<Exception>();
            var threads = new Thread[Workers];
            for (var w = 0; w < Workers; w++)
            {
                var slot = w;
                threads[w] = new Thread(() =>
                {
                    try
                    {
                        Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30)), "The other workers did not start.");
                        var run = HarfBuzzShaper.Shape(face, TestText.ArabicLamAlef, 12, RunDirection.RightToLeft);
                        runs[slot] = run;
                        subsets[slot] = FontSubsetter.Subset(face, run.GlyphIds);
                    }
                    catch (Exception ex)
                    {
                        failures.Enqueue(ex);
                    }
                })
                {
                    IsBackground = true,
                };
                threads[w].Start();
            }

            foreach (var thread in threads)
            {
                Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "A worker did not finish.");
            }

            Assert.Empty(failures);
            for (var w = 0; w < Workers; w++)
            {
                Assert.Equal(expected.GlyphIds, runs[w]!.GlyphIds);
                Assert.Equal(expected.X, runs[w]!.X);
                Assert.Equal(expectedSubset, subsets[w]);
            }
        }
    }

    [Fact]
    public void Shaping_matches_the_golden_file_on_every_platform()
    {
        GoldenShaping.AssertMatches("shaping-v1.json");
    }
}
