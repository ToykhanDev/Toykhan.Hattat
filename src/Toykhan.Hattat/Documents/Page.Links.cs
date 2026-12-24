using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat;

// The links of a page.
public sealed partial class Page
{
    /// <summary>
    /// Puts a link on the page: an area that leads to an address when it is chosen in the PDF. Nothing is drawn for it, and a page image has
    /// nothing of it.
    /// </summary>
    /// <param name="area">The area and the address.</param>
    /// <exception cref="ArgumentNullException"><paramref name="area"/>, or its address, is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height of the area is not above 0.</exception>
    /// <exception cref="ArgumentException">
    /// The address is not accepted (see <see cref="LinkArea.Uri"/>). The message says why and does not repeat the address.
    /// </exception>
    /// <remarks>If an exception is thrown nothing is added to the page.</remarks>
    public void AddLink(LinkArea area)
    {
        ArgumentNullException.ThrowIfNull(area);
        if (area.Uri is null)
        {
            throw new ArgumentNullException(nameof(area), "The address of the link is null.");
        }

        if (!(area.Width.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area.Width, "The width of a link must be greater than 0.");
        }

        if (!(area.Height.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area.Height, "The height of a link must be greater than 0.");
        }

        var address = LinkAddress.ToAscii(area.Uri, nameof(area));

        // A side that is above 0 stays above 0: an area without a side could not be chosen.
        _entries.Add(new LinkEntry(Fx(area.X), Fx(area.Y), Math.Max(1, Fx(area.Width)), Math.Max(1, Fx(area.Height)), address));
    }

    private sealed record LinkEntry(long X, long Y, long Width, long Height, string Address) : Entry;
}
