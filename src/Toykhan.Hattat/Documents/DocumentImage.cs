using System.Security.Cryptography;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Svg;

namespace Toykhan.Hattat;

/// <summary>
/// An image that can be put on the pages of a document: a picture of pixels (PNG, JPEG and WebP; of an animated WebP the first frame), read with
/// <see cref="Load"/>, or an SVG drawing, read with <see cref="LoadSvg"/>. It does not change and holds no native object (it keeps the bytes of the
/// file that was checked, or the shapes of the drawing, its size and its format), so one image may be used in many documents and on many threads,
/// and it is not <see cref="IDisposable"/>.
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

    // A drawing has no bytes and no hash: it is put on a page as paths, never as a picture, so what draws pictures never sees it.
    private DocumentImage(SvgDrawing drawing)
    {
        _bytes = [];
        Sha256 = [];
        Format = ImageFormat.Svg;
        Drawing = drawing;
        PixelWidth = Pixels(drawing.Width);
        PixelHeight = Pixels(drawing.Height);
    }

    /// <summary>The drawing of an SVG; null for a picture of pixels.</summary>
    internal SvgDrawing? Drawing { get; }

    /// <summary>The file, as it was read; empty for an SVG.</summary>
    internal ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>
    /// The format of the file: <see cref="ImageFormat.Png"/>, <see cref="ImageFormat.Jpeg"/>, <see cref="ImageFormat.WebP"/> or
    /// <see cref="ImageFormat.Svg"/>.
    /// </summary>
    internal ImageFormat Format { get; }

    /// <summary>The SHA-256 hash of the bytes of the file: what the display list says of the file instead of its pixels; empty for an SVG.</summary>
    internal byte[] Sha256 { get; }

    /// <summary>
    /// The width of the image in pixels, as it is seen: the turn that a JPEG or a WebP file asks for (the orientation of its EXIF block) is applied.
    /// An EXIF block of a WebP that starts as that of a JPEG does (with "Exif" and two zeros) is not read, and asks for no turn.
    /// A PNG has no turn: the orientation that a PNG may hold is not applied. Of an animated WebP it is the width of the canvas. Of an SVG it is the
    /// width of the drawing in CSS pixels, taken up to a whole number and at least 1 (the drawing keeps its exact proportions when it is placed).
    /// </summary>
    public int PixelWidth { get; }

    /// <summary>
    /// The height of the image in pixels, as it is seen: the turn that a JPEG or a WebP file asks for (the orientation of its EXIF block) is applied.
    /// An EXIF block of a WebP that starts as that of a JPEG does (with "Exif" and two zeros) is not read, and asks for no turn.
    /// A PNG has no turn: the orientation that a PNG may hold is not applied. Of an animated WebP it is the height of the canvas. Of an SVG it is the
    /// height of the drawing in CSS pixels, taken up to a whole number and at least 1.
    /// </summary>
    public int PixelHeight { get; }

    /// <summary>
    /// What the SVG drawing of the image has that is not drawn, one warning for each feature; empty for a PNG, a JPEG or a WebP. The warnings are
    /// added to <see cref="Document.Warnings"/> when the image is put on a page.
    /// </summary>
    public IReadOnlyList<HattatWarning> Warnings => Drawing?.Warnings ?? [];

    /// <summary>
    /// Reads an SVG drawing from a stream, from where it is. The stream is not closed, and it does not have to allow seeking. It is read to its end,
    /// but no further than one byte past <see cref="SvgOptions.MaxBytes"/>. Nothing outside the file is opened, and no script is run. The drawing is
    /// read into shapes and groups, which are put on a page with <see cref="Page.AddImage"/> as paths, not as pixels.
    /// </summary>
    /// <param name="stream">The stream that has the bytes of an SVG file (not compressed).</param>
    /// <param name="options">How the drawing is read; null is the same as new options.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="SvgOptions.MaxBytes"/> is not above 0.</exception>
    /// <exception cref="HattatImageException">
    /// The file is larger than <see cref="SvgOptions.MaxBytes"/> or is compressed; it is not well-formed XML, refers to an entity or is not an SVG;
    /// it is too large in what it has (its elements, their depth, the commands of its paths or the dashes of its lines); or it has something that is
    /// not supported and <see cref="SvgOptions.ThrowOnUnsupported"/> is true.
    /// </exception>
    /// <remarks>An exception that the stream throws comes out as it is.</remarks>
    public static DocumentImage LoadSvg(Stream stream, SvgOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new SvgOptions();
        SvgReader.Check(options);
        return new DocumentImage(SvgReader.Read(ReadAtMost(stream, (long)options.MaxBytes + 1), options));
    }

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
    /// The stream has no bytes; the file is not complete or is damaged; its format is not PNG, JPEG or WebP (the message gives the format by its name
    /// if it is a known one, such as GIF, SVG, BMP or TIFF); or it has more than 100 million pixels (that is refused from its header, without
    /// decoding).
    /// </exception>
    /// <remarks>
    /// An exception that the stream throws comes out as it is. What is found is a file that is cut, a header that is damaged and, for a PNG, a block
    /// whose check sum is wrong. A JPEG has no check sum, so damage to the coded data of a JPEG that leaves the file whole and readable is not found:
    /// the picture is then wrong where the damage is, and so is a height in the header that the data does not have (the rest is filled in). Of an
    /// animated WebP the first frame is what is checked and drawn; the other frames are not looked at.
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

    // A size in CSS pixels, taken up to a whole number. A part in 10^12 is let go, so that a size that a unit of the file gives (25.4mm is 96 pixels)
    // is not taken up for the rounding of the last digit.
    private static int Pixels(double size) => (int)Math.Max(Math.Ceiling(size * (1 - 1e-12)), 1);

    private static byte[] ReadAtMost(Stream stream, long most)
    {
        using var read = new MemoryStream();
        var buffer = new byte[81920];
        while (read.Length < most)
        {
            var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, most - read.Length));
            if (count == 0)
            {
                break;
            }

            read.Write(buffer, 0, count);
        }

        return read.ToArray();
    }
}
