using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Image files for the tests, made in code with fixed contents (no file of an image is in the repository). A PNG is written by the code below, with
/// the pixels stored and not compressed, so that its bytes are the same on every system and in every version of the library that makes PNG files (a
/// golden file may hold the hash of them). A JPEG is made by the encoder of Skia, so that its bytes are those of the system and the test that uses
/// one compares what comes out of the library with the bytes it was given, and never with fixed ones.
/// </summary>
internal static class TestImages
{
    /// <summary>The colour types of a PNG file that the tests write (8 bits for each channel).</summary>
    public enum PngKind
    {
        Gray = 0,
        Rgb = 2,
        GrayAlpha = 4,
        Rgba = 6,
    }

    /// <summary>A PNG of red, green, blue and alpha (colour type 6): <paramref name="pixel"/> gives the four numbers of the pixel at a column and a
    /// row.</summary>
    public static byte[] Png(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel) =>
        Png(width, height, PngKind.Rgba, (x, y) =>
        {
            var (r, g, b, a) = pixel(x, y);
            return [r, g, b, a];
        });

    /// <summary>A PNG with no alpha (colour type 2).</summary>
    public static byte[] PngRgb(int width, int height, Func<int, int, (byte R, byte G, byte B)> pixel) =>
        Png(width, height, PngKind.Rgb, (x, y) =>
        {
            var (r, g, b) = pixel(x, y);
            return [r, g, b];
        });

    /// <summary>A PNG of one channel of grey (colour type 0).</summary>
    public static byte[] PngGray(int width, int height, Func<int, int, byte> pixel) => Png(width, height, PngKind.Gray, (x, y) => [pixel(x, y)]);

