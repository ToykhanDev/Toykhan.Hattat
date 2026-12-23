namespace Toykhan.Hattat;

/// <summary>Where an image that is smaller than its box in one direction stands in the box. The image keeps its proportions.</summary>
public enum ImageAlign
{
    /// <summary>The top left corner of the box.</summary>
    TopLeft,

    /// <summary>The top edge of the box, in the middle.</summary>
    Top,

    /// <summary>The top right corner of the box.</summary>
    TopRight,

    /// <summary>The left edge of the box, in the middle.</summary>
    Left,

    /// <summary>The middle of the box. This is the default of an image box.</summary>
    Center,

    /// <summary>The right edge of the box, in the middle.</summary>
    Right,

    /// <summary>The bottom left corner of the box.</summary>
    BottomLeft,

    /// <summary>The bottom edge of the box, in the middle.</summary>
    Bottom,

    /// <summary>The bottom right corner of the box.</summary>
    BottomRight,
}
