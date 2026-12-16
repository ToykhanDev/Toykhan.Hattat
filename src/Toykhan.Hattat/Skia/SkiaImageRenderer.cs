using System.Globalization;
using SkiaSharp;
using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// Draws the display list of a page as a PNG image: 8 bits for each of red, green, blue and alpha, on a white page. The size of the image
/// is the size of the page in points times the dpi over 72, taken up to a whole pixel. The fonts are not subset: for an image they are drawn whole.
/// </summary>
/// <remarks>
/// The size of the image is worked out from the size of the page as it was given (<see cref="PageSize"/>, in points as numbers with a fraction),
/// not from the size in the display list, which is rounded to 1/64 of a point: for A4 at 254 dpi that rounding would give 2101 pixels where the
/// page is 2100 (210 mm is 2100 pixels at 10 pixels to the millimetre).
/// </remarks>
internal static class SkiaImageRenderer
{
    /// <summary>The lowest resolution that is allowed, in dots per inch.</summary>
    public const double MinDpi = 1;

    /// <summary>The highest resolution that is allowed, in dots per inch.</summary>
    public const double MaxDpi = 2400;

    /// <summary>The most pixels that an image has (100 megapixels: 400 MB of memory for the pixels of the image, and the encoded file besides).</summary>
    public const long MaxPixels = 100_000_000;

    // How much of the PNG is given to a stream at once.
    private const int WriteChunk = 64 * 1024;

    // What a size in pixels may be above a whole number and be taken as that number (see WholePixels).
    private const double PixelTolerance = 1e-6;

    /// <summary>Checks the resolution: from 1 to 2400 dpi (not a number is not in it).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is outside the range.</exception>
    public static void CheckDpi(double dpi)
    {
        if (!(dpi >= MinDpi && dpi <= MaxDpi))
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "The resolution must be from 1 to 2400 dpi.");
        }
    }

    /// <summary>The width and the height of the image of a page of the given size, in pixels.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is outside the range, or the image would have more than 100 megapixels.</exception>
    public static (int Width, int Height) PixelSize(PageSize size, double dpi)
    {
        CheckDpi(dpi);

        var (width, height) = Pixels(size, dpi);
        if ((double)width * height > MaxPixels)
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi),
                dpi,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"At {dpi} dpi a page of {size.Width.Points:0.##} x {size.Height.Points:0.##} points is an image of {width} x {height} pixels, and at most 100 megapixels are allowed; the highest dpi for this page is {HighestDpi(size)}."));
        }

        return ((int)width, (int)height);
    }

    /// <summary>The highest whole resolution at which the image of a page of the given size has no more than 100 megapixels (and is not above 2400 dpi): at least 1.</summary>
    public static int HighestDpi(PageSize size)
    {
        // The size does not fall as the resolution rises, and 1 dpi is allowed for any page (the largest page is 200 x 200 pixels).
        int low = (int)MinDpi, high = (int)MaxDpi;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            var (width, height) = Pixels(size, middle);
            if ((double)width * height <= MaxPixels)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Draws the page, which has the given size, and gives the PNG file as bytes.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is outside the range, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of a font has been disposed.</exception>
    public static byte[] RenderPng(DisplayList page, PageSize size, double dpi)
    {
        using var png = Encode(page, size, dpi);
        return png.ToArray();
    }

    /// <summary>Draws the page, which has the given size, and writes the PNG file to the stream (by managed code: Skia is not given the stream).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is outside the range, or the image would have more than 100 megapixels.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of a font has been disposed.</exception>
    public static void RenderPng(DisplayList page, PageSize size, double dpi, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var png = Encode(page, size, dpi);
        var bytes = png.AsSpan();
        for (var offset = 0; offset < bytes.Length; offset += WriteChunk)
        {
            stream.Write(bytes.Slice(offset, Math.Min(WriteChunk, bytes.Length - offset)));
        }
    }

    // The size in pixels as numbers that cannot overflow: a side of 14400 pt at 2400 dpi is 480,000 pixels, and the product of two is more than an int holds.
    private static (double Width, double Height) Pixels(PageSize size, double dpi) =>
        (WholePixels(size.Width.Points, dpi), WholePixels(size.Height.Points, dpi));

    // A side in points as a number of pixels, taken up to a whole pixel (and at least one). The length of a page is a number with a fraction (148 mm
    // is 419.52755905511814 pt), so a page that is a whole number of pixels (148 mm at 127 dpi is 740) can come out a few parts in 10^12 above it,
    // and taking that up would give a pixel that is not there. What is above a whole number by less than a millionth of a pixel is that whole number:
    // the error of the arithmetic is below 10^-10 even for the largest image, and a millionth of a pixel cannot be seen.
    private static double WholePixels(double points, double dpi) => Math.Max(1, Math.Ceiling((points * dpi / 72.0) - PixelTolerance));

    private static SKData Encode(DisplayList page, PageSize size, double dpi)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (width, height) = PixelSize(size, dpi);
        using var typefaces = new SkiaTypefaceCache([page], subset: false);
        using var images = new SkiaImageCache([page]);
        // The surface is in the sRGB space so that a picture that has a profile of colours (or a gamma) is drawn as the profile says, as the PDF
        // has it; with no space on the surface the numbers of the file would be copied as they are.
        using var srgb = SKColorSpace.CreateSrgb();
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb))
            ?? throw new OutOfMemoryException($"The image of {width} x {height} pixels could not be made: there is not enough memory.");

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        var scale = (float)(dpi / 72.0);
        canvas.Scale(scale, scale);
        SkiaDisplayListRenderer.Draw(canvas, page, typefaces, PartOrder.Glyphs, images);

        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("The drawing backend could not encode the image.");
    }
}
