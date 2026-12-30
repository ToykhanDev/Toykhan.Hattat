using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// A drawing that is put on a page. The page of most tests is 200 x 200 pt without a margin and the box 100 x 100 pt at its corner, so that a unit of
/// a drawing of 100 x 100 is 64 units of 1/64 pt and the expected numbers can be worked out by hand.
/// </summary>
public class SvgPageTests
{
    private const string Square = "width=\"100\" height=\"100\" viewBox=\"0 0 100 100\"";
    private const string Wide = "width=\"200\" height=\"100\" viewBox=\"0 0 200 100\"";
    private const string Full = "<rect width=\"200\" height=\"100\" fill=\"#FF0000\"/>";

    private static DocumentImage Load(string content, string root = Square, SvgOptions? options = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg xmlns=\"{SvgTrees.Namespace}\" {root}>{content}</svg>"));
        return DocumentImage.LoadSvg(stream, options);
    }

    private static ImageBox Box(DocumentImage image, double width = 100, double height = 100) =>
        new() { Width = Length.Pt(width), Height = Length.Pt(height), Image = image };

    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    private static Document Placed(FontCollection fonts, ImageBox box, double margin = 0)
    {
        var document = NewDocument(fonts);
        document.AddPage(new PageSize(Length.Pt(200), Length.Pt(200)), Length.Pt(margin)).AddImage(box);
        return document;
    }

    // The lines of the display list of the page after those of the header and of the page.
    private static string[] Lines(Document document)
    {
        var lines = DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n');
        return lines[2..^1];
    }

    private static string[] Lines(ImageBox box, double margin = 0)
    {
        using var fonts = TestFonts.Collection();
        return Lines(Placed(fonts, box, margin));
    }

    private static string Filled(string d, string fill = "#FF0000FF", string rule = "nonzero") =>
        $"path fill={fill} rule={rule} stroke=#00000000 d=\"{d}\"";

    private static string Rect(long left, long top, long right, long bottom, string fill = "#FF0000FF") =>
        Filled(string.Create(CultureInfo.InvariantCulture, $"M {left} {top} L {right} {top} L {right} {bottom} L {left} {bottom} Z"), fill);

    private static byte[] Pdf(Document document)
    {
        using var stream = new MemoryStream();
        document.SavePdf(stream);
        return stream.ToArray();
    }

    // ---- loading ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("width=\"120mm\" height=\"25.4mm\"", 454, 96)]
    [InlineData("width=\"25.4mm\" height=\"1in\"", 96, 96)]
    [InlineData("width=\"0.2\" height=\"10.01\"", 1, 11)]
    [InlineData("viewBox=\"0 0 50.2 20\"", 51, 20)]
    [InlineData("", 300, 150)]
    [InlineData("width=\"0\" height=\"10\"", 1, 10)]
    public void The_pixels_of_a_drawing_are_its_size_in_CSS_pixels_taken_up(string root, int width, int height)
    {
        var image = Load("<rect width=\"1\" height=\"1\"/>", root);

        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));
        Assert.Equal(ImageFormat.Svg, image.Format);
    }

    [Fact]
    public void A_drawing_is_read_from_a_stream_that_cannot_seek_and_is_not_closed()
    {
        using var stream = new ShortReads(Encoding.UTF8.GetBytes($"<svg xmlns=\"{SvgTrees.Namespace}\" width=\"3\" height=\"2\"/>"));

        var image = DocumentImage.LoadSvg(stream);

        Assert.Equal((3, 2), (image.PixelWidth, image.PixelHeight));
        Assert.False(stream.Closed);
    }

    [Fact]
    public void The_stream_is_not_read_past_one_byte_more_than_the_largest_size()
    {
        using var stream = new ShortReads(new byte[10_000]);

        var failure = Assert.Throws<HattatImageException>(() => DocumentImage.LoadSvg(stream, new SvgOptions { MaxBytes = 100 }));

        Assert.Contains("larger than 100 bytes", failure.Message, StringComparison.Ordinal);
        Assert.Equal(101, stream.Taken);
    }

    [Fact]
    public void What_cannot_be_loaded_is_refused_with_its_exception()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentImage.LoadSvg(null!));

        using var unread = new ShortReads(new byte[10]);
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentImage.LoadSvg(unread, new SvgOptions { MaxBytes = 0 }));
        Assert.Equal(0, unread.Taken);

        using var png = new MemoryStream(TestImages.FourColours(4, 4));
        Assert.Throws<HattatImageException>(() => DocumentImage.LoadSvg(png));
        using var empty = new MemoryStream();
        Assert.Throws<HattatImageException>(() => DocumentImage.LoadSvg(empty));
        using var failing = new ShortReads(new byte[10]) { Fail = true };
        Assert.Throws<IOException>(() => DocumentImage.LoadSvg(failing));
    }

    [Fact]
    public void Load_refuses_an_SVG_and_names_LoadSvg()
    {
        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(TestImages.Svg()));

        Assert.Contains("SVG", failure.Message, StringComparison.Ordinal);
        Assert.Contains("DocumentImage.LoadSvg", failure.Message, StringComparison.Ordinal);
        Assert.Contains("PNG, JPEG and WebP", failure.Message, StringComparison.Ordinal);
    }

    // ---- the numbers ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_rectangle_is_placed_in_whole_units_with_the_margin_of_the_page()
    {
        // The box is 200 x 200 pt at (10, 20) of the content area of a page with a margin of 5 pt: a unit of the drawing is 128 units, and the corner
        // of the drawing is at (15, 25) pt = (960, 1600).
        var image = Load("<rect x=\"10\" y=\"20\" width=\"30\" height=\"40\" fill=\"#FF0000\"/>");
        var box = new ImageBox { X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(200), Height = Length.Pt(200), Image = image };

        OrdinalAssert.Equal([Rect(2240, 4160, 6080, 9280)], Lines(box, margin: 5));
    }

    [Fact]
    public void A_quarter_of_a_circle_is_one_curve_with_whole_points()
    {
        // From (100, 50) to (50, 100) around (50, 50): the control points are 50 x 0.5522847... = 27.6142... from the ends, and 77.6142... x 64 is
        // 4967.3.
        var image = Load("<path d=\"M100 50A50 50 0 0 1 50 100\" fill=\"#FF0000\"/>");

        OrdinalAssert.Equal([Filled("M 6400 3200 C 6400 4967 4967 6400 3200 6400")], Lines(Box(image)));
    }

    [Fact]
    public void The_view_box_may_start_anywhere_and_the_transforms_of_the_file_are_in_the_points()
    {
        var image = Load(
            "<rect x=\"10\" y=\"20\" width=\"10\" height=\"10\" fill=\"#FF0000\"/>"
            + "<rect width=\"5\" height=\"5\" fill=\"#FF0000\" transform=\"translate(20 30) scale(2)\"/>",
            "width=\"100\" height=\"100\" viewBox=\"10 20 100 100\"");

        OrdinalAssert.Equal([Rect(0, 0, 640, 640), Rect(640, 640, 1280, 1280)], Lines(Box(image)));
    }

    [Fact]
    public void A_stroke_its_dashes_and_their_offset_are_scaled_as_the_points_are()
    {
        var image = Load(
            "<path d=\"M10 10H90\" fill=\"none\" stroke=\"#000000\" stroke-width=\"2\" stroke-dasharray=\"4 2\" stroke-dashoffset=\"-1\" "
            + "stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-miterlimit=\"7\"/>");

        OrdinalAssert.Equal(
            [
                "path fill=#00000000 rule=nonzero stroke=#000000FF width=256 cap=round join=bevel miter=7 dashes=[512,256] offset=-128 "
                + "d=\"M 1280 1280 L 11520 1280\"",
            ],
            Lines(Box(image, 200, 200)));
    }

    [Fact]
    public void A_line_and_a_dash_that_would_round_to_nothing_are_one_unit()
    {
        var image = Load(
            "<path d=\"M10 10H90\" fill=\"none\" stroke=\"#000000\" stroke-width=\"0.001\" stroke-dasharray=\"0.001 2 0 2\"/>");

        OrdinalAssert.Equal(
            [
                "path fill=#00000000 rule=nonzero stroke=#000000FF width=1 cap=butt join=miter miter=4 dashes=[1,128,0,128] offset=0 "
                + "d=\"M 640 640 L 5760 640\"",
            ],
            Lines(Box(image)));
    }

    [Fact]
    public void Dashes_and_offsets_that_no_number_holds_stop_at_the_largest_and_are_drawn()
    {
        var image = Load(
            "<path d=\"M10 10H90\" fill=\"none\" stroke=\"#000000\" stroke-dasharray=\"1e308 1e308\" stroke-dashoffset=\"-1e308\"/>");
        using var fonts = TestFonts.Collection();
        var document = Placed(fonts, Box(image));

        var line = Assert.Single(Lines(document));

        Assert.Contains("dashes=[2147483647,2147483647] offset=-2147483648", line, StringComparison.Ordinal);
        Assert.NotEmpty(document.RenderPage(0, 72));
        Assert.NotEmpty(Pdf(document));
    }

    [Fact]
    public void A_point_that_no_number_holds_drops_its_shape_and_one_that_is_too_large_stops_at_the_largest()
    {
        // A view box of 10^-300 units makes the scale 10^303: the rectangle of 10^10 units goes to infinity and is left out, the other stays.
        var tiny = Load(
            "<rect width=\"1e10\" height=\"1e10\"/><rect width=\"1e-300\" height=\"1e-300\" fill=\"#FF0000\"/>",
            "width=\"100\" height=\"100\" viewBox=\"0 0 1e-300 1e-300\"");

        OrdinalAssert.Equal([Rect(0, 0, 6400, 6400)], Lines(Box(tiny)));

        var far = Load("<rect x=\"-1e12\" y=\"10\" width=\"2e12\" height=\"10\" fill=\"#FF0000\"/>");

        OrdinalAssert.Equal(
            ["group clip=0,0,6400,6400 alpha=255", Rect(int.MinValue, 640, int.MaxValue, 1280), "end"],
            Lines(Box(far)));
    }

    // ---- how it fits its box ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(ImageAlign.TopLeft, 0)]
    [InlineData(ImageAlign.Center, 1600)]
    [InlineData(ImageAlign.BottomRight, 3200)]
    public void Contain_keeps_the_proportions_of_the_drawing_and_the_alignment_places_it(ImageAlign align, int top)
    {
        var box = Box(Load(Full, Wide)) with { Align = align };

        OrdinalAssert.Equal([Rect(0, top, 6400, top + 3200)], Lines(box));
    }

    [Theory]
    [InlineData(ImageAlign.TopLeft, 0)]
    [InlineData(ImageAlign.Center, -3200)]
    [InlineData(ImageAlign.BottomRight, -6400)]
    public void Cover_fills_the_box_and_cuts_off_what_is_beyond_it(ImageAlign align, int left)
    {
        var box = Box(Load(Full, Wide)) with { Fit = ImageFit.Cover, Align = align };

        OrdinalAssert.Equal(["group clip=0,0,6400,6400 alpha=255", Rect(left, 0, left + 12800, 6400), "end"], Lines(box));
    }

    [Fact]
    public void Cover_writes_no_group_when_nothing_reaches_beyond_the_box()
    {
        OrdinalAssert.Equal(
            [Rect(2560, 640, 3840, 1920)],
            Lines(Box(Load("<rect x=\"90\" y=\"10\" width=\"20\" height=\"20\" fill=\"#FF0000\"/>", Wide)) with { Fit = ImageFit.Cover }));
        OrdinalAssert.Equal(
            [Rect(0, 0, 6400, 6400)],
            Lines(Box(Load("<rect width=\"100\" height=\"100\" fill=\"#FF0000\"/>")) with { Fit = ImageFit.Cover }));
    }

    [Theory]
    [InlineData("xMidYMid meet")]
    [InlineData("xMinYMin meet")]
    [InlineData("none")]
    public void Stretch_is_the_box_whatever_the_file_says_of_its_proportions(string aspect)
    {
        var box = Box(Load(Full, $"{Wide} preserveAspectRatio=\"{aspect}\"")) with { Fit = ImageFit.Stretch, Align = ImageAlign.TopLeft };

        OrdinalAssert.Equal([Rect(0, 0, 6400, 6400)], Lines(box));
    }

    [Theory]
    [InlineData("none", 0, 0, 6400, 6400)]
    [InlineData("xMinYMin meet", 0, 0, 6400, 3200)]
    [InlineData("xMidYMid", 0, 1600, 6400, 4800)]
    [InlineData("xMaxYMax meet", 0, 3200, 6400, 6400)]
    public void The_view_box_is_put_in_the_size_of_the_drawing_by_preserveAspectRatio(string aspect, int left, int top, int right, int bottom)
    {
        // The drawing is square and its view box twice as wide as high.
        var image = Load(Full, $"width=\"100\" height=\"100\" viewBox=\"0 0 200 100\" preserveAspectRatio=\"{aspect}\"");

        OrdinalAssert.Equal([Rect(left, top, right, bottom)], Lines(Box(image)));
    }

    [Theory]
    [InlineData("xMinYMid slice", 0)]
    [InlineData("xMidYMid slice", -3200)]
    [InlineData("xMaxYMid slice", -6400)]
    public void A_slice_fills_the_size_of_the_drawing_and_is_cut_off_there(string aspect, int left)
    {
        var image = Load(Full, $"width=\"100\" height=\"100\" viewBox=\"0 0 200 100\" preserveAspectRatio=\"{aspect}\"");

        OrdinalAssert.Equal(["group clip=0,0,6400,6400 alpha=255", Rect(left, 0, left + 12800, 6400), "end"], Lines(Box(image)));
    }

    [Fact]
    public void What_is_outside_the_view_box_but_inside_the_drawing_is_seen()
    {
        // With meet the drawing has room above and below its view box, which is not cut off there.
        var image = Load(
            "<rect y=\"-20\" width=\"10\" height=\"10\" fill=\"#FF0000\"/>",
            "width=\"100\" height=\"100\" viewBox=\"0 0 100 50\"");

        OrdinalAssert.Equal([Rect(0, 320, 640, 960)], Lines(Box(image)));
    }

    [Fact]
    public void A_stroke_that_reaches_beyond_the_drawing_is_cut_off()
    {
        var inside = Load("<rect x=\"10\" y=\"10\" width=\"80\" height=\"80\" fill=\"none\" stroke=\"#000000\" stroke-width=\"2\"/>");
        var outside = Load("<rect x=\"0\" y=\"10\" width=\"80\" height=\"80\" fill=\"none\" stroke=\"#000000\" stroke-width=\"2\"/>");

        Assert.StartsWith("path ", Assert.Single(Lines(Box(inside))), StringComparison.Ordinal);
        var lines = Lines(Box(outside));
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("group clip=0,0,6400,6400 alpha=255", lines[0], StringComparison.Ordinal);
    }

    // ---- opacity and grey ------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_opacity_of_a_group_of_the_file_is_a_group()
    {
        var image = Load(
            "<g opacity=\"0.5\"><rect width=\"10\" height=\"10\" fill=\"#FF0000\"/><rect width=\"20\" height=\"20\" fill=\"#FF0000\"/></g>");

        OrdinalAssert.Equal(["group alpha=128", Rect(0, 0, 640, 640), Rect(0, 0, 1280, 1280), "end"], Lines(Box(image)));
    }

    [Fact]
    public void The_opacity_of_the_box_fades_the_drawing_as_one_group_with_the_cut()
    {
        var image = Load(Full, Wide);

        OrdinalAssert.Equal(
            ["group alpha=128", Rect(0, 1600, 6400, 4800), "end"],
            Lines(Box(image) with { Opacity = 0.5 }));
        OrdinalAssert.Equal(
            ["group clip=0,0,6400,6400 alpha=128", Rect(-3200, 0, 9600, 6400), "end"],
            Lines(Box(image) with { Opacity = 0.5, Fit = ImageFit.Cover }));
    }

    [Fact]
    public void The_opacity_of_the_file_and_that_of_the_box_are_one_group()
    {
        // 128 of 255 parts of 128 of 255 parts are 64.
        var image = Load("<rect width=\"10\" height=\"10\" fill=\"#FF0000\"/>", $"{Square} opacity=\"0.5\"");

        OrdinalAssert.Equal(["group alpha=64", Rect(0, 0, 640, 640), "end"], Lines(Box(image) with { Opacity = 0.5 }));
    }

    [Fact]
    public void Grayscale_turns_every_paint_grey_and_keeps_its_alpha()
    {
        var image = Load("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"#FF0000\" stroke=\"#00FF00\" stroke-opacity=\"0.5\"/>");

        var line = Assert.Single(Lines(Box(image) with { Grayscale = true }));

        Assert.StartsWith("path fill=#363636FF rule=nonzero stroke=#B6B6B680 ", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ImageAlign.TopLeft, 0, 0)]
    [InlineData(ImageAlign.Top, 1, 0)]
    [InlineData(ImageAlign.TopRight, 2, 0)]
    [InlineData(ImageAlign.Left, 0, 1)]
    [InlineData(ImageAlign.Center, 1, 1)]
    [InlineData(ImageAlign.Right, 2, 1)]
    [InlineData(ImageAlign.BottomLeft, 0, 2)]
    [InlineData(ImageAlign.Bottom, 1, 2)]
    [InlineData(ImageAlign.BottomRight, 2, 2)]
    public void Each_alignment_places_a_drawing_along_both_directions(ImageAlign align, int shareX, int shareY)
    {
        var wide = Load(Full, Wide);
        var tall = Load("<rect width=\"100\" height=\"200\" fill=\"#FF0000\"/>", "width=\"100\" height=\"200\"");
        const string clip = "group clip=0,0,6400,6400 alpha=255";

        // Contain leaves half of the box over along one direction.
        OrdinalAssert.Equal([Rect(0, 1600 * shareY, 6400, 3200 + (1600 * shareY))], Lines(Box(wide) with { Align = align }));
        OrdinalAssert.Equal([Rect(1600 * shareX, 0, 3200 + (1600 * shareX), 6400)], Lines(Box(tall) with { Align = align }));

        // Cover has as much of the drawing over as the box is wide or high.
        var (x, y) = (-3200 * shareX, -3200 * shareY);
        OrdinalAssert.Equal([clip, Rect(x, 0, x + 12800, 6400), "end"], Lines(Box(wide) with { Align = align, Fit = ImageFit.Cover }));
        OrdinalAssert.Equal([clip, Rect(0, y, 6400, y + 12800), "end"], Lines(Box(tall) with { Align = align, Fit = ImageFit.Cover }));
    }

    [Theory]
    [InlineData("xMinYMax", 0, 3200)]
    [InlineData("xMaxYMin", 0, 0)]
    public void The_view_box_stands_where_each_of_its_two_alignments_says(string align, int left, int top)
    {
        var image = Load(Full, $"width=\"100\" height=\"100\" viewBox=\"0 0 200 100\" preserveAspectRatio=\"{align}\"");

        OrdinalAssert.Equal([Rect(left, top, left + 6400, top + 3200)], Lines(Box(image)));
    }

    // Only the point of a miter corner, or only the square end of a slanted line, is beyond the drawing: without it nothing is cut off.
    [Theory]
    [InlineData("<path d=\"M20 80L50 4L80 80\" fill=\"none\" stroke=\"#000000\" stroke-width=\"6\"/>")]
    [InlineData("<path d=\"M6 6L50 50\" stroke=\"#000000\" stroke-width=\"10\" stroke-linecap=\"square\" stroke-linejoin=\"round\"/>")]
    public void A_point_or_a_square_end_of_a_stroke_beyond_the_drawing_is_cut_off(string content)
    {
        var lines = Lines(Box(Load(content)));

        OrdinalAssert.Equal(["group clip=0,0,6400,6400 alpha=255"], lines[..1]);
    }

    [Theory]
    [InlineData("M30 50h0", "M 1920 3200 L 1921 3200")]
    [InlineData("M30 50z", "M 1920 3200 L 1921 3200")]
    [InlineData("M30 50l.001 0", "M 1920 3200 L 1921 3200")]
    [InlineData("M30 50C30 50 30 50 30 50", "M 1920 3200 L 1921 3200")]
    [InlineData("M30 50h0M70 50z", "M 1920 3200 L 1921 3200 M 4480 3200 L 4481 3200")]
    [InlineData("M30 50h0M40 50h9", "M 1920 3200 L 1921 3200 M 2560 3200 L 3136 3200")]
    public void A_line_of_no_length_with_square_ends_has_a_length_of_one_unit_so_that_a_PDF_draws_it(string d, string expected)
    {
        var image = Load($"<path d=\"{d}\" fill=\"none\" stroke=\"#000000\" stroke-width=\"4\" stroke-linecap=\"square\"/>");

        var line = Assert.Single(Lines(Box(image)));

        Assert.EndsWith($" d=\"{expected}\"", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("round")]
    [InlineData("butt")]
    public void A_line_of_no_length_with_other_ends_stays_as_it_is(string cap)
    {
        var image = Load($"<path d=\"M30 50z\" stroke=\"#000000\" stroke-width=\"4\" stroke-linecap=\"{cap}\" fill=\"none\"/>");

        Assert.EndsWith(" d=\"M 1920 3200 Z\"", Assert.Single(Lines(Box(image))), StringComparison.Ordinal);
    }

    // A dashed line of no length has no dash to paint in a picture either, so that it is not given a length.
    [Fact]
    public void A_dashed_line_of_no_length_with_square_ends_stays_as_it_is()
    {
        var image = Load(
            "<path d=\"M30 50h0M70 50z\" fill=\"none\" stroke=\"#000000\" stroke-width=\"20\" stroke-linecap=\"square\" stroke-linejoin=\"round\" "
            + "stroke-dasharray=\"5 5\"/>");

        var line = Assert.Single(Lines(Box(image)));

        Assert.EndsWith(" d=\"M 1920 3200 L 1920 3200 M 4480 3200 Z\"", line, StringComparison.Ordinal);
    }

    // ---- what is not put on the page -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("<rect width=\"10\" height=\"10\" transform=\"scale(0)\"/>", Square)]
    [InlineData("<g transform=\"matrix(1 0 0 0 0 0)\"><rect width=\"10\" height=\"10\"/></g>", Square)]
    [InlineData("<g opacity=\"0\"><rect width=\"10\" height=\"10\"/></g>", Square)]
    [InlineData("<g opacity=\"0.5\"><rect width=\"10\" height=\"10\" visibility=\"hidden\"/></g>", Square)]
    [InlineData("<rect width=\"10\" height=\"10\" fill=\"none\"/>", Square)]
    [InlineData("<rect width=\"10\" height=\"10\"/>", "width=\"100\" height=\"100\" viewBox=\"0 0 0 100\"")]
    [InlineData("<rect width=\"10\" height=\"10\"/>", $"{Square} opacity=\"0\"")]
    [InlineData("<g opacity=\"0.5\"><rect x=\"300\" width=\"10\" height=\"10\"/></g>", Square)]
    [InlineData("<rect x=\"-20\" width=\"10\" height=\"10\"/>", Square)]
    public void A_drawing_that_shows_nothing_adds_nothing_and_no_empty_group(string content, string root)
    {
        var image = Load(content, root);

        Assert.Empty(Lines(Box(image) with { Opacity = 0.5 }));
        Assert.Empty(Lines(Box(image)));
    }

    [Fact]
    public void A_group_whose_parts_are_all_beyond_the_drawing_is_left_out_of_the_others()
    {
        var image = Load(
            "<rect width=\"10\" height=\"10\" fill=\"#FF0000\"/><g opacity=\"0.5\"><rect y=\"200\" width=\"10\" height=\"10\"/></g>");

        OrdinalAssert.Equal([Rect(0, 0, 640, 640)], Lines(Box(image)));
    }

    // As a picture of pixels, a drawing is never less than one unit wide or high, however thin its proportions make it in the box.
    [Theory]
    [InlineData("7000", "1", ImageAlign.Center, 0, 3200, 6400, 3201)]
    [InlineData("7000", "1", ImageAlign.TopLeft, 0, 0, 6400, 1)]
    [InlineData("7000", "1", ImageAlign.BottomRight, 0, 6399, 6400, 6400)]
    [InlineData("1", "7000", ImageAlign.Center, 3200, 0, 3201, 6400)]
    [InlineData("1e9", "1", ImageAlign.Center, 0, 3200, 6400, 3201)]
    [InlineData("1", "1e9", ImageAlign.BottomRight, 6399, 0, 6400, 6400)]
    public void A_drawing_is_at_least_one_unit_wide_and_high(
        string width, string height, ImageAlign align, int left, int top, int right, int bottom)
    {
        var image = Load(
            $"<rect width=\"{width}\" height=\"{height}\" fill=\"#FF0000\"/>", $"width=\"{width}\" height=\"{height}\"");

        OrdinalAssert.Equal([Rect(left, top, right, bottom)], Lines(Box(image) with { Align = align }));
    }

    // The proportions are kept in the size that the drawing has in the box before it is made a unit high or wide; only that side is then stretched
    // to the unit. The line of the view box of 100 x 100 is then a unit long at most, and not as long as the drawing is wide.
    [Theory]
    [InlineData("6400", "1", "xMidYMid", "M 3200 3200 L 3201 3200")]
    [InlineData("6401", "1", "xMidYMid", "M 3200 3200 L 3200 3200")]
    [InlineData("6401", "1", "xMinYMin", "M 0 3200 L 1 3200")]
    [InlineData("6401", "1", "xMaxYMax", "M 6399 3200 L 6400 3200")]
    [InlineData("1", "6401", "xMidYMid", "M 3200 3200 L 3201 3200")]
    public void The_proportions_are_kept_in_a_drawing_thinner_than_a_unit(string width, string height, string align, string line)
    {
        var image = Load(
            "<path d=\"M0 50H100\" fill=\"none\" stroke=\"#FF0000\" stroke-width=\"2\"/>",
            $"width=\"{width}\" height=\"{height}\" viewBox=\"0 0 100 100\" preserveAspectRatio=\"{align} meet\"");
        using var fonts = TestFonts.Collection();

        var document = Placed(fonts, Box(image));

        var path = Assert.Single(Lines(document), item => item.StartsWith("path", StringComparison.Ordinal));
        Assert.Contains(line, path, StringComparison.Ordinal);
        Assert.Empty(document.Warnings);
    }

    // Sliced, the view box fills the width, and reaches below the drawing by as much as the drawing is made higher than its proportions say.
    [Fact]
    public void A_sliced_drawing_thinner_than_a_unit_is_stretched_to_the_unit_with_its_view_box()
    {
        var image = Load(Full, "width=\"100000\" height=\"1\" viewBox=\"0 0 100 100\" preserveAspectRatio=\"xMinYMin slice\"");

        var path = Assert.Single(Lines(Box(image)), item => item.StartsWith("path", StringComparison.Ordinal));

        Assert.Contains("M 0 3200 L 12800 3200 L 12800 103200", path, StringComparison.Ordinal);
    }

    [Fact]
    public void A_box_that_cannot_be_seen_adds_no_drawing_and_still_its_warnings()
    {
        var image = Load("<text>a</text><rect width=\"10\" height=\"10\"/>");
        using var fonts = TestFonts.Collection();

        var document = Placed(fonts, Box(image) with { Opacity = 0.001 });

        Assert.Empty(Lines(document));
        Assert.Equal(image.Warnings, document.Warnings);
    }

    // ---- the warnings -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_warnings_of_a_drawing_go_to_the_document_when_it_is_put_on_a_page()
    {
        var image = Load("<text>a shelf</text>");
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        var warning = Assert.Single(image.Warnings);
        Assert.Equal(HattatWarningKind.SvgFeatureNotSupported, warning.Kind);
        Assert.Empty(document.Warnings);

        // A drawing that shows nothing reports what it left out too.
        page.AddImage(Box(image));
        page.AddImage(Box(image));

        Assert.Equal([warning], document.Warnings);
        Assert.Empty(TestImages.Load(TestImages.FourColours(4, 4)).Warnings);
    }

    [Fact]
    public void A_stroke_that_the_box_stretches_unevenly_is_reported_once()
    {
        var stroked = Load("<rect x=\"20\" y=\"20\" width=\"10\" height=\"10\" stroke=\"#000000\"/>", Wide);
        var filled = Load(Full, Wide);
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        page.AddImage(Box(stroked));
        page.AddImage(Box(stroked, 200, 100) with { Fit = ImageFit.Stretch });
        page.AddImage(Box(filled) with { Fit = ImageFit.Stretch });
        Assert.Empty(document.Warnings);

        page.AddImage(Box(stroked) with { Fit = ImageFit.Stretch });
        page.AddImage(Box(stroked) with { Fit = ImageFit.Stretch });

        var warning = Assert.Single(document.Warnings);
        Assert.Contains("stroke in a skewed or unevenly scaled shape", warning.Message, StringComparison.Ordinal);
        Assert.Empty(stroked.Warnings);
    }

    // The box is a unit lower than the drawing is high for its width, so that the two widths of a line differ by a hundredth of its width.
    [Theory]
    [InlineData(99, false)]
    [InlineData(101, true)]
    public void A_stroke_is_reported_as_uneven_when_its_two_widths_differ_by_a_unit(int strokeWidth, bool reported)
    {
        var image = Load($"<path d=\"M20 20H30\" stroke=\"#000000\" stroke-width=\"{strokeWidth}\"/>");
        using var fonts = TestFonts.Collection();

        var document = Placed(fonts, Box(image, 100, 100 - (1.0 / 64)) with { Fit = ImageFit.Stretch });

        Assert.Equal(reported ? 1 : 0, document.Warnings.Count);
    }

    // The height of a box that is worked out from the pixels of a drawing is rounded to a unit, which stretches it a little.
    [Fact]
    public void A_box_of_the_proportions_of_a_drawing_reports_no_uneven_stroke_when_it_is_stretched()
    {
        var image = Load(
            "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" stroke=\"#000000\" stroke-width=\"2\"/>",
            "width=\"120\" height=\"41\" viewBox=\"0 0 120 41\"");
        using var fonts = TestFonts.Collection();
        var box = Box(image, 100, 100.0 * image.PixelHeight / image.PixelWidth) with { Fit = ImageFit.Stretch };

        var document = Placed(fonts, box);

        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void A_stroke_that_the_box_stretches_unevenly_has_the_root_of_the_scales_as_its_factor()
    {
        // The scales are 64 and 16 units for a unit of the drawing: the width of the line is 2 x 32.
        var image = Load("<path d=\"M20 20H30\" stroke=\"#000000\" stroke-width=\"2\"/>");

        var line = Assert.Single(Lines(Box(image, 100, 25) with { Fit = ImageFit.Stretch }));

        Assert.Contains(" width=64 ", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Too_many_dashes_in_a_box_are_refused_and_nothing_is_added()
    {
        // 5,000 dashes and gaps in the units of the file; in this box the line is 1,000 times longer against its pattern.
        var image = Load(
            "<text>a</text><path d=\"M0 1H1\" stroke=\"#000000\" stroke-width=\"0.00001\" stroke-dasharray=\"0.0001\"/>",
            "width=\"100\" height=\"100\" viewBox=\"0 0 1 1000000\" preserveAspectRatio=\"none\"");
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));

        var failure = Assert.Throws<HattatImageException>(() => page.AddImage(Box(image, 10_000, 10_000)));

        Assert.Contains("dashes", failure.Message, StringComparison.Ordinal);
        Assert.Empty(document.BuildDisplayLists()[0].Items);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void A_drawing_with_nearly_as_many_dashes_as_are_read_is_put_in_a_box_of_its_proportions()
    {
        // 99,998 dashes and gaps, and a dash that is 1.49 units in the box and so is rounded down to 1.
        var image = Load("<path d=\"M0 50H49999\" stroke=\"#000000\" stroke-dasharray=\"0.5\"/>", "viewBox=\"0 0 49999 49999\"");

        Assert.NotEmpty(Lines(Box(image, 49999 * 2.98 / 64, 49999 * 2.98 / 64)));
    }

    // 1,500 of the 1,500 that are read; on an A4 page in a box of the width of the page, the same is counted in the box.
    private const string DeepDashes =
        "<path d=\"M0 500H1000\" stroke=\"#000000\" stroke-width=\"900\" stroke-dasharray=\"0.61\"/>";

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void Dashes_that_lie_over_each_other_are_counted_again_in_the_box(int scale, bool placed)
    {
        var image = Load(DeepDashes, "viewBox=\"0 0 1000 1000\"");
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(0));
        var box = Box(image, PageSize.A4.Width.Points * scale, PageSize.A4.Width.Points * scale);

        if (!placed)
        {
            var failure = Assert.Throws<HattatImageException>(() => page.AddImage(box));
            Assert.Contains("too many dashes", failure.Message, StringComparison.Ordinal);
            Assert.Empty(document.BuildDisplayLists()[0].Items);
            return;
        }

        page.AddImage(box);
        Assert.NotEmpty(document.BuildDisplayLists()[0].Items);
    }

    // Short wide lines are counted by their width in the box too: in a box three times as wide they are too many.
    [Theory]
    [InlineData(3, "0.0263", 1, true)]
    [InlineData(3, "0.0263", 3, false)]
    [InlineData(79, "0.1", 1, true)]
    [InlineData(79, "0.1", 3, false)]
    public void The_dashes_of_short_wide_lines_are_counted_by_their_width_in_the_box(int lines, string dashes, int scale, bool placed)
    {
        var image = Load(SvgSample.WideDashes(lines, 900, "butt", dashes, 14), "viewBox=\"0 0 1000 1000\"");
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(0));
        var box = Box(image, PageSize.A4.Width.Points * scale, PageSize.A4.Width.Points * scale);

        if (!placed)
        {
            var failure = Assert.Throws<HattatImageException>(() => page.AddImage(box));
            Assert.Contains("too many dashes", failure.Message, StringComparison.Ordinal);
            return;
        }

        page.AddImage(box);
        Assert.NotEmpty(document.BuildDisplayLists()[0].Items);
    }

    // Below the overlap that is counted as nothing, the dashes of wide lines are counted as well: 39 lines with flat ends or 9 with round ones are
    // read, and in a box three times as wide they are too many.
    [Theory]
    [InlineData("butt", 39, 900, "3.55", 1, true)]
    [InlineData("butt", 39, 900, "3.55", 3, false)]
    [InlineData("round", 9, 900, "3.55", 1, true)]
    [InlineData("round", 9, 900, "3.55", 3, false)]
    // At the limit of the reader; in units the dashes are rounded down (15.24 to 15, 30.48 to 30), which puts the cost above that limit.
    [InlineData("butt", 40, 200, "0.8", 1, true)]
    [InlineData("round", 10, 100, "0.4", 1, true)]
    // The same beyond the overlap that the reader counts as nothing (127.9 patterns within the width, 132 in units), and at the limit of the
    // dashes over each other (1,488 in the file, 1,525 in units).
    [InlineData("butt", 39, 104, "0.4066", 1, true)]
    [InlineData("butt", 1, 800, "0.5378", 1, true)]
    public void The_dashes_of_all_wide_lines_are_counted_again_in_the_box(
        string cap, int lines, int width, string dashes, int scale, bool placed)
    {
        var image = Load(SvgSample.WideDashes(lines, width, cap, dashes), "viewBox=\"0 0 1000 1000\"");
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(0));
        var box = Box(image, PageSize.A4.Width.Points * scale, PageSize.A4.Width.Points * scale);

        if (!placed)
        {
            var failure = Assert.Throws<HattatImageException>(() => page.AddImage(box));
            Assert.Contains("too many dashes", failure.Message, StringComparison.Ordinal);
            return;
        }

        page.AddImage(box);
        Assert.NotEmpty(document.BuildDisplayLists()[0].Items);
    }

    // ---- the outputs ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_drawing_is_in_the_pdf_as_paths_and_not_as_an_image()
    {
        using var fonts = TestFonts.Collection();
        var (document, _) = SvgSample.Build(fonts);

        var lists = document.BuildDisplayLists();
        var pdf = Encoding.Latin1.GetString(Pdf(document));

        Assert.DoesNotContain(DisplayItemTree.All(lists[0].Items), item => item is ImageItem);
        Assert.NotEmpty(DisplayItemTree.All(lists[0].Items).OfType<PathItem>());
        Assert.DoesNotContain("/Subtype /Image", pdf, StringComparison.Ordinal);

        // The pictures of the drawing library are made from the pictures of the items only, so a drawing is not decoded as one.
        using var images = new SkiaImageCache(lists);
    }

    [Fact]
    public void A_drawing_is_drawn_where_it_is_placed_and_not_outside_its_box()
    {
        var box = Box(Load(Full, Wide)) with { Fit = ImageFit.Cover, X = Length.Pt(50), Y = Length.Pt(50) };
        using var fonts = TestFonts.Collection();

        using var bitmap = SKBitmap.Decode(Placed(fonts, box).RenderPage(0, 72));

        Assert.Equal(SKColors.Red, bitmap.GetPixel(100, 100));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(51, 149));
        Assert.Equal(SKColors.White, bitmap.GetPixel(48, 100));
        Assert.Equal(SKColors.White, bitmap.GetPixel(151, 100));
    }

    [Fact]
    public void A_drawing_is_written_again_on_every_page_that_has_it()
    {
        // What it costs: unlike a picture, the paths of a drawing are in the content of each page.
        var logo = SvgSample.Load();
        using var fonts = TestFonts.Collection();
        int Size(int pages, bool drawn)
        {
            var document = NewDocument(fonts);
            for (var i = 0; i < pages; i++)
            {
                var page = document.AddPage(PageSize.A5, Length.Mm(10));
                if (drawn)
                {
                    page.AddImage(Box(logo));
                }
            }

            return Pdf(document).Length;
        }

        var perPage = (Size(11, drawn: true) - Size(11, drawn: false) - (Size(1, drawn: true) - Size(1, drawn: false))) / 10;

        Assert.InRange(perPage, 300, 5_000);
    }

    [Fact]
    public void One_drawing_may_be_put_on_pages_on_many_threads()
    {
        var logo = SvgSample.Load();
        using var fonts = TestFonts.Collection();
        var expected = DisplayListWriter.Write(Placed(fonts, Box(logo)).BuildDisplayLists());
        var results = new string[8];

        ConcurrentWork.Run(results.Length, worker => results[worker] = DisplayListWriter.Write(Placed(fonts, Box(logo)).BuildDisplayLists()));

        OrdinalAssert.Equal(Enumerable.Repeat(expected, results.Length), results);
    }

    // ---- the golden files -------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_drawings_sample_display_list_matches_golden_on_every_platform()
    {
        const string fileName = "display-list-svg-v1.txt";
        using var fonts = TestFonts.Collection();
        var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(SvgSample.Build(fonts).Document.BuildDisplayLists()));
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), actual);
            Golden.FailAfterUpdate(fileName);
        }

        var expected = File.ReadAllBytes(Golden.OutputPath(fileName));
        OrdinalAssert.Equal(Encoding.UTF8.GetString(expected).Split('\n'), Encoding.UTF8.GetString(actual).Split('\n'));
    }

    [Fact]
    public void The_drawings_sample_has_what_the_golden_files_are_meant_to_lock()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = SvgSample.Build(fonts);

        var items = DisplayItemTree.All(document.BuildDisplayLists()[0].Items).ToList();

        Assert.Equal(4, regions.Count);
        Assert.Contains(items, item => item is GroupItem { ClipXFixed: not null });
        Assert.Contains(items, item => item is GroupItem { Alpha: 153, ClipXFixed: null }); // the faded grey one
        Assert.Contains(items, item => item is PathItem { Stroke.DashesFixed.Count: > 0 });
        Assert.Contains(items, item => item is PathItem { EvenOdd: true });
        var warning = Assert.Single(document.Warnings); // the stretched one has lines
        Assert.Contains("unevenly scaled", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_of_drawings_matches_its_golden_image()
    {
        const double Dpi = 96;
        const string name = "page-svg-1.png";
        using var fonts = TestFonts.Collection();
        var (document, regions) = SvgSample.Build(fonts);
        var image = document.RenderPage(0, Dpi);
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(name), image);
            Golden.FailAfterUpdate(name);
        }

        var system = GoldenImages.Current;
        Assert.True(
            system is not null,
            $"No limits are set for golden images on this system ({RuntimeInformation.OSDescription}, "
            + $"{RuntimeInformation.ProcessArchitecture}): add it to GoldenImages.Classify.");

        var golden = File.ReadAllBytes(Golden.OutputPath(name));
        var measurements = new List<ImageMeasurement>();
        foreach (var region in regions)
        {
            var (x, y, width, height) = region.Pixels(Dpi);
            measurements.Add(GoldenImages.Measure(region.Name, image, golden, x, y, width, height));
        }

        measurements.Add(GoldenImages.MeasurePage("page 1 of drawings", image, golden));

        var failure = GoldenImages.Judge(system.Value, measurements);
        Assert.True(failure is null, failure);
    }

    [Fact]
    public void The_golden_image_of_the_drawings_has_the_size_of_the_page_at_96_dpi()
    {
        using var bitmap = SKBitmap.Decode(File.ReadAllBytes(Golden.OutputPath("page-svg-1.png")));

        Assert.Equal(
            ((int)Math.Ceiling(PageSize.A5.Width.Points * 96 / 72), (int)Math.Ceiling(PageSize.A5.Height.Points * 96 / 72)),
            (bitmap.Width, bitmap.Height));
    }

    // A stream that cannot seek, gives a few bytes at a time and counts them.
    private sealed class ShortReads(byte[] bytes) : Stream
    {
        public int Taken { get; private set; }

        public bool Closed { get; private set; }

        public bool Fail { get; init; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (Fail)
            {
                throw new IOException("The connection was closed.");
            }

            var length = Math.Min(Math.Min(count, 7), bytes.Length - Taken);
            Array.Copy(bytes, Taken, buffer, offset, length);
            Taken += length;
            return length;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }
}

