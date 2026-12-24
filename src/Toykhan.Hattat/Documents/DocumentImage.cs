using System.Security.Cryptography;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Skia;

namespace Toykhan.Hattat;

/// <summary>
/// An image that can be put on the pages of a document (PNG, JPEG and WebP; of an animated WebP the first frame). It does not change and holds no native object (it keeps the bytes of the file
/// that was checked, its size and its format), so one image may be used in many documents and on many threads, and it is not
/// <see cref="IDisposable"/>.
/// </summary>
public sealed class DocumentImage
{
    // The bytes are the file as it was read, and nothing of them is changed or given out; they are what is given to the drawing library, and the page
    // image and the PDF are made from them each time.
    private readonly byte[] _bytes;

    /// <summary>
    /// Makes the image from a file that has been checked: <see cref="Load"/> is what checks it. Nothing is checked here, which is what lets a test
    /// make an image whose bytes cannot be drawn.
    /// </summary>
    internal DocumentImage(byte[] bytes, ImageFormat format, int pixelWidth, int pixelHeight)
    {
        _bytes = bytes;
        Format = format;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        Sha256 = SHA256.HashData(bytes);
    }

    /// <summary>The file, as it was read.</summary>
    internal ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>The format of the file: <see cref="ImageFormat.Png"/>, <see cref="ImageFormat.Jpeg"/> or <see cref="ImageFormat.WebP"/>.</summary>
    internal ImageFormat Format { get; }

    /// <summary>The SHA-256 hash of the bytes of the file: what the display list says of the file instead of its pixels.</summary>
    internal byte[] Sha256 { get; }

    /// <summary>
    /// The width of the image in pixels, as it is seen: the turn that a JPEG or a WebP file asks for (the orientation of its EXIF block) is applied.
    /// A PNG has no turn: the orientation that a PNG may hold is not applied. Of an animated WebP it is the width of the canvas.
    /// </summary>
    public int PixelWidth { get; }

    /// <summary>
    /// The height of the image in pixels, as it is seen: the turn that a JPEG or a WebP file asks for (the orientation of its EXIF block) is applied.
    /// A PNG has no turn: the orientation that a PNG may hold is not applied. Of an animated WebP it is the height of the canvas.
    /// </summary>
    public int PixelHeight { get; }

    /// <summary>
    /// Reads an image from a stream, from where it is to its end. The stream is not closed, and it does not have to allow seeking. The stream is
    /// read to its end first, whatever it holds (a file that is to be refused is read whole too, and so is one that is far larger than a picture can
    /// be); then the size of the image is read from the start of the file and checked, and the whole file is decoded once to see that it can be
    /// read.
    /// </summary>
    /// <param name="stream">The stream that has the bytes of a PNG, a JPEG or a WebP image.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="HattatImageException">
    /// The stream has no bytes; the file is not complete or is damaged; its format is not PNG, JPEG or WebP (the message gives the format by its name if it
    /// is a known one, such as GIF, SVG, BMP or TIFF); or it has more than 100 million pixels (that is refused from its header, without
    /// decoding).
    /// </exception>
    /// <remarks>
    /// An exception that the stream throws comes out as it is. What is found is a file that is cut, a header that is damaged and, for a PNG, a block
    /// whose check sum is wrong. A JPEG has no check sum, so damage to the coded data of a JPEG that leaves the file whole and readable is not found:
    /// the picture is then wrong where the damage is, and so is a height in the header that the data does not have (the rest is filled in). Of an animated WebP the first frame is what is checked and
    /// drawn; the other frames are not looked at.
    /// </remarks>
    public static DocumentImage Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var read = new MemoryStream();
        stream.CopyTo(read);
        var bytes = read.ToArray();
        var header = ImageHeader.Read(bytes);
        if (header.Format == ImageFormat.Jpeg)
        {
            ImageHeader.RequireWholeJpeg(bytes);
        }
        else if (header.Format == ImageFormat.WebP)
        {
            ImageHeader.RequireWholeWebP(bytes);
        }

        var (width, height) = SkiaImageDecoder.Check(bytes, header);
        return new DocumentImage(bytes, header.Format, width, height);
    }
}
