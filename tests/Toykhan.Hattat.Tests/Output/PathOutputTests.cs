using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// What the outputs draw for a path, a group, a link, a dashed line and a faded picture. The pages are of 100 x 100 pt and the page image is
/// drawn at 72 dpi, so a pixel is a point; the numbers of the items are in points (see <see cref="F"/>). The PDF is read with PdfPig, and
/// rasterized by poppler where the reference build of poppler is required.
/// </summary>
public class PathOutputTests
{
    private const int Side = 100;

    private static readonly Color Red = Color.FromHex("#FF0000");
    private static readonly Color Blue = Color.FromHex("#0000FF");
    private static readonly Color Black = Color.Black;
    private static readonly (int R, int G, int B) White = (255, 255, 255);

    // Points to 1/64 of a point.
    private static int F(double points) => (int)Math.Round(points * 64, MidpointRounding.AwayFromZero);

    private static DisplayList Page(params DisplayItem[] items) => new(Side * 64, Side * 64, items);

    private static byte[] Pdf(DisplayList page)
    {
        using var stream = new MemoryStream();
        SkiaPdfWriter.Write([page], stream);
        return stream.ToArray();
    }

    private static SKBitmap Raster(DisplayList page) =>
        SKBitmap.Decode(SkiaImageRenderer.RenderPng(page, new PageSize(Length.Pt(Side), Length.Pt(Side)), 72))
        ?? throw new InvalidOperationException("The page image could not be decoded.");

    private static (int R, int G, int B) Pixel(SKBitmap bitmap, int x, int y)
    {
        var color = bitmap.GetPixel(x, y);
        return (color.Red, color.Green, color.Blue);
    }

    private static PathShape Polyline(params double[] points)
    {
        var verbs = Enumerable.Repeat(PathVerb.Line, points.Length / 2).ToArray();
        verbs[0] = PathVerb.Move;
        return new PathShape(verbs, points.Select(F).ToArray());
    }

    private static PathShape Box(double left, double top, double right, double bottom) =>
        new([PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close],
            [F(left), F(top), F(right), F(top), F(right), F(bottom), F(left), F(bottom)]);

    private static PathItem Stroked(
        PathShape shape, double width, StrokeCap cap = StrokeCap.Butt, StrokeJoin join = StrokeJoin.Miter, double miter = 4,
        double[]? dashes = null, double offset = 0)
    {
        var pen = new PathStroke(F(width), cap, join, miter, (dashes ?? []).Select(F).ToArray(), F(offset));
        return new PathItem(shape, Color.Transparent, EvenOdd: false, Black, pen);
    }

    private static RectItem Fill(double x, double y, double width, double height, Color color) =>
        new(F(x), F(y), F(width), F(height), color, Color.Transparent, 0);