/// <summary>How the time to put a drawing on a page grows with the drawing.</summary>
[Collection(LinearTime.CollectionName)]
public class SvgPageTimeTests
{
    // Shapes of some 100 bytes each, filled and stroked, so that 10,000 of them are about 1 MB.
    private static byte[] Drawing(int shapes)
    {
        var text = new StringBuilder($"<svg xmlns=\"{SvgTrees.Namespace}\" viewBox=\"0 0 1000 1000\">");
        for (var i = 0; i < shapes; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"<path d=\"M{i % 990} {i / 990}l8 0l0 8l-8 0z\" fill=\"#336699\" stroke=\"#000000\"/>");
        }

        return Encoding.UTF8.GetBytes(text.Append("</svg>").ToString());
    }

    // The worst wide dashed lines that are still read: what is read is drawn in seconds, into a PDF file and into a picture of 300 dpi.
    [Theory]
    [InlineData(1, 900, "butt", "0.61")]
    [InlineData(1, 900, "round", "0.61")]
    [InlineData(1, 100, "butt", "0.07")]
    [InlineData(1, 20, "butt", "0.021")]
    [InlineData(39, 900, "butt", "3.55")]
    [InlineData(9, 900, "round", "3.55")]
    [InlineData(40, 200, "butt", "0.8")]
    [InlineData(10, 100, "round", "0.4")]
    public void A_drawing_at_the_limit_of_its_dashes_is_saved_and_drawn_in_time(int lines, int width, string cap, string dashes) =>
        SaveAndDraw(SvgSample.WideDashes(lines, width, cap, dashes));

    // The same for short wide lines, each dash of which is painted over the whole width.
    [Theory]
    [InlineData(3, "butt", "0.0263")]
    [InlineData(3, "round", "0.0263")]
    [InlineData(79, "butt", "0.1")]
    [InlineData(19, "round", "0.1")]
    public void Short_wide_lines_at_the_limit_of_their_dashes_are_saved_and_drawn_in_time(int lines, string cap, string dashes) =>
        SaveAndDraw(SvgSample.WideDashes(lines, 900, cap, dashes, 14));

    // The longest of these takes 2 s here. On macOS x64 under load the usual limit of the guard leaves too little room for saving and drawing in
    // one call.
    private static readonly TimeSpan SaveAndDrawLimit = TimeSpan.FromMinutes(2);

    private static void SaveAndDraw(string shapes)
    {
        var file = $"<svg xmlns=\"{SvgTrees.Namespace}\" viewBox=\"0 0 1000 1000\">{shapes}</svg>";
        using var fonts = TestFonts.Collection();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(file));
        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(PageSize.A4, Length.Pt(0)).AddImage(
            new ImageBox { Width = PageSize.A4.Width, Height = PageSize.A4.Width, Image = DocumentImage.LoadSvg(stream) });

        var drawn = HangGuard.Run(
            "wide dashes",
            () =>
            {
                using var pdf = new MemoryStream();
                document.SavePdf(pdf);
                return document.RenderPage(0, 300).Length;
            },
            SaveAndDrawLimit);

        Assert.True(drawn > 0);
    }

    [Fact]
    public void An_SVG_of_a_megabyte_is_loaded_and_placed_in_time_that_grows_as_it_does()
    {
        using var fonts = TestFonts.Collection();
        Assert.InRange(Drawing(16_000).Length, 900_000, 1_500_000);

        var result = LinearTime.AssertLinear(
            "a drawing that is loaded and put on a page",
            16_000,
            Drawing,
            bytes =>
            {
                using var stream = new MemoryStream(bytes);
                var document = new Document(new DocumentOptions { Fonts = fonts });
                document.AddPage(PageSize.A4, Length.Pt(10)).AddImage(
                    new ImageBox { Width = Length.Pt(500), Height = Length.Pt(500), Image = DocumentImage.LoadSvg(stream) });
                return DisplayItemTree.All(document.BuildDisplayLists()[0].Items).OfType<PathItem>().Count();
            });

        Assert.Equal(16_000, result.Large);
    }
}
