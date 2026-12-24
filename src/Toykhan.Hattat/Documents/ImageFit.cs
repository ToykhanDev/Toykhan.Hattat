namespace Toykhan.Hattat;

/// <summary>How an image is made to fit the box that it is put in (<see cref="ImageBox.Fit"/>).</summary>
public enum ImageFit
{
    /// <summary>
    /// The image keeps its proportions and is made as large as the box allows; the whole of it is seen, and the box may have room over in one
    /// direction.
    /// </summary>
    Contain,

    /// <summary>
    /// The image keeps its proportions and is made as large as is needed to fill the box; what reaches beyond the box is cut off.
    /// </summary>
    Cover,

    /// <summary>The image is made as wide and as high as the box, so that its proportions are those of the box.</summary>
    Stretch,
}
