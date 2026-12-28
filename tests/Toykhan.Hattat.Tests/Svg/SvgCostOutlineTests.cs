using System.Globalization;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// The budget of a drawing says in advance in which rows the renderer will draw the outline of a line. These tests hold that against the outline that
/// Skia itself makes of the same line (<see cref="SKPaint.GetFillPath(SKPath, float)"/>), for a few thousand lines that are the same in every run:
/// an outline that goes beyond the counted rows is work that the budget does not see. The lines of one set of tests have no page around them; those
/// of the other are on an A4 page, of which the budget counts only what is near it, and there the share of the page that is covered is held
/// against what is counted too. For lines that go beyond the left side of the page, the heights of all edges are added up and held against what is
/// counted, since the renderer keeps what is there as edges along that side.
/// </summary>
public class SvgCostOutlineTests
{
    // Page images of 300 dots to the inch: the renderer flattens curves for this scale.
    private const float Scale = 300f / 72;

    // What an outline may go beyond the counted rows, in units (1/64 pt), because it is made with float numbers. Up to 6 units are seen in these
    // lines, and 31 in sixty times as many, at the far tips of miter corners; other processors round a little differently. It is less than a row of
    // pixels of an image of 96 dots to the inch (48 units), and not a share of the width, so it cannot hide what a wide line draws.
    private const double Rounding = 32;

    // What the share of an A4 page that is drawn may be above the counted one: the drawn one is measured in pixels of a tenth of an inch.
    private const double Pixels = 0.03;

    private static readonly int PageWidth = Fixed.FromPoints(PageSize.A4.Width.Points);
    private static readonly int PageHeight = Fixed.FromPoints(PageSize.A4.Height.Points);
    private static readonly Color Seen = Color.FromRgb(0, 0, 0, 128);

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

    // A wide curve that runs beside the page paints into it, though no point of it is on the page. Its rows and its area are counted: the box of its
    // points is held against the part of the page with what a line reaches beyond it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wide_curve_beside_the_page_is_counted_in_the_rows_that_it_paints(bool right)
    {
        var (near, far) = right ? (PageWidth + 1, PageWidth + 11_400) : (-1, -11_400);
        var line = new Line(
            [PathVerb.Move, PathVerb.Cubic], [near, -11_400, far, -11_400, far, 65_300, near, 65_300],
            new PathStroke(16_000, StrokeCap.Butt, StrokeJoin.Bevel, 4, [], 0));
        using var outline = Outline(line);
        var painted = Shown(outline!, level: false)!.Value;

        var cost = OnAPage(new PathItem(new PathShape(line.Verbs, line.Points), Color.Transparent, false, Seen, line.Pen));

        var (top, bottom) = cost.Reached;
        Assert.InRange(painted.Bottom - painted.Top, PageHeight / 3.0, PageHeight);
        Assert.InRange(top, 0, painted.Top + Rounding);
        Assert.InRange(bottom, painted.Bottom - Rounding, PageHeight);

        // The band of the line beside the page is a good part of it; the edges and the command alone take less than a tenth of a unit.
        Assert.InRange(cost.Used, 0.3, 0.4);
    }

    [Fact]
    public void Curves_around_a_page_are_counted_on_it()
    {
        var next = Numbers(6);
        CheckOnAPage(3000, () => CurveAroundThePage(next, dashed: false));
    }

    [Fact]
    public void Dashed_curves_around_a_page_are_counted_on_it()
    {
        var next = Numbers(7);
        CheckOnAPage(3000, () => CurveAroundThePage(next, dashed: true));
    }

    [Fact]
    public void Dashed_straight_lines_around_a_page_are_counted_on_it()
    {
        var next = Numbers(8);
        CheckOnAPage(3000, () => DashedLines(next));
    }

