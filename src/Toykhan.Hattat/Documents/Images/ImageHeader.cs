using System.Buffers.Binary;
using System.Globalization;

namespace Toykhan.Hattat.Documents.Images;

/// <summary>The formats of image files that the library knows by their first bytes: the three it draws, and the ones it refuses by name.</summary>
internal enum ImageFormat
{
    /// <summary>The bytes are none of the formats that are known.</summary>
    Unknown,

    /// <summary>PNG.</summary>
    Png,

    /// <summary>JPEG.</summary>
    Jpeg,

    /// <summary>GIF.</summary>
    Gif,

    /// <summary>WebP.</summary>
    WebP,

    /// <summary>SVG.</summary>
    Svg,

    /// <summary>BMP.</summary>
    Bmp,

    /// <summary>TIFF.</summary>
    Tiff,
}

/// <summary>
/// What the start of an image file says: its format and, for PNG, JPEG and WebP, its size in pixels as it is stored (before a turn that the file asks
/// for; for an animated WebP the size of its canvas). The size is read from the bytes alone, so that a file that has too many pixels is refused
/// before anything is decoded.
/// </summary>
internal readonly record struct ImageHeader(ImageFormat Format, int Width, int Height)
{
    /// <summary>The most pixels that an image may have; more is refused from the header, before anything is decoded.</summary>
    public const long MaxPixels = 100_000_000;

    /// <summary>
    /// The longest side that a PNG may have: the decoder (libpng, which Skia uses) takes no more, and says only that the file is not complete when it
    /// is given more, so the header says what is the matter. A JPEG cannot have more than 65,535 and has no limit of its own.
    /// </summary>
    public const int MaxPngSide = 1_000_000;

    // The part of a PNG file that has the size: the signature (8 bytes), then the block of the header, which is 4 bytes of length, 4 of name and 8 of
    // the size.
    private const int PngSizeEnd = 8 + 4 + 4 + 8;

    // The shortest start of a WebP that has the size: the header of the file (12 bytes), the header of its first block (8), and the data that has the
    // size of each kind of block: 10 bytes of "VP8 " and "VP8X", 5 of "VP8L".
    private const int WebPFirstBlock = 12 + 8;

    // How far into a file the tag of an SVG may be: a text that has an XML declaration, a comment and a doctype before it is still found.
    private const int SvgSearch = 4096;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // The mark of the byte order that a text in UTF-8 may start with.
    private static ReadOnlySpan<byte> Utf8Mark => [0xEF, 0xBB, 0xBF];

    /// <summary>Reads the start of a file.</summary>
    /// <param name="bytes">
    /// The file, or the start of it (a PNG needs its first 24 bytes, a JPEG the bytes up to its frame, a WebP its first 30).
    /// </param>
    /// <returns>The format and the size.</returns>
    /// <exception cref="HattatImageException">
    /// The file has no bytes; its format is not PNG, JPEG or WebP (the message gives a known format by its name); the start of the file is cut off or
    /// does not make sense; the picture has more than <see cref="MaxPixels"/> pixels; or a PNG has a side of more than <see cref="MaxPngSide"/>.
    /// </exception>
    public static ImageHeader Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            throw new HattatImageException("The stream has no bytes; an image of PNG, JPEG or WebP is expected.");
        }

        var format = FormatOf(bytes);
        var header = format switch
        {
            ImageFormat.Png => ReadPng(bytes),
            ImageFormat.Jpeg => ReadJpeg(bytes),
            ImageFormat.WebP => ReadWebP(bytes),
            _ => throw new HattatImageException(Refusal(format)),
        };

        if ((long)header.Width * header.Height > MaxPixels)
        {
            throw new HattatImageException(string.Create(
                CultureInfo.InvariantCulture,
                $"The image is {header.Width} x {header.Height} pixels, which is more than the 100 million pixels that are accepted."));
        }

        if (header.Format == ImageFormat.Png && Math.Max(header.Width, header.Height) > MaxPngSide)
        {
            throw new HattatImageException(string.Create(
                CultureInfo.InvariantCulture,
                $"The image is {header.Width} x {header.Height} pixels, and a PNG with a side of more than 1 million pixels is not accepted."));
        }

        return header;
    }

    /// <summary>
    /// Walks a JPEG file from its start to its end marker (EOI) and refuses it if the bytes end before. The decoder of Skia takes a progressive file
    /// that is cut after its first scan as whole, and a file of that kind prints blurred, or not at all in some viewers, so the end is looked for
    /// here: the blocks are passed by their lengths, the data of a scan up to the next marker that is not a stuffed zero (0xFF 0x00) or a restart
    /// (RST), either of them with any number of fill bytes (0xFF) before its code. Bytes between two blocks that are not a marker, and a stuffed zero
    /// between two blocks, are passed over up to the next 0xFF, as the decoder does. What comes after the end marker is not read.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <exception cref="HattatImageException">The file ends before its end marker, or has a block with a length that is not valid.</exception>
    public static void RequireWholeJpeg(ReadOnlySpan<byte> bytes)
    {
        var at = 2; // past the start of the file (SOI), which the format check has seen
        while (true)
        {
            // The decoder looks for the next 0xFF where the bytes are not a marker, and so does this walk (a file of that kind was loaded before the
            // walk was made).
            while (at < bytes.Length && bytes[at] != 0xFF)
            {
                at++;
            }

            while (at < bytes.Length && bytes[at] == 0xFF)
            {
                at++;
            }

            if (at >= bytes.Length)
            {
                throw NotWhole();
            }

            var marker = bytes[at++];
            if (marker == 0xD9)
            {
                return;
            }

            if (marker is 0x00 or 0x01 or 0xD8 or (>= 0xD0 and <= 0xD7))
            {
                continue; // a stuffed zero, and the markers that have no length and no data
            }

            if (bytes.Length - at < 2)
            {
                throw NotWhole();
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);
            if (length < 2)
            {
                throw new HattatImageException("The JPEG image is damaged: a block has a length that is not valid.");
            }

            if (bytes.Length - at < length)
            {
                throw NotWhole();
            }

            // The data of a scan is passed by the rule of the loop: it is not a marker up to the next 0xFF, and a stuffed zero, a restart and the
            // fill bytes before a code are skipped as the markers that have no length.
            at += length;
        }
    }

    /// <summary>
    /// Refuses a WebP that is shorter than its start says: the header of the file gives the number of bytes that follow it. The decoder of Skia takes
    /// a file that is a byte short as whole, so the number is looked at here. Bytes that come after it are not read.
    /// </summary>
    /// <param name="bytes">The whole file, whose first 8 bytes <see cref="Read"/> has seen.</param>
    /// <exception cref="HattatImageException">The file ends before the number of bytes that its header gives.</exception>
    public static void RequireWholeWebP(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length - 8L < BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]))
        {
            throw new HattatImageException("The WebP image is not complete: the file ends before all of it was read.");
        }
    }

    /// <summary>The name of a format as a message gives it.</summary>
    public static string NameOf(ImageFormat format) => format switch
    {
        ImageFormat.Png => "PNG",
        ImageFormat.Jpeg => "JPEG",
        ImageFormat.Gif => "GIF",
        ImageFormat.WebP => "WebP",
        ImageFormat.Svg => "SVG",
        ImageFormat.Bmp => "BMP",
        ImageFormat.Tiff => "TIFF",
        _ => "unknown",
    };

    private static HattatImageException NotWhole() =>
        new("The JPEG image is not complete: the file ends before all of it was read.");

    // The format that the first bytes of a file say. PNG and JPEG are told by their signatures; the others only so that the message can name them.
    private static ImageFormat FormatOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(PngSignature))
        {
            return ImageFormat.Png;
        }

        if (bytes is [0xFF, 0xD8, 0xFF, ..])
        {
            return ImageFormat.Jpeg;
        }

        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))
        {
            return ImageFormat.Gif;
        }

        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return ImageFormat.WebP;
        }

        if (bytes.StartsWith("II*\0"u8) || bytes.StartsWith("MM\0*"u8))
        {
            return ImageFormat.Tiff;
        }

        if (IsBmp(bytes))
        {
            return ImageFormat.Bmp;
        }

        return IsSvg(bytes) ? ImageFormat.Svg : ImageFormat.Unknown;
    }

    // "BM", and then, where the header of the bitmap starts, one of the sizes that the versions of the format have (a text that starts with "BM" has
    // none of them).
    private static bool IsBmp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 18 || !bytes.StartsWith("BM"u8))
        {
            return false;
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]) is 12 or 40 or 52 or 56 or 64 or 108 or 124;
    }

    // A text whose first tag, with the mark of the byte order and white space before it left out, is
    // "<svg", or is a declaration of XML, a comment or a doctype that
    // has the tag after it within the first bytes. A sentence that has the word in it is not one.
    private static bool IsSvg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(Utf8Mark))
        {
            bytes = bytes[Utf8Mark.Length..];
        }

        var start = 0;
        while (start < bytes.Length && bytes[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            start++;
        }

        var text = bytes[start..];
        if (text.StartsWith("<svg"u8))
        {
            return true;
        }

        return (text.StartsWith("<?xml"u8) || text.StartsWith("<!--"u8) || text.StartsWith("<!DOCTYPE svg"u8))
            && text[..Math.Min(text.Length, SvgSearch)].IndexOf("<svg"u8) >= 0;
    }

    private static string Refusal(ImageFormat format)
    {
        const string Accepted = "only PNG, JPEG and WebP images are accepted.";
        return format switch
        {
            ImageFormat.Unknown => $"The format of the image is unknown; {Accepted}",
            ImageFormat.Svg => $"The image is an SVG: load it with DocumentImage.LoadSvg. Here {Accepted}",
            _ => $"The image is a {NameOf(format)}; {Accepted}",
        };
    }

    // The size is in the first block of a WebP: "VP8 " (a lossy frame), "VP8L" (a lossless one) or "VP8X" (the canvas of a file that has blocks of
    // its own for transparency, EXIF or animation).
    private static ImageHeader ReadWebP(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < WebPFirstBlock)
        {
            throw CutWebP();
        }

        var block = bytes.Slice(12, 4);
        var data = bytes[WebPFirstBlock..];
        int width;
        int height;
        if (block.SequenceEqual("VP8X"u8))
        {
            // The flags (4 bytes), then the width and the height of the canvas minus 1, 3 bytes each.
            if (data.Length < 10)
            {
                throw CutWebP();
            }

            width = 1 + Number24(data[4..]);
            height = 1 + Number24(data[7..]);
        }
        else if (block.SequenceEqual("VP8L"u8))
        {
            // The signature (1 byte), then 14 bits of the width minus 1 and 14 of the height minus 1.
            if (data.Length < 5)
            {
                throw CutWebP();
            }

            if (data[0] != 0x2F)
            {
                throw DamagedWebP();
            }

            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
            width = 1 + (int)(bits & 0x3FFF);
            height = 1 + (int)((bits >> 14) & 0x3FFF);
        }
        else if (block.SequenceEqual("VP8 "u8))
        {
            // The tag of the frame (3 bytes, whose lowest bit is 0 for a key frame), the start code, and 14 bits each of the width and the height.
            if (data.Length < 10)
            {
                throw CutWebP();
            }

            if ((data[0] & 1) != 0 || !data.Slice(3, 3).SequenceEqual((ReadOnlySpan<byte>)[0x9D, 0x01, 0x2A]))
            {
                throw DamagedWebP();
            }

            width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3FFF;
            height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3FFF;
            if (width == 0 || height == 0)
            {
                throw DamagedWebP();
            }
        }
        else
        {
            throw DamagedWebP();
        }

        return new ImageHeader(ImageFormat.WebP, width, height);
    }

    private static int Number24(ReadOnlySpan<byte> bytes) => bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    private static HattatImageException CutWebP() => new("The WebP image is not complete: the file ends inside its header.");

    private static HattatImageException DamagedWebP() => new("The WebP image is damaged: its header is not what it is to be.");

    // The size is in the first block of a PNG (after the signature: 4 bytes of length, "IHDR", then the width and the height as 4 bytes each).
    private static ImageHeader ReadPng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < PngSizeEnd)
        {
            throw new HattatImageException("The PNG image is not complete: the file ends inside its header.");
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) != 13 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            throw new HattatImageException("The PNG image is damaged: its header is not where it is to be.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw new HattatImageException("The PNG image is damaged: its header gives a size that is not valid.");
        }

        return new ImageHeader(ImageFormat.Png, (int)width, (int)height);
    }

    // The size is in the frame of a JPEG, which comes after the blocks that start the file (the tables, the block of the file, the EXIF block).
    private static ImageHeader ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        var at = 2;
        while (true)
        {
            // A marker is 0xFF and then its code, and any number of 0xFF may come before the code.
            if (at >= bytes.Length)
            {
                throw new HattatImageException("The JPEG image is not complete: the file ends before its size is given.");
            }

            if (bytes[at] != 0xFF)
            {
                throw new HattatImageException("The JPEG image is damaged: a marker is not where it is to be.");
            }

            while (at < bytes.Length && bytes[at] == 0xFF)
            {
                at++;
            }

            if (at >= bytes.Length)
            {
                throw new HattatImageException("The JPEG image is not complete: the file ends before its size is given.");
            }

            var marker = bytes[at++];
            if (marker is 0x00 or 0xD9 or 0xDA)
            {
                // A stuffed zero, the end of the image, or the start of the data: all of them before a frame.
                throw new HattatImageException("The JPEG image is damaged: its data starts before its size is given.");
            }

            if (marker is 0x01 or 0xD8 or (>= 0xD0 and <= 0xD7))
            {
                continue; // these have no length and no data
            }

            if (bytes.Length - at < 2)
            {
                throw new HattatImageException("The JPEG image is not complete: the file ends before its size is given.");
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);
            if (length < 2)
            {
                throw new HattatImageException("The JPEG image is damaged: a block has a length that is not valid.");
            }

            // A frame is every code from 0xC0 to 0xCF but those of the tables of Huffman (C4), the extension (C8) and the tables of arithmetic coding
            // (CC).
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                // The length (2 bytes), the precision (1), the height and the width (2 each).
                if (bytes.Length - at < 7)
                {
                    throw new HattatImageException("The JPEG image is not complete: the file ends before its size is given.");
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 3)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]);
                if (width == 0 || height == 0)
                {
                    throw new HattatImageException("The JPEG image is damaged: its header gives a size that is not valid.");
                }

                return new ImageHeader(ImageFormat.Jpeg, width, height);
            }

            at += length;
        }
    }
}
