using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Svg;

/// <summary>
/// Where a drawing is put: its box in 1/64 of a point on the page (the margin added), how it fits the box, where it stands in what the box has over
/// (0, 1 or 2 halves of it before the drawing, along each direction), whether it is drawn in grey and how opaque it is, and the size of the page.
/// </summary>
internal readonly record struct SvgPlacement(
    long X, long Y, long Width, long Height, ImageFit Fit, int ShareX, int ShareY, bool Grayscale, byte Alpha, int PageWidth, int PageHeight);

/// <summary>
/// Turns a drawing into the items of a page. The whole chain of transforms is one matrix of <see cref="double"/>, and a point is rounded to 1/64 of
/// a point (a half goes away from zero, and a number that an int cannot hold stops at its end) only at the end. What cannot be seen is not made: a
/// shape whose points are not finite, one that lies beyond the part of the page that the drawing may draw in, and a group without parts. The work of
/// drawing what is made is counted (<see cref="SvgCost"/>), and a drawing that is too much work is refused as soon as it is. One object places one
/// drawing once.
/// </summary>
internal sealed class SvgPlacer
{
    // Twice what the reader accepts: in the box the lengths of the dashes are rounded to units, which may make a dash pattern shorter against its
    // line by up to a half, and a box with other proportions than the drawing may make it far shorter.
    private const double MaxDashes = 200_000;

    // The dashes over each other are counted again in units, with the width of an A4 page as the measure: twice what the reader accepts, and
    // twice the overlap that it counts as nothing, for the same reason as above.
    private const double MaxStacked = 3_000;
    private const double StackSide = 595 * 64;

    // What all wide dashed lines cost together: twice what the reader accepts, as above.
    private const double MaxCost = 20_000;

    private readonly SvgMatrix _view;
    private readonly bool _grayscale;

    // The part of the page that the drawing may draw in, and whether something of it reaches beyond it.
    private readonly long _left;
    private readonly long _top;
    private readonly long _right;
    private readonly long _bottom;
    private bool _beyond;
    private bool _uneven;
    private readonly SvgDashCount _dashes = new(MaxDashes, MaxStacked, MaxCost, 2 * SvgDashCount.FreeOverlap);
    private readonly SvgCost _cost;

    private SvgPlacer(SvgMatrix view, bool grayscale, long left, long top, long right, long bottom, in SvgBox page)
    {
        _cost = new SvgCost(new SvgBox(left, top, right, bottom).Intersect(page));
        _view = view;
        _grayscale = grayscale;
        _left = left;
        _top = top;
        _right = right;
        _bottom = bottom;
    }

    /// <summary>
    /// The items of the drawing in the box, in one group when it is faded or reaches beyond what it may draw in (the size of the drawing, and with
    /// <see cref="ImageFit.Cover"/> only the part of it that is in the box); none when nothing can be seen.
    /// </summary>
    /// <returns>
    /// The items, whether a line is drawn through a transform that stretches the plane so unevenly that its widths differ by a unit or more, and the
    /// work of drawing the items (<see cref="SvgCost.Used"/>).
    /// </returns>
    /// <exception cref="HattatImageException">
    /// The lines of the drawing have too many dashes in this box, or the drawing is too much work to draw.
    /// </exception>
    public static (IReadOnlyList<DisplayItem> Items, bool UnevenStroke, double Cost) Place(SvgDrawing drawing, in SvgPlacement at)
    {
        var alpha = (byte)Math.Round(drawing.Root.Alpha * at.Alpha / 255.0, MidpointRounding.AwayFromZero);
        var (x, y, width, height, shown) = Viewport(drawing, at);
        if (alpha == 0 || !(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(width) && double.IsFinite(height)))
        {
            return ([], false, 0);
        }

        var (left, top, right, bottom) = (Unit(x), Unit(y), Unit(x + width), Unit(y + height));
        if (at.Fit == ImageFit.Cover)
        {
            (left, top) = (Math.Max(left, Saturate(at.X)), Math.Max(top, Saturate(at.Y)));
            (right, bottom) = (Math.Min(right, Saturate(at.X + at.Width)), Math.Min(bottom, Saturate(at.Y + at.Height)));
        }

        if (right <= left || bottom <= top)
        {
            return ([], false, 0);
        }

        var view = View(drawing, at.Fit == ImageFit.Stretch, x, y, width, height, shown);
        var placer = new SvgPlacer(view, at.Grayscale, left, top, right, bottom, new SvgBox(0, 0, at.PageWidth, at.PageHeight));
        var (items, box) = placer.Items(drawing.Root.Children);
        if (items.Count == 0)
        {
            return ([], false, placer._cost.Used);
        }

        if (alpha < 255)
        {
            placer._cost.Group(box);
        }

        if (placer._beyond)
        {
            items = [new GroupItem((int)left, (int)top, Saturate(right - left), Saturate(bottom - top), alpha, items)];
        }
        else if (alpha < 255)
        {
            items = [new GroupItem(null, 0, 0, 0, alpha, items)];
        }

        return (items, placer._uneven, placer._cost.Used);
    }

