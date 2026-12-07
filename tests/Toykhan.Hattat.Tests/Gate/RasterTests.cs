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
    public void Missing_character_placeholder_survives_subsetting()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "A\u4E2DB", 14, RunDirection.LeftToRight);
        Assert.Contains((ushort)0, run.GlyphIds);
        using var full = SkiaTypefaceFactory.Create(face.Data, 0);
        using var sub = SkiaTypefaceFactory.Create(FontSubsetter.Subset(face, run.GlyphIds.Distinct().ToArray()), 0);
        Assert.Equal(GatePdf.RenderPng(new[] { run }, _ => full), GatePdf.RenderPng(new[] { run }, _ => sub));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Glyphs_are_drawn_where_shaping_put_them(bool rightToLeft)
    {
        using var face = rightToLeft ? TestFonts.ArabicLigature() : TestFonts.Latin();
        var text = rightToLeft ? TestText.ArabicNoLigature : TestText.Turkish;
        var run = HarfBuzzShaper.Shape(face, text, 14, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        using var document = UglyToad.PdfPig.PdfDocument.Open(GatePdf.Render(new[] { run }, _ => typeface));
        var drawn = document.GetPage(1).Letters.Select(l => l.StartBaseLine.X).ToArray();

        Assert.Equal(run.GlyphIds.Length, drawn.Length);
        for (var i = 0; i < drawn.Length; i++)
        {
            Assert.InRange(drawn[i] - (GatePdf.Left + run.X[i]), -0.05, 0.05);
        }
    }

    [Fact]
    public void Painter_rejects_runs_whose_arrays_do_not_belong_together()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, "Hattat", 14, RunDirection.LeftToRight);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        using var bitmap = new SkiaSharp.SKBitmap(64, 32);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        var shortClusters = run with { Clusters = run.Clusters[..^1] };
        var shortPositions = run with { X = run.X[..^1] };
        var clusterOutsideText = run with { Clusters = run.Clusters.Select(c => c + 1000).ToArray() };
        foreach (var broken in new[] { shortClusters, shortPositions, clusterOutsideText })
        {
            Assert.Throws<ArgumentException>(() => SkiaGlyphRunPainter.Draw(canvas, broken, typeface, 0, 16, SkiaSharp.SKColors.Black));
        }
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

        // Each line is compared on its own, so that a fault in one line cannot hide in the ink of the others.
        // The golden image was made on Linux, where every supported system reproduces it almost exactly, so
        // the Linux limits are tight enough to catch a single dropped accent. Windows and macOS rasterize
        // with their own font engines; their limits only catch gross faults such as a missing or unjoined line.
        var linux = OperatingSystem.IsLinux();
        var minInkRatio = linux ? 0.995 : 0.93;
        var maxMeanAbs = linux ? 1.0 : 25.0;
        var golden = File.ReadAllBytes(Golden.OutputPath(fileName));
        for (var line = 0; line < GatePage.LineCount; line++)
        {
            var (rowFrom, rowTo) = GatePage.LineRows(line);
            var (inkRatio, meanAbs) = InkDiff.Compare(png, golden, rowFrom, rowTo);
            Assert.True(inkRatio >= minInkRatio, $"line {line}: ink ratio {inkRatio}");
            Assert.True(meanAbs <= maxMeanAbs, $"line {line}: mean abs {meanAbs}");
        }
    }
}
