using System.Globalization;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// The items of the display list that are not text, rectangle, line or picture: the path, the group and the link, and the dash of a line and the
/// alpha of a picture. What they hold, what they refuse to be made of, and the text that the dump of the display list writes for them. The
/// expected text is written out here by hand.
/// </summary>
public class PathItemTests
{
    private static readonly Color Red = Color.FromHex("#FF0000");
    private static readonly Color HalfBlue = Color.FromRgb(0, 0, 255, 128);

    private static PathShape Shape(PathVerb[] verbs, params int[] points) => new(verbs, points);

    private static PathShape Segment() => Shape([PathVerb.Move, PathVerb.Line], 0, 0, -64, 64);

    private static string[] Lines(params DisplayItem[] items) =>
        DisplayListWriter.Write([new DisplayList(6400, 3200, items)]).Split('\n');

    [Fact]
    public void The_text_of_each_new_item_is_as_documented()
    {
        var picture = TestImages.Load(TestImages.FourColours(8, 4));
        var sha = Convert.ToHexString(picture.Sha256).ToLowerInvariant();
        var curve = Shape([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Close], 64, 128, 640, 128, 700, 200, 700, 300, 640, 320);
        var items = new DisplayItem[]
        {
            new PathItem(curve, Red, EvenOdd: false, HalfBlue, new PathStroke(96, StrokeCap.Round, StrokeJoin.Bevel, 4.5, [128, 64], -32)),
            new PathItem(Segment(), Color.Transparent, EvenOdd: true, Color.Transparent, Stroke: null),
            new PathItem(Segment(), Color.Transparent, EvenOdd: false, Red, new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, [], 0)),
            new PathItem(Segment(), Color.Transparent, EvenOdd: false, Red, new PathStroke(64, StrokeCap.Square, StrokeJoin.Round, 1, [0, 64], 7)),
            new GroupItem(64, 128, 640, 320, 128, [
                new RectItem(1, 2, 3, 4, Red, Color.Transparent, 0),
                new GroupItem(null, 0, 0, 0, 255, [new LineItem(0, 0, 640, 0, 64, Red, DashFixed: 384, GapFixed: 256)]),
            ]),
            new LinkItem(64, 128, 640, 320, "https://example.com/?q=\"a\""),
            new ImageItem(picture, 64, 128, 640, 320, Grayscale: true, Alpha: 128),
        };
        var expected = new[]
        {
            "display-list v1",
            "page 1 width=6400 height=3200",
            "path fill=#FF0000FF rule=nonzero stroke=#0000FF80 width=96 cap=round join=bevel miter=4.5 dashes=[128,64] offset=-32 "
                + "d=\"M 64 128 L 640 128 C 700 200 700 300 640 320 Z\"",
            "path fill=#00000000 rule=evenodd stroke=#00000000 d=\"M 0 0 L -64 64\"",
            "path fill=#00000000 rule=nonzero stroke=#FF0000FF width=64 cap=butt join=miter miter=4 dashes=[] offset=0 d=\"M 0 0 L -64 64\"",
            "path fill=#00000000 rule=nonzero stroke=#FF0000FF width=64 cap=square join=round miter=1 dashes=[0,64] offset=7 d=\"M 0 0 L -64 64\"",
            "group clip=64,128,640,320 alpha=128",
            "rect x=1 y=2 width=3 height=4 fill=#FF0000FF stroke=#00000000 strokeWidth=0",
            "group alpha=255",
            "line x1=0 y1=0 x2=640 y2=0 thickness=64 color=#FF0000FF dash=384 gap=256",
            "end",
            "end",
            "link x=64 y=128 width=640 height=320 uri=\"https://example.com/?q=\\\"a\\\"\"",
            $"image x=64 y=128 width=640 height=320 pixels=8x4 gray=1 sha256={sha} alpha=128",
            string.Empty,
        };

        // With the culture that writes a comma for the decimal point and has another dotless i: no number is written with the rules of a culture.
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
            OrdinalAssert.Equal(expected, Lines(items));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void A_solid_line_and_an_opaque_picture_are_written_as_before()
    {
        var picture = TestImages.Load(TestImages.FourColours(8, 4));
        var sha = Convert.ToHexString(picture.Sha256).ToLowerInvariant();
        var line = new LineItem(0, 0, 640, 0, 64, Red);
        var image = new ImageItem(picture, 1, 2, 3, 4, Grayscale: false);

        Assert.Equal((0, 0, (byte)255), (line.DashFixed, line.GapFixed, image.Alpha));
        OrdinalAssert.Equal(
            [
                "display-list v1",
                "page 1 width=6400 height=3200",
                "line x1=0 y1=0 x2=640 y2=0 thickness=64 color=#FF0000FF",
                $"image x=1 y=2 width=3 height=4 pixels=8x4 gray=0 sha256={sha}",
                string.Empty,
            ],
            Lines(line, image));
    }

