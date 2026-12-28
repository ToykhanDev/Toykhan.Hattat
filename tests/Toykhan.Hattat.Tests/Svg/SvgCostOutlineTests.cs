using System.Globalization;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// The budget of a drawing says in advance in which rows the renderer will draw the outline of a line. These tests hold that against the outline that
/// Skia itself makes of the same line (<see cref="SKPaint.GetFillPath(SKPath, float)"/>), for a few thousand lines that are the same in every run:
/// an outline that goes beyond the counted rows is work that the budget does not see.
/// </summary>
public class SvgCostOutlineTests
{
    // Page images of 300 dots to the inch: the renderer flattens curves for this scale.
    private const float Scale = 300f / 72;

    // What an outline may go beyond the counted rows, in units (1/64 pt), because it is made with float numbers. Up to 6 units are seen in these
    // lines, and 31 in sixty times as many, at the far tips of miter corners; other processors round a little differently. It is less than a row of
    // pixels of an image of 96 dots to the inch (48 units), and not a share of the width, so it cannot hide what a wide line draws.
    private const double Rounding = 32;

    private sealed record Line(IReadOnlyList<PathVerb> Verbs, IReadOnlyList<int> Points, PathStroke Pen);

    [Fact]
    public void Corners_close_to_the_miter_limit_stay_in_the_counted_rows()
    {
        var next = Numbers(2);
        Check(2000, () => SharpCorner(next));
    }

    [Fact]
    public void Curves_that_are_all_but_straight_stay_in_the_counted_rows()
    {
        var next = Numbers(3);
        Check(2000, () => FlatCurve(next));
    }

    [Fact]
    public void Dashed_curves_stay_in_the_counted_rows()
    {
        var next = Numbers(4);
        Check(3000, () => DashedCurve(next));
    }

    [Fact]
    public void Lines_of_any_shape_stay_in_the_counted_rows()
    {
        var next = Numbers(5);
        Check(4000, () => AnyLine(next));
    }

    // Numbers from 0 to below 1, the same in every run.
    private static Func<double> Numbers(ulong seed)
    {
        var state = seed;
        return () =>
        {
            state = unchecked((state * 6_364_136_223_846_793_005UL) + 1_442_695_040_888_963_407UL);
            return (state >> 11) * (1.0 / (1UL << 53));
        };
    }

    private static int Among(Func<double> next, int count) => (int)(next() * count);

    // A number from 10^low to 10^high, as many below each power of ten as above it.
    private static double Scattered(Func<double> next, double low, double high) => Math.Pow(10, low + (next() * (high - low)));

    private static int Round(double value) => (int)Math.Round(value);

    // Two segments that turn back sharply, under a miter limit a hair above or below the limit at which the renderer cuts the corner off.
    private static Line SharpCorner(Func<double> next)
    {
        while (true)
        {
            var half = Scattered(next, 0, 1.6);
            var length = Scattered(next, 2.3, 3.5);
            var angle = next() * 2 * Math.PI;
            var (x, y) = (Round(next() * 30_000), Round(next() * 30_000));
            var (ux, uy) = (Math.Cos(angle), Math.Sin(angle));
            int[] points =
            [
                Round(x + (length * ux) - (half * uy)), Round(y + (length * uy) + (half * ux)), x, y,
                Round(x + (length * ux) + (half * uy)), Round(y + (length * uy) - (half * ux)),
            ];
            var (ax, ay) = (x - points[0], y - points[1]);
            var (bx, by) = (points[4] - x, points[5] - y);
            var turn = 1 + (((ax * (double)bx) + (ay * (double)by)) / (double.Hypot(ax, ay) * double.Hypot(bx, by)));
            var exact = Math.Sqrt(2 / turn);
            if (!(exact >= 1.5 && exact <= 88))
            {
                continue;
            }

            var off = Scattered(next, -7, -2) * (Among(next, 2) == 0 ? -1 : 1);
            var pen = new PathStroke(Round(Scattered(next, 2, 3.5)), StrokeCap.Butt, StrokeJoin.Miter, Math.Max(1, exact * (1 + off)), [], 0);
            return new Line([PathVerb.Move, PathVerb.Line, PathVerb.Line], points, pen);
        }
    }

