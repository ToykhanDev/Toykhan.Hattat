namespace Toykhan.Hattat;

/// <summary>What the library does with a character that none of the registered fonts has a glyph for.</summary>
public enum MissingGlyphBehavior
{
    /// <summary>
    /// Draws the placeholder glyph of the font that was asked for (its glyph 0, often an empty box) and adds a
    /// <see cref="HattatWarningKind.MissingGlyph"/> warning, once for each different character. This is the default. A combining
    /// mark that is missing from the fallback font that draws its letter has the placeholder glyph of that fallback font.
    /// </summary>
    WarnAndUsePlaceholder,

    /// <summary>Throws a <see cref="HattatFontException"/> that names the character.</summary>
    ThrowException,

    /// <summary>Draws the placeholder glyph and reports nothing.</summary>
    UsePlaceholderSilently,
}
