using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Svg;

/// <summary>A rectangle in units of 1/64 of a point; one that has no width or height covers nothing.</summary>
internal readonly record struct SvgBox(double Left, double Top, double Right, double Bottom)
{
    /// <summary>The box that adds nothing to another one.</summary>
    public static SvgBox None => new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

    public double Width => Math.Max(Right - Left, 0);

    public double Height => Math.Max(Bottom - Top, 0);

    public double Area => Width * Height;

    public SvgBox Union(in SvgBox other) =>
        new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public SvgBox Intersect(in SvgBox other) =>
        new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));

    public SvgBox Grow(double by) => new(Left - by, Top - by, Right + by, Bottom + by);
}

/// <summary>
/// The work of drawing what one drawing puts on a page, estimated while its shapes are placed, so that a drawing that would keep a page image busy
/// for minutes is refused. A unit is what a paint that is seen through, over an A4 page, takes in an image of 300 dots to the inch; at most
/// <see cref="Limit"/> of them are accepted. Only what is on the page is counted, and against the larger of the visible part of the drawing and an A4
/// page. The weights are fitted to what the renderer takes, so that the worst drawing that is accepted takes about a minute at 300 dots to the inch.
/// </summary>
/// <remarks>
/// Every number is a finite one that is not below 0: the points of the items are whole numbers, the heights that are divided by are those of an A4
/// page or more, and nothing is divided by a sum that is 0.
/// </remarks>
internal sealed class SvgCost
{
    public const double Limit = 400;

    // What a paint takes for the area it covers: one that hides what is under it, one that is seen through, and the layer of a faded group. A layer
    // costs something however small it is, too.
    private const double Opaque = 0.05;
    private const double Translucent = 1;
    private const double Layer = 2;
    private const double PerLayer = 0.0002;

    // What the edges of a path take: the edges of the fill and twice those of the line, which has two sides. The first term is for each edge, counted
    // per row of the page. The second one is for edges that cross in a row, which grows with the square of their number in the rows that the path is
    // in. The last one is for edges that are piled up in the same rows, which takes with the square of their number however few the rows are.
    private const double PerFillEdge = 0.04;
    private const double PerLineEdge = 0.022;
    private const double FillCrowding = 100_000;
    private const double LineCrowding = 500_000;
    private const double PileCrowding = 8_000_000;

    // What a command of a path takes beyond its edges, in a fill and in a line.
    private const double PerFillCommand = 0.000_07;
    private const double PerLineCommand = 0.000_25;

    // A line that is thinner than a pixel of an image of 96 dots to the inch (48 units) is drawn pixel by pixel along its length, whatever it covers:
    // it takes what a band of this width would.
    private const double Hairline = 48;
    private const double HairlineBand = 128;

    // The pixels around a layer of an image of 300 dots to the inch, in units.
    private const double LayerMargin = 32;

    private static readonly double A4Height = Fixed.FromPoints(PageSize.A4.Height.Points);
    private static readonly double A4Area = Fixed.FromPoints(PageSize.A4.Width.Points) * A4Height;

    private readonly SvgBox _visible;
    private readonly double _area;
    private readonly double _height;
    private readonly SvgRows _rows;

    /// <param name="visible">The part of the page that the drawing may draw in.</param>
    public SvgCost(SvgBox visible)
    {
        _visible = visible;
        _area = Math.Max(A4Area, visible.Area);
        _height = Math.Max(A4Height, visible.Height);
        _rows = new SvgRows(visible.Top, visible.Bottom);
    }

    /// <summary>The units that have been counted.</summary>
    public double Used { get; private set; }

    /// <summary>
    /// Counts the paints of a shape, and gives the box that a layer is made around for it: that of its points with what a line may reach beyond
    /// them, as the renderer takes it.
    /// </summary>
    /// <exception cref="HattatImageException">The drawing is too much work to draw.</exception>
    public SvgBox Shape(PathItem item)
    {
        var points = item.Shape.Points;
        var outline = SvgBox.None;
        for (var i = 0; i < points.Count; i += 2)
        {
            outline = outline.Union(new SvgBox(points[i], points[i + 1], points[i], points[i + 1]));
        }

        var stroke = item.StrokeColor.Alpha > 0 && item.Stroke is { WidthFixed: > 0 } pen ? pen : null;
        var reach = stroke is null
            ? 0
            : stroke.WidthFixed / 2.0 * Math.Max(Math.Sqrt(2), stroke.Join == StrokeJoin.Miter ? stroke.MiterLimit : 0);

        if (item.Fill.Alpha > 0)
        {
            Fill(item.Shape, item.Fill.Alpha, outline.Intersect(_visible));
        }

        var lineBox = outline.Grow(reach);
        if (stroke is not null)
        {
            Line(item.Shape, stroke, item.StrokeColor.Alpha, lineBox.Intersect(_visible));
        }

        return lineBox;
    }

    /// <summary>Counts the layer of a faded group around the given box.</summary>
    /// <exception cref="HattatImageException">The drawing is too much work to draw.</exception>
    public void Group(in SvgBox box)
    {
        var shown = box.Grow(LayerMargin).Intersect(_visible);
        if (shown.Area > 0)
        {
            Add(PerLayer + (Layer * shown.Area / _area));
        }
    }

