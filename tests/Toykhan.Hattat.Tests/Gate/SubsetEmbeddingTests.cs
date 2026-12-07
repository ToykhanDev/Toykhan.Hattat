using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>First gate, criterion 2: fonts with TrueType outlines are embedded as the subset we supply.</summary>
public class SubsetEmbeddingTests
{
    private static (byte[] Full, byte[] Subset, int SubsetFontLength) RenderBoth(FontFace face, string text, RunDirection direction)
    {
        var run = HarfBuzzShaper.Shape(face, text, 14, direction);
        var subsetBytes = FontSubsetter.Subset(face, run.GlyphIds.Distinct().ToArray());
        using var full = SkiaTypefaceFactory.Create(face.Data, face.FaceIndex);
        using var sub = SkiaTypefaceFactory.Create(subsetBytes, 0);
        return (GatePdf.Render(new[] { run }, _ => full), GatePdf.Render(new[] { run }, _ => sub), subsetBytes.Length);
    }

    [Fact]
    public void Truetype_font_is_embedded_as_the_subset_we_supplied()
    {
        using var face = TestFonts.Latin();
        var (_, subset, subsetLength) = RenderBoth(face, TestText.Turkish, RunDirection.LeftToRight);
        var lengths = PdfBytes.EmbeddedFontLengths(subset);
        Assert.Single(lengths);
        Assert.True(lengths[0] <= subsetLength, $"{lengths[0]} vs {subsetLength}");
        Assert.True(lengths[0] < face.Data.Length / 4, $"{lengths[0]} vs {face.Data.Length}");
    }

    [Fact]
    public void Subset_pdf_is_at_most_a_quarter_of_the_full_font_pdf()
    {
        using var face = TestFonts.Latin();
        var (full, subset, _) = RenderBoth(face, TestText.Turkish, RunDirection.LeftToRight);
        Assert.True(subset.Length * 4 <= full.Length, $"{subset.Length} vs {full.Length}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_reads_back_exactly_from_the_subset_pdf(bool arabic)
    {
        using var face = arabic ? TestFonts.ArabicLigature() : TestFonts.Latin();
        var text = arabic ? TestText.ArabicLamAlef : TestText.Turkish;
        var (_, subset, _) = RenderBoth(face, text, arabic ? RunDirection.RightToLeft : RunDirection.LeftToRight);
        Assert.Equal(text, LogicalTextReader.Read(subset));
    }

    [Fact]
    public void Arabic_with_separate_mark_glyphs_reads_back_exactly_from_the_subset_pdf()
    {
        using var face = TestFonts.Arabic();
        var (_, subset, _) = RenderBoth(face, TestText.ArabicNoLigature, RunDirection.RightToLeft);
        Assert.Equal(TestText.ArabicNoLigature, LogicalTextReader.Read(subset));
    }

    [Fact]
    public void Cff_font_is_written_as_type3_and_text_still_reads_back()
    {
        using var face = TestFonts.Cjk();
        var (_, subset, _) = RenderBoth(face, TestText.Chinese, RunDirection.LeftToRight);
        Assert.True(PdfBytes.ContainsType3Font(subset));
        Assert.Equal(TestText.Chinese, LogicalTextReader.Read(subset));
    }

    [Fact]
    public void Gate_page_text_reads_back_line_by_line()
    {
        var text = LogicalTextReader.Read(GatePage.RenderPdf());
        Assert.Equal(TestText.Turkish + TestText.ArabicNoLigature + TestText.ArabicLamAlef + TestText.Chinese, text);
    }
}