    // A curve that goes along a slanted line, but leaves it by a small step: the renderer draws it as lines, whose ends and corners its points do not
    // tell. It is wide, has a square end and a corner of any kind, and may follow a line.
    private static Line FlatCurve(Func<double> next)
    {
        var size = Scattered(next, 2, 4);
        var angle = next() * 2 * Math.PI;
        var (ux, uy) = (Math.Cos(angle), Math.Sin(angle));
        var (x, y) = (Round(next() * 30_000), Round(next() * 30_000));
        var (step, way) = (Scattered(next, 0, 1.5), next() * 2 * Math.PI);
        int[] curve =
        [
            Round(x + (step * Math.Cos(way))), Round(y + (step * Math.Sin(way))), Round(x + (size / 2 * ux)), Round(y + (size / 2 * uy)),
            Round(x + (size * ux)), Round(y + (size * uy)),
        ];
        var lead = Among(next, 3) == 0;
        List<int> points = lead ? [Round(x + (next() - 0.5) * size), Round(y + (next() - 0.5) * size), x, y, .. curve] : [x, y, .. curve];
        List<PathVerb> verbs = lead ? [PathVerb.Move, PathVerb.Line, PathVerb.Cubic] : [PathVerb.Move, PathVerb.Cubic];
        return new Line(verbs, points, Pen(next, Round(Scattered(next, 2, 5.5)), Among(next, 2) == 0 ? [] : Dashes(next, size)));
    }

    // A curve that is cut into dashes, after a line: a dash that ends within it has its end there, and the first piece of it may be all but straight.
    private static Line DashedCurve(Func<double> next)
    {
        var size = Scattered(next, 2, 4);
        int Near() => Round((next() - 0.5) * 2 * size);
        var (x, y) = (Round(next() * 30_000), Round(next() * 30_000));
        List<int> points = [x + Near(), y + Near(), x, y];
        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Cubic];
        switch (Among(next, 3))
        {
            // A small first handle, and then far away: the piece of a dash that ends within the curve is all but straight.
            case 0:
                var far = size * 4;
                points.AddRange([x + Round((next() - 0.5) * 60), y + Round(next() * 60) - 10, x + Near(), y + Round(next() * far)]);
                points.AddRange([x + Round((next() - 0.5) * 8 * size), y + Round(next() * far)]);
                break;

            // Handles to the side, along the axes: the slant within the curve is one that none of its control points tells.
            case 1:
                var (across, down) = (Near(), Near());
                verbs.RemoveAt(1);
                points.RemoveRange(0, 2);
                points.AddRange([x, y + down, x + across, y + down, x + across, y]);
                break;

            default:
                points.AddRange([x + Near(), y + Near(), x + Near(), y + Near(), x + Near(), y + Near()]);
                break;
        }

