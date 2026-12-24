namespace Toykhan.Hattat;

/// <summary>The options of a <see cref="Document"/>. They are read once, when the document is made.</summary>
public sealed record DocumentOptions
{
    /// <summary>
    /// The fonts of the application: every text of the document is laid out with them, and the library looks at no other fonts. The
    /// collection is frozen when the first text is added (see <see cref="FontCollection"/>), and several documents may use one
    /// collection at the same time.
    /// </summary>
    public required FontCollection Fonts { get; init; }

    /// <summary>
    /// What is done when no font of the collection has a character of a text: put the placeholder glyph of the font and report it in
    /// <see cref="Document.Warnings"/> (the default), throw <see cref="HattatFontException"/> from
    /// <see cref="Page.AddText(TextBox)"/>, or put the placeholder and say nothing.
    /// </summary>
    public MissingGlyphBehavior MissingGlyphs { get; init; } = MissingGlyphBehavior.WarnAndUsePlaceholder;

    /// <summary>
    /// The title of the document, written in the PDF. This and the other fields of the information of the document (<see cref="Author"/>,
    /// <see cref="Subject"/>, <see cref="Keywords"/>, <see cref="Creator"/> and <see cref="Created"/>) are written only when they are given: a text
    /// that is null or empty is not given (a text of spaces is). A page image has none of them.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>The name of the person who wrote the document, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Author { get; init; }

    /// <summary>What the document is about, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Subject { get; init; }

    /// <summary>The words that the document can be found by, written in the PDF as one text; see <see cref="Title"/>.</summary>
    public string? Keywords { get; init; }

    /// <summary>The name of the application that made the document, written in the PDF; see <see cref="Title"/>.</summary>
    public string? Creator { get; init; }

    /// <summary>
    /// When the document was made, written in the PDF as its creation date: the time in UTC, to the whole second (the part of a second is left out).
    /// When it is null no date is written. The clock is never read by the library, so that the same input gives the same file.
    /// </summary>
    public DateTimeOffset? Created { get; init; }
}
