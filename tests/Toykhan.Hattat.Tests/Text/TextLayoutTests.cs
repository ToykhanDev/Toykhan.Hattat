using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The text layout that an application uses: paragraphs, line height and baselines, the number of lines, the ellipsis, measures.
/// What a layout must be is worked out here from the rules of the task, from HarfBuzz itself (RawShaping, which calls HarfBuzzSharp
/// and nothing of the library) and from the tables of the font files (read here, not by HarfBuzz); never from the code under test.
/// Every layout that a test makes is checked by AssertStructure for what holds for any layout.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class TextLayoutTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const double Size = 12;
    private const string Ellipsis = "\U00002026";
    private const uint LatinScript = 0x4C61746E; // Latn
    private const uint ArabicScript = 0x41726162; // Arab

    private const string Fox = "The quick brown fox jumps over the lazy dog. The quick brown fox jumps over the lazy dog. The quick brown fox jumps over the lazy dog.";

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static TextStyle StyleOf(string family = Latin, double size = Size, double? lineHeight = null, int weight = 400) =>
        new() { FontFamily = family, Size = size, LineHeight = lineHeight, Weight = weight };

    // A length in 1/64 of a point, as the layout gives it: whole numbers of them, so there is no rounding here.
    private static int Fx(Length length) => checked((int)Math.Round(length.Points * 64, MidpointRounding.AwayFromZero));

    private static int Fx(double points) => checked((int)Math.Round(points * 64, MidpointRounding.AwayFromZero));

    // The width as the layout takes it: in 1/64 of a point, and a width that an int cannot hold is the largest number but one (the
    // largest is "no width").
    private static int WidthOf(Length width) => (int)Math.Min(Math.Round(width.Points * 64, MidpointRounding.AwayFromZero), int.MaxValue - 1);

    private static TextLayout Create(FontCollection fonts, string text, TextStyle? style = null, TextLayoutOptions? options = null)
    {
        var layout = HangGuard.Run("TextLayout.Create", () => TextLayout.Create(text, style ?? StyleOf(), fonts, options));
        AssertStructure(text, layout, options ?? new TextLayoutOptions());
        return layout;
    }

    // The advance in 1/64 of a point of the text shaped as one, as HarfBuzz gives it, each glyph to the nearest 1/64 point.
    private static int RawAdvance(FontFace face, string text, bool rightToLeft = false, uint? script = null, double size = Size) =>
        RawShaping.Shape(face, text, rightToLeft, script: script).Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, size, face.UnitsPerEm));

    // The same without the spaces that end the text (the text is ASCII): the advance of the glyphs of the characters before them.
    private static int RawInk(FontFace face, string text, uint script)
    {
        var inkBytes = text.TrimEnd(' ').Length;
        return RawShaping.Shape(face, text, false, script: script)
            .Where(glyph => glyph.Cluster < inkBytes)
            .Sum(glyph => RawShaping.ToFixed(glyph.XAdvance, Size, face.UnitsPerEm));
    }

    private static ushort EllipsisGlyph(FontFace face) => (ushort)RawShaping.Nominal(face, 0x2026);

    // The ascent, the descent and the line gap of a font in 1/64 of a point, from the tables of the font file: the tables of the typographic
    // metrics if the font asks for them (bit 7 of fsSelection in the table OS/2), otherwise those of the table hhea.
    private static (int Ascent, int Descent, int Gap) TableMetrics(byte[] font, double size)
    {
        int unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(TestFonts.TableRange(font, "head").Offset + 18));
        var hhea = TestFonts.TableRange(font, "hhea").Offset;
        int ascent = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(hhea + 4));
        int descent = -BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(hhea + 6));
        int gap = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(hhea + 8));
        var os2 = TestFonts.TableRange(font, "OS/2").Offset;
        if ((BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(os2 + 62)) & 0x80) != 0)
        {
            ascent = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(os2 + 68));
            descent = -BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(os2 + 70));
            gap = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(os2 + 72));
        }

        return (RawShaping.ToFixed(ascent, size, unitsPerEm), RawShaping.ToFixed(descent, size, unitsPerEm), RawShaping.ToFixed(gap, size, unitsPerEm));
    }

    // The height of a line and the distance of the baseline from its top for a paragraph that uses the fonts: the largest of each of the
    // three measures, then the height of the style (the font's own: the three added, or the size times the line height), and the baseline
    // in the middle of what is left over, with the whole numbers as the task has them.
    private static (int Height, int Baseline) Vertical(TextStyle style, params string[] files)
    {
        var metrics = files.Select(file => TableMetrics(TestFonts.Bytes(file), style.Size)).ToArray();
        var (ascent, descent, gap) = (metrics.Max(m => m.Ascent), metrics.Max(m => m.Descent), metrics.Max(m => m.Gap));
        var height = style.LineHeight is { } factor ? Fx(style.Size * factor) : ascent + descent + gap;
        return (height, ((height - (ascent + descent)) / 2) + ascent);
    }

    // Where the paragraphs of a text are, worked out from the characters that end a line (a line feed, a carriage return not followed by
    // a line feed, the two together, the line tabulation, the form feed, the next line, the line and the paragraph separator): each
    // paragraph has the character that ends it; a text that ends with one has no empty paragraph after it.
    private static List<(int Start, int Length)> Paragraphs(string text)
    {
        var paragraphs = new List<(int, int)>();
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            var character = text[i++];
            if (character == '\r' && i < text.Length && text[i] == '\n')
            {
                i++;
            }

            if (character is '\n' or '\r' or (char)0x0B or (char)0x0C or (char)0x85 or (char)0x2028 or (char)0x2029)
            {
                paragraphs.Add((start, i - start));
                start = i;
            }
        }

        if (start < text.Length || paragraphs.Count == 0)
        {
            paragraphs.Add((start, text.Length - start));
        }

        return paragraphs;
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

    // What holds for any layout. The lines follow each other in the text, and without a cut they cover it. The measures of the layout are
    // those of its lines. Each line has fragments that follow each other without a gap, whose advances add up to the width of the line and
    // the spaces that hang; those that have text cover the range of the line without a gap or an overlap, and hold the text that the
    // line holds (the fragment of the ellipsis of a cut line has none, and is the last or the first). No line is wider than the width, if
    // that is wide enough for any line of one cluster.
    private static void AssertStructure(string text, TextLayout layout, TextLayoutOptions options)
    {
        Assert.Same(text, layout.Text);
        var count = layout.LineCount;
        Assert.True(count >= 1);
        Assert.Equal(count, layout.Lines.Count);
        Assert.Equal(count, layout.LayoutLines.Count);
        Assert.Equal(count, layout.BaselinesFixed.Count);
        if (options.MaxLines is { } maxLines)
        {
            Assert.True(count <= maxLines);
        }

        var maxWidth = options.MaxWidth is { } width ? WidthOf(width) : int.MaxValue;
        long height = 0;
        long widest = 0;
        var previousEnd = 0;
        for (var i = 0; i < count; i++)
        {
            var line = layout.Lines[i];
            var inner = layout.LayoutLines[i];
            Assert.Equal((inner.TextStart, inner.TextLength), (line.TextStart, line.TextLength));
            Assert.True(line.TextStart >= previousEnd, $"Line {i} starts at {line.TextStart}, before the end of the line before it ({previousEnd}).");
            previousEnd = line.TextStart + line.TextLength;
            Assert.True(previousEnd <= text.Length);
            Assert.Equal(inner.WidthFixed / 64.0, line.Width.Points);
            Assert.Equal(layout.BaselinesFixed[i] / 64.0, line.Baseline.Points);
            widest = Math.Max(widest, inner.WidthFixed);
            height += Fx(line.Height);

            long advance = 0;
            for (var f = 0; f < inner.Fragments.Count; f++)
            {
                var fragment = inner.Fragments[f];
                if (f > 0)
                {
                    Assert.Equal(inner.Fragments[f - 1].XFixed + (long)inner.Fragments[f - 1].AdvanceFixed, fragment.XFixed);
                }

                advance += fragment.AdvanceFixed;
                Assert.Equal(fragment.AdvanceFixed, fragment.Run.AdvancesFixed.Sum(value => (long)value));
                Assert.NotEmpty(fragment.Run.GlyphIds);
            }

            Assert.Equal(inner.WidthFixed + (long)inner.TrailingWhitespaceFixed, advance);

            var at = line.TextStart;
            foreach (var fragment in inner.Fragments.Where(fragment => fragment.TextLength > 0).OrderBy(fragment => fragment.TextStart))
            {
                Assert.Equal(at, fragment.TextStart);
                at += fragment.TextLength;

                // The glyphs are those of the text of the fragment; the last fragment of a line that is cut may have the ellipsis after it.
                var shaped = ShapedText(text.Substring(fragment.TextStart, fragment.TextLength));
                var run = Encoding.UTF8.GetString(fragment.Run.Utf8Text);
                Assert.StartsWith(shaped, run, StringComparison.Ordinal);
                Assert.Contains(run[shaped.Length..], new[] { string.Empty, Ellipsis, "..." });
            }

            Assert.Equal(previousEnd, at);
            Assert.True(inner.Fragments.Count(fragment => fragment.TextLength == 0 && fragment.TextStart == previousEnd) <= 1);

            // A width that is wider than any cluster that is drawn: every line fits in it.
            if (options.MaxWidth is { } limit && limit.Points >= 40)
            {
                Assert.True(inner.WidthFixed <= maxWidth, $"Line {i} is {inner.WidthFixed} wide and the width is {maxWidth}.");
            }
        }

        Assert.Equal(widest / 64.0, layout.Width.Points);
        Assert.Equal(height / 64.0, layout.Height.Points);

        if (!layout.IsTruncated)
        {
            var position = 0;
            foreach (var line in layout.Lines)
            {
                Assert.Equal(position, line.TextStart);
                position += line.TextLength;
            }

            Assert.Equal(text.Length, position);
        }
    }

    private static string LineText(TextLayout layout, int line) =>
        layout.Text.Substring(layout.Lines[line].TextStart, layout.Lines[line].TextLength);

    private static LineFragment MarkOf(TextLayout layout, int line) =>
        layout.LayoutLines[line].Fragments.Single(fragment => fragment.TextLength == 0);

    // A fragment as text: what it has of the source, where it is drawn, how far it advances and its glyphs (numbers and commas). Fragments are compared
    // as the text, so that OrdinalAssert.Equal, which takes strings, tells two of them apart.
    private static string KeyOf(LineFragment fragment) =>
        string.Create(CultureInfo.InvariantCulture, $"{fragment.TextStart} {fragment.TextLength} {fragment.XFixed} {fragment.AdvanceFixed} {string.Join(',', fragment.Run.GlyphIds)}");

    // Everything about a layout that a test compares, as text, written with the invariant culture (the same layout is the same text
    // whatever the culture of the thread is).
    private static string Describe(TextLayout layout) =>
        string.Join("|", layout.Lines.Select((line, i) =>
            FormattableString.Invariant($"{line.TextStart},{line.TextLength},{line.Width.Points},{line.Baseline.Points},{line.Height.Points},{line.IsRightToLeft}:") +
            string.Join(";", layout.LayoutLines[i].Fragments.Select(fragment =>
                FormattableString.Invariant($"{fragment.TextStart},{fragment.TextLength},{fragment.Level},{fragment.XFixed},{fragment.AdvanceFixed},{string.Join(',', fragment.Run.GlyphIds)}")))))
        + FormattableString.Invariant($"#{layout.Width.Points},{layout.Height.Points},{layout.IsTruncated},") + string.Join("~", layout.Warnings.Select(warning => warning.Message));

    // ---- an empty text ------------------------------------------------------------------------------------------------

    [Fact]
    public void Empty_text_has_one_line_and_font_height()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, string.Empty);

        Assert.Equal(1, layout.LineCount);
        var line = Assert.Single(layout.Lines);
        Assert.Equal(Length.Zero, layout.Width);
        Assert.True(layout.Height > Length.Zero);
        Assert.False(layout.IsTruncated);
        Assert.Empty(layout.Warnings);
        Assert.Equal((0, 0), (line.TextStart, line.TextLength));
        Assert.Equal(Length.Zero, line.Width);
        Assert.False(line.IsRightToLeft);
        Assert.Empty(layout.LayoutLines[0].Fragments);

        var (height, baseline) = Vertical(StyleOf(), "NotoSans-Regular.ttf");
        Assert.Equal(height / 64.0, layout.Height.Points);
        Assert.Equal(layout.Height, line.Height);
        Assert.Equal(baseline, layout.BaselinesFixed[0]);
    }

    [Fact]
    public void An_empty_text_has_the_direction_that_is_asked_for_and_the_height_of_the_style()
    {
        using var fonts = TestCollections.LatinArabic();

        var rightToLeft = Create(fonts, string.Empty, options: new TextLayoutOptions { Direction = TextDirection.RightToLeft });
        Assert.True(rightToLeft.Lines[0].IsRightToLeft);

        var tall = Create(fonts, string.Empty, StyleOf(size: 10, lineHeight: 2));
        Assert.Equal(20, tall.Height.Points);
        Assert.Equal(20, tall.Lines[0].Height.Points);
    }

    // ---- measures ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Single_line_metrics()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        var layout = Create(fonts, "Hattat");

        var line = Assert.Single(layout.Lines);
        var expected = RawAdvance(latin, "Hattat", script: LatinScript);
        Assert.Equal(expected / 64.0, layout.Width.Points);
        Assert.True(Math.Abs(layout.Width.Points - (expected / 64.0)) <= 1 / 64.0);
        Assert.Equal(layout.Width, line.Width);
        Assert.True(line.Baseline < line.Height);
        Assert.Equal(layout.Height, line.Height);
        Assert.False(line.IsRightToLeft);
        Assert.Equal((0, 6), (line.TextStart, line.TextLength));

        var (height, baseline) = Vertical(StyleOf(), "NotoSans-Regular.ttf");
        Assert.Equal(height / 64.0, line.Height.Points);
        Assert.Equal(baseline / 64.0, line.Baseline.Points);
        Assert.Equal(baseline, layout.BaselinesFixed[0]);
    }

    [Fact]
    public void Explicit_line_height()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf(size: 10, lineHeight: 1.5);

        var layout = Create(fonts, "a\nb\nc", style);

        Assert.Equal(3, layout.LineCount);
        Assert.Equal(45, layout.Height.Points);
        Assert.All(layout.Lines, line => Assert.Equal(15, line.Height.Points));

        // The baseline of each line is in the middle of what the line has over the ascent and the descent of the font, below its top.
        var (height, baseline) = Vertical(style, "NotoSans-Regular.ttf");
        Assert.Equal(15 * 64, height);
        Assert.Equal(new[] { baseline, height + baseline, (2 * height) + baseline }, layout.BaselinesFixed);
        Assert.Equal(layout.BaselinesFixed.Select(value => value / 64.0), layout.Lines.Select(line => line.Baseline.Points));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.8)]
    [InlineData(1.0)]
    [InlineData(1.2)]
    [InlineData(1.333)]
    [InlineData(2.0)]
    [InlineData(10.0)]
    [InlineData(0.01)]
    public void A_line_height_sets_the_height_of_the_lines_and_puts_the_font_in_the_middle_of_them(double factor)
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf(size: 11, lineHeight: factor);

        var layout = Create(fonts, "one\ntwo", style);

        var (height, baseline) = Vertical(style, "NotoSans-Regular.ttf");
        Assert.Equal(Fx(11 * factor), height);
        Assert.Equal(new[] { baseline, height + baseline }, layout.BaselinesFixed);
        Assert.Equal(2 * height / 64.0, layout.Height.Points);
        Assert.All(layout.Lines, line => Assert.Equal(height / 64.0, line.Height.Points));
    }

    [Fact]
    public void A_baseline_that_is_farther_from_the_top_than_an_int_can_count_stops_at_the_largest_number()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf(size: 10_000, lineHeight: 10); // every line is 100,000 points high
        var text = string.Join("\n", Enumerable.Repeat("a", 400));

        // Not made by Create of the helpers: they check that the baselines are the lengths, which they are not where they stop.
        var layout = HangGuard.Run("TextLayout.Create", () => TextLayout.Create(text, style, fonts));

        // 400 lines of 100,000 points are 40 million points; 1/64 of a point counts to 33,554,431 points in an int. The lengths are exact.
        var (height, baseline) = Vertical(style, "NotoSans-Regular.ttf");
        Assert.Equal(400, layout.LineCount);
        Assert.Equal(40_000_000, layout.Height.Points);
        Assert.Equal(baseline, layout.BaselinesFixed[0]);
        Assert.Equal(int.MaxValue, layout.BaselinesFixed[^1]);
        Assert.True(layout.BaselinesFixed.Zip(layout.BaselinesFixed.Skip(1)).All(pair => pair.First <= pair.Second));
        Assert.Equal(((399L * height) + baseline) / 64.0, layout.Lines[^1].Baseline.Points);
        Assert.True(layout.Lines[^1].Baseline.Points > int.MaxValue / 64.0);
    }

    [Fact]
    public void Without_a_line_height_the_height_is_the_ascent_the_descent_and_the_line_gap_of_the_font_added()
    {
        using var fonts = new FontCollection();
        fonts.Add(TestFonts.Bytes("DejaVuSans.ttf"));
        var family = Assert.Single(fonts.Families);

        // DejaVu Sans has other typographic metrics than those of hhea (the line gap of 410 against 0), and does not ask for them.
        var layout = Create(fonts, "Hello", StyleOf(family));

        var (ascent, descent, gap) = TableMetrics(TestFonts.Bytes("DejaVuSans.ttf"), Size);
        Assert.Equal(0, gap);
        Assert.Equal(ascent + descent, Fx(layout.Height));
        Assert.Equal(ascent, layout.BaselinesFixed[0]);
    }

    [Fact]
    public void The_typographic_metrics_are_used_when_the_font_asks_for_them()
    {
        // The same font with the bit that asks for them set (the checksum of a table is not read): the ascent, the descent and the gap
        // are those of the typographic metrics, which are far from those of hhea.
        var font = TestFonts.Bytes("DejaVuSans.ttf");
        var os2 = TestFonts.TableRange(font, "OS/2").Offset;
        Assert.Equal(0, font[os2 + 63] & 0x80);
        font[os2 + 63] |= 0x80;
        using var fonts = new FontCollection();
        fonts.Add(font);
        var (ascent, descent, gap) = TableMetrics(font, Size);
        Assert.Equal(RawShaping.ToFixed(410, Size, 2048), gap);

        var layout = Create(fonts, "Hello", StyleOf(Assert.Single(fonts.Families)));

        Assert.Equal(ascent + descent + gap, Fx(layout.Height));
        Assert.Equal((gap / 2) + ascent, layout.BaselinesFixed[0]);
        Assert.NotEqual(TableMetrics(TestFonts.Bytes("DejaVuSans.ttf"), Size).Ascent, ascent);
    }

    [Theory]
    [InlineData("NotoSans-Regular.ttf", "Hello")]
    [InlineData("NotoSansArabic-Regular.ttf", "ناشر")]
    [InlineData("HattatTestCJK-Regular.otf", "文物")]
    [InlineData("DejaVuSans.ttf", "Hello")]
    public void The_height_of_a_line_is_that_of_the_font_that_the_text_is_in(string file, string text)
    {
        // The font of the text is the one that has its characters, whatever family is asked for first.
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSansArabic-Regular.ttf", "HattatTestCJK-Regular.otf", "DejaVuSans.ttf");
        var family = file switch
        {
            "NotoSans-Regular.ttf" => TestCollections.LatinFamily,
            "NotoSansArabic-Regular.ttf" => TestCollections.ArabicFamily,
            "HattatTestCJK-Regular.otf" => TestCollections.CjkFamily,
            _ => "DejaVu Sans",
        };

        var layout = Create(fonts, text, StyleOf(family));

        var (height, baseline) = Vertical(StyleOf(family), file);
        Assert.Equal(height / 64.0, layout.Height.Points);
        Assert.Equal(baseline, layout.BaselinesFixed[0]);
    }

    [Fact]
    public void A_paragraph_that_uses_two_fonts_has_the_largest_metrics_of_each_kind()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, TestText.MixedParagraph);

        // Noto Sans Arabic has the larger ascent and the larger descent: they are those of the paragraph, though most of it is Latin.
        var (height, baseline) = Vertical(StyleOf(), "NotoSans-Regular.ttf", "NotoSansArabic-Regular.ttf");
        var latinOnly = Vertical(StyleOf(), "NotoSans-Regular.ttf");
        Assert.True(height > latinOnly.Height);
        Assert.Equal(height / 64.0, layout.Height.Points);
        Assert.Equal(baseline, layout.BaselinesFixed[0]);
    }

    [Fact]
    public void Each_paragraph_has_the_height_of_its_own_fonts()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "abc\nناشر\nabc");

        var latin = Vertical(StyleOf(), "NotoSans-Regular.ttf");
        var arabic = Vertical(StyleOf(), "NotoSansArabic-Regular.ttf");
        Assert.True(arabic.Height > latin.Height);
        Assert.Equal(new[] { latin.Height / 64.0, arabic.Height / 64.0, latin.Height / 64.0 }, layout.Lines.Select(line => line.Height.Points));
        Assert.Equal(
            new[] { latin.Baseline, latin.Height + arabic.Baseline, latin.Height + arabic.Height + latin.Baseline },
            layout.BaselinesFixed);
        Assert.Equal((latin.Height + arabic.Height + latin.Height) / 64.0, layout.Height.Points);
    }

    [Fact]
    public void An_explicit_line_height_is_the_same_for_every_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf(lineHeight: 1.5);

        var layout = Create(fonts, "abc\nناشر\nabc", style);

        Assert.All(layout.Lines, line => Assert.Equal(Fx(18) / 64.0, line.Height.Points));
        Assert.Equal(3 * 18, layout.Height.Points);
    }

    [Fact]
    public void The_width_is_that_of_the_widest_line_and_does_not_count_the_spaces_that_hang()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        var layout = Create(fonts, "short\nmuch longer line   \nmid length");

        Assert.Equal(3, layout.LineCount);
        Assert.True(layout.Lines[1].Width > layout.Lines[0].Width && layout.Lines[1].Width > layout.Lines[2].Width);
        Assert.Equal(layout.Lines[1].Width, layout.Width);
        Assert.Equal(RawInk(latin, "much longer line   ", LatinScript), Fx(layout.Width));
        Assert.Equal(RawAdvance(latin, "much longer line   ", script: LatinScript), layout.LayoutLines[1].WidthFixed + layout.LayoutLines[1].TrailingWhitespaceFixed);
        Assert.True(layout.LayoutLines[1].TrailingWhitespaceFixed > 0);
    }

    // ---- paragraphs -------------------------------------------------------------------------------------------------

    public static TheoryData<string> TextsWithBreaks => new()
    {
        "a\nb\r\nc\U00002029d",
        "a\n",
        "a\n\nb",
        "\n",
        "\n\n",
        "\n\n\n",
        "a\r\n",
        "a\r\n\r\nb",
        "a\r",
        "a\r\rb",
        "a\rb\nc\r\nd",
        "a\U0000000Bb",
        "a\U0000000Cb",
        "a\U00000085b",
        "a\U00002028b",
        "a\U00002029",
        "\U00002029\U00002029",
        "line one\nكتاب النثر\nReading 123\n",
        "no break at all",
    };

    [Theory]
    [MemberData(nameof(TextsWithBreaks))]
    public void Paragraphs_split_on_mandatory_breaks(string text)
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, text);

        Assert.Equal(Paragraphs(text), layout.Lines.Select(line => (line.TextStart, line.TextLength)));
        Assert.Equal(Paragraphs(text).Count, layout.LineCount);
        Assert.False(layout.IsTruncated);
    }

    [Fact]
    public void The_paragraphs_of_the_examples_of_the_task_have_the_lines_that_it_gives()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(4, Create(fonts, "a\nb\r\nc\U00002029d").LineCount);
        Assert.Equal(1, Create(fonts, "a\n").LineCount);
        Assert.Equal(3, Create(fonts, "a\n\nb").LineCount);
        Assert.Equal([(0, 2), (2, 3), (5, 2), (7, 1)], Create(fonts, "a\nb\r\nc\U00002029d").Lines.Select(line => (line.TextStart, line.TextLength)));
    }

    [Fact]
    public void A_paragraph_wraps_into_lines_and_the_text_is_covered_without_a_gap()
    {
        using var fonts = TestCollections.LatinArabic();
        var text = Fox + "\n\n" + Fox;

        var layout = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(160) });

        Assert.True(layout.LineCount > 6);
        Assert.False(layout.IsTruncated);
        Assert.Equal(text, string.Concat(Enumerable.Range(0, layout.LineCount).Select(i => LineText(layout, i))));
        Assert.Equal(1, layout.Lines.Count(line => line.TextLength == 1 && text[line.TextStart] == '\n' && line.Width == Length.Zero));
    }

    [Fact]
    public void Each_paragraph_resolves_its_own_direction()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "abc\nناشر");

        Assert.Equal(2, layout.LineCount);
        Assert.False(layout.Lines[0].IsRightToLeft);
        Assert.True(layout.Lines[1].IsRightToLeft);

        var other = Create(fonts, "ناشر\nabc\n123");
        Assert.Equal(new[] { true, false, false }, other.Lines.Select(line => line.IsRightToLeft));

        var wrapped = Create(fonts, "كتاب النثر للقراءة كتاب النثر للقراءة\nabc def ghi jkl mno pqr stu", options: new TextLayoutOptions { MaxWidth = Length.Pt(60) });
        Assert.True(wrapped.LineCount > 4);
        Assert.All(wrapped.Lines.Where(line => line.TextStart < 38), line => Assert.True(line.IsRightToLeft));
        Assert.All(wrapped.Lines.Where(line => line.TextStart >= 38), line => Assert.False(line.IsRightToLeft));
    }

    [Fact]
    public void A_direction_that_is_given_is_the_direction_of_every_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();

        var leftToRight = Create(fonts, "abc\nناشر", options: new TextLayoutOptions { Direction = TextDirection.LeftToRight });
        Assert.All(leftToRight.Lines, line => Assert.False(line.IsRightToLeft));

        var rightToLeft = Create(fonts, "abc\nناشر", options: new TextLayoutOptions { Direction = TextDirection.RightToLeft });
        Assert.All(rightToLeft.Lines, line => Assert.True(line.IsRightToLeft));
    }

    [Fact]
    public void Explicit_direction_overrides()
    {
        using var fonts = TestCollections.LatinArabic();
        var options = new TextLayoutOptions { Direction = TextDirection.RightToLeft, MaxWidth = Length.Pt(100), Align = TextAlign.Start };

        var layout = Create(fonts, "abc", options: options);

        Assert.True(layout.Lines[0].IsRightToLeft);
        var fragment = Assert.Single(layout.LayoutLines[0].Fragments);
        Assert.Equal(100 * 64, fragment.XFixed + fragment.AdvanceFixed); // flush with the right edge
        Assert.Equal(100 * 64 - layout.LayoutLines[0].WidthFixed, fragment.XFixed);

        var end = Create(fonts, "abc", options: options with { Align = TextAlign.End });
        Assert.Equal(0, end.LayoutLines[0].Fragments[0].XFixed);

        var automatic = Create(fonts, "abc", options: options with { Direction = TextDirection.Auto });
        Assert.False(automatic.Lines[0].IsRightToLeft);
        Assert.Equal(0, automatic.LayoutLines[0].Fragments[0].XFixed);
    }

    // ---- alignment ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Novels", TextDirection.Auto, true)]
    [InlineData("Novels", TextDirection.Auto, false)]
    [InlineData("كتاب النثر", TextDirection.Auto, true)]
    [InlineData("كتاب النثر", TextDirection.Auto, false)]
    [InlineData("Paperback كتاب النثر", TextDirection.RightToLeft, true)]
    [InlineData("Paperback كتاب النثر", TextDirection.RightToLeft, false)]
    public void Lines_are_aligned_in_the_width_whether_or_not_they_are_wrapped(string text, TextDirection direction, bool wrap)
    {
        using var fonts = TestCollections.LatinArabic();
        var rightToLeft = Create(fonts, text, options: new TextLayoutOptions { Direction = direction }).Lines[0].IsRightToLeft;

        foreach (var align in new[] { TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center })
        {
            var layout = Create(fonts, text, options: new TextLayoutOptions { Direction = direction, MaxWidth = Length.Pt(200), Wrap = wrap, Align = align });

            var line = Assert.Single(layout.LayoutLines);
            var edge = align switch
            {
                TextAlign.Start => rightToLeft ? TextAlign.Right : TextAlign.Left,
                TextAlign.End => rightToLeft ? TextAlign.Left : TextAlign.Right,
                _ => align,
            };
            var free = (200 * 64) - line.WidthFixed;
            var inkLeft = edge switch
            {
                TextAlign.Right => free,
                TextAlign.Center => free >> 1,
                _ => 0,
            };
            Assert.Equal(inkLeft, line.Fragments.Min(fragment => fragment.XFixed));
            Assert.Equal(inkLeft + (long)line.WidthFixed, line.Fragments.Max(fragment => fragment.XFixed + (long)fragment.AdvanceFixed));
        }
    }

    [Fact]
    public void A_line_that_is_not_wrapped_is_aligned_as_the_line_builder_aligns_one_that_is_wrapped()
    {
        using var fonts = TestCollections.LatinArabic();
        foreach (var text in new[] { "Hattat", "كتاب النثر", "Paperback كتاب النثر Reading 123", "alpha   " })
        {
            foreach (var align in new[] { TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center })
            {
                var wrapped = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(333), Align = align });
                var plain = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(333), Align = align, Wrap = false });

                Assert.Equal(
                    wrapped.LayoutLines[0].Fragments.Select(fragment => (fragment.TextStart, fragment.TextLength, fragment.Level, fragment.XFixed, fragment.AdvanceFixed)),
                    plain.LayoutLines[0].Fragments.Select(fragment => (fragment.TextStart, fragment.TextLength, fragment.Level, fragment.XFixed, fragment.AdvanceFixed)));
            }
        }
    }

    [Fact]
    public void Without_a_width_the_lines_start_at_the_left_edge_whatever_the_alignment()
    {
        using var fonts = TestCollections.LatinArabic();

        foreach (var align in new[] { TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center })
        {
            var layout = Create(fonts, "short\nlonger line of text\nناشر", options: new TextLayoutOptions { Align = align });

            Assert.Equal(3, layout.LineCount);
            Assert.All(layout.LayoutLines, line => Assert.Equal(0, line.Fragments.Min(fragment => fragment.XFixed)));
        }
    }

    [Fact]
    public void Lines_that_are_wrapped_are_aligned_one_by_one()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(120), Align = TextAlign.Right });

        Assert.True(layout.LineCount > 3);
        foreach (var line in layout.LayoutLines)
        {
            Assert.Equal(120 * 64, line.Fragments.Max(fragment => fragment.XFixed + (long)fragment.AdvanceFixed) - line.TrailingWhitespaceFixed);
        }
    }

    // ---- the number of lines and the ellipsis -------------------------------------------------------------------------

    [Fact]
    public void MaxLines_truncates_and_adds_ellipsis()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var full = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(150) });
        Assert.True(full.LineCount > 2);

        var layout = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(150), MaxLines = 2 });

        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(Fox, layout.Text);
        Assert.True(layout.Lines[1].Width <= Length.Pt(150));
        Assert.True(layout.Width <= Length.Pt(150));

        // The first line is the first line of the text that is not cut; the second starts where it does and keeps less of it.
        Assert.Equal((full.Lines[0].TextStart, full.Lines[0].TextLength), (layout.Lines[0].TextStart, layout.Lines[0].TextLength));
        OrdinalAssert.Equal(full.LayoutLines[0].Fragments.Select(KeyOf), layout.LayoutLines[0].Fragments.Select(KeyOf));
        Assert.Equal(full.Lines[1].TextStart, layout.Lines[1].TextStart);
        Assert.True(layout.Lines[1].TextLength > 0 && layout.Lines[1].TextLength <= full.Lines[1].TextLength);
        Assert.StartsWith(LineText(layout, 1), LineText(full, 1), StringComparison.Ordinal);
        Assert.Equal(full.Height / full.LineCount * 2, layout.Height);

        // The last glyph of the last line is the ellipsis, in a fragment that has no text of the source and comes after the text.
        var last = layout.LayoutLines[1].Fragments[^1];
        Assert.Equal(EllipsisGlyph(latin), last.Run.GlyphIds[^1]);
        Assert.Equal(0, last.TextLength);
        Assert.Equal(layout.Lines[1].TextStart + layout.Lines[1].TextLength, last.TextStart);
        Assert.Equal(Ellipsis, Encoding.UTF8.GetString(last.Run.Utf8Text));
        Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.Run.GlyphIds.Contains(EllipsisGlyph(latin)));
    }

    // A known limit (docs/text-layout.md): the line that is cut is analyzed for direction on its own. The Arabic letters of the line before make
    // the digits of the whole line Arabic numbers (rule W2 of UAX #9), which do not join around the plus sign; the cut line does not see them.
    [Fact]
    public void The_line_that_is_cut_is_read_without_the_letters_of_the_lines_before_it()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "مستشفيات 1+2 مستشفيات";
        var width = Length.Pt(Create(fonts, "مستشفيات").Lines[0].Width.Points + 1);

        var whole = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = width });
        var cut = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = width, MaxLines = 2 });

        Assert.True(cut.IsTruncated);
        Assert.Equal("2+1", DigitsAsSeen(whole.LayoutLines[1]), StringComparer.Ordinal);
        Assert.Equal("1+2", DigitsAsSeen(cut.LayoutLines[1]), StringComparer.Ordinal);
    }

    // The digits and plus signs of a line from left to right: the fragments and the glyphs of each run are in that order.
    private static string DigitsAsSeen(LayoutLine line) =>
        string.Concat(line.Fragments.SelectMany(fragment => Enumerable.Range(0, fragment.Run.GlyphIds.Length)
            .Select(glyph => Encoding.UTF8.GetString(fragment.Run.Utf8Text.ToArray().AsSpan((int)fragment.Run.Clusters[glyph]))[0])
            .Where(character => character is '1' or '2' or '+')));

    [Fact]
    public void The_ellipsis_leaves_the_longest_text_that_fits()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        var tried = 0;
        for (var points = 100; points <= 220; points += 3)
        {
            var width = Length.Pt(points);
            var layout = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = width, MaxLines = 2 });
            var full = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = width });

            // The text that is kept and the ellipsis fit; any more of the line, up to a letter, and the ellipsis do not.
            var kept = LineText(layout, 1);
            var line = layout.Lines[1];
            Assert.True(RawAdvance(latin, kept + Ellipsis, script: LatinScript) <= Fx(width));
            Assert.Equal(RawAdvance(latin, kept + Ellipsis, script: LatinScript) / 64.0, line.Width.Points);
            var longer = Enumerable.Range(line.TextLength + 1, Math.Max(full.Lines[1].TextLength - line.TextLength, 0))
                .Where(length => Fox[line.TextStart + length - 1] != ' ')
                .ToList();
            Assert.All(longer, length => Assert.True(
                RawAdvance(latin, Fox.Substring(line.TextStart, length) + Ellipsis, script: LatinScript) > Fx(width),
                $"At {points} pt, {length} characters fit too."));
            tried += longer.Count;
        }

        Assert.True(tried > 20, "The widths do not cut the line, so that the test shows nothing.");
    }

    [Fact]
    public void MaxLines_without_ellipsis_cuts_at_the_line_end()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var full = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(150) });

        var layout = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(150), MaxLines = 2, Ellipsis = false });

        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal((full.Lines[i].TextStart, full.Lines[i].TextLength, full.Lines[i].Width), (layout.Lines[i].TextStart, layout.Lines[i].TextLength, layout.Lines[i].Width));
            OrdinalAssert.Equal(full.LayoutLines[i].Fragments.Select(KeyOf), layout.LayoutLines[i].Fragments.Select(KeyOf));
        }

        Assert.DoesNotContain(layout.LayoutLines[1].Fragments, fragment => fragment.Run.GlyphIds.Contains(EllipsisGlyph(latin)));
    }

    [Fact]
    public void The_lines_that_are_kept_without_an_ellipsis_are_the_lines_of_the_text_that_is_not_cut()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "Line one\nLine two\nLine three";
        var full = Create(fonts, text);

        var kept = Create(fonts, text, options: new TextLayoutOptions { MaxLines = 2, Ellipsis = false });

        // Not made again: the last line that is kept is a line that ends its paragraph, and ends at a mandatory break still.
        static (int, int, int, int, bool) Measures(LayoutLine line) =>
            (line.TextStart, line.TextLength, line.WidthFixed, line.TrailingWhitespaceFixed, line.EndsWithMandatoryBreak);
        Assert.True(kept.IsTruncated);
        Assert.Equal(full.LayoutLines.Take(2).Select(Measures), kept.LayoutLines.Select(Measures));
        Assert.All(kept.LayoutLines, line => Assert.True(line.EndsWithMandatoryBreak));
    }

    [Fact]
    public void Text_that_fits_is_not_truncated()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "Book Corner 24.300 pp";

        foreach (var options in new[]
        {
            new TextLayoutOptions(),
            new TextLayoutOptions { MaxWidth = Length.Pt(300) },
            new TextLayoutOptions { MaxWidth = Length.Pt(300), MaxLines = 1 },
            new TextLayoutOptions { MaxWidth = Length.Pt(300), MaxLines = 5, Wrap = false },
            new TextLayoutOptions { MaxLines = 1, Ellipsis = false },
        })
        {
            var layout = Create(fonts, text, options: options);

            Assert.False(layout.IsTruncated);
            Assert.Equal(1, layout.LineCount);
            Assert.Equal((0, text.Length), (layout.Lines[0].TextStart, layout.Lines[0].TextLength));
            Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.Run.GlyphIds.Contains(EllipsisGlyph(latin)));
            Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);
        }
    }

    [Fact]
    public void A_text_that_has_exactly_the_number_of_lines_that_are_allowed_is_not_truncated()
    {
        using var fonts = TestCollections.LatinArabic();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(150) };
        var full = Create(fonts, Fox, options: options);

        var exact = Create(fonts, Fox, options: options with { MaxLines = full.LineCount });
        var one = Create(fonts, Fox, options: options with { MaxLines = full.LineCount - 1 });

        Assert.False(exact.IsTruncated);
        Assert.Equal(Describe(full), Describe(exact));
        Assert.True(one.IsTruncated);
        Assert.Equal(full.LineCount - 1, one.LineCount);
    }

    [Fact]
    public void The_end_of_the_text_is_not_more_text()
    {
        using var fonts = TestCollections.LatinArabic();

        // One line break at the end is the end of the line; another one is an empty line, and that is more text.
        var single = Create(fonts, "a\n", options: new TextLayoutOptions { MaxLines = 1 });
        Assert.False(single.IsTruncated);
        Assert.Equal((0, 2), (single.Lines[0].TextStart, single.Lines[0].TextLength));

        var two = Create(fonts, "a\n\n", options: new TextLayoutOptions { MaxLines = 1 });
        Assert.True(two.IsTruncated);
        Assert.Equal((0, 1), (two.Lines[0].TextStart, two.Lines[0].TextLength));
        Assert.Equal(0, MarkOf(two, 0).TextLength);
    }

    [Fact]
    public void The_ellipsis_goes_to_the_last_line_that_is_shown_when_paragraphs_are_left_out()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        const string text = "Line one\nLine two\nLine three";

        var layout = Create(fonts, text, options: new TextLayoutOptions { MaxLines = 2 });

        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal("Line one\n", LineText(layout, 0));
        Assert.Equal(RawAdvance(latin, "Line one", script: LatinScript), layout.LayoutLines[0].WidthFixed);

        // The second line is the whole of its paragraph without its end, and the ellipsis.
        Assert.Equal("Line two", LineText(layout, 1));
        Assert.Equal(RawAdvance(latin, "Line two" + Ellipsis, script: LatinScript), layout.LayoutLines[1].WidthFixed);
        Assert.Equal(Ellipsis, Encoding.UTF8.GetString(MarkOf(layout, 1).Run.Utf8Text));

        var one = Create(fonts, text, options: new TextLayoutOptions { MaxLines = 1 });
        Assert.Equal("Line one", LineText(one, 0));
        Assert.Equal(RawAdvance(latin, "Line one" + Ellipsis, script: LatinScript), one.LayoutLines[0].WidthFixed);
    }

    [Fact]
    public void Without_a_width_the_ellipsis_is_put_after_all_of_the_text_of_the_last_line()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "a\nb\nc", options: new TextLayoutOptions { MaxLines = 1 });

        Assert.True(layout.IsTruncated);
        Assert.Equal("a", LineText(layout, 0));
        Assert.Equal(2, layout.LayoutLines[0].Fragments.Count);
    }

    [Fact]
    public void The_line_that_is_kept_with_an_ellipsis_is_aligned_in_the_width()
    {
        using var fonts = TestCollections.LatinArabic();

        foreach (var align in new[] { TextAlign.Left, TextAlign.Right, TextAlign.Center })
        {
            var layout = Create(fonts, Fox, options: new TextLayoutOptions { MaxWidth = Length.Pt(150), MaxLines = 2, Align = align });

            var line = layout.LayoutLines[1];
            var free = (150 * 64) - line.WidthFixed;
            var expected = align switch
            {
                TextAlign.Right => free,
                TextAlign.Center => free >> 1,
                _ => 0,
            };
            Assert.Equal(expected, line.Fragments[0].XFixed);
        }
    }

    [Fact]
    public void No_wrap_ellipsizes_a_long_line()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        var layout = Create(fonts, Fox, options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100) });

        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.True(layout.Width <= Length.Pt(100));
        Assert.True(layout.Lines[0].TextLength < Fox.Length);
        Assert.Equal(0, layout.Lines[0].TextStart);
        var mark = MarkOf(layout, 0);
        Assert.Equal(EllipsisGlyph(latin), mark.Run.GlyphIds[^1]);
        Assert.Equal(layout.LayoutLines[0].Fragments[^1], mark);
        Assert.Equal(Fox, layout.Text);
        Assert.True(RawAdvance(latin, LineText(layout, 0) + Ellipsis, script: LatinScript) <= Fx(100));
    }

    [Fact]
    public void No_wrap_keeps_one_line_for_each_paragraph_and_cuts_only_those_that_are_too_long()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var text = Fox + "\nshort\n" + Fox;

        var layout = Create(fonts, text, options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100) });

        Assert.Equal(3, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal("short\n", LineText(layout, 1));
        Assert.DoesNotContain(layout.LayoutLines[1].Fragments, fragment => fragment.TextLength == 0);
        Assert.Equal(RawAdvance(latin, "short", script: LatinScript), layout.LayoutLines[1].WidthFixed);
        Assert.Single(layout.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);
        Assert.Single(layout.LayoutLines[2].Fragments, fragment => fragment.TextLength == 0);
        Assert.Equal(Fox.Length + 7, layout.Lines[2].TextStart);
    }

    [Fact]
    public void No_wrap_without_a_width_has_one_line_for_each_paragraph_and_cuts_nothing()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, Fox + "\n" + Fox, options: new TextLayoutOptions { Wrap = false });

        Assert.Equal(2, layout.LineCount);
        Assert.False(layout.IsTruncated);
        Assert.True(layout.Width > Length.Pt(500));
    }

    [Fact]
    public void No_wrap_with_a_text_that_fits_the_width_is_not_cut()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "short", options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100) });

        Assert.False(layout.IsTruncated);
        Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);
    }

    [Fact]
    public void A_line_that_is_exactly_as_wide_as_the_width_is_not_cut_and_one_unit_more_is()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "Hello wonderful world";
        var width = Create(fonts, text).Width;

        var fits = Create(fonts, text, options: new TextLayoutOptions { Wrap = false, MaxWidth = width });
        var narrower = Create(fonts, text, options: new TextLayoutOptions { Wrap = false, MaxWidth = width - Length.Pt(1.0 / 64) });

        Assert.False(fits.IsTruncated);
        Assert.Equal(width, fits.Width);
        Assert.True(narrower.IsTruncated);
        Assert.True(narrower.Width <= width - Length.Pt(1.0 / 64));
    }

    [Fact]
    public void A_line_of_one_cluster_that_is_wider_than_the_width_is_kept_when_there_is_no_ellipsis_to_put()
    {
        using var fonts = TestCollections.LatinArabic();

        // Nothing is cut: the cluster that does not fit is the line (a line is never empty).
        var kept = Create(fonts, "W", options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(1), Ellipsis = false });
        Assert.False(kept.IsTruncated);
        Assert.Equal((0, 1), (kept.Lines[0].TextStart, kept.Lines[0].TextLength));
        Assert.DoesNotContain(kept.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);

        // With an ellipsis the letter is replaced by it, so that something is cut.
        var replaced = Create(fonts, "W", options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(1) });
        Assert.True(replaced.IsTruncated);
        Assert.Equal((0, 0), (replaced.Lines[0].TextStart, replaced.Lines[0].TextLength));
    }

    [Fact]
    public void No_wrap_without_an_ellipsis_cuts_a_line_that_is_too_long_where_it_fits()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        var layout = Create(fonts, Fox, options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100), Ellipsis = false });

        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.True(layout.Width <= Length.Pt(100));
        Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.Run.GlyphIds.Contains(EllipsisGlyph(latin)));
        Assert.DoesNotContain(layout.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);
        var kept = LineText(layout, 0);
        Assert.True(kept.Length > 5 && kept.Length < Fox.Length);
        Assert.StartsWith(kept, Fox, StringComparison.Ordinal);
    }

    [Fact]
    public void No_wrap_with_MaxLines_puts_the_ellipsis_on_the_last_line_that_is_shown_once()
    {
        using var fonts = TestCollections.LatinArabic();
        var text = Fox + "\nsecond\nthird";

        var layout = Create(fonts, text, options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100), MaxLines = 1 });

        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Single(layout.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0); // one ellipsis, not two
        Assert.True(layout.Width <= Length.Pt(100));

        // A last line that fits has the ellipsis because there is text after it.
        var fits = Create(fonts, "short\nsecond", options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(100), MaxLines = 1 });
        Assert.Equal("short", LineText(fits, 0));
        Assert.True(fits.IsTruncated);
        Assert.Single(fits.LayoutLines[0].Fragments, fragment => fragment.TextLength == 0);
    }

    [Fact]
    public void Ellipsis_falls_back_to_three_dots()
    {
        // The test CJK font has no ellipsis character (and has the full stop); it is the only font of the collection.
        using var fonts = TestCollections.Of("HattatTestCJK-Regular.otf");
        using var cjk = TestFonts.Cjk();
        Assert.False(cjk.TryGetGlyph(0x2026, out _));
        Assert.True(cjk.TryGetGlyph('.', out var dot));
        const string text = "Hello world Hello world";

        var layout = Create(fonts, text, StyleOf(TestCollections.CjkFamily), new TextLayoutOptions { MaxWidth = Length.Pt(60), MaxLines = 1 });

        Assert.True(layout.IsTruncated);
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.Width <= Length.Pt(60));
        var glyphs = layout.LayoutLines[0].Fragments.SelectMany(fragment => fragment.Run.GlyphIds).ToArray();
        Assert.Equal(new[] { (ushort)dot, (ushort)dot, (ushort)dot }, glyphs[^3..]);
        Assert.DoesNotContain((ushort)dot, glyphs[..^3]); // there is no full stop in the text that is kept
        var mark = MarkOf(layout, 0);
        Assert.Equal("...", Encoding.UTF8.GetString(mark.Run.Utf8Text));
        Assert.Empty(layout.Warnings);
    }

    [Fact]
    public void Ellipsis_on_rtl_line_sits_at_the_logical_end()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();
        var text = string.Join(" ", Enumerable.Repeat(TestText.ArabicNoLigature, 3));

        var layout = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(120), MaxLines = 1 });

        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.True(layout.Lines[0].IsRightToLeft);
        var fragments = layout.LayoutLines[0].Fragments;

        // The ellipsis is a fragment of its own at the left: the end of the text is at the left in right-to-left text.
        var mark = MarkOf(layout, 0);
        Assert.Same(fragments[0].Run, mark.Run);
        Assert.Equal(fragments.Min(fragment => fragment.XFixed), mark.XFixed);
        Assert.Equal(EllipsisGlyph(latin), mark.Run.GlyphIds[0]);
        Assert.Equal(layout.Lines[0].TextStart + layout.Lines[0].TextLength, mark.TextStart);

        // The start of the text is at the right, and the line is aligned to the right edge.
        Assert.Equal(0, layout.Lines[0].TextStart);
        Assert.Equal(0, fragments[^1].TextStart);
        Assert.Equal(120 * 64, fragments[^1].XFixed + fragments[^1].AdvanceFixed);
        Assert.True(layout.Lines[0].TextLength > 0 && layout.Lines[0].TextLength < text.Length);
    }

    [Fact]
    public void Ellipsis_when_nothing_fits()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latin = TestFonts.Latin();

        foreach (var text in new[] { "Hello world", TestText.ArabicNoLigature })
        {
            // A width of one point: not even a letter and the ellipsis would fit, nor the ellipsis alone.
            var layout = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(1), MaxLines = 1 });

            Assert.True(layout.IsTruncated);
            Assert.Equal(1, layout.LineCount);
            Assert.Equal((0, 0), (layout.Lines[0].TextStart, layout.Lines[0].TextLength));
            var fragment = Assert.Single(layout.LayoutLines[0].Fragments);
            Assert.Equal(0, fragment.TextLength);
            Assert.Equal(Ellipsis, Encoding.UTF8.GetString(fragment.Run.Utf8Text));
            Assert.Equal(RawAdvance(latin, Ellipsis) / 64.0, layout.Width.Points);
            Assert.True(layout.Width > Length.Pt(1));
        }
    }

    [Fact]
    public void Ellipsis_when_nothing_fits_and_the_text_does_not_wrap()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "Hello world\nsecond", options: new TextLayoutOptions { Wrap = false, MaxWidth = Length.Pt(1) });

        Assert.Equal(2, layout.LineCount);
        Assert.All(layout.LayoutLines, line => Assert.Equal(0, Assert.Single(line.Fragments).TextLength));
        Assert.Equal([0, 12], layout.Lines.Select(line => line.TextStart));
        Assert.Equal([0, 0], layout.Lines.Select(line => line.TextLength));
    }

    [Fact]
    public void A_width_in_which_nothing_fits_makes_a_line_for_each_cluster()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "abc", options: new TextLayoutOptions { MaxWidth = Length.Pt(1) });

        Assert.Equal(3, layout.LineCount);
        Assert.False(layout.IsTruncated);
        OrdinalAssert.Equal(["a", "b", "c"], Enumerable.Range(0, 3).Select(i => LineText(layout, i)));
    }

    [Fact]
    public void A_very_wide_width_is_no_limit()
    {
        using var fonts = TestCollections.LatinArabic();

        foreach (var width in new[] { 1e9, 1e300, 33_554_431.99, 33_554_432, 33_554_433 })
        {
            foreach (var align in new[] { TextAlign.Left, TextAlign.Right, TextAlign.Center })
            {
                var layout = Create(fonts, "Hello\nworld", options: new TextLayoutOptions { MaxWidth = Length.Pt(width), Align = align, MaxLines = 1 });

                Assert.Equal(1, layout.LineCount);
                Assert.True(layout.IsTruncated);
                Assert.Equal("Hello", LineText(layout, 0));

                // The width is a width: the line stands in it, up to the largest width but one (the largest is "no width").
                var inner = layout.LayoutLines[0];
                var free = WidthOf(Length.Pt(width)) - (long)inner.WidthFixed;
                Assert.Equal(align switch { TextAlign.Right => free, TextAlign.Center => free >> 1, _ => 0 }, inner.Fragments.Min(fragment => fragment.XFixed));
            }
        }
    }

    [Fact]
    public void A_very_small_width_is_a_width_of_nothing_and_not_an_error()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "abc", options: new TextLayoutOptions { MaxWidth = Length.Pt(0.001) });

        Assert.Equal(3, layout.LineCount);
    }

    // ---- the text that is left out ----------------------------------------------------------------------------------

    [Fact]
    public void Paragraphs_after_the_last_line_that_is_shown_are_not_shaped()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "shown\n\U0001F600 left out";

        // The emoji is in no font of the collection: the paragraph that has it would throw, and it is not examined.
        var layout = Create(fonts, text, options: new TextLayoutOptions { MaxLines = 1, MissingGlyphs = MissingGlyphBehavior.ThrowException });

        Assert.True(layout.IsTruncated);
        Assert.Empty(layout.Warnings);
        Assert.Equal("shown", LineText(layout, 0));

        Assert.Throws<HattatFontException>(() => TextLayout.Create(text, StyleOf(), fonts, new TextLayoutOptions { MaxLines = 2, MissingGlyphs = MissingGlyphBehavior.ThrowException }));
    }

    // ---- invalid arguments -------------------------------------------------------------------------------------------

    [Fact]
    public void Arguments_that_are_null()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal("text", Assert.Throws<ArgumentNullException>(() => TextLayout.Create(null!, StyleOf(), fonts)).ParamName);
        Assert.Equal("style", Assert.Throws<ArgumentNullException>(() => TextLayout.Create("a", null!, fonts)).ParamName);
        Assert.Equal("fonts", Assert.Throws<ArgumentNullException>(() => TextLayout.Create("a", StyleOf(), null!)).ParamName);

        // The options may be null: they are the defaults.
        Assert.Equal(1, TextLayout.Create("a", StyleOf(), fonts, null).LineCount);
    }

    [Theory]
    [InlineData("Size", 0.0)]
    [InlineData("Size", -1.0)]
    [InlineData("Size", double.NaN)]
    [InlineData("Size", double.PositiveInfinity)]
    [InlineData("Size", 10_000.01)]
    [InlineData("Weight", 0.0)]
    [InlineData("Weight", -400.0)]
    [InlineData("Weight", 1001.0)]
    [InlineData("LineHeight", 0.0)]
    [InlineData("LineHeight", -1.0)]
    [InlineData("LineHeight", 10.01)]
    [InlineData("LineHeight", double.NaN)]
    [InlineData("LineHeight", double.PositiveInfinity)]
    [InlineData("MaxWidth", 0.0)]
    [InlineData("MaxWidth", -1.0)]
    [InlineData("MaxWidth", -1e-9)]
    [InlineData("MaxLines", 0.0)]
    [InlineData("MaxLines", -1.0)]
    [InlineData("MaxLines", -1000.0)]
    public void Invalid_arguments(string what, double value)
    {
        using var fonts = TestCollections.LatinArabic();
        var style = what switch
        {
            "Size" => StyleOf(size: value),
            "Weight" => StyleOf(weight: (int)value),
            "LineHeight" => StyleOf(lineHeight: value),
            _ => StyleOf(),
        };
        var options = what switch
        {
            "MaxWidth" => new TextLayoutOptions { MaxWidth = Length.Pt(value) },
            "MaxLines" => new TextLayoutOptions { MaxLines = (int)value },
            _ => new TextLayoutOptions(),
        };

        var failure = Assert.Throws<ArgumentOutOfRangeException>(() => TextLayout.Create("text", style, fonts, options));

        Assert.Equal(what is "MaxWidth" or "MaxLines" ? "options" : "style", failure.ParamName);
    }

    [Fact]
    public void Options_that_are_not_defined_values_are_invalid()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal("options", Assert.Throws<ArgumentOutOfRangeException>(() => TextLayout.Create("a", StyleOf(), fonts, new TextLayoutOptions { Align = (TextAlign)99 })).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentOutOfRangeException>(() => TextLayout.Create("a", StyleOf(), fonts, new TextLayoutOptions { Direction = (TextDirection)(-1) })).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentOutOfRangeException>(() => TextLayout.Create("a", StyleOf(), fonts, new TextLayoutOptions { MissingGlyphs = (MissingGlyphBehavior)3 })).ParamName);
    }

    [Fact]
    public void A_style_without_a_family_is_invalid()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal("style", Assert.Throws<ArgumentException>(() => TextLayout.Create("a", new TextStyle { FontFamily = null! }, fonts)).ParamName);
    }

    [Fact]
    public void The_values_at_the_edge_of_what_is_allowed_are_accepted()
    {
        using var fonts = TestCollections.LatinArabic();

        foreach (var style in new[]
        {
            StyleOf(size: 10_000), StyleOf(size: 0.01), StyleOf(weight: 1), StyleOf(weight: 1000), StyleOf(lineHeight: 10), StyleOf(lineHeight: 0.001),
        })
        {
            var layout = Create(fonts, "Hi", style);

            Assert.Equal(1, layout.LineCount);
        }

        Assert.Equal(1, Create(fonts, "Hi", options: new TextLayoutOptions { MaxLines = 1, MaxWidth = Length.Pt(0.0001) }).LineCount);
        Assert.Equal(1, Create(fonts, "Hi", options: new TextLayoutOptions { MaxLines = int.MaxValue }).LineCount);
    }

    [Fact]
    public void A_text_of_any_content_is_accepted()
    {
        using var fonts = TestCollections.LatinArabic();

        foreach (var text in new[] { "\0", "\uD800", "a\uDC00b", "\U0001F600", "e\U00000301", "\U0000200B", "\t\t", "  ", "\U0000FEFF" })
        {
            var layout = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(40) });

            Assert.True(layout.LineCount >= 1);
        }
    }

    [Fact]
    public void A_layout_is_made_with_the_family_that_is_not_registered_by_the_fallback_chain_and_reports_it()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "a\nb\nc", StyleOf("No such family"));

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.FontFamilyNotFound, warning.Kind);
        Assert.Contains("No such family", warning.Message, StringComparison.Ordinal);
        Assert.Equal(3, layout.LineCount);

        // No fallback chain: nothing to use instead.
        using var bare = TestCollections.Of("NotoSans-Regular.ttf");
        Assert.Throws<HattatFontException>(() => TextLayout.Create("a", StyleOf("No such family"), bare));
    }

    [Fact]
    public void A_layout_freezes_the_collection_and_a_collection_that_is_disposed_cannot_be_used()
    {
        var fonts = TestCollections.LatinArabic();
        TextLayout.Create("x", StyleOf(), fonts);

        Assert.Throws<InvalidOperationException>(() => fonts.Add(TestFonts.Bytes("DejaVuSans.ttf")));

        fonts.Dispose();
        Assert.Throws<ObjectDisposedException>(() => TextLayout.Create("x", StyleOf(), fonts));
    }

    [Fact]
    public void Even_an_empty_text_freezes_the_collection()
    {
        using var fonts = TestCollections.LatinArabic();

        TextLayout.Create(string.Empty, StyleOf(), fonts);

        Assert.Throws<InvalidOperationException>(() => fonts.SetFallback(TestCollections.LatinFamily));
    }

    [Fact]
    public void Options_have_the_defaults_of_the_task_and_are_values()
    {
        var options = new TextLayoutOptions();

        Assert.Null(options.MaxWidth);
        Assert.Null(options.MaxLines);
        Assert.True(options.Wrap);
        Assert.True(options.Ellipsis);
        Assert.Equal(TextAlign.Start, options.Align);
        Assert.Equal(TextDirection.Auto, options.Direction);
        Assert.Equal(MissingGlyphBehavior.WarnAndUsePlaceholder, options.MissingGlyphs);
        Assert.Equal(options, new TextLayoutOptions());
        Assert.NotEqual(options, options with { MaxLines = 2 });
    }

    [Fact]
    public void The_options_are_not_changed_and_may_be_used_again()
    {
        using var fonts = TestCollections.LatinArabic();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(100), MaxLines = 2 };
        var copy = options with { };

        var first = Create(fonts, Fox, options: options);
        var second = Create(fonts, Fox, options: options);

        Assert.Equal(copy, options);
        Assert.Equal(Describe(first), Describe(second));
    }

    // ---- warnings ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Warnings_are_reported()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "Hello \U0001F600 and \U0001F600 again\nsecond paragraph \U0001F600";

        var layout = Create(fonts, text);

        // The same character in two places and in two paragraphs is reported once.
        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.MissingGlyph, warning.Kind);
        Assert.Contains("U+1F600", warning.Message, StringComparison.Ordinal);
        Assert.Equal(2, layout.LineCount);
    }

    [Fact]
    public void A_missing_character_is_reported_by_the_behavior_that_is_asked_for()
    {
        using var fonts = TestCollections.LatinArabic();
        const string text = "Hello \U0001F600";

        Assert.Empty(Create(fonts, text, options: new TextLayoutOptions { MissingGlyphs = MissingGlyphBehavior.UsePlaceholderSilently }).Warnings);
        Assert.Single(Create(fonts, text, options: new TextLayoutOptions { MissingGlyphs = MissingGlyphBehavior.WarnAndUsePlaceholder }).Warnings);
        var failure = Assert.Throws<HattatFontException>(() => TextLayout.Create(text, StyleOf(), fonts, new TextLayoutOptions { MissingGlyphs = MissingGlyphBehavior.ThrowException }));
        Assert.Contains("U+1F600", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cut_does_not_make_the_same_warning_twice_and_the_text_is_reported_once()
    {
        using var fonts = TestCollections.LatinArabic();
        var text = "A \U0001F600 " + Fox;

        // The character that no font has is in the line that is cut, so that the text of that line is shaped again with the ellipsis.
        var layout = Create(fonts, text, options: new TextLayoutOptions { MaxWidth = Length.Pt(100), MaxLines = 1 });

        Assert.True(layout.IsTruncated);
        Assert.True(layout.Lines[0].TextLength > 4); // the character is in the text that is kept
        Assert.Single(layout.Warnings);
        Assert.Equal(layout.Warnings.Distinct().Count(), layout.Warnings.Count);
    }

    [Fact]
    public void A_font_that_is_used_is_reported_once_for_the_whole_text()
    {
        using var fonts = TestCollections.LatinArabic();

        // Bold is not registered: the regular face is used, and that is said once, not once for each paragraph or line.
        var layout = Create(fonts, "one two three\nfour five six\nseven eight nine", StyleOf(weight: 700), new TextLayoutOptions { MaxWidth = Length.Pt(40), MaxLines = 4 });

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
    }

    // A font that is a substitute is reported once for each font that draws some of the text, and says which font it is; the
    // font that the style asks for is not reported when it draws none of the text. Neither font here has a bold face.
    [Fact]
    public void Each_substituted_font_that_draws_some_of_the_text_is_reported_once_for_the_whole_text()
    {
        using var fonts = TestCollections.LatinArabic();

        // Noto Sans draws the Latin words of three paragraphs and Noto Sans Arabic the Arabic words of the first, in many lines: two
        // warnings, one for each font, in the order of use.
        var text = "one two three كتاب النثر\nfour five six\nseven eight nine";
        var layout = Create(fonts, text, StyleOf(weight: 700), new TextLayoutOptions { MaxWidth = Length.Pt(40) });

        Assert.True(layout.LineCount >= 6);
        Assert.Equal(2, layout.Warnings.Count);
        Assert.All(layout.Warnings, warning => Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind));
        Assert.Contains($"'{Latin}'", layout.Warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains($"'{TestCollections.ArabicFamily}'", layout.Warnings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_substituted_font_that_draws_none_of_the_text_is_not_reported()
    {
        using var fonts = TestCollections.LatinArabic();

        // Noto Sans is the font that the style asks for, and has no bold face, but every letter of the text is Arabic.
        var layout = Create(fonts, "كتاب\nالنثر\nللقراءة", StyleOf(weight: 700), new TextLayoutOptions { MaxWidth = Length.Pt(40) });

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.Contains($"'{TestCollections.ArabicFamily}'", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain($"'{Latin}'", warning.Message, StringComparison.Ordinal);
    }

    // The ellipsis is drawn too: Noto Sans Arabic has no "…", so it is Noto Sans that draws it at the end of the Arabic line, and a font that
    // draws is reported. With no ellipsis it draws nothing.
    [Fact]
    public void A_substituted_font_that_draws_only_the_ellipsis_is_reported()
    {
        using var fonts = TestCollections.LatinArabic();
        var text = "كتاب النثر للقراءة كتاب النثر للقراءة كتاب النثر للقراءة";
        var cut = new TextLayoutOptions { MaxWidth = Length.Pt(60), MaxLines = 1 };

        var withEllipsis = Create(fonts, text, StyleOf(weight: 700), cut);
        var without = Create(fonts, text, StyleOf(weight: 700), cut with { Ellipsis = false });

        Assert.True(withEllipsis.IsTruncated);
        Assert.True(without.IsTruncated);
        var only = Assert.Single(without.Warnings);
        Assert.Contains($"'{TestCollections.ArabicFamily}'", only.Message, StringComparison.Ordinal);
        Assert.Equal(2, withEllipsis.Warnings.Count);
        Assert.Contains($"'{TestCollections.ArabicFamily}'", withEllipsis.Warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains($"'{Latin}'", withEllipsis.Warnings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Warnings_can_be_read_after_the_layout_and_cannot_be_changed_through_it()
    {
        using var fonts = TestCollections.LatinArabic();

        var layout = Create(fonts, "\U0001F600");

        Assert.Same(layout.Warnings, layout.Warnings);
        Assert.IsNotType<List<HattatWarning>>(layout.Warnings);
        Assert.IsNotType<List<TextLine>>(layout.Lines);
    }

    [Fact]
    public void The_layout_does_not_depend_on_the_culture_of_the_thread()
    {
        // The Turkish dotted and dotless i, the decimal comma, and Arabic, Japanese and Swedish cultures: nothing in a layout follows the
        // culture, not the choice of the family (compared without regard to case: "ARABIC" is "Arabic" for the invariant rules, not for the
        // Turkish ones), nor the lines, nor what is said in the warnings. The collection is made, and frozen by its first layout, under the
        // culture of the run: a table of family names that is made by a culture keeps its rules.
        var style = StyleOf("NOTO SANS ARABIC");
        var text = TestText.Turkish + "\n" + TestText.MixedParagraph + "\n" + Fox + " \U0001F600";
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(90), MaxLines = 5 };
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;

        string LayOutIn(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            using var fonts = TestCollections.LatinArabic();
            var layout = TextLayout.Create(text, style, fonts, options);
            Assert.DoesNotContain(layout.Warnings, warning => warning.Kind == HattatWarningKind.FontFamilyNotFound);
            return Describe(layout);
        }

        try
        {
            var expected = LayOutIn(CultureInfo.InvariantCulture);

            foreach (var name in new[] { "tr-TR", "de-DE", "ar-SA", "ja-JP", "sv-SE" })
            {
                Assert.Equal(expected, LayOutIn(new CultureInfo(name)));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    // ---- many threads -----------------------------------------------------------------------------------------------

    [Fact]
    public void Same_input_same_layout_across_threads()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(90), MaxLines = 5, Align = TextAlign.Center };
        var text = Fox + "\n" + TestText.MixedParagraph + "\n" + TestText.RtlParagraph + " " + TestText.RtlParagraph + "\n\nlast paragraph with some words";
        var baseline = Describe(TextLayout.Create(text, style, fonts, options));

        ConcurrentWork.Run(16, _ =>
        {
            for (var round = 0; round < 200; round++)
            {
                Assert.Equal(baseline, Describe(TextLayout.Create(text, style, fonts, options)));
            }
        });
    }

    [Fact]
    public void A_collection_that_is_used_for_the_first_time_by_many_threads_at_once_gives_one_layout()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(70), MaxLines = 2 };
        var expected = new System.Collections.Concurrent.ConcurrentBag<string>();

        ConcurrentWork.Run(16, _ => expected.Add(Describe(TextLayout.Create("Paperback كتاب النثر Reading 123 and more text", style, fonts, options))));

        Assert.Equal(16, expected.Count);
        Assert.Single(expected.Distinct());
    }

    // The collection is disposed while text is laid out, as a server does when it lets go of its fonts with requests still running. A
    // layout that is under way gets the layout that it would have got without the disposal, or an ObjectDisposedException, and nothing
    // else: no other exception, and no crash of the process (a face keeps its native objects until the calls that use them have
    // returned: FontFace.Acquire). A layout that begins after Dispose has returned must fail. The disposal is made when every thread has
    // laid out one text and is in the next, so that it falls into a layout at another place in each thread. A race shows a missing lease
    // only some of the time; FontMatcherTests.TryGetGlyph_keeps_the_native_objects_until_the_lookup_is_over locks the lease of a lookup
    // without threads, and FontCollectionTests.Dispose_during_resolve_does_not_crash does what this does for the matcher alone.
    [Fact]
    public void A_collection_that_is_disposed_while_text_is_laid_out_gives_the_layout_or_an_ObjectDisposedException_and_nothing_else()
    {
        const int layouters = 4;
        const int rounds = 20;
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(150) };
        var text = string.Concat(Enumerable.Repeat(Fox + "\n" + TestText.MixedParagraph + "\n" + TestText.RtlParagraph + "\n", 40));
        string expected;
        using (var reference = TestCollections.LatinArabic())
        {
            expected = Describe(TextLayout.Create(text, style, reference, options));
        }

        var interrupted = 0; // layouts that began before the disposal did, and were stopped by it
        for (var round = 0; round < rounds; round++)
        {
            var fonts = TestCollections.LatinArabic();
            var completed = new System.Collections.Concurrent.ConcurrentBag<string>();
            using var oneLayoutEach = new CountdownEvent(layouters);
            using var disposing = new ManualResetEventSlim();
            using var disposed = new ManualResetEventSlim();

            ConcurrentWork.Run(layouters + 1, worker =>
            {
                if (worker == layouters)
                {
                    try
                    {
                        Assert.True(oneLayoutEach.Wait(TimeSpan.FromSeconds(30)), "The layouts did not start.");
                        disposing.Set();
                    }
                    finally
                    {
                        fonts.Dispose(); // also when the wait failed: the layouts must not go on for ever
                        disposed.Set();
                    }

                    return;
                }

                for (var layouts = 0; ; layouts++)
                {
                    var afterDispose = disposed.IsSet;
                    var underWay = !disposing.IsSet;
                    try
                    {
                        completed.Add(Describe(TextLayout.Create(text, style, fonts, options)));
                    }
                    catch (ObjectDisposedException)
                    {
                        if (underWay)
                        {
                            Interlocked.Increment(ref interrupted);
                        }

                        return; // the only acceptable way to lose the race
                    }

                    Assert.False(afterDispose, "A layout that began after Dispose had returned did not fail.");
                    if (layouts == 0)
                    {
                        oneLayoutEach.Signal();
                    }
                }
            });

            Assert.NotEmpty(completed);
            Assert.True(completed.All(layout => layout == expected), "A layout that was finished is not the layout that the same text gets without a disposal.");
        }

        Assert.True(interrupted > 0, "No layout that was under way was stopped by the disposal: the test has not shown anything.");
    }

    // ---- a megabyte -------------------------------------------------------------------------------------------------

    private static T Within<T>(TimeSpan limit, Func<T> work)
    {
        // Long running: a thread of its own, not one of the pool (see HangGuard).
        var options = TaskCreationOptions.DenyChildAttach | TaskCreationOptions.LongRunning;
        var task = Task.Factory.StartNew(work, CancellationToken.None, options, TaskScheduler.Default);
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(limit))
        {
            Assert.Fail(
                $"The work was not finished after {limit.TotalSeconds:F0} s. " +
                $"{HangDumps.PoolAndCollector()} {HangDumps.OfProcess.Take("TextLayoutTests.Within")}");
        }
        return task.GetAwaiter().GetResult();
    }

    // A pool that has no thread to spare would leave the work queued until the limit is over, and the test would say that it did not end.
    [Fact]
    public void The_work_that_has_a_time_limit_does_not_wait_for_a_thread_of_the_pool() =>
        Assert.False(Within(TimeSpan.FromSeconds(30), () => Thread.CurrentThread.IsThreadPoolThread));

    [Fact]
    public void One_megabyte_of_text_is_laid_out()
    {
        // The limit here is only against a loop that does not end (ten times what the task asks for). How the time grows with the length
        // is measured by the tests that follow, with LinearTime.
        const int characters = 1_000_000;
        using var fonts = TestCollections.LatinArabic();
        var text = string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", (characters / 47) + 1))[..characters];
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200) };

        var layout = Within(TimeSpan.FromSeconds(300), () => TextLayout.Create(text, StyleOf(), fonts, options));

        // The lines cover the text, in order, with no gap and no overlap, and none is wider than the width.
        Assert.False(layout.IsTruncated);
        Assert.True(layout.LineCount > 20_000);
        Assert.Equal(layout.LineCount, layout.Lines.Count);
        var position = 0;
        foreach (var line in layout.Lines)
        {
            Assert.Equal(position, line.TextStart);
            Assert.True(line.TextLength > 0);
            position += line.TextLength;
        }

        Assert.Equal(characters, position);
        Assert.True(layout.Width <= Length.Pt(200));
        Assert.Empty(layout.Warnings);
        Assert.Equal(layout.LineCount * layout.Lines[0].Height.Points, layout.Height.Points);
        Assert.Equal(layout.LineCount, layout.LayoutLines.Count);
        Assert.Equal(layout.LineCount, layout.BaselinesFixed.Count);
        Assert.All(layout.LayoutLines.Take(100), line => Assert.True(line.WidthFixed <= 200 * 64));
    }

    [Fact]
    public void The_time_of_a_layout_grows_in_step_with_the_length_of_the_text()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200) };

        static string Make(int size) =>
            string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle\n", (size / 47) + 1))[..size];

        int Work(string text) => TextLayout.Create(text, style, fonts, options).LineCount;

        var result = LinearTime.AssertLinear("a layout of paragraphs", 500_000, Make, Work);

        Assert.True(result.Small > 200);
        Assert.True(result.Large > 5 * result.Small);
    }

    [Fact]
    public void The_time_of_a_layout_of_one_paragraph_grows_in_step_with_its_length()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200) };

        static string Make(int size) =>
            string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", (size / 47) + 1))[..size];

        int Work(string text) => TextLayout.Create(text, style, fonts, options).LineCount;

        var result = LinearTime.AssertLinear("a layout of one paragraph", 500_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }

    [Fact]
    public void The_time_of_a_layout_of_many_short_paragraphs_grows_in_step_with_their_number()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200) };

        static string Make(int size) => string.Concat(Enumerable.Repeat("ab\n", (size / 3) + 1))[..size];

        int Work(string text) => TextLayout.Create(text, style, fonts, options).LineCount;

        // At 3,000 and 30,000 characters the ratio of the two times varied from 11 to 20 (the limit is 25): the small input is over in a few
        // milliseconds. At 15,000 and 150,000 it stayed between 9 and 12 on the development machine. About half of the time of this work is the
        // pauses of the garbage collector, as the paragraphs are kept until the end, and the small input meets two collections on the development
        // machine and none where the cache of the processor, and so the budget of the collector, is larger: with the pauses counted the ratio was
        // 29 to 31 on a CI runner (the small input took 12 to 14 ms). The times that LinearTime compares do not count them, and on the development
        // machine the ratio was 8 to 15 at any budget. It is not that steady on the macOS arm64 runners of the CI, where nine runs gave 7.0 to 25.2
        // (higher on .NET 8), for a cause that is not known; LinearTime measures again a ratio that is a little above the limit (see its remarks).
        var result = LinearTime.AssertLinear("a layout of short paragraphs", 150_000, Make, Work);

        Assert.Equal(5_000, result.Small);
        Assert.Equal(50_000, result.Large);
    }

    [Fact]
    public void The_time_of_a_line_that_is_cut_grows_in_step_with_the_length_of_the_paragraph()
    {
        // One paragraph that is not wrapped: a single line seven hundred thousand characters wide, cut to the width of a few words.
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200), Wrap = false };

        static string Make(int size) =>
            string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle ", (size / 47) + 1))[..size];

        int Work(string text)
        {
            var layout = TextLayout.Create(text, style, fonts, options);
            Assert.True(layout.IsTruncated);
            return layout.Lines[0].TextLength;
        }

        var result = LinearTime.AssertLinear("a long line cut by the ellipsis", 700_000, Make, Work);

        Assert.Equal(result.Small, result.Large);
        Assert.InRange(result.Small, 20, 80);
    }

    [Fact]
    public void The_time_with_a_limit_on_the_lines_grows_in_step_with_the_length_of_the_text()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = StyleOf();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200), MaxLines = 3 };

        static string Make(int size) =>
            string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle\n", (size / 47) + 1))[..size];

        int Work(string text)
        {
            var layout = TextLayout.Create(text, style, fonts, options);
            Assert.True(layout.IsTruncated);
            return layout.LineCount;
        }

        var result = LinearTime.AssertLinear("a layout with a limit on the lines", 100_000, Make, Work);

        Assert.Equal(3, result.Large);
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
        "Corner", "Book", "catalogue", "24.300", "pp,", "AVATAR", "To", "office", "waffle", "Paperback", "Reading", "123", "-", "(x)",
        "ناشر", "النثر", "للقراءة", "مكتبة", "حرة", "رقم", "الطلبية", "4821", "بنتسلبنتسل",
        "文物单", "文物", "上文", "中文", "，", "。",
        " ", "  ", "\t", "\n", "\r\n", "\n\n", "\U00002029", "\U000000A0", "\U0000200B", "e\U00000301", "\U00000301", "\uD800", "\0", "\U0001F600", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789",
        " \U0000200F", " \U0000200E", "\U0000200F", "\U0000061C", "  \U0000200E",
    ];

    [Fact]
    public void Layouts_of_random_texts_keep_what_holds_for_every_layout()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var random = new Random32(20_261_211);
        double?[] widths = [null, 40, 63.5, 100, 150, 300];
        int?[] lines = [null, 1, 2, 3, 7];
        TextDirection[] directions = [TextDirection.Auto, TextDirection.LeftToRight, TextDirection.RightToLeft];
        TextAlign[] alignments = [TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center];

        for (var sample = 0; sample < 400; sample++)
        {
            var text = new StringBuilder();
            var words = random.Next(30);
            for (var word = 0; word < words; word++)
            {
                text.Append(Words[random.Next(Words.Length)]);
                if (random.Next(10) < 7)
                {
                    text.Append(' ');
                }
            }

            var width = widths[random.Next(widths.Length)];
            var options = new TextLayoutOptions
            {
                MaxWidth = width is { } points ? Length.Pt(points) : null,
                MaxLines = lines[random.Next(lines.Length)],
                Wrap = random.Next(4) != 0,
                Ellipsis = random.Next(4) != 0,
                Align = alignments[random.Next(alignments.Length)],
                Direction = directions[random.Next(directions.Length)],
                MissingGlyphs = MissingGlyphBehavior.UsePlaceholderSilently,
            };

            var layout = Create(fonts, text.ToString(), options: options);

            // The same input makes the same layout.
            Assert.Equal(Describe(layout), Describe(TextLayout.Create(text.ToString(), StyleOf(), fonts, options)));

            // The lines that are shown are the first lines of the text without a limit, but for the last one, which the ellipsis may have changed.
            var all = TextLayout.Create(text.ToString(), StyleOf(), fonts, options with { MaxLines = null, Ellipsis = false });
            if (options.Wrap && options.MaxLines is { } limit && layout.IsTruncated && layout.LineCount == limit)
            {
                Assert.True(all.LineCount > limit);
                for (var i = 0; i < layout.LineCount - 1; i++)
                {
                    Assert.Equal((all.Lines[i].TextStart, all.Lines[i].TextLength), (layout.Lines[i].TextStart, layout.Lines[i].TextLength));
                }

                Assert.Equal(all.Lines[layout.LineCount - 1].TextStart, layout.Lines[^1].TextStart);
            }
        }
    }

    // ---- the golden file --------------------------------------------------------------------------------------------

    [Fact]
    public void TextLayout_matches_golden_on_every_platform()
    {
        GoldenTextLayout.AssertMatches("text-layout-v1.json");
    }
}