    /// <summary>A PNG of one channel of grey with 16 bits (colour type 0): <paramref name="pixel"/> gives a value from 0 to 65,535.</summary>
    public static byte[] PngGray16(int width, int height, Func<int, int, ushort> pixel)
    {
        var rows = new byte[height * ((width * 2) + 1)];
        var at = 0;
        for (var y = 0; y < height; y++)
        {
            rows[at++] = 0; // the filter of the row: none
            for (var x = 0; x < width; x++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(rows.AsSpan(at), pixel(x, y));
                at += 2;
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 16; // the bit depth
        header[9] = (byte)PngKind.Gray;
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", Stored(rows));
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    /// <summary>
    /// A PNG of one channel of grey (a square of 4 pixels) that holds a colour profile of a grey with a gamma, as a scanner or an editor writes. The
    /// profile is made here (the encoder of Skia does not write one of a grey): the header of a profile of the class of a monitor, the space of grey,
    /// and one tag that has the curve of tones, which is a power.
    /// </summary>
    public static byte[] PngGrayWithProfile(byte tone, double gamma)
    {
        var profile = GrayProfile(gamma);

        // The block of the profile: its name, a zero, the method of compression (0, deflate) and the compressed profile.
        using var packed = new MemoryStream();
        packed.Write(Encoding.ASCII.GetBytes("gray\0\0"));
        using (var deflate = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(profile);
        }

        var plain = PngGray(4, 4, (_, _) => tone);
        const int AfterHeader = 8 + 4 + 4 + 13 + 4;
        using var file = new MemoryStream();
        file.Write(plain.AsSpan(0, AfterHeader));
        Chunk(file, "iCCP", packed.ToArray());
        file.Write(plain.AsSpan(AfterHeader));
        return file.ToArray();
    }

    // A profile of a grey with a gamma (the data of a profile that a PNG holds in iCCP and a JPEG holds in APP2): the header of a profile of the
    // class of a monitor, the space of grey, and one tag that has the curve of tones, which is a power.
    private static byte[] GrayProfile(double gamma)
    {
        var profile = new byte[192];
        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)profile.Length);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(8), 0x02400000); // version 2.4
        Encoding.ASCII.GetBytes("mntr", profile.AsSpan(12)); // the class of the profile
        Encoding.ASCII.GetBytes("GRAY", profile.AsSpan(16)); // the space of the data
        Encoding.ASCII.GetBytes("XYZ ", profile.AsSpan(20)); // the space that the profile connects to
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(24), 2020); // the date: 1 January 2020
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(28), 1);
        Encoding.ASCII.GetBytes("acsp", profile.AsSpan(36));
        WriteD50(profile.AsSpan(68)); // the light of the profile
        // Two tags: the curve of tones (at 156, 14 bytes) and the white point (at 172, 20 bytes).
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(128), 2);
        Encoding.ASCII.GetBytes("kTRC", profile.AsSpan(132));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(136), 156);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(140), 14);
        Encoding.ASCII.GetBytes("wtpt", profile.AsSpan(144));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(148), 172);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(152), 20);
        Encoding.ASCII.GetBytes("curv", profile.AsSpan(156));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(164), 1); // one number: the power, with 8 bits after the point
        BinaryPrimitives.WriteUInt16BigEndian(profile.AsSpan(168), (ushort)Math.Round(gamma * 256));
        Encoding.ASCII.GetBytes("XYZ ", profile.AsSpan(172));
        WriteD50(profile.AsSpan(180));

        return profile;
    }

    // The white of the light D50 (0.9642, 1 and 0.8249) as three numbers with 16 bits after the point.
    private static void WriteD50(Span<byte> target)
    {
        BinaryPrimitives.WriteUInt32BigEndian(target, 0x0000F6D6);
        BinaryPrimitives.WriteUInt32BigEndian(target[4..], 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(target[8..], 0x0000D32D);
    }

    /// <summary>A PNG of a grey and an alpha (colour type 4).</summary>
    public static byte[] PngGrayAlpha(int width, int height, Func<int, int, (byte Gray, byte Alpha)> pixel) =>
        Png(width, height, PngKind.GrayAlpha, (x, y) =>
        {
            var (gray, alpha) = pixel(x, y);
            return [gray, alpha];
        });

    /// <summary>A PNG of the kind: <paramref name="pixel"/> gives the channels of the pixel at a column and a row, as many as the kind has.</summary>
    public static byte[] Png(int width, int height, PngKind kind, Func<int, int, byte[]> pixel)
    {
        var channels = kind switch
        {
            PngKind.Gray => 1,
            PngKind.Rgb => 3,
            PngKind.GrayAlpha => 2,
            _ => 4,
        };
        var rows = new byte[height * ((width * channels) + 1)];
        var at = 0;
        for (var y = 0; y < height; y++)
        {
            rows[at++] = 0; // the filter of the row: none
            for (var x = 0; x < width; x++)
            {
                var channelsOfPixel = pixel(x, y);
                Assert.Equal(channels, channelsOfPixel.Length);
                channelsOfPixel.CopyTo(rows, at);
                at += channels;
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // the bit depth
        header[9] = (byte)kind;
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", Stored(rows));
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    /// <summary>
    /// A PNG that has the signature and the header of the size and nothing after it: a file that is cut after the header, and that a decoder refuses
    /// as not complete, but whose size is to be read from its start.
    /// </summary>
    public static byte[] PngHeaderOnly(int width, int height)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = (byte)PngKind.Rgba;
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR", header);
        return file.ToArray();
    }

    /// <summary>A JPEG made by the encoder of Skia (colour, opaque).</summary>
    public static byte[] Jpeg(int width, int height, Func<int, int, SKColor> pixel, int quality = 95)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, pixel(x, y));
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data.ToArray();
    }

    /// <summary>
    /// A JPEG of one channel of grey (a square of 16 pixels, made by the encoder of Skia) that holds the profile of
    /// <see cref="PngGrayWithProfile"/> in a block APP2 put right after the start of the file, as a scanner or an editor writes it.
    /// </summary>
    public static byte[] JpegGrayWithProfile(byte tone, double gamma) => JpegGrayWithProfile(16, 16, (_, _) => tone, gamma);

    /// <summary>
    /// A JPEG of one channel of grey of a size, with a tone for each pixel, that holds the profile of <see cref="PngGrayWithProfile"/> as
    /// <see cref="JpegGrayWithProfile(byte, double)"/> does.
    /// </summary>
    public static byte[] JpegGrayWithProfile(int width, int height, Func<int, int, byte> tone, double gamma)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        var pixels = bitmap.GetPixelSpan();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = tone(x, y);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 100);
        var jpeg = data.ToArray();
        Assert.True(jpeg is [0xFF, 0xD8, ..], "a JPEG starts with the marker SOI");

        var profile = GrayProfile(gamma);
        using var block = new MemoryStream();
        block.Write([0xFF, 0xE2]);
        var length = 2 + 12 + 2 + profile.Length; // the two of the length, "ICC_PROFILE" and a zero, the number of the part and of the parts
        block.WriteByte((byte)(length >> 8));
        block.WriteByte((byte)length);
        block.Write("ICC_PROFILE\0"u8);
        block.Write([1, 1]);
        block.Write(profile);
        return [.. jpeg.AsSpan(0, 2), .. block.ToArray(), .. jpeg.AsSpan(2)];
    }

    /// <summary>A JPEG that has the start of the file, the frame that gives its size, and nothing after it.</summary>
    public static byte[] JpegHeaderOnly(int width, int height)
    {
        using var file = new MemoryStream();
        file.Write([0xFF, 0xD8]);
        file.Write([0xFF, 0xC0, 0x00, 0x11, 0x08]);
        file.Write([(byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width]);
        file.Write([0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01]);
        return file.ToArray();
    }

    /// <summary>The same JPEG with a block of EXIF that holds only the orientation (1 to 8), put right after the start of the file.</summary>
    public static byte[] WithExifOrientation(byte[] jpeg, int orientation)
    {
        Assert.True(jpeg is [0xFF, 0xD8, ..], "a JPEG starts with the marker SOI");
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, // APP1, 34 bytes with the two of the length
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // big endian, the first directory at 8
            0x00, 0x01, // one entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00, // orientation, short, one value
            0x00, 0x00, 0x00, 0x00, // no other directory
        ];
        return [.. jpeg.AsSpan(0, 2), .. exif, .. jpeg.AsSpan(2)];
    }

    /// <summary>
    /// A CMYK JPEG of 8 x 8 pixels (four components and the Adobe marker, which says the values are inverted), made with another program (Pillow):
    /// the left half is cyan, and the right half is yellow. Skia cannot write one.
    /// </summary>
    public static byte[] CmykJpeg() => Convert.FromBase64String(CmykJpegBase64);

    /// <summary>
    /// A progressive JPEG of 40 x 32 pixels in colour (965 bytes, made with another program, Pillow: the red grows to the right, the green downward,
    /// with a check of blue). A progressive file has its image in several scans of the whole picture, and the decoder of Skia says that a file that
    /// is cut after the first scan is whole.
    /// </summary>
    public static byte[] ProgressiveJpeg() => Convert.FromBase64String(ProgressiveJpegBase64);

    /// <summary>The same picture as <see cref="ProgressiveJpeg"/> in one channel of grey (505 bytes).</summary>
    public static byte[] ProgressiveGrayJpeg() => Convert.FromBase64String(ProgressiveGrayJpegBase64);

    /// <summary>
    /// The picture of <see cref="ProgressiveJpeg"/> as a JPEG of one scan that has a restart marker (RST0) in its data after each row of blocks
    /// (1,257 bytes, made with Pillow).
    /// </summary>
    public static byte[] RestartJpeg() => Convert.FromBase64String(RestartJpegBase64);

    /// <summary>
    /// A PNG of 8 x 8 pixels of one colour (the numbers of its channels are those of the file) that holds a profile of colours of a wide space, which
    /// the encoder of Skia writes; a viewer that reads the profile shows a different colour from the numbers.
    /// </summary>
    public static byte[] PngWithProfile(byte red, byte green, byte blue) => WithProfile(SKEncodedImageFormat.Png, red, green, blue);

    /// <summary>A JPEG of 16 x 16 pixels of one colour, with a profile of a wide space as <see cref="PngWithProfile"/> has.</summary>
    public static byte[] JpegWithProfile(byte red, byte green, byte blue) => WithProfile(SKEncodedImageFormat.Jpeg, red, green, blue);

    private static byte[] WithProfile(SKEncodedImageFormat format, byte red, byte green, byte blue)
    {
        var side = format == SKEncodedImageFormat.Png ? 8 : 16;
        using var space = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.Rec2020);
        using var bitmap = new SKBitmap(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Opaque, space));
        var pixels = bitmap.GetPixelSpan();
        for (var at = 0; at < pixels.Length; at += 4)
        {
            pixels[at] = red;
            pixels[at + 1] = green;
            pixels[at + 2] = blue;
            pixels[at + 3] = 255;
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100);
        var file = data.ToArray();
        Assert.True(file.AsSpan().IndexOf(format == SKEncodedImageFormat.Png ? "iCCP"u8 : "ICC_PROFILE"u8) >= 0, "the encoder wrote the profile");
        return file;
    }

    /// <summary>
    /// The same PNG with a block of gamma (gAMA) after its header: the number is the gamma of the file times 100,000, so that 100,000 says that the
    /// numbers of the pixels are the light itself and not the encoded value of it, and a viewer that reads the block shows them lighter.
    /// </summary>
    public static byte[] WithGamma(byte[] png, uint gamma)
    {
        // The signature, and the block of the header with its length, its name, its data and its check sum.
        const int AfterHeader = 8 + 4 + 4 + 13 + 4;
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, gamma);
        using var file = new MemoryStream();
        file.Write(png.AsSpan(0, AfterHeader));
        Chunk(file, "gAMA", number.ToArray());
        file.Write(png.AsSpan(AfterHeader));
        return file.ToArray();
    }

    /// <summary>The start of a GIF file.</summary>
    public static byte[] Gif() => Encoding.ASCII.GetBytes("GIF89a\u0001\0\u0001\0\0\0\0;");

    /// <summary>
    /// A WebP made by the encoder of Skia. A lossless one is a file with a "VP8L" block, a lossy one that has no transparency a file with a "VP8 "
    /// block, and a lossy one with transparency a file with a "VP8X" block. The bytes are those of the version of Skia.
    /// </summary>
    public static byte[] WebP(int width, int height, Func<int, int, SKColor> pixel, bool lossless = false, float quality = 95)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, pixel(x, y));
            }
        }

        using var pixels = bitmap.PeekPixels();
        var compression = lossless ? SKWebpEncoderCompression.Lossless : SKWebpEncoderCompression.Lossy;
        using var data = pixels.Encode(new SKWebpEncoderOptions(compression, lossless ? 100 : quality))
            ?? throw new InvalidOperationException("The WebP could not be written.");
        return data.ToArray();
    }

    /// <summary>The same WebP (of a "VP8 " or a "VP8L" block) with a "VP8X" block and a block of EXIF that holds the orientation.</summary>
    /// <param name="jpegPrefix">Whether the block starts with the "Exif" and two zeros that the block of a JPEG starts with.</param>
    public static byte[] WebPWithExifOrientation(byte[] webp, int width, int height, int orientation, bool jpegPrefix = false)
    {
        byte[] exif =
        [
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x01,
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00,
        ];
        byte[] block = jpegPrefix ? [.. "Exif\0\0"u8, .. exif] : exif;
        return Riff(Block("VP8X", ExtendedData(0x08, width, height)), webp[12..], Block("EXIF", block));
    }

    /// <summary>An animated WebP of a canvas, with one frame for each of the files (each of a "VP8 " or a "VP8L" block) at the top left.</summary>
    public static byte[] AnimatedWebP(int canvasWidth, int canvasHeight, int frameWidth, int frameHeight, params byte[][] frames)
    {
        var blocks = new List<byte[]> { Block("VP8X", ExtendedData(0x02, canvasWidth, canvasHeight)), Block("ANIM", new byte[6]) };
        blocks.AddRange(frames.Select(frame => Block(
            "ANMF", [0, 0, 0, 0, 0, 0, .. Number24(frameWidth - 1), .. Number24(frameHeight - 1), .. Number24(100), 0, .. frame.AsSpan(12)])));
        return Riff([.. blocks]);
    }

    /// <summary>A WebP that has a "VP8X" block with the size of its canvas and nothing after it.</summary>
    public static byte[] WebPExtendedHeaderOnly(int width, int height) => Riff(Block("VP8X", ExtendedData(0, width, height)));

    /// <summary>A WebP that has a lossless block with the size and nothing after it.</summary>
    public static byte[] WebPLosslessHeaderOnly(int width, int height)
    {
        var data = new byte[5];
        data[0] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1), (uint)(width - 1) | ((uint)(height - 1) << 14));
        return Riff(Block("VP8L", data));
    }

    /// <summary>A WebP that has the start of a lossy frame with the size and nothing after it.</summary>
    public static byte[] WebPLossyHeaderOnly(int width, int height) => Riff(Block(
        "VP8 ", [0x10, 0x00, 0x00, 0x9D, 0x01, 0x2A, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8)]));

    /// <summary>A RIFF file of the blocks of a WebP (or of the bytes that already are blocks), with the size of the file in its start.</summary>
    public static byte[] Riff(params byte[][] blocks)
    {
        var body = blocks.SelectMany(block => block).ToArray();
        var size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, body.Length + 4);
        return [.. "RIFF"u8, .. size, .. "WEBP"u8, .. body];
    }

    /// <summary>A block of a WebP: its name, its length and its data, with a byte of padding when the length is odd.</summary>
    public static byte[] Block(string name, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
        return [.. Encoding.ASCII.GetBytes(name), .. length, .. data, .. new byte[data.Length & 1]];
    }

    private static byte[] ExtendedData(byte flags, int width, int height) => [flags, 0, 0, 0, .. Number24(width - 1), .. Number24(height - 1)];

    private static byte[] Number24(int value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16)];

    /// <summary>A small SVG file.</summary>
    public static byte[] Svg() => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><rect width=\"4\" height=\"4\"/></svg>");

    /// <summary>The start of a BMP file (a header of 40 bytes for the bitmap).</summary>
    public static byte[] Bmp()
    {
        var file = new byte[14 + 40 + 4];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 1);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(28), 24);
        return file;
    }

    /// <summary>The start of a TIFF file (the byte order of Intel).</summary>
    public static byte[] Tiff() => [(byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Bytes that are no image.</summary>
    public static byte[] Text() => Encoding.ASCII.GetBytes("This is a list of books and not a picture of one.");

    /// <summary>A stream over the bytes, which is not closed by the test.</summary>
    public static MemoryStream Stream(byte[] bytes) => new(bytes);

    /// <summary>Loads an image from bytes.</summary>
    public static DocumentImage Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return DocumentImage.Load(stream);
    }

    /// <summary>Four columns of red, green, blue and white, as a picture with a few colours that are far from each other.</summary>
    public static byte[] FourColours(int width = 4, int height = 4) =>
        Png(width, height, (x, _) => (x * 4 / width) switch
        {
            0 => (255, 0, 0, 255),
            1 => (0, 255, 0, 255),
            2 => (0, 0, 255, 255),
            _ => (255, 255, 255, 255),
        });

    // One chunk: its length, its name, its data and the CRC of the name and the data.
    private static void Chunk(Stream file, string name, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        var body = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(name, body);
        data.CopyTo(body, 4);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(body));
        file.Write(number);
    }

    // The data of a zlib stream that stores what it is given in blocks that are not compressed.
    private static byte[] Stored(byte[] data)
    {
        using var stream = new MemoryStream();
        stream.Write([0x78, 0x01]);
        const int Block = 65535;
        for (var offset = 0; offset == 0 || offset < data.Length; offset += Block)
        {
            var count = Math.Min(Block, data.Length - offset);
            var last = offset + count >= data.Length;
            stream.WriteByte(last ? (byte)1 : (byte)0);
            stream.WriteByte((byte)count);
            stream.WriteByte((byte)(count >> 8));
            stream.WriteByte((byte)~count);
            stream.WriteByte((byte)(~count >> 8));
            stream.Write(data, offset, count);
        }

        uint a = 1, b = 0;
        foreach (var value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        Span<byte> adler = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(adler, (b << 16) | a);
        stream.Write(adler);
        return stream.ToArray();
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    // 379 bytes of a file that another program wrote (see CmykJpeg); it is data and not text, and it is cut in lines for the width of the page.
    private const string CmykJpegBase64 =
        "/9j/7gAOQWRvYmUAZAAAAAAA/9sAQwACAQEBAQECAQEBAgICAgIEAwICAgIFBAQDBAYFBgYGBQYGBgcJCAYHCQcGBggLCAkKCgoKCgYICwwLCg" +
        "wJCgoK/8AAFAgACAAIBEMRAE0RAFkRAEsRAP/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQEC" +
        "AwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dX" +
        "Z3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/aAA4E" +
        "QwBNAFkASwAAPwBv/BjH/wA3Rf8Ack/+5+v38pv/AAfOf82u/wDc7f8AuAr9/K//2Q==";

    // Data and not text, cut in lines for the width of the page (see ProgressiveJpeg).
    private const string ProgressiveJpegBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFR" +
        "T/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wgARCAAgACgDASIAAhEBAxEB" +
        "/8QAFwABAQEBAAAAAAAAAAAAAAAABQAGB//EABgBAQADAQAAAAAAAAAAAAAAAAUEBgcI/9oADAMBAAIQAxAAAAHgSr6rkIBV5YjRgLZxd8z6r6sDjQBV9Q" +
        "jRQbZxV8//xAAXEAADAQAAAAAAAAAAAAAAAAAAAwQU/9oACAEBAAEFAlyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZ" +
        "hcmY/8QAIBEAAQMDBQEAAAAAAAAAAAAABAARMQIDEgVBgaHw4f/aAAgBAwEBPwEA9+e0Ae/pVg7Kh5QGoP6UAe+/1WDsqHlf/8QAJREAAQIDBwUAAAAAAA" +
        "AAAAAAExESAAOCAQIEFGOiswUxQUJh/9oACAECAQE/AZuMBpjqC7kJtibjAaY6gu5CbYvdWydoMyBPRr0q8r3+KkTcYDTHUF3ITbE3GA0x1BdyE2xe6tk7" +
        "QZkCejXpV5Xv8VI//8QAGBAAAwEBAAAAAAAAAAAAAAAAABFSEjH/2gAIAQEABj8CplMplMplMpnNMplMplMplMplMplMplM//8QAGBAAAwEBAAAAAAAAAA" +
        "AAAAAAAFGhEfH/2gAIAQEAAT8hUjgrHBWOCkRWOCscFI4cpwVjgpHBCOCscFI4KRwVjgrEUjgpHBWOCkcP/9oADAMBAAIAAwAAABDOgzKU/wD/xAAcEQAC" +
        "AgMBAQAAAAAAAAAAAAARIQCBcaGxMZH/2gAIAQMBAT8QSZ+E4NxJk0nBuAAyINRBk0nBuJejScG4ADMg1P/EAB4RAAAGAgMAAAAAAAAAAAAAAAARITFBUW" +
        "HwAYHR/9oACAECAQE/ELW4tzK4IWtxbmVwQ9g/WPLk+gLW4tzK4IWtxbmVwQ9g/WPLk+gP/8QAGxAAAQUBAQAAAAAAAAAAAAAAIQAxUZGh4RH/2gAIAQEA" +
        "AT8QB565QGdi5QHPXKBzh5coDOxcoDOxcoHM1coDG1coDOxcoHO1coXMxcoDO1coHnrlA52LlAc9coDOPlygeeuUDnauUBnauUDnauV//9k=";

    // See ProgressiveGrayJpeg.
    private const string ProgressiveGrayJpegBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFR" +
        "T/wgALCAAgACgBAREA/8QAFgABAQEAAAAAAAAAAAAAAAAABQYH/9oACAEBAAAAAcCVVVVn1VFlJ9VVVWfVVUV//8QAFxAAAwEAAAAAAAAAAAAAAAAAAAME" +
        "FP/aAAgBAQABBQJcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmFyZhcmYXJmP/EABgQAAMBAQAAAAAAAAAAAAAAAAARUhIx/9" +
        "oACAEBAAY/AqZTKZTKZTKZzTKZTKZTKZTKZTKZTKZTP//EABgQAAMBAQAAAAAAAAAAAAAAAABRoRHx/9oACAEBAAE/IVI4KxwVjgpEVjgrHBSOHKcFY4KR" +
        "wQjgrHBSOCkcFY4KxFI4KRwVjgpHD//aAAgBAQAAABDheD//xAAbEAABBQEBAAAAAAAAAAAAAAAhADFRkaHhEf/aAAgBAQABPxAHnrlAZ2LlAc9coHOHly" +
        "gM7FygM7FygczVygMbVygM7Fygc7VyhczFygM7VygeeuUDnYuUBz1ygM4+XKB565QOdq5QGdq5QOdq5X//2Q==";

    // See RestartJpeg.
    private const string RestartJpegBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFR" +
        "T/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAgACgDASIAAhEBAxEB" +
        "/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2" +
        "JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5" +
        "usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBA" +
        "QAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0" +
        "dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/90ABAAD/9oADA" +
        "MBAAIRAxEAPwD4G03wn/wjWPk+0+f/AMA24/P1rqtN8J/8Izj5PtPn+23bj8/Wu903wn/wjOPk+0+f7bduPz9a6rTfCf8AwjWPk+0+d7bNuPz9a+5xWc/U" +
        "ev1b6t/3E+p+0+/6x9Yv5+yv0seNkOf81tb83y5rflb8TgtN8J/8Izj5PtPn/wDANuPz9a6nTfCf/CNY+T7T5/ttxj8/Wu903wn/AMIzj939p8/22bcfn6" +
        "11em+E/wDhGcfJ9p8/227cfn618his5+o9fq31b/uJ9T9p9/1j6xfz9lfpY/ovIc/5ra3v8ua35W/E4HTfCf8AwjOPk+0+f7bduPz9aK9n03wn/wAI1j5P" +
        "tPn+2zbj8/Wivl6vFn9jy+o/2l9Q5P8Alx7L2/JfX+LZ83Nfn393m5eh+8YHPPaUVK3N53tf5H//0OU07wn/AMI1j5PtPne23bj8/Wuq03wn/wAIzj5PtP" +
        "n+2zbj8/Wu903wn/wjOPk+0+f7bMY/P1rqtN8J/wDCNY+T7T5//ANuPz9a+ExWc/Uev1b6t/3E+p+0+/6x9Yv5+yv0sfynkPEHNbW9/lzW/K34nBab4T/4" +
        "RrHyfafP/wCAbcfn611Om+E/+Eax8n2nz/bbtx+frXfab4T/AOEax8n2nz/bZtx+frXU6b4T/wCEZx8n2nz/AG2bcfn618his5+o9fq31b/uJ9T9p9/1j6" +
        "xfz9lfpY/ovIc/5re9e/y5rflb8TgtN8J/8Izj5PtPn/8AANuPz9aK9n03wn/wjWPk+0+f7bNuPz9aK+Wq8Wf2PL6j/aX1Dk/5cey9vyX1/i2fNzX59/d5" +
        "uXofvGBzz2lFStz+d7X+R//Z";
}
