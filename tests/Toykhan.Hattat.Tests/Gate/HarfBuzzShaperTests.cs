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
        var run = HarfBuzzShaper.Shape(face, "Novels 24.300 pp", 12, RunDirection.LeftToRight);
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

    // ---- the overload that takes a script and a language, and what a layout needs from a run ---------------------------------------

    private const uint Arab = 0x41726162u;
    private const uint Latn = 0x4C61746Eu;

    // The shaping of the first gate is the shaping with no script given (it is guessed from the text) and no language, of
    // the same text: the two overloads give the same run, in every field.
    [Theory]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false)]
    [InlineData("NotoSans-Regular.ttf", "e\u0301 fi office \u200B\t", false)]
    [InlineData("NotoSansArabic-Regular.ttf", TestText.ArabicNoLigature, true)]
    [InlineData("DejaVuSans.ttf", TestText.ArabicLamAlef, true)]
    [InlineData("HattatTestCJK-Regular.otf", TestText.Chinese, false)]
    [InlineData("NotoSans-Regular.ttf", "", false)]
    public void The_old_overload_is_the_new_one_with_no_script_and_no_language(string file, string text, bool rightToLeft)
    {
        using var face = FontFace.Load(TestFonts.Bytes(file));
        var direction = rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight;

        var old = HarfBuzzShaper.Shape(face, text, 12, direction);
        var overload = HarfBuzzShaper.Shape(face, text.AsSpan(), 12, direction, 0, null);

        Assert.Equal(old.GlyphIds, overload.GlyphIds);
        Assert.Equal(old.X, overload.X);
        Assert.Equal(old.Y, overload.Y);
        Assert.Equal(old.Clusters, overload.Clusters);
        Assert.Equal(old.Utf8Text, overload.Utf8Text);
        Assert.Equal(old.Advance, overload.Advance);
        Assert.Equal(old.AdvancesFixed, overload.AdvancesFixed);
        Assert.Equal(old.UnsafeToBreak, overload.UnsafeToBreak);
        Assert.Equal(old.PenX, overload.PenX);
    }

    // The same for text with a surrogate that has no pair, which cannot be written in the data of a test.
    [Fact]
    public void The_old_overload_is_the_new_one_for_an_unpaired_surrogate_too()
    {
        using var face = TestFonts.Latin();

        var old = HarfBuzzShaper.Shape(face, "A\uD800B\uDC00", 12, RunDirection.LeftToRight);
        var overload = HarfBuzzShaper.Shape(face, "A\uD800B\uDC00".AsSpan(), 12, RunDirection.LeftToRight, 0, null);

        Assert.Equal(4, old.GlyphIds.Length);
        Assert.Equal(old.GlyphIds, overload.GlyphIds);
        Assert.Equal(old.Utf8Text, overload.Utf8Text);
        Assert.Equal(old.AdvancesFixed, overload.AdvancesFixed);
        Assert.Equal(new byte[] { 0x41, 0xEF, 0xBF, 0xBD, 0x42, 0xEF, 0xBF, 0xBD }, old.Utf8Text); // each of them is U+FFFD in the text of the run
    }

    // The advance of a glyph for layout is what HarfBuzz gives in font units, as a whole number of 1/64 point at the size, to the
    // nearest. It is worked out here from HarfBuzz's own advances, at sizes that give fractions of all kinds.
    [Theory]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false, 6f)]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false, 12f)]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false, 33.3f)]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false, 100f)]
    [InlineData("NotoSansArabic-Regular.ttf", TestText.ArabicNoLigature, true, 11.7f)]
    [InlineData("DejaVuSans.ttf", TestText.ArabicLamAlef, true, 12f)] // 2048 units to the em
    public void The_advances_for_layout_are_the_advances_of_HarfBuzz_in_1_64_point(string file, string text, bool rightToLeft, float size)
    {
        using var face = FontFace.Load(TestFonts.Bytes(file));

        var run = HarfBuzzShaper.Shape(face, text.AsSpan(), size, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight, 0, null);

        var raw = RawShaping.Shape(face, text, rightToLeft);
        Assert.Equal(raw.Select(glyph => RawShaping.ToFixed(glyph.XAdvance, size, face.UnitsPerEm)), run.AdvancesFixed);
        Assert.Equal(raw.Select(glyph => glyph.UnsafeToBreak), run.UnsafeToBreak);
    }

    // The position of a glyph is where the pen is (the sum of the advances before it) and the offset that the font gives it; the
    // pen of a glyph is that sum alone, and the run is as wide as the pen is at its end. All in points, in the arithmetic of the first gate.
    [Theory]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish, false)]
    [InlineData("NotoSansArabic-Regular.ttf", TestText.ArabicNoLigature, true)]
    [InlineData("DejaVuSans.ttf", TestText.ArabicLamAlef, true)]
    public void The_pen_of_a_glyph_is_the_sum_of_the_advances_before_it(string file, string text, bool rightToLeft)
    {
        using var face = FontFace.Load(TestFonts.Bytes(file));
        var run = HarfBuzzShaper.Shape(face, text.AsSpan(), 12, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight, 0, null);
        var raw = RawShaping.Shape(face, text, rightToLeft);
        var scale = 12.0 / face.UnitsPerEm;

        long pen = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            Assert.Equal((float)(pen * scale), run.PenX[i]);
            Assert.Equal((float)((pen + raw[i].XOffset) * scale), run.X[i]);
            pen += raw[i].XAdvance;
        }

        Assert.Equal((float)(pen * scale), run.Advance);
        Assert.Equal(raw.Length, run.PenX.Length);
    }

    // The language is the one of the buffer: Romanian text has the forms of its own (see ShapedParagraphTests for the
    // paragraph) that the font has for it, and an empty language or one of white space is "undetermined" and not the one of
    // the machine (HarfBuzz takes the language of the locale when it is given an empty one).
    [Theory]
    [InlineData("ro", true)]
    [InlineData("ro-RO", true)]
    [InlineData("RO", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("und", false)]
    [InlineData("tr", false)]
    [InlineData("tr_TR", false)]
    [InlineData("ro_RO", true)]
    [InlineData("ro-", false)]
    [InlineData("ro--RO", false)]
    [InlineData("ro.UTF-8", false)]
    [InlineData("ro\n", false)]
    public void The_language_reaches_HarfBuzz(string? language, bool localized)
    {
        using var face = TestFonts.Latin();
        var cedilla = new[] { (ushort)RawShaping.Nominal(face, 0x015F), (ushort)RawShaping.Nominal(face, 0x0163) };
        var comma = new[] { (ushort)RawShaping.Nominal(face, 0x0219), (ushort)RawShaping.Nominal(face, 0x021B) };

        var run = HarfBuzzShaper.Shape(face, "\u015F\u0163".AsSpan(), 12, RunDirection.LeftToRight, 0, language);

        Assert.Equal(localized ? comma : cedilla, run.GlyphIds);
    }

    // The language of the buffer, itself: a language that the application gives, or "und", never HarfBuzz's own no-language
    // (which is what an empty text gives, and the one that HarfBuzz would replace with the language of the locale of the process:
    // a machine that is set to Romanian would shape the text of an application that gave no language with the Romanian forms,
    // and the same text would look different on two machines). The shaping tests above cannot show this on a machine whose locale
    // is not one with forms of its own.
    [Theory]
    [InlineData(null, "und")]
    [InlineData("", "und")]
    [InlineData(" ", "und")]
    [InlineData("\t\n", "und")]
    [InlineData("und", "und")]
    [InlineData("ro", "ro")]
    [InlineData("tr", "tr")]
    [InlineData("ar-SA", "ar-sa")]
    [InlineData("RO", "ro")]
    [InlineData("tr-TR", "tr-tr")]
    [InlineData("tr_TR", "tr-tr")]
    [InlineData("zh-Hant-TW", "zh-hant-tw")]
    [InlineData("es-419", "es-419")]
    [InlineData("abcdefgh", "abcdefgh")] // eight letters, the longest first part
    [InlineData("ro-abcdefgh-abcdefgh-abcdefgh-abcde", "ro-abcdefgh-abcdefgh-abcdefgh-abcde")] // 35 characters
    [InlineData("ro-abcdefgh-abcdefgh-abcdefgh-abcdef", "und")] // 36 characters
    [InlineData("r", "und")]
    [InlineData("abcdefghi", "und")]
    [InlineData("ro-abcdefghi", "und")]
    [InlineData("r1", "und")]
    [InlineData("-ro", "und")]
    [InlineData("ro-", "und")]
    [InlineData("ro_", "und")]
    [InlineData("ro--RO", "und")]
    [InlineData("ro RO", "und")]
    [InlineData("ro ", "und")]
    [InlineData("ro\u0000RO", "und")]
    [InlineData("ro\u0007", "und")]
    [InlineData("tr.UTF-8", "und")] // a locale name with its suffix
    [InlineData("tr_TR.UTF-8", "und")]
    [InlineData("ro_RO@euro", "und")]
    [InlineData("x-ro", "und")] // a tag for private use
    [InlineData("i-klingon", "und")] // an old registered tag
    [InlineData("ar-x-hbotARA", "ar-x-hbotara")] // private use after a language is kept
    [InlineData("r\u00F6", "und")]
    [InlineData("ro-R\u00D6", "und")]
    [InlineData("\uFF52\uFF4F", "und")] // full-width letters
    public void The_buffer_has_a_language_of_the_application_or_undetermined(string? language, string expected)
    {
        var buffer = HarfBuzzShaper.LanguageOf(language);

        Assert.Equal(expected, buffer.Name, ignoreCase: true);
    }

    // A script that is given is the script of the buffer: the Arabic script for Arabic text is what HarfBuzz guesses too, so the
    // result is the same; the Latin script for the same text gives other glyphs (the letters do not join). A script that
    // says nothing (Common, Inherited, Unknown, none) is left to HarfBuzz, which looks at the text.
    [Fact]
    public void A_script_that_is_given_is_used()
    {
        using var face = TestFonts.Arabic();
        var text = TestText.ArabicNoLigature.AsSpan();
        var guessed = HarfBuzzShaper.Shape(face, text, 12, RunDirection.RightToLeft, 0, null);

        var arabic = HarfBuzzShaper.Shape(face, text, 12, RunDirection.RightToLeft, Arab, null);
        var latin = HarfBuzzShaper.Shape(face, text, 12, RunDirection.RightToLeft, Latn, null);

        Assert.Equal(guessed.GlyphIds, arabic.GlyphIds);
        Assert.NotEqual(guessed.GlyphIds, latin.GlyphIds);
        foreach (var weak in new[] { 0x5A797979u, 0x5A696E68u, 0x5A7A7A7Au }) // Zyyy, Zinh, Zzzz
        {
            Assert.Equal(guessed.GlyphIds, HarfBuzzShaper.Shape(face, text, 12, RunDirection.RightToLeft, weak, null).GlyphIds);
        }
    }

    [Fact]
    public void An_empty_text_gives_an_empty_run_in_every_field()
    {
        using var face = TestFonts.Latin();

        var run = HarfBuzzShaper.Shape(face, ReadOnlySpan<char>.Empty, 12, RunDirection.RightToLeft, Arab, "ar");

        Assert.Empty(run.GlyphIds);
        Assert.Empty(run.X);
        Assert.Empty(run.Y);
        Assert.Empty(run.Clusters);
        Assert.Empty(run.Utf8Text);
        Assert.Empty(run.AdvancesFixed);
        Assert.Empty(run.UnsafeToBreak);
        Assert.Empty(run.PenX);
        Assert.Equal(0f, run.Advance);
        Assert.Equal(RunDirection.RightToLeft, run.Direction);
    }

    [Fact]
    public void The_overload_checks_its_arguments_as_the_first_one_does()
    {
        using var face = TestFonts.Latin();
        const string text = "a";

        Assert.Throws<ArgumentNullException>(() => HarfBuzzShaper.Shape(null!, text.AsSpan(), 12, RunDirection.LeftToRight, 0, null));
        foreach (var size in new[] { 0f, -1f, float.NaN, 10000.5f, float.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, text.AsSpan(), size, RunDirection.LeftToRight, 0, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, ReadOnlySpan<char>.Empty, size, RunDirection.LeftToRight, 0, null));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, text.AsSpan(), 12, (RunDirection)7, 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => HarfBuzzShaper.Shape(face, ReadOnlySpan<char>.Empty, 12, (RunDirection)7, 0, null));
        Assert.NotEmpty(HarfBuzzShaper.Shape(face, text.AsSpan(), 10_000f, RunDirection.LeftToRight, 0, null).GlyphIds);
    }
}
