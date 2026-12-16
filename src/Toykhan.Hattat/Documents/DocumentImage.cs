namespace Toykhan.Hattat;

/// <summary>
/// An image that can be put on the pages of a document (PNG and JPEG). It does not change and holds no native object (it keeps the bytes of the file
/// that was checked, its size and its format), so one image may be used in many documents and on many threads, and it is not
/// <see cref="IDisposable"/>.
/// </summary>
public sealed class DocumentImage
{
    private DocumentImage(int pixelWidth, int pixelHeight)
    {
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
    }

    /// <summary>
    /// The width of the image in pixels, as it is seen: the turn that the file asks for (the orientation of an EXIF block) is applied.
    /// </summary>
    public int PixelWidth { get; }

    /// <summary>
    /// The height of the image in pixels, as it is seen: the turn that the file asks for (the orientation of an EXIF block) is applied.
    /// </summary>
    public int PixelHeight { get; }

    /// <summary>
    /// Reads an image from a stream, from where it is to its end. The stream is not closed, and it does not have to allow seeking. The size of the
    /// image is read from the start of the file and checked first, and the whole file is decoded once to see that it is complete and sound.
    /// </summary>
    /// <param name="stream">The stream that has the bytes of a PNG or a JPEG image.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="HattatImageException">
    /// The stream has no bytes; the file is not complete or is damaged; its format is not PNG or JPEG (the message gives the format by its name if it
    /// is a known one, such as GIF, WebP, SVG, BMP or TIFF); or it has more than 100 million pixels (that is refused from its header, without
    /// decoding).
    /// </exception>
    /// <remarks>An exception that the stream throws comes out as it is.</remarks>
    public static DocumentImage Load(Stream stream) => throw new NotImplementedException();
}
