using System.Globalization;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// The dashes of lines and of the outlines of rectangles. The expected numbers, in 1/64 of a point, are worked out by hand in the tests, not taken
/// from the code under test.
/// </summary>
public class LinePatternTests
{
    private const double Unit = 1.0 / 64;

    private static readonly Color Red = Color.FromHex("#FF0000");
    private static readonly Color Blue = Color.FromHex("#0000FF");

    private static Length Pt(double points) => Length.Pt(points);

    private static (Document Document, Page Page) NewPage(double margin = 0, double side = 1000)
    {
        var document = new Document(new DocumentOptions { Fonts = new FontCollection() });
        return (document, document.AddPage(new PageSize(Pt(side), Pt(side)), Pt(margin)));
    }

    private static IReadOnlyList<DisplayItem> Items(Document document) => Assert.Single(document.BuildDisplayLists()).Items;

    private static void Line(Page page, double x2, double y2, double thickness, LinePattern pattern, Color? color = null) =>
        page.AddLine(Length.Zero, Length.Zero, Pt(x2), Pt(y2), Pt(thickness), color ?? Red, pattern);

    private static Rectangle Frame(double width, double height, double stroke, LinePattern pattern, double x = 0, double y = 0) => new()
    {
        X = Pt(x), Y = Pt(y), Width = Pt(width), Height = Pt(height), Stroke = Red, StrokeWidth = Pt(stroke), StrokePattern = pattern,
    };

    // The squares of a path that is made of nothing but rectangles, each a move, three lines and a close that go clockwise on the page.
    private static List<(int Left, int Top, int Right, int Bottom)> Boxes(PathItem path)
    {
        var verbs = path.Shape.Verbs;
        var points = path.Shape.Points;
        var boxes = new List<(int, int, int, int)>();
        Assert.Equal(0, verbs.Count % 5);
        for (var i = 0; i < verbs.Count / 5; i++)
        {
            Assert.Equal(
                [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close], verbs.Skip(i * 5).Take(5));
            var at = i * 8;
            var (left, top, right, bottom) = (points[at], points[at + 1], points[at + 4], points[at + 5]);
            Assert.True(left < right && top < bottom);
            Assert.Equal([left, top, right, top, right, bottom, left, bottom], points.Skip(at).Take(8));
            boxes.Add((left, top, right, bottom));
        }

        return boxes;
    }

    private static List<(int, int, int, int)> Sorted(IEnumerable<(int, int, int, int)> boxes) => boxes.Order().ToList();

    // The squares of a frame: its corners, and the dashes of each side that start at the given places (counted from the corner of the frame).
    private static List<(int, int, int, int)> Expected(
        int left, int top, int width, int height, int stroke, int dash, int[] across, int[] down)
    {
        var boxes = new List<(int, int, int, int)>();
        foreach (var x in new[] { left, left + width - stroke })
        {
            foreach (var y in new[] { top, top + height - stroke })
            {
                boxes.Add((x, y, x + stroke, y + stroke));
            }
        }

        foreach (var x in across)
        {
            boxes.Add((left + x, top, left + x + dash, top + stroke));
            boxes.Add((left + x, top + height - stroke, left + x + dash, top + height));
        }

        foreach (var y in down)
        {
            boxes.Add((left, top + y, left + stroke, top + y + dash));
            boxes.Add((left + width - stroke, top + y, left + width, top + y + dash));
        }

        return boxes;
    }

    // ---- the patterns ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2, true, 384, 256)]
    [InlineData(2, false, 128, 128)]
    [InlineData(Unit, true, 3, 2)]
    [InlineData(Unit, false, 1, 1)]
    public void The_ready_patterns_are_in_widths_of_the_line(double thickness, bool dashed, int dash, int gap)
    {
        var (document, page) = NewPage();

        Line(page, 100, 0, thickness, dashed ? LinePattern.Dashed : LinePattern.Dotted);

        var line = Assert.IsType<LineItem>(Assert.Single(Items(document)));
        Assert.Equal((dash, gap), (line.DashFixed, line.GapFixed));
    }

