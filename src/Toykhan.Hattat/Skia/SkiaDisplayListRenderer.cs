using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Skia;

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
    /// <exception cref="NotSupportedException">The page has an item of a kind that is not known.</exception>
    public static void Draw(SKCanvas canvas, DisplayList page, SkiaTypefaceCache typefaces)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(typefaces);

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
                    DrawGlyphs(canvas, glyphs, typefaces);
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

    private static void DrawGlyphs(SKCanvas canvas, GlyphRunItem item, SkiaTypefaceCache typefaces)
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

        foreach (var (part, offset) in InParts(run))
        {
            SkiaGlyphRunPainter.Draw(canvas, part, typeface, x + offset, baseline, color, blankGlyph);
        }
    }

    // The parts of a run that are drawn one after the other, each with where it starts in the run, in the order of the text. The glyphs of a run that
    // goes from right to left are in the order of sight, the reverse of the order of the text, so its parts are drawn from the last to the first: the
    // glyphs of the file then read in the order of the text, as those of a run that is drawn whole. A run that cannot be cut (see CanBeCut) is one part.
    internal static IReadOnlyList<(GlyphRun Part, float Offset)> InParts(GlyphRun run)
    {
        if (!CanBeCut(run))
        {
            return [(run, 0f)];
        }

        var count = run.GlyphIds.Length;
        var parts = new List<(GlyphRun, float)>((count / MaxGlyphsPerDraw) + 1);
        var start = 0;
        while (start < count)
        {
            var end = Math.Min(count, start + MaxGlyphsPerDraw);
            while (end < count && run.Clusters[end] == run.Clusters[end - 1])
            {
                end++; // not in the middle of a cluster
            }

            parts.Add((run.Slice(start, end - start), run.PenX[start]));
            start = end;
        }

        if (run.Direction == RunDirection.RightToLeft)
        {
            parts.Reverse();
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
