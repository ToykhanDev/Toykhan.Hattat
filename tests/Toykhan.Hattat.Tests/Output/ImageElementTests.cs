using System.Text;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// What the outputs do with a picture: the file that the PDF has (once, and the bytes of a JPEG as they are), the place that the PDF and the page
/// image draw it at, the colours and the grey tone, the transparency, the turn of a JPEG, how the pixels are mixed when a picture is made larger or
/// smaller, and what is left of the objects of Skia after an output. What a page does with a picture before that is in
/// <see cref="Toykhan.Hattat.Tests.Documents.DocumentImageTests"/>.
/// </summary>
public class ImageElementTests
{
    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    // A document of pages of A5 that have no margin, each with the picture in a box of the size (the box starts at the top left corner of the page).
    private static Document Pages(FontCollection fonts, DocumentImage image, int pages = 1, bool gray = false, double width = 40, double height = 40)
    {
        var document = NewDocument(fonts);
        for (var i = 0; i < pages; i++)
        {
            document.AddPage(PageSize.A5, Length.Zero).AddImage(new ImageBox
            {
                Width = Length.Pt(width), Height = Length.Pt(height), Image = image, Align = ImageAlign.TopLeft, Grayscale = gray,
            });
        }

        return document;
    }

    private static byte[] Pdf(Document document)
    {
        using var stream = new MemoryStream();
        document.SavePdf(stream);
        return stream.ToArray();
    }

    private static SKBitmap Raster(Document document, double dpi = 72, int page = 0) =>
        SKBitmap.Decode(document.RenderPage(page, dpi)) ?? throw new InvalidOperationException("The page image could not be decoded.");

    private static (int R, int G, int B, int A) Pixel(SKBitmap bitmap, int x, int y)
    {
        var color = bitmap.GetPixel(x, y);
        return (color.Red, color.Green, color.Blue, color.Alpha);
    }

    // The number of image objects of the file (a mask of transparency is one too).
    private static int ImageObjects(byte[] pdf) => Count(pdf, "/Subtype /Image");

    private static int Count(byte[] bytes, string text)
    {
        var needle = Encoding.ASCII.GetBytes(text);
        var count = 0;
        for (var at = 0; at + needle.Length <= bytes.Length; at++)
        {
            if (bytes.AsSpan(at, needle.Length).SequenceEqual(needle))
            {
                count++;
            }
        }

        return count;
    }

    // The dictionaries of the image objects of the file, as text, in the order of the file.
    private static IReadOnlyList<string> ImageDictionaries(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var found = new List<string>();
        var at = 0;
        while ((at = text.IndexOf("/Subtype /Image", at, StringComparison.Ordinal)) >= 0)
        {
            var start = text.LastIndexOf("<<", at, StringComparison.Ordinal);
            var end = text.IndexOf(">>", at, StringComparison.Ordinal);
            found.Add(text[start..(end + 2)].Replace('\n', ' '));
            at = end;
        }

        return found;
    }

    private static DocumentImage Solid(byte red, byte green, byte blue, int width = 4, int height = 2) =>
        TestImages.Load(TestImages.Png(width, height, (_, _) => (red, green, blue, 255)));

    // ---- the picture is in the file once ------------------------------------------------------------------------------------

