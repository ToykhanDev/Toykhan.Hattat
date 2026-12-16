namespace Toykhan.Hattat;

/// <summary>
/// An image in a box on a page: where the box is, how large it is, and the image. The box is given to <see cref="Page.AddImage"/>. The image keeps
/// its proportions and is made as large as the box allows (a small image is enlarged), and where it stands in the box when the box is wider or higher
/// than the image is told by <see cref="Align"/>.
/// </summary>
public sealed record ImageBox
{
    /// <summary>The distance of the left edge of the box from the left edge of the content area of the page.</summary>
    public Length X { get; init; }

    /// <summary>The distance of the top edge of the box from the top edge of the content area of the page (it grows downward).</summary>
    public Length Y { get; init; }

    /// <summary>The width of the box. It must be greater than 0.</summary>
    public required Length Width { get; init; }

    /// <summary>The height of the box. It must be greater than 0.</summary>
    public required Length Height { get; init; }

    /// <summary>The image. The same image may be put on any number of pages and in any number of documents.</summary>
    public required DocumentImage Image { get; init; }

    /// <summary>
    /// Where the image stands in the box when the box has room over in one direction (it is wider or higher than the image). The default is the
    /// middle.
    /// </summary>
    public ImageAlign Align { get; init; } = ImageAlign.Center;

    /// <summary>
    /// Whether the image is drawn in grey tones, by the weights of the luminance of its colours. The transparency of the image is kept.
    /// </summary>
    public bool Grayscale { get; init; }
}
