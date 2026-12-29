namespace Toykhan.Hattat;

/// <summary>
/// An image in a box on a page: where the box is, how large it is, and the image. The box is given to <see cref="Page.AddImage"/>. How the image fits
/// the box is told by <see cref="Fit"/> (by default it keeps its proportions and is made as large as the box allows, a small image enlarged), and
/// where it stands when the box and the image are not of the same size by <see cref="Align"/>.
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
    /// Where the image stands in the box when the box has room over in one direction (it is wider or higher than the image), and, with
    /// <see cref="ImageFit.Cover"/>, which part of what reaches beyond the box is kept. It has no effect with <see cref="ImageFit.Stretch"/>. The
    /// default is the middle.
    /// </summary>
    public ImageAlign Align { get; init; } = ImageAlign.Center;

    /// <summary>
    /// Whether the image is drawn in grey tones, by the weights of the luminance of its colours. The transparency of the image is kept.
    /// </summary>
    public bool Grayscale { get; init; }

    /// <summary>
    /// How the image is made to fit the box. The default is <see cref="ImageFit.Contain"/>: the image keeps its proportions and all of it is seen.
    /// </summary>
    public ImageFit Fit { get; init; } = ImageFit.Contain;

    /// <summary>
    /// How opaque the image is, from 0 (it cannot be seen, and nothing is drawn) to 1 (as it is, the default). The transparency that the file has is
    /// kept, and the image is faded by this.
    /// </summary>
    public double Opacity { get; init; } = 1.0;
}