    [Fact]
    public void One_picture_on_five_pages_is_in_the_file_once()
    {
        using var fonts = TestFonts.Collection();
        var png = TestImages.Load(TestImages.FourColours(8, 8));
        var jpeg = TestImages.Load(TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128)));

        foreach (var image in new[] { png, jpeg })
        {
            var colour = Pdf(Pages(fonts, image, pages: 5));
            var grey = Pdf(Pages(fonts, image, pages: 5, gray: true));
            var both = NewDocument(fonts);
            for (var i = 0; i < 5; i++)
            {
                var page = both.AddPage(PageSize.A5, Length.Zero);
                page.AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = image });
                page.AddImage(new ImageBox { Y = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(40), Image = image, Grayscale = true });
            }

            Assert.Equal(1, ImageObjects(colour));
            Assert.Equal(1, ImageObjects(grey));
            Assert.Equal(2, ImageObjects(Pdf(both))); // the colour and the grey of the same picture are two objects, each once

            using var read = PdfDocument.Open(colour);
            Assert.All(Enumerable.Range(1, 5), number => Assert.Single(read.GetPage(number).GetImages()));
        }
    }

    [Fact]
    public void A_picture_that_is_used_twice_on_one_page_and_by_two_documents_is_in_each_file_once()
    {
        using var fonts = TestFonts.Collection();
        var image = TestImages.Load(TestImages.FourColours(8, 8));
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = image });
        page.AddImage(new ImageBox { X = Length.Pt(60), Width = Length.Pt(80), Height = Length.Pt(80), Image = image });

        Assert.Equal(1, ImageObjects(Pdf(document)));
        Assert.Equal(1, ImageObjects(Pdf(Pages(fonts, image, pages: 2))));
    }

    [Fact]
    public void Two_images_of_the_same_bytes_are_in_the_file_once()
    {
        using var fonts = TestFonts.Collection();
        var file = TestImages.FourColours(8, 8);
        var (first, second) = (TestImages.Load(file), TestImages.Load(file));
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = first });
        page.AddImage(new ImageBox { X = Length.Pt(60), Width = Length.Pt(40), Height = Length.Pt(40), Image = second });
        document.AddPage(PageSize.A5, Length.Zero).AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = second });

        Assert.Equal(1, ImageObjects(Pdf(document)));
        using var images = new SkiaImageCache(document.BuildDisplayLists());
        Assert.Same(images.Get(first, grayscale: false), images.Get(second, grayscale: false));
    }

    [Fact]
    public void Images_of_different_bytes_are_different_objects_even_when_their_pixels_are_the_same()
    {
        // A file is told from another by what it holds: here the second one has a byte after its end.
        using var fonts = TestFonts.Collection();
        var jpeg = TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128));
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = TestImages.Load(jpeg) });
        page.AddImage(new ImageBox { X = Length.Pt(60), Width = Length.Pt(40), Height = Length.Pt(40), Image = TestImages.Load([.. jpeg, 0]) });

        Assert.Equal(2, ImageObjects(Pdf(document)));
    }

    // ---- the bytes of a JPEG ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_jpeg_is_in_the_file_byte_for_byte()
    {
        using var fonts = TestFonts.Collection();
        var jpeg = TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128));

        foreach (var file in new[] { jpeg, TestImages.WithExifOrientation(jpeg, 1) })
        {
            var pdf = Pdf(Pages(fonts, TestImages.Load(file)));

            Assert.True(pdf.AsSpan().IndexOf(file) >= 0, "the bytes of the JPEG file are in the PDF as they are");
            Assert.Contains("/DCTDecode", Assert.Single(ImageDictionaries(pdf)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_jpeg_is_in_the_file_once_whatever_the_number_of_its_pages_and_its_bytes_are_not_copied_for_each()
    {
        using var fonts = TestFonts.Collection();
        var jpeg = TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128));

        var pdf = Pdf(Pages(fonts, TestImages.Load(jpeg), pages: 5));

        var needle = jpeg.AsSpan(0, 64);
        var copies = 0;
        for (var at = 0; at + needle.Length <= pdf.Length; at++)
        {
            if (pdf.AsSpan(at, needle.Length).SequenceEqual(needle))
            {
                copies++;
            }
        }

        Assert.Equal(1, copies);
    }

    [Fact]
    public void A_png_is_not_in_the_file_as_it_is_and_a_jpeg_in_grey_is_made_from_its_pixels()
    {
        using var fonts = TestFonts.Collection();
        var png = TestImages.FourColours(8, 8);
        var jpeg = TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128));

        var pngPdf = Pdf(Pages(fonts, TestImages.Load(png)));
        var grey = Pdf(Pages(fonts, TestImages.Load(jpeg), gray: true));

        Assert.True(pngPdf.AsSpan().IndexOf(png) < 0);
        Assert.Contains("/FlateDecode", Assert.Single(ImageDictionaries(pngPdf)), StringComparison.Ordinal);
        Assert.True(grey.AsSpan().IndexOf(jpeg) < 0);
        var dictionary = Assert.Single(ImageDictionaries(grey));
        Assert.Contains("/DeviceGray", dictionary, StringComparison.Ordinal);
        Assert.DoesNotContain("/DCTDecode", dictionary, StringComparison.Ordinal);
    }

    // ---- the turn of a JPEG --------------------------------------------------------------------------------------------------------

    // A JPEG of 16 x 8 pixels: the left half is red and the right half is blue. A turn of the file moves the colours; the places that are looked at
    // are well inside the halves, where the compression of a JPEG does not mix them.
    private static byte[] RedAndBlue() =>
        TestImages.Jpeg(16, 8, (x, _) => x < 8 ? new SKColor(255, 0, 0) : new SKColor(0, 0, 255));

    // A JPEG of 32 x 16 pixels whose four quarters are of four colours that are far from each other: red at the top left, green at the top right,
    // blue at the bottom left and yellow at the bottom right. Each orientation of the file moves them to a place of its own, and no two
    // orientations put the four in the same places.
    private static byte[] Quarters() => TestImages.Jpeg(32, 16, (x, y) => (x < 16, y < 8) switch
    {
        (true, true) => new SKColor(255, 0, 0),
        (false, true) => new SKColor(0, 255, 0),
        (true, false) => new SKColor(0, 0, 255),
        _ => new SKColor(255, 255, 0),
    });

    // Where the quarter at a column and a row of the file (0 or 1) is seen once the orientation is applied, as the table of the format says it: 2 is
    // a mirror from left to right, 3 a turn by half, 4 a mirror from top to bottom, 5 a mirror about the main diagonal, 6 a turn by a quarter to the
    // right, 7 a mirror about the other diagonal and 8 a turn by a quarter to the left.
    private static (int Column, int Row) Seen(int orientation, int column, int row) => orientation switch
    {
        1 => (column, row),
        2 => (1 - column, row),
        3 => (1 - column, 1 - row),
        4 => (column, 1 - row),
        5 => (row, column),
        6 => (1 - row, column),
        7 => (1 - row, 1 - column),
        _ => (row, 1 - column),
    };

    private static string[,] QuarterColours => new[,] { { "red", "green" }, { "blue", "yellow" } }; // [row, column] of the file

    private static bool Is(string colour, int red, int green, int blue) => colour switch
    {
        "red" => red > 200 && green < 60 && blue < 60,
        "green" => red < 60 && green > 200 && blue < 60,
        "blue" => red < 60 && green < 60 && blue > 200,
        _ => red > 200 && green > 200 && blue < 60,
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void An_exif_turn_puts_each_quarter_of_the_picture_where_the_orientation_says_in_the_page_image_and_in_the_pdf(int orientation)
    {
        using var fonts = TestFonts.Collection();
        var image = TestImages.Load(TestImages.WithExifOrientation(Quarters(), orientation));
        var turned = orientation >= 5;
        var (width, height) = turned ? (16, 32) : (32, 16);
        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));
        var document = Pages(fonts, image, width: 80, height: 80);
        using var raster = Raster(document);
        var pdf = Pdf(document);
        using var read = PdfDocument.Open(pdf);
        var inPdf = Assert.Single(read.GetPage(1).GetImages());

        // In a box of 80 x 80 pt the picture is 80 x 40 or 40 x 80 from the top left corner of the page, and the page image at 72 dpi is a
        // pixel for a point: each quarter is looked at in its middle. The PDF has the picture as it is seen (a JPEG that has no turn is the file as
        // it is, which is for the other tests), so the pixel of the same quarter is read from its samples.
        var longest = Math.Max(width, height);
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < 2; column++)
            {
                var colour = QuarterColours[row, column];
                var (seenColumn, seenRow) = Seen(orientation, column, row);
                var at = Pixel(raster, ((seenColumn * 2) + 1) * width * 80 / (4 * longest), ((seenRow * 2) + 1) * height * 80 / (4 * longest));
                Assert.True(Is(colour, at.R, at.G, at.B), $"{orientation}: {colour} is seen at ({seenColumn}, {seenRow}) of the page image: {at}");
                if (orientation == 1)
                {
                    continue;
                }

                Assert.True(inPdf.TryGetBytesAsMemory(out var samples));
                var span = samples.Span;
                var offset = ((((seenRow * 2) + 1) * height / 4 * width) + (((seenColumn * 2) + 1) * width / 4)) * 3;
                Assert.Equal(width * height * 3, span.Length);
                Assert.True(
                    Is(colour, span[offset], span[offset + 1], span[offset + 2]),
                    $"{orientation}: {colour} is seen at ({seenColumn}, {seenRow}) of the pdf: {span[offset]}, {span[offset + 1]}, "
                    + $"{span[offset + 2]}");
            }
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(8)]
    public void A_jpeg_that_asks_for_a_turn_is_drawn_turned_in_the_pdf_and_is_not_in_the_file_as_it_is(int orientation)
    {
        using var fonts = TestFonts.Collection();
        var file = TestImages.WithExifOrientation(RedAndBlue(), orientation);

        var pdf = Pdf(Pages(fonts, TestImages.Load(file), width: 80, height: 80));

        Assert.True(pdf.AsSpan().IndexOf(file) < 0, "a JPEG that asks for a turn is not passed through, as its turn would be lost");
        using var read = PdfDocument.Open(pdf);
        var image = Assert.Single(read.GetPage(1).GetImages());
        var turned = orientation >= 5;
        Assert.Equal(turned ? (8, 16) : (16, 8), (image.WidthInSamples, image.HeightInSamples));
    }

    // ---- cover, stretch and opacity -----------------------------------------------------------------------------------------

    // A picture of 8 x 4 whose left half is red and right half blue, in a box of 40 x 40 pt at (10, 10) on a page of A5.
    private static Document Boxed(
        FontCollection fonts, ImageFit fit, ImageAlign align = ImageAlign.Center, double opacity = 1, DocumentImage? image = null,
        bool gray = false)
    {
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A5, Length.Zero).AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(10), Width = Length.Pt(40), Height = Length.Pt(40), Fit = fit, Align = align, Opacity = opacity,
            Grayscale = gray,
            Image = image ?? TestImages.Load(
                TestImages.Png(8, 4, (x, _) => x < 4 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255))),
        });
        return document;
    }

    private static readonly (int, int, int, int) White = (255, 255, 255, 255);
    private static readonly (int, int, int, int) Red = (255, 0, 0, 255);
    private static readonly (int, int, int, int) Blue = (0, 0, 255, 255);

    [Theory]
    [InlineData(ImageAlign.Left, true, true)]
    [InlineData(ImageAlign.Center, true, false)]
    [InlineData(ImageAlign.Right, false, false)]
    public void A_picture_that_covers_its_box_is_cut_off_at_the_box_in_the_page_image(ImageAlign align, bool redAtLeft, bool redAtRight)
    {
        // The picture is 80 x 40 pt in the box of 40 x 40: the left half, both halves or the right half stay. Nothing is drawn outside of the box.
        using var fonts = TestFonts.Collection();
        using var raster = Raster(Boxed(fonts, ImageFit.Cover, align));

        Assert.Equal(redAtLeft ? Red : Blue, Pixel(raster, 11, 30));
        Assert.Equal(redAtRight ? Red : Blue, Pixel(raster, 48, 30));
        Assert.Equal(White, Pixel(raster, 8, 30));
        Assert.Equal(White, Pixel(raster, 52, 30));
        Assert.Equal(White, Pixel(raster, 30, 8));
        Assert.Equal(White, Pixel(raster, 30, 52));
        Assert.Equal(1, ImageObjects(Pdf(Boxed(fonts, ImageFit.Cover, align))));
    }

    [Fact]
    public void A_stretched_picture_fills_the_box_in_the_page_image()
    {
        using var fonts = TestFonts.Collection();
        using var raster = Raster(Boxed(fonts, ImageFit.Stretch));

        Assert.Equal(Red, Pixel(raster, 11, 11));
        Assert.Equal(Red, Pixel(raster, 11, 48));
        Assert.Equal(Blue, Pixel(raster, 48, 11));
        Assert.Equal(Blue, Pixel(raster, 48, 48));
        Assert.Equal(White, Pixel(raster, 8, 30));
        Assert.Equal(White, Pixel(raster, 52, 30));
    }

    [Fact]
    public void A_faded_picture_shows_what_is_under_it_and_is_in_the_pdf_as_it_is()
    {
        using var fonts = TestFonts.Collection();
        var document = Boxed(fonts, ImageFit.Stretch, opacity: 0.5);

        using var raster = Raster(document);
        var pdf = Pdf(document);

        var (red, green, blue, _) = Pixel(raster, 15, 30);
        Assert.Equal(255, red);
        Assert.InRange(green, 125, 129);
        Assert.InRange(blue, 125, 129);
        Assert.Matches("/ca \\.50", Encoding.Latin1.GetString(pdf));
    }

    [Fact]
    public void A_faded_jpeg_is_still_in_the_file_byte_for_byte()
    {
        using var fonts = TestFonts.Collection();
        var jpeg = TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128));

        var pdf = Pdf(Boxed(fonts, ImageFit.Contain, opacity: 0.4, image: TestImages.Load(jpeg)));

        Assert.True(pdf.AsSpan().IndexOf(jpeg) >= 0, "the bytes of the JPEG file are in the PDF as they are");
        Assert.Contains("/DCTDecode", Assert.Single(ImageDictionaries(pdf)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_picture_in_grey_that_is_faded_is_the_grey_tone_in_part()
    {
        // The tone of red is 54; at half over white it is (54 * 128 + 255 * 127) / 255 = 154.
        using var fonts = TestFonts.Collection();
        var document = Boxed(fonts, ImageFit.Stretch, opacity: 0.5, gray: true);

        using var raster = Raster(document);

        var (red, green, blue, _) = Pixel(raster, 15, 30);
        Assert.Equal((red, red), (green, blue));
        Assert.InRange(red, 152, 156);
        Assert.Contains("/DeviceGray", Assert.Single(ImageDictionaries(Pdf(document))), StringComparison.Ordinal);
    }

    [Fact]
    public void A_picture_with_no_opacity_is_in_neither_output()
    {
        using var fonts = TestFonts.Collection();
        var document = Boxed(fonts, ImageFit.Stretch, opacity: 0);

        using var raster = Raster(document);

        Assert.Equal(White, Pixel(raster, 15, 30));
        Assert.Equal(0, ImageObjects(Pdf(document)));
    }

    // ---- WebP ------------------------------------------------------------------------------------------------------------------

    private static bool Near((int R, int G, int B, int A) seen, (int, int, int, int) expected) =>
        Math.Abs(seen.R - expected.Item1) <= 4 && Math.Abs(seen.G - expected.Item2) <= 4 && Math.Abs(seen.B - expected.Item3) <= 4;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_WebP_is_drawn_and_is_in_the_pdf_once_as_pixels(bool lossless)
    {
        using var fonts = TestFonts.Collection();
        var file = TestImages.WebP(8, 4, (x, _) => x < 4 ? SKColors.Red : SKColors.Blue, lossless);
        var document = Boxed(fonts, ImageFit.Stretch, image: TestImages.Load(file));

        using var raster = Raster(document);
        var pdf = Pdf(document);

        Assert.True(Near(Pixel(raster, 15, 30), Red), $"{Pixel(raster, 15, 30)}");
        Assert.True(Near(Pixel(raster, 45, 30), Blue), $"{Pixel(raster, 45, 30)}");
        Assert.True(pdf.AsSpan().IndexOf(file) < 0);
        Assert.Contains("/FlateDecode", Assert.Single(ImageDictionaries(pdf)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_transparency_of_a_WebP_is_kept_in_colour_and_in_grey()
    {
        using var fonts = TestFonts.Collection();
        var image = TestImages.Load(TestImages.WebP(8, 4, (_, _) => new SKColor(0, 0, 0, 128), lossless: true));

        foreach (var gray in new[] { false, true })
        {
            var document = Boxed(fonts, ImageFit.Stretch, image: image, gray: gray);
            using var raster = Raster(document);

            Assert.InRange(Pixel(raster, 15, 30).R, 125, 129);
            Assert.Contains(ImageDictionaries(Pdf(document)), dictionary => dictionary.Contains("/SMask", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_WebP_in_grey_has_the_tones_of_its_colours()
    {
        using var fonts = TestFonts.Collection();
        var image = TestImages.Load(TestImages.WebP(8, 4, (x, _) => x < 4 ? SKColors.Red : SKColors.Blue, lossless: true));
        using var raster = Raster(Boxed(fonts, ImageFit.Stretch, image: image, gray: true));

        Assert.Equal((54, 54, 54, 255), Pixel(raster, 15, 30));
        Assert.Equal((18, 18, 18, 255), Pixel(raster, 45, 30));
    }

    // Neither output turns a picture whose EXIF block is not read: both are those of the same picture without the block.
    [Fact]
    public void A_WebP_whose_EXIF_block_starts_as_that_of_a_JPEG_is_turned_in_neither_output()
    {
        using var fonts = TestFonts.Collection();
        var halves = TestImages.WebP(32, 16, (x, _) => x < 16 ? new SKColor(255, 0, 0) : new SKColor(0, 0, 255), lossless: true);
        var plain = Pages(fonts, TestImages.Load(halves), width: 80, height: 80);
        var marked = Pages(fonts, TestImages.Load(TestImages.WebPWithExifOrientation(halves, 32, 16, 6, jpegPrefix: true)), width: 80, height: 80);

        Assert.Equal(plain.RenderPage(0), marked.RenderPage(0));
        Assert.Equal(Pdf(plain), Pdf(marked));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void An_exif_turn_of_a_WebP_is_applied_alike_in_the_page_image_and_in_the_pdf(int orientation)
    {
        using var fonts = TestFonts.Collection();
        var quarters = TestImages.WebP(32, 16, (x, y) => (x < 16, y < 8) switch
        {
            (true, true) => new SKColor(255, 0, 0),
            (false, true) => new SKColor(0, 255, 0),
            (true, false) => new SKColor(0, 0, 255),
            _ => new SKColor(255, 255, 0),
        }, lossless: true);
        var image = TestImages.Load(TestImages.WebPWithExifOrientation(quarters, 32, 16, orientation));
        var (width, height) = orientation >= 5 ? (16, 32) : (32, 16);
        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));
        var document = Pages(fonts, image, width: 80, height: 80);
        using var raster = Raster(document);
        using var read = PdfDocument.Open(Pdf(document));
        var inPdf = Assert.Single(read.GetPage(1).GetImages());
        Assert.Equal((width, height), (inPdf.WidthInSamples, inPdf.HeightInSamples));
        Assert.True(inPdf.TryGetBytesAsMemory(out var samples));
        Assert.Equal(width * height * 3, samples.Length);

        var longest = Math.Max(width, height);
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < 2; column++)
            {
                var colour = QuarterColours[row, column];
                var (seenColumn, seenRow) = Seen(orientation, column, row);
                var at = Pixel(raster, ((seenColumn * 2) + 1) * width * 80 / (4 * longest), ((seenRow * 2) + 1) * height * 80 / (4 * longest));
                var offset = ((((seenRow * 2) + 1) * height / 4 * width) + (((seenColumn * 2) + 1) * width / 4)) * 3;
                var span = samples.Span;
                Assert.True(Is(colour, at.R, at.G, at.B), $"{orientation}: {colour} at ({seenColumn}, {seenRow}) of the page image: {at}");
                Assert.True(
                    Is(colour, span[offset], span[offset + 1], span[offset + 2]), $"{orientation}: {colour} at ({seenColumn}, {seenRow}) of the pdf");
            }
        }
    }

    [Fact]
    public void The_first_frame_of_an_animated_WebP_is_drawn()
    {
        using var fonts = TestFonts.Collection();
        var red = TestImages.WebP(8, 4, (_, _) => SKColors.Red, lossless: true);
        var green = TestImages.WebP(8, 4, (_, _) => SKColors.Lime, lossless: true);
        var document = Boxed(fonts, ImageFit.Stretch, image: TestImages.Load(TestImages.AnimatedWebP(8, 4, 8, 4, red, green)));

        using var raster = Raster(document);
        using var read = PdfDocument.Open(Pdf(document));

        Assert.Equal(Red, Pixel(raster, 15, 30));
        var inPdf = Assert.Single(read.GetPage(1).GetImages());
        Assert.True(inPdf.TryGetBytesAsMemory(out var samples));
        Assert.Equal(new byte[] { 255, 0, 0 }, samples.Span[..3].ToArray());
    }

    [Fact]
    public void The_part_of_the_canvas_of_an_animated_WebP_that_the_first_frame_does_not_cover_is_transparent()
    {
        using var fonts = TestFonts.Collection();
        var red = TestImages.WebP(8, 4, (_, _) => SKColors.Red, lossless: true);
        using var raster = Raster(Boxed(fonts, ImageFit.Stretch, image: TestImages.Load(TestImages.AnimatedWebP(16, 4, 8, 4, red, red))));

        Assert.Equal(Red, Pixel(raster, 15, 30));
        Assert.Equal(White, Pixel(raster, 45, 30));
    }

    // ---- the colour profile of a file ---------------------------------------------------------------------------------------

    // A colour that a profile of a wide space (Rec. 2020) gives as the numbers 180, 80 and 180: in the space of the screen (sRGB) it is 215, 49 and
    // 187 (worked out apart from the library, from the primaries and the transfer curve of the two spaces), and its grey tone is 94, where the tone
    // of the numbers of the file is 108.
    private static void AssertProfileColour(SKBitmap raster, int tolerance)
    {
        var (red, green, blue, _) = Pixel(raster, 2, 2);
        Assert.InRange(red, 215 - tolerance, 215 + tolerance);
        Assert.InRange(green, 49 - tolerance, 49 + tolerance);
        Assert.InRange(blue, 187 - tolerance, 187 + tolerance);
    }

    [Fact]
    public void A_png_that_has_a_profile_is_drawn_in_the_colours_that_the_profile_gives_as_the_pdf_has_them()
    {
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, TestImages.Load(TestImages.PngWithProfile(180, 80, 180)), width: 8, height: 8);

        using var raster = Raster(document);

        AssertProfileColour(raster, 3);
        Assert.Contains("/ICCBased", System.Text.Encoding.Latin1.GetString(Pdf(document)), StringComparison.Ordinal); // the PDF has the profile
    }

    [Fact]
    public void A_jpeg_that_has_a_profile_is_drawn_in_the_colours_that_the_profile_gives()
    {
        using var fonts = TestFonts.Collection();

        using var raster = Raster(Pages(fonts, TestImages.Load(TestImages.JpegWithProfile(180, 80, 180)), width: 16, height: 16));

        AssertProfileColour(raster, 5);
    }

    [Theory]
    [InlineData("png", 3)]
    [InlineData("jpeg", 5)]
    public void The_grey_of_a_picture_that_has_a_profile_is_the_tone_of_the_colours_that_are_seen(string kind, int tolerance)
    {
        using var fonts = TestFonts.Collection();
        var file = kind == "png" ? TestImages.PngWithProfile(180, 80, 180) : TestImages.JpegWithProfile(180, 80, 180);

        using var raster = Raster(Pages(fonts, TestImages.Load(file), gray: true, width: 8, height: 8));

        var (red, green, blue, _) = Pixel(raster, 2, 2);
        Assert.Equal(red, green);
        Assert.Equal(green, blue);
        Assert.InRange(red, 94 - tolerance, 94 + tolerance);
    }

    [Fact]
    public void The_gamma_of_a_png_is_applied_to_the_page_image_and_to_the_grey()
    {
        // The numbers of this file are the light and not the encoded value (gamma 1), so that 128 is half the light, which is 188 on the screen.
        using var fonts = TestFonts.Collection();
        var file = TestImages.WithGamma(TestImages.PngGray(4, 4, (_, _) => 128), 100_000);

        using var colour = Raster(Pages(fonts, TestImages.Load(file), width: 4, height: 4));
        using var grey = Raster(Pages(fonts, TestImages.Load(file), gray: true, width: 4, height: 4));

        Assert.InRange(Pixel(colour, 1, 1).R, 186, 190);
        Assert.InRange(Pixel(grey, 1, 1).R, 186, 190);
    }

    // The grey of a picture of one channel that has a profile or a gamma, as the page image and the PDF show it. The sample of the PDF is read
    // without the PDF being drawn, so it is the tone that a viewer draws only if the PDF has no colour space of its own that changes it; the
    // picture of a grey of one channel is written as DeviceGray, so the sample is the tone.
    public static TheoryData<string, int> GreyFilesWithAColourSpace => new()
    {
        { "profile of gamma 1.8", 147 },
        { "gamma of 0.55556", 146 },
        { "gamma of 1", 188 },
        { "16 bits and gamma of 1", 188 },
    };

    private static byte[] GreyFileWithAColourSpace(string kind) => kind switch
    {
        "profile of gamma 1.8" => TestImages.PngGrayWithProfile(128, 1.8),
        "gamma of 0.55556" => TestImages.WithGamma(TestImages.PngGray(4, 4, (_, _) => 128), 55_556),
        "gamma of 1" => TestImages.WithGamma(TestImages.PngGray(4, 4, (_, _) => 128), 100_000),
        _ => TestImages.WithGamma(TestImages.PngGray16(4, 4, (_, _) => 32_896), 100_000),
    };

    [Theory]
    [MemberData(nameof(GreyFilesWithAColourSpace))]
    public void A_png_of_one_channel_of_grey_that_has_a_profile_or_a_gamma_has_the_same_tone_in_the_pdf_and_the_page_image(string kind, int tone)
    {
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, TestImages.Load(GreyFileWithAColourSpace(kind)), width: 4, height: 4);

        using var raster = Raster(document);
        var seen = Pixel(raster, 1, 1);
        using var read = PdfDocument.Open(Pdf(document));
        var image = Assert.Single(read.GetPage(1).GetImages());
        Assert.True(image.TryGetBytesAsMemory(out var samples));

        Assert.InRange(seen.R, tone - 2, tone + 2); // the tone that the colour space gives
        Assert.InRange(samples.Span[0], seen.R - 1, seen.R + 1); // and the PDF is not left with the number of the file
    }

    // A JPEG that is not turned is not remade for its colour space: the PDF has the file as it is and its profile, which a viewer applies as the page
    // image does. (A PNG of one channel is the exception above, as the PDF writes it as DeviceGray and leaves its profile out; so is a JPEG that
    // asks for a turn, below.)
    [Theory]
    [InlineData(1.8, 146)]
    [InlineData(1.0, 188)]
    public void A_jpeg_of_grey_that_has_a_profile_is_in_the_pdf_as_it_is_and_has_the_tone_that_the_profile_gives(double gamma, int tone)
    {
        using var fonts = TestFonts.Collection();
        var file = TestImages.JpegGrayWithProfile(128, gamma);
        var document = Pages(fonts, TestImages.Load(file), width: 16, height: 16);

        var pdf = Pdf(document);
        using var raster = Raster(document);

        Assert.True(pdf.AsSpan().IndexOf(file) >= 0, "the bytes of the JPEG file are in the PDF as they are");
        var dictionary = Assert.Single(ImageDictionaries(pdf));
        Assert.Contains("/DCTDecode", dictionary, StringComparison.Ordinal);
        Assert.Contains("/ICCBased", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
        Assert.InRange(Pixel(raster, 4, 4).R, tone - 3, tone + 3);
    }

    // A JPEG of grey that has a profile and asks for a turn is the exception to the above: Skia does not pass a turned JPEG through but writes its
    // pixels as DeviceGray and leaves the profile out, so it is made here as pixels of one channel in the sRGB space, as a PNG of grey is.
    [Theory]
    [InlineData(1.8, 146, 2)]
    [InlineData(1.0, 188, 2)]
    [InlineData(1.8, 146, 6)]
    [InlineData(1.0, 188, 6)]
    [InlineData(1.8, 146, 8)]
    public void A_jpeg_of_grey_that_has_a_profile_and_asks_for_a_turn_has_the_same_tone_in_the_pdf_and_the_page_image(
        double gamma, int tone, int orientation)
    {
        using var fonts = TestFonts.Collection();
        var file = TestImages.WithExifOrientation(TestImages.JpegGrayWithProfile(128, gamma), orientation);
        var document = Pages(fonts, TestImages.Load(file), width: 16, height: 16);

        var pdf = Pdf(document);
        using var raster = Raster(document);

        var seen = Pixel(raster, 4, 4);
        Assert.True(pdf.AsSpan().IndexOf(file) < 0, "a JPEG that asks for a turn is not passed through");
        using var read = PdfDocument.Open(pdf);
        var image = Assert.Single(read.GetPage(1).GetImages());
        Assert.True(image.TryGetBytesAsMemory(out var samples));
        Assert.InRange(seen.R, tone - 3, tone + 3); // the tone that the profile gives
        Assert.InRange(samples.Span[0], seen.R - 2, seen.R + 2); // and the PDF is not left with the number of the file
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void A_grey_jpeg_with_a_profile_that_is_made_again_for_a_turn_keeps_its_tones_and_its_turn_in_both_outputs(int orientation)
    {
        // A file of 32 x 16 pixels whose four quarters are of four tones (20, 90, 160, 230) under a profile of gamma 1.0, which the sRGB space
        // shows as 79, 160, 208 and 244. The picture is made again from its pixels for the turn, so each quarter has to be in the place that the
        // orientation gives, with its own tone, in the page image and in the samples of the PDF, and the picture is as wide and as high as it is
        // seen.
        using var fonts = TestFonts.Collection();
        byte[,] tones = { { 20, 90 }, { 160, 230 } }; // [row, column] of the file
        int[,] shown = { { 79, 160 }, { 208, 244 } };
        var file = TestImages.WithExifOrientation(
            TestImages.JpegGrayWithProfile(32, 16, (x, y) => tones[y < 8 ? 0 : 1, x < 16 ? 0 : 1], 1.0),
            orientation);
        var image = TestImages.Load(file);
        var turned = orientation >= 5;
        var (width, height) = turned ? (16, 32) : (32, 16);
        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));
        var document = Pages(fonts, image, width: 80, height: 80);
        using var raster = Raster(document);
        var pdf = Pdf(document);
        Assert.True(pdf.AsSpan().IndexOf(file) < 0, "a JPEG that asks for a turn is not passed through");
        using var read = PdfDocument.Open(pdf);
        var inPdf = Assert.Single(read.GetPage(1).GetImages());
        Assert.Equal((width, height), (inPdf.WidthInSamples, inPdf.HeightInSamples));
        Assert.True(inPdf.TryGetBytesAsMemory(out var samples));
        Assert.Equal(width * height, samples.Length);

        var longest = Math.Max(width, height);
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < 2; column++)
            {
                var (seenColumn, seenRow) = Seen(orientation, column, row);
                var at = Pixel(raster, ((seenColumn * 2) + 1) * width * 80 / (4 * longest), ((seenRow * 2) + 1) * height * 80 / (4 * longest));
                var sample = samples.Span[((((seenRow * 2) + 1) * height / 4 * width) + (((seenColumn * 2) + 1) * width / 4))];
                var expected = shown[row, column];
                Assert.True(Math.Abs(at.R - expected) <= 3, $"{orientation}: the quarter {row},{column} is {at.R} in the page image, not {expected}");
                Assert.True(Math.Abs(sample - expected) <= 3, $"{orientation}: the quarter {row},{column} is {sample} in the PDF, not {expected}");
            }
        }
    }

    // ---- a picture that is thinner than a pixel of the page image ---------------------------------------------------------------

    // The darkest pixel of the rows of the page image that the box of the picture is in or touches.
    private static int Darkest(SKBitmap raster, int fromRow, int toRow)
    {
        var darkest = 255;
        for (var y = fromRow; y <= toRow; y++)
        {
            for (var x = 0; x < raster.Width; x++)
            {
                darkest = Math.Min(darkest, raster.GetPixel(x, y).Red);
            }
        }

        return darkest;
    }

    [Theory]
    [InlineData(10.2)]
    [InlineData(10.3)]
    [InlineData(10.4)]
    [InlineData(10.5)]
    [InlineData(10.9)]
    public void A_picture_that_is_thinner_than_a_pixel_of_the_page_image_is_seen_wherever_it_lies(double top)
    {
        // A black picture of 1000 x 1 pixels in a box of 300 x 0.3 pt, which is 0.4 of a pixel at 96 dpi: it is not on a row of pixels of its
        // own at any place, and what it shares of the rows it touches is drawn there in the share of its area (as a line and a rectangle are).
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A5, Length.Zero).AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(top), Width = Length.Pt(300), Height = Length.Pt(0.3),
            Image = TestImages.Load(TestImages.PngGray(1000, 1, (_, _) => 0)), Align = ImageAlign.TopLeft,
        });

        using var raster = Raster(document, dpi: 96);

        var first = (int)Math.Floor(top * 96 / 72) - 1;
        Assert.True(Darkest(raster, first, first + 3) < 200, $"a picture at {top} pt has left a mark that is seen on the page image");
        Assert.True(Darkest(raster, 0, first - 1) == 255 && Darkest(raster, first + 4, raster.Height - 1) == 255, "nothing else is drawn");
    }

    [Fact]
    public void A_picture_that_is_thinner_than_a_pixel_across_is_seen_as_well_as_one_that_is_thinner_along()
    {
        // A row of 1,000 pixels that is one pixel high, and a column of 1,000 pixels that is one pixel wide, each 0.3 pt thick: less than a
        // pixel of the page image at 96 dpi, along the rows and along the columns.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(10.4), Width = Length.Pt(300), Height = Length.Pt(0.3),
            Image = TestImages.Load(TestImages.PngGray(1000, 1, (_, _) => 0)), Align = ImageAlign.TopLeft,
        });
        page.AddImage(new ImageBox
        {
            X = Length.Pt(20.4), Y = Length.Pt(40), Width = Length.Pt(0.3), Height = Length.Pt(300),
            Image = TestImages.Load(TestImages.PngGray(1, 1000, (_, _) => 0)), Align = ImageAlign.TopLeft,
        });

        using var raster = Raster(document, dpi: 96);

        Assert.True(Darkest(raster, 12, 15) < 200, "the row is seen");
        var column = Enumerable.Range(25, 40).Select(x => raster.GetPixel(x, 100).Red).Min();
        Assert.True(column < 200, "the column is seen");
    }

    // ---- the place of a picture in the two outputs ------------------------------------------------------------------------

    [Fact]
    public void A_picture_is_in_the_place_of_its_item_in_the_pdf_and_in_the_page_image()
    {
        // A picture of 4 x 2 pixels in a box of 50 x 100 pt at (10, 20): 50 x 25 pt, at the top left of the box. At 72 dpi a point is a pixel: the
        // pixels from 10 to 59 across and from 20 to 44 down are the picture, and the pixels around them are not.
        using var fonts = TestFonts.Collection();
        var other = NewDocument(fonts);
        other.AddPage(PageSize.A5, Length.Zero).AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(50), Height = Length.Pt(100),
            Image = Solid(200, 30, 30), Align = ImageAlign.TopLeft,
        });

        using var raster = Raster(other);
        var item = Assert.Single(other.BuildDisplayLists()[0].Items.OfType<ImageItem>());
        using var read = PdfDocument.Open(Pdf(other));
        var bounds = Assert.Single(read.GetPage(1).GetImages()).BoundingBox;
        var pageHeight = read.GetPage(1).Height;

        Assert.Equal((10 * 64, 20 * 64, 50 * 64, 25 * 64), (item.XFixed, item.YFixed, item.WidthFixed, item.HeightFixed));
        Assert.Equal(10, bounds.Left, 0.05);
        Assert.Equal(60, bounds.Right, 0.05);
        Assert.Equal(pageHeight - 20, bounds.Top, 0.05);
        Assert.Equal(pageHeight - 45, bounds.Bottom, 0.05);
        Assert.Equal((200, 30, 30, 255), Pixel(raster, 10, 20));
        Assert.Equal((200, 30, 30, 255), Pixel(raster, 59, 44));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 9, 30));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 60, 30));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 30, 19));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 30, 45));
    }

    [Fact]
    public void A_picture_is_in_the_place_of_its_item_whatever_the_dpi_of_the_page_image()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A5, Length.Pt(10)).AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(50), Height = Length.Pt(25),
            Image = Solid(10, 120, 200), Align = ImageAlign.TopLeft,
        });

        foreach (var dpi in new[] { 72.0, 144, 216 })
        {
            using var raster = Raster(document, dpi);
            var scale = dpi / 72;
            int At(double points) => (int)Math.Round(points * scale);

            // The picture is from 20 to 70 across and from 30 to 55 down, in points: a pixel inside each edge is the picture and one outside it is
            // the page.
            Assert.Equal((10, 120, 200, 255), Pixel(raster, At(20) + 1, At(30) + 1));
            Assert.Equal((10, 120, 200, 255), Pixel(raster, At(70) - 2, At(55) - 2));
            Assert.Equal((255, 255, 255, 255), Pixel(raster, At(20) - 2, At(40)));
            Assert.Equal((255, 255, 255, 255), Pixel(raster, At(70) + 1, At(40)));
            Assert.Equal((255, 255, 255, 255), Pixel(raster, At(40), At(30) - 2));
            Assert.Equal((255, 255, 255, 255), Pixel(raster, At(40), At(55) + 1));
        }
    }

    // ---- colours and the grey tone ----------------------------------------------------------------------------------------------

    [Fact]
    public void A_picture_in_colour_is_drawn_with_its_colours()
    {
        using var fonts = TestFonts.Collection();
        // 4 x 4 pixels in a box of 4 x 4 pt: a pixel for a pixel at 72 dpi, so nothing is mixed.
        using var raster = Raster(Pages(fonts, TestImages.Load(TestImages.FourColours()), width: 4, height: 4));

        Assert.Equal((255, 0, 0, 255), Pixel(raster, 0, 1));
        Assert.Equal((0, 255, 0, 255), Pixel(raster, 1, 1));
        Assert.Equal((0, 0, 255, 255), Pixel(raster, 2, 1));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 3, 1));
    }

    [Fact]
    public void A_picture_in_grey_has_the_tone_of_each_colour_by_the_weights_of_the_sRGB_space()
    {
        // 0.2126 x 255 = 54.2, 0.7152 x 255 = 182.4 and 0.0722 x 255 = 18.4, each taken to the nearest whole number; white stays white.
        using var fonts = TestFonts.Collection();
        using var raster = Raster(Pages(fonts, TestImages.Load(TestImages.FourColours()), gray: true, width: 4, height: 4));

        Assert.Equal((54, 54, 54, 255), Pixel(raster, 0, 1));
        Assert.Equal((182, 182, 182, 255), Pixel(raster, 1, 1));
        Assert.Equal((18, 18, 18, 255), Pixel(raster, 2, 1));
        Assert.Equal((255, 255, 255, 255), Pixel(raster, 3, 1));
    }

    [Fact]
    public void The_grey_of_a_picture_is_the_same_in_the_pdf_and_the_image_and_has_one_channel_when_the_picture_is_opaque()
    {
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, TestImages.Load(TestImages.FourColours()), gray: true, width: 4, height: 4);

        var pdf = Pdf(document);

        var dictionary = Assert.Single(ImageDictionaries(pdf));
        Assert.Contains("/DeviceGray", dictionary, StringComparison.Ordinal);
        Assert.DoesNotContain("/SMask", dictionary, StringComparison.Ordinal);
        using var read = PdfDocument.Open(pdf);
        var image = Assert.Single(read.GetPage(1).GetImages());
        Assert.True(image.TryGetBytesAsMemory(out var samples));
        Assert.Equal(new byte[] { 54, 182, 18, 255 }, samples.Span[..4].ToArray());
    }

    [Fact]
    public void A_picture_in_grey_that_has_only_a_tone_is_the_same_in_every_pixel_of_a_flat_colour()
    {
        using var fonts = TestFonts.Collection();
        using var raster = Raster(Pages(fonts, Solid(100, 100, 100), gray: true, width: 8, height: 4));

        Assert.All(Enumerable.Range(0, 8), x => Assert.Equal((100, 100, 100, 255), Pixel(raster, x, 1)));
    }

    // A 4 x 4 picture of a red that is more transparent from column to column (alpha 0, 85, 170 and 255), over a backdrop of one colour, at a pixel
    // for a pixel.
    private static SKBitmap FadedOver(FontCollection fonts, bool gray, out byte[] pdf)
    {
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddRectangle(new Rectangle { Width = Length.Pt(40), Height = Length.Pt(40), Fill = Color.FromHex("#CFE2F3") });
        page.AddImage(new ImageBox
        {
            Width = Length.Pt(4), Height = Length.Pt(4), Image = TestImages.Load(PictureSample.Faded()), Align = ImageAlign.TopLeft, Grayscale = gray,
        });
        pdf = Pdf(document);
        return Raster(document);
    }

    [Fact]
    public void A_transparent_grey_picture_shows_what_is_under_it()
    {
        using var fonts = TestFonts.Collection();
        // The tone of (230, 30, 30): 0.2126 x 230 + 0.7152 x 30 + 0.0722 x 30 = 72.5, which is 73 by the whole-number weights.
        const int Tone = 73;
        using var grey = FadedOver(fonts, gray: true, out var greyPdf);
        using var colour = FadedOver(fonts, gray: false, out _);
        var backdrop = (0xCF, 0xE2, 0xF3);

        // Alpha 0: nothing of the picture, the backdrop as it is. Alpha 255: the grey as it is. In between: the grey over the backdrop in the share
        // of its alpha.
        Assert.Equal((backdrop.Item1, backdrop.Item2, backdrop.Item3, 255), Pixel(grey, 0, 1));
        Assert.Equal((Tone, Tone, Tone, 255), Pixel(grey, 3, 1));
        foreach (var (column, alpha) in new[] { (1, 85), (2, 170) })
        {
            var (red, green, blue, _) = Pixel(grey, column, 1);
            Assert.InRange(red, Mix(Tone, backdrop.Item1, alpha) - 2, Mix(Tone, backdrop.Item1, alpha) + 2);
            Assert.InRange(green, Mix(Tone, backdrop.Item2, alpha) - 2, Mix(Tone, backdrop.Item2, alpha) + 2);
            Assert.InRange(blue, Mix(Tone, backdrop.Item3, alpha) - 2, Mix(Tone, backdrop.Item3, alpha) + 2);
        }

        // The colour has the same transparency (so that the grey is not what makes the picture see through) and the grey is not the colour.
        Assert.Equal(Pixel(colour, 0, 1), Pixel(grey, 0, 1));
        Assert.NotEqual(Pixel(colour, 3, 1), Pixel(grey, 3, 1));
        Assert.Equal((230, 30, 30, 255), Pixel(colour, 3, 1));

        // The PDF has a mask of transparency for it (one channel of alpha, as the colour one has) and not a white box.
        var dictionaries = ImageDictionaries(greyPdf);
        Assert.Equal(2, dictionaries.Count);
        Assert.Contains(dictionaries, dictionary => dictionary.Contains("/SMask", StringComparison.Ordinal));
    }

    private static int Mix(int top, int under, int alpha) => (int)Math.Round(((top * alpha) + (under * (255 - alpha))) / 255.0);

    // ---- how the pixels are mixed -------------------------------------------------------------------------------------------------

    // The bars and the spaces of the code, one pixel for each unit: a black bar first.
    private static byte[] CodeColumns()
    {
        var columns = new List<byte>();
        var pattern = new[] { 1, 2, 1, 3, 1, 1, 2, 1, 3, 2, 1, 1, 2, 3, 1, 2, 1, 1, 3, 2, 1, 2, 1, 1 };
        for (var i = 0; i < pattern.Length; i++)
        {
            columns.AddRange(Enumerable.Repeat(i % 2 == 0 ? (byte)0 : (byte)255, pattern[i]));
        }

        return [.. columns];
    }

    // The code as a picture as high as it is wide (the bars go from the top to the bottom), in a square box of the width, at 72 dpi (a point for a
    // pixel) on a white page: the row of the middle.
    private static DocumentImage Code()
    {
        var columns = CodeColumns();
        return TestImages.Load(TestImages.PngGray(columns.Length, columns.Length, (x, _) => columns[x]));
    }

    private static int[] CodeRow(FontCollection fonts, double widthPt)
    {
        using var raster = Raster(Pages(fonts, Code(), width: widthPt, height: widthPt));
        return Enumerable.Range(0, (int)widthPt).Select(x => Pixel(raster, x, (int)widthPt / 2).R).ToArray();
    }

    [Theory]
    [InlineData(40)]
    [InlineData(100)]
    [InlineData(107)]
    [InlineData(333)]
    public void A_picture_that_is_made_larger_keeps_its_edges_sharp(int widthPt)
    {
        // The code has 39 pixels, so a width of 40 or more is a picture that is made larger. Each pixel of the output is black or white, as
        // nearest-neighbour gives and a smooth enlargement does not (the picture of the bars would have grey edges, a different code from the one
        // that was given).
        using var fonts = TestFonts.Collection();

        var row = CodeRow(fonts, widthPt);

        Assert.All(row, value => Assert.True(value is 0 or 255, $"a pixel of {value} in a code that is made larger"));
        var codeColumns = CodeColumns().ToList();
        var changesInCode = codeColumns.Zip(codeColumns.Skip(1), (a, b) => a != b).Count(change => change);
        Assert.Equal(changesInCode, row.Zip(row.Skip(1), (a, b) => a != b).Count(change => change));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(13)]
    [InlineData(17)]
    [InlineData(30)]
    [InlineData(33)]
    public void A_picture_of_thin_lines_that_is_made_smaller_keeps_the_lines(int widthPt)
    {
        // The pixels that each pixel of the output covers are averaged: the output is within 90 grey levels of that average at every pixel, where
        // taking one pixel in so many (nearest-neighbour) is 118 or more from it and loses bars altogether.
        using var fonts = TestFonts.Collection();
        var columns = CodeColumns();
        var row = CodeRow(fonts, widthPt);

        var worst = 0.0;
        for (var o = 0; o < widthPt; o++)
        {
            double from = o * (double)columns.Length / widthPt, to = (o + 1) * (double)columns.Length / widthPt, sum = 0;
            for (var source = (int)Math.Floor(from); source < Math.Ceiling(to); source++)
            {
                sum += columns[source] * (Math.Min(to, source + 1) - Math.Max(from, source));
            }

            worst = Math.Max(worst, Math.Abs(row[o] - (sum / (to - from))));
        }

        Assert.True(worst <= 90, $"the output is {worst} grey levels from the average of the pixels that it covers");
    }

    [Fact]
    public void The_pixels_are_taken_as_they_are_from_a_size_of_one_pixel_for_a_pixel_up_and_are_averaged_below_it()
    {
        Assert.Equal(new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), SkiaDisplayListRenderer.Sampling(1));
        Assert.Equal(new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), SkiaDisplayListRenderer.Sampling(7.5f));
        Assert.Equal(new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), SkiaDisplayListRenderer.Sampling(0.999f));
        Assert.Equal(new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), SkiaDisplayListRenderer.Sampling(0.05f));
    }

    [Fact]
    public void The_size_of_a_picture_is_judged_by_the_dpi_of_the_page_image()
    {
        // The same picture and box: at 72 dpi the code of 39 pixels is made larger in a box of 60 pt (sharp), and at 36 dpi it is 30 pixels wide,
        // made smaller (averaged: some pixels are grey).
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, Code(), width: 60, height: 60);

        using var larger = Raster(document, 72);
        using var smaller = Raster(document, 36);

        Assert.All(Enumerable.Range(0, 60), x => Assert.True(Pixel(larger, x, 30).R is 0 or 255));
        Assert.Contains(Enumerable.Range(0, 30), x => Pixel(smaller, x, 15).R is not (0 or 255));
    }

    // ---- other kinds of picture -------------------------------------------------------------------------------------------------

    [Fact]
    public void A_cmyk_jpeg_is_drawn_when_the_decoder_takes_it_and_its_colours_are_those_of_the_file()
    {
        // Measured: Skia decodes a JPEG of four components (an Adobe one with inverted values, such as this) to RGB, so it is not refused when it is
        // loaded. The left half of the file is cyan and the right half is yellow. The PDF has the pixels (the file is not passed through: its colours
        // are not RGB).
        using var fonts = TestFonts.Collection();
        var file = TestImages.CmykJpeg();
        var image = TestImages.Load(file);
        var document = Pages(fonts, image, width: 8, height: 8);

        using var raster = Raster(document);
        var pdf = Pdf(document);

        Assert.Equal((8, 8), (image.PixelWidth, image.PixelHeight));
        var cyan = Pixel(raster, 1, 4);
        var yellow = Pixel(raster, 6, 4);
        Assert.True(cyan is { R: < 80, G: > 150, B: > 150 }, $"cyan on the left: {cyan}");
        Assert.True(yellow is { R: > 200, G: > 200, B: < 100 }, $"yellow on the right: {yellow}");
        Assert.True(pdf.AsSpan().IndexOf(file) < 0);
        var dictionary = Assert.Single(ImageDictionaries(pdf));
        Assert.DoesNotContain("/DeviceCMYK", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
        Assert.DoesNotContain("/DCTDecode", dictionary, StringComparison.Ordinal);
        using var read = PdfDocument.Open(pdf);
        Assert.True(Assert.Single(read.GetPage(1).GetImages()).TryGetBytesAsMemory(out var samples));
        Assert.Equal(8 * 8 * 3, samples.Length); // three channels: red, green and blue
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    [InlineData(4, 2)]
    [InlineData(6, 4)]
    public void Every_kind_of_png_is_drawn_in_colour_and_in_grey(int colourType, int channels)
    {
        using var fonts = TestFonts.Collection();
        var kind = (TestImages.PngKind)colourType;
        var file = TestImages.Png(4, 4, kind, (x, _) => Enumerable.Repeat((byte)(60 * (x + 1)), channels).ToArray());
        if (channels is 2 or 4)
        {
            // The last channel is the alpha: fully opaque, so that what is drawn is the grey that the colour channels give.
            file = TestImages.Png(4, 4, kind, (x, _) => [.. Enumerable.Repeat((byte)(60 * (x + 1)), channels - 1), 255]);
        }

        var document = Pages(fonts, TestImages.Load(file), width: 4, height: 4);
        var grey = Pages(fonts, TestImages.Load(file), gray: true, width: 4, height: 4);

        using var colour = Raster(document);
        using var tone = Raster(grey);

        for (var x = 0; x < 4; x++)
        {
            var value = 60 * (x + 1);
            Assert.Equal((value, value, value, 255), Pixel(colour, x, 1));
            Assert.Equal((value, value, value, 255), Pixel(tone, x, 1));
        }
    }

    // ---- two outputs at once and after one another ---------------------------------------------------------------------------------

    private static Document Mixed(FontCollection fonts)
    {
        var png = TestImages.Load(TestImages.FourColours(8, 8));
        var jpeg = TestImages.Load(TestImages.Jpeg(16, 16, (x, y) => new SKColor((byte)(x * 16), (byte)(y * 16), 128)));
        var faded = TestImages.Load(PictureSample.Faded());
        var document = NewDocument(fonts);
        for (var i = 0; i < 3; i++)
        {
            var page = document.AddPage(PageSize.A5, Length.Mm(10));
            page.AddImage(new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = png });
            page.AddImage(new ImageBox { X = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(40), Image = png, Grayscale = true });
            page.AddImage(new ImageBox { Y = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(40), Image = jpeg });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(50), Y = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(40), Image = jpeg, Grayscale = true,
            });
            page.AddImage(new ImageBox { Y = Length.Pt(100), Width = Length.Pt(40), Height = Length.Pt(40), Image = faded, Grayscale = i == 1 });
        }

        return document;
    }

    [Fact]
    public void Two_outputs_at_once_are_the_same_bytes()
    {
        using var fonts = TestFonts.Collection();
        var document = Mixed(fonts);
        var pdf = Pdf(document);
        var png = document.RenderPage(1, 96);

        ConcurrentWork.Run(8, worker =>
        {
            for (var round = 0; round < 3; round++)
            {
                if ((worker + round) % 2 == 0)
                {
                    Assert.Equal(pdf, Pdf(document));
                }
                else
                {
                    Assert.Equal(png, document.RenderPage(1, 96));
                }
            }
        });
    }

    [Fact]
    public void Separate_documents_that_share_one_image_make_the_same_bytes_at_once()
    {
        using var fonts = TestFonts.Collection();
        var image = TestImages.Load(TestImages.FourColours(8, 8));
        var expected = Pdf(Pages(fonts, image, pages: 3));

        ConcurrentWork.Run(8, _ =>
        {
            for (var round = 0; round < 3; round++)
            {
                Assert.Equal(expected, Pdf(Pages(fonts, image, pages: 3)));
            }
        });
    }

    [Fact]
    public async Task The_pdf_with_pictures_is_the_same_bytes_each_time_and_by_the_two_ways_to_save()
    {
        using var fonts = TestFonts.Collection();
        var document = Mixed(fonts);
        var first = Pdf(document);
        using var async = new MemoryStream();
        await document.SavePdfAsync(async);

        Assert.Equal(first, Pdf(document));
        Assert.Equal(first, async.ToArray());
        Assert.Equal(document.RenderPage(0, 96), document.RenderPage(0, 96));
    }

    // ---- a picture that cannot be drawn ------------------------------------------------------------------------------------------

    // An image whose bytes are no picture, which a file that was loaded cannot be (the constructor is for tests), and an image whose size is not the
    // size of what its file holds.
    private static DocumentImage Undrawable(bool wrongSize = false) => wrongSize
        ? new DocumentImage(TestImages.FourColours(8, 8), ImageFormat.Png, 9, 9)
        : new DocumentImage(Encoding.ASCII.GetBytes("These bytes are no picture at all."), ImageFormat.Png, 3, 3);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_picture_that_cannot_be_decoded_is_refused_by_every_output_and_nothing_is_written(bool wrongSize)
    {
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, Undrawable(wrongSize));
        using var stream = new MemoryStream();

        Assert.Throws<HattatImageException>(() => document.SavePdf(stream));
        Assert.Throws<HattatImageException>(() => document.SavePdfAsync(stream).GetAwaiter().GetResult());
        Assert.Throws<HattatImageException>(() => document.RenderPage(0));
        Assert.Throws<HattatImageException>(() => document.RenderPage(0, stream));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void A_picture_in_grey_that_cannot_be_decoded_is_refused_too()
    {
        using var fonts = TestFonts.Collection();
        var document = Pages(fonts, Undrawable(), gray: true);

        Assert.Throws<HattatImageException>(() => document.SavePdf(new MemoryStream()));
        Assert.Throws<HattatImageException>(() => document.RenderPage(0));
    }

    [Fact]
    public void The_message_of_a_picture_that_cannot_be_decoded_names_the_format_and_nothing_of_its_bytes()
    {
        using var fonts = TestFonts.Collection();

        var failure = Assert.Throws<HattatImageException>(() => Pages(fonts, Undrawable()).SavePdf(new MemoryStream()));

        Assert.Contains("PNG", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("no picture at all", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_that_has_a_picture_is_not_drawn_without_the_images()
    {
        using var fonts = TestFonts.Collection();
        var page = Pages(fonts, Solid(1, 2, 3)).BuildDisplayLists()[0];
        using var typefaces = new SkiaTypefaceCache([page], subset: false);
        using var surface = SKSurface.Create(new SKImageInfo(10, 10));

        var failure = Assert.Throws<ArgumentException>(() => SkiaDisplayListRenderer.Draw(surface.Canvas, page, typefaces, PartOrder.Text));

        Assert.Equal("images", failure.ParamName);
    }

    // ---- the images of Skia ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_picture_and_its_tone_are_one_image_for_each_and_the_same_one_wherever_it_is_asked_for()
    {
        using var fonts = TestFonts.Collection();
        var document = Mixed(fonts);
        var pages = document.BuildDisplayLists();
        var colour = pages.SelectMany(page => page.Items.OfType<ImageItem>()).First(item => !item.Grayscale).Image;
        using var cache = new SkiaImageCache(pages);

        var first = cache.Get(colour, grayscale: false);
        var grey = cache.Get(colour, grayscale: true);

        Assert.Same(first, cache.Get(colour, grayscale: false));
        Assert.Same(grey, cache.Get(colour, grayscale: true));
        Assert.NotSame(first, grey);
        Assert.Equal((colour.PixelWidth, colour.PixelHeight), (first.Width, first.Height));
        Assert.Equal((colour.PixelWidth, colour.PixelHeight), (grey.Width, grey.Height));
    }

    [Fact]
    public void A_picture_that_the_pages_do_not_have_is_not_in_the_cache_and_a_cache_that_is_disposed_gives_nothing()
    {
        using var fonts = TestFonts.Collection();
        var pages = Pages(fonts, Solid(1, 2, 3)).BuildDisplayLists();
        var inside = pages[0].Items.OfType<ImageItem>().Single().Image;
        var cache = new SkiaImageCache(pages);

        Assert.Throws<ArgumentException>(() => cache.Get(Solid(3, 2, 1), grayscale: false));
        Assert.Throws<ArgumentException>(() => cache.Get(inside, grayscale: true));
        Assert.Throws<ArgumentNullException>(() => cache.Get(null!, grayscale: false));
        cache.Dispose();
        cache.Dispose(); // more than once is allowed
        Assert.Throws<ObjectDisposedException>(() => cache.Get(inside, grayscale: false));
    }

    [Fact]
    public void A_cache_of_pages_with_no_pictures_is_empty_and_pages_are_not_null()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A5, Length.Mm(10));

        using var cache = new SkiaImageCache(document.BuildDisplayLists());

        Assert.Throws<ArgumentNullException>(() => new SkiaImageCache(null!));
    }

    [Fact]
    public void A_picture_in_grey_that_is_opaque_is_one_channel_and_one_that_is_not_keeps_its_alpha()
    {
        using var fonts = TestFonts.Collection();
        var opaque = TestImages.Load(TestImages.FourColours());
        var faded = TestImages.Load(PictureSample.Faded());
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A5, Length.Zero);
        page.AddImage(new ImageBox { Width = Length.Pt(4), Height = Length.Pt(4), Image = opaque, Grayscale = true });
        page.AddImage(new ImageBox { Y = Length.Pt(10), Width = Length.Pt(4), Height = Length.Pt(4), Image = faded, Grayscale = true });
        using var cache = new SkiaImageCache(document.BuildDisplayLists());

        var one = cache.Get(opaque, grayscale: true);
        var two = cache.Get(faded, grayscale: true);

        Assert.Equal(SKColorType.Gray8, one.ColorType);
        Assert.Equal(SKAlphaType.Unpremul, two.AlphaType);
    }
}
