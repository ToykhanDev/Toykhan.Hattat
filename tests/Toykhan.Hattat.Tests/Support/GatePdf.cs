using SkiaSharp;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Draws glyph runs onto a single page, as a PDF or as a PNG, for the gate tests.</summary>
internal static class GatePdf
{
    public const float Left = 10;

    private static readonly DateTime FixedTime = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Draws each run in the given order, one after another on one line; returns a one-page PDF.</summary>
    public static byte[] Render(IReadOnlyList<GlyphRun> runs, Func<FontFace, SKTypeface> typefaceFor, float pageWidth = 420, float pageHeight = 80)
    {
        return RenderPdf(pageWidth, pageHeight, canvas => DrawLine(canvas, runs, typefaceFor, pageHeight / 2));
    }

    public static byte[] RenderPng(IReadOnlyList<GlyphRun> runs, Func<FontFace, SKTypeface> typefaceFor, float pageWidth = 420, float pageHeight = 80, float scale = 2)
    {
        return RenderPng(pageWidth, pageHeight, scale, canvas => DrawLine(canvas, runs, typefaceFor, pageHeight / 2));
    }

    public static byte[] RenderPdf(float pageWidth, float pageHeight, Action<SKCanvas> draw)
    {
        using var stream = new MemoryStream();
        var metadata = new SKDocumentPdfMetadata
        {
            Creation = FixedTime,
            Modified = FixedTime,
        };
        using (var document = SKDocument.CreatePdf(stream, metadata))
        {
            var canvas = document.BeginPage(pageWidth, pageHeight);
            draw(canvas);
            document.EndPage();
            document.Close();
        }

        return stream.ToArray();
    }

    public static byte[] RenderPng(float pageWidth, float pageHeight, float scale, Action<SKCanvas> draw)
    {
        var info = new SKImageInfo((int)MathF.Ceiling(pageWidth * scale), (int)MathF.Ceiling(pageHeight * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        draw(canvas);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static void DrawLine(SKCanvas canvas, IReadOnlyList<GlyphRun> runs, Func<FontFace, SKTypeface> typefaceFor, float baselineY)
    {
        var x = Left;
        foreach (var run in runs)
        {
            SkiaGlyphRunPainter.Draw(canvas, run, typefaceFor(run.Face), x, baselineY, SKColors.Black);
            x += run.Advance;
        }
    }
}