    // The subpaths of a path of the file as text: the commands with their points in the space of PDF (y up), to a hundredth of a point.
    private static string Commands(PdfPath path)
    {
        static string At(PdfPoint point) => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(point.X, 2)},{Math.Round(point.Y, 2)}");
        return string.Join(
            " ",
            path.SelectMany(subpath => subpath.Commands).Select(command => command switch
            {
                PdfSubpath.Move move => "M " + At(move.Location),
                PdfSubpath.Line line => "L " + At(line.To),
                PdfSubpath.CubicBezierCurve cubic => $"C {At(cubic.FirstControlPoint)} {At(cubic.SecondControlPoint)} {At(cubic.EndPoint)}",
                PdfSubpath.Close => "Z",
                _ => command.GetType().Name,
            }));
    }

    private static IReadOnlyList<PdfPath> PaintedPaths(byte[] pdf)
    {
        using var read = PdfDocument.Open(pdf);
        return read.GetPage(1).Paths.Where(path => !path.IsClipping && (path.IsFilled || path.IsStroked)).ToList();
    }

    // ---- paths -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_path_is_drawn_the_same_in_the_pdf_and_the_picture()
    {
        // A shape with straight sides and a curve at the bottom, whose lowest point is (30, 65); filled red with a blue outline of 4 pt.
        var shape = new PathShape(
            [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Cubic, PathVerb.Close],
            new[] { 10.0, 10, 50, 10, 50, 50, 40, 70, 20, 70, 10, 50 }.Select(F).ToArray());
        var page = Page(new PathItem(shape, Red, EvenOdd: false, Blue, new PathStroke(F(4), StrokeCap.Butt, StrokeJoin.Miter, 4, [], 0)));

        using var raster = Raster(page);

        Assert.Equal((255, 0, 0), Pixel(raster, 30, 30));
        Assert.Equal((255, 0, 0), Pixel(raster, 30, 60));
        Assert.Equal((0, 0, 255), Pixel(raster, 30, 8));
        Assert.Equal((0, 0, 255), Pixel(raster, 30, 11));
        Assert.Equal(White, Pixel(raster, 30, 7));
        Assert.Equal((0, 0, 255), Pixel(raster, 51, 30));
        Assert.Equal((0, 0, 255), Pixel(raster, 30, 65));
        Assert.Equal(White, Pixel(raster, 30, 69));
        Assert.Equal(White, Pixel(raster, 60, 30));

        var painted = PaintedPaths(Pdf(page));
        // Skia writes a close as the side that closes the outline and the close after it.
        const string commands = "M 10,90 L 50,90 L 50,50 C 40,30 20,30 10,50 L 10,90 Z";
        var fill = Assert.Single(painted, path => path.IsFilled);
        var stroke = Assert.Single(painted, path => path.IsStroked);
        OrdinalAssert.Equal([commands, commands], [Commands(fill), Commands(stroke)]);
        Assert.Equal((1.0, 0.0, 0.0), fill.FillColor!.ToRGBValues());
        Assert.Equal((0.0, 0.0, 1.0), stroke.StrokeColor!.ToRGBValues());
        Assert.Equal(4.0, (double)stroke.LineWidth, 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_fill_rule_says_what_is_inside_a_path(bool evenOdd)
    {
        // Two squares, one inside the other, both drawn the same way round: with the even-odd rule the inner one is a hole.
        var shape = new PathShape(
            [
                PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close,
                PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close,
            ],
            new[] { 10.0, 10, 90, 10, 90, 90, 10, 90, 30, 30, 70, 30, 70, 70, 30, 70 }.Select(F).ToArray());
        var page = Page(new PathItem(shape, Black, evenOdd, Color.Transparent, Stroke: null));

        using var raster = Raster(page);

        Assert.Equal((0, 0, 0), Pixel(raster, 20, 50));
        Assert.Equal(evenOdd ? White : (0, 0, 0), Pixel(raster, 50, 50));
        var fill = Assert.Single(PaintedPaths(Pdf(page)));
        Assert.Equal(evenOdd ? FillingRule.EvenOdd : FillingRule.NonZeroWinding, fill.FillingRule);
    }

    [Theory]
    [InlineData(0, false, false)] // butt
    [InlineData(1, true, false)] // round
    [InlineData(2, true, true)] // square
    public void The_cap_of_a_stroke_is_drawn_at_its_ends(int style, bool beyondTheEnd, bool corner)
    {
        var cap = (StrokeCap)style;
        var page = Page(Stroked(Polyline(20, 20, 60, 20), 10, cap));

        using var raster = Raster(page);

        Assert.Equal((0, 0, 0), Pixel(raster, 59, 20));
        Assert.Equal(beyondTheEnd, Pixel(raster, 62, 20) == (0, 0, 0));
        Assert.Equal(corner, Pixel(raster, 64, 24) == (0, 0, 0));
        var stroke = Assert.Single(PaintedPaths(Pdf(page)));
        Assert.Equal(style, (int)stroke.LineCapStyle);
    }

    [Theory]
    [InlineData(0, 4.0, true)] // miter
    [InlineData(0, 1.0, false)] // the point of a right angle is 1.41 widths long: over the limit it is cut off
    [InlineData(1, 4.0, false)] // round
    [InlineData(2, 4.0, false)] // bevel
    public void The_join_of_a_stroke_and_its_miter_limit_are_drawn_at_its_corners(int style, double miter, bool sharp)
    {
        var join = (StrokeJoin)style;
        var page = Page(Stroked(Polyline(20, 40, 60, 40, 60, 80), 10, join: join, miter: miter));

        using var raster = Raster(page);

        Assert.Equal((0, 0, 0), Pixel(raster, 61, 38));
        Assert.Equal(sharp, Pixel(raster, 64, 35) == (0, 0, 0));
        var stroke = Assert.Single(PaintedPaths(Pdf(page)));
        Assert.Equal(style, (int)stroke.LineJoinStyle);
    }

    [Fact]
    public void The_dashes_of_a_stroke_start_where_its_offset_says()
    {
        // Dashes of 10 pt and gaps of 10 pt, 5 pt into the pattern: 10 to 15, 25 to 35, 45 to 55, 65 to 75 and 85 to 90.
        var page = Page(Stroked(Polyline(10, 50, 90, 50), 4, dashes: [10, 10], offset: 5));

        using var raster = Raster(page);

        AssertRow(raster, 50, (10, 15), (25, 35), (45, 55), (65, 75), (85, 90));
    }

    [Fact]
    public void A_path_whose_fill_or_stroke_cannot_be_seen_draws_only_the_other()
    {
        var box = Box(20, 20, 80, 80);
        var thick = new PathStroke(F(10), StrokeCap.Butt, StrokeJoin.Miter, 4, [], 0);

        using var fillOnly = Raster(Page(new PathItem(box, Black, EvenOdd: false, Color.Transparent, thick)));
        using var strokeOnly = Raster(Page(new PathItem(box, Color.Transparent, EvenOdd: false, Black, thick)));
        using var neither = Raster(Page(new PathItem(box, Color.Transparent, EvenOdd: false, Black, Stroke: null)));
        // A width of 0 is not the hairline that Skia would draw for it.
        using var hairline = Raster(Page(new PathItem(box, Color.Transparent, EvenOdd: false, Black, thick with { WidthFixed = 0 })));

        Assert.Equal((0, 0, 0), Pixel(fillOnly, 50, 50));
        Assert.Equal(White, Pixel(fillOnly, 17, 50));
        Assert.Equal(White, Pixel(strokeOnly, 50, 50));
        Assert.Equal((0, 0, 0), Pixel(strokeOnly, 17, 50));
        Assert.All(neither.Pixels, color => Assert.Equal(SKColors.White, color));
        Assert.All(hairline.Pixels, color => Assert.Equal(SKColors.White, color));
    }

    [Fact]
    public void The_edge_of_a_filled_path_is_soft()
    {
        // The left side is in the middle of the pixel 10: half of it is covered.
        using var raster = Raster(Page(new PathItem(Box(10.5, 10, 30, 30), Black, EvenOdd: false, Color.Transparent, Stroke: null)));

        Assert.Equal((0, 0, 0), Pixel(raster, 20, 20));
        Assert.InRange(Pixel(raster, 10, 20).R, 120, 136);
        Assert.Equal(White, Pixel(raster, 9, 20));
    }

    // ---- groups -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_group_with_an_alpha_stays_vector()
    {
        var page = Page(new GroupItem(null, 0, 0, 0, 128, [Fill(10, 10, 40, 40, Red), Fill(30, 30, 40, 40, Blue)]));

        var pdf = Encoding.Latin1.GetString(Pdf(page));

        Assert.DoesNotContain("/Subtype /Image", pdf, StringComparison.Ordinal);
        Assert.Contains("/Subtype /Form", pdf, StringComparison.Ordinal);
        Assert.Contains("/ca .5", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void A_group_is_blended_as_one()
    {
        var page = Page(new GroupItem(null, 0, 0, 0, 128, [Fill(10, 10, 40, 40, Red), Fill(30, 30, 40, 40, Blue)]));

        using var raster = Raster(page);

        var (red, green, blue) = Pixel(raster, 20, 20);
        Assert.Equal(255, red);
        Assert.InRange(green, 126, 128);
        Assert.InRange(blue, 126, 128);
        // Where the two meet there is the upper one at half strength, as where it is alone: the lower one does not show through it.
        Assert.Equal(Pixel(raster, 60, 60), Pixel(raster, 40, 40));
        Assert.Equal(255, Pixel(raster, 40, 40).B);
    }

    [Fact]
    public void The_alpha_of_a_group_in_a_group_is_that_of_both()
    {
        var page = Page(new GroupItem(null, 0, 0, 0, 128, [new GroupItem(null, 0, 0, 0, 128, [Fill(10, 10, 40, 40, Black)])]));

        using var raster = Raster(page);

        Assert.InRange(Pixel(raster, 30, 30).R, 189, 193); // 255 - 255 x (128 / 255)^2 = 190.7
    }

    [Fact]
    public void A_clip_cuts_what_is_outside()
    {
        // The clip is from 20.5 to 60 across and from 20 to 60 down; what comes after the group is not cut by it.
        var page = Page(
            new GroupItem(F(20.5), F(20), F(39.5), F(40), 255, [Fill(0, 0, 100, 100, Black)]),
            Fill(80, 80, 10, 10, Black));

        using var raster = Raster(page);

        Assert.Equal((0, 0, 0), Pixel(raster, 30, 30));
        Assert.Equal((0, 0, 0), Pixel(raster, 59, 59));
        Assert.Equal(White, Pixel(raster, 19, 30));
        Assert.Equal(White, Pixel(raster, 60, 30));
        Assert.Equal(White, Pixel(raster, 30, 19));
        Assert.Equal(White, Pixel(raster, 30, 60));
        Assert.InRange(Pixel(raster, 20, 30).R, 100, 160); // a soft edge: half of the pixel is in
        Assert.Equal((0, 0, 0), Pixel(raster, 85, 85));
    }

    [Fact]
    public void A_clip_and_an_alpha_of_a_group_work_together()
    {
        var page = Page(new GroupItem(F(20), F(20), F(40), F(40), 128, [Fill(0, 0, 100, 100, Black)]), Fill(80, 80, 10, 10, Black));

        using var raster = Raster(page);

        Assert.InRange(Pixel(raster, 30, 30).R, 126, 128);
        Assert.Equal(White, Pixel(raster, 61, 30));
        Assert.Equal((0, 0, 0), Pixel(raster, 85, 85)); // neither the clip nor the alpha stays after the group
    }

    [Fact]
    public void The_canvas_is_left_as_it_was_when_something_in_a_group_cannot_be_drawn()
    {
        var page = Page(new GroupItem(F(20), F(20), F(40), F(40), 128, [new StrangeItem()]));
        using var typefaces = new SkiaTypefaceCache([Page()], subset: false);
        using var bitmap = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        var before = canvas.SaveCount;

        Assert.Throws<NotSupportedException>(() => SkiaDisplayListRenderer.Draw(canvas, page, typefaces, PartOrder.Glyphs));

        Assert.Equal(before, canvas.SaveCount);
        using var paint = new SKPaint { Color = SKColors.Black };
        canvas.DrawRect(new SKRect(80, 80, 90, 90), paint);
        Assert.Equal((0, 0, 0), Pixel(bitmap, 85, 85));
    }

    [Fact]
    public void The_typefaces_and_pictures_inside_a_group_are_found()
    {
        using var face = TestFonts.Latin();
        var picture = TestImages.Load(TestImages.FourColours(8, 8));
        var run = HarfBuzzShaper.Shape(face, "Bookshop", 14, RunDirection.LeftToRight);
        var page = Page(new GroupItem(null, 0, 0, 0, 255, [
            new GroupItem(null, 0, 0, 0, 200, [
                new GlyphRunItem(run, F(10), F(20), Black),
                new ImageItem(picture, F(10), F(40), F(40), F(40), Grayscale: false),
                new ImageItem(picture, F(55), F(40), F(40), F(40), Grayscale: true),
            ]),
        ]));

        using (var typefaces = new SkiaTypefaceCache([page], subset: true))
        {
            Assert.NotNull(typefaces.Get(face));
        }

        using (var images = new SkiaImageCache([page]))
        {
            Assert.NotNull(images.Get(picture, grayscale: false));
            Assert.NotNull(images.Get(picture, grayscale: true));
        }

        using var read = PdfDocument.Open(Pdf(page));
        OrdinalAssert.Equal(["Bookshop"], [string.Concat(read.GetPage(1).Letters.Select(letter => letter.Value))]);
        Assert.Equal(2, read.GetPage(1).GetImages().Count());
        using var raster = Raster(page);
        Assert.NotEqual(White, Pixel(raster, 20, 50));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_run_in_a_group_is_drawn_in_the_order_that_was_asked_for(bool textOrder)
    {
        // A run from right to left that is longer than a part: the order of its parts is that of the call, in a group as outside one.
        using var face = TestFonts.Latin();
        var shaped = HarfBuzzShaper.Shape(face, string.Concat(Enumerable.Repeat("abcdefghij", 60)), 1, RunDirection.LeftToRight);
        var run = shaped with { Direction = RunDirection.RightToLeft, Clusters = Enumerable.Reverse(shaped.Clusters).ToArray() };
        var glyphs = new GlyphRunItem(run, F(1), F(20), Black);
        var order = textOrder ? PartOrder.Text : PartOrder.Glyphs;
        Assert.True(SkiaDisplayListRenderer.InParts(run).Count > 1);

        byte[] Draw(DisplayList page)
        {
            using var typefaces = new SkiaTypefaceCache([page], subset: true);
            using var stream = new MemoryStream();
            using (var document = SKDocument.CreatePdf(stream, SKDocumentPdfMetadata.Default))
            {
                SkiaDisplayListRenderer.Draw(document.BeginPage(Side * 8, Side), page, typefaces, order);
                document.EndPage();
                document.Close();
            }

            return stream.ToArray();
        }

        Assert.Equal(Draw(Page(glyphs)), Draw(Page(new GroupItem(null, 0, 0, 0, 255, [glyphs]))));
    }

    // ---- the layer of a faded group --------------------------------------------------------------------------------------------

    // Items that reach as far beyond their points as they can: a sharp miter corner, square and round ends of slanted lines, a curve, a line
    // thinner than a pixel of a small picture, a picture, a rectangle and groups in the group. All of them are far from the edges of the page.
    private static DisplayItem[] Reaching(string kind)
    {
        var picture = TestImages.Load(TestImages.FourColours(8, 8));
        return kind switch
        {
            "miter" => [Stroked(Polyline(30, 60, 70, 50, 30, 40), 6, miter: 10)],
            "square" => [Stroked(Polyline(30.3, 30.7, 61.1, 57.9), 9, StrokeCap.Square)],
            "round" => [Stroked(Polyline(30.3, 30.7, 61.1, 57.9), 9, StrokeCap.Round, StrokeJoin.Round)],
            "dot" => [Stroked(Polyline(40, 40, 40, 40), 8, StrokeCap.Round)],
            "curve" => [new PathItem(
                new PathShape([PathVerb.Move, PathVerb.Cubic], new[] { 30.0, 50, 30, 20, 70, 20, 70, 50 }.Select(F).ToArray()),
                Black, EvenOdd: false, Color.Transparent, Stroke: null)],
            "thin" => [new LineItem(F(30.2), F(40.9), F(60.7), F(41.3), 16, Black)],
            "line" => [new LineItem(F(30), F(30), F(60), F(70), F(11), Black, F(7), F(3))],
            "picture" => [new ImageItem(picture, F(30.4), F(40.6), F(21.3), F(17.7), Grayscale: false, Alpha: 200)],
            "groups" => [
                Fill(20.5, 20.5, 5, 5, Red),
                new GroupItem(null, 0, 0, 0, 200, [Fill(60.25, 60.75, 5, 5, Blue), Stroked(Polyline(40, 40, 50, 40), 4)]),
                new GroupItem(F(70), F(20), F(10), F(10), 255, [Fill(0, 0, 100, 100, Black)]),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    [Theory]
    [InlineData("miter")]
    [InlineData("square")]
    [InlineData("round")]
    [InlineData("dot")]
    [InlineData("curve")]
    [InlineData("thin")]
    [InlineData("line")]
    [InlineData("picture")]
    [InlineData("groups")]
    public void The_bounds_of_the_layer_of_a_group_cut_nothing_off(string kind)
    {
        // A run of text has no bounds that are known, so a group with one gets a layer of the whole page; with a transparent colour it draws nothing.
        using var face = TestFonts.Latin();
        var unbounded = new GlyphRunItem(HarfBuzzShaper.Shape(face, "a", 4, RunDirection.LeftToRight), F(1), F(5), Color.Transparent);
        var items = Reaching(kind);
        var bounded = Page(new GroupItem(null, 0, 0, 0, 128, items));
        var whole = Page(new GroupItem(null, 0, 0, 0, 128, [.. items, unbounded]));

        foreach (var dpi in new[] { 9, 72, 300 })
        {
            var size = new PageSize(Length.Pt(Side), Length.Pt(Side));
            using var expected = SKBitmap.Decode(SkiaImageRenderer.RenderPng(whole, size, dpi));
            using var actual = SKBitmap.Decode(SkiaImageRenderer.RenderPng(bounded, size, dpi));

            Assert.Contains(expected.Pixels, color => color != SKColors.White);
            Assert.True(expected.Pixels.AsSpan().SequenceEqual(actual.Pixels), $"{kind} at {dpi} dpi");
        }
    }

    // A miter limit that no float holds makes the reach of the stroke infinite, or not a number for a stroke of no width (0 times infinity). A layer
    // with bounds that are not numbers draws nothing: the group has to get a layer of the whole page, or the fill of the path is lost.
    [Theory]
    [InlineData(0, 1e39)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(5, 1e39)]
    [InlineData(5, double.PositiveInfinity)]
    public void A_miter_limit_beyond_a_float_loses_nothing_of_a_faded_group(double width, double miter)
    {
        // A run of text has no bounds that are known, so a group with one gets a layer of the whole page; with a transparent colour it draws nothing.
        using var face = TestFonts.Latin();
        var unbounded = new GlyphRunItem(HarfBuzzShaper.Shape(face, "a", 4, RunDirection.LeftToRight), F(1), F(5), Color.Transparent);
        var path = Stroked(Box(30, 30, 50, 50), width, miter: miter) with { Fill = Red };

        using var expected = Raster(Page(new GroupItem(null, 0, 0, 0, 254, [path, unbounded])));
        using var actual = Raster(Page(new GroupItem(null, 0, 0, 0, 254, [path])));

        Assert.NotEqual(White, Pixel(actual, 40, 40));
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    // The boxes of the forms of a file, which are the layers of the groups: their width and height.
    private static List<(double Width, double Height)> FormBoxes(byte[] pdf) =>
        Regex.Matches(Encoding.Latin1.GetString(pdf), @"/BBox \[([-\d. ]+)\]")
            .Select(match => match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(number => double.Parse(number, CultureInfo.InvariantCulture))
                .ToArray())
            .Select(box => (Math.Abs(box[2] - box[0]), Math.Abs(box[3] - box[1])))
            .ToList();

    [Fact]
    public void A_small_group_without_a_clip_opens_a_layer_of_its_size()
    {
        // The items are in a box of 10 x 10 pt; the layer may be a few points wider for the soft edges, not of the size of the page.
        var page = Page(new GroupItem(null, 0, 0, 0, 128, [
            Fill(40, 40, 10, 10, Black),
            new LineItem(F(41), F(45), F(49), F(45), F(2), Red),
            Stroked(Polyline(42, 42, 48, 48), 1),
            new GroupItem(F(42), F(42), F(6), F(6), 255, [Fill(0, 0, 100, 100, Blue)]),
        ]));

        var box = Assert.Single(FormBoxes(Pdf(page)));

        Assert.InRange(box.Width, 10, 16);
        Assert.InRange(box.Height, 10, 16);
    }

    // ---- dashed lines ---------------------------------------------------------------------------------------------------------

    // The pixels of the row are black from each start to each end and white elsewhere.
    private static void AssertRow(SKBitmap raster, int y, params (int From, int To)[] dashes)
    {
        var expected = string.Concat(Enumerable.Range(0, Side).Select(x => dashes.Any(dash => x >= dash.From && x < dash.To) ? '#' : '.'));
        char Mark(int x) => Pixel(raster, x, y) == (0, 0, 0) ? '#' : Pixel(raster, x, y) == White ? '.' : '?';
        var actual = string.Concat(Enumerable.Range(0, Side).Select(Mark));
        OrdinalAssert.Equal([expected], [actual]);
    }

    [Fact]
    public void A_dashed_line_has_the_dashes_of_the_item()
    {
        // 4 pt thick, dashes of 12 pt and gaps of 8 pt, from x = 10 to 77: the dashes start at the first end and the last one is cut.
        var line = new LineItem(F(10), F(50), F(77), F(50), F(4), Black, F(12), F(8));

        using var raster = Raster(Page(line));

        foreach (var row in new[] { 48, 49, 50, 51 })
        {
            AssertRow(raster, row, (10, 22), (30, 42), (50, 62), (70, 77));
        }

        AssertRow(raster, 47);
        AssertRow(raster, 52);
        using var backwards = Raster(Page(line with { X1Fixed = F(77), X2Fixed = F(10) }));
        AssertRow(backwards, 50, (65, 77), (45, 57), (25, 37), (10, 17));
    }

    [Fact]
    public void A_dashed_line_is_at_the_same_places_in_the_pdf_and_the_picture()
    {
        // Dashes of 2.5 pt and gaps of 1.5 pt from x = 10.25 to 30: the dashes are at 10.25 + 4n, the last from 26.25 to 28.75.
        var page = Page(new LineItem(F(10.25), F(50), F(30), F(50), F(4), Black, F(2.5), F(1.5)));

        var subpaths = PaintedPaths(Pdf(page)).SelectMany(path => path).ToList();

        var spans = subpaths
            .Select(subpath => subpath.GetBoundingRectangle()!.Value)
            .Select(box => (Math.Round(box.Left, 2), Math.Round(box.Right, 2), Math.Round(box.Bottom, 2), Math.Round(box.Top, 2)))
            .ToList();
        var dashes = Enumerable.Range(0, 5).Select(n => (10.25 + (4 * n), 12.75 + (4 * n), 48.0, 52.0));
        Assert.Equal(dashes, spans);
        using var raster = Raster(page);
        for (var x = 0; x < Side; x++)
        {
            // The part of the pixel that the dashes cover.
            var covered = Enumerable.Range(0, 5).Sum(n => Math.Max(0, Math.Min(x + 1, 12.75 + (4 * n)) - Math.Max(x, 10.25 + (4 * n))));
            Assert.InRange(Pixel(raster, x, 50).R, (255 * (1 - covered)) - 8, (255 * (1 - covered)) + 8);
        }
    }

    [Theory]
    [InlineData(50.0, 10.25, 50.0, 30.25)]
    [InlineData(10.0, 10.0, 70.0, 90.0)] // a 3-4-5 triangle: 100 pt long
    public void A_dashed_line_up_or_across_is_at_the_same_places_in_the_pdf_and_the_picture(double x1, double y1, double x2, double y2)
    {
        // Dashes of 6 pt and gaps of 4 pt from the first end, 4 pt thick.
        var page = Page(new LineItem(F(x1), F(y1), F(x2), F(y2), F(4), Black, F(6), F(4)));
        var length = Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((y2 - y1) * (y2 - y1)));
        var (dx, dy) = ((x2 - x1) / length, (y2 - y1) / length);

        var boxes = PaintedPaths(Pdf(page)).SelectMany(path => path).Select(subpath => subpath.GetBoundingRectangle()!.Value).ToList();

        var count = (int)Math.Ceiling(length / 10);
        Assert.Equal(count, boxes.Count);
        using var raster = Raster(page);
        for (var i = 0; i < count; i++)
        {
            // The middle of the dash, in the page and in PDF, whose y goes up.
            var middle = (10 * i) + (Math.Min(6, length - (10 * i)) / 2);
            var (x, y) = (x1 + (dx * middle), y1 + (dy * middle));
            Assert.InRange((boxes[i].Left + boxes[i].Right) / 2, x - 0.05, x + 0.05);
            Assert.InRange(Side - ((boxes[i].Bottom + boxes[i].Top) / 2), y - 0.05, y + 0.05);
            Assert.InRange(Pixel(raster, (int)x, (int)y).R, 0, 8);
        }

        for (var i = 0; i < count - 1; i++)
        {
            var gap = (10 * i) + 8;
            Assert.InRange(Pixel(raster, (int)(x1 + (dx * gap)), (int)(y1 + (dy * gap))).R, 247, 255);
        }
    }

    [Fact]
    public void A_dashed_line_of_no_length_draws_nothing()
    {
        using var raster = Raster(Page(new LineItem(F(20), F(20), F(20), F(20), F(4), Black, F(6), F(4))));

        Assert.All(raster.Pixels, color => Assert.Equal(SKColors.White, color));
    }

    // ---- pictures with an alpha ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_picture_with_an_alpha_is_faded_and_is_in_the_file_once(bool grey)
    {
        var picture = TestImages.Load(TestImages.Png(4, 4, (_, _) => (0, 0, 0, 255)));
        var page = Page(
            new ImageItem(picture, F(10), F(10), F(40), F(40), grey, Alpha: 128),
            new ImageItem(picture, F(55), F(10), F(40), F(40), grey));

        using var raster = Raster(page);
        var pdf = Encoding.Latin1.GetString(Pdf(page));

        Assert.InRange(Pixel(raster, 30, 30).R, 126, 128);
        Assert.Equal((0, 0, 0), Pixel(raster, 75, 30));
        Assert.Contains("/ca .5", pdf, StringComparison.Ordinal);
        Assert.Equal(pdf.IndexOf("/Subtype /Image", StringComparison.Ordinal), pdf.LastIndexOf("/Subtype /Image", StringComparison.Ordinal));
    }

    // ---- links -------------------------------------------------------------------------------------------------------------

    private const string Address = "https://example.com/shelf?b=%C3%A7&n=(1)";

    private static LinkItem Link() => new(F(10), F(20), F(60), F(30), Address);

    [Fact]
    public void A_link_draws_nothing_in_a_picture()
    {
        var page = Page(Link());

        using var raster = Raster(page);

        Assert.All(raster.Pixels, color => Assert.Equal(SKColors.White, color));
    }

    [Fact]
    public async Task A_link_is_an_area_of_the_pdf_that_has_the_address()
    {
        using var whole = new MemoryStream();
        SkiaPdfWriter.Write([Page(Link())], whole);
        using var paged = new MemoryStream();
        await SkiaPdfWriter.WriteAsync([Page(Link())], paged, CancellationToken.None, progress: null);

        foreach (var pdf in new[] { whole.ToArray(), paged.ToArray() })
        {
            using var read = PdfDocument.Open(pdf);
            var link = Assert.Single(read.GetPage(1).GetHyperlinks());
            OrdinalAssert.Equal([Address], [link.Uri]);
            Assert.Equal(
                (10.0, 50.0, 70.0, 80.0),
                (Math.Round(link.Bounds.Left, 2), Math.Round(link.Bounds.Bottom, 2),
                    Math.Round(link.Bounds.Right, 2), Math.Round(link.Bounds.Top, 2)));
        }
    }

    [Fact]
    public void A_link_is_drawn_only_when_links_are_asked_for()
    {
        var page = Page(Link());
        using var typefaces = new SkiaTypefaceCache([page], subset: false);

        byte[] Draw(bool links)
        {
            using var stream = new MemoryStream();
            using (var document = SKDocument.CreatePdf(stream, SKDocumentPdfMetadata.Default))
            {
                var canvas = document.BeginPage(Side, Side);
                SkiaDisplayListRenderer.Draw(canvas, page, typefaces, PartOrder.Text, links: links);
                document.EndPage();
                document.Close();
            }

            return stream.ToArray();
        }

        Assert.DoesNotContain("/URI", Encoding.Latin1.GetString(Draw(links: false)), StringComparison.Ordinal);
        Assert.Contains("/URI", Encoding.Latin1.GetString(Draw(links: true)), StringComparison.Ordinal);
    }

    // ---- the PDF as poppler sees it --------------------------------------------------------------------------------------------

    [RequiresPopplerFact]
    public void The_pdf_rasterized_by_poppler_has_the_colours_of_the_page_image()
    {
        var picture = TestImages.Load(TestImages.Png(4, 4, (_, _) => (0, 0, 0, 255)));
        var page = Page(
            new PathItem(Box(5, 5, 35, 35), Red, EvenOdd: false, Blue, new PathStroke(F(4), StrokeCap.Butt, StrokeJoin.Miter, 4, [], 0)),
            new GroupItem(null, 0, 0, 0, 128, [Fill(40, 5, 30, 30, Red), Fill(55, 20, 30, 30, Blue)]),
            new GroupItem(F(5), F(45), F(20), F(20), 255, [Fill(0, 40, 50, 40, Black)]),
            new LineItem(F(10), F(75), F(90), F(75), F(6), Black, F(10), F(10)),
            new ImageItem(picture, F(40), F(80), F(20), F(15), Grayscale: false, Alpha: 128));

        using var raster = Raster(page);
        using var poppler = PopplerRaster(Pdf(page));

        var at = new[]
        {
            (20, 20), (5, 20), (38, 20), (45, 10), (60, 25), (75, 45), (10, 50), (30, 50), (15, 75), (25, 75), (35, 75), (50, 87), (65, 87),
        };
        foreach (var (x, y) in at)
        {
            var (expected, actual) = (Pixel(raster, x, y), Pixel(poppler, x, y));
            Assert.True(
                Math.Abs(expected.R - actual.R) <= 3 && Math.Abs(expected.G - actual.G) <= 3 && Math.Abs(expected.B - actual.B) <= 3,
                $"at ({x}, {y}): {actual} in the PDF and {expected} in the page image");
        }
    }

    // The first page of the file as poppler draws it at 72 dpi.
    private static SKBitmap PopplerRaster(byte[] pdf)
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-path-{Guid.NewGuid():N}");
        File.WriteAllBytes(path + ".pdf", pdf);
        try
        {
            var start = new ProcessStartInfo("pdftoppm") { UseShellExecute = false };
            foreach (var argument in new[] { "-png", "-r", "72", "-singlefile", path + ".pdf", path })
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start)!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
            return SKBitmap.Decode(path + ".png") ?? throw new InvalidOperationException("The image of poppler could not be decoded.");
        }
        finally
        {
            File.Delete(path + ".pdf");
            File.Delete(path + ".png");
        }
    }

    private sealed record StrangeItem : DisplayItem;
}
