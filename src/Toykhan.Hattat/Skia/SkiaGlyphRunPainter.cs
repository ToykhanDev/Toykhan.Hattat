using SkiaSharp;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Skia;

/// <summary>Draws shaped glyph runs on a Skia canvas.</summary>
internal static class SkiaGlyphRunPainter
{
    /// <summary>
    /// Draws the run together with its source text and cluster map. The PDF backend uses these to record
    /// which characters each glyph stands for, so that readers recover the original text.
    /// <paramref name="baselineY"/> grows downwards, as Skia's axes do.
    /// </summary>
    public static void Draw(SKCanvas canvas, GlyphRun run, SKTypeface typeface, float x, float baselineY, SKColor color)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(typeface);

        var count = run.GlyphIds.Length;
        if (run.X.Length != count || run.Y.Length != count || run.Clusters.Length != count)
        {
            throw new ArgumentException("The glyph, position and cluster arrays of the run differ in length.", nameof(run));
        }

        // The native text blob trusts these values; a cluster outside the text would be read out of bounds.
        foreach (var cluster in run.Clusters)
        {
            if (cluster >= (uint)run.Utf8Text.Length)
            {
                throw new ArgumentException("A cluster of the run points outside its text.", nameof(run));
            }
        }

        if (count == 0)
        {
            return;
        }

        // No hinting and subpixel positioning: glyphs sit where shaping put them, on every system.
        using var font = new SKFont(typeface, run.SizePt)
        {
            Edging = SKFontEdging.Antialias,
            Hinting = SKFontHinting.None,
            Subpixel = true,
            LinearMetrics = true,
            BaselineSnap = false,
        };

        var positions = new SKPoint[count];
        for (var i = 0; i < count; i++)
        {
            positions[i] = new SKPoint(run.X[i], -run.Y[i]);
        }

        using var builder = new SKTextBlobBuilder();
        var buffer = builder.AllocatePositionedTextRun(font, count, run.Utf8Text.Length);
        buffer.SetGlyphs(run.GlyphIds);
        buffer.SetPositions(positions);
        buffer.SetText(run.Utf8Text);
        buffer.SetClusters(run.Clusters);

        using var blob = builder.Build();
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(blob, x, baselineY, paint);
    }
}
