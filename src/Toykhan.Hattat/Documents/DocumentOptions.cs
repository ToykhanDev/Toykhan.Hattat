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
}
