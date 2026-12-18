using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// How far the ink of a line goes above and below it (<see cref="TextLine.InkTop"/> and <see cref="TextLine.InkBottom"/>). What the ink of a
/// glyph is comes from HarfBuzz itself (the box that it gives for the glyph, read here with HarfBuzzSharp and the shaping of RawShaping, in
/// font units) and from the picture that the page draws; never from the code under test. A bound is the nearest 1/64 of a point outward from
/// that box (less a thousandth of a step of noise), so it holds the box and is not a step away from it. Where the box that a font gives is not
/// the outline, the tests of the outline say so.
/// </summary>
public partial class TextLineInkTests
{
    private const string Ellipsis = "\U00002026";
    private const string DejaVu = "DejaVu Sans";

    // ---- the ink of glyphs, from HarfBuzz ----------------------------------------------------------------------------------

    // How far the ink of some glyphs goes up from the baseline and down from it, in 1/64 of a point (not rounded), or null if no glyph has ink.
    private readonly record struct Reach(double Up, double Down)
    {
        public static Reach? Of(Reach? one, Reach? other) =>
            one is null ? other : other is null ? one : new Reach(Math.Max(one.Value.Up, other.Value.Up), Math.Max(one.Value.Down, other.Value.Down));
    }

    // The ink of one glyph at a size, moved up by an offset in font units. A glyph that has no box (a space) has none.
    private static Reach? InkOf(FontFace face, uint glyph, double offsetUnits, double size)
    {
        using var lease = face.Acquire();
        if (!lease.HbFont.TryGetGlyphExtents(glyph, out var extents) || (extents.Width == 0 && extents.Height == 0))
        {
            return null;
        }

        var scale = size * 64.0 / face.UnitsPerEm;
        return new Reach((extents.YBearing + offsetUnits) * scale, -(extents.YBearing + extents.Height + offsetUnits) * scale);
    }

    // The ink of a text shaped as one run by HarfBuzz alone.
    private static Reach? InkOf(FontFace face, string text, bool rightToLeft, double size)
    {
        Reach? reach = null;
        foreach (var glyph in RawShaping.Shape(face, text, rightToLeft))
        {
            reach = Reach.Of(reach, InkOf(face, glyph.Id, glyph.YOffset, size));
        }

        return reach;
    }

    // The ink of every glyph that the layout put on a line, with the offsets that the layout gives them, glyph by glyph.
    private static Reach? InkOf(TextLayout layout, int line)
    {
        Reach? reach = null;
        foreach (var fragment in layout.LayoutLines[line].Fragments)
        {
            var run = fragment.Run;
            for (var i = 0; i < run.GlyphIds.Length; i++)
            {
                reach = Reach.Of(reach, InkOf(run.Face, run.GlyphIds[i], run.Y[i] * run.Face.UnitsPerEm / run.SizePt, run.SizePt));
            }
        }

        return reach;
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------

    private static double Fx(Length length) => Math.Round(length.Points * 64, MidpointRounding.AwayFromZero);

    private static TextStyle StyleOf(string family, double size, double? lineHeight = null) =>
        new() { FontFamily = family, Size = size, LineHeight = lineHeight };

    private static TextLayout Create(FontCollection fonts, string text, TextStyle style, TextLayoutOptions? options = null) =>
        TextLayout.Create(text, style, fonts, options);

    // The line holds the ink: it goes up from the baseline as far as the ink goes, and not a step more (a step is 1/64 of a point), and the same
    // down. A line that has no ink has its bounds at its baseline.
    private static void AssertInk(TextLine line, Reach? ink)
    {
        var up = Fx(line.Baseline) - Fx(line.InkTop);
        var down = Fx(line.InkBottom) - Fx(line.Baseline);
        if (ink is not { } reach)
        {
            Assert.Equal((0.0, 0.0), (up, down));
            return;
        }

        Assert.True(up >= reach.Up - 0.002 && up < reach.Up + 1, $"the top: {up}/64 pt above the baseline, and the ink goes {reach.Up}/64 pt up");
        Assert.True(
            down >= reach.Down - 0.002 && down < reach.Down + 1,
            $"the bottom: {down}/64 pt below the baseline, and the ink goes {reach.Down}/64 pt down");
    }

    // ---- a line of capitals --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(13.37)]
    [InlineData(48)]
    public void A_line_of_capitals_goes_up_under_the_ascent_and_down_to_the_baseline(double size)
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var layout = Create(fonts, "HELIT", StyleOf(TestCollections.LatinFamily, size));
        var line = layout.Lines[0];

        AssertInk(line, InkOf(latin, "HELIT", false, size));
        Assert.True(line.InkTop.Points > 0 && line.InkTop.Points < line.Baseline.Points, "the top of the ink is under the ascent");
        Assert.Equal(line.Baseline.Points, line.InkBottom.Points, 9); // the bottom of a capital is the baseline, to the step
    }

