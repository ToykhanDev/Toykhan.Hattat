using System.Numerics;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The bounds of the glyphs that a face keeps for the ink of a line (see <see cref="TextLineInkTests"/> for what the ink is). The bounds are asked
/// of the font once and kept per face, in pages that are made when a glyph of the page is first used, so what can go wrong is that a glyph gets the
/// bounds of another: one of another face, one on another page, or one that another thread was writing. Every test here lays out text on ONE font
/// collection that stays in use (a cache that is filled by earlier layouts is the thing that is tested) and compares each line with the ink that
/// HarfBuzz gives for the glyphs that the layout put on it, read without the cache.
/// </summary>
public partial class TextLineInkTests
{
    private const double Size = 20;

    // The ink of every line of a layout is the ink that HarfBuzz gives for the glyphs on it.
    private static void AssertEveryLine(TextLayout layout, string text)
    {
        for (var line = 0; line < layout.Lines.Count; line++)
        {
            try
            {
                AssertInk(layout.Lines[line], InkOf(layout, line));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"line {line} of {Describe(text)}: {ex.Message}", ex);
            }
        }
    }

    private static string Describe(string text)
    {
        var builder = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            builder.Append("U+").Append(rune.Value.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
        }

        return builder.ToString();
    }

    // What a glyph of a face is: the id that the character map gives for a code point, and the box of the glyph (the top and the bottom, in
    // font units), or null for a glyph that has no ink.
    private readonly record struct Letter(int CodePoint, uint Glyph, int Top, int Bottom);

    private static Letter? LetterOf(FontFace face, int codePoint)
    {
        if (!face.TryGetGlyph(codePoint, out var glyph) || glyph == 0)
        {
            return null;
        }

        using var lease = face.Acquire();
        return lease.HbFont.TryGetGlyphExtents(glyph, out var extents) && (extents.Width != 0 || extents.Height != 0)
            ? new Letter(codePoint, glyph, extents.YBearing, extents.YBearing + extents.Height)
            : null;
    }

    private static List<Letter> LettersOf(FontFace face, params (int From, int To)[] ranges)
    {
        var letters = new List<Letter>();
        foreach (var (from, to) in ranges)
        {
            for (var codePoint = from; codePoint <= to; codePoint++)
            {
                if (LetterOf(face, codePoint) is { } letter)
                {
                    letters.Add(letter);
                }
            }
        }

        return letters;
    }

    // The ranges of Noto Sans that hold letters with ids over 1024 and under 256: Latin with marks, Greek, Cyrillic and Vietnamese.
    private static readonly (int From, int To)[] LatinRanges = [(0x21, 0x24F), (0x370, 0x3FF), (0x400, 0x52F), (0x1E00, 0x1EFF)];

    private static bool SameInk(Letter one, Letter other) => one.Top == other.Top && one.Bottom == other.Bottom;

    // ---- the ink of a glyph is not another glyph's, whatever the face that it is in or the page that it is on -----------------

    [Fact]
    public void A_glyph_of_a_fallback_font_with_the_id_of_a_glyph_of_the_main_font_has_its_own_ink()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        using var cjk = TestFonts.Cjk();
        var main = LettersOf(latin, (0x41, 0x24F))
            .Where(letter => char.IsLetter((char)letter.CodePoint))
            .GroupBy(letter => letter.Glyph)
            .ToDictionary(group => group.Key, group => group.First());
        var pairs = new List<(Letter Main, Letter Other)>();
        foreach (var fallback in new[] { (Face: arabic, Range: (0x600, 0x6FF)), (Face: cjk, Range: (0x4E00, 0x4F00)) })
        {
            foreach (var other in LettersOf(fallback.Face, fallback.Range))
            {
                // A letter that the main font does not have, or the line would not fall back (a mark would stay with its letter); the two glyphs must
                // have different ink.
                if (char.IsLetter((char)other.CodePoint)
                    && main.TryGetValue(other.Glyph, out var same)
                    && !latin.TryGetGlyph(other.CodePoint, out _)
                    && !SameInk(same, other))
                {
                    pairs.Add((same, other));
                }
            }
        }

        Assert.True(pairs.Count >= 5, $"the test fonts have glyphs of different faces that share an id: {pairs.Count}");
        using var fonts = TestFonts.Collection();
        var style = StyleOf(TestCollections.LatinFamily, Size);
        foreach (var (letter, other) in pairs)
        {
            var own = char.ConvertFromUtf32(other.CodePoint);
            var plain = char.ConvertFromUtf32(letter.CodePoint);
            foreach (var text in new[] { own, plain, plain + own, own + plain })
            {
                var layout = Create(fonts, text, style);
                if (text == plain + own || text == own + plain)
                {
                    Assert.True(
                        layout.LayoutLines[0].Fragments.Select(fragment => fragment.Run.Face).Distinct().Count() == 2,
                        $"two fonts on the line {Describe(text)}");
                }

                AssertEveryLine(layout, text);
            }
        }
    }

    [Fact]
    public void Glyphs_of_one_face_that_are_on_different_pages_of_the_cache_have_their_own_ink()
    {
        using var latin = TestFonts.Latin();
        var letters = LettersOf(latin, LatinRanges);
        Assert.Contains(letters, letter => letter.Glyph >= 1024);
        Assert.Contains(letters, letter => letter.Glyph < 256);

        // Two glyphs with the same low bits and different ink; the ones whose ids go over 1024 are those that a cache that wraps its pages
        // would take for a glyph of an earlier page. One pair is taken for each glyph that is over 255.
        var pairs = new List<(Letter First, Letter Second)>();
        foreach (var group in letters.GroupBy(letter => letter.Glyph & 255))
        {
            var ordered = group.OrderBy(letter => letter.Glyph).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                var earlier = ordered.Take(i).FirstOrDefault(letter => !SameInk(letter, ordered[i]));
                if (earlier.Glyph != 0)
                {
                    pairs.Add((earlier, ordered[i]));
                }
            }
        }

        Assert.True(pairs.Count(pair => pair.Second.Glyph >= 1024) >= 10, $"pairs with an id of 1024 and over: {pairs.Count}");
        Assert.True(pairs.Count(pair => pair.Second.Glyph is >= 256 and < 1024) >= 10, $"pairs with an id from 256 to 1023: {pairs.Count}");
        using var fonts = TestFonts.Collection();
        var style = StyleOf(TestCollections.LatinFamily, Size);
        foreach (var (first, second) in pairs)
        {
            var one = char.ConvertFromUtf32(first.CodePoint);
            var other = char.ConvertFromUtf32(second.CodePoint);
            foreach (var text in new[] { one, other, other + one })
            {
                AssertEveryLine(Create(fonts, text, style), text);
            }
        }
    }

    [Fact]
    public void The_first_use_of_a_glyph_on_a_collection_that_has_been_used_for_other_text_gives_the_ink_of_that_glyph()
    {
        using var latin = TestFonts.Latin();
        var letters = LettersOf(latin, LatinRanges);
        var rng = new Random(20261218);

        // One long run of text over every letter in a random order, in lines of a few letters: the entry of a glyph is read after the entries of
        // the others on its page and the pages next to it were written.
        using var fonts = TestFonts.Collection();
        var style = StyleOf(TestCollections.LatinFamily, Size);
        var order = letters.OrderBy(_ => rng.Next()).ToList();
        for (var start = 0; start < order.Count; start += 4)
        {
            var text = string.Concat(order.Skip(start).Take(4).Select(letter => char.ConvertFromUtf32(letter.CodePoint)));
            AssertEveryLine(Create(fonts, text, style), text);
        }
    }

    // ---- random text over the scripts of the test fonts, on one collection -----------------------------------------------------

    private static readonly string[] Pool =
    [
        "Hgj,pQ \u00C5\u00E9\u00F1\u0141\u0142", // Latin
        "\u0391\u03B2\u03B3\u0394\u03C9\u03C2 \u0410\u0431\u0436\u042F\u0451", // Greek, Cyrillic
        "\u1EA0\u1EA1\u1EA4\u1EAD\u1EC6\u1EE8\u1EF9 \u1EF3", // Vietnamese
        "Q\u030A A\u0323\u0301 x\u0308 e\u0301 o\u0323\u0302", // marks
        "\u0627\u0644\u0639\u0631\u0628\u064A\u0629 \u0628\u064E\u0651 \u0643\u062A\u0627\u0628", // Arabic
        "\u05E9\u05DC\u05D5\u05DD \u05D0\u05B8\u05D1\u05B4 \u05E9\u05C1", // Hebrew
        "\u4E2D\u6587 \u4E2D\u6587\u5B57", // CJK
        "\u2026 - _ , . j y",
    ];

    private static string RandomText(Random rng)
    {
        var builder = new StringBuilder();
        var parts = rng.Next(1, 7);
        for (var i = 0; i < parts; i++)
        {
            var piece = Pool[rng.Next(Pool.Length)];
            var from = rng.Next(piece.Length);
            var length = rng.Next(1, Math.Min(6, piece.Length - from) + 1);
            builder.Append(piece, from, length);
            if (rng.Next(3) == 0)
            {
                builder.Append(' ');
            }
        }

        return builder.ToString();
    }

    private static string[] RandomTexts(int seed, int count)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, count).Select(_ => RandomText(rng)).ToArray();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_text_on_a_collection_that_stays_in_use_has_the_ink_of_its_glyphs(int seed)
    {
        using var fonts = TestFonts.Collection();
        var rng = new Random(seed);
        foreach (var text in RandomTexts(seed, 300))
        {
            var style = StyleOf(TestCollections.LatinFamily, rng.Next(2) == 0 ? Size : 11.5);
            var layout = Create(fonts, text, style);
            AssertEveryLine(layout, text);
        }
    }

    [Fact]
    public void Layouts_that_are_made_on_many_threads_at_once_have_the_ink_of_the_same_layouts_made_one_by_one()
    {
        var texts = RandomTexts(7, 120);
        var style = StyleOf(TestCollections.LatinFamily, Size);
        var expected = new (double Top, double Bottom)[texts.Length][];
        for (var i = 0; i < texts.Length; i++)
        {
            using var fresh = TestFonts.Collection();
            var layout = Create(fresh, texts[i], style);
            expected[i] = layout.Lines.Select(line => (line.InkTop.Points, line.InkBottom.Points)).ToArray();
        }

        // One collection for all the threads, each of them laying the texts out in an order of its own, so that the first use of a glyph is made
        // by a different thread each time and every thread reads entries that the others wrote at the same moment.
        using var shared = TestFonts.Collection();
        ConcurrentWork.Run(8, worker =>
        {
            var order = Enumerable.Range(0, texts.Length).OrderBy(i => (i * (worker + 3) * 7919) % 104729).ToList();
            foreach (var i in order)
            {
                var layout = Create(shared, texts[i], style);
                Assert.Equal(expected[i].Length, layout.Lines.Count);
                for (var line = 0; line < expected[i].Length; line++)
                {
                    Assert.True(
                        layout.Lines[line].InkTop.Points == expected[i][line].Top && layout.Lines[line].InkBottom.Points == expected[i][line].Bottom,
                        $"worker {worker}, {Describe(texts[i])}, line {line}: the bounds are not those of a layout that is made alone");
                }
            }
        });
    }

    // ---- a bound is not widened by noise ---------------------------------------------------------------------------------------

    // The distance that the ink of a glyph of the face goes up from the baseline at a size, in 1/64 of a point, as a whole number if it is one:
    // the size is a number that a double holds exactly, and so are the units of the font, so the product is exact in a decimal.
    private static decimal ExactSteps(int units, decimal size, int unitsPerEm) => units * size * 64 / unitsPerEm;

    [Fact]
    public void A_bound_that_is_a_whole_number_of_steps_is_not_widened_by_the_rounding_of_the_sum_that_makes_it()
    {
        using var latin = TestFonts.Latin();
        using var fonts = TestFonts.Collection();
        var letters = LettersOf(latin, (0x21, 0x7E)).Concat(LettersOf(latin, (0xC0, 0x24F))).ToList();
        var whole = 0;
        var checks = 0;
        for (var quarters = 4; quarters <= 800; quarters++)
        {
            var size = quarters / 4m;
            foreach (var letter in letters)
            {
                var up = ExactSteps(letter.Top, size, latin.UnitsPerEm);
                var down = ExactSteps(-letter.Bottom, size, latin.UnitsPerEm);
                if (up != decimal.Truncate(up) && down != decimal.Truncate(down))
                {
                    continue;
                }

                var text = char.ConvertFromUtf32(letter.CodePoint);
                var layout = Create(fonts, text, StyleOf(TestCollections.LatinFamily, (double)size));
                var line = layout.LayoutLines[0];
                Assert.Single(line.Fragments);
                Assert.Equal((double)size, line.Fragments[0].Run.SizePt);
                var (measuredUp, measuredDown) = InkMeter.Measure(line);
                Assert.Equal((long)decimal.Ceiling(up), measuredUp);
                Assert.Equal((long)decimal.Ceiling(down), measuredDown);
                whole += (up == decimal.Truncate(up) && up != 0 ? 1 : 0) + (down == decimal.Truncate(down) && down != 0 ? 1 : 0);
                checks++;
            }
        }

        Assert.True(checks > 0 && whole > 100, $"cases where a bound is a whole number of steps: {whole} in {checks} glyphs and sizes");
    }
}
