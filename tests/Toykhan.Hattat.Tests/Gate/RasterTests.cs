using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

public class RasterTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Subset_and_full_font_render_identical_pixels(bool ligatureFont)
    {
        using var face = ligatureFont ? TestFonts.ArabicLigature() : TestFonts.Arabic();
        var run = HarfBuzzShaper.Shape(face, TestText.ArabicLamAlef, 14, RunDirection.RightToLeft);
        using var full = SkiaTypefaceFactory.Create(face.Data, 0);
        using var sub = SkiaTypefaceFactory.Create(FontSubsetter.Subset(face, run.GlyphIds.Distinct().ToArray()), 0);
        Assert.Equal(GatePdf.RenderPng(new[] { run }, _ => full), GatePdf.RenderPng(new[] { run }, _ => sub));
    }

    [Fact]
    public void Gate_page_matches_the_golden_image_within_tolerance()
    {
        const string fileName = "gate-page.png";
        var png = GatePage.RenderPng();
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), png);
            Golden.FailAfterUpdate(fileName);
        }

        var (inkRatio, meanAbs) = InkDiff.Compare(png, File.ReadAllBytes(Golden.OutputPath(fileName)));
        Assert.True(inkRatio >= 0.85, $"ink ratio {inkRatio}");
        Assert.True(meanAbs <= 40, $"mean abs {meanAbs}");
    }
}