    [Fact]
    public void Fills_around_a_page_are_counted_on_it()
    {
        var next = Numbers(9);
        using var page = new Raster();
        var found = new Findings();
        var drawn = 0;
        for (var i = 0; i < 3000; i++)
        {
            var (shape, evenOdd) = Filled(next);
            using var path = PathOf(shape.Verbs, shape.Points);
            path.FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
            var seen = OnAPage(new PathItem(shape, Seen, evenOdd, Color.Transparent, null));
            var hiding = OnAPage(new PathItem(shape, Color.Black, evenOdd, Color.Transparent, null));
            string Said() => string.Create(
                CultureInfo.InvariantCulture, $"even-odd {evenOdd} verbs {string.Join(' ', shape.Verbs)} points {string.Join(' ', shape.Points)}");

            if (Shown(path, level: false) is { } real)
            {
                drawn++;
                found.Rows(real, seen.Reached, Said);
            }

            found.Area(page.Share(path), seen.Used - hiding.Used, Said);
        }

        found.AssertNone(drawn, 3000);
    }

    // What is beyond the left side of the page is kept by the renderer as edges along that side. It need not be in any row that the line is not
    // already in: it is more edges in those rows. So here the heights of all edges are added up, and what is counted must not be less than what the
    // renderer keeps. A dashed line has one gap, which ends somewhere along it: the dash after it may start far beyond the left side.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lines_that_leave_a_page_to_the_left_count_the_edges_that_the_renderer_keeps(bool dashed)
    {
        var next = Numbers(dashed ? 11UL : 10);
        var (drawn, beyond, worst, at) = (0, 0, 0.0, "");
        for (var i = 0; i < 3000; i++)
        {
            var line = LineBesideThePage(next, dashed);
            using var outline = Outline(line);
            if (outline is null || Kept(outline) is not (> 0 and var real))
            {
                continue;
            }

            drawn++;
            var counted = OnAPage(new PathItem(new PathShape(line.Verbs, line.Points), Color.Transparent, false, Seen, line.Pen)).Heights;
            if (real - counted > Rounding)
            {
                beyond++;
                if (real - counted > worst)
                {
                    worst = real - counted;
                    at = string.Create(
                        CultureInfo.InvariantCulture,
                        $"width {line.Pen.WidthFixed} {line.Pen.Cap} {line.Pen.Join} limit {line.Pen.MiterLimit:R} "
                        + $"dashes {string.Join(' ', line.Pen.DashesFixed)} verbs {string.Join(' ', line.Verbs)} "
                        + $"points {string.Join(' ', line.Points)}: drawn {real:0}, counted {counted:0}");
                }
            }
        }

        Assert.InRange(drawn, 1000, 3000);
        Assert.True(beyond == 0, string.Create(
            CultureInfo.InvariantCulture, $"{beyond} of {drawn} lines have more edges than are counted, at worst by {worst:0} units: {at}"));
    }

    // The renderer starts one side of the outline of a closed line at the corner where the line starts, at the tip of it for a miter corner. Beyond
    // the left side of the page the edges up to that start and those from it are kept apart, so the tip does not take itself away as the tips of the
    // other corners there do. A sharp corner of a wide line reaches over much of the page.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sharp_corner_beyond_the_left_side_that_starts_a_closed_line_counts_its_tip(bool curved)
    {
        const int Far = 60_000;
        (int X, int Y)[] corners = [(-Far - 25, 41_001), (20, 41_001), (20, 41_000), (-Far + 25, 41_000)];
        List<int> points = [-Far, 40_000];
        foreach (var (x, y) in corners)
        {
            points.AddRange([x, y]);
        }

        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close];
        if (curved)
        {
            // The same first side as a curve: its control points are on it.
            verbs[1] = PathVerb.Cubic;
            points.InsertRange(2, [-Far - 8, 40_333, -Far - 17, 40_667]);
        }

        var line = new Line(verbs, points, new PathStroke(1346, StrokeCap.Butt, StrokeJoin.Miter, 80, [], 0));
        using var outline = Outline(line);
        var real = Kept(outline!);
        var counted = OnAPage(new PathItem(new PathShape(line.Verbs, line.Points), Color.Transparent, false, Seen, line.Pen)).Heights;

