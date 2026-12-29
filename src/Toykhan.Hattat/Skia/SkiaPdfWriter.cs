using SkiaSharp;
using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// Writes display lists as a PDF with Skia. Skia writes to a <see cref="SkiaPdfBuffer"/>, never to the stream of the caller: a stream that cannot
/// seek, or that fails, would end the process from inside a native call. The bytes are copied to the stream by managed code, all at the end for
/// <see cref="Write(IReadOnlyList{DisplayList}, Stream, PdfInformation?)"/>, which holds the whole file until then, and after each page for
/// <see cref="WriteAsync(IReadOnlyList{DisplayList}, Stream, CancellationToken, IProgress{int}?, PdfInformation?)"/>, which lets go of the bytes that
/// it has copied, so that it holds one page (and at the end the fonts and the table of the file) and not the file.
/// </summary>
/// <remarks>
/// The file has the information that the document was given (<see cref="PdfInformation"/>) and nothing else: no producer, no date of a change, and no
/// time of the machine, so the same pages and information give the same bytes each time. A document with no information is made with the default
/// metadata of Skia, which is empty and has no date, and writes nothing (a metadata that is made with a producer of its own is another matter).
/// </remarks>
internal static class SkiaPdfWriter
{
    /// <summary>Writes the pages as a PDF to the stream, in one write when the file is done. Nothing is written if a page cannot be made.</summary>
    /// <exception cref="ObjectDisposedException">The font collection of a font has been disposed.</exception>
    public static void Write(IReadOnlyList<DisplayList> pages, Stream stream, PdfInformation? information = null) =>
        Write(pages, stream, static () => new SkiaPdfBuffer(), information);

    /// <summary>
    /// The same, with the buffer that Skia writes to made by <paramref name="newBuffer"/>: the way for a test to give a buffer that fails after
    /// some number of writes, as one that is out of memory does.
    /// </summary>
    internal static void Write(IReadOnlyList<DisplayList> pages, Stream stream, Func<SkiaPdfBuffer> newBuffer, PdfInformation? information = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(newBuffer);

        using var typefaces = new SkiaTypefaceCache(pages, subset: true);
        using var images = new SkiaImageCache(pages);
        using var buffer = newBuffer();
        using (var document = CreateDocument(buffer, information))
        {
            try
            {
                for (var i = 0; i < pages.Count; i++)
                {
                    DrawPage(document, pages, i, typefaces, images, buffer, information);
                }

                document.Close();
            }
            catch
            {
                document.Abort();
                throw;
            }
        }

        // The array of the buffer is written as it is, so that no copy of the file is made for a stream that takes arrays.
        buffer.ThrowIfFailed();
        if (buffer.Length > 0)
        {
            stream.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
    }

    /// <summary>
    /// Writes the pages as a PDF to the stream, page by page: each page is drawn in the context of the caller, its bytes are written to the stream
    /// (and awaited), and then <paramref name="progress"/> is told how many pages are done. The token is looked at before each page.
    /// </summary>
    public static Task WriteAsync(
        IReadOnlyList<DisplayList> pages, Stream stream, CancellationToken cancellationToken, IProgress<int>? progress,
        PdfInformation? information = null) =>
        WriteAsync(pages, stream, cancellationToken, progress, static () => new SkiaPdfBuffer(), information);

    /// <summary>
    /// The same, with the buffer that Skia writes to made by <paramref name="newBuffer"/> (see
    /// <see cref="Write(IReadOnlyList{DisplayList}, Stream, Func{SkiaPdfBuffer}, PdfInformation?)"/>).
    /// </summary>
    internal static Task WriteAsync(
        IReadOnlyList<DisplayList> pages, Stream stream, CancellationToken cancellationToken, IProgress<int>? progress, Func<SkiaPdfBuffer> newBuffer,
        PdfInformation? information = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(newBuffer);
        return WritePagesAsync(pages, stream, cancellationToken, progress, newBuffer, information);
    }

    private static async Task WritePagesAsync(
        IReadOnlyList<DisplayList> pages, Stream stream, CancellationToken cancellationToken, IProgress<int>? progress, Func<SkiaPdfBuffer> newBuffer,
        PdfInformation? information)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var typefaces = new SkiaTypefaceCache(pages, subset: true);
        using var images = new SkiaImageCache(pages);
        using var buffer = newBuffer();
        using var document = CreateDocument(buffer, information);
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DrawPage(document, pages, i, typefaces, images, buffer, information);
                buffer.ThrowIfFailed();
                await CopyPending(buffer, stream, cancellationToken);
                progress?.Report(i + 1);
            }

            document.Close();
            buffer.ThrowIfFailed();
            await CopyPending(buffer, stream, cancellationToken);
        }
        catch
        {
            document.Abort();
            throw;
        }
    }

    // Writes what the buffer holds to the stream, and lets it go: the buffer keeps nothing that the stream has.
    private static async ValueTask CopyPending(SkiaPdfBuffer buffer, Stream stream, CancellationToken cancellationToken)
    {
        var pending = buffer.Pending;
        if (pending.Length > 0)
        {
            await stream.WriteAsync(pending, cancellationToken);
        }

        buffer.Release();
    }

    private static SKDocument CreateDocument(SkiaPdfBuffer buffer, PdfInformation? information) =>
        SKDocument.CreatePdf(buffer, information?.Metadata() ?? SKDocumentPdfMetadata.Default)
        ?? throw new InvalidOperationException("The drawing backend could not start a PDF document.");

    // The step of one page, for both ways of writing.
    private static void DrawPage(
        SKDocument document, IReadOnlyList<DisplayList> pages, int index, SkiaTypefaceCache typefaces, SkiaImageCache images, SkiaPdfBuffer buffer,
        PdfInformation? information)
    {
        var page = pages[index];
        var canvas = document.BeginPage(page.WidthFixed / 64f, page.HeightFixed / 64f)
            ?? throw new InvalidOperationException("The drawing backend could not start a page.");
        SkiaDisplayListRenderer.Draw(canvas, page, typefaces, PartOrder.Text, images, links: true);
        document.EndPage();

        // The information is at the start of the file, which is made with the first page: the date is put right before any byte of it is out.
        if (index == 0)
        {
            information?.WriteDate(buffer);
        }
    }
}
