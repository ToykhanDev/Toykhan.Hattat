namespace Toykhan.Hattat;

/// <summary>
/// An area of a page that leads to an address when it is chosen in a PDF. Nothing is drawn for it: put the text or the picture that says where it
/// leads at the same place. A page image (PNG) has nothing of it.
/// </summary>
public sealed record LinkArea
{
    /// <summary>The distance of the left edge from the left edge of the content area of the page.</summary>
    public Length X { get; init; }

    /// <summary>The distance of the top edge from the top edge of the content area of the page (it grows downward).</summary>
    public Length Y { get; init; }

    /// <summary>The width; above 0. A width under 1/128 pt is taken as 1/64 pt.</summary>
    public required Length Width { get; init; }

    /// <summary>The height; above 0. A height under 1/128 pt is taken as 1/64 pt.</summary>
    public required Length Height { get; init; }

    /// <summary>
    /// The address: an <c>http</c>, <c>https</c>, <c>mailto</c> or <c>tel</c> address. The scheme may be written in any case and is kept as written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The address is written to the file in ASCII. A <c>%</c> is not encoded again, and no ASCII character is changed but for the capitals of a part
    /// of a server name that is written as punycode (see below). Other characters are written as their UTF-8 bytes, each as <c>%XX</c>, except in the
    /// server name of an <c>http</c> or <c>https</c> address, which is written in its punycode form (<c>xn--</c>). The domain of a <c>mailto</c>
    /// address is percent encoded like the rest of it, not written as punycode.
    /// Whether a server name can be registered (the rules of the direction of its letters and of its hyphens) is not checked.
    /// </para>
    /// <para>
    /// The library makes the punycode form itself, so that the same address gives the same file on every system. It does not map letters (no
    /// lower casing of letters outside ASCII, no normalization), so it takes only server names whose letters outside ASCII are lower case (or have
    /// no case) and in their composed form, from a fixed list: small Latin letters of the western, central and northern European languages, of
    /// Turkish, Romanian and Vietnamese; small Greek, Cyrillic and Armenian letters; Hebrew letters; the letters and digits of Arabic, Persian and
    /// Urdu; Japanese kana; Chinese characters and Korean syllables. The list does not have every letter of these alphabets, and a name with a letter
    /// that is not in it is refused. A part of a name that has a letter outside ASCII has its letters <c>A</c> to <c>Z</c> written in lower case.
    /// Write any other name in its ASCII form.
    /// </para>
    /// <para>
    /// An address may not have a space, a control character, a surrogate that has no pair, or one of <c>\ &lt; &gt; "</c>; it may be at most 8 000
    /// characters in its ASCII form. A part of a server name may be at most 63 characters and the whole name at most 253, in their ASCII form. After
    /// the colon that follows the server name of an <c>http</c> or <c>https</c> address come only the digits <c>0</c> to <c>9</c>, or nothing.
    /// </para>
    /// </remarks>
    public required string Uri { get; init; }
}
