using System.Collections.ObjectModel;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat;

/// <summary>
/// A document: pages, and on each page the text, lines and rectangles that are put on it. Text is laid out when it is added
/// (<see cref="Page.AddText"/> gives the layout back at once, so that its height can be used to place what comes next), and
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
/// <b>Warnings.</b> What the library has to say about the fonts of the texts of all pages is in <see cref="Warnings"/>, each once.
/// </para>
/// <para>
/// <b>Threads.</b> A document is set up by one thread and does not support two threads that add to it or read it at the same time.
/// Different documents are independent: they may be built and drawn at the same time, also with one <see cref="FontCollection"/>.
/// </para>
/// </remarks>
public sealed class Document
{
    private readonly FontCollection _fonts;
    private readonly MissingGlyphBehavior _missingGlyphs;
    private readonly List<Page> _pages = [];
    private readonly ReadOnlyCollection<Page> _pagesView;
    private readonly List<HattatWarning> _warnings = [];
    private readonly ReadOnlyCollection<HattatWarning> _warningsView;
    private readonly HashSet<HattatWarning> _warningsSeen = [];

    /// <summary>Makes a document with no pages.</summary>
    /// <param name="options">The options. Their values are read now, and a change to the options later does not reach the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or its <see cref="DocumentOptions.Fonts"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="DocumentOptions.MissingGlyphs"/> is not one of the defined values.</exception>
    public Document(DocumentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _fonts = options.Fonts ?? throw new ArgumentNullException(nameof(options), "The options have no font collection.");
        if (options.MissingGlyphs is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MissingGlyphs, "The behavior for missing characters is not one of the defined values.");
        }

        _missingGlyphs = options.MissingGlyphs;
        _pagesView = new ReadOnlyCollection<Page>(_pages);
        _warningsView = new ReadOnlyCollection<HattatWarning>(_warnings);
    }

    /// <summary>The pages, in the order in which they were added. The list shows the pages that are added later too.</summary>
    public IReadOnlyList<Page> Pages => _pagesView;

    /// <summary>
    /// What the library has to say about the fonts of the texts on all the pages (a character that no font has, a family that is not
    /// registered, a weight or a slant that a font has no face of, a variable font), in the order in which it was first said, and each
    /// warning once, however many texts have it. The list grows as texts are added.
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

    private static void CheckMargin(Length margin, string name)
    {
        if (!(margin.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(name, margin, "A margin must not be negative.");
        }
    }
}
