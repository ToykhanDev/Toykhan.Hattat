namespace Toykhan.Hattat;

/// <summary>
/// An image that can be put on the pages of a document (PNG and JPEG). It does not change and holds no native object, so one image may
/// be used in many documents and on many threads.
/// </summary>
public sealed class DocumentImage
{
    private DocumentImage(int pixelWidth, int pixelHeight)
    {
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
    }

    /// <summary>The width of the image in pixels.</summary>
    public int PixelWidth { get; }

    /// <summary>The height of the image in pixels.</summary>
    public int PixelHeight { get; }

    /// <summary>Reads an image from a stream, to its end. The stream is not closed.</summary>
    /// <param name="stream">The stream that has the bytes of a PNG or a JPEG image.</param>
    /// <returns>The image.</returns>
    public static DocumentImage Load(Stream stream) => throw new NotImplementedException();
}