    // Where the size of the drawing is put: the whole box when it is stretched, and otherwise the largest (Contain) or smallest (Cover) size of its
    // proportions that fits or fills the box, placed by the alignment. The side that the box limits is the side of the box, to the unit.
    // As a picture of pixels, a drawing is never less than a unit wide or high: Shown is the size that its proportions give it, which may be less.
    private static (double X, double Y, double Width, double Height, (double Width, double Height) Shown) Viewport(
        SvgDrawing drawing, in SvgPlacement at)
    {
        double width = at.Width;
        double height = at.Height;
        if (at.Fit != ImageFit.Stretch)
        {
            var boxIsNarrower = at.Width * drawing.Height <= at.Height * drawing.Width;
            if (boxIsNarrower == (at.Fit == ImageFit.Contain))
            {
                height = at.Width * drawing.Height / drawing.Width;
            }
            else
            {
                width = at.Height * drawing.Width / drawing.Height;
            }
        }

        var shown = (width, height);
        (width, height) = (Math.Max(width, 1), Math.Max(height, 1));
        return (at.X + ((at.Width - width) * at.ShareX / 2), at.Y + ((at.Height - height) * at.ShareY / 2), width, height, shown);
    }

    // From the units of the view box to those of the page. A box that is stretched takes the view box as it is, whatever preserveAspectRatio says.
    // In a drawing that is made a unit wide or high, the proportions are kept in the size that it shows, and that side is then stretched to the unit,
    // as the pixels of a picture are.
    private static SvgMatrix View(
        SvgDrawing drawing, bool stretched, double x, double y, double width, double height, (double Width, double Height) shown)
    {
        var box = drawing.ViewBox;
        var aspect = drawing.Aspect;
        var (across, down) = (width / box.Width, height / box.Height);
        if (!stretched && !aspect.None)
        {
            var (first, second) = (shown.Width / box.Width, shown.Height / box.Height);
            var scale = aspect.Slice ? Math.Max(first, second) : Math.Min(first, second);

            // The side that is not made a unit is shown as it is, to the bit: a number divided by itself is 1.
            across = scale * (width / shown.Width);
            down = scale == second ? height / box.Height : scale * (height / shown.Height);
            x += (width - (box.Width * across)) * (int)aspect.X / 2;
            y += (height - (box.Height * down)) * (int)aspect.Y / 2;
        }

        return new SvgMatrix(across, 0, 0, down, x - (box.X * across), y - (box.Y * down));
    }

    // The items of the nodes, counted as they are made, and the box of all of them.
    private (IReadOnlyList<DisplayItem> Items, SvgBox Box) Items(IReadOnlyList<SvgNode> nodes)
    {
        var items = new List<DisplayItem>(nodes.Count);
        var box = SvgBox.None;
        foreach (var node in nodes)
        {
            if (node is SvgShape shape)
            {
                if (Item(shape) is { } path)
                {
                    box = box.Union(_cost.Shape(path));
                    items.Add(path);
                }
            }
            else
            {
                var group = (SvgGroup)node;
                var (parts, around) = Items(group.Children);
                if (parts.Count > 0)
                {
                    // A group of a drawing is faded, so it has a layer of its own.
                    _cost.Group(around);
                    box = box.Union(around);
                    items.Add(new GroupItem(null, 0, 0, 0, group.Alpha, parts));
                }
            }
        }

        return (items, box);
    }

    // The path of a shape, or null when it cannot be seen.
    private PathItem? Item(SvgShape shape)
    {
        var matrix = _view * shape.Transform;
        var points = new int[2 * shape.Points.Count];
        var (minX, minY, maxX, maxY) = (long.MaxValue, long.MaxValue, long.MinValue, long.MinValue);
        for (var i = 0; i < shape.Points.Count; i++)
        {
            var point = matrix.Apply(shape.Points[i]);
            if (!point.IsFinite)
            {
                return null;
            }

            var (x, y) = (Unit(point.X), Unit(point.Y));
            (points[2 * i], points[(2 * i) + 1]) = ((int)x, (int)y);
            (minX, minY, maxX, maxY) = (Math.Min(minX, x), Math.Min(minY, y), Math.Max(maxX, x), Math.Max(maxY, y));
        }

        var scale = matrix.ScaleFactor;
        if (shape.Stroke is not null && !(scale > 0 && double.IsFinite(scale)))
        {
            return null;
        }

        var width = shape.Stroke is null ? 0 : Measure(shape.Stroke.Width * scale);

        // What a stroke reaches beyond its outline: half of its width, more at a square end of a slanted line and at a miter corner (up to the miter
        // limit times that). Curves are inside the hull of their points.
        var reach = shape.Stroke is { } pen
            ? width / 2.0 * Math.Max(
                pen.Cap == StrokeCap.Square ? Math.Sqrt(2) : 1, pen.Join == StrokeJoin.Miter ? pen.MiterLimit : 1)
            : 0;
        if (maxX + reach <= _left || minX - reach >= _right || maxY + reach <= _top || minY - reach >= _bottom)
        {
            return null;
        }

        _beyond |= minX - reach < _left || maxX + reach > _right || minY - reach < _top || maxY + reach > _bottom;
        // A dashed line of no length is left as it is: a picture paints nothing for it either.
        var solidSquare = shape.Stroke is { Cap: StrokeCap.Square, Dashes.Count: 0 };
        var path = solidSquare ? WithoutPoints(shape.Verbs, points) : new PathShape(shape.Verbs, points);
        return new PathItem(
            path,
            Tone(shape.Fill),
            shape.EvenOdd,
            Tone(shape.StrokeColor),
            shape.Stroke is { } stroke ? Stroke(shape, stroke, matrix, width, scale) : null);
    }

