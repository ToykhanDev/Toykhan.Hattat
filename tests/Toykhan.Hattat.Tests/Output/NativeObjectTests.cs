using System.Runtime;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// Skia's native objects (typefaces, documents, canvases, surfaces, images, data, fonts, paints) are alive until they are disposed, and a
/// finalizer is not what the library may rely on: a server that saves many documents would take its memory from the garbage collector's
/// queue. Each path of the outputs is run, and what is alive afterwards is what was alive before, by type.
/// </summary>
[Collection(NativeObjects.CollectionName)]
public class NativeObjectTests
{
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };

    private static void AssertNoneLeft(string path, Action work)
    {
        var measurement = NativeObjects.Measure(work);
        var left = NativeObjects.Left(measurement);
        Assert.True(left.Count == 0, $"{path}: left alive: {string.Join(", ", left.Select(pair => $"{pair.Key} x{pair.Value}"))}");
    }

    private static Document ManyPages(FontCollection fonts, int pages)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts });
        for (var i = 1; i <= pages; i++)
        {
            document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(200), Text = $"Page number {i}", Style = Style });
        }

        return document;
    }

    [Fact]
    public void The_count_sees_an_object_that_is_not_disposed()
    {
        // The count itself is checked: an object that is made and not disposed is seen, and one that is disposed is not.
        var kept = new List<SkiaSharp.SKData>();
        var measurement = NativeObjects.Measure(() => kept.Add(SkiaSharp.SKData.CreateCopy(new byte[] { 1, 2, 3 })));
        Assert.Equal(1, NativeObjects.Left(measurement).GetValueOrDefault("SKData"));
        kept.ForEach(data => data.Dispose());

        AssertNoneLeft("an object that is disposed", () => SkiaSharp.SKData.CreateCopy(new byte[] { 1, 2, 3 }).Dispose());
    }

    // The number of the objects that are left for the finalizer moves by a handful from one measurement to the next, whatever the work is. Work that
    // left one object for each of 100 things moves it by 100 or more.
    private const int ManyMore = 50;

    [Fact]
    public void The_count_for_the_finalizer_sees_a_paint_that_is_not_disposed()
    {
        var kept = NativeObjects.LeftForTheFinalizer(() => new SkiaSharp.SKPaint().Dispose());
        var left = NativeObjects.LeftForTheFinalizer(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                _ = new SkiaSharp.SKPaint();
            }
        });

        Assert.True(left - kept > ManyMore, $"{left} after 100 paints that were left, {kept} after one that was disposed");
    }

    // A page with an item of one kind, the given number of times.
    private static DisplayList Repeated(string kind, int times, FontFace face, DocumentImage picture)
    {
        var shape = new PathShape([PathVerb.Move, PathVerb.Line, PathVerb.Line], [640, 640, 1280, 640, 1280, 1280]);
        var run = HarfBuzzShaper.Shape(face, "shelf", 10, RunDirection.LeftToRight);
        DisplayItem Item() => kind switch
        {
            "path" => new PathItem(shape, Color.Black, EvenOdd: false, Color.Black, new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, [], 0)),
            "dashed path" => new PathItem(
                shape, Color.Transparent, EvenOdd: false, Color.Black, new PathStroke(64, StrokeCap.Butt, StrokeJoin.Miter, 4, [128, 64], 0)),
            "group" => new GroupItem(null, 0, 0, 0, 128, [new RectItem(64, 64, 640, 640, Color.Black, Color.Transparent, 0)]),
            "line" => new LineItem(640, 640, 1280, 640, 64, Color.Black),
            "dashed line" => new LineItem(640, 640, 1280, 640, 64, Color.Black, 128, 64),
            "link" => new LinkItem(640, 640, 640, 640, "https://example.com/books"),
            "rectangle" => new RectItem(640, 640, 640, 640, Color.Black, Color.Black, 64),
            "picture" => new ImageItem(picture, 640, 640, 640, 640, Grayscale: false, Alpha: 128),
            "text" => new GlyphRunItem(run, 640, 1280, Color.Black),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return new DisplayList(100 * 64, 100 * 64, Enumerable.Range(0, times).Select(_ => Item()).ToList());
    }

    // The paints, paths and path builders of an item are not in the table of SkiaSharp: an item that left one for the finalizer would leave more of
    // them the more often it is drawn.
    [Theory]
    [InlineData("path")]
    [InlineData("dashed path")]
    [InlineData("group")]
    [InlineData("line")]
    [InlineData("dashed line")]
    [InlineData("link")]
    [InlineData("rectangle")]
    [InlineData("picture")]
    [InlineData("text")]
    public void Drawing_an_item_many_times_leaves_no_more_for_the_finalizer_than_drawing_it_once(string kind)
    {
        using var face = TestFonts.Latin();
        var picture = TestImages.Load(TestImages.FourColours(8, 8));
        var once = Repeated(kind, 1, face, picture);
        var often = Repeated(kind, 101, face, picture);
        var size = new PageSize(Length.Pt(100), Length.Pt(100));

        foreach (var (output, draw) in new (string, Action<DisplayList>)[]
        {
            ("PDF", page => SkiaPdfWriter.Write([page], new MemoryStream())),
            ("PNG", page => SkiaImageRenderer.RenderPng(page, size, 72)),
        })
        {
            var expected = NativeObjects.LeftForTheFinalizer(() => draw(once));
            var actual = NativeObjects.LeftForTheFinalizer(() => draw(often));
            Assert.True(actual - expected < ManyMore, $"{kind} in {output}: {actual} left for the finalizer after 101 items, {expected} after one");
        }
    }

    [Fact]
    public void The_measurement_fails_when_the_work_takes_more_memory_than_the_region_has()
    {
        // A region in which the collector does not run ends by itself when the work takes more than it has. The collection that comes then finalizes the
        // objects that the work left behind, and the count would be of what the finalizer left: a green that proves nothing. So the measurement fails.
        var failure = Assert.ThrowsAny<XunitException>(() => NativeObjects.Measure(() => TakeMemory(NativeObjects.RegionBytes + (16 * 1024 * 1024))));

        Assert.Contains("garbage collector", failure.Message, StringComparison.Ordinal);
        Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode); // the collector is let go again

        AssertNoneLeft("a measurement after the one that failed", () => SkiaSharp.SKData.CreateCopy(new byte[] { 1, 2, 3 }).Dispose());
    }

    [Fact]
    public void The_measurement_fails_when_the_work_ends_the_region_without_a_collection()
    {
        // Nothing is collected here, so only the state of the collector says that it was let go during the work.
        var failure = Assert.ThrowsAny<XunitException>(() => NativeObjects.Measure(() =>
        {
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }));

        Assert.Contains("garbage collector", failure.Message, StringComparison.Ordinal);
        Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
    }

    // Takes the given number of bytes of managed memory in large blocks and lets them go again.
    private static void TakeMemory(long bytes)
    {
        const int Block = 4 * 1024 * 1024;
        var blocks = new List<byte[]>();
        for (long taken = 0; taken < bytes; taken += Block)
        {
            blocks.Add(new byte[Block]);
        }

        GC.KeepAlive(blocks);
    }

    [Fact]
    public void A_pdf_that_is_saved_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        AssertNoneLeft("SavePdf", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("SavePdfAsync", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdfAsync(stream).GetAwaiter().GetResult();
            Assert.True(stream.Length > 0);
        });
    }

    // The information is handed to Skia in strings of its own when the PDF document is made.
    [Fact]
    public void A_pdf_with_the_information_of_a_document_leaves_no_native_object_alive()
    {
        var document = new Document(new DocumentOptions
        {
            Fonts = new FontCollection(),
            Title = "Shelf list",
            Author = "A. Reader",
            Subject = "Books",
            Keywords = "order, shelf",
            Creator = "Book Corner",
            Created = new DateTimeOffset(2025, 3, 4, 5, 6, 7, TimeSpan.Zero),
        });
        document.AddPage(PageSize.A5, Length.Zero);

        AssertNoneLeft("SavePdf", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("SavePdfAsync", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdfAsync(stream).GetAwaiter().GetResult();
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("the stream fails", () => Assert.Throws<IOException>(() => document.SavePdf(new FailingStream(0))));
    }

    [Fact]
    public void A_pdf_that_cannot_be_saved_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        var manyPages = ManyPages(fonts, 20);

        AssertNoneLeft("the stream fails at the end of SavePdf", () => Assert.Throws<IOException>(() => document.SavePdf(new FailingStream(0))));
        AssertNoneLeft("the stream fails in the middle of SavePdfAsync", () =>
            Assert.Throws<IOException>(() => manyPages.SavePdfAsync(new FailingStream(2500)).GetAwaiter().GetResult()));
        AssertNoneLeft("SavePdfAsync is cancelled between pages", () =>
        {
            using var cancellation = new CancellationTokenSource();
            var progress = new InlineProgress(value =>
            {
                if (value == 2)
                {
                    cancellation.Cancel();
                }
            });
            Assert.Throws<OperationCanceledException>(() => manyPages.SavePdfAsync(new MemoryStream(), cancellation.Token, progress).GetAwaiter().GetResult());
        });
        AssertNoneLeft("the token is cancelled at the start", () =>
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(() => document.SavePdfAsync(new MemoryStream(), cancellation.Token).GetAwaiter().GetResult());
        });
        AssertNoneLeft("the arguments are bad", () =>
        {
            Assert.Throws<ArgumentNullException>(() => document.SavePdf(null!));
            Assert.Throws<InvalidOperationException>(() => new Document(new DocumentOptions { Fonts = fonts }).SavePdf(new MemoryStream()));
        });
    }

    [Fact]
    public void A_pdf_whose_last_write_fails_after_the_document_is_closed_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        int length;
        using (var whole = new MemoryStream())
        {
            document.SavePdf(whole);
            length = (int)whole.Length;
        }

        // The stream takes all but the last byte: what the pages give is written, and the write of what the PDF writer puts at the end of the file
        // (made when the document has been closed, in one piece) is the one that fails. The writer then handles the failure with a document that is closed.
        AssertNoneLeft("the last write of SavePdfAsync fails", () =>
        {
            var stream = new FailingStream(length - 1);
            var progress = new InlineProgress();

            Assert.Throws<IOException>(() => document.SavePdfAsync(stream, CancellationToken.None, progress).GetAwaiter().GetResult());

            Assert.Equal([1, 2], progress.Values); // every page was written and reported: the write that failed is the one after the document was closed
            Assert.Equal(1, stream.FailedWrites);
            Assert.InRange(stream.Taken, 1, length - 1);
        });
    }

    [Fact]
    public void A_page_that_cannot_be_drawn_leaves_no_native_object_alive()
    {
        // The last page has an item that the drawing does not know, so the writer fails inside the page, with the typefaces made, the document open
        // and pages already drawn: once in the writer that makes the file in one go, and once in the one that goes page by page.
        using var fonts = TestFonts.Collection();
        var pages = SampleDocument.Build(fonts).BuildDisplayLists().Append(new DisplayList(300 * 64, 100 * 64, [new StrangeItem()])).ToList();

        AssertNoneLeft("Write: a page cannot be drawn", () =>
        {
            using var stream = new MemoryStream();
            Assert.Throws<NotSupportedException>(() => SkiaPdfWriter.Write(pages, stream));
            Assert.Equal(0, stream.Length);
        });
        AssertNoneLeft("WriteAsync: a page cannot be drawn", () =>
        {
            using var stream = new MemoryStream();
            var progress = new InlineProgress();
            Assert.Throws<NotSupportedException>(() => SkiaPdfWriter.WriteAsync(pages, stream, CancellationToken.None, progress).GetAwaiter().GetResult());
            Assert.Equal([1, 2], progress.Values); // the two pages before the strange one were done
        });
    }

    private sealed record StrangeItem : DisplayItem;

    [Fact]
    public void A_page_image_that_is_rendered_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        AssertNoneLeft("RenderPage to an array", () => Assert.True(document.RenderPage(0, 72).Length > 0));
        AssertNoneLeft("RenderPage to a stream", () =>
        {
            using var stream = new MemoryStream();
            document.RenderPage(1, stream, 96);
            Assert.True(stream.Length > 0);
        });
    }

    [Fact]
    public void A_page_image_that_cannot_be_rendered_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);

        AssertNoneLeft("the stream fails", () => Assert.Throws<IOException>(() => document.RenderPage(0, new FailingStream(0), 72)));
        AssertNoneLeft("the dpi is not allowed", () =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(0, 2400)); // more than 100 megapixels
            Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(5));
        });
    }

    [Fact]
    public void Output_of_a_document_whose_fonts_are_disposed_leaves_no_native_object_alive()
    {
        var fonts = TestFonts.Collection();
        var document = SampleDocument.Build(fonts);
        fonts.Dispose();

        AssertNoneLeft("SavePdf", () => Assert.Throws<ObjectDisposedException>(() => document.SavePdf(new MemoryStream())));
        AssertNoneLeft("RenderPage", () => Assert.Throws<ObjectDisposedException>(() => document.RenderPage(0)));
    }

    // ---- pictures ---------------------------------------------------------------------------------------------------------------

    // Pages that have pictures of both formats, in colour and in grey, with and without transparency: what the images of Skia are made of.
    private static Document WithPictures(FontCollection fonts, int pages = 3, params DocumentImage[] more)
    {
        var png = TestImages.Load(TestImages.FourColours(8, 8));
        var jpeg = TestImages.Load(TestImages.Jpeg(16, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 16), (byte)(y * 16), 128)));
        var faded = TestImages.Load(PictureSample.Faded());
        // A grey of one channel that has a profile: it is remade as pixels of the sRGB space, and the read of the colour space of the file gives a
        // wrapper that is left to the finalizer if nobody disposes it.
        var greyProfile = TestImages.Load(TestImages.PngGrayWithProfile(128, 1.8));
        // The same of a JPEG that asks for a turn (it is remade too). The codec that finds the turn is not among the objects that the harness
        // counts, so this test does not see whether it is released.
        var greyJpegTurned = TestImages.Load(TestImages.WithExifOrientation(TestImages.JpegGrayWithProfile(128, 1.8), 6));
        var webpFile = TestImages.WebP(16, 8, (x, _) => x < 8 ? SkiaSharp.SKColors.Red : SkiaSharp.SKColors.Blue, lossless: true);
        var webp = TestImages.Load(TestImages.WebP(16, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 16), (byte)(y * 16), 128)));
        var webpTurned = TestImages.Load(TestImages.WebPWithExifOrientation(webpFile, 16, 8, 6));
        var webpAnimated = TestImages.Load(TestImages.AnimatedWebP(16, 8, 16, 8, webpFile, webpFile));
        var document = new Document(new DocumentOptions { Fonts = fonts });
        for (var i = 0; i < pages; i++)
        {
            var page = document.AddPage(PageSize.A5, Length.Mm(10));
            page.AddText(new TextBox { Width = Length.Pt(200), Text = $"Page number {i + 1}", Style = Style });
            page.AddImage(new ImageBox { Y = Length.Pt(20), Width = Length.Pt(40), Height = Length.Pt(40), Image = png });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(50), Y = Length.Pt(20), Width = Length.Pt(40), Height = Length.Pt(40), Image = png, Grayscale = true,
            });
            page.AddImage(new ImageBox { Y = Length.Pt(70), Width = Length.Pt(40), Height = Length.Pt(40), Image = jpeg });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(50), Y = Length.Pt(70), Width = Length.Pt(40), Height = Length.Pt(40), Image = jpeg, Grayscale = true,
            });
            page.AddImage(new ImageBox { Y = Length.Pt(120), Width = Length.Pt(40), Height = Length.Pt(40), Image = faded, Grayscale = i == 1 });
            page.AddImage(new ImageBox { X = Length.Pt(50), Y = Length.Pt(120), Width = Length.Pt(40), Height = Length.Pt(40), Image = greyProfile });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(100), Y = Length.Pt(120), Width = Length.Pt(40), Height = Length.Pt(40), Image = greyProfile, Grayscale = true,
            });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(100), Y = Length.Pt(70), Width = Length.Pt(40), Height = Length.Pt(40), Image = greyJpegTurned,
            });
            // A WebP that is lossy, one with a turn and an animated one (their codec reads them when they are loaded and drawn), and a picture that
            // is covered (a group), stretched and faded.
            page.AddImage(new ImageBox { X = Length.Pt(150), Width = Length.Pt(40), Height = Length.Pt(40), Image = webp });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(150), Y = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(30), Image = webpTurned, Fit = ImageFit.Cover,
                Grayscale = true,
            });
            page.AddImage(new ImageBox
            {
                X = Length.Pt(150), Y = Length.Pt(90), Width = Length.Pt(40), Height = Length.Pt(30), Image = webpAnimated, Fit = ImageFit.Stretch,
                Opacity = 0.5,
            });
            foreach (var image in more)
            {
                page.AddImage(new ImageBox { Y = Length.Pt(170), Width = Length.Pt(40), Height = Length.Pt(40), Image = image });
            }
        }

        return document;
    }

    // The three ways an output of a document with pictures ends, each with its own check that every native object that the output made is released:
    // it is taken to its end, it is cancelled while the pages are drawn, and it fails (the stream fails, or a picture cannot be decoded).
    [Theory]
    [InlineData("success")]
    [InlineData("cancel")]
    [InlineData("error")]
    public void No_native_object_is_left_after_an_output(string ending)
    {
        using var fonts = TestFonts.Collection();
        var bytes = System.Text.Encoding.ASCII.GetBytes("These bytes are no picture.");
        var undrawable = new DocumentImage(bytes, Toykhan.Hattat.Documents.Images.ImageFormat.Png, 3, 3);
        var document = WithPictures(fonts, pages: 6, more: ending == "error" ? [undrawable] : []);

        AssertNoneLeft($"an output that ends in {ending}", () =>
        {
            switch (ending)
            {
                case "success":
                    using (var stream = new MemoryStream())
                    {
                        document.SavePdf(stream);
                        Assert.True(stream.Length > 0);
                    }

                    Assert.True(document.RenderPage(0, 96).Length > 0);
                    break;
                case "cancel":
                    using (var cancellation = new CancellationTokenSource())
                    {
                        var progress = new InlineProgress(value =>
                        {
                            if (value == 2)
                            {
                                cancellation.Cancel();
                            }
                        });
                        Assert.Throws<OperationCanceledException>(
                            () => document.SavePdfAsync(new MemoryStream(), cancellation.Token, progress).GetAwaiter().GetResult());
                    }

                    break;
                default:
                    Assert.Throws<HattatImageException>(() => document.SavePdf(new MemoryStream()));
                    Assert.Throws<HattatImageException>(() => document.RenderPage(0));
                    break;
            }
        });
        if (ending == "error")
        {
            var withoutIt = WithPictures(fonts, pages: 2);
            AssertNoneLeft("the stream fails", () => Assert.Throws<IOException>(() => withoutIt.SavePdf(new FailingStream(0))));
        }
    }

    [Fact]
    public void A_document_with_pictures_that_is_output_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = WithPictures(fonts);

        AssertNoneLeft("SavePdf", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("SavePdfAsync", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdfAsync(stream).GetAwaiter().GetResult();
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("RenderPage to an array", () => Assert.True(document.RenderPage(1, 96).Length > 0));
        AssertNoneLeft("RenderPage to a stream", () =>
        {
            using var stream = new MemoryStream();
            document.RenderPage(0, stream, 72);
            Assert.True(stream.Length > 0);
        });
    }

    [Fact]
    public void A_document_with_pictures_whose_output_is_cancelled_or_fails_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = WithPictures(fonts, pages: 20);

        AssertNoneLeft("SavePdfAsync is cancelled between pages", () =>
        {
            using var cancellation = new CancellationTokenSource();
            var progress = new InlineProgress(value =>
            {
                if (value == 2)
                {
                    cancellation.Cancel();
                }
            });
            Assert.Throws<OperationCanceledException>(
                () => document.SavePdfAsync(new MemoryStream(), cancellation.Token, progress).GetAwaiter().GetResult());
        });
        AssertNoneLeft("the token is cancelled at the start", () =>
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(() => document.SavePdfAsync(new MemoryStream(), cancellation.Token).GetAwaiter().GetResult());
        });
        AssertNoneLeft("the stream fails at the end of SavePdf", () => Assert.Throws<IOException>(() => document.SavePdf(new FailingStream(0))));
        AssertNoneLeft("the stream fails in the middle of SavePdfAsync", () =>
            Assert.Throws<IOException>(() => document.SavePdfAsync(new FailingStream(2500)).GetAwaiter().GetResult()));
        AssertNoneLeft("the stream fails in RenderPage", () => Assert.Throws<IOException>(() => document.RenderPage(0, new FailingStream(0), 72)));
    }

    [Fact]
    public void A_picture_that_cannot_be_decoded_leaves_no_native_object_alive_with_the_pictures_that_were_made_before_it()
    {
        // The images are made one after the other when the output starts: the one that fails comes after others that were made, and they are
        // released.
        using var fonts = TestFonts.Collection();
        var bytes = System.Text.Encoding.ASCII.GetBytes("These bytes are no picture.");
        var undrawable = new DocumentImage(bytes, Toykhan.Hattat.Documents.Images.ImageFormat.Png, 3, 3);
        var document = WithPictures(fonts, pages: 2, undrawable);

        AssertNoneLeft("SavePdf", () => Assert.Throws<HattatImageException>(() => document.SavePdf(new MemoryStream())));
        AssertNoneLeft("SavePdfAsync", () =>
            Assert.Throws<HattatImageException>(() => document.SavePdfAsync(new MemoryStream()).GetAwaiter().GetResult()));
        AssertNoneLeft("RenderPage", () => Assert.Throws<HattatImageException>(() => document.RenderPage(0)));
    }

    [Fact]
    public void A_picture_whose_size_is_not_the_size_of_its_file_leaves_no_native_object_alive()
    {
        // The image is made and then found not to have the size that the picture says it has: it is released, in colour and in grey, and so are the
        // images that were made before it.
        using var fonts = TestFonts.Collection();
        // The bytes are not those of another picture of the document: pictures of the same bytes are made once.
        var wrongSize = new DocumentImage(TestImages.FourColours(12, 12), Toykhan.Hattat.Documents.Images.ImageFormat.Png, 9, 9);
        var document = WithPictures(fonts, pages: 2, wrongSize);

        AssertNoneLeft("SavePdf", () => Assert.Throws<HattatImageException>(() => document.SavePdf(new MemoryStream())));
        AssertNoneLeft("RenderPage", () => Assert.Throws<HattatImageException>(() => document.RenderPage(0)));
        AssertNoneLeft("a picture in grey", () =>
        {
            var grey = new Document(new DocumentOptions { Fonts = fonts });
            grey.AddPage(PageSize.A5, Length.Mm(10)).AddImage(
                new ImageBox { Width = Length.Pt(40), Height = Length.Pt(40), Image = wrongSize, Grayscale = true });
            Assert.Throws<HattatImageException>(() => grey.SavePdf(new MemoryStream()));
        });
    }

    [Fact]
    public void A_page_with_pictures_that_cannot_be_drawn_leaves_no_native_object_alive()
    {
        // The last page has an item that the drawing does not know, so the writer fails inside a page, with the images of the pictures made.
        using var fonts = TestFonts.Collection();
        var pages = WithPictures(fonts, pages: 2).BuildDisplayLists().Append(new DisplayList(300 * 64, 100 * 64, [new StrangeItem()])).ToList();

        AssertNoneLeft("Write: a page cannot be drawn", () =>
            Assert.Throws<NotSupportedException>(() => SkiaPdfWriter.Write(pages, new MemoryStream())));
        AssertNoneLeft("WriteAsync: a page cannot be drawn", () =>
            Assert.Throws<NotSupportedException>(() =>
                SkiaPdfWriter.WriteAsync(pages, new MemoryStream(), CancellationToken.None, progress: null).GetAwaiter().GetResult()));
    }

    // ---- paths, groups, links and dashed lines ----------------------------------------------------------------------------------

    // Pages that have each of the items that a page of the public API cannot have yet: a path with a fill and a dashed stroke, a clipped and faded
    // group with a group in it, a dashed line, a faded picture, text and a link.
    private static List<DisplayList> WithPathsAndGroups(FontCollection fonts, params DisplayItem[] more)
    {
        var text = ManyPages(fonts, 1).BuildDisplayLists()[0].Items;
        var picture = TestImages.Load(TestImages.FourColours(8, 8));
        var shape = new PathShape([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Close], [64, 64, 640, 64, 640, 320, 320, 640, 64, 640]);
        var pen = new PathStroke(64, StrokeCap.Round, StrokeJoin.Round, 4, [128, 64], 32);
        var path = new PathItem(shape, Color.Black, EvenOdd: true, Color.Black, pen);
        var group = new GroupItem(64, 64, 6400, 6400, 128, [
            path,
            new GroupItem(null, 0, 0, 0, 100, [.. text, new ImageItem(picture, 64, 64, 640, 640, Grayscale: true, Alpha: 100), .. more]),
        ]);
        var line = new LineItem(64, 1280, 6400, 1280, 128, Color.Black, DashFixed: 384, GapFixed: 256);
        return [new DisplayList(200 * 64, 200 * 64, [path, group, line, new LinkItem(64, 64, 640, 640, "https://example.com/")])];
    }

    [Fact]
    public void An_output_with_paths_groups_dashes_and_links_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var pages = WithPathsAndGroups(fonts);
        var strange = WithPathsAndGroups(fonts, new StrangeItem());
        var size = new PageSize(Length.Pt(200), Length.Pt(200));

        AssertNoneLeft("Write", () =>
        {
            using var stream = new MemoryStream();
            SkiaPdfWriter.Write(pages, stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("WriteAsync", () =>
        {
            using var stream = new MemoryStream();
            SkiaPdfWriter.WriteAsync(pages, stream, CancellationToken.None, progress: null).GetAwaiter().GetResult();
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("RenderPng", () => Assert.True(SkiaImageRenderer.RenderPng(pages[0], size, 72).Length > 0));
        AssertNoneLeft("Write: something in a group cannot be drawn", () =>
            Assert.Throws<NotSupportedException>(() => SkiaPdfWriter.Write(strange, new MemoryStream())));
        AssertNoneLeft("RenderPng: something in a group cannot be drawn", () =>
            Assert.Throws<NotSupportedException>(() => SkiaImageRenderer.RenderPng(strange[0], size, 72)));
    }

    [Fact]
    public void An_output_with_dashed_lines_and_outlines_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(10));
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(200), Length.Zero, Length.Pt(2), Color.Black, LinePattern.Dashed);
        page.AddRectangle(new Rectangle
        {
            Width = Length.Pt(100), Height = Length.Pt(50), Fill = Color.White, Stroke = Color.Black, StrokeWidth = Length.Pt(2),
            StrokePattern = LinePattern.Dotted,
        });

        AssertNoneLeft("SavePdf", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("RenderPage", () => Assert.True(document.RenderPage(0, 72).Length > 0));
    }

    [Fact]
    public void Loading_an_image_leaves_no_native_object_alive_whether_it_is_taken_or_refused()
    {
        var png = TestImages.Png(40, 40, (x, y) => ((byte)(x * 6), (byte)(y * 6), (byte)(x + y), 255));
        var jpeg = TestImages.Jpeg(40, 40, (x, y) => new SkiaSharp.SKColor((byte)(x * 6), (byte)(y * 6), (byte)(x + y)));
        var damaged = (byte[])png.Clone();
        damaged[damaged.Length / 2] ^= 0xFF;

        AssertNoneLeft("Load: a PNG and a JPEG", () =>
        {
            Assert.Equal(40, TestImages.Load(png).PixelWidth);
            Assert.Equal(40, TestImages.Load(jpeg).PixelWidth);
            Assert.Equal(40, TestImages.Load(TestImages.WithExifOrientation(jpeg, 6)).PixelHeight);
        });
        AssertNoneLeft("Load: files that are refused", () =>
        {
            Assert.Throws<HattatImageException>(() => TestImages.Load(png[..(png.Length / 2)]));
            Assert.Throws<HattatImageException>(() => TestImages.Load(jpeg[..(jpeg.Length / 2)]));
            Assert.Throws<HattatImageException>(() => TestImages.Load(damaged));
            Assert.Throws<HattatImageException>(() => TestImages.Load(TestImages.Gif()));
            Assert.Throws<HattatImageException>(() => TestImages.Load([]));
            Assert.Throws<HattatImageException>(() => TestImages.Load(TestImages.PngHeaderOnly(20_000, 20_000)));
        });
    }

    [Fact]
    public void An_output_with_a_drawing_leaves_no_native_object_alive()
    {
        using var fonts = TestFonts.Collection();
        var document = SvgSample.Build(fonts).Document;

        AssertNoneLeft("SavePdf", () =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            Assert.True(stream.Length > 0);
        });
        AssertNoneLeft("RenderPage", () => Assert.True(document.RenderPage(0, 72).Length > 0));
    }
}
