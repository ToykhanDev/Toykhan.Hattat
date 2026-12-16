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

    /// <summary>The start of a GIF file.</summary>
    public static byte[] Gif() => Encoding.ASCII.GetBytes("GIF89a\u0001\0\u0001\0\0\0\0;");

    /// <summary>The start of a WebP file.</summary>
    public static byte[] WebP() => [.. "RIFF"u8, 0x1A, 0, 0, 0, .. "WEBPVP8L"u8, 0x0D, 0, 0, 0, 0x2F, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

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
}
