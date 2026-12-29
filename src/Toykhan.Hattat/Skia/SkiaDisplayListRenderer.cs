using System.Text;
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
    /// <param name="typefaces">The typefaces of the fonts of all the glyph runs of the page, those in its groups too.</param>
    /// <param name="partOrder">The order in which the parts of a long run are drawn.</param>
    /// <param name="images">The images of all the pictures of the page; it may be null for a page that has none.</param>
    /// <param name="links">
    /// Whether the links of the page are put on the canvas. Only a PDF page can hold one, so the writer of the PDF asks for them and a page image
    /// does not. </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="partOrder"/> is not one of the orders.</exception>
    /// <exception cref="ArgumentException">The page has a picture and <paramref name="images"/> is null or does not have it.</exception>
    /// <exception cref="NotSupportedException">The page has an item of a kind that is not known.</exception>
    public static void Draw(SKCanvas canvas, DisplayList page, SkiaTypefaceCache typefaces, PartOrder partOrder, SkiaImageCache? images = null,
        bool links = false)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(typefaces);
        if (!Enum.IsDefined(partOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(partOrder), partOrder, "The order of the parts is not one that is known.");
        }

        DrawItems(canvas, page.Items, typefaces, partOrder, images, links);
    }

    private static void DrawItems(
        SKCanvas canvas, IReadOnlyList<DisplayItem> items, SkiaTypefaceCache typefaces, PartOrder partOrder, SkiaImageCache? images, bool links)
    {
        foreach (var item in items)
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
                case PathItem path:
                    DrawPath(canvas, path);
                    break;
                case GroupItem group:
                    DrawGroup(canvas, group, typefaces, partOrder, images, links);
                    break;
                case LinkItem link:
                    if (links)
                    {
                        DrawLink(canvas, link);
                    }

                    break;
                default:
                    throw new NotSupportedException($"An item of the type {item.GetType().Name} cannot be drawn.");
            }
        }
    }

    // The clip and then the layer are on top of one save, so one restore undoes both, and the canvas is left as it was also when an item cannot be
    // drawn. The layer is what fades the group as one: the items are drawn into it as they are, and it is put back with the alpha. A PDF keeps a
    // layer as a transparency group of the items, not as a picture of them.
    private static void DrawGroup(
        SKCanvas canvas, GroupItem group, SkiaTypefaceCache typefaces, PartOrder partOrder, SkiaImageCache? images, bool links)
    {
        var saved = canvas.Save();
        try
        {
            if (group.ClipXFixed is { } clipX)
            {
                var clip = Box(clipX, group.ClipYFixed, group.ClipWidthFixed, group.ClipHeightFixed);
                canvas.ClipRect(clip, SKClipOperation.Intersect, antialias: true);
            }

            if (group.Alpha < 255)
            {
                using var fade = new SKPaint { Color = SKColors.Black.WithAlpha(group.Alpha) };

                // A layer is as large as the clip, the whole page when there is none, and it costs by its size. It is made as small as what the
                // group draws where that can be told, with 2 pixels around for the soft edges and for lines that are thinner than a pixel.
                if (BoundsOf(group.Items) is { } bounds)
                {
                    var margin = 2 / canvas.TotalMatrix.ScaleX;
                    bounds.Inflate(margin, margin);
                    canvas.SaveLayer(bounds, fade);
                }
                else
                {
                    canvas.SaveLayer(fade);
                }
            }

            DrawItems(canvas, group.Items, typefaces, partOrder, images, links);
        }
        finally
        {
            canvas.RestoreToCount(saved);
        }
    }

    // A rectangle that holds all that the items draw; null when that cannot be told (a run of glyphs has no box here) or there is nothing to tell it
    // of. It may be larger than what is drawn and never smaller: what is outside of the bounds of a layer is lost.
    private static SKRect? BoundsOf(IReadOnlyList<DisplayItem> items)
    {
        SKRect? all = null;
        foreach (var item in items)
        {
            if (item is LinkItem)
            {
                continue;
            }

            SKRect? one = item switch
            {
                RectItem rectangle => Box(rectangle.XFixed, rectangle.YFixed, rectangle.WidthFixed, rectangle.HeightFixed),
                ImageItem picture => Box(picture.XFixed, picture.YFixed, picture.WidthFixed, picture.HeightFixed),
                LineItem line => Around(
                    [Points(line.X1Fixed), Points(line.X2Fixed)], [Points(line.Y1Fixed), Points(line.Y2Fixed)], Points(line.ThicknessFixed)),
                PathItem path => BoundsOfPath(path),
                GroupItem { ClipXFixed: { } clipX } group => Box(clipX, group.ClipYFixed, group.ClipWidthFixed, group.ClipHeightFixed),
                GroupItem group => BoundsOf(group.Items),
                _ => null,
            };
            // A miter limit that no float can hold gives a box without an end.
            if (one is not { } box || !(float.IsFinite(box.Width) && float.IsFinite(box.Height)))
            {
                return null;
            }

            all = all is { } so
                ? new SKRect(Math.Min(so.Left, box.Left), Math.Min(so.Top, box.Top), Math.Max(so.Right, box.Right), Math.Max(so.Bottom, box.Bottom))
                : box;
        }

        return all;
    }

    // A curve is inside the hull of its points. A stroke reaches half of its width from the outline, farther at a square end of a slanted line (the
    // square root of 2 times that) and at a miter corner (up to the miter limit times that).
    private static SKRect BoundsOfPath(PathItem item)
    {
        var points = item.Shape.Points;
        var x = new float[points.Count / 2];
        var y = new float[points.Count / 2];
        for (var i = 0; i < x.Length; i++)
        {
            (x[i], y[i]) = (Points(points[2 * i]), Points(points[(2 * i) + 1]));
        }

        var reach = item.Stroke is { } stroke
            ? Points(stroke.WidthFixed) / 2 * (float)Math.Max(Math.Sqrt(2), stroke.Join == StrokeJoin.Miter ? stroke.MiterLimit : 0)
            : 0;
        return Around(x, y, reach);
    }

    // The box of points, grown by the same length on every side.
    private static SKRect Around(float[] x, float[] y, float reach) =>
        new(x.Min() - reach, y.Min() - reach, x.Max() + reach, y.Max() + reach);

    // The fill, then the stroke over it.
    private static void DrawPath(SKCanvas canvas, PathItem item)
    {
        using var builder = new SKPathBuilder { FillType = item.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        var at = 0;
        float Next() => Points(item.Shape.Points[at++]);
        SKPoint NextPoint() => new(Next(), Next());
        foreach (var verb in item.Shape.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    builder.MoveTo(NextPoint());
                    break;
                case PathVerb.Line:
                    builder.LineTo(NextPoint());
                    break;
                case PathVerb.Cubic:
                    builder.CubicTo(NextPoint(), NextPoint(), NextPoint());
                    break;
                default:
                    builder.Close();
                    break;
            }
        }

        using var path = builder.Detach();
        if (item.Fill.Alpha > 0)
        {
            using var fill = new SKPaint { Color = ToSkia(item.Fill), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawPath(path, fill);
        }

        // A width of 0 is a line of one pixel to Skia, whatever the size of the output: it is not drawn.
        if (item.StrokeColor.Alpha > 0 && item.Stroke is { WidthFixed: > 0 } stroke)
        {
            using var dashes = stroke.DashesFixed.Count > 0 ? Dashes(stroke.DashesFixed, stroke.DashOffsetFixed) : null;
            using var pen = new SKPaint
            {
                Color = ToSkia(item.StrokeColor),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Points(stroke.WidthFixed),
                StrokeCap = stroke.Cap switch { StrokeCap.Round => SKStrokeCap.Round, StrokeCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
                StrokeJoin = stroke.Join switch
                {
                    StrokeJoin.Round => SKStrokeJoin.Round,
                    StrokeJoin.Bevel => SKStrokeJoin.Bevel,
                    _ => SKStrokeJoin.Miter,
                },
                StrokeMiter = (float)stroke.MiterLimit,
                PathEffect = dashes,
            };
            canvas.DrawPath(path, pen);
        }
    }

    private static SKPathEffect Dashes(IReadOnlyList<int> lengths, int offset) =>
        SKPathEffect.CreateDash(lengths.Select(Points).ToArray(), Points(offset));

    // The area of the link, with the address as the string that Skia takes: its bytes and a 0 after them.
    private static void DrawLink(SKCanvas canvas, LinkItem item)
    {
        using var address = SKData.CreateCopy(Encoding.UTF8.GetBytes(item.Address + "\0"));
        canvas.DrawUrlAnnotation(Box(item.XFixed, item.YFixed, item.WidthFixed, item.HeightFixed), address);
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
        // Of the colour of the paint a picture takes the alpha only.
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(item.Alpha) };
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

    // The dashes of a line are cut by Skia, from the first point of the line; the PDF has the same cuts, as paths of the dashes.
    private static void DrawLine(SKCanvas canvas, LineItem item)
    {
        var dashed = item.DashFixed > 0 && item.GapFixed > 0;
        if (dashed && item.X1Fixed == item.X2Fixed && item.Y1Fixed == item.Y2Fixed)
        {
            return; // Skia draws a faint dot for a dashed line of no length, and there is nothing to draw.
        }

        using var dashes = dashed ? Dashes([item.DashFixed, item.GapFixed], 0) : null;
        using var paint = new SKPaint
        {
            Color = ToSkia(item.Color),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Points(item.ThicknessFixed),
            StrokeCap = SKStrokeCap.Butt,
            PathEffect = dashes,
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

    private static SKRect Box(int x, int y, int width, int height) => SKRect.Create(Points(x), Points(y), Points(width), Points(height));

    private static SKColor ToSkia(Color color) => new(color.Red, color.Green, color.Blue, color.Alpha);
}
