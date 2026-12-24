using System.Collections.ObjectModel;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat;

/// <summary>
/// A document: pages, and on each page the text, lines and rectangles that are put on it. Text is laid out when it is added
/// (<see cref="Page.AddText(TextBox)"/> gives the layout back at once, so that its height can be used to place what comes next), and
/// the document keeps what is to be drawn.
/// </summary>
/// <remarks>
/// <para>
/// <b>Coordinates.</b> The origin of the coordinates of what is added to a page is the top left corner of its content area (the page
/// without its margins), and y grows downward. Where the page is drawn the margin is added. What lies outside the content area or the
/// page is not an error and is not cut: it is where it is put (outside the page it is not seen).
/// </para>
/// <para>
/// <b>Drawing order.</b> What is added to a page is drawn in the order in which it was added; the later lies over the earlier.
/// </para>
/// <para>
/// <b>Warnings.</b> What the library has to say about the fonts of the texts of all pages,
/// and about the parts of the SVG drawings on them that are not drawn, is in <see cref="Warnings"/>, each once.
/// </para>
/// <para>
/// <b>Threads.</b> A document is set up by one thread: adding pages, and text, lines and rectangles to them, is not supported on two threads at
/// once, nor while the document is written or drawn. A document whose setting up is done may be written (<see cref="SavePdf"/>,
/// <see cref="SavePdfAsync"/>) and drawn (<see cref="RenderPage(int)"/>) from any number of threads at the same time, and each call gives the same
/// bytes as a call that is alone. Different documents are independent: they may be built and drawn at the same time, also with one
/// <see cref="FontCollection"/>, which is not disposed while they are.
/// </para>
/// </remarks>
public sealed class Document
{
    // The resolution of the images that are asked for without one: that of a screen of 96 dpi.
    private const double DefaultDpi = 96;

    private readonly FontCollection _fonts;
    private readonly MissingGlyphBehavior _missingGlyphs;
    private readonly PdfInformation? _information;
    private readonly List<Page> _pages = [];
    private readonly ReadOnlyCollection<Page> _pagesView;
    private readonly List<HattatWarning> _warnings = [];
    private readonly ReadOnlyCollection<HattatWarning> _warningsView;
    private readonly HashSet<HattatWarning> _warningsSeen = [];

    /// <summary>Makes a document with no pages.</summary>
    /// <param name="options">The options. Their values are read now, and a change to the options later does not reach the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or its <see cref="DocumentOptions.Fonts"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="DocumentOptions.MissingGlyphs"/> is not one of the defined values.</exception>
    /// <exception cref="ArgumentException">
    /// A text of the information of the document (<see cref="DocumentOptions.Title"/> and the fields like it) has a surrogate that has no pair.
    /// </exception>
    public Document(DocumentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _fonts = options.Fonts ?? throw new ArgumentNullException(nameof(options), "The options have no font collection.");
        if (options.MissingGlyphs is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MissingGlyphs, "The behavior for missing characters is not one of the defined values.");
        }