    // A PDF paints nothing for a subpath of no length that has square ends (it does for round ones), while a picture shows a square: such a subpath,
    // all of whose points are in one unit, is made a line of one unit.
    private static PathShape WithoutPoints(IReadOnlyList<PathVerb> verbs, int[] points)
    {
        List<PathVerb>? newVerbs = null;
        List<int>? newPoints = null;
        var (verb, point) = (0, 0);
        while (verb < verbs.Count)
        {
            // A subpath starts with a move and goes to the next one.
            var (firstVerb, firstPoint) = (verb, point);
            var degenerate = true;
            do
            {
                var count = verbs[verb] switch
                {
                    PathVerb.Close => 0,
                    PathVerb.Cubic => 3,
                    _ => 1,
                };
                for (var i = 0; i < count; i++, point++)
                {
                    degenerate &= points[2 * point] == points[2 * firstPoint] && points[(2 * point) + 1] == points[(2 * firstPoint) + 1];
                }

                verb++;
            }
            while (verb < verbs.Count && verbs[verb] != PathVerb.Move);

            if (degenerate && newVerbs is null)
            {
                newVerbs = [.. verbs.Take(firstVerb)];
                newPoints = [.. points.Take(2 * firstPoint)];
            }

            if (degenerate)
            {
                var (x, y) = (points[2 * firstPoint], points[(2 * firstPoint) + 1]);
                newVerbs!.Add(PathVerb.Move);
                newVerbs.Add(PathVerb.Line);
                newPoints!.AddRange([x, y, x == int.MaxValue ? x - 1 : x + 1, y]);
            }
            else if (newVerbs is not null)
            {
                for (var i = firstVerb; i < verb; i++)
                {
                    newVerbs.Add(verbs[i]);
                }

                for (var i = 2 * firstPoint; i < 2 * point; i++)
                {
                    newPoints!.Add(points[i]);
                }
            }
        }

        return newVerbs is null ? new PathShape(verbs, points) : new PathShape(newVerbs, newPoints!);
    }

    private PathStroke Stroke(SvgShape shape, SvgStroke stroke, SvgMatrix matrix, int width, double scale)
    {
        // A box is rounded to units, so that a drawing that is stretched to its own proportions is stretched a little unevenly: what differs by less
        // than a unit is not said.
        _uneven |= !matrix.IsUniformScale && stroke.Width * matrix.Spread >= 1;
        var dashes = new int[stroke.Dashes.Count];
        for (var i = 0; i < dashes.Length; i++)
        {
            dashes[i] = Measure(stroke.Dashes[i] * scale);
        }

        if (dashes.Length > 0)
        {
            CountDashes(shape, matrix, dashes, width, stroke.Cap);
        }

        return new PathStroke(width, stroke.Cap, stroke.Join, stroke.MiterLimit, dashes, (int)Unit(stroke.DashOffset * scale));
    }

    // Skia draws a line solid after about 1,000,000 dashes, and every dash costs: the count of the reader is made again with the lengths in the box.
    private void CountDashes(SvgShape shape, SvgMatrix matrix, int[] dashes, int width, StrokeCap cap)
    {
        var length = SvgDashCount.Length(shape.Verbs, shape.Points, matrix);
        var pattern = 0L;
        foreach (var dash in dashes)
        {
            pattern += dash;
        }

        switch (_dashes.Add(dashes.Length, length, pattern, width, StackSide, cap))
        {
            case SvgDashLimit.Number:
                throw new HattatImageException("The SVG has too many dashes in this box: the lines are far longer than their dash patterns.");
            case SvgDashLimit.Overlap:
                throw new HattatImageException(
                    "The SVG has too many dashes over each other in this box: the lines are far wider than their dash patterns.");
        }
    }

    private Color Tone(Color color)
    {
        if (!_grayscale)
        {
            return color;
        }

        var tone = GrayTone.Of(color.Red, color.Green, color.Blue);
        return Color.FromRgb(tone, tone, tone, color.Alpha);
    }

    // A width or a length of a dash in units: one unit at least when it is above 0, so that a line of a small drawing is not lost.
    private static int Measure(double units) => units > 0 ? Math.Max((int)Unit(units), 1) : 0;

    // A number of units to the nearest, as far as an int goes.
    private static long Unit(double value) =>
        (long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

    private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
}
