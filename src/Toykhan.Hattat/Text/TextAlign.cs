namespace Toykhan.Hattat;

/// <summary>
/// Where the lines of a text stand between the left and the right edge of the width they are laid out in. Spaces that end a line
/// hang over the edge and are not counted: the line is aligned by its letters.
/// </summary>
public enum TextAlign
{
    /// <summary>
    /// The edge where the paragraph starts: the left edge of a left-to-right paragraph and the right edge of a right-to-left one.
    /// This is the default.
    /// </summary>
    Start,

    /// <summary>The edge where the paragraph ends: the right edge of a left-to-right paragraph and the left edge of a right-to-left one.</summary>
    End,

    /// <summary>The left edge, whatever the direction of the paragraph.</summary>
    Left,

    /// <summary>The right edge, whatever the direction of the paragraph.</summary>
    Right,

    /// <summary>The middle. A line that does not fill the width is shifted by half of what is left, rounded down.</summary>
    Center,
}
