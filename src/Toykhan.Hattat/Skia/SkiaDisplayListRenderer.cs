using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Skia;

/// <summary>The order in which the parts of a long run that goes from right to left are drawn, one after the other (a run that goes from left to right has no choice).</summary>
internal enum PartOrder
{
    /// <summary>The order of the text: the last part of the glyphs first, so that the glyphs of a file read in the order of the text, as those of a run that is drawn whole do.</summary>
    Text,

    /// <summary>The order of the glyphs: the first part first, as the glyphs of a run that is drawn whole are painted, so that a picture of the parts is the picture of the whole.</summary>
    Glyphs,
}

/// <summary>
/// Draws the display list of a page on a Skia canvas whose unit is the point: the PDF page and the raster of a page image are drawn by this
/// one method, so what the file and the image show is one picture.
/// </summary>
internal static class SkiaDisplayListRenderer
{
    /// <summary>
    /// The most glyphs that are given to Skia at once. For each cluster of a run the PDF writer of Skia looks at the clusters of all the glyphs
    /// of the run to find where the text of the cluster ends, so that a run costs the square of its glyphs (2,000 glyphs take 4 ms, 32,000 take 1 s).
    /// A run of a line is as long as the line, and a line as the width of its box, which can be far more than a page, so a longer run is drawn
    /// in parts that begin where a cluster begins.
    /// </summary>
    internal const int MaxGlyphsPerDraw = 256;

    /// <summary>Draws the items of the page in the order in which they are in the list.</summary>
    /// <param name="canvas">The canvas; one unit of it is a point.</param>
    /// <param name="page">The display list of the page.</param>
    /// <param name="typefaces">The typefaces of the fonts of all the glyph runs of the page.</param>
    /// <param name="partOrder">The order in which the parts of a long run are drawn.</param>
    /// <param name="images">The images of all the pictures of the page; it may be null for a page that has none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="partOrder"/> is not one of the orders.</exception>
    /// <exception cref="ArgumentException">The page has a picture and <paramref name="images"/> is null or does not have it.</exception>
    /// <exception cref="NotSupportedException">The page has an item of a kind that is not known.</exception>
    public static void Draw(SKCanvas canvas, DisplayList page, SkiaTypefaceCache typefaces, PartOrder partOrder, SkiaImageCache? images = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(typefaces);
        if (!Enum.IsDefined(partOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(partOrder), partOrder, "The order of the parts is not one that is known.");
        }

        foreach (var item in page.Items)
        {
            switch (item)
            {
                case RectItem rectangle:
                    DrawRectangle(canvas, rectangle);
                    break;
                case LineItem line:
                    DrawLine(canvas, line);
                    break;
                case GlyphRunItem glyphs:
                    DrawGlyphs(canvas, glyphs, typefaces, partOrder);
                    break;
                case ImageItem picture:
                    DrawImage(canvas, picture,
                        images ?? throw new ArgumentException("The page has a picture, and no images were given.", nameof(images)));
                    break;
                default:
                    throw new NotSupportedException($"An item of the type {item.GetType().Name} cannot be drawn.");
            }
        }
    }