    [Theory]
    [InlineData(6, 4, 384, 256)]
    [InlineData(0.001, 0.0001, 1, 1)] // smaller than 1/64 pt is 1/64 pt
    [InlineData(0.0234375, 0.0390625, 2, 3)] // 1.5 and 2.5 units: a half goes away from zero
    public void A_custom_pattern_has_its_own_lengths_whatever_the_width_of_the_line(double dash, double gap, int dashFixed, int gapFixed)
    {
        var (document, page) = NewPage();

        Line(page, 100, 0, 7, LinePattern.Custom(Pt(dash), Pt(gap)));

        var line = Assert.IsType<LineItem>(Assert.Single(Items(document)));
        Assert.Equal((dashFixed, gapFixed), (line.DashFixed, line.GapFixed));
    }

    [Theory]
    [InlineData(0, 1, "dash")]
    [InlineData(-1, 1, "dash")]
    [InlineData(1, 0, "gap")]
    [InlineData(1, -1, "gap")]
    public void A_custom_pattern_needs_lengths_above_0(double dash, double gap, string parameter)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => LinePattern.Custom(Pt(dash), Pt(gap)));

        OrdinalAssert.Equal([parameter], [error.ParamName]);
    }

    [Fact]
    public void A_length_beyond_what_the_list_holds_stops_at_the_largest_number()
    {
        var (document, page) = NewPage();

        Line(page, 100, 0, 1, LinePattern.Custom(Pt(1e9), Pt(2e9)));

        var line = Assert.IsType<LineItem>(Assert.Single(Items(document)));
        Assert.Equal((int.MaxValue, int.MaxValue), (line.DashFixed, line.GapFixed));
        Assert.NotEmpty(document.RenderPage(0, 18));
    }

    [Fact]
    public void Patterns_are_equal_by_their_values()
    {
        Assert.Equal(LinePattern.Custom(Pt(6), Pt(4)), LinePattern.Custom(Pt(6), Pt(4)));
        Assert.NotEqual(LinePattern.Custom(Pt(6), Pt(4)), LinePattern.Custom(Pt(4), Pt(6)));
        Assert.NotEqual(LinePattern.Solid, LinePattern.Dashed);
        Assert.NotEqual(LinePattern.Dashed, LinePattern.Dotted);
        Assert.Equal(LinePattern.Dashed, LinePattern.Dashed);
    }

    [Fact]
    public void The_solid_pattern_is_the_line_of_before()
    {
        var (before, beforePage) = NewPage(margin: 5);
        var (after, afterPage) = NewPage(margin: 5);
        var frame = new Rectangle { Width = Pt(100), Height = Pt(50), Fill = Blue, Stroke = Red, StrokeWidth = Pt(2) };

        beforePage.AddLine(Pt(1), Pt(2), Pt(100), Pt(70), Pt(2), Red);
        beforePage.AddRectangle(frame);
        afterPage.AddLine(Pt(1), Pt(2), Pt(100), Pt(70), Pt(2), Red, LinePattern.Solid);
        afterPage.AddRectangle(frame with { StrokePattern = LinePattern.Solid });

        Assert.Same(LinePattern.Solid, frame.StrokePattern);
        Assert.Equal(Items(before), Items(after));
        Assert.Equal(
            [new LineItem(384, 448, 6720, 4800, 128, Red), new RectItem(320, 320, 6400, 3200, Blue, Red, 128)], Items(after));
    }

    // ---- the outline of a rectangle ------------------------------------------------------------------------------------------

    [Fact]
    public void The_dashes_of_an_outline_are_spread_between_its_corners()
    {
        // 100 x 50 pt, outline 2 pt: the dashes are 384 and the gaps 256 before they are spread. Across, 6144 between the corners: 9 dashes and
        // 10 gaps of 2688, so 8 of 269 and 2 of 268. Down, 2944: 4 dashes and 5 gaps of 1408, so 3 of 282 and 2 of 281.
        var (document, page) = NewPage();

        page.AddRectangle(Frame(100, 50, 2, LinePattern.Dashed, x: 10, y: 20));

        var path = Assert.IsType<PathItem>(Assert.Single(Items(document)));
        Assert.Equal((Red, false, Color.Transparent), (path.Fill, path.EvenOdd, path.StrokeColor));
        Assert.Null(path.Stroke);
        int[] across = [397, 1050, 1703, 2356, 3009, 3662, 4315, 4968, 5620];
        int[] down = [410, 1076, 1742, 2407];
        Assert.Equal(Sorted(Expected(640, 1280, 6400, 3200, 128, 384, across, down)), Sorted(Boxes(path)));
    }

    [Fact]
    public void A_half_of_a_dash_more_is_a_dash_more()
    {
        // 10 x 7 pt, outline 1 pt, dots of 64. Across, 512 between the corners: (512 - 64) / 128 = 3.5, so 4 dashes and 5 gaps of 256, one of 52
        // and four of 51. Down, 320: 2 dashes and 3 gaps of 64.
        var (document, page) = NewPage(margin: 3);

        page.AddRectangle(Frame(10, 7, 1, LinePattern.Dotted));

        var path = Assert.IsType<PathItem>(Assert.Single(Items(document)));
        Assert.Equal(Sorted(Expected(192, 192, 640, 448, 64, 64, [116, 231, 346, 461], [128, 256])), Sorted(Boxes(path)));
    }

    [Fact]
    public void A_gap_is_never_below_one_unit()
    {
        // 160 units between the corners, dashes of 100 and gaps of 1: the rounding gives 2 dashes, which do not fit, so there is 1 with gaps of 30.
        var (document, page) = NewPage();

        page.AddRectangle(Frame(4.5, 4.5, 1, LinePattern.Custom(Pt(100 * Unit), Pt(Unit))));

        var path = Assert.IsType<PathItem>(Assert.Single(Items(document)));
        Assert.Equal(Sorted(Expected(0, 0, 288, 288, 64, 100, [94], [94])), Sorted(Boxes(path)));
    }

    [Fact]
    public void A_side_that_has_no_room_for_a_dash_has_its_corners_only()
    {
        var (document, page) = NewPage();

        page.AddRectangle(Frame(20, 20, 1, LinePattern.Custom(Pt(100), Pt(1))));

        var path = Assert.IsType<PathItem>(Assert.Single(Items(document)));
        Assert.Equal(Sorted(Expected(0, 0, 1280, 1280, 64, 0, [], [])), Sorted(Boxes(path)));
    }

    [Fact]
    public void The_text_of_a_dashed_outline_is_in_the_order_of_its_squares()
    {
        // 6 x 6 pt, outline 1 pt, dots of 64: 256 between the corners, 2 dots and 3 gaps of 128, two of 43 and one of 42. The corners go round from
        // the top left one; then the dots of the top and bottom sides, a pair at a place, and those of the left and right ones.
        var (document, page) = NewPage();
        static string Square(int x, int y) => FormattableString.Invariant(
            $"M {x} {y} L {x + 64} {y} L {x + 64} {y + 64} L {x} {y + 64} Z");
        var squares = new[]
        {
            Square(0, 0), Square(320, 0), Square(320, 320), Square(0, 320),
            Square(107, 0), Square(107, 320), Square(214, 0), Square(214, 320),
            Square(0, 107), Square(320, 107), Square(0, 214), Square(320, 214),
        };

        page.AddRectangle(Frame(6, 6, 1, LinePattern.Dotted));

        var lines = DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n');
        OrdinalAssert.Equal(
            ["path fill=#FF0000FF rule=nonzero stroke=#00000000 d=\"" + string.Join(" ", squares) + "\""], [lines[2]]);
    }

    [Fact]
    public void A_half_clear_dashed_outline_is_no_darker_at_its_corners()
    {
        var (document, page) = NewPage(side: 40);
        page.AddRectangle(Frame(20, 20, 4, LinePattern.Custom(Pt(3), Pt(1)), x: 10, y: 10) with { Stroke = Color.FromHex("#00000080") });

        using var raster = SKBitmap.Decode(document.RenderPage(0, 72));

        Assert.InRange(raster.Pixels.Min(color => color.Red), (byte)126, (byte)128);
    }

    [Fact]
    public void The_fill_of_a_dashed_rectangle_is_under_the_dashes()
    {
        var (document, page) = NewPage();

        page.AddRectangle(Frame(100, 50, 2, LinePattern.Dashed) with { Fill = Blue });

        var items = Items(document);
        Assert.Equal(2, items.Count);
        Assert.Equal(new RectItem(0, 0, 6400, 3200, Blue, Color.Transparent, 0), items[0]);
        Assert.Equal(Red, Assert.IsType<PathItem>(items[1]).Fill);
    }

    [Theory]
    [InlineData(10, 100)]
    [InlineData(100, 10)]
    [InlineData(8, 8)]
    public void An_outline_of_at_least_half_a_side_is_solid_with_a_pattern_too(double width, double height)
    {
        var (document, page) = NewPage();
        var (plain, plainPage) = NewPage();

        page.AddRectangle(Frame(width, height, 5, LinePattern.Dashed));
        plainPage.AddRectangle(Frame(width, height, 5, LinePattern.Solid));

        Assert.IsType<RectItem>(Assert.Single(Items(document)));
        Assert.Equal(Items(plain), Items(document));
    }

    [Fact]
    public void A_dashed_rectangle_that_has_no_outline_to_see_is_its_fill()
    {
        var (document, page) = NewPage();

        page.AddRectangle(Frame(100, 50, 0, LinePattern.Dashed) with { Fill = Blue });
        page.AddRectangle(Frame(100, 50, 2, LinePattern.Dashed) with { Stroke = Color.Transparent });

        Assert.Equal([new RectItem(0, 0, 6400, 3200, Blue, Color.Transparent, 0)], Items(document));
    }

    // ---- refusals ------------------------------------------------------------------------------------------------------------

    // With an outline of 1/64 pt a dot and its gap take 2 units, and 100 000 of them take 3125 pt.
    [Theory]
    [InlineData(3125 + Unit, 0, "3125.015625 pt")]
    [InlineData(0, -3125 - Unit, "3125.015625 pt")]
    [InlineData(1875 + Unit, 2500, "3125.0")] // a 3-4-5 triangle is a little longer than 3125 pt
    [InlineData(1e12, 0, "pt")]
    public void Too_many_dashes_are_refused(double x2, double y2, string length)
    {
        var (document, page) = NewPage();

        var error = Assert.Throws<ArgumentException>(() => Line(page, x2, y2, Unit, LinePattern.Dotted));

        OrdinalAssert.Equal(["pattern"], [error.ParamName]);
        Assert.Contains(length, error.Message, StringComparison.Ordinal);
        Assert.Contains("dashes of 0.015625 pt and gaps of 0.015625 pt", error.Message, StringComparison.Ordinal);
        Assert.Empty(Items(document));
    }

    [Theory]
    [InlineData(3125, 0)]
    [InlineData(1875, 2500)]
    public void A_line_of_100000_dashes_is_taken(double x2, double y2)
    {
        var (document, page) = NewPage();

        Line(page, x2, y2, Unit, LinePattern.Dotted);

        Assert.Single(Items(document));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Too_many_dashes_on_a_side_of_a_rectangle_are_refused(bool across)
    {
        // Between the corners there are 2 units less than the side.
        var (document, page) = NewPage();
        Rectangle Of(double side) => Frame(across ? side : 10, across ? 10 : side, Unit, LinePattern.Dotted);

        var error = Assert.Throws<ArgumentException>(() => page.AddRectangle(Of(3125 + (3 * Unit))));

        OrdinalAssert.Equal(["rectangle"], [error.ParamName]);
        Assert.Contains("3125.015625 pt", error.Message, StringComparison.Ordinal);
        Assert.Contains("dashes of 0.015625 pt and gaps of 0.015625 pt", error.Message, StringComparison.Ordinal);
        Assert.Empty(Items(document));

        page.AddRectangle(Of(3125 + (2 * Unit)));
        Assert.Single(Items(document));
    }

    [Fact]
    public void The_refusal_says_the_length_of_a_dash_and_that_of_a_gap()
    {
        // Dashes of 6 pt and gaps of 4 pt: 100 000 of them take 1 000 000 pt.
        var (_, page) = NewPage();
        var pattern = LinePattern.Custom(Pt(6), Pt(4));

        var line = Assert.Throws<ArgumentException>(() => Line(page, 1000010, 0, 1, pattern));
        var side = Assert.Throws<ArgumentException>(() => page.AddRectangle(Frame(1000012, 10, 1, pattern)));

        Assert.Contains("A line of 1000010 pt with dashes of 6 pt and gaps of 4 pt ", line.Message, StringComparison.Ordinal);
        Assert.Contains("A side of a rectangle of 1000010 pt with dashes of 6 pt and gaps of 4 pt ", side.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_refusal_is_written_without_a_culture()
    {
        var (_, page) = NewPage();
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");

            var error = Assert.Throws<ArgumentException>(() => Line(page, 3125 + Unit, 0, Unit, LinePattern.Dotted));

            Assert.Contains("3125.015625 pt", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void A_line_or_an_outline_that_cannot_be_seen_is_not_counted()
    {
        var (document, page) = NewPage();

        Line(page, 1e12, 0, Unit, LinePattern.Dotted, Color.Transparent);
        Line(page, 1e12, 0, 0, LinePattern.Dotted);
        page.AddRectangle(Frame(1e12, 1e12, 0, LinePattern.Dotted));
        page.AddRectangle(Frame(1e12, 1e12, Unit, LinePattern.Dotted) with { Stroke = Color.Transparent });

        Assert.Empty(Items(document));
    }

    [Fact]
    public void A_pattern_must_not_be_null()
    {
        var (document, page) = NewPage();

        Assert.Throws<ArgumentNullException>(() => Line(page, 10, 0, 1, null!));
        Assert.Throws<ArgumentNullException>(() => Line(page, 10, 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => page.AddRectangle(Frame(10, 10, 1, null!)));
        Assert.Throws<ArgumentNullException>(() => page.AddRectangle(Frame(10, 10, 0, null!)));
        Assert.Empty(Items(document));
    }

    [Fact]
    public void A_dashed_line_refuses_a_negative_thickness()
    {
        var (_, page) = NewPage();

        Assert.Throws<ArgumentOutOfRangeException>(() => Line(page, 10, 0, -1, LinePattern.Dashed));
    }

    [Fact]
    public void A_dashed_line_of_no_length_is_kept_as_a_solid_one_is()
    {
        var (document, page) = NewPage();

        Line(page, 0, 0, 2, LinePattern.Dashed);

        Assert.Equal([new LineItem(0, 0, 0, 0, 128, Red, 384, 256)], Items(document));
    }

    // ---- the outputs ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Dashes_are_at_the_same_places_in_the_pdf_and_the_picture()
    {
        // A line with dashes of 6 pt and gaps of 4 pt from x = 10 to 90, and a square frame of 32 pt with an outline of 4 pt and the same pattern:
        // 24 pt between its corners, 2 dashes and 3 gaps of 4 pt. At 72 dpi a pixel is a point.
        var (document, page) = NewPage(side: 100);
        page.AddLine(Pt(10), Pt(70), Pt(90), Pt(70), Pt(4), Color.Black, LinePattern.Custom(Pt(6), Pt(4)));
        page.AddRectangle(Frame(32, 32, 4, LinePattern.Custom(Pt(6), Pt(4)), x: 10, y: 20) with { Stroke = Color.Black });
        var boxes = Enumerable.Range(0, 8).Select(n => (Left: 10 + (10 * n), Top: 68, Right: 16 + (10 * n), Bottom: 72))
            .Concat(Expected(10, 20, 32, 32, 4, 6, [8, 18], [8, 18]).Select(b => (Left: b.Item1, Top: b.Item2, Right: b.Item3, Bottom: b.Item4)))
            .Order()
            .ToList();

        using var raster = SKBitmap.Decode(document.RenderPage(0, 72));
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                var inked = boxes.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom);
                Assert.True(raster.GetPixel(x, y) == (inked ? SKColors.Black : SKColors.White), $"pixel {x},{y}");
            }
        }

        using var stream = new MemoryStream();
        document.SavePdf(stream);
        using var pdf = PdfDocument.Open(stream.ToArray());
        var painted = pdf.GetPage(1).Paths
            .Where(path => !path.IsClipping && (path.IsFilled || path.IsStroked))
            .SelectMany(path => path)
            .Select(subpath => subpath.GetBoundingRectangle()!.Value)
            .Select(box => (
                Left: (int)Math.Round(box.Left), Top: (int)Math.Round(100 - box.Top),
                Right: (int)Math.Round(box.Right), Bottom: (int)Math.Round(100 - box.Bottom)))
            .Order()
            .ToList();
        Assert.Equal(boxes, painted);
    }
}
