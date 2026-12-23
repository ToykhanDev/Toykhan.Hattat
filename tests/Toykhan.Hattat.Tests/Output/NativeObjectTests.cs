using System.Runtime;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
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
}
