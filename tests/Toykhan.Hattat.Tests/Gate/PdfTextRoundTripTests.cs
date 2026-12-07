using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>First gate, criterion 1: text read back from the PDF equals the source text.</summary>
public class PdfTextRoundTripTests
{
    private static string RoundTrip(FontFace face, string text, RunDirection direction)
    {
        var run = HarfBuzzShaper.Shape(face, text, 14, direction);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, face.FaceIndex);
        return LogicalTextReader.Read(GatePdf.Render(new[] { run }, _ => typeface));
    }

    [Fact]
    public void Turkish_text_reads_back_exactly()
    {
        using var face = TestFonts.Latin();
        Assert.Equal(TestText.Turkish, RoundTrip(face, TestText.Turkish, RunDirection.LeftToRight));
    }

    [Fact]
    public void Arabic_text_reads_back_with_base_letters()
    {
        using var face = TestFonts.Arabic();
        Assert.Equal(TestText.ArabicNoLigature, RoundTrip(face, TestText.ArabicNoLigature, RunDirection.RightToLeft));
    }

    [Fact]
    public void Arabic_lam_alef_ligatures_read_back_in_logical_order()
    {
        using var face = TestFonts.ArabicLigature();
        Assert.Equal(TestText.ArabicLamAlef, RoundTrip(face, TestText.ArabicLamAlef, RunDirection.RightToLeft));
    }

    [Fact]
    public void Arabic_drawn_with_separate_mark_glyphs_reads_back_in_logical_order()
    {
        using var face = TestFonts.Arabic();
        Assert.Equal(TestText.ArabicLamAlef, RoundTrip(face, TestText.ArabicLamAlef, RunDirection.RightToLeft));
    }

    [Fact]
    public void Chinese_text_reads_back_with_the_original_code_points()
    {
        using var face = TestFonts.Cjk();
        Assert.Equal(TestText.Chinese, RoundTrip(face, TestText.Chinese, RunDirection.LeftToRight));
    }

    [Fact]
    public void Mixed_line_built_from_three_runs_reads_back_in_logical_order()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        var runs = new[]
        {
            HarfBuzzShaper.Shape(latin, TestText.MixedPieces[0], 14, RunDirection.LeftToRight),
            HarfBuzzShaper.Shape(arabic, TestText.MixedPieces[1], 14, RunDirection.RightToLeft),
            HarfBuzzShaper.Shape(latin, TestText.MixedPieces[2], 14, RunDirection.LeftToRight),
        };
        using var tl = SkiaTypefaceFactory.Create(latin.Data, 0);
        using var ta = SkiaTypefaceFactory.Create(arabic.Data, 0);
        var pdf = GatePdf.Render(runs, f => ReferenceEquals(f, latin) ? tl : ta);
        Assert.Equal(string.Concat(TestText.MixedPieces), LogicalTextReader.Read(pdf));
    }

    [Fact]
    public void Empty_run_draws_nothing_and_does_not_fail()
    {
        using var face = TestFonts.Latin();
        Assert.Equal("", RoundTrip(face, "", RunDirection.LeftToRight));
    }

    [Fact]
    public void Page_has_the_requested_size()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "a", 14, RunDirection.LeftToRight);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        using var doc = UglyToad.PdfPig.PdfDocument.Open(GatePdf.Render(new[] { run }, _ => typeface, 300, 120));
        Assert.Equal(1, doc.NumberOfPages);
        Assert.Equal(300, doc.GetPage(1).Width, 1);
        Assert.Equal(120, doc.GetPage(1).Height, 1);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    public void Typeface_factory_rejects_bytes_that_are_not_a_font(byte[] data)
    {
        Assert.Throws<HattatFontException>(() => SkiaTypefaceFactory.Create(data, 0));
    }
}