    [Fact]
    public void The_golden_files_of_before_are_the_same()
    {
        using var fonts = TestFonts.Collection();
        foreach (var (fileName, document) in new[]
        {
            ("display-list-sample-v1.txt", SampleDocument.Build(fonts)),
            ("display-list-pictures-v1.txt", PictureSample.Build(fonts).Document),
        })
        {
            var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(document.BuildDisplayLists()));

            // The golden files of the reports are compared in ReportOutputTests; they are written by the same writer.
            Assert.True(File.ReadAllBytes(Golden.OutputPath(fileName)).AsSpan().SequenceEqual(actual), fileName);
        }
    }

    [Fact]
    public void A_path_shape_has_the_points_that_its_verbs_take()
    {
        // A move and a line take one point each, a cubic curve three and a close none: a point is an x and a y.
        var shape = Shape([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Close, PathVerb.Move], 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);

        Assert.Equal(5, shape.Verbs.Count);
        Assert.Equal(12, shape.Points.Count);
    }

    // The verbs are given by their numbers: a test method is public and the enum of the verbs is not.
    [Theory]
    [InlineData(new int[0], new int[0])]
    [InlineData(new[] { 1 }, new[] { 0, 0 })]
    [InlineData(new[] { 3 }, new int[0])]
    [InlineData(new[] { 0 }, new int[0])]
    [InlineData(new[] { 0 }, new[] { 0 })]
    [InlineData(new[] { 0 }, new[] { 0, 0, 0 })]
    [InlineData(new[] { 0 }, new[] { 0, 0, 0, 0 })]
    [InlineData(new[] { 0, 2 }, new[] { 0, 0, 1, 1, 2, 2 })]
    [InlineData(new[] { 0, 3 }, new[] { 0, 0, 1, 1 })]
    [InlineData(new[] { 0, 4 }, new[] { 0, 0 })]
    public void A_path_shape_that_does_not_fit_its_verbs_is_refused(int[] verbs, int[] points)
    {
        Assert.Throws<ArgumentException>(() => new PathShape(verbs.Select(verb => (PathVerb)verb).ToArray(), points));
    }

    [Fact]
    public void A_path_shape_and_the_dashes_of_a_stroke_are_not_null()
    {
        Assert.Throws<ArgumentNullException>(() => new PathShape(null!, []));
        Assert.Throws<ArgumentNullException>(() => new PathShape([PathVerb.Move], null!));
        Assert.Throws<ArgumentNullException>(() => new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, null!, 0));
    }

    [Theory]
    [InlineData(new[] { 64 })]
    [InlineData(new[] { 64, 64, 64 })]
    [InlineData(new[] { 64, -1 })]
    [InlineData(new[] { -64, 128 })]
    [InlineData(new[] { 0, 0 })]
    [InlineData(new[] { 0, 0, 0, 0 })]
    public void The_dashes_of_a_stroke_that_have_no_pattern_are_refused(int[] dashes)
    {
        Assert.Throws<ArgumentException>(() => new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, dashes, 0));
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 64, 32 })]
    [InlineData(new[] { 0, 64 })]
    [InlineData(new[] { 64, 0 })]
    [InlineData(new[] { 0, 0, 0, 1 })]
    [InlineData(new[] { int.MaxValue, int.MaxValue })]
    public void The_dashes_of_a_stroke_may_be_none_or_pairs_of_which_one_is_above_zero(int[] dashes)
    {
        Assert.Equal(dashes, new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, dashes, 0).DashesFixed);
    }

    [Fact]
    public void The_items_of_the_groups_are_walked_with_their_group_in_the_order_in_which_they_are_drawn()
    {
        var first = new RectItem(0, 0, 1, 1, Red, Color.Transparent, 0);
        var inner = new RectItem(0, 0, 2, 2, Red, Color.Transparent, 0);
        var deepest = new RectItem(0, 0, 3, 3, Red, Color.Transparent, 0);
        var last = new RectItem(0, 0, 4, 4, Red, Color.Transparent, 0);
        var deep = new GroupItem(null, 0, 0, 0, 255, [deepest]);
        var group = new GroupItem(null, 0, 0, 0, 255, [inner, deep]);

        var walked = DisplayItemTree.All([first, group, last]).ToList();

        Assert.Equal(new DisplayItem[] { first, group, inner, deep, deepest, last }, walked, ReferenceEqualityComparer.Instance);
    }
}
