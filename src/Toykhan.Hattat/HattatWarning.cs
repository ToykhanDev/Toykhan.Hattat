namespace Toykhan.Hattat;

/// <summary>The kind of a warning the library reports about a font choice or a missing character.</summary>
public enum HattatWarningKind
{
    /// <summary>A character has no glyph in the chosen font.</summary>
    MissingGlyph,

    /// <summary>
    /// The requested font weight was not available and the nearest weight was used. It is reported once for each font that draws some
    /// of the text, not once for each style, and the message names the font: a font of the fallback chain that is a substitute too has
    /// a warning of its own. A font that draws none of the text is not reported.
    /// </summary>
    FontWeightSubstituted,

    /// <summary>
    /// A variable font was used at its default instance; no other instance is selected. It is reported once for each such font that
    /// draws some of the text, and the message names the font.
    /// </summary>
    VariableFontDefaultInstance,

    /// <summary>No font of the requested family was registered.</summary>
    FontFamilyNotFound,
}

/// <summary>A warning about a font choice or a missing character. It never changes the output silently: the application decides what to do with it.</summary>
/// <param name="Kind">What the warning is about.</param>
/// <param name="Message">A readable description in English.</param>
public sealed record HattatWarning(HattatWarningKind Kind, string Message);
