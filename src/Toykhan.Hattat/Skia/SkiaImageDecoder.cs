using SkiaSharp;
using Toykhan.Hattat.Documents.Images;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// Decodes the files of PNG, JPEG and WebP with Skia (of an animated WebP the first frame): once when a file is loaded, to see that it is whole and
/// sound (and what its size is with the turn it asks for applied), and when a picture is made for an output, to give the pixels of a picture that is
/// drawn in grey. The pixels of the first are dropped at once.
/// </summary>
internal static class SkiaImageDecoder
{
    /// <summary>
    /// Decodes the whole file and drops the pixels. A result of the decoder other than success is a refusal: the file is not complete, or is damaged,
    /// or is made in a way that the decoder does not do.
    /// </summary>
    /// <param name="bytes">The file.</param>
    /// <param name="header">What the start of the file says: its format and its size as it is stored.</param>
    /// <returns>The size in pixels with the turn that the file asks for applied (the sides are exchanged for a turn of a quarter).</returns>
    /// <exception cref="HattatImageException">The file cannot be decoded.</exception>
    public static (int Width, int Height) Check(byte[] bytes, ImageHeader header)
    {
        var name = ImageHeader.NameOf(header.Format);
        using var stream = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(stream, out var created);
        if (codec is null)
        {
            // A file that cannot be opened is as often damaged in its header as cut: the decoder says "incomplete input" for both.
            throw created == SKCodecResult.IncompleteInput
                ? new HattatImageException($"The {name} image is damaged or not complete: the file cannot be opened.")
                : Refusal(name, created);
        }

        var info = codec.Info;
        // The read of the info gives a wrapper of the colour space that is left to the finalizer if nobody disposes it.
        using var colorSpace = info.ColorSpace;
        if (info.Width != header.Width || info.Height != header.Height)
        {
            throw new HattatImageException($"The {name} image is damaged: the size in its header is not the size of its data.");
        }

        using var bitmap = new SKBitmap(info.WithColorType(SKColorType.Rgba8888));
        var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
        {
            throw Refusal(name, result);
        }

        return TurnsASide(codec.EncodedOrigin) ? (info.Height, info.Width) : (info.Width, info.Height);
    }

    // Whether the turn that a file asks for is one of a quarter (the origins from "left top" to "left bottom"), which exchanges its width and its
    // height.
    private static bool TurnsASide(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private static HattatImageException Refusal(string name, SKCodecResult result) => result switch
    {
        SKCodecResult.IncompleteInput => new HattatImageException($"The {name} image is not complete: the file ends before all of it was read."),
        SKCodecResult.Unimplemented or SKCodecResult.InvalidConversion =>
            new HattatImageException($"The {name} image is made in a way that cannot be drawn: its colours or its coding are not supported."),
        _ => new HattatImageException($"The {name} image is damaged and cannot be read."),
    };
}