    // ---- letters that go under the baseline ----------------------------------------------------------------------------------

    [Theory]
    [InlineData("g")]
    [InlineData("p")]
    [InlineData("y")]
    [InlineData("gp")]
    [InlineData("j")]
    [InlineData(",")]
    [InlineData("Hgj,")]
    public void A_line_with_letters_that_hang_goes_down_under_the_baseline(string text)
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var layout = Create(fonts, text, StyleOf(TestCollections.LatinFamily, 12));
        var line = layout.Lines[0];

        AssertInk(line, InkOf(latin, text, false, 12));
        Assert.True(line.InkBottom.Points > line.Baseline.Points, "the ink goes under the baseline");
        Assert.True(line.InkBottom.Points < line.Height.Points, "and not out of the box of the line, which has the descent of the font");
    }

    // ---- marks -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\u00C5", 1)] // A with a ring, one glyph
    [InlineData("Q\u030A", 2)] // Q and a ring above it that is a glyph of its own with an offset from the baseline
    [InlineData("A\u0323\u0301", 2)] // A with a dot under it (one glyph) and an acute accent above it
    [InlineData("x\u0308", 1)]
    public void A_capital_with_a_mark_has_the_ink_of_the_mark(string text, int glyphCount)
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var layout = Create(fonts, text, StyleOf(TestCollections.LatinFamily, 20));
        var line = layout.Lines[0];

        Assert.Equal(glyphCount, layout.LayoutLines[0].Fragments.Sum(fragment => fragment.Run.GlyphIds.Length));
        AssertInk(line, InkOf(latin, text, false, 20));
        AssertInk(line, InkOf(layout, 0));
    }

    [Fact]
    public void A_mark_that_is_a_glyph_of_its_own_raises_the_top_of_the_line_above_the_letter_that_it_stands_on()
    {
        using var fonts = TestFonts.Collection();
        var style = StyleOf(TestCollections.LatinFamily, 20);

        var plain = Create(fonts, "Q", style).Lines[0];
        var marked = Create(fonts, "Q\u030A", style).Lines[0];

        Assert.True(marked.InkTop.Points < plain.InkTop.Points - 3, "the ring is at 995 of 1000 units, the capital at 725: 5 pt higher");
        Assert.Equal(plain.Baseline.Points, marked.Baseline.Points, 9);
        Assert.Equal(plain.InkBottom.Points, marked.InkBottom.Points, 9);
    }

    [Fact]
    public void A_mark_that_goes_under_the_baseline_is_part_of_the_bottom_of_the_line()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var layout = Create(fonts, "A\u0323", StyleOf(TestCollections.LatinFamily, 20));

        Assert.True(layout.Lines[0].InkBottom.Points > layout.Lines[0].Baseline.Points + 2);
        AssertInk(layout.Lines[0], InkOf(latin, "A\u0323", false, 20));
    }

    // ---- Arabic and Hebrew ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\u0627\u0644\u0639\u0631\u0628\u064A\u0629")] // letters
    [InlineData("\u0628\u064E\u0651")] // a letter with two marks that have offsets, one of them under the baseline
    [InlineData("\u0643\u062A\u0627\u0628 \u0627\u0644\u0646\u062B\u0631")]
    public void An_Arabic_line_has_the_ink_of_its_letters_and_marks(string text)
    {
        using var fonts = TestFonts.Collection();
        using var arabic = TestFonts.Arabic();
        var layout = Create(fonts, text, StyleOf(TestCollections.ArabicFamily, 18));

        Assert.True(layout.Lines[0].IsRightToLeft);
        AssertInk(layout.Lines[0], InkOf(arabic, text, true, 18));
        AssertInk(layout.Lines[0], InkOf(layout, 0));
    }

    [Theory]
    [InlineData("\u05E9\u05DC\u05D5\u05DD")] // letters
    [InlineData("\u05D0\u05B8\u05D1\u05B4")] // letters with points under them
    [InlineData("\u05E9\u05C1")] // a letter with a point above it
    public void A_Hebrew_line_has_the_ink_of_its_letters_and_points(string text)
    {
        using var fonts = TestCollections.Of("DejaVuSans.ttf");
        using var dejaVu = TestFonts.ArabicLigature();
        var layout = Create(fonts, text, StyleOf(DejaVu, 18));

        Assert.True(layout.Lines[0].IsRightToLeft);
        AssertInk(layout.Lines[0], InkOf(dejaVu, text, true, 18));
        AssertInk(layout.Lines[0], InkOf(layout, 0));
    }

    // ---- a font that is not the first one of the line ------------------------------------------------------------------------

    [Fact]
    public void The_ink_of_a_letter_of_a_font_that_the_line_falls_back_to_is_part_of_the_line_even_if_it_is_taller_than_the_main_font()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        using var cjk = TestFonts.Cjk();
        var style = StyleOf(TestCollections.LatinFamily, 20);

        var layout = Create(fonts, "H\u4E2D", style);

        Assert.Equal(2, layout.LayoutLines[0].Fragments.Select(fragment => fragment.Run.Face).Distinct().Count());
        AssertInk(layout.Lines[0], Reach.Of(InkOf(latin, "H", false, 20), InkOf(cjk, "\u4E2D", false, 20)));
        AssertInk(layout.Lines[0], InkOf(layout, 0));
        var capital = Create(fonts, "H", style).Lines[0];
        Assert.True(
            layout.Lines[0].Baseline.Points - layout.Lines[0].InkTop.Points > capital.Baseline.Points - capital.InkTop.Points + 1,
            "the ideograph goes higher over the baseline than the capital");
        Assert.True(layout.Lines[0].InkBottom.Points > layout.Lines[0].Baseline.Points, "and a little under the baseline");
    }

    [Fact]
    public void The_marks_of_an_Arabic_fallback_font_in_a_Latin_line_are_part_of_the_line()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        var style = StyleOf(TestCollections.LatinFamily, 20);

        var layout = Create(fonts, "H \u0628\u064E\u0651", style);

        Assert.Equal(2, layout.LayoutLines[0].Fragments.Select(fragment => fragment.Run.Face).Distinct().Count());
        AssertInk(layout.Lines[0], Reach.Of(InkOf(latin, "H", false, 20), InkOf(arabic, "\u0628\u064E\u0651", true, 20)));
        AssertInk(layout.Lines[0], InkOf(layout, 0));
    }

    // ---- a line that is cut ----------------------------------------------------------------------------------------------------

    // Capitals that are flat at the bottom (O would dip under the baseline by its overshoot).
    private const string Shouting = "HITLE HITLE HITLE HITLE HITLE HITLE";

    [Fact]
    public void The_ellipsis_of_a_line_that_is_cut_is_part_of_the_ink_of_the_line()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(110), MaxLines = 1 };

        var layout = Create(fonts, Shouting, StyleOf(TestCollections.LatinFamily, 12), options);
        var line = layout.Lines[0];

        Assert.True(layout.IsTruncated);
        var kept = Shouting.Substring(line.TextStart, line.TextLength);
        Assert.Equal(Ellipsis, System.Text.Encoding.UTF8.GetString(layout.LayoutLines[0].Fragments[^1].Run.Utf8Text));
        AssertInk(line, Reach.Of(InkOf(latin, kept.TrimEnd(), false, 12), InkOf(latin, Ellipsis, false, 12)));

        // The letters are capitals and end at the baseline: what is under it is the ellipsis, which dips a little (14 of 1000 units).
        Assert.True(line.InkBottom.Points > line.Baseline.Points, "the ellipsis is under the baseline");
    }

    [Fact]
    public void A_line_that_is_cut_without_an_ellipsis_has_no_ink_that_the_ellipsis_would_have()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(110), MaxLines = 1, Ellipsis = false };

        var layout = Create(fonts, Shouting, StyleOf(TestCollections.LatinFamily, 12), options);
        var line = layout.Lines[0];

        Assert.True(layout.IsTruncated);
        AssertInk(line, InkOf(latin, Shouting.Substring(line.TextStart, line.TextLength).TrimEnd(), false, 12));
        Assert.Equal(line.Baseline.Points, line.InkBottom.Points, 9);
    }

    [Fact]
    public void A_line_that_is_too_wide_for_a_box_without_wrapping_is_cut_and_its_ellipsis_is_part_of_its_ink()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(60), Wrap = false };

        var layout = Create(fonts, "HITLE HITLE HITLE", StyleOf(TestCollections.LatinFamily, 12), options);

        Assert.True(layout.IsTruncated);
        AssertInk(layout.Lines[0], InkOf(layout, 0));
        Assert.True(layout.Lines[0].InkBottom.Points > layout.Lines[0].Baseline.Points);
    }

    // ---- nothing to see --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("     ")]
    [InlineData("\u00A0\u00A0")]
    [InlineData("\n")]
    public void A_line_with_no_ink_has_both_bounds_at_its_baseline(string text)
    {
        using var fonts = TestFonts.Collection();
        var layout = Create(fonts, text, StyleOf(TestCollections.LatinFamily, 12));

        foreach (var line in layout.Lines)
        {
            Assert.Equal(line.Baseline, line.InkTop);
            Assert.Equal(line.Baseline, line.InkBottom);
        }
    }

    [Fact]
    public void A_line_with_no_ink_between_two_that_have_some_has_its_bounds_at_its_own_baseline()
    {
        using var fonts = TestFonts.Collection();
        var layout = Create(fonts, "Hg\n  \nHg", StyleOf(TestCollections.LatinFamily, 12));

        Assert.Equal(3, layout.Lines.Count);
        Assert.True(layout.Lines[0].InkTop.Points < layout.Lines[0].Baseline.Points);
        Assert.Equal(layout.Lines[1].Baseline, layout.Lines[1].InkTop);
        Assert.Equal(layout.Lines[1].Baseline, layout.Lines[1].InkBottom);
        Assert.True(layout.Lines[1].Baseline.Points > layout.Lines[0].Baseline.Points);
        Assert.True(layout.Lines[2].InkTop.Points > layout.Lines[1].Baseline.Points);
    }

    // ---- a line that is lower than its font --------------------------------------------------------------------------------------

    [Fact]
    public void A_line_height_that_is_less_than_the_font_puts_the_ink_out_of_the_box_of_the_line()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var layout = Create(fonts, "Hg\nHg", StyleOf(TestCollections.LatinFamily, 20, lineHeight: 0.5));
        var first = layout.Lines[0];
        var second = layout.Lines[1];

        Assert.Equal(10, first.Height.Points, 9);
        AssertInk(first, InkOf(latin, "Hg", false, 20));
        AssertInk(second, InkOf(latin, "Hg", false, 20));
        Assert.True(first.InkTop.Points < 0, "the top of the ink is above the top of the layout");
        Assert.True(first.InkBottom.Points > first.Height.Points, "and the bottom is under the box of the line");
        Assert.True(second.InkTop.Points < first.InkBottom.Points, "the ink of the lines meets");
    }

    [Fact]
    public void A_line_height_that_is_more_than_the_font_does_not_change_how_far_the_ink_goes_from_the_baseline()
    {
        using var fonts = TestFonts.Collection();
        using var latin = TestFonts.Latin();
        var tight = Create(fonts, "Hg", StyleOf(TestCollections.LatinFamily, 20, lineHeight: 1)).Lines[0];
        var loose = Create(fonts, "Hg", StyleOf(TestCollections.LatinFamily, 20, lineHeight: 3)).Lines[0];

        AssertInk(tight, InkOf(latin, "Hg", false, 20));
        AssertInk(loose, InkOf(latin, "Hg", false, 20));
        Assert.Equal(tight.Baseline.Points - tight.InkTop.Points, loose.Baseline.Points - loose.InkTop.Points, 9);
        Assert.Equal(tight.InkBottom.Points - tight.Baseline.Points, loose.InkBottom.Points - loose.Baseline.Points, 9);
        Assert.True(loose.InkTop.Points > 0 && loose.InkBottom.Points < loose.Height.Points);
    }

    // ---- TrueType and CFF -------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("NotoSans-Regular.ttf", "glyf", "Noto Sans", "Hgj,\u00C5")]
    [InlineData("NotoSans-Bold.ttf", "glyf", "Noto Sans", "Hgj,")]
    [InlineData("DejaVuSans.ttf", "glyf", DejaVu, "Hgjp")]
    [InlineData("HattatTestCJK-Regular.otf", "CFF ", "Noto Sans CJK SC", "Hgp,\u4E2D")]
    public void The_ink_of_a_TrueType_face_and_of_a_CFF_face_is_read_the_same_way(string file, string table, string family, string text)
    {
        var bytes = TestFonts.Bytes(file);
        Assert.True(TestFonts.TableRange(bytes, table).Length > 0, $"the font has a '{table}' table");
        using var fonts = new FontCollection();
        fonts.Add(bytes);
        using var face = FontFace.Load(bytes);
        var bold = file.Contains("Bold", StringComparison.Ordinal);

        var layout = Create(fonts, text, new TextStyle { FontFamily = family, Size = 24, Weight = bold ? 700 : 400 });

        AssertInk(layout.Lines[0], InkOf(face, text, false, 24));
        AssertInk(layout.Lines[0], InkOf(layout, 0));
    }

    // ---- the box that the font gives is not always the outline ---------------------------------------------------------------

    // How far the outlines of the glyphs of a text go above the baseline and under it at a size, in points, as Skia draws them (the glyphs are
    // those of the character map, one for each character, so the text has no marks that move).
    private static (double Up, double Down) Outline(byte[] fontBytes, FontFace face, string text, double size)
    {
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(fontBytes));
        using var font = new SKFont(typeface, (float)size);
        var up = double.NegativeInfinity;
        var down = double.NegativeInfinity;
        foreach (var rune in text.EnumerateRunes())
        {
            Assert.True(face.TryGetGlyph(rune.Value, out var glyph));
            using var path = font.GetGlyphPath((ushort)glyph);
            if (path is { IsEmpty: false })
            {
                up = Math.Max(up, -path.TightBounds.Top);
                down = Math.Max(down, path.TightBounds.Bottom);
            }
        }

        return (up, down);
    }

    [Fact]
    public void A_glyph_whose_box_in_the_font_is_smaller_than_its_outline_has_ink_under_the_bottom_of_its_line()
    {
        // U+212D in DejaVu Sans has a box that reaches 24 units under the baseline (of 2048) and an outline that reaches 43: the line has the box.
        var bytes = TestFonts.Bytes("DejaVuSans.ttf");
        using var fonts = TestCollections.Of("DejaVuSans.ttf");
        using var dejaVu = FontFace.Load(bytes);
        const string text = "\u212D";

        var line = Create(fonts, text, StyleOf(DejaVu, 48)).Lines[0];

        AssertInk(line, InkOf(dejaVu, text, false, 48));
        var outline = Outline(bytes, dejaVu, text, 48);
        var bound = line.InkBottom.Points - line.Baseline.Points;
        Assert.True(outline.Down > bound + 0.4, $"the outline goes {outline.Down} pt under the baseline, the bound {bound} pt");
    }

    [Fact]
    public void A_glyph_whose_box_in_the_font_is_larger_than_its_outline_has_a_top_that_is_more_than_a_step_from_its_ink()
    {
        // The box of the Hebrew tav in DejaVu Sans reaches higher than the letter, at 46.35 pt by more than half a point.
        var bytes = TestFonts.Bytes("DejaVuSans.ttf");
        using var fonts = TestCollections.Of("DejaVuSans.ttf");
        using var dejaVu = FontFace.Load(bytes);
        const string text = "\u05EA \u0131";

        var line = Create(fonts, text, StyleOf(DejaVu, 46.35)).Lines[0];

        AssertInk(line, InkOf(dejaVu, text, true, 46.35));
        var outline = Outline(bytes, dejaVu, text, 46.35);
        var bound = line.Baseline.Points - line.InkTop.Points;
        Assert.True(bound > outline.Up + 0.5, $"the outline goes {outline.Up} pt above the baseline, the bound {bound} pt");
    }

    // ---- the picture ------------------------------------------------------------------------------------------------------------

    // The rows of the picture that have ink in them: the first and the last, or null for none.
    private static (int First, int Last)? InkRows(SKBitmap bitmap)
    {
        int? first = null;
        var last = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y) != SKColors.White)
                {
                    first ??= y;
                    last = y;
                    break;
                }
            }
        }

        return first is { } row ? (row, last) : null;
    }

    [Theory]
    [InlineData(96, "Hgj,", "HELIT")]
    [InlineData(288, "Hgj,", "HELIT")]
    [InlineData(96, "\u00C5Q\u030A", "A\u0323\u0301")]
    [InlineData(288, "\u00C5Q\u030A", "A\u0323\u0301")]
    [InlineData(96, "H\u4E2D", "pg\u4E2D")]
    [InlineData(288, "H\u4E2D", "pg\u4E2D")]
    [InlineData(96, "\u0628\u064E\u0651", "\u0627\u0644\u0639\u0631\u0628\u064A\u0629")]
    [InlineData(288, "\u0628\u064E\u0651", "\u0627\u0644\u0639\u0631\u0628\u064A\u0629")]
    [InlineData(96, Ellipsis, "H" + Ellipsis)]
    [InlineData(288, Ellipsis, "H" + Ellipsis)]
    public void The_ink_that_is_drawn_is_in_the_bounds_of_its_line_and_the_bounds_are_not_a_pixel_away_from_it(int dpi, string first, string second)
    {
        using var fonts = TestFonts.Collection();
        foreach (var text in new[] { first, second })
        {
            var layout = Create(fonts, text, StyleOf(TestCollections.LatinFamily, 30));
            var line = layout.Lines[0];

            // The baseline of the layout is at 30 pt from the top of the page: a whole number of pixels at 96 and at 288 dpi, because the baseline of
            // a line of text is put on a pixel when it is drawn.
            var top = 30 - line.Baseline.Points;
            var document = new Document(new DocumentOptions { Fonts = fonts });
            var page = document.AddPage(new PageSize(Length.Pt(120), Length.Pt(60)), Length.Zero);
            page.AddText(layout, Length.Pt(10), Length.Pt(top), Color.FromHex("#000000"));

            using var bitmap = SKBitmap.Decode(document.RenderPage(0, dpi));
            var ink = InkRows(bitmap) ?? throw new InvalidOperationException($"nothing is drawn for '{text}'");
            var scale = dpi / 72.0;
            var boundsTop = (top + line.InkTop.Points) * scale;
            var boundsBottom = (top + line.InkBottom.Points) * scale;
            var firstRow = (int)Math.Floor(boundsTop + 1e-6);
            var lastRow = (int)Math.Ceiling(boundsBottom - 1e-6) - 1;

            Assert.True(ink.First >= firstRow, $"'{text}' at {dpi} dpi: ink in row {ink.First}, above the bounds that start in row {firstRow}");
            Assert.True(ink.Last <= lastRow, $"'{text}' at {dpi} dpi: ink in row {ink.Last}, under the bounds that end in row {lastRow}");
            Assert.True(ink.First - firstRow <= 1, $"'{text}' at {dpi} dpi: the bounds start in row {firstRow} and the ink in row {ink.First}");
            Assert.True(lastRow - ink.Last <= 1, $"'{text}' at {dpi} dpi: the bounds end in row {lastRow} and the ink in row {ink.Last}");
        }
    }
}