        var width = Among(next, 2) == 0 ? Round(Scattered(next, 1, 4)) : Round(size * Scattered(next, 0, 2.5));
        return new Line(verbs, points, Pen(next, width, Dashes(next, size)));
    }

    // Lines and curves in any order, open or closed.
    private static Line AnyLine(Func<double> next)
    {
        var size = Scattered(next, 1, 4);
        int Anywhere() => Round((next() - 0.5) * 2 * size);
        List<PathVerb> verbs = [PathVerb.Move];
        List<int> points = [Anywhere(), Anywhere()];
        for (var segments = 1 + Among(next, 4); segments > 0; segments--)
        {
            if (Among(next, 2) == 0)
            {
                verbs.Add(PathVerb.Line);

                // Often a sharp return.
                if (points.Count >= 4 && Among(next, 2) == 0)
                {
                    var (x, y) = (points[^4], points[^3]);
                    points.AddRange([x + Among(next, 7) - 3, y + Among(next, 7) - 3]);
                }
                else
                {
                    points.AddRange([Anywhere(), Anywhere()]);
                }

                continue;
            }

            verbs.Add(PathVerb.Cubic);
            var (ax, ay) = (points[^2], points[^1]);
            var (ex, ey) = (Anywhere(), Anywhere());
            var near = Among(next, 4) == 0 ? 0 : Scattered(next, -4, -1) * size;
            var wild = Among(next, 4) == 0;
            for (var handle = 0; handle < 2; handle++)
            {
                var along = Among(next, 3) switch { 0 => Among(next, 2), 1 => (next() * 3) - 1, _ => next() };
                points.Add(wild ? Anywhere() : Round(ax + ((ex - ax) * along) + ((next() - 0.5) * 2 * near)));
                points.Add(wild ? Anywhere() : Round(ay + ((ey - ay) * along) + ((next() - 0.5) * 2 * near)));
            }

            points.AddRange([ex, ey]);
        }

        if (Among(next, 4) == 0)
        {
            verbs.Add(PathVerb.Close);
        }

        return new Line(verbs, points, Pen(next, Round(Scattered(next, 1, 4)), Among(next, 3) == 0 ? Dashes(next, size) : []));
    }

    private static int[] Dashes(Func<double> next, double size) =>
        [1 + Round(size * (0.05 + (next() * 2))), 1 + (Among(next, 2) == 0 ? Round(size * next()) : 100_000)];

    private static PathStroke Pen(Func<double> next, int width, int[] dashes)
    {
        var cap = Among(next, 3) switch { 0 => StrokeCap.Butt, 1 => StrokeCap.Round, _ => StrokeCap.Square };
        var join = Among(next, 4) switch { 0 => StrokeJoin.Bevel, 1 => StrokeJoin.Round, _ => StrokeJoin.Miter };
        var limit = Among(next, 4) switch { 0 => 10_000.0, 1 => 1 + (next() * 90), 2 => 1 + next(), _ => 4 };
        return new PathStroke(Math.Max(width, 1), cap, join, limit, dashes, 0);
    }

    private static void Check(int count, Func<Line> make)
    {
        var (drawn, beyond, worst, at) = (0, 0, 0.0, "");
        for (var i = 0; i < count; i++)
        {
            var line = make();
            if (Drawn(line) is not { } real)
            {
                continue;
            }

            drawn++;
            var cost = new SvgCost(new SvgBox(-1e9, -1e9, 1e9, 1e9));
            cost.Shape(new PathItem(new PathShape(line.Verbs, line.Points), Color.Transparent, false, Color.Black, line.Pen));
            var (top, bottom) = cost.Reached;
            var over = Math.Max(top - real.Top, real.Bottom - bottom);
            if (over > Rounding)
            {
                beyond++;
                if (over > worst)
                {
                    worst = over;
                    at = string.Create(
                        CultureInfo.InvariantCulture,
                        $"width {line.Pen.WidthFixed} {line.Pen.Cap} {line.Pen.Join} limit {line.Pen.MiterLimit:R} "
                        + $"dashes {string.Join(' ', line.Pen.DashesFixed)} verbs {string.Join(' ', line.Verbs)} "
                        + $"points {string.Join(' ', line.Points)}: "
                        + $"drawn {real.Top:0}..{real.Bottom:0}, counted {top:0}..{bottom:0}");
                }
            }
        }

        Assert.InRange(drawn, count / 2, count);
        Assert.True(beyond == 0, string.Create(
            CultureInfo.InvariantCulture, $"{beyond} of {drawn} lines go beyond the counted rows, at worst by {worst:0.0} units: {at}"));
    }

    // The highest and the lowest point of the outline that the renderer draws, in units; null when it draws nothing.
    private static (double Top, double Bottom)? Drawn(Line line)
    {
        var next = 0;
        float Number() => Fixed.ToPoints(line.Points[next++]);
        SKPoint Point() => new(Number(), Number());
        using var builder = new SKPathBuilder();
        foreach (var verb in line.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    builder.MoveTo(Point());
                    break;
                case PathVerb.Line:
                    builder.LineTo(Point());
                    break;
                case PathVerb.Cubic:
                    builder.CubicTo(Point(), Point(), Point());
                    break;
                default:
                    builder.Close();
                    break;
            }
        }

        using var path = builder.Detach();
        var pen = line.Pen;
        using var dashes = pen.DashesFixed.Count > 0
            ? SKPathEffect.CreateDash(pen.DashesFixed.Select(Fixed.ToPoints).ToArray(), Fixed.ToPoints(pen.DashOffsetFixed))
            : null;
        using var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Fixed.ToPoints(pen.WidthFixed),
            StrokeCap = pen.Cap switch { StrokeCap.Round => SKStrokeCap.Round, StrokeCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
            StrokeJoin = pen.Join switch { StrokeJoin.Round => SKStrokeJoin.Round, StrokeJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter },
            StrokeMiter = (float)pen.MiterLimit,
            PathEffect = dashes,
        };
        using var outline = paint.GetFillPath(path, Scale);
        if (outline is null || outline.IsEmpty)
        {
            return null;
        }

        var box = outline.TightBounds;
        return (box.Top * 64.0, box.Bottom * 64.0);
    }
}