        _missingGlyphs = options.MissingGlyphs;
        _information = PdfInformation.From(options);
        _pagesView = new ReadOnlyCollection<Page>(_pages);
        _warningsView = new ReadOnlyCollection<HattatWarning>(_warnings);
    }

    /// <summary>The pages, in the order in which they were added. The list shows the pages that are added later too.</summary>
    public IReadOnlyList<Page> Pages => _pagesView;

    /// <summary>
    /// What the library has to say about the fonts of the texts on all the pages (a character that no font has, a family that is not
    /// registered, a weight or a slant that a font has no face of, a variable font) and about the parts of the SVG drawings on them that are not
    /// drawn, in the order in which it was first said, and each warning once, however many texts or drawings have it. The list grows as texts and
    /// drawings are added.
    /// </summary>
    public IReadOnlyList<HattatWarning> Warnings => _warningsView;

    internal FontCollection Fonts => _fonts;

    internal MissingGlyphBehavior MissingGlyphs => _missingGlyphs;

    /// <summary>Adds a page with the same margin on all four edges.</summary>
    /// <param name="size">The size of the page.</param>
    /// <param name="margin">The margin: 0 or more, and less than half of both sides of the page.</param>
    /// <returns>The page, which is the last of <see cref="Pages"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a size that was made (it is the default value), or the margin is negative or leaves no content area.</exception>
    public Page AddPage(PageSize size, Length margin) => AddPage(size, margin, margin, margin, margin);

    /// <summary>Adds a page with a margin of its own on each edge.</summary>
    /// <param name="size">The size of the page.</param>
    /// <param name="left">The left margin; 0 or more.</param>
    /// <param name="top">The top margin; 0 or more.</param>
    /// <param name="right">The right margin; 0 or more.</param>
    /// <param name="bottom">The bottom margin; 0 or more.</param>
    /// <returns>The page, which is the last of <see cref="Pages"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not a size that was made (it is the default value), a margin is negative, or the margins together take all of a side: the
    /// left and the right margin must be less than the width, and the top and the bottom margin less than the height, so that the
    /// content area has a size.
    /// </exception>
    public Page AddPage(PageSize size, Length left, Length top, Length right, Length bottom)
    {
        if (!(size.Width.Points > 0) || !(size.Height.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The page size has no width or no height.");
        }

        CheckMargin(left, nameof(left));
        CheckMargin(top, nameof(top));
        CheckMargin(right, nameof(right));
        CheckMargin(bottom, nameof(bottom));
        if (left.Points + right.Points >= size.Width.Points)
        {
            throw new ArgumentOutOfRangeException(nameof(right), right, "The left and the right margin together must be less than the width of the page.");
        }

        if (top.Points + bottom.Points >= size.Height.Points)
        {
            throw new ArgumentOutOfRangeException(nameof(bottom), bottom, "The top and the bottom margin together must be less than the height of the page.");
        }

        var page = new Page(this, size, left, top, right, bottom);
        _pages.Add(page);
        return page;
    }

    /// <summary>Writes the document to a stream as a PDF: a page of the file for each page of the document.</summary>
    /// <param name="stream">The stream to write to. The file is written from the position that the stream is at, in one write when it is made; the stream is neither flushed nor closed. It need not be able to seek or to tell its length.</param>
    /// <remarks>
    /// <para>
    /// <b>What is in the file.</b> The text is text, in the order in which it is read, so that it can be selected, searched and copied, and what is
    /// read back is what was put in: the text of the source, character for character. A tab is read as a tab and a control character as itself
    /// (though they are drawn as a space and as nothing), and a character that no font has is drawn as the placeholder glyph of its font and is read
    /// as itself. There are two exceptions. First, U+0000 is not in the file: most readers take it for the end of a string, so the text is read back
    /// without it. Second, a surrogate that has no pair is not text, and is read back as U+FFFD, the replacement character. Each font that is used is
    /// in the file once, as a subset that has the glyphs of all the pages; a font with CFF outlines (usually an <c>.otf</c> file) is written as a
    /// Type 3 font. The size of a page is written in whole points, to the nearest (A4 is 595 x 842 pt), with what is drawn on it hanging from its top
    /// edge. The title, author, subject, keywords, creator and creation date are written when the options of the document give them (see
    /// <see cref="DocumentOptions.Title"/>); no producer is written and the clock is not read, so a document gives the same bytes every time it is
    /// saved.
    /// </para>
    /// <para>
    /// <b>Memory.</b> The file is made in memory and then written to the stream, so while it is made it is held whole: a file of 100 MB takes more than 100 MB
    /// until the save is done. The stream is never given to the drawing library, so a stream that fails or cannot seek is no danger to the process: the
    /// failure reaches the caller as an exception. The file is written to the stream when it is whole, so a document that cannot be made is not in the stream at all.
    /// </para>
    /// <para>
    /// <b>Synchronous writes.</b> The file is written with a synchronous write. A stream that does not allow one (the body of a response in ASP.NET Core
    /// refuses synchronous input and output unless the server is told to allow it) takes the file from <see cref="SavePdfAsync"/>.
    /// </para>
    /// <para>
    /// <b>Threads.</b> A document whose setting up is done may be saved from many threads at once, and every save gives the same bytes as one that is
    /// alone (see <see cref="Document"/>); so may documents that are saved at the same time, one on each thread, with one <see cref="FontCollection"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written to.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document has no page ("A document needs at least one page."), or the drawing backend failed (it could not start the file or a page, or has
    /// not written the field of the creation date as it is expected: a wrong date is not written).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be subset or read by the drawing library.</exception>
    /// <exception cref="IOException">The stream failed (whatever the stream throws is thrown as it is).</exception>
    public void SavePdf(Stream stream)
    {
        var lists = ListsToSave(stream);
        SkiaPdfWriter.Write(lists, stream, _information);
    }

    /// <summary>
    /// Writes the document to a stream as a PDF, page by page, and tells how many pages are done. It makes the same bytes as <see cref="SavePdf"/>.
    /// </summary>
    /// <param name="stream">The stream to write to, from the position that it is at. It is neither flushed nor closed, and it need not be able to seek.</param>
    /// <param name="cancellationToken">Looked at before each page, and given to the writes to the stream.</param>
    /// <param name="progress">Told the number of pages that are done, 1 up to the number of pages, after each page has been written to the stream.</param>
    /// <returns>A task that is done when the file is in the stream.</returns>
    /// <remarks>
    /// <para>
    /// <b>Where it runs.</b> The pages are not drawn on another thread: each is drawn where the method was called, and what comes after a write to the stream that
    /// does not finish at once continues in the synchronization context of the caller, as it does after any <c>await</c>. <paramref name="progress"/> is
    /// called there, synchronously, one value after the other, as the method goes on; a <see cref="Progress{T}"/> sends what it is told to the
    /// context that it was made in. Because the work goes on in the context of the caller, a caller whose context does one thing at a time (the thread of a user
    /// interface, or a context of ASP.NET before Core) has to <c>await</c> the task and must not wait for it with <c>.Wait()</c> or <c>.Result</c>: the work
    /// that is to go on in the context cannot while the context waits for it, and the two wait for each other for good. Code that is not asynchronous takes
    /// <see cref="SavePdf"/>.
    /// </para>
    /// <para>
    /// <b>What is written when.</b> The pages are written to the stream as they are made, and what the PDF writer puts at the end of a file (the fonts and the table of the
    /// file) when it is closed. If the token is cancelled or a write fails, the stream has the part that was written: <b>a part of a PDF, which is not a file that can be
    /// opened</b>; the stream is not cleaned up. <see cref="SavePdf"/> writes nothing unless the file is made whole.
    /// </para>
    /// <para>
    /// <b>Memory.</b> The file is made in memory and the bytes of each page are copied to the stream as soon as the page is made, and are then let go: what is
    /// held is the bytes of one page, and not the file. At the end, when the file is closed, the fonts and the table of the file are written, and those
    /// are held until they are copied (the fonts are most of a file of a few pages). The stream is never given to the drawing library, so a stream that
    /// fails or cannot seek is no danger to the process. The document is read when the method is called: pages and items that are added to it
    /// afterwards are not in the file.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written to.</exception>
    /// <exception cref="InvalidOperationException">The document has no page ("A document needs at least one page."). These three are thrown by the call, not by the task.</exception>
    /// <exception cref="InvalidOperationException">
    /// The drawing backend failed (it could not start the file or a page, or has not written the field of the creation date as it is expected). This
    /// one is thrown by the task.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was cancelled; no more pages are made after the one that was under way when it was.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be subset or read by the drawing library.</exception>
    /// <exception cref="IOException">The stream failed (whatever the stream throws is thrown as it is, by the task).</exception>
    public Task SavePdfAsync(Stream stream, CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        var lists = ListsToSave(stream);
        return SkiaPdfWriter.WriteAsync(lists, stream, cancellationToken, progress, _information);
    }

    /// <summary>Draws a page as an image of 96 dpi and gives the PNG file. See <see cref="RenderPage(int, double)"/>.</summary>
    /// <param name="pageIndex">The index of the page, from 0.</param>
    /// <returns>A PNG file.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not the index of a page, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be read by the drawing library.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend failed (it could not encode the image).</exception>
    /// <exception cref="OutOfMemoryException">The memory for the image is not there.</exception>
    public byte[] RenderPage(int pageIndex) => RenderPage(pageIndex, DefaultDpi);

    /// <summary>Draws a page as an image and gives the PNG file.</summary>
    /// <param name="pageIndex">The index of the page, from 0.</param>
    /// <param name="dpi">The resolution, from 1 to 2400 dots per inch (96, which is what <see cref="RenderPage(int)"/> takes, is a page of the size that it has on a screen of 96 dpi). The image is <c>ceil(width in points x dpi / 72)</c> pixels wide, and as high by the same rule: A4 is 2100 x 2970 pixels at 254 dpi, which is 10 pixels to the millimetre (a page that is a whole number of pixels is not given one more).</param>
    /// <returns>A PNG file: 8 bits for each of red, green, blue and alpha, on a white page.</returns>
    /// <remarks>
    /// The image is drawn with the same code as the PDF, so it shows what the file shows. The fonts are not subset for it. An image has at most 100 megapixels
    /// (400 MB of memory for the pixels, and the encoded file besides): the message of the exception says the highest dpi that the page can have.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not the index of a page, <paramref name="dpi"/> is below 1, above 2400 or not a number, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be read by the drawing library.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend failed (it could not encode the image).</exception>
    /// <exception cref="OutOfMemoryException">The memory for the image is not there.</exception>
    public byte[] RenderPage(int pageIndex, double dpi)
    {
        var page = PageAt(pageIndex);
        SkiaImageRenderer.CheckDpi(dpi);
        return SkiaImageRenderer.RenderPng(page.BuildDisplayList(), page.Size, dpi);
    }

    /// <summary>Draws a page as an image of 96 dpi and writes the PNG file to a stream. See <see cref="RenderPage(int, Stream, double)"/>.</summary>
    /// <param name="pageIndex">The index of the page, from 0.</param>
    /// <param name="stream">The stream to write to.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not the index of a page, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written to.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be read by the drawing library.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend failed (it could not encode the image).</exception>
    /// <exception cref="OutOfMemoryException">The memory for the image is not there.</exception>
    /// <exception cref="IOException">The stream failed (whatever the stream throws is thrown as it is).</exception>
    public void RenderPage(int pageIndex, Stream stream) => RenderPage(pageIndex, stream, DefaultDpi);

    /// <summary>Draws a page as an image and writes the PNG file to a stream. See <see cref="RenderPage(int, double)"/> for the image.</summary>
    /// <param name="pageIndex">The index of the page, from 0.</param>
    /// <param name="stream">The stream to write to, from the position that it is at. It is neither flushed nor closed, and it need not be able to seek. The file is written when the image is done, and nothing is written if it cannot be made. It is written with a synchronous write: for a stream that does not allow one (the body of a response in ASP.NET Core) take the bytes from <see cref="RenderPage(int, double)"/> and write them with <c>WriteAsync</c>.</param>
    /// <param name="dpi">The resolution, from 1 to 2400 dots per inch.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not the index of a page, <paramref name="dpi"/> is below 1, above 2400 or not a number, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written to.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <exception cref="HattatFontException">A font cannot be read by the drawing library.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend failed (it could not encode the image).</exception>
    /// <exception cref="OutOfMemoryException">The memory for the image is not there.</exception>
    /// <exception cref="IOException">The stream failed (whatever the stream throws is thrown as it is).</exception>
    public void RenderPage(int pageIndex, Stream stream, double dpi)
    {
        var page = PageAt(pageIndex);
        ArgumentNullException.ThrowIfNull(stream);
        CheckWritable(stream);
        SkiaImageRenderer.CheckDpi(dpi);
        SkiaImageRenderer.RenderPng(page.BuildDisplayList(), page.Size, dpi, stream);
    }

    /// <summary>
    /// What is drawn on each page, as the output of the document is made from it. It is made new at each call from what the pages hold,
    /// and does not change when something is added afterwards.
    /// </summary>
    internal IReadOnlyList<DisplayList> BuildDisplayLists()
    {
        var lists = new DisplayList[_pages.Count];
        for (var i = 0; i < lists.Length; i++)
        {
            lists[i] = _pages[i].BuildDisplayList();
        }

        return lists;
    }

    // Adds the warnings of a layout that is on a page of the document that it has not got already (a warning is a record: two are the same when their kind and message are).
    internal void AddWarnings(IReadOnlyList<HattatWarning> warnings)
    {
        foreach (var warning in warnings)
        {
            if (_warningsSeen.Add(warning))
            {
                _warnings.Add(warning);
            }
        }
    }

    // The display lists of all the pages, for a PDF: the stream and the document are checked first.
    private IReadOnlyList<DisplayList> ListsToSave(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        CheckWritable(stream);
        if (_pages.Count == 0)
        {
            throw new InvalidOperationException("A document needs at least one page.");
        }

        return BuildDisplayLists();
    }

    private Page PageAt(int pageIndex)
    {
        if ((uint)pageIndex >= (uint)_pages.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                pageIndex,
                _pages.Count == 0 ? "The document has no page." : $"The document has {_pages.Count} page(s), which are the pages 0 to {_pages.Count - 1}.");
        }

        return _pages[pageIndex];
    }

    private static void CheckWritable(Stream stream)
    {
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written to.", nameof(stream));
        }
    }

    private static void CheckMargin(Length margin, string name)
    {
        if (!(margin.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(name, margin, "A margin must not be negative.");
        }
    }
}