    // A fill closes every subpath. What it covers is at most the triangles that fan out from the start of each subpath, and at most its box.
    private void Fill(PathShape shape, byte alpha, in SvgBox box)
    {
        if (box.Right < box.Left || box.Bottom < box.Top)
        {
            return;
        }

        var points = shape.Points;
        var (start, at) = ((X: 0.0, Y: 0.0), (X: 0.0, Y: 0.0));
        var fan = 0.0;
        var next = 0;
        foreach (var verb in shape.Verbs)
        {
            if (verb == PathVerb.Move)
            {
                _rows.Add(at.Y, start.Y, 1);
                start = at = (points[next], points[next + 1]);
                next += 2;
                continue;
            }

            var count = verb switch
            {
                PathVerb.Close => 1,
                PathVerb.Cubic => 3,
                _ => 1,
            };
            for (var i = 0; i < count; i++)
            {
                var to = start;
                if (verb != PathVerb.Close)
                {
                    to = (points[next], points[next + 1]);
                    next += 2;
                }

                fan += Math.Abs(((at.X - start.X) * (to.Y - start.Y)) - ((to.X - start.X) * (at.Y - start.Y))) / 2;
                _rows.Add(at.Y, to.Y, 1);
                at = to;
            }
        }

        _rows.Add(at.Y, start.Y, 1);
        var paint = (alpha == 255 ? Opaque : Translucent) * Math.Min(fan, box.Area) / _area;
        Add(paint + Edges(PerFillEdge, FillCrowding) + (PerFillCommand * shape.Verbs.Count));
    }

    // What a line covers is at most its length and its width, with a square of the width for the ends and the corner of each segment (more at a miter
    // corner, up to the limit), and at most its box.
    private void Line(PathShape shape, PathStroke stroke, byte alpha, in SvgBox box)
    {
        if (box.Right < box.Left || box.Bottom < box.Top)
        {
            return;
        }

        double width = stroke.WidthFixed;
        var near = _visible.Grow(width / 2);
        var corner = width * (stroke.Join == StrokeJoin.Miter ? Math.Max(stroke.MiterLimit, 1) : 1);
        var points = shape.Points;
        var (start, at) = ((X: 0.0, Y: 0.0), (X: 0.0, Y: 0.0));
        var length = 0.0;
        var covered = 0.0;
        var next = 0;
        foreach (var verb in shape.Verbs)
        {
            if (verb == PathVerb.Move)
            {
                start = at = (points[next], points[next + 1]);
                next += 2;
                continue;
            }

            var count = verb == PathVerb.Cubic ? 3 : 1;
            for (var i = 0; i < count; i++)
            {
                var to = start;
                if (verb != PathVerb.Close)
                {
                    to = (points[next], points[next + 1]);
                    next += 2;
                }

                if (Shown(at, to, near) is { } shown)
                {
                    length += shown;
                    covered += (shown + corner) * width;
                    // The outline of a segment has two sides, and is as much taller than the segment as the line is wide.
                    _rows.Add(Math.Min(at.Y, to.Y) - (width / 2), Math.Max(at.Y, to.Y) + (width / 2), 2);
                }

                at = to;
            }
        }

        var paint = (alpha == 255 ? Opaque : Translucent) * Math.Min(covered, box.Area) / _area;
        if (width < Hairline)
        {
            paint = Math.Max(paint, length * HairlineBand / _area);
        }

        Add(paint + Edges(PerLineEdge, LineCrowding) + (PerLineCommand * shape.Verbs.Count));
    }

    // The units of the edges that the rows hold, which are then empty again. The sum of their heights over the height of the page is the edges in a
    // row on the average; the squares of what the bands have say how many of them share their rows.
    private double Edges(double each, double crowding)
    {
        var (sum, square) = _rows.Take();
        if (sum <= 0)
        {
            return 0;
        }

        var shared = square / sum;
        return (each * sum / _height) + (square / _height / crowding) + (shared * shared / PileCrowding);
    }

    // The length of the part of a segment that is in the box; null when none of it is.
    private static double? Shown((double X, double Y) from, (double X, double Y) to, in SvgBox box)
    {
        var (across, down) = (to.X - from.X, to.Y - from.Y);
        var (first, last) = (0.0, 1.0);
        if (!Cut(-across, from.X - box.Left, ref first, ref last) || !Cut(across, box.Right - from.X, ref first, ref last)
            || !Cut(-down, from.Y - box.Top, ref first, ref last) || !Cut(down, box.Bottom - from.Y, ref first, ref last))
        {
            return null;
        }

        return (last - first) * double.Hypot(across, down);
    }

    // One side of the box: what of the segment from "first" to "last" is on its inner side (Liang and Barsky).
    private static bool Cut(double towards, double room, ref double first, ref double last)
    {
        if (towards == 0)
        {
            return room >= 0;
        }

        var at = room / towards;
        if (towards < 0)
        {
            first = Math.Max(first, at);
        }
        else
        {
            last = Math.Min(last, at);
        }

        return first <= last;
    }

    private void Add(double units)
    {
        Used += units;

        // A sum that is not a number is one too many as well.
        if (!(Used <= Limit))
        {
            throw new HattatImageException(
                "The SVG is too much work to draw in this box: too many shapes lie over each other, or too many of their edges cross the same rows.");
        }
    }
}
