using System.Buffers.Binary;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// The Skia images of the pictures that the pages of a document draw: one for each file and tone, made when the cache is and released when it is
/// disposed. A picture that is drawn on many pages (or many times on one), and two pictures that were loaded from the same bytes, are one image, so
/// the PDF has it once; and the images are made once for an
/// output, so that two outputs at the same time share nothing that Skia holds.
/// </summary>
/// <remarks>
/// A cache is made, used and disposed by one operation on one thread, as <see cref="SkiaTypefaceCache"/> is. A picture in colour is the file as it is
/// (Skia decodes it when it is drawn, and a PDF can take a JPEG that has no turn into the file as it is), except a picture of one channel of grey
/// that has a colour space other than sRGB and that the PDF cannot take as it is; a picture in grey is made here from its pixels.
/// </remarks>
internal sealed class SkiaImageCache : IDisposable
{
    private readonly Dictionary<(DocumentImage Image, bool Grayscale), SKImage> _images = new(new SameFile());
    private bool _disposed;

    /// <summary>Makes the images of all the pictures that the items of the pages use, those in groups too.</summary>
    /// <param name="pages">The display lists of the pages.</param>
    /// <exception cref="HattatImageException">The bytes of a picture cannot be decoded.</exception>
    public SkiaImageCache(IReadOnlyList<DisplayList> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        try
        {
            foreach (var page in pages)
            {
                foreach (var item in DisplayItemTree.All(page.Items))
                {
                    if (item is ImageItem { Image: var image, Grayscale: var grayscale } && !_images.ContainsKey((image, grayscale)))
                    {
                        _images.Add((image, grayscale), grayscale ? MakeGray(image) : MakeColour(image));
                    }
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The image of a picture in a tone: the one of the file that it was loaded from.</summary>
    /// <exception cref="ObjectDisposedException">The cache has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    /// <exception cref="ArgumentException">The picture is not used, in that tone, by the pages that the cache was made for.</exception>
    public SKImage Get(DocumentImage image, bool grayscale)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(image);
        return _images.TryGetValue((image, grayscale), out var found)
            ? found
            : throw new ArgumentException("The picture is not one that the pages of the cache use in this tone.", nameof(image));
    }

    /// <summary>Releases the images. It may be called more than once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var image in _images.Values)
        {
            image.Dispose();
        }

        _images.Clear();
    }

    // Two images are the same here when the bytes of their files are (their SHA-256 hashes), whichever object was loaded.
    private sealed class SameFile : IEqualityComparer<(DocumentImage Image, bool Grayscale)>
    {
        public bool Equals((DocumentImage Image, bool Grayscale) left, (DocumentImage Image, bool Grayscale) right) =>
            left.Grayscale == right.Grayscale && left.Image.Sha256.AsSpan().SequenceEqual(right.Image.Sha256);

        public int GetHashCode((DocumentImage Image, bool Grayscale) key) =>
            HashCode.Combine(BinaryPrimitives.ReadInt32LittleEndian(key.Image.Sha256), key.Grayscale);
    }

    // The file as it is: Skia keeps its bytes and decodes them when the picture is drawn. That is also what lets the PDF take a JPEG that is not
    // turned as it is. The image has the turn that the file asks for applied, as the size of the document image has. A picture of one channel of
    // grey that has a profile or a gamma is the exception when the PDF does not take the file as it is (a PNG, and a JPEG that asks for a turn):
    // the PDF writes such a picture as DeviceGray and leaves the profile out, so the tone of the file would be shown as it is there and as the
    // profile gives it in the page image. It is made here as pixels of one channel in the sRGB space, which both outputs show alike.
    private static SKImage MakeColour(DocumentImage image)
    {
        using var data = SKData.CreateCopy(image.Bytes.Span);
        var made = SKImage.FromEncodedData(data) ?? throw Undrawable(image);
        try
        {
            if (made.Width != image.PixelWidth || made.Height != image.PixelHeight)
            {
                throw Undrawable(image);
            }

            // The read of the colour space gives a wrapper that is left to the finalizer if nobody disposes it (as in SkiaImageDecoder).
            using var space = made.ColorSpace;
            if (made.ColorType == SKColorType.Gray8 && space is { IsSrgb: false } && (image.Format == ImageFormat.Png || IsTurned(data)))
            {
                var converted = MakeSrgbGray(image, made);
                made.Dispose();
                return converted;
            }

            return made;
        }
        catch
        {
            made.Dispose();
            throw;
        }
    }

    // Whether the file asks for a turn (an orientation of its EXIF block other than the upright one), which Skia does not pass through to a PDF.
    private static bool IsTurned(SKData data)
    {
        using var codec = SKCodec.Create(data);
        return codec is not null && codec.EncodedOrigin != SKEncodedOrigin.TopLeft;
    }

    // The tone of each pixel as the colour space of the file gives it, in the sRGB space, as a picture of one channel.
    private static SKImage MakeSrgbGray(DocumentImage image, SKImage source)
    {
        using var srgb = SKColorSpace.CreateSrgb();
        using var gray = new SKBitmap(new SKImageInfo(image.PixelWidth, image.PixelHeight, SKColorType.Gray8, SKAlphaType.Opaque, srgb));
        if (!source.ReadPixels(gray.Info, gray.GetPixels(), gray.RowBytes, 0, 0))
        {
            throw Undrawable(image);
        }

        gray.SetImmutable();
        return SKImage.FromBitmap(gray) ?? throw Undrawable(image);
    }

    // The pixels of the picture (as they are seen: with the turn applied, not premultiplied) with the grey tone of each in place of its colour. A
    // picture whose pixels are all opaque is a picture of one channel, which a PDF writes as such; a picture that is not keeps its alpha (the grey is
    // in red, green and blue).
    private static SKImage MakeGray(DocumentImage image)
    {
        using var source = MakeColour(image);
        var (width, height) = (image.PixelWidth, image.PixelHeight);
        // The pixels are read in the sRGB space, so that the colours that a profile or a gamma of the file gives are the ones that the weights of the
        // tone are applied to (and that the page image and the PDF show).
        using var srgb = SKColorSpace.CreateSrgb();
        using var pixels = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul, srgb));
        if (!source.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0))
        {
            throw Undrawable(image);
        }

        var rgba = pixels.GetPixelSpan();
        var opaque = true;
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] != 255)
            {
                opaque = false;
                break;
            }
        }

        if (!opaque)
        {
            for (var at = 0; at < rgba.Length; at += 4)
            {
                rgba[at] = rgba[at + 1] = rgba[at + 2] = GrayTone.Of(rgba[at], rgba[at + 1], rgba[at + 2]);
            }

            pixels.SetImmutable();
            return SKImage.FromBitmap(pixels) ?? throw Undrawable(image);
        }

        using var gray = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        var one = gray.GetPixelSpan();
        for (var i = 0; i < one.Length; i++)
        {
            one[i] = GrayTone.Of(rgba[4 * i], rgba[(4 * i) + 1], rgba[(4 * i) + 2]);
        }

        gray.SetImmutable();
        return SKImage.FromBitmap(gray) ?? throw Undrawable(image);
    }

    private static HattatImageException Undrawable(DocumentImage image) =>
        new($"The {ImageHeader.NameOf(image.Format)} image cannot be drawn: its bytes cannot be decoded.");
}