        // The tip is half of the width over the sine of half of the angle of the corner above it: about 27 000 units.
        Assert.InRange(real, 50_000, 80_000);
        Assert.True(counted >= real - Rounding, string.Create(CultureInfo.InvariantCulture, $"drawn {real:0}, counted {counted:0}"));
    }

    // The corner at which a closed line starts is counted below it as well as above it: here the square end and the sharp corner there point down.
    [Fact]
    public void A_closed_line_that_starts_beyond_the_left_side_counts_what_reaches_below_its_start()
    {
        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close];
        List<int> points = [-72_959, 1_307, -73_038, 1_027, 1_106, 4_005, 536, -2_413, 1_781, -6_810, -73_074, 1_027];

        CountsWhatIsKept(new Line(verbs, points, new PathStroke(1_605, StrokeCap.Square, StrokeJoin.Miter, 45.68, [], 0)));
    }

    // A stretch beyond the left side reaches half of the width above and below the heights of its points.
    [Fact]
    public void A_stretch_beyond_the_left_side_counts_half_of_the_width_at_its_ends()
    {
        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Line];
        List<int> points = [-15_680, 52_440, 35_215, 93_356, 21_253, 53_841];

        CountsWhatIsKept(new Line(verbs, points, new PathStroke(5_021, StrokeCap.Square, StrokeJoin.Bevel, 4, [], 0)));
    }

    // The same below the lowest point of a stretch: without that half of the width the line here is counted lower than it is drawn.
    [Fact]
    public void A_stretch_beyond_the_left_side_counts_half_of_the_width_below_its_lowest_point()
    {
        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line];
        List<int> points = [-10_024, 35_923, -43_972, 32_822, -8_490, -48_166, 25_764, 43_226];

        CountsWhatIsKept(new Line(verbs, points, new PathStroke(6_130, StrokeCap.Square, StrokeJoin.Bevel, 4, [], 0)));
    }

    private static void CountsWhatIsKept(Line line)
    {
        using var outline = Outline(line);
        var real = Kept(outline!);

        var counted = OnAPage(new PathItem(new PathShape(line.Verbs, line.Points), Color.Transparent, false, Seen, line.Pen)).Heights;

        Assert.True(real > 0);
        Assert.True(counted >= real - Rounding, string.Create(CultureInfo.InvariantCulture, $"drawn {real:0}, counted {counted:0}"));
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

    // A curve, perhaps after a line, whose points may be far around the page: the sides of its control polygon may all pass outside the page while
    // the curve crosses it.
    private static Line CurveAroundThePage(Func<double> next, bool dashed)
    {
        var size = Scattered(next, 3, 5.3);
        int X() => Round((PageWidth / 2.0) + ((next() - 0.5) * 2 * size));
        int Y() => Round((PageHeight / 2.0) + ((next() - 0.5) * 2 * size));
        List<PathVerb> verbs = [PathVerb.Move];
        List<int> points = [X(), Y()];
        if (Among(next, 3) == 0)
        {
            verbs.Add(PathVerb.Line);
            points.AddRange([X(), Y()]);
        }

        verbs.Add(PathVerb.Cubic);
        points.AddRange([X(), Y(), X(), Y(), X(), Y()]);
        if (Among(next, 4) == 0)
        {
            verbs.Add(PathVerb.Close);
        }

        return new Line(verbs, points, Pen(next, Round(Scattered(next, 1, 5)), dashed ? Dashes(next, size) : []));
    }

    // Two dashed straight lines with a corner on the page or around it. Half of them come to the corner almost along an axis, and the first dash
    // ends a hair past it: the direction of what is past the corner is then rounded.
    private static Line DashedLines(Func<double> next)
    {
        var (x, y) = (Round(((next() * 1.4) - 0.2) * PageWidth), Round(((next() * 1.4) - 0.2) * PageHeight));
        List<PathVerb> verbs = [PathVerb.Move, PathVerb.Line, PathVerb.Line];
        var size = Scattered(next, 3, 4);
        var (ex, ey) = (x + Round((next() - 0.5) * 2 * size), y + Round((next() - 0.5) * 2 * size));
        if (Among(next, 2) == 0)
        {
            var (a, b) = (Round((next() - 0.5) * 0.1 * size), Round(size));
            while (Math.Ceiling(double.Hypot(a, b)) - double.Hypot(a, b) is not (> 0 and < 0.008))
            {
                (a, b) = (Round((next() - 0.5) * 0.1 * size), Round(size * (0.9 + (next() * 0.2))));
            }

            // The first line goes up or down, or left or right.
            var way = Among(next, 4);
            var (dx, dy) = way switch { 0 => (a, b), 1 => (a, -b), 2 => (b, a), _ => (-b, a) };
            var pen = Pen(next, Round(Scattered(next, 2, 4)), [(int)Math.Ceiling(double.Hypot(a, b)), 100_000]);
            return new Line(verbs, [x + dx, y + dy, x, y, ex, ey], pen);
        }

        return new Line(
            verbs, [x + Round((next() - 0.5) * 2 * size), y + Round((next() - 0.5) * 2 * size), x, y, ex, ey],
            Pen(next, Round(Scattered(next, 1, 4)), Dashes(next, size)));
    }

    // Lines and curves whose points are mostly far beyond the left side of the page and now and then on it or just beside it, in one or two parts.
    private static Line LineBesideThePage(Func<double> next, bool dashed)
    {
        var far = Scattered(next, 3.3, 5.3);
        var width = Round(Scattered(next, 1, 3));
        int X() => Among(next, 8) switch
        {
            0 or 1 => Round(next() * PageWidth),
            2 => Round((next() - 0.7) * 4 * width),
            3 => Round(PageWidth + (next() * far)),
            _ => Round(-next() * far),
        };
        int Y() => Round(((next() * 1.4) - 0.2) * PageHeight);
        List<PathVerb> verbs = [];
        List<int> points = [];
        for (var parts = 1 + Among(next, 2); parts > 0; parts--)
        {
            verbs.Add(PathVerb.Move);
            points.AddRange([X(), Y()]);
            for (var segments = 2 + Among(next, 7); segments > 0; segments--)
            {
                if (Among(next, 4) != 0)
                {
                    verbs.Add(PathVerb.Line);
                    points.AddRange([X(), Y()]);
                    continue;
                }

                verbs.Add(PathVerb.Cubic);
                points.AddRange([X(), Y(), X(), Y(), X(), Y()]);
            }

            if (Among(next, 3) == 0)
            {
                verbs.Add(PathVerb.Close);
            }
        }

        if (!dashed)
        {
            return new Line(verbs, points, Pen(next, width, []));
        }

        // The offset is the length of the dash, so the line starts with the gap, and the next dash is longer than the line.
        const int Endless = 100_000_000;
        var pen = Pen(next, width, []);
        return new Line(
            verbs, points, new PathStroke(pen.WidthFixed, pen.Cap, pen.Join, pen.MiterLimit, [Endless, Round(Scattered(next, 3, 5.3))], Endless));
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

    // One or two parts of lines and curves, whose points may be far around the page. A handle is often at an end of its curve, where the sides of
    // the control polygon enclose less than the curve does.
    private static (PathShape Shape, bool EvenOdd) Filled(Func<double> next)
    {
        var size = Scattered(next, 3, 5.3);
        int X() => Round((PageWidth / 2.0) + ((next() - 0.5) * 2 * size));
        int Y() => Round((PageHeight / 2.0) + ((next() - 0.5) * 2 * size));
        List<PathVerb> verbs = [];
        List<int> points = [];
        for (var parts = 1 + Among(next, 2); parts > 0; parts--)
        {
            var (sx, sy) = (X(), Y());
            verbs.Add(PathVerb.Move);
            points.AddRange([sx, sy]);
            for (var segments = 1 + Among(next, 3); segments > 0; segments--)
            {
                if (Among(next, 3) == 0)
                {
                    verbs.Add(PathVerb.Line);
                    points.AddRange([X(), Y()]);
                    continue;
                }

                var (ax, ay) = (points[^2], points[^1]);
                var (ex, ey) = (X(), Y());
                verbs.Add(PathVerb.Cubic);
                for (var handle = 0; handle < 2; handle++)
                {
                    var (hx, hy) = Among(next, 8) switch { 0 => (ax, ay), 1 => (ex, ey), 2 => (sx, sy), _ => (X(), Y()) };
                    points.AddRange([hx, hy]);
                }

                points.AddRange([ex, ey]);
            }

            if (Among(next, 2) == 0)
            {
                verbs.Add(PathVerb.Close);
            }
        }

        return (new PathShape(verbs, points), Among(next, 2) == 0);
    }

    private static void CheckOnAPage(int count, Func<Line> make)
    {
        using var page = new Raster();
        var found = new Findings();
        var drawn = 0;
        for (var i = 0; i < count; i++)
        {
            var line = make();
            using var outline = Outline(line);
            if (outline is null || Shown(outline, level: true) is not { } real)
            {
                continue;
            }

            drawn++;
            var shape = new PathShape(line.Verbs, line.Points);
            var seen = OnAPage(new PathItem(shape, Color.Transparent, false, Seen, line.Pen));
            string Said() => string.Create(
                CultureInfo.InvariantCulture,
                $"width {line.Pen.WidthFixed} {line.Pen.Cap} {line.Pen.Join} limit {line.Pen.MiterLimit:R} "
                + $"dashes {string.Join(' ', line.Pen.DashesFixed)} verbs {string.Join(' ', line.Verbs)} points {string.Join(' ', line.Points)}");

            found.Rows(real, seen.Reached, Said);

            // A hairline is counted by its length, which the difference below does not tell.
            if (line.Pen.WidthFixed >= 48)
            {
                var hiding = OnAPage(new PathItem(shape, Color.Transparent, false, Color.Black, line.Pen));
                found.Area(page.Share(outline), seen.Used - hiding.Used, Said);
            }
        }

        found.AssertNone(drawn, count);
    }

    // A picture of an A4 page, of a tenth of an inch to the pixel.
    private sealed class Raster : IDisposable
    {
        private readonly SKBitmap _bitmap = new(new SKImageInfo(60, 84, SKColorType.Alpha8));
        private readonly SKCanvas _canvas;

        public Raster()
        {
            _canvas = new SKCanvas(_bitmap);
            _canvas.Scale(_bitmap.Width / Fixed.ToPoints(PageWidth), _bitmap.Height / Fixed.ToPoints(PageHeight));
        }

        // The share of the page that is covered by what is filled.
        public double Share(SKPath path)
        {
            _bitmap.Erase(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.Black };
            _canvas.DrawPath(path, paint);
            _canvas.Flush();
            var covered = 0;
            foreach (var pixel in _bitmap.GetPixelSpan())
            {
                if (pixel > 127)
                {
                    covered++;
                }
            }

            return (double)covered / (_bitmap.Width * _bitmap.Height);
        }

        public void Dispose()
        {
            _canvas.Dispose();
            _bitmap.Dispose();
        }
    }

    // Where the renderer goes beyond what is counted on a page.
    private sealed class Findings
    {
        // What a paint over the whole page takes more when it is seen through than when it hides what is under it: the difference of the two for
        // a shape is the share of the page that is counted as covered.
        private readonly double _perPage;

        private int _rows;
        private int _areas;
        private double _worstRows;
        private double _worstArea;
        private string _rowsAt = "";
        private string _areaAt = "";

        public Findings()
        {
            var whole = new PathShape(
                [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line],
                [0, 0, PageWidth, 0, PageWidth, PageHeight, 0, PageHeight]);
            _perPage = OnAPage(new PathItem(whole, Seen, false, Color.Transparent, null)).Used
                - OnAPage(new PathItem(whole, Color.Black, false, Color.Transparent, null)).Used;
        }

        public void Rows((double Top, double Bottom) real, (double Top, double Bottom) counted, Func<string> said)
        {
            var (top, bottom) = counted;
            var over = top > bottom ? real.Bottom - real.Top : Math.Max(top - real.Top, real.Bottom - bottom);
            if (over <= Rounding)
            {
                return;
            }

            _rows++;
            if (over > _worstRows)
            {
                _worstRows = over;
                var range = top > bottom ? "none" : string.Create(CultureInfo.InvariantCulture, $"{top:0}..{bottom:0}");
                _rowsAt = string.Create(CultureInfo.InvariantCulture, $"{said()}: drawn {real.Top:0}..{real.Bottom:0}, counted {range}");
            }
        }

        // "difference" is what the shape takes more when it is seen through than when it hides.
        public void Area(double drawn, double difference, Func<string> said)
        {
            var gap = drawn - (difference / _perPage);
            if (gap <= Pixels)
            {
                return;
            }

            _areas++;
            if (gap > _worstArea)
            {
                _worstArea = gap;
                _areaAt = said();
            }
        }

        public void AssertNone(int drawn, int tried)
        {
            Assert.InRange(drawn, tried / 3, tried);
            Assert.True(_rows == 0 && _areas == 0, string.Create(
                CultureInfo.InvariantCulture,
                $"of {drawn} shapes, {_rows} go beyond the counted rows, at worst by {_worstRows:0.0} units: {_rowsAt}; "
                + $"{_areas} cover more than is counted, at worst by {_worstArea:0.00} of the page: {_areaAt}"));
        }
    }

    private static SvgCost OnAPage(PathItem item)
    {
        var cost = new SvgCost(new SvgBox(0, 0, PageWidth, PageHeight));
        cost.Shape(item);
        return cost;
    }

    // The highest and the lowest height of the edges of a path where they are on an A4 page, in units; null when none of them is. "level" says
    // whether an edge that has no height is one of them: it is in no row, and in a fill it may be all that there is of a part.
    private static (double Top, double Bottom)? Shown(SKPath path, bool level)
    {
        var (top, bottom) = (double.MaxValue, double.MinValue);
        using var edges = path.CreateIterator(true);
        var points = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = edges.Next(points)) != SKPathVerb.Done)
        {
            if (verb == SKPathVerb.Line)
            {
                Segment(points[0], points[1]);
            }
            else if (verb is SKPathVerb.Quad or SKPathVerb.Conic or SKPathVerb.Cubic)
            {
                // A curve is taken as lines between points of it, which go no higher or lower than it does.
                var weight = verb == SKPathVerb.Conic ? edges.ConicWeight() : 1;
                var last = points[0];
                for (var step = 1; step <= 24; step++)
                {
                    var at = At(verb, points, weight, step / 24f);
                    Segment(last, at);
                    last = at;
                }
            }
        }

        return top <= bottom ? (top, bottom) : null;

        void Segment(SKPoint from, SKPoint to)
        {
            var (x, y, across, down) = (from.X * 64.0, from.Y * 64.0, (to.X - from.X) * 64.0, (to.Y - from.Y) * 64.0);
            var (first, last) = (0.0, 1.0);
            foreach (var (towards, room) in ((double, double)[])[(-across, x), (across, PageWidth - x), (-down, y), (down, PageHeight - y)])
            {
                if (towards == 0)
                {
                    if (room < 0)
                    {
                        return;
                    }
                }
                else if (towards < 0)
                {
                    first = Math.Max(first, room / towards);
                }
                else
                {
                    last = Math.Min(last, room / towards);
                }
            }

            // The points of a flat curve may differ by the rounding of float numbers: a height below a hundredth of a unit is none.
            if (first <= last && (level || Math.Abs(down) > 0.01))
            {
                top = Math.Min(top, Math.Min(y + (first * down), y + (last * down)));
                bottom = Math.Max(bottom, Math.Max(y + (first * down), y + (last * down)));
            }
        }
    }

    // How tall the edges of a filled outline are together as the renderer keeps them for an A4 page, in units: those on the page, and, of those
    // beyond its left side, which become edges along that side, what is left once those that follow each other are one. What is above, below or to
    // the right of the page is dropped.
    private static double Kept(SKPath path)
    {
        var sum = 0.0;
        (double From, double To)? side = null;
        using var edges = path.CreateIterator(true);
        var points = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = edges.Next(points)) != SKPathVerb.Done)
        {
            if (verb == SKPathVerb.Move)
            {
                Flush();
            }
            else if (verb == SKPathVerb.Line)
            {
                Segment(points[0], points[1]);
            }
            else if (verb is SKPathVerb.Quad or SKPathVerb.Conic or SKPathVerb.Cubic)
            {
                var weight = verb == SKPathVerb.Conic ? edges.ConicWeight() : 1;
                var last = points[0];
                for (var step = 1; step <= 24; step++)
                {
                    var at = At(verb, points, weight, step / 24f);
                    Segment(last, at);
                    last = at;
                }
            }
        }

        Flush();
        return sum;

        void Flush()
        {
            sum += side is { } run ? Math.Abs(run.To - run.From) : 0;
            side = null;
        }

        void Segment(SKPoint from, SKPoint to)
        {
            var (x, y, across, down) = (from.X * 64.0, from.Y * 64.0, (to.X - from.X) * 64.0, (to.Y - from.Y) * 64.0);

            // The part of the segment that is in the rows of the page; what has no height there is no edge.
            var (top, bottom) = (Math.Clamp(y, 0, PageHeight), Math.Clamp(y + down, 0, PageHeight));
            if (top == bottom)
            {
                return;
            }

            var (first, last) = ((top - y) / down, (bottom - y) / down);
            var sides = new List<double> { first, last };
            foreach (var edge in (double[])[0, PageWidth])
            {
                if (across != 0 && (edge - x) / across is var cut && cut > first && cut < last)
                {
                    sides.Add(cut);
                }
            }

            sides.Sort();
            for (var i = 1; i < sides.Count; i++)
            {
                var middle = x + ((sides[i - 1] + sides[i]) / 2 * across);
                var (one, other) = (y + (sides[i - 1] * down), y + (sides[i] * down));
                if (middle < 0)
                {
                    side = (side?.From ?? one, other);
                    continue;
                }

                Flush();
                if (middle <= PageWidth)
                {
                    sum += Math.Abs(other - one);
                }
            }
        }
    }

    private static SKPoint At(SKPathVerb verb, SKPoint[] points, float weight, float t)
    {
        var u = 1 - t;
        var (a, b, c, d) = verb switch
        {
            SKPathVerb.Cubic => (u * u * u, 3 * u * u * t, 3 * u * t * t, t * t * t),
            _ => (u * u, 2 * u * t * weight, t * t, 0f),
        };
        var sum = a + b + c + d;
        return new SKPoint(
            ((a * points[0].X) + (b * points[1].X) + (c * points[2].X) + (d * points[3].X)) / sum,
            ((a * points[0].Y) + (b * points[1].Y) + (c * points[2].Y) + (d * points[3].Y)) / sum);
    }

    // The highest and the lowest point of the outline that the renderer draws, in units; null when it draws nothing.
    private static (double Top, double Bottom)? Drawn(Line line)
    {
        using var outline = Outline(line);
        if (outline is null)
        {
            return null;
        }

        var box = outline.TightBounds;
        return (box.Top * 64.0, box.Bottom * 64.0);
    }

    // The path of the verbs and points of a shape, as the renderer makes it.
    private static SKPath PathOf(IReadOnlyList<PathVerb> verbs, IReadOnlyList<int> points)
    {
        var next = 0;
        float Number() => Fixed.ToPoints(points[next++]);
        SKPoint Point() => new(Number(), Number());
        using var builder = new SKPathBuilder();
        foreach (var verb in verbs)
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

        return builder.Detach();
    }

    // The outline that the renderer fills for a line; null when there is none.
    private static SKPath? Outline(Line line)
    {
        using var path = PathOf(line.Verbs, line.Points);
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
        var outline = paint.GetFillPath(path, Scale);
        if (outline is { IsEmpty: false })
        {
            return outline;
        }

        outline?.Dispose();
        return null;
    }
}
