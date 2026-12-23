namespace Toykhan.Hattat;

/// <summary>The base direction of a paragraph of text.</summary>
public enum TextDirection
{
    /// <summary>
    /// The direction of the first character of the paragraph that has a strong direction (rules P2 and P3 of the Unicode
    /// Bidirectional Algorithm): right to left if that character is Hebrew, Arabic or another letter of a right-to-left
    /// script, left to right if it is any other letter, and left to right if the paragraph has no such character.
    /// </summary>
    Auto,

    /// <summary>The paragraph is left to right, whatever its text.</summary>
    LeftToRight,

    /// <summary>The paragraph is right to left, whatever its text.</summary>
    RightToLeft,
}