    // The fill, then the outline over it. The outline is inside the rectangle: the frame between the rectangle and the rectangle that is the width of the
    // outline smaller on every side (all of the rectangle if there is no such rectangle, as when the outline is wider than half of a side).
    private static void DrawRectangle(SKCanvas canvas, RectItem item)
    {
        var (x, y) = (Points(item.XFixed), Points(item.YFixed));
        var (width, height) = (Points(item.WidthFixed), Points(item.HeightFixed));
        var outer = new SKRect(x, y, x + width, y + height);

        if (item.Fill.Alpha > 0)
        {
            using var fill = new SKPaint { Color = ToSkia(item.Fill), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawRect(outer, fill);
        }

        if (item.Stroke.Alpha > 0 && item.StrokeWidthFixed > 0)
        {
            var stroke = Points(item.StrokeWidthFixed);
            using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            builder.AddRect(outer, SKPathDirection.Clockwise);
            if (width > 2 * stroke && height > 2 * stroke)
            {
                builder.AddRect(new SKRect(x + stroke, y + stroke, x + width - stroke, y + height - stroke), SKPathDirection.Clockwise);
            }

            using var frame = builder.Detach();
            using var paint = new SKPaint { Color = ToSkia(item.Stroke), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawPath(frame, paint);
        }
    }

    // The picture fills the rectangle of the item, the same in the PDF and in the page image. How its pixels are mixed when its size on the paper is
    // not the size of its pixels is Sampling's.
    private static void DrawImage(SKCanvas canvas, ImageItem item, SkiaImageCache images)
    {
        var image = images.Get(item.Image, item.Grayscale);
        var (x, y) = (Points(item.XFixed), Points(item.YFixed));
        var (width, height) = (Points(item.WidthFixed), Points(item.HeightFixed));
        var scale = canvas.TotalMatrix.ScaleX * width / image.Width;
        // With the edges smoothed: a picture that is thinner than a pixel of the output (a line of an image) has no row of pixels of its own and is
        // lost, where it is drawn in the share of the pixel that it covers with the smoothing, as the lines and the rectangles are.
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(image, new SKRect(x, y, x + width, y + height), Sampling(scale), paint);
    }

    /// <summary>
    /// How the pixels of a picture are mixed for a size on the paper. Where each pixel is made larger the pixels are shown as they are (nearest), so
    /// that an image of a bar code that is made larger keeps its edges sharp and does not blur them; where it is made smaller the pixels are averaged
    /// (a mipmap), so that a code of thin lines that is made smaller stays a code of grey bars that can be read, and not lines that are lost.
    /// </summary>
    /// <param name="scale">The size of a pixel of the picture on the output, in the pixels of the output (1 is a pixel for a pixel).</param>
    internal static SKSamplingOptions Sampling(float scale) =>
        scale >= 1 ? new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

    private static void DrawLine(SKCanvas canvas, LineItem item)
    {
        using var paint = new SKPaint
        {
            Color = ToSkia(item.Color),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Points(item.ThicknessFixed),
            StrokeCap = SKStrokeCap.Butt,
        };
        canvas.DrawLine(Points(item.X1Fixed), Points(item.Y1Fixed), Points(item.X2Fixed), Points(item.Y2Fixed), paint);
    }

    private static void DrawGlyphs(SKCanvas canvas, GlyphRunItem item, SkiaTypefaceCache typefaces, PartOrder partOrder)
    {
        var run = item.Run;
        var typeface = typefaces.Get(run.Face);
        var blankGlyph = typefaces.BlankGlyph(run.Face);
        var (x, baseline) = (Points(item.XFixed), Points(item.BaselineYFixed));
        var color = ToSkia(item.Color);

        if (run.GlyphIds.Length <= MaxGlyphsPerDraw)
        {
            SkiaGlyphRunPainter.Draw(canvas, run, typeface, x, baseline, color, blankGlyph);
            return;
        }

        // A file reads in the order of the text, so the parts of a run that goes from right to left, whose glyphs are in the order of sight, the reverse of
        // that of the text, are drawn from the last to the first for it. A picture has no text to read, and what the order changes in it is how the edges of
        // glyphs that overlap are blended (in 8 bits, one over the other is not the other over the one, to the last grey level): its parts are drawn in the
        // order of the glyphs, as the glyphs of a run that is drawn whole are, so that the picture of the parts is the picture of the whole.
        var parts = InParts(run);
        var lastToFirst = partOrder == PartOrder.Text && run.Direction == RunDirection.RightToLeft;
        for (var i = 0; i < parts.Count; i++)
        {
            SkiaGlyphRunPainter.Draw(canvas, parts[lastToFirst ? parts.Count - 1 - i : i], typeface, x, baseline, color, blankGlyph);
        }
    }

    // The parts of a run that are drawn one after the other, in the order of its glyphs (for a run that goes from right to left that is the order of sight,
    // the reverse of the order of the text: see DrawGlyphs for the order in which they are drawn). Each part keeps the positions of the run, so that it is
    // drawn where the run is drawn and each glyph is where the run has it, to the bit (see GlyphRun.Slice). A run that cannot be cut (see CanBeCut) is one part.
    internal static IReadOnlyList<GlyphRun> InParts(GlyphRun run)
    {
        if (!CanBeCut(run))
        {
            return [run];
        }

        var count = run.GlyphIds.Length;
        var parts = new List<GlyphRun>((count / MaxGlyphsPerDraw) + 1);
        var start = 0;
        while (start < count)
        {
            var end = Math.Min(count, start + MaxGlyphsPerDraw);
            while (end < count && run.Clusters[end] == run.Clusters[end - 1])
            {
                end++; // not in the middle of a cluster
            }

            parts.Add(run.Slice(start, end - start, keepPositions: true));
            start = end;
        }

        return parts;
    }

    // Whether a part can be cut from the run wherever a cluster begins. That is so when the arrays of the run are as long as one another, and its
    // clusters are places in its text that are in the order of its direction (up in a run that goes from left to right, down in a run that goes from
    // right to left, a cluster of more than one glyph being the same place for each of them), which is how the shaper gives them. In another order
    // the clusters do not say where a cluster begins, and the run is drawn whole: slowly where it is very long, and right.
    private static bool CanBeCut(GlyphRun run)
    {
        var count = run.GlyphIds.Length;
        if (run.X.Length != count || run.Y.Length != count || run.Clusters.Length != count || run.PenX.Length != count
            || run.AdvancesFixed.Length != count || run.UnsafeToBreak.Length != count)
        {
            return false;
        }

        var goesDown = run.Direction == RunDirection.RightToLeft;
        for (var i = 0; i < count; i++)
        {
            if (run.Clusters[i] >= (uint)run.Utf8Text.Length || (i > 0 && (goesDown ? run.Clusters[i] > run.Clusters[i - 1] : run.Clusters[i] < run.Clusters[i - 1])))
            {
                return false;
            }
        }

        return true;
    }

    private static float Points(int fixedPoints) => Fixed.ToPoints(fixedPoints);

    private static SKColor ToSkia(Color color) => new(color.Red, color.Green, color.Blue, color.Alpha);
}
