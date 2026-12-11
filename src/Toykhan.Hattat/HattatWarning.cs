namespace Toykhan.Hattat;

/// <summary>The kind of a warning the library reports about a font choice or a missing character.</summary>
public enum HattatWarningKind
{
    /// <summary>A character has no glyph in the chosen font.</summary>
    MissingGlyph,

    /// <summary>The requested font weight was not available and the nearest weight was used.</summary>
    FontWeightSubstituted,

    /// <summary>A variable font was used at its default instance; no other instance is selected.</summary>
    VariableFontDefaultInstance,

    /// <summary>No font of the requested family was registered.</summary>
    FontFamilyNotFound,
}

/// <summary>A warning about a font choice or a missing character. It never changes the output silently: the application decides what to do with it.</summary>
/// <param name="Kind">What the warning is about.</param>
/// <param name="Message">A readable description in English.</param>
public sealed record HattatWarning(HattatWarningKind Kind, string Message);
