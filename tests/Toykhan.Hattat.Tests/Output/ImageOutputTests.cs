using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// The page image of a document: its size from the size of the page and the dpi, the checks of what is asked for, the colours and the shapes
/// that are drawn, and the pages of the sample document against the golden images.
/// </summary>
public class ImageOutputTests
{
    private static readonly Color Navy = Color.FromHex("#1F3A5F");

    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    // The size, the bit depth and the colour type that the PNG header (the IHDR chunk, which comes first) says.
    private static (int Width, int Height, int BitDepth, int ColorType) Header(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }), "the PNG signature");
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)), png[24], png[25]);
    }

    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");

    private static (int R, int G, int B, int A) Pixel(SKBitmap bitmap, int x, int y)
    {
        var color = bitmap.GetPixel(x, y);
        return (color.Red, color.Green, color.Blue, color.Alpha);
    }

    private static (int Width, int Height) SizeOf(byte[] png)
    {
        var header = Header(png);
        return (header.Width, header.Height);
    }

    // ---- size ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Render_page_size_follows_dpi()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Mm(10));
        var (widthPt, heightPt) = (PageSize.A4.Width.Points, PageSize.A4.Height.Points);

        static (int, int) Expected(double widthPt, double heightPt, double dpi) => ((int)Math.Ceiling(widthPt * dpi / 72), (int)Math.Ceiling(heightPt * dpi / 72));

        Assert.Equal((596, 842), Expected(widthPt, heightPt, 72)); // the rule, for a page that is 595.28 x 841.89 pt: not 595 x 841
        foreach (var dpi in new[] { 1.0, 72, 96, 100.5, 127, 144, 254, 300 })
        {
            var png = document.RenderPage(0, dpi);
            var (width, height, _, _) = Header(png);
            Assert.Equal(Expected(widthPt, heightPt, dpi), (width, height));
        }

        // The image of twice the dpi is twice as big, to the pixel that the rule adds.
        var (w72, h72, _, _) = Header(document.RenderPage(0, 72));
        var (w144, h144, _, _) = Header(document.RenderPage(0, 144));
        Assert.Equal((int)Math.Ceiling(widthPt * 2), w144);
        Assert.Equal((int)Math.Ceiling(heightPt * 2), h144);
        Assert.InRange(w144, (2 * w72) - 1, 2 * w72);
        Assert.InRange(h144, (2 * h72) - 1, 2 * h72);
    }

    [Fact]
    public void Images_of_A4_and_A5_have_no_extra_pixel_where_the_page_is_a_whole_number_of_pixels()
    {
        // 210 x 297 mm at 127, 254 and 508 dpi is 5, 10 and 20 pixels to the millimetre: 1050 x 1485, 2100 x 2970 and 4200 x 5940 pixels, worked
        // out by hand, and the rule (taken up to a whole pixel) adds nothing to a whole number. The size of the page in whole 1/64 of a point,
        // which the display list has, is 0.006 pt wider than the page and would give one pixel more each way. A5 is 148 x 210 mm: 1480 x 2100
        // pixels at 254 dpi (the length of 148 mm, taken as a number with a fraction, is what the next test is about).
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Mm(10));
        document.AddPage(PageSize.A5, Length.Mm(10));

        Assert.Equal((1050, 1485), SizeOf(document.RenderPage(0, 127)));
        Assert.Equal((2100, 2970), SizeOf(document.RenderPage(0, 254)));
        Assert.Equal((4200, 5940), SkiaImageRenderer.PixelSize(document.Pages[0].Size, 508)); // 25 megapixels: the size alone, no image
        Assert.Equal((1480, 2100), SizeOf(document.RenderPage(1, 254)));
    }

    [Fact]
    public void The_pixel_size_of_an_A_series_page_is_the_exact_one_at_every_whole_dpi()
    {
        // A page of whole millimetres at a dpi that makes a whole number of pixels of it (148 mm at 127 dpi is 740 pixels) is not given one more. The
        // length of such a page is a number with a fraction (148 mm is 419.52755905511814 pt), and what is made of it can come out a few parts in
        // 10^12 above the whole number. The expected sizes are worked out with decimal numbers, which hold the millimetres and 25.4 without an error.
        foreach (var (widthMm, heightMm) in new[] { (297m, 420m), (210m, 297m), (148m, 210m) })
        {
            var size = new PageSize(Length.Mm((double)widthMm), Length.Mm((double)heightMm));
            for (var dpi = 1; dpi <= 2400; dpi++)
            {
                var expected = ((int)Math.Ceiling(widthMm * dpi / 25.4m), (int)Math.Ceiling(heightMm * dpi / 25.4m));
                if ((long)expected.Item1 * expected.Item2 > 100_000_000)
                {
                    continue; // more than 100 megapixels is refused (see the test of that)
                }

                var actual = SkiaImageRenderer.PixelSize(size, dpi);
                Assert.True(actual == expected, $"{widthMm} x {heightMm} mm at {dpi} dpi: {actual} where {expected} is the size");
            }
        }
    }

    [Fact]
    public void A_page_of_whole_points_is_not_given_an_extra_pixel()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(new PageSize(Length.Pt(100), Length.Pt(50)), Length.Zero);

        Assert.Equal((100, 50), SizeOf(document.RenderPage(0, 72)));
        Assert.Equal((200, 100), SizeOf(document.RenderPage(0, 144)));
        Assert.Equal((134, 67), SizeOf(document.RenderPage(0, 96))); // 133.33 and 66.67
        Assert.Equal((2, 1), SizeOf(document.RenderPage(0, 1))); // 1.39 and 0.69
    }

    [Fact]
    public void The_largest_dpi_of_a_small_page_is_allowed()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(new PageSize(Length.Pt(10), Length.Pt(5)), Length.Zero);

        var (width, height, _, _) = Header(document.RenderPage(0, 2400));

        Assert.Equal(((int)Math.Ceiling(10 * 2400 / 72.0), (int)Math.Ceiling(5 * 2400 / 72.0)), (width, height)); // 334 x 167
    }

    [Fact]
    public void Png_is_8_bit_RGBA_with_a_white_page()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(new PageSize(Length.Pt(40), Length.Pt(30)), Length.Zero);

        var png = document.RenderPage(0, 72);

        var (width, height, bitDepth, colorType) = Header(png);
        Assert.Equal((8, 6), (bitDepth, colorType)); // colour type 6: red, green, blue and alpha
        using var bitmap = Decode(png);
        Assert.Equal((40, 30), (width, height));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal((255, 255, 255, 255), Pixel(bitmap, x, y));
            }
        }
    }

    [Fact]
    public void The_image_is_the_same_bytes_each_time_and_to_a_stream_as_to_an_array()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        var first = document.RenderPage(0, 96);

        Assert.Equal(first, document.RenderPage(0, 96));
        using var stream = new MemoryStream();
        document.RenderPage(0, stream, 96);
        Assert.Equal(first, stream.ToArray()); // to a stream: the same bytes as the array
        Assert.Equal(first, SampleDocument.Build(fonts).RenderPage(0, 96));
    }

    [Fact]
    public void Saving_and_rendering_do_not_change_the_document()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var before = DisplayListWriter.Write(document.BuildDisplayLists());

        document.RenderPage(0, 96);
        document.RenderPage(1, 144);

        Assert.Equal(before, DisplayListWriter.Write(document.BuildDisplayLists()));
        Assert.Empty(document.Warnings);
    }

    // ---- arguments -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Render_rejects_bad_arguments()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4.Landscape(), Length.Mm(10));
        document.AddPage(PageSize.A5, Length.Mm(10));
        using var stream = new MemoryStream();

        foreach (var dpi in new[] { 0, -1, double.NaN, 2401, 0.999, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.Epsilon })
        {
            Assert.Equal("dpi", Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, dpi)).ParamName);
            Assert.Equal("dpi", Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, stream, dpi)).ParamName);
        }

        foreach (var index in new[] { -1, document.Pages.Count, int.MinValue, int.MaxValue })
        {
            Assert.Equal("pageIndex", Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(index)).ParamName);
            Assert.Equal("pageIndex", Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(index, stream)).ParamName);
        }

        Assert.Throws<ArgumentNullException>(() => document.RenderPage(0, null!));
        using var readOnly = new MemoryStream(new byte[4], writable: false);
        Assert.Throws<ArgumentException>(() => document.RenderPage(0, readOnly));
        Assert.Equal(0, stream.Length); // none of them wrote anything
        Assert.Throws<ArgumentOutOfRangeException>(() => NewDocument(fonts).RenderPage(0)); // a document without pages has no page 0
    }

    [Fact]
    public void An_image_of_more_than_100_megapixels_is_rejected_with_the_dpi_that_would_be_allowed()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4.Landscape(), Length.Mm(10));
        var (widthPt, heightPt) = (PageSize.A4.Landscape().Width.Points, PageSize.A4.Landscape().Height.Points);

        // The highest whole dpi at which the image is no more than 100 megapixels, looked for here from above, not worked out as the code does.
        var highest = 2400;
        while ((long)Math.Ceiling(widthPt * highest / 72) * (long)Math.Ceiling(heightPt * highest / 72) > 100_000_000)
        {
            highest--;
        }

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, 2400));

        Assert.Equal("dpi", exception.ParamName);
        Assert.Contains($"highest dpi for this page is {highest}", exception.Message, StringComparison.Ordinal);
        Assert.InRange(highest, 900, 1100); // about 1017
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, highest + 1)); // and one more is too many
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, new MemoryStream(), highest + 1));

        // The size that is allowed is allowed, and the first that is not, is not (the sizes are worked out and no image is made).
        var size = document.Pages[0].Size;
        var allowed = SkiaImageRenderer.PixelSize(size, highest);
        Assert.True((long)allowed.Width * allowed.Height <= 100_000_000);
        Assert.Equal(highest, SkiaImageRenderer.HighestDpi(size));
    }

    [Fact]
    public void The_size_of_an_image_of_the_largest_page_does_not_overflow()
    {
        // 14400 pt at 2400 dpi is 480,000 pixels a side: the product is more than an int holds.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(new PageSize(Length.Pt(14400), Length.Pt(14400)), Length.Zero);
        var size = document.Pages[0].Size;

        Assert.Throws<ArgumentOutOfRangeException>(() => SkiaImageRenderer.PixelSize(size, 2400));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, 2400));
        Assert.Equal((200, 200), SkiaImageRenderer.PixelSize(size, 1)); // 14400 / 72 pixels a side at 1 dpi

        // 100 megapixels on 14400 pt: 10,000 pixels a side, which is 50 dpi; at 51 dpi it is 10,200.
        Assert.Equal(50, SkiaImageRenderer.HighestDpi(size));
        Assert.Equal((10_000, 10_000), SkiaImageRenderer.PixelSize(size, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkiaImageRenderer.PixelSize(size, 51));
    }

    [Fact]
    public void A_document_whose_fonts_are_disposed_cannot_be_rendered()
    {
        var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.RenderPage(0));
    }

    // ---- what is drawn -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Colors_and_shapes_are_drawn()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(100), Length.Pt(100)), Length.Zero);
        page.AddLine(Length.Pt(10), Length.Pt(20), Length.Pt(90), Length.Pt(20), Length.Pt(10), Navy); // 10 pt thick: the rows 15 to 24
        page.AddRectangle(new Rectangle { X = Length.Pt(10), Y = Length.Pt(40), Width = Length.Pt(40), Height = Length.Pt(20), Fill = SampleDocument.LightGrey, Stroke = Color.FromHex("#B8B8B8"), StrokeWidth = Length.Pt(2) });
        page.AddRectangle(new Rectangle { X = Length.Pt(60), Y = Length.Pt(40), Width = Length.Pt(30), Height = Length.Pt(20), Fill = Color.FromRgb(255, 0, 0, 128) });
        page.AddRectangle(new Rectangle { X = Length.Pt(10), Y = Length.Pt(70), Width = Length.Pt(30), Height = Length.Pt(20), Stroke = Color.FromHex("#0000FF"), StrokeWidth = Length.Pt(4) });

        using var bitmap = Decode(document.RenderPage(0, 72)); // one pixel for one point

        // The line: the middle of it is the colour of the line, and the ends are flat.
        Assert.Equal((0x1F, 0x3A, 0x5F, 255), Pixel(bitmap, 50, 20));
        Assert.Equal((0x1F, 0x3A, 0x5F, 255), Pixel(bitmap, 10, 15));
        Assert.Equal((0x1F, 0x3A, 0x5F, 255), Pixel(bitmap, 89, 24));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 9, 20));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 90, 20));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 50, 14));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 50, 25));

        // The grey rectangle: grey inside, with an outline of 2 pt inside its edge.
        Assert.Equal((0xF2, 0xF2, 0xF2, 255), Pixel(bitmap, 30, 50));
        Assert.Equal((0xB8, 0xB8, 0xB8, 255), Pixel(bitmap, 10, 50));
        Assert.Equal((0xB8, 0xB8, 0xB8, 255), Pixel(bitmap, 11, 50));
        Assert.Equal((0xF2, 0xF2, 0xF2, 255), Pixel(bitmap, 12, 50));
        Assert.Equal((0xB8, 0xB8, 0xB8, 255), Pixel(bitmap, 30, 40));
        Assert.Equal((0xB8, 0xB8, 0xB8, 255), Pixel(bitmap, 49, 59));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 9, 50)); // nothing outside: the outline does not grow the rectangle
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 50, 50));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 30, 60));

        // The fill that lets the page through: red at half strength over white. Premultiplied, as Skia does it: 128 + 255 * 127 / 255.
        var (r, g, b, a) = Pixel(bitmap, 75, 50);
        Assert.Equal(255, a);
        Assert.InRange(r, 254, 255);
        Assert.InRange(g, 126, 128);
        Assert.InRange(b, 126, 128);

        // An outline and no fill: the inside is the page, the outline is inside the rectangle and 4 pt wide.
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 10, 80));
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 13, 80));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 14, 80));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 25, 80));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 9, 80));
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 25, 70));
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 25, 89));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 25, 90));
    }

    [Fact]
    public void An_outline_wider_than_half_of_the_rectangle_fills_it()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(60), Length.Pt(60)), Length.Zero);
        page.AddRectangle(new Rectangle { X = Length.Pt(10), Y = Length.Pt(10), Width = Length.Pt(40), Height = Length.Pt(8), Fill = Color.FromHex("#00FF00"), Stroke = Color.FromHex("#FF0000"), StrokeWidth = Length.Pt(10) });

        using var bitmap = Decode(document.RenderPage(0, 72));

        // The outline is 10 pt and the rectangle 8 pt high: all of the rectangle is outline, and it does not leave the rectangle.
        Assert.Equal((255, 0, 0, 255), Pixel(bitmap, 30, 14));
        Assert.Equal((255, 0, 0, 255), Pixel(bitmap, 10, 10));
        Assert.Equal((255, 0, 0, 255), Pixel(bitmap, 49, 17));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 30, 9));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 30, 18));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 9, 14));
        Assert.Equal((255, 255, 255, 255), Pixel(bitmap, 50, 14));
    }

    [Fact]
    public void Later_items_are_drawn_over_earlier_ones()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(40), Length.Pt(40)), Length.Zero);
        page.AddRectangle(new Rectangle { Width = Length.Pt(30), Height = Length.Pt(30), Fill = Color.FromHex("#FF0000") });
        page.AddRectangle(new Rectangle { X = Length.Pt(10), Y = Length.Pt(10), Width = Length.Pt(30), Height = Length.Pt(30), Fill = Color.FromHex("#00FF00") });
        page.AddLine(Length.Zero, Length.Pt(15), Length.Pt(40), Length.Pt(15), Length.Pt(2), Color.FromHex("#0000FF"));

        using var bitmap = Decode(document.RenderPage(0, 72));

        Assert.Equal((255, 0, 0, 255), Pixel(bitmap, 5, 5));
        Assert.Equal((0, 255, 0, 255), Pixel(bitmap, 20, 20)); // the green over the red
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 20, 15)); // the line over both
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, 5, 14));
    }

    [Fact]
    public void Items_outside_the_page_are_not_an_error_and_are_not_seen()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(new PageSize(Length.Pt(40), Length.Pt(40)), Length.Pt(5));
        page.AddRectangle(new Rectangle { X = Length.Pt(-100), Y = Length.Pt(-100), Width = Length.Pt(1e9), Height = Length.Pt(1e9), Fill = Color.FromHex("#112233") }); // all of the page
        page.AddLine(Length.Pt(1e12), Length.Pt(-1e12), Length.Pt(1e12), Length.Pt(1e12), Length.Pt(1e12), Color.FromHex("#FF0000"));
        page.AddText(new TextBox { X = Length.Pt(1e6), Y = Length.Pt(1e6), Width = Length.Pt(100), Text = "Away", Style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 } });

        using var bitmap = Decode(document.RenderPage(0, 72));

        Assert.Equal((0x11, 0x22, 0x33, 255), Pixel(bitmap, 20, 20));
        Assert.Equal((0x11, 0x22, 0x33, 255), Pixel(bitmap, 0, 0));
    }

    // ---- the golden images ------------------------------------------------------------------------------------------------

    [Fact]
    public void Rendered_pages_match_golden_images()
    {
        const double Dpi = 96;
        using var fonts = TestFonts.Collection();
        var (document, regions) = SampleDocument.BuildWithRegions(fonts);
        var images = new[] { document.RenderPage(0, Dpi), document.RenderPage(1, Dpi) };
        var names = new[] { "page-sample-1.png", "page-sample-2.png" };
        if (Golden.UpdateRequested)
        {
            for (var page = 0; page < images.Length; page++)
            {
                File.WriteAllBytes(Golden.SourcePath(names[page]), images[page]);
            }

            Golden.FailAfterUpdate(string.Join(" and ", names));
        }

        // The golden images are made on Linux x64, which gives their pixels exactly (every part measured nothing that differs): its limits are strict
        // (GoldenImages.Strict) and see the loss of one mark of a letter, such as the dot of an i. The other kinds of system rasterize otherwise, and
        // each has limits of its own for each part, set from what that part measured on it in CI with a margin (decision K26; the table of
        // GoldenImages has the numbers). Linux arm64 differs only a little: a box of text by 12 in all at most, but the title by 321, the line by
        // 1,047 and the rectangle by 299. Every box of text but the title has the total difference limit of Linux x64, and that of the title (500) is
        // under the dot of its i (1,725), so a lost mark is seen there too. Windows and macOS have font engines of their own, which put the edge of
        // every letter differently (a box of text differs by thousands in all): their limits see a gross fault, such as a box or a line that is
        // missing, and not the loss of one mark. That is left to Linux x64: the code that draws is the same on every system (the display list, which
        // is compared byte for byte on all of them, is what Skia is given), so a drawing fault that loses a mark is in the picture of Linux x64 too,
        // and is judged there by the strict limits. Each part of a page is compared on its own (a box of text, the title, the line, the rectangle),
        // so that a fault in one cannot hide in the ink of the others, and each part has to have something in it. Every part and every page is
        // measured, and written to the log, before the first is judged, so that one run says what each gives on this system, and the failure says all
        // that are beyond their limits, not the first.
        var system = GoldenImages.Current;
        Assert.True(
            system is not null,
            $"No limits are set for golden images on this system ({RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}): add it to GoldenImages.Classify.");

        var measurements = new List<ImageMeasurement>();
        foreach (var region in regions)
        {
            var golden = File.ReadAllBytes(Golden.OutputPath(names[region.Page]));
            var (x, y, width, height) = region.Pixels(Dpi);
            measurements.Add(GoldenImages.Measure(region.Name, images[region.Page], golden, x, y, width, height));
        }

        // And the whole of each page, so that nothing is drawn where it should not be.
        for (var page = 0; page < images.Length; page++)
        {
            measurements.Add(GoldenImages.MeasurePage($"page {page + 1}", images[page], File.ReadAllBytes(Golden.OutputPath(names[page]))));
        }

        var failure = GoldenImages.Judge(system.Value, measurements);
        Assert.True(failure is null, failure);
    }

    [Fact]
    public void The_limit_of_the_difference_is_below_what_the_smallest_marks_of_the_sample_make()
    {
        // One box of text on a page, at 96 dpi: the same place and the same size for each text.
        using var fonts = TestFonts.Collection();
        byte[] Page(string text, string family)
        {
            var document = NewDocument(fonts);
            document.AddPage(PageSize.A4.Landscape(), Length.Mm(10)).AddText(new TextBox { Y = Length.Mm(14), Width = Length.Mm(120), Text = text, Style = new TextStyle { FontFamily = family, Size = 12 } });
            return document.RenderPage(0, 96);
        }

        // The smallest marks that the texts of the sample document have, each the only thing that is different between two pages: the dot of an i
        // (the dotless letter takes its place), the dot of the first capital I with a dot of the Turkish text (the same letter without it), the dots
        // of an o with an umlaut, the umlaut of the capital O, and the dot of an Arabic letter.
        static string WithoutFirst(string text, char letter, char plain) => text.Remove(text.IndexOf(letter, StringComparison.Ordinal), 1).Insert(text.IndexOf(letter, StringComparison.Ordinal), plain.ToString());
        var marks = new (string Mark, string Family, string Text, string Without)[]
        {
            ("the dot of an i", TestCollections.LatinFamily, SampleDocument.English, SampleDocument.English.Replace("listed", "l\u0131sted", StringComparison.Ordinal)),
            ("the dot of a capital I with a dot", TestCollections.LatinFamily, TestText.Turkish, WithoutFirst(TestText.Turkish, '\u0130', 'I')),
            ("the dots of an o with an umlaut", TestCollections.LatinFamily, TestText.Turkish, TestText.Turkish.Replace("\u00f6", "o", StringComparison.Ordinal)),
            ("the umlaut of a capital O", TestCollections.LatinFamily, TestText.Turkish, WithoutFirst(TestText.Turkish, '\u00d6', 'O')),
            ("the dot of an Arabic letter", TestCollections.ArabicFamily, TestText.ArabicNoLigature, TestText.ArabicNoLigature.Replace("\u0646", "\u06ba", StringComparison.Ordinal)),
            ("the dot of the Arabic letter beh", TestCollections.ArabicFamily, TestText.ArabicNoLigature, WithoutFirst(TestText.ArabicNoLigature, '\u0628', '\u066e')),
        };
        foreach (var (mark, family, text, without) in marks)
        {
            Assert.NotEqual(text, without);
            var difference = InkDiff.Difference(Page(text, family), Page(without, family), 0, 0, int.MaxValue, int.MaxValue);

            Assert.True(difference > GoldenImages.StrictMaxDifference, $"{mark}: the total difference is {difference}, which the limit of {GoldenImages.StrictMaxDifference} lets through");

            // Linux x64 gives the pixels exactly, so there the smallest mark is known: none makes less than the constant that the limits
            // are compared with.
            if (GoldenImages.Current == ImageSystem.LinuxX64)
            {
                Assert.True(difference >= GoldenImages.SmallestMarkLoss, $"{mark}: the total difference is {difference}, which is under the smallest mark of {GoldenImages.SmallestMarkLoss}");
            }
        }
    }

    [Fact]
    public void The_limit_of_the_title_on_Linux_arm64_is_below_what_the_loss_of_the_dot_of_its_i_makes()
    {
        // The title of the sample page, with and without the dot of the i of "list" (the dotless letter takes its place), as the golden test judges
        // it: the part of the first page that the title is in. On Linux x64 the loss is 1,725 in all; the limit of Linux arm64 for the title has to
        // be under it.
        using var fonts = TestFonts.Collection();
        var (document, regions) = SampleDocument.BuildWithRegions(fonts);
        var withoutDot = SampleDocument.Title.Replace("list", "l\u0131st", StringComparison.Ordinal);
        Assert.NotEqual(SampleDocument.Title, withoutDot);
        var (lost, _) = SampleDocument.BuildWithRegions(fonts, withoutDot);
        var (x, y, width, height) = regions.Single(region => region.Name == "title").Pixels(96);

        var measurement = GoldenImages.Measure("title", lost.RenderPage(0, 96), document.RenderPage(0, 96), x, y, width, height);

        var limit = GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "title")!.Value.MaxDifference;
        Assert.True(
            measurement.Difference > limit,
            $"the loss of the dot makes a total difference of {measurement.Difference}, which the limit of {limit} lets through");
    }

    [Fact]
    public void The_golden_images_have_the_size_of_the_pages_at_96_dpi()
    {
        foreach (var (name, widthPt, heightPt) in new[] { ("page-sample-1.png", PageSize.A4.Landscape().Width.Points, PageSize.A4.Landscape().Height.Points), ("page-sample-2.png", PageSize.A5.Width.Points, PageSize.A5.Height.Points) })
        {
            var (width, height, bitDepth, colorType) = Header(File.ReadAllBytes(Golden.OutputPath(name)));
            Assert.Equal(((int)Math.Ceiling(widthPt * 96 / 72), (int)Math.Ceiling(heightPt * 96 / 72), 8, 6), (width, height, bitDepth, colorType));
        }
    }

    // ---- the golden image of the pictures ---------------------------------------------------------------------------------------

    [Fact]
    public void A_page_of_pictures_matches_its_golden_image()
    {
        const double Dpi = 96;
        const string name = "page-pictures-1.png";
        using var fonts = TestFonts.Collection();
        var (document, regions) = PictureSample.Build(fonts);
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

        // Only the limits of Linux x64, where the golden image is made, are set here: they are strict. The other kinds of system have no limits for
        // these parts until the first run of CI on them has measured what they give (the table of GoldenImages has its rows set from the log of that
        // run), and a part with no limits is a failure that says so. Every part of the picture is a region on its own, so that a fault in one cannot
        // hide in the others.
        var golden = File.ReadAllBytes(Golden.OutputPath(name));
        var parts = new List<JudgedPart>();
        foreach (var region in regions)
        {
            var (x, y, width, height) = region.Pixels(Dpi);
            var measurement = GoldenImages.Measure(region.Name, image, golden, x, y, width, height);
            parts.Add(new JudgedPart(measurement, GoldenImages.LimitsOf(system.Value, region.Name) ?? Fallback(system.Value)));
        }

        var whole = GoldenImages.MeasurePage("page 1 of pictures", image, golden);
        parts.Add(new JudgedPart(whole, GoldenImages.LimitsOf(system.Value, whole.Name) ?? Fallback(system.Value)));
        GoldenImages.Log(system.Value, parts);

        var failure = GoldenImages.FailureMessage(system.Value, parts);
        Assert.True(failure is null, failure);
    }

    // The limits of a part that GoldenImages has none for: strict on Linux x64, where the golden image is made, and none anywhere else.
    private static ImageLimits? Fallback(ImageSystem system) => system == ImageSystem.LinuxX64 ? GoldenImages.Strict : null;

    [Fact]
    public void The_golden_image_of_the_pictures_has_the_size_of_the_page_at_96_dpi()
    {
        var (width, height, bitDepth, colorType) = Header(File.ReadAllBytes(Golden.OutputPath("page-pictures-1.png")));

        var expectedWidth = (int)Math.Ceiling(PageSize.A5.Width.Points * 96 / 72);
        var expectedHeight = (int)Math.Ceiling(PageSize.A5.Height.Points * 96 / 72);
        Assert.Equal((expectedWidth, expectedHeight, 8, 6), (width, height, bitDepth, colorType));
    }

    [Fact]
    public void The_pictures_of_the_golden_page_are_where_the_display_list_puts_them_and_the_backdrop_is_under_the_faded_grey_one()
    {
        // What the golden image holds, said in a few pixels that can be read in the code: the colours at the middle of the picture of four colours,
        // and the backdrop where the faded grey picture has nothing (its first column is fully transparent).
        const double Dpi = 96;
        using var fonts = TestFonts.Collection();
        var (document, regions) = PictureSample.Build(fonts);
        using var bitmap = Decode(document.RenderPage(0, Dpi));
        var colours = regions.Single(region => region.Name == "colours");
        var fadedGrey = regions.Single(region => region.Name == "faded-grey");
        int Px(double points) => (int)(points * Dpi / 72);

        // The picture of four colours is 8 x 4 pixels in a box of 60 x 30 mm: 60 x 30 mm, and its columns are 15 mm wide.
        var y = Px(colours.Y + (colours.Height / 2));
        Assert.Equal((255, 0, 0, 255), Pixel(bitmap, Px(colours.X + Length.Mm(7).Points), y));
        Assert.Equal((0, 255, 0, 255), Pixel(bitmap, Px(colours.X + Length.Mm(22).Points), y));
        Assert.Equal((0, 0, 255, 255), Pixel(bitmap, Px(colours.X + Length.Mm(37).Points), y));

        // The faded grey one is 22 x 22 mm in the middle of a box of 40 x 22 mm; its first column of 5.5 mm shows the backdrop.
        var left = fadedGrey.X + Length.Mm(9).Points;
        Assert.Equal((0xCF, 0xE2, 0xF3, 255), Pixel(bitmap, Px(left + Length.Mm(2).Points), Px(fadedGrey.Y + (fadedGrey.Height / 2))));
    }
}
