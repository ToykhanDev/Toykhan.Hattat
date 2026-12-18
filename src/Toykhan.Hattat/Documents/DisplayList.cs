namespace Toykhan.Hattat.Documents;

/// <summary>
/// What is drawn on one page: the items in the order of drawing, which is the order in which they were added to the page (later ones
/// lie over earlier ones). A display list is the same for the same document on every system, and it does not change after it is made.
/// </summary>
/// <remarks>
/// The glyph runs of a line are in the order of the text of the line, as it is read: the run that has the first characters is the
/// first. For left-to-right text this is the order of sight; for a line of right-to-left text (or of both directions) it is not,
/// because the positions of the items are absolute, so what is seen does not depend on the order. The order makes the text of a PDF
/// that is made from the list come out in the order of reading, for a search and for a selection. The ellipsis of a line that is cut
/// has no text of the source and is the last of its line. The items of a line follow the lines before it, and the items of a box
/// follow those that were added before the box. The text of a glyph run is the text of the source, which is what a PDF made from the list is read
/// back as (a tab is a tab, and U+0000 is left out): see <see cref="GlyphRunItem"/>.
/// </remarks>
internal sealed class DisplayList
{
    internal DisplayList(int widthFixed, int heightFixed, IReadOnlyList<DisplayItem> items)
    {
        WidthFixed = widthFixed;
        HeightFixed = heightFixed;
        Items = items;
    }

    /// <summary>The width of the page in 1/64 of a point.</summary>
    public int WidthFixed { get; }

    /// <summary>The height of the page in 1/64 of a point.</summary>
    public int HeightFixed { get; }

    /// <summary>The items in the order of drawing.</summary>
    public IReadOnlyList<DisplayItem> Items { get; }
}
