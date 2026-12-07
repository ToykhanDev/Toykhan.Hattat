using System.Globalization;
using System.Runtime.InteropServices;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// Prints the numbers behind the gate report for the system the tests run on.
/// It asserts nothing beyond what the other gate tests assert. The line is written to
/// gate-measurements.txt next to the test assembly, and CI prints that file.
/// </summary>
public class GateMeasurements
{
    [Fact]
    public void Report()
    {
        var page = GatePage.RenderPng();
        var golden = File.ReadAllBytes(Golden.OutputPath("gate-page.png"));
        var (inkRatio, meanAbs) = InkDiff.Compare(page, golden);
        var lines = string.Join(
            " ",
            Enumerable.Range(0, GatePage.LineCount).Select(i =>
            {
                var (rowFrom, rowTo) = GatePage.LineRows(i);
                var (ratio, mean) = InkDiff.Compare(page, golden, rowFrom, rowTo);
                return string.Create(CultureInfo.InvariantCulture, $"line{i}={ratio:0.0000}/{mean:0.00}");
            }));

        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, TestText.Turkish, 14, RunDirection.LeftToRight);
        var subsetBytes = FontSubsetter.Subset(face, run.GlyphIds.Distinct().ToArray());
        using var full = SkiaTypefaceFactory.Create(face.Data, 0);
        using var sub = SkiaTypefaceFactory.Create(subsetBytes, 0);
        var fullPdf = GatePdf.Render(new[] { run }, _ => full);
        var subsetPdf = GatePdf.Render(new[] { run }, _ => sub);

        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"GATE rid={RuntimeInformation.RuntimeIdentifier} runtime={Environment.Version} skia={SkiaSharp.SkiaSharpVersion.Native} " +
            $"inkRatio={inkRatio:0.0000} meanAbs={meanAbs:0.00} {lines} " +
            $"fontBytes={face.Data.Length} subsetFontBytes={subsetBytes.Length} fullPdfBytes={fullPdf.Length} subsetPdfBytes={subsetPdf.Length} " +
            $"gatePagePdfBytes={GatePage.RenderPdf().Length}");
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "gate-measurements.txt"), line + "\n");

        Assert.True(subsetPdf.Length < fullPdf.Length);
    }
}
