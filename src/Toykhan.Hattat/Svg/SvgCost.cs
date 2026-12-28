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
/// <see cref="Limit"/> of them are accepted. Only what may be on the page is counted (of a curve, its whole control polygon when the box of its
/// points comes onto the page), together with what a line does beyond the left side, which the renderer keeps as edges along that side; and against
/// the larger of the visible part of the drawing and an A4 page. The weights are fitted to what the renderer takes, so that on an A4 page the worst
/// drawing that is accepted takes about a minute at 300 dots to the inch; on a larger page it takes longer, about in proportion to the area.
/// </summary>
/// <remarks>
/// What is added up is finite and not below 0: the points of the items are whole numbers, the tip of a corner that has no end is cut to the visible
/// part with the rows, the heights that are divided by are those of an A4 page or more, and nothing is divided by a sum that is 0.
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

    // A curve whose points are all this near to one line, as a share of the distance between the two that are farthest apart, is taken as one that
    // may be drawn as lines: the renderer does so within about a third of it.
    private const double Straight = 0.01;

    // The outline of a curve is made of curves of the renderer's own, which may go a little beyond half of the width from the points of the curve (up
    // to 1.06 times half of the width has been measured, at a curve that starts with a very short handle).
    private const double CurveSide = 1.1;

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

    /// <summary>The highest and the lowest row that the edges of the paths have been counted in (<see cref="SvgRows.Reached"/>).</summary>
    public (double Top, double Bottom) Reached => _rows.Reached;

    /// <summary>The heights of the edges that have been counted for the paths, added up, in units.</summary>
    public double Heights { get; private set; }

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

        // A line that cannot be seen has no pen.
        var stroke = item.Stroke is { WidthFixed: > 0 } pen ? pen : null;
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
            Line(item.Shape, stroke, item.StrokeColor.Alpha, reach, lineBox.Intersect(_visible));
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

    // A fill closes every subpath. A curve does not leave the hull of its four points, so what a fill covers is at most, for each segment, the
    // triangle from the start of its subpath to the two ends of the segment and, for a curve, that hull; and at most its box. The sides of the
    // control polygon do not bound it: with a handle at an end of the curve they may enclose nothing.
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

            // The edge that closes a subpath is added where the subpath ends, whether it says so or not.
            if (verb == PathVerb.Close)
            {
                continue;
            }

            var count = verb == PathVerb.Cubic ? 3 : 1;
            (double X, double Y) end = (points[next + (2 * count) - 2], points[next + (2 * count) - 1]);
            fan += Triangle(start, at, end);
            if (verb == PathVerb.Cubic)
            {
                // Each point of the hull of four points is in two of the four triangles that three of them make.
                (double X, double Y) one = (points[next], points[next + 1]);
                (double X, double Y) two = (points[next + 2], points[next + 3]);
                fan += (Triangle(at, one, two) + Triangle(at, one, end) + Triangle(at, two, end) + Triangle(one, two, end)) / 2;
            }

            for (var i = 0; i < count; i++)
            {
                (double X, double Y) to = (points[next], points[next + 1]);
                next += 2;
                _rows.Add(at.Y, to.Y, 1);
                at = to;
            }
        }

        _rows.Add(at.Y, start.Y, 1);
        var paint = (alpha == 255 ? Opaque : Translucent) * Math.Min(fan, box.Area) / _area;
        Add(paint + Edges(PerFillEdge, FillCrowding) + (PerFillCommand * shape.Verbs.Count));
    }

    private static double Triangle((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
        Math.Abs(((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y))) / 2;

    // What a line covers is at most its length and its width, with a square of the width for the ends and the corner of each segment (more at a miter
    // corner, up to the limit), and at most its box. A segment counts when it comes as near to the visible part as the line reaches beyond it. A
    // curve goes anywhere within the box of its points, far from the sides of its control polygon, so all three sides count in full when that box
    // comes that near. In the rows, the two sides of the line are as much taller than a segment as the line is wide, and go on to the tips of its
    // miter corners and to the corners of its square ends.
    //
    // The renderer drops what is above, below or to the right of the visible part, but keeps what is beyond its left side, as edges along that side.
    // So each stretch of a subpath that does not come near and is beyond that side counts in the rows too, as two sides over all the heights that it
    // reaches there: edges that follow each other are one, but a dash may start anywhere within the stretch, and then what is kept of it goes from
    // there to where the stretch ends. A subpath that stays there as a whole leaves no edge: the two sides of its outline take each other away.
    private void Line(PathShape shape, PathStroke stroke, byte alpha, double reach, in SvgBox box)
    {
        if (box.Right < box.Left || box.Bottom < box.Top)
        {
            return;
        }

        double width = stroke.WidthFixed;
        var half = width / 2;
        var near = _visible.Grow(reach);
        var miter = stroke.Join == StrokeJoin.Miter;
        var square = stroke.Cap == StrokeCap.Square;
        var dashed = stroke.DashesFixed.Count > 0;
        var corner = width * (miter ? Math.Max(stroke.MiterLimit, 1) : 1);
        var points = shape.Points;
        var (start, at) = ((X: 0.0, Y: 0.0), (X: 0.0, Y: 0.0));
        // The directions of the first and the last segment of the subpath that have a length.
        (double X, double Y)? first = null;
        (double X, double Y)? last = null;
        // The heights that the stretch beyond the left side that is being followed reaches, and whether the whole subpath has stayed there.
        (double Top, double Bottom)? aside = null;
        var wholly = true;
        var length = 0.0;
        var covered = 0.0;
        var next = 0;
        foreach (var verb in shape.Verbs)
        {
            if (verb == PathVerb.Move)
            {
                Ends(start, first, at, last);
                Leave();
                (first, last) = (null, null);
                start = at = (points[next], points[next + 1]);
                next += 2;
                continue;
            }

            var count = verb == PathVerb.Cubic ? 3 : 1;
            // How far above and below its points a side of the outline goes. A dash may end anywhere within a curve, and a square end there reaches
            // as far as the square root of 2 times half of the width.
            var sideReach = half * (verb != PathVerb.Cubic ? 1 : square && dashed ? Math.Sqrt(2) : CurveSide);
            // The renderer draws a curve that is all but a straight line as lines, and so does a piece of a curve that a dash cuts off: their
            // directions are not told by the points of the curve. A dash may also end a hair past the point where two verbs meet, and the direction
            // of so short a piece is rounded. The corners and ends at the two ends of the verb may then reach as far as any of the line may.
            if ((miter || square) && (dashed || (verb == PathVerb.Cubic && AllButStraight(at, points, next))))
            {
                (double X, double Y) end = verb == PathVerb.Close ? start : (points[next + (2 * count) - 2], points[next + (2 * count) - 1]);
                Tip(at, -reach);
                Tip(at, reach);
                Tip(end, -reach);
                Tip(end, reach);
            }

            var crosses = verb == PathVerb.Cubic && MayCross(at, points, next, near);
            // The line turns a corner where a verb starts, not within a curve.
            var joined = false;
            for (var i = 0; i < count; i++)
            {
                var to = start;
                if (verb != PathVerb.Close)
                {
                    to = (points[next], points[next + 1]);
                    next += 2;
                }

                if ((miter || square) && to != at)
                {
                    var (across, down) = (to.X - at.X, to.Y - at.Y);
                    var size = double.Hypot(across, down);
                    var direction = (X: across / size, Y: down / size);
                    if (!joined)
                    {
                        Corner(at, last, direction);
                        joined = true;
                    }

                    // Each dash has its own ends.
                    if (square && dashed)
                    {
                        End(at, (-direction.X, -direction.Y));
                        End(to, direction);
                    }

                    first ??= direction;
                    last = direction;
                }

                if ((crosses ? double.Hypot(to.X - at.X, to.Y - at.Y) : Shown(at, to, near)) is { } shown)
                {
                    length += shown;
                    covered += (shown + corner) * width;
                    // The outline of a segment has two sides, and is as much taller than the segment as the line is wide (more for a curve).
                    _rows.Add(Math.Min(at.Y, to.Y) - sideReach, Math.Max(at.Y, to.Y) + sideReach, 2);

                    // A segment that counts, as every side of a curve that may cross does, counts as a whole, also what it has beyond the left side.
                    Back();
                }
                else
                {
                    Beside(at, to);
                }

                at = to;
            }

            if (verb == PathVerb.Close)
            {
                // A closed subpath has a corner at its start and no ends.
                if (first is { } direction)
                {
                    Corner(start, last, direction);
                }

                // The renderer starts a side of the outline at this corner. Beyond the left side the edges up to the start and those from it are
                // kept apart, so the tip of the corner does not take itself away there.
                if (!wholly && start.X < near.Left)
                {
                    _rows.Add(start.Y - reach, start.Y + reach, 2);
                }

                Leave();
                (first, last) = (null, null);
            }
        }

        Ends(start, first, at, last);
        Leave();
        var paint = (alpha == 255 ? Opaque : Translucent) * Math.Min(covered, box.Area) / _area;
        if (width < Hairline)
        {
            paint = Math.Max(paint, length * HairlineBand / _area);
        }

        Add(paint + Edges(PerLineEdge, LineCrowding) + (PerLineCommand * shape.Verbs.Count));

        // The tip of a miter corner is half of the width over the cosine of half the turn away from the corner; beyond the miter limit the corner
        // is cut off. The two outer sides of the line go up to the tip.
        void Corner((double X, double Y) point, (double X, double Y)? from, (double X, double Y) to)
        {
            if (!miter || from is not { } came)
            {
                return;
            }

            // 1 + the cosine of the turn is twice the square of the cosine of half of it.
            var turn = 1 + (came.X * to.X) + (came.Y * to.Y);
            // The renderer makes this comparison with float numbers: a corner a hair beyond the limit may still have its tip. With the margin every
            // corner that it may draw is counted.
            if (turn * stroke.MiterLimit * stroke.MiterLimit >= 1.98)
            {
                var side = Math.Sign((came.X * to.Y) - (came.Y * to.X));
                Tip(point, -half * side * (came.X + to.X) / turn);
            }
        }

        // What of a segment that does not come near is beyond the left side goes on with the stretch there; the rest of it leaves no edge.
        void Beside((double X, double Y) from, (double X, double Y) to)
        {
            var (before, after) = (from.X < near.Left, to.X < near.Left);
            if (!before)
            {
                Back();
                if (!after)
                {
                    return;
                }
            }

            // The height where the segment passes from one side to the other; unused when it does not.
            var passes = before == after ? 0 : from.Y + ((near.Left - from.X) / (to.X - from.X) * (to.Y - from.Y));
            var (one, other) = (before ? from.Y : passes, after ? to.Y : passes);
            var (top, bottom) = aside ?? (one, one);
            aside = (Math.Min(top, Math.Min(one, other)), Math.Max(bottom, Math.Max(one, other)));
            if (!after)
            {
                Back();
            }
        }

        // The line is not beyond the left side: the stretch there, if there is one, is over.
        void Back()
        {
            wholly = false;
            if (aside is { } stretch)
            {
                _rows.Add(stretch.Top - half, stretch.Bottom + half, 2);
                aside = null;
            }
        }

        // The subpath is over, and with it its last stretch.
        void Leave()
        {
            if (!wholly)
            {
                Back();
            }

            (aside, wholly) = (null, true);
        }

        // The corners of a square end, which reach farther than half of the width when the line is slanted.
        void End((double X, double Y) point, (double X, double Y) outwards) =>
            Tip(point, Math.CopySign(half * (Math.Abs(outwards.X) + Math.Abs(outwards.Y)), outwards.Y));

        // The open ends of a subpath; those of the dashes have been counted with their segments.
        void Ends((double X, double Y) from, (double X, double Y)? leaving, (double X, double Y) to, (double X, double Y)? arriving)
        {
            if (square && !dashed && leaving is { } begin && arriving is { } end)
            {
                End(from, (-begin.X, -begin.Y));
                End(to, end);
            }
        }

        // What two sides of the outline reach above or below a point beyond the half width that the rows of the segments have already.
        void Tip((double X, double Y) point, double by)
        {
            if (Math.Abs(by) > half && point.X >= near.Left && point.X <= near.Right && point.Y >= near.Top && point.Y <= near.Bottom)
            {
                _rows.Add(point.Y + Math.CopySign(half, by), point.Y + by, 2);
            }
        }
    }

    // Whether the box of the points of the curve that starts at "from" comes into the given one: the curve does not leave the box of its points.
    private static bool MayCross((double X, double Y) from, IReadOnlyList<int> points, int next, in SvgBox box)
    {
        var (left, top, right, bottom) = (from.X, from.Y, from.X, from.Y);
        for (var i = next; i < next + 6; i += 2)
        {
            (left, right) = (Math.Min(left, points[i]), Math.Max(right, points[i]));
            (top, bottom) = (Math.Min(top, points[i + 1]), Math.Max(bottom, points[i + 1]));
        }

        return left <= box.Right && right >= box.Left && top <= box.Bottom && bottom >= box.Top;
    }

    // Whether the points of the curve that starts at "from" are all near to the line through the two of them that are farthest apart.
    private static bool AllButStraight((double X, double Y) from, IReadOnlyList<int> points, int next)
    {
        ReadOnlySpan<(double X, double Y)> curve =
        [
            from, (points[next], points[next + 1]), (points[next + 2], points[next + 3]), (points[next + 4], points[next + 5]),
        ];
        var (one, other, span) = (curve[0], curve[0], 0.0);
        for (var i = 0; i < curve.Length; i++)
        {
            for (var j = i + 1; j < curve.Length; j++)
            {
                var size = double.Hypot(curve[j].X - curve[i].X, curve[j].Y - curve[i].Y);
                if (size > span)
                {
                    (one, other, span) = (curve[i], curve[j], size);
                }
            }
        }

        foreach (var point in curve)
        {
            // The area of the parallelogram is the distance from the line times the span.
            var area = ((point.X - one.X) * (other.Y - one.Y)) - ((point.Y - one.Y) * (other.X - one.X));
            if (Math.Abs(area) > Straight * span * span)
            {
                return false;
            }
        }

        return true;
    }

    // The units of the edges that the rows hold, which are then empty again. The sum of their heights over the height of the page is the edges in a
    // row on the average; the squares of what the bands have say how many of them share their rows.
    private double Edges(double each, double crowding)
    {
        var (sum, square) = _rows.Take();
        Heights += sum;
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

        // No drawing makes the sum anything but a number (see the remarks); written so that one that did would be refused, not let through.
        if (!(Used <= Limit))
        {
            throw new HattatImageException(
                "The SVG is too much work to draw in this box: too many shapes lie over each other, or too many of their edges cross the same rows.");
        }
    }
}
