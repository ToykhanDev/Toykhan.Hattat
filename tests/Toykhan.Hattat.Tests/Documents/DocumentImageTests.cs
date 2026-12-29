using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// The pictures of a document: what is read from the start of a file and what is refused (<see cref="ImageHeader"/>), how a file is loaded
/// (<see cref="DocumentImage.Load"/>), what a page does with a picture it is given (<see cref="Page.AddImage"/>: the checks, and the box that the
/// picture is placed in), and what the display list says of it. What the outputs draw is in the tests of the output.
/// </summary>
public class DocumentImageTests
{
    // One 1/64 of a point is the unit of the display list.
    private static long Units(double points) => (long)Math.Round(points * 64, MidpointRounding.AwayFromZero);

    private static Document NewDocument(FontCollection fonts) => new(new DocumentOptions { Fonts = fonts });

    private static ImageItem OnlyImage(Document document, int page = 0) =>
        Assert.Single(document.BuildDisplayLists()[page].Items.OfType<ImageItem>());

    private static int ItemCount(Document document) => document.BuildDisplayLists()[0].Items.Count;

    private static byte[] Flat(int width, int height) => TestImages.Png(width, height, (_, _) => (10, 20, 30, 255));

    // A stream that gives a few bytes at a time and cannot seek, as the body of a request does.
    private sealed class ReadOnlyStream(byte[] bytes, int step = 3) : Stream
    {
        private int _at;

        public bool Closed { get; private set; }

        public override bool CanRead => !Closed;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var taken = Math.Min(Math.Min(count, step), bytes.Length - _at);
            Array.Copy(bytes, _at, buffer, offset, taken);
            _at += taken;
            return taken;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }

    // A stream whose read fails with an exception of the test after it has given some bytes.
    private sealed class BrokenStream(byte[] bytes, Exception failure) : Stream
    {
        private int _at;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_at >= bytes.Length / 2)
            {
                throw failure;
            }

            var taken = Math.Min(count, bytes.Length / 2 - _at);
            Array.Copy(bytes, _at, buffer, offset, taken);
            _at += taken;
            return taken;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ---- what is read from the start of a file -------------------------------------------------------------------------------

    [Fact]
    public void The_size_of_a_PNG_and_of_a_JPEG_is_read_from_the_start_of_the_file()
    {
        var png = ImageHeader.Read(Flat(7, 3));
        var jpeg = ImageHeader.Read(TestImages.Jpeg(9, 5, (x, y) => new SkiaSharp.SKColor((byte)(x * 20), (byte)(y * 40), 90)));

        Assert.Equal(new ImageHeader(ImageFormat.Png, 7, 3), png);
        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 9, 5), jpeg);
    }

    [Fact]
    public void The_size_is_read_from_the_header_alone_when_the_rest_of_the_file_is_not_there()
    {
        Assert.Equal(new ImageHeader(ImageFormat.Png, 640, 480), ImageHeader.Read(TestImages.PngHeaderOnly(640, 480)));
        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 640, 480), ImageHeader.Read(TestImages.JpegHeaderOnly(640, 480)));
    }

    [Fact]
    public void The_size_of_a_JPEG_is_found_after_the_blocks_that_come_before_its_frame()
    {
        // The EXIF block comes first here, and the encoder's own blocks (the tables and the marker of the file) before the frame.
        var jpeg = TestImages.WithExifOrientation(TestImages.Jpeg(11, 6, (x, y) => new SkiaSharp.SKColor((byte)x, (byte)y, 1)), 6);

        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 11, 6), ImageHeader.Read(jpeg));
    }

    [Theory]
    [InlineData(10_000, 10_000, true)]
    [InlineData(10_001, 10_000, false)]
    [InlineData(1_000_000, 100, true)]
    [InlineData(1_000_000, 101, false)]
    [InlineData(99_999, 1_001, false)]
    [InlineData(int.MaxValue, int.MaxValue, false)]
    public void A_PNG_of_more_than_a_hundred_million_pixels_is_refused_from_its_header(int width, int height, bool accepted)
    {
        var header = TestImages.PngHeaderOnly(width, height);

        if (accepted)
        {
            Assert.Equal(new ImageHeader(ImageFormat.Png, width, height), ImageHeader.Read(header));
            return;
        }

        var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(header));
        Assert.Contains("100 million", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10_000, 10_000, true)]
    [InlineData(65_535, 1_525, true)]
    [InlineData(65_535, 1_526, false)]
    [InlineData(65_535, 65_535, false)]
    public void A_JPEG_of_more_than_a_hundred_million_pixels_is_refused_from_its_header(int width, int height, bool accepted)
    {
        var header = TestImages.JpegHeaderOnly(width, height);

        if (accepted)
        {
            Assert.Equal(new ImageHeader(ImageFormat.Jpeg, width, height), ImageHeader.Read(header));
            return;
        }

        var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(header));
        Assert.Contains("100 million", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1_000_000, 1, true)]
    [InlineData(1_000_001, 1, false)]
    [InlineData(1, 1_000_000, true)]
    [InlineData(1, 1_000_001, false)]
    public void A_PNG_with_a_side_of_more_than_a_million_pixels_is_refused_from_its_header_by_what_it_is(int width, int height, bool accepted)
    {
        // The decoder takes no more, and for a larger side it only says that the file is not complete: the header says what is the matter instead.
        var header = TestImages.PngHeaderOnly(width, height);

        if (accepted)
        {
            Assert.Equal(new ImageHeader(ImageFormat.Png, width, height), ImageHeader.Read(header));
            return;
        }

        var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(header));
        Assert.Contains("1 million", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not complete", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_PNG_with_the_longest_side_that_is_accepted_is_loaded()
    {
        var image = TestImages.Load(TestImages.PngGray(1_000_000, 1, (x, _) => (byte)x));

        Assert.Equal((1_000_000, 1), (image.PixelWidth, image.PixelHeight));
    }

    [Fact]
    public void A_header_that_has_no_size_or_a_size_of_nothing_is_not_a_picture()
    {
        var zero = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.PngHeaderOnly(0, 5)));
        var jpegZero = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.JpegHeaderOnly(5, 0)));
        var tooLongForAnInt = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.PngHeaderOnly(int.MinValue, 5)));
        var cutAtTheSignature = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.PngHeaderOnly(5, 5).AsSpan(0, 12)));
        var cutBeforeTheFrame = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.JpegHeaderOnly(5, 5).AsSpan(0, 8)));

        Assert.Contains("damaged", zero.Message, StringComparison.Ordinal);
        Assert.Contains("damaged", jpegZero.Message, StringComparison.Ordinal);
        Assert.Contains("damaged", tooLongForAnInt.Message, StringComparison.Ordinal);
        Assert.Contains("not complete", cutAtTheSignature.Message, StringComparison.Ordinal);
        Assert.Contains("not complete", cutBeforeTheFrame.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_JPEG_that_starts_its_data_before_it_has_a_frame_is_damaged()
    {
        // SOI, then the start of the scan (SOS) with no frame before it.
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00];

        var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(jpeg));

        Assert.Contains("damaged", failure.Message, StringComparison.Ordinal);
    }

    // The frame of a JPEG that gives a size of 40 x 30 pixels, as the file that has only a header has it (without the first two bytes of the file).
    private static byte[] Frame() => TestImages.JpegHeaderOnly(40, 30)[2..];

    private static byte[] Soi => [0xFF, 0xD8];

    [Fact]
    public void A_marker_of_a_JPEG_may_have_any_number_of_fill_bytes_before_its_code()
    {
        // 0xFF is the fill that may come before any marker, and one or three are read the same.
        byte[] comment = [0xFF, 0xFE, 0x00, 0x04, 0x61, 0x62];
        byte[] fill = [0xFF, 0xFF, 0xFF];

        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, .. fill, .. Frame()]));
        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, .. comment, .. fill, .. Frame()]));
        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, .. comment, 0xFF, .. Frame()]));
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0xD0)]
    [InlineData(0xD7)]
    [InlineData(0xD8)]
    public void A_marker_of_a_JPEG_that_has_no_length_is_passed_over_to_find_the_frame(int code)
    {
        // The temporary marker (TEM), the restart markers (RST) and a second start of the file (SOI) have no length and no data; the two bytes that
        // come after them are the marker of the frame and not a length.
        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, 0xFF, (byte)code, .. Frame()]));
    }

    [Theory]
    [InlineData(0xC4)]
    [InlineData(0xC8)]
    [InlineData(0xCC)]
    public void A_block_that_has_a_code_of_a_frame_but_is_not_one_is_passed_over(int code)
    {
        // The tables of Huffman (C4), the extension (C8) and the tables of arithmetic coding (CC) are between the codes of the frames, and a size is
        // not read from them: the bytes of the block here would give a size that is not zero and is not the size of the picture.
        byte[] block = [0xFF, (byte)code, 0x00, 0x0A, 0x00, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00, 0x04];

        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, .. block, .. Frame()]));
    }

    [Theory]
    [InlineData(0xC1)]
    [InlineData(0xC2)]
    [InlineData(0xCF)]
    public void The_frames_of_the_other_kinds_of_coding_give_the_size_too(int code)
    {
        var frame = Frame();
        frame[1] = (byte)code;

        Assert.Equal(new ImageHeader(ImageFormat.Jpeg, 40, 30), ImageHeader.Read([.. Soi, .. frame]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(14)]
    [InlineData(25)]
    public void A_PNG_whose_header_block_is_not_13_bytes_long_is_damaged(int length)
    {
        var file = Flat(7, 3);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(8), length);

        var header = Assert.Throws<HattatImageException>(() => ImageHeader.Read(file));
        var load = Assert.Throws<HattatImageException>(() => TestImages.Load(file));

        Assert.Contains("damaged", header.Message, StringComparison.Ordinal);
        Assert.Contains("damaged", load.Message, StringComparison.Ordinal);
    }

    // ---- what is refused by its name -----------------------------------------------------------------------------------------

    public static TheoryData<string, string> OtherFormats => new()
    {
        { "GIF", "GIF" },
        { "SVG", "SVG" },
        { "BMP", "BMP" },
        { "TIFF", "TIFF" },
        { "text", "unknown" },
    };

    private static byte[] OtherFile(string name) => name switch
    {
        "GIF" => TestImages.Gif(),
        "SVG" => TestImages.Svg(),
        "BMP" => TestImages.Bmp(),
        "TIFF" => TestImages.Tiff(),
        _ => TestImages.Text(),
    };

    [Theory]
    [MemberData(nameof(OtherFormats))]
    public void Other_formats_are_refused_by_name(string file, string named)
    {
        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(OtherFile(file)));

        Assert.Contains(named, failure.Message, StringComparison.Ordinal);
        Assert.Contains("PNG, JPEG and WebP", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_SVG_is_known_by_its_tag_after_a_byte_order_mark_and_a_white_space_and_a_text_is_not_one_for_having_the_word()
    {
        byte[] bom = [0xEF, 0xBB, 0xBF];
        var withMark = new[] { bom, Encoding.UTF8.GetBytes("\r\n  <svg width=\"1\" height=\"1\"/>") }.SelectMany(part => part).ToArray();
        var prose = Encoding.UTF8.GetBytes("A <svg> tag is what an SVG file has, but this is a sentence.");

        Assert.Equal(ImageFormat.Svg, ImageHeaderFormat(withMark));
        Assert.Equal(ImageFormat.Unknown, ImageHeaderFormat(prose));
    }

    // The format of bytes that are refused: what the message says is what the header knows them as.
    private static ImageFormat ImageHeaderFormat(byte[] bytes)
    {
        var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(bytes));
        return failure.Message.Contains("SVG", StringComparison.Ordinal) ? ImageFormat.Svg : ImageFormat.Unknown;
    }

    [Fact]
    public void A_stream_with_no_bytes_is_refused()
    {
        using var empty = new MemoryStream();

        var failure = Assert.Throws<HattatImageException>(() => DocumentImage.Load(empty));

        Assert.Contains("no bytes", failure.Message, StringComparison.Ordinal);
    }

    // ---- Load ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_PNG_and_a_JPEG_are_loaded_with_the_size_they_have()
    {
        var png = TestImages.Load(Flat(7, 3));
        var jpeg = TestImages.Load(TestImages.Jpeg(9, 5, (x, y) => new SkiaSharp.SKColor((byte)(x * 20), (byte)(y * 40), 90)));

        Assert.Equal((7, 3), (png.PixelWidth, png.PixelHeight));
        Assert.Equal((9, 5), (jpeg.PixelWidth, jpeg.PixelHeight));
        Assert.Equal(ImageFormat.Png, png.Format);
        Assert.Equal(ImageFormat.Jpeg, jpeg.Format);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void Every_kind_of_PNG_that_the_tests_write_is_loaded(int colourType)
    {
        var kind = (TestImages.PngKind)colourType;
        var channels = kind switch
        {
            TestImages.PngKind.Gray => 1,
            TestImages.PngKind.Rgb => 3,
            TestImages.PngKind.GrayAlpha => 2,
            _ => 4,
        };
        var file = TestImages.Png(5, 4, kind, (x, y) => Enumerable.Repeat((byte)((x * 40) + y), channels).ToArray());

        var image = TestImages.Load(file);

        Assert.Equal((5, 4), (image.PixelWidth, image.PixelHeight));
    }

    [Fact]
    public void A_file_is_read_from_where_the_stream_is_to_its_end_and_the_stream_is_left_open()
    {
        var file = Flat(6, 2);
        using var stream = new MemoryStream();
        stream.Write("not part of the picture"u8);
        stream.Write(file);
        stream.Position = "not part of the picture"u8.Length;

        var image = DocumentImage.Load(stream);

        Assert.Equal((6, 2), (image.PixelWidth, image.PixelHeight));
        Assert.Equal(stream.Length, stream.Position);
        Assert.True(stream.CanRead);
        Assert.True(image.Bytes.Span.SequenceEqual(file));
    }

    [Fact]
    public void A_stream_that_cannot_seek_and_gives_a_few_bytes_at_a_time_is_read_to_its_end()
    {
        var file = TestImages.Jpeg(12, 9, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 40));
        var stream = new ReadOnlyStream(file);

        var image = DocumentImage.Load(stream);

        Assert.Equal((12, 9), (image.PixelWidth, image.PixelHeight));
        Assert.False(stream.Closed);
        Assert.True(image.Bytes.Span.SequenceEqual(file));
    }

    [Fact]
    public void An_exception_of_the_stream_comes_out_as_it_is()
    {
        var failure = new IOException("The connection was closed.");

        var thrown = Assert.Throws<IOException>(() => DocumentImage.Load(new BrokenStream(Flat(20, 20), failure)));

        Assert.Same(failure, thrown);
    }

    [Fact]
    public void A_stream_that_is_null_is_refused()
    {
        Assert.Equal("stream", Assert.Throws<ArgumentNullException>(() => DocumentImage.Load(null!)).ParamName);
    }

    [Fact]
    public void The_bytes_of_the_image_are_a_copy_and_a_change_of_the_stream_buffer_does_not_reach_them()
    {
        var file = Flat(3, 3);
        var buffer = (byte[])file.Clone();
        var image = DocumentImage.Load(new MemoryStream(buffer));
        Array.Clear(buffer);

        Assert.True(image.Bytes.Span.SequenceEqual(file));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(file)), Convert.ToHexString(image.Sha256));
    }

    [Fact]
    public void An_image_keeps_the_bytes_of_the_file_its_size_its_format_and_a_hash_and_is_not_disposable()
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var fields = typeof(DocumentImage).GetFields(Fields);

        Assert.All(fields, field => Assert.True(
            field.FieldType == typeof(byte[]) || field.FieldType == typeof(int) || field.FieldType == typeof(ImageFormat)
            || field.FieldType == typeof(SvgDrawing),
            $"{field.Name} holds a {field.FieldType.Name}"));
        Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(DocumentImage)));

        // The drawing of an SVG is shapes and numbers: nothing in it is native or has to be disposed.
        var drawing = typeof(SvgDrawing).Assembly.GetTypes()
            .Where(type => type == typeof(SvgDrawing) || type == typeof(SvgStroke) || type.IsAssignableTo(typeof(SvgNode)));
        Assert.All(drawing.SelectMany(type => type.GetFields(Fields)), field => Assert.False(
            field.FieldType.IsAssignableTo(typeof(IDisposable)) || field.FieldType.Assembly == typeof(SkiaSharp.SKPaint).Assembly,
            $"{field.DeclaringType!.Name}.{field.Name} holds a {field.FieldType.Name}"));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    public void Half_a_file_is_refused(string kind)
    {
        var file = kind == "png"
            ? TestImages.Png(40, 40, (x, y) => ((byte)(x * 6), (byte)(y * 6), (byte)(x + y), 255))
            : TestImages.Jpeg(40, 40, (x, y) => new SkiaSharp.SKColor((byte)(x * 6), (byte)(y * 6), (byte)(x + y)));

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file[..(file.Length / 2)]));

        Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
    }

    // The files of a JPEG that is made in many scans (progressive): the decoder of Skia takes a file that is cut after the first scan as one that is
    // whole, so the library finds the end of the file itself.
    public static TheoryData<string> ProgressiveFiles => new() { "colour", "grey" };

    private static byte[] ProgressiveFile(string kind) => kind == "colour" ? TestImages.ProgressiveJpeg() : TestImages.ProgressiveGrayJpeg();

    [Theory]
    [MemberData(nameof(ProgressiveFiles))]
    public void A_progressive_JPEG_is_loaded_when_it_is_whole(string kind)
    {
        var image = TestImages.Load(ProgressiveFile(kind));

        Assert.Equal((40, 32), (image.PixelWidth, image.PixelHeight));
    }

    [Theory]
    [MemberData(nameof(ProgressiveFiles))]
    public void A_progressive_JPEG_that_is_cut_at_any_place_is_refused_as_not_complete(string kind)
    {
        var file = ProgressiveFile(kind);

        // Every cut from the start of the file (past its first two bytes, which have no size to read yet) to the last byte before its end.
        for (var length = 3; length < file.Length; length++)
        {
            var cut = file[..length];
            var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
            Assert.True(failure.Message.Contains("not complete", StringComparison.Ordinal), $"{kind} cut at {length}: {failure.Message}");
        }
    }

    [Theory]
    [MemberData(nameof(ProgressiveFiles))]
    public void A_JPEG_that_has_bytes_after_its_end_is_loaded_with_them_and_the_end_is_the_first_one(string kind)
    {
        var file = ProgressiveFile(kind);
        var plain = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));

        Assert.Equal(40, TestImages.Load([.. file, 0x00]).PixelWidth);
        Assert.Equal(40, TestImages.Load([.. file, .. plain]).PixelWidth);
        Assert.Equal(40, TestImages.Load([.. file, 0xFF, 0xD9]).PixelWidth);
        Assert.Equal(24, TestImages.Load([.. plain, .. file]).PixelWidth);
    }

    [Fact]
    public void A_JPEG_that_has_restart_markers_in_its_data_is_read_to_its_end()
    {
        var file = TestImages.RestartJpeg();
        Assert.True(file.AsSpan().IndexOf((byte[])[0xFF, 0xD0]) >= 0, "the file has a restart marker");

        Assert.Equal(40, TestImages.Load(file).PixelWidth);
        for (var length = 3; length < file.Length; length++)
        {
            var cut = file[..length];
            Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
        }
    }

    [Fact]
    public void A_JPEG_may_have_fill_bytes_before_its_end_marker_and_before_the_marker_that_follows_its_data()
    {
        var file = TestImages.ProgressiveJpeg();

        Assert.Equal(40, TestImages.Load([.. file[..^2], 0xFF, 0xFF, 0xFF, 0xD9]).PixelWidth);
        Assert.Equal(40, TestImages.Load([.. file[..^2], 0xFF, 0xFF, 0xD9, 0xFF, 0xFF]).PixelWidth);
    }

    // Where a marker is in a JPEG, found by passing the blocks of the file by their lengths from its start (the bytes of a block, which may hold any
    // value, are not searched). The first block of that code, or the first scan for 0xDA.
    private static int IndexOfBlock(byte[] file, byte code)
    {
        var at = 2;
        while (file[at + 1] != code)
        {
            at += 2 + ((file[at + 2] << 8) | file[at + 3]);
        }

        return at;
    }

    // The file with 0xFF put once more before each 0xFF that is followed by a code that the test asks for, in the data of its scans (not in its
    // blocks).
    private static byte[] WithFillBefore(byte[] file, Func<byte, bool> code)
    {
        var sos = IndexOfBlock(file, 0xDA);
        var start = sos + 2 + ((file[sos + 2] << 8) | file[sos + 3]);
        var result = new List<byte>(file[..start]);
        for (var at = start; at < file.Length; at++)
        {
            if (file[at] == 0xFF && at + 1 < file.Length && code(file[at + 1]))
            {
                result.Add(0xFF);
            }

            result.Add(file[at]);
        }

        return [.. result];
    }

    [Fact]
    public void A_JPEG_may_have_fill_bytes_before_each_restart_marker_in_its_data()
    {
        // The format allows any number of 0xFF before any marker (ITU T.81 B.1.1.2), also before a restart marker, and the decoder reads the file
        // as it was without them.
        var file = TestImages.RestartJpeg();
        var one = WithFillBefore(file, code => code is >= 0xD0 and <= 0xD7);
        var many = WithFillBefore(WithFillBefore(WithFillBefore(file, code => code is >= 0xD0 and <= 0xD7), code => code is >= 0xD0 and <= 0xD7),
            code => code is >= 0xD0 and <= 0xD7);
        Assert.True(one.Length > file.Length, "the file has restart markers, and fill was put before them");
        Assert.True(many.Length > one.Length);

        Assert.Equal(40, TestImages.Load(one).PixelWidth);
        Assert.Equal(40, TestImages.Load(many).PixelWidth);
        for (var length = 3; length < one.Length; length++)
        {
            var cut = one[..length];
            Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
        }
    }

    [Fact]
    public void A_JPEG_may_have_fill_bytes_before_a_stuffed_zero_in_its_data()
    {
        // 0xFF 0xFF 0x00 is a byte of 0xFF in the data, as 0xFF 0x00 is, because the fill comes before the code.
        var noise = new Random(7);
        var file = TestImages.Jpeg(
            48, 48, (_, _) => new SkiaSharp.SKColor((byte)noise.Next(256), (byte)noise.Next(256), (byte)noise.Next(256)), quality: 100);
        var filled = WithFillBefore(file, code => code == 0x00);
        Assert.True(filled.Length > file.Length, "the file has stuffed zeros, and fill was put before them");

        Assert.Equal(48, TestImages.Load(filled).PixelWidth);
        Assert.Throws<HattatImageException>(() => TestImages.Load(filled[..^2]));
    }

    [Fact]
    public void A_progressive_JPEG_may_have_fill_bytes_before_the_codes_in_its_data()
    {
        // The file in colour is the one that has a stuffed zero in its scans; the file in grey has none, so no fill would be put in it.
        var file = TestImages.ProgressiveJpeg();
        var filled = WithFillBefore(file, code => code == 0x00 || code is >= 0xD0 and <= 0xD7);
        Assert.True(filled.Length > file.Length, "the file has a stuffed zero or a restart marker in its data, and fill was put before it");

        Assert.Equal(40, TestImages.Load(filled).PixelWidth);
        for (var length = 3; length < filled.Length; length++)
        {
            var cut = filled[..length];
            Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
        }
    }

    [Theory]
    [InlineData(2, 0x00)]
    [InlineData(1, 0x00)]
    [InlineData(2, 0x41)]
    [InlineData(1, 0x41)]
    [InlineData(3, 0xD0)]
    public void A_JPEG_that_has_bytes_between_its_blocks_after_its_frame_is_loaded_as_the_decoder_reads_it(int count, int value)
    {
        // The decoder looks for the next 0xFF when the bytes after a block are not a marker, so it reads the file; the walk of the library did not
        // pass them over and the file was refused as damaged, which a file that was loaded before the walk is not to be.
        var plain = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));
        var sos = IndexOfBlock(plain, 0xDA);
        var stray = Enumerable.Repeat((byte)value, count).ToArray();

        Assert.Equal(24, TestImages.Load([.. plain.AsSpan(0, sos), .. stray, .. plain.AsSpan(sos)]).PixelWidth);

        var progressive = TestImages.ProgressiveJpeg();
        var second = SecondScan(progressive);
        Assert.Equal(40, TestImages.Load([.. progressive.AsSpan(0, second), .. stray, .. progressive.AsSpan(second)]).PixelWidth);
    }

    // Where the second scan of a file starts: the first marker after the data of the first one that is not a part of it.
    private static int SecondScan(byte[] file)
    {
        var sos = IndexOfBlock(file, 0xDA);
        var at = sos + 2 + ((file[sos + 2] << 8) | file[sos + 3]);
        while (!(file[at] == 0xFF && file[at + 1] is not (0x00 or (>= 0xD0 and <= 0xD7))))
        {
            at++;
        }

        return at;
    }

    [Fact]
    public void A_JPEG_that_has_a_stuffed_zero_between_its_blocks_is_loaded_as_the_decoder_reads_it()
    {
        var plain = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));
        var sos = IndexOfBlock(plain, 0xDA);

        Assert.Equal(24, TestImages.Load([.. plain.AsSpan(0, sos), 0xFF, 0x00, .. plain.AsSpan(sos)]).PixelWidth);
        Assert.Equal(24, TestImages.Load([.. plain.AsSpan(0, sos), 0xFF, 0xFF, 0x00, .. plain.AsSpan(sos)]).PixelWidth);

        var progressive = TestImages.ProgressiveJpeg();
        var second = SecondScan(progressive);
        Assert.Equal(40, TestImages.Load([.. progressive.AsSpan(0, second), 0xFF, 0x00, .. progressive.AsSpan(second)]).PixelWidth);
    }

    [Fact]
    public void A_JPEG_that_ends_in_stray_bytes_with_no_end_marker_is_not_complete()
    {
        // The bytes that are passed over are not a way to an end: the file has to have its end marker.
        var progressive = TestImages.ProgressiveJpeg();

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load([.. progressive[..^2], 0x00, 0x00, 0xFF, 0x00]));

        Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_block_of_a_JPEG_after_its_frame_that_has_a_length_below_two_is_refused_as_damaged(int length)
    {
        // The length counts its own two bytes, so a block cannot have less than 2. A comment block is put right before the data of the scan.
        var plain = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));
        var sos = IndexOfBlock(plain, 0xDA);
        byte[] block = [0xFF, 0xFE, 0x00, (byte)length, 0x41, 0x41, 0x41, 0x41];

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load([.. plain.AsSpan(0, sos), .. block, .. plain.AsSpan(sos)]));

        Assert.Contains("damaged", failure.Message, StringComparison.Ordinal);
        Assert.Contains("length", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0xD0)]
    [InlineData(0xD7)]
    public void A_JPEG_that_has_a_marker_with_no_length_between_its_blocks_is_loaded_and_is_not_whole_when_cut(int code)
    {
        // The temporary marker and the restart markers have no length and no data, and the decoder passes them over; the walk to the end of the file
        // does as well, and does not read the two bytes that come after one as its length.
        var plain = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));
        byte[] file = [.. plain.AsSpan(0, 2), 0xFF, (byte)code, .. plain.AsSpan(2)];

        Assert.Equal(24, TestImages.Load(file).PixelWidth);
        Assert.Throws<HattatImageException>(() => TestImages.Load(file[..^2]));
    }

    [Fact]
    public void A_JPEG_of_one_scan_that_is_cut_at_any_place_after_its_start_is_refused_as_not_complete()
    {
        var file = TestImages.Jpeg(24, 16, (x, y) => new SkiaSharp.SKColor((byte)(x * 10), (byte)(y * 10), 80));

        for (var length = 3; length < file.Length; length++)
        {
            var cut = file[..length];
            var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
            Assert.True(failure.Message.Contains("not complete", StringComparison.Ordinal), $"cut at {length}: {failure.Message}");
        }
    }

    [Fact]
    public void A_JPEG_whose_data_has_the_stuffed_zeros_and_the_restarts_is_read_to_its_end()
    {
        // A byte of 0xFF in the data of a scan is written as 0xFF 0x00, and a restart marker (RST) is 0xFF with a code from D0 to D7; neither is the
        // end of the data. A picture of noise has the first all over its data. Cut before its end it is not whole, whole it is.
        var noise = new Random(7);
        var file = TestImages.Jpeg(
            48, 48, (_, _) => new SkiaSharp.SKColor((byte)noise.Next(256), (byte)noise.Next(256), (byte)noise.Next(256)), quality: 100);
        Assert.True(file.AsSpan().IndexOf((byte[])[0xFF, 0x00]) >= 0, "the file has a stuffed zero");

        Assert.Equal(48, TestImages.Load(file).PixelWidth);
        Assert.Throws<HattatImageException>(() => TestImages.Load(file[..^2]));
    }

    [Fact]
    public void A_JPEG_that_has_no_end_marker_is_not_complete_even_when_its_data_is_there()
    {
        var file = TestImages.ProgressiveJpeg();
        Assert.Equal([0xFF, 0xD9], file[^2..]);

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file[..^2]));

        Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_JPEG_that_is_damaged_in_its_data_is_loaded_where_the_same_damage_in_a_PNG_is_refused()
    {
        // The limit of the check, which the documents say: a PNG has a check sum for each block, and a JPEG has none, so damage to the data of a
        // JPEG that leaves the file whole and the coding readable is not found (what is drawn is wrong where the damage is). A file that is cut, and
        // a header that is damaged, are found.
        var jpeg = TestImages.Jpeg(64, 64, (x, y) => new SkiaSharp.SKColor((byte)(x * 4), (byte)(y * 4), (byte)(x + y)));
        var png = TestImages.Png(64, 64, (x, y) => ((byte)(x * 4), (byte)(y * 4), (byte)(x + y), 255));
        Array.Fill(jpeg, (byte)0x11, jpeg.Length / 2, 40);
        Array.Fill(png, (byte)0x11, png.Length / 2, 40);

        Assert.Equal(64, TestImages.Load(jpeg).PixelWidth);
        Assert.Throws<HattatImageException>(() => TestImages.Load(png));
    }

    [Fact]
    public void A_JPEG_whose_header_gives_a_larger_height_than_its_data_has_is_loaded_with_the_height_that_it_gives()
    {
        // The height in the frame of a JPEG is ten times what the data holds: the decoder fills the rest, and says nothing. The size that is kept
        // is the one that the header gives, and the picture is the data with grey below it. This is the other half of the limit that the documents
        // say.
        var jpeg = TestImages.Jpeg(32, 64, (x, y) => new SkiaSharp.SKColor((byte)(x * 8), (byte)(y * 4), 60));
        var frame = jpeg.AsSpan().IndexOf((byte[])[0xFF, 0xC0]);
        Assert.True(frame >= 0, "a frame of the baseline kind");
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(frame + 5), 640);

        var image = TestImages.Load(jpeg);

        Assert.Equal((32, 640), (image.PixelWidth, image.PixelHeight));
    }

    [Theory]
    [InlineData("png", 10)]
    [InlineData("png", 30)]
    [InlineData("jpeg", 5)]
    [InlineData("jpeg", 40)]
    public void A_file_that_ends_in_its_header_is_refused_as_not_complete(string kind, int length)
    {
        var file = kind == "png" ? Flat(40, 40) : TestImages.Jpeg(40, 40, (x, y) => new SkiaSharp.SKColor((byte)x, (byte)y, 9));

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file[..length]));

        Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_PNG_with_a_damaged_block_is_refused()
    {
        var file = Flat(30, 30);
        file[file.Length / 2] ^= 0xFF; // in the pixels, where the check sum of the block no longer fits

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file));

        Assert.True(
            failure.Message.Contains("damaged", StringComparison.Ordinal) || failure.Message.Contains("not complete", StringComparison.Ordinal),
            failure.Message);
    }

    [Theory]
    [InlineData(25, 5)] // the colour type of the header: 5 is not one
    [InlineData(24, 7)] // the bit depth: 7 is not one
    [InlineData(32, 0xFF)] // the check sum of the header block
    public void A_PNG_whose_header_is_damaged_but_whole_is_not_said_to_end_too_soon(int at, int value)
    {
        // The file is all there: what is wrong is in its header, so the message says that it is damaged as well as not complete, as the decoder
        // does not tell the two apart when it cannot open the file.
        var file = Flat(30, 30);
        file[at] = (byte)value;

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file));

        Assert.Contains("damaged or not complete", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    public void A_picture_that_is_too_large_is_refused_from_its_header(string kind)
    {
        // There is no data after the header, so a refusal for the size, which says so, comes before any decoding (decoding would say that the file is
        // not complete).
        var header = kind == "png" ? TestImages.PngHeaderOnly(20_000, 20_000) : TestImages.JpegHeaderOnly(20_000, 20_000);

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(header));

        Assert.Contains("100 million", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not complete", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_messages_of_the_refusals_say_nothing_of_the_pixels()
    {
        var failures = new List<string>
        {
            Assert.Throws<HattatImageException>(() => TestImages.Load([])).Message,
            Assert.Throws<HattatImageException>(() => TestImages.Load(TestImages.Gif())).Message,
            Assert.Throws<HattatImageException>(() => TestImages.Load(TestImages.Text())).Message,
            Assert.Throws<HattatImageException>(() => TestImages.Load(Flat(30, 30)[..40])).Message,
        };

        Assert.All(failures, message => Assert.DoesNotContain("This is a list", message, StringComparison.Ordinal));
        Assert.All(failures, message => Assert.True(message.Length < 200, message));
    }

    // ---- the turn that a JPEG asks for ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    public void The_size_of_an_image_is_that_of_the_turn_the_file_asks_for_applied(int orientation, bool turns)
    {
        var jpeg = TestImages.Jpeg(8, 4, (x, _) => x < 4 ? SkiaSharp.SKColors.Red : SkiaSharp.SKColors.Blue);
        var file = TestImages.WithExifOrientation(jpeg, orientation);

        var image = TestImages.Load(file);

        Assert.Equal(turns ? (4, 8) : (8, 4), (image.PixelWidth, image.PixelHeight));
    }

    // ---- WebP ------------------------------------------------------------------------------------------------------------------

    private static SkiaSharp.SKColor Halves(int x, int width) => x < width / 2 ? SkiaSharp.SKColors.Red : SkiaSharp.SKColors.Blue;

    // The three kinds of file, and the name of the first block of each.
    private static byte[] WebPOfKind(string kind, int width = 16, int height = 8) => kind switch
    {
        "VP8 " => TestImages.WebP(width, height, (x, _) => Halves(x, width)),
        "VP8L" => TestImages.WebP(width, height, (x, _) => Halves(x, width), lossless: true),
        _ => TestImages.WebP(width, height, (x, _) => Halves(x, width).WithAlpha((byte)(x < width / 2 ? 128 : 255))),
    };

    [Theory]
    [InlineData("VP8 ")]
    [InlineData("VP8L")]
    [InlineData("VP8X")]
    public void The_size_of_a_WebP_is_read_from_its_first_block_and_the_file_is_loaded(string kind)
    {
        var file = WebPOfKind(kind, 301, 17);
        Assert.Equal(kind, Encoding.ASCII.GetString(file, 12, 4));

        var header = ImageHeader.Read(file);
        var image = TestImages.Load(file);

        Assert.Equal(new ImageHeader(ImageFormat.WebP, 301, 17), header);
        Assert.Equal((301, 17), (image.PixelWidth, image.PixelHeight));
        Assert.Equal(ImageFormat.WebP, image.Format);
    }

    [Theory]
    [InlineData("VP8 ")]
    [InlineData("VP8L")]
    [InlineData("VP8X")]
    public void The_size_of_a_WebP_is_read_from_the_header_alone_when_the_rest_of_the_file_is_not_there(string kind)
    {
        var header = kind switch
        {
            "VP8 " => TestImages.WebPLossyHeaderOnly(640, 480),
            "VP8L" => TestImages.WebPLosslessHeaderOnly(640, 480),
            _ => TestImages.WebPExtendedHeaderOnly(640, 480),
        };

        Assert.Equal(new ImageHeader(ImageFormat.WebP, 640, 480), ImageHeader.Read(header));
    }

    [Theory]
    [InlineData("VP8X", 10_000, 10_000, true)]
    [InlineData("VP8X", 10_001, 10_000, false)]
    [InlineData("VP8X", 16_777_216, 16_777_216, false)]
    [InlineData("VP8L", 16_384, 16_384, false)]
    [InlineData("VP8L", 16_384, 6_103, true)]
    [InlineData("VP8 ", 16_383, 16_383, false)]
    public void A_WebP_of_more_than_a_hundred_million_pixels_is_refused_from_its_header(string kind, int width, int height, bool accepted)
    {
        var header = kind switch
        {
            "VP8 " => TestImages.WebPLossyHeaderOnly(width, height),
            "VP8L" => TestImages.WebPLosslessHeaderOnly(width, height),
            _ => TestImages.WebPExtendedHeaderOnly(width, height),
        };

        if (accepted)
        {
            Assert.Equal(new ImageHeader(ImageFormat.WebP, width, height), ImageHeader.Read(header));
            return;
        }

        var read = Assert.Throws<HattatImageException>(() => ImageHeader.Read(header));
        var load = Assert.Throws<HattatImageException>(() => TestImages.Load(header));
        Assert.Contains("100 million", read.Message, StringComparison.Ordinal);
        Assert.Contains("100 million", load.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("VP8 ")]
    [InlineData("VP8L")]
    [InlineData("VP8X")]
    public void Half_a_WebP_and_a_WebP_that_is_one_byte_short_are_refused_as_not_complete(string kind)
    {
        // The decoder takes a file that is one byte short as whole; the size that the start of the file gives is what says it is not.
        var file = WebPOfKind(kind);

        foreach (var length in new[] { file.Length / 2, file.Length - 1, 31 })
        {
            var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file[..length]));
            Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("VP8 ")]
    [InlineData("VP8L")]
    [InlineData("VP8X")]
    public void A_WebP_that_is_cut_and_says_the_shorter_size_is_refused(string kind)
    {
        var file = TestImages.WebP(
            64,
            64,
            (x, y) => new SkiaSharp.SKColor((byte)(x * 37), (byte)(y * 91), (byte)(x * y), (byte)(kind == "VP8X" ? 200 : 255)),
            lossless: kind == "VP8L");
        var cut = file[..(file.Length * 3 / 4 / 2 * 2)];
        BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(4), cut.Length - 8);

        Assert.Throws<HattatImageException>(() => TestImages.Load(cut));
    }

    [Theory]
    [InlineData("VP8 ")]
    [InlineData("VP8L")]
    public void A_WebP_whose_data_is_damaged_is_refused_as_damaged(string kind)
    {
        var file = WebPOfKind(kind);
        file.AsSpan(file.Length / 2).Fill(0x55);

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file));

        Assert.Contains("WebP image is damaged", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_WebP_whose_start_is_not_that_of_a_picture_is_damaged_or_not_complete()
    {
        var noKeyFrame = TestImages.WebPLossyHeaderOnly(4, 4);
        noKeyFrame[20] |= 1;
        var noStartCode = TestImages.WebPLossyHeaderOnly(4, 4);
        noStartCode[23] = 0;
        var noSignature = TestImages.WebPLosslessHeaderOnly(4, 4);
        noSignature[20] = 0;
        var otherBlock = TestImages.Riff(TestImages.Block("JUNK", new byte[16]));
        var noSize = TestImages.Riff(TestImages.Block("VP8 ", [0x10, 0, 0, 0x9D, 0x01, 0x2A, 0, 0, 4, 0]));

        foreach (var file in new[] { noKeyFrame, noStartCode, noSignature, otherBlock, noSize })
        {
            var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(file));
            Assert.Contains("WebP image is damaged", failure.Message, StringComparison.Ordinal);
        }

        foreach (var length in new[] { 12, 19, 24 })
        {
            var failure = Assert.Throws<HattatImageException>(() => ImageHeader.Read(TestImages.WebPExtendedHeaderOnly(4, 4).AsSpan(0, length)));
            Assert.Contains("WebP image is not complete", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_WebP_whose_canvas_is_not_the_size_of_its_data_is_refused()
    {
        var file = TestImages.WebPWithExifOrientation(WebPOfKind("VP8L"), 32, 8, 1);

        Assert.Throws<HattatImageException>(() => TestImages.Load(file));
    }

    [Fact]
    public void A_WebP_that_has_bytes_after_its_end_is_loaded()
    {
        byte[] file = [.. WebPOfKind("VP8L"), 1, 2, 3, 4];

        Assert.Equal((16, 8), (TestImages.Load(file).PixelWidth, TestImages.Load(file).PixelHeight));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    public void The_size_of_a_WebP_is_that_of_the_turn_the_file_asks_for_applied(int orientation, bool turns)
    {
        var file = TestImages.WebPWithExifOrientation(WebPOfKind("VP8L"), 16, 8, orientation);

        var image = TestImages.Load(file);

        Assert.Equal(turns ? (8, 16) : (16, 8), (image.PixelWidth, image.PixelHeight));
    }

    // The decoder reads an EXIF block of a WebP from its TIFF header: a block that starts as that of a JPEG does is not read, which is documented.
    [Fact]
    public void An_EXIF_block_of_a_WebP_that_starts_as_that_of_a_JPEG_asks_for_no_turn()
    {
        var file = TestImages.WebPWithExifOrientation(WebPOfKind("VP8L"), 16, 8, 6, jpegPrefix: true);

        var image = TestImages.Load(file);

        Assert.Equal((16, 8), (image.PixelWidth, image.PixelHeight));
    }

    [Fact]
    public void The_size_of_an_animated_WebP_is_that_of_its_canvas()
    {
        var frame = WebPOfKind("VP8L");

        var image = TestImages.Load(TestImages.AnimatedWebP(32, 20, 16, 8, frame, frame));

        Assert.Equal((32, 20), (image.PixelWidth, image.PixelHeight));
    }

    [Fact]
    public void An_animated_WebP_that_is_cut_is_refused()
    {
        var frame = WebPOfKind("VP8L");
        var file = TestImages.AnimatedWebP(16, 8, 16, 8, frame, frame);

        var failure = Assert.Throws<HattatImageException>(() => TestImages.Load(file[..^20]));

        Assert.Contains("not complete", failure.Message, StringComparison.Ordinal);
    }

    // ---- fit and opacity -------------------------------------------------------------------------------------------------------

    private static void Put(Document document, ImageBox box) => document.AddPage(PageSize.A4, Length.Zero).AddImage(box);

    private static ImageBox Box(DocumentImage image, double width, double height, ImageFit fit, ImageAlign align = ImageAlign.Center) => new()
    {
        X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(width), Height = Length.Pt(height), Image = image, Fit = fit, Align = align,
    };

    private static IReadOnlyList<DisplayItem> ItemsOf(ImageBox box)
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        Put(document, box);
        return document.BuildDisplayLists()[0].Items;
    }

    [Fact]
    public void The_fit_is_contain_and_the_opacity_is_one_unless_they_are_given()
    {
        var image = TestImages.Load(Flat(4, 2));
        var box = new ImageBox { Width = Length.Pt(10), Height = Length.Pt(10), Image = image };

        Assert.Equal(ImageFit.Contain, box.Fit);
        Assert.Equal(1.0, box.Opacity);
        Assert.Equal(new ImageItem(image, 0, 160, 640, 320, Grayscale: false), Assert.Single(ItemsOf(box)));
    }

    [Theory]
    [InlineData(ImageAlign.TopLeft)]
    [InlineData(ImageAlign.Top)]
    [InlineData(ImageAlign.TopRight)]
    [InlineData(ImageAlign.Left)]
    [InlineData(ImageAlign.Center)]
    [InlineData(ImageAlign.Right)]
    [InlineData(ImageAlign.BottomLeft)]
    [InlineData(ImageAlign.Bottom)]
    [InlineData(ImageAlign.BottomRight)]
    public void A_picture_that_covers_its_box_keeps_the_part_that_the_alignment_names_and_is_clipped_to_the_box(ImageAlign align)
    {
        // A picture of 4 x 2 in a box of 50 x 100 pt is 200 x 100 pt, with 150 pt over across; in a box of 100 x 20 pt it is 100 x 50 pt, with
        // 30 pt over down. The alignment says which part stays: the share of what is over that is left out before the box is 0, half or all of it.
        var image = TestImages.Load(Flat(4, 2));
        var (horizontal, vertical) = Share(align);

        var tall = Assert.IsType<GroupItem>(Assert.Single(ItemsOf(Box(image, 50, 100, ImageFit.Cover, align))));
        var wide = Assert.IsType<GroupItem>(Assert.Single(ItemsOf(Box(image, 100, 20, ImageFit.Cover, align))));

        Assert.Equal(
            (640, 1280, 3200, 6400, (byte)255), (tall.ClipXFixed!.Value, tall.ClipYFixed, tall.ClipWidthFixed, tall.ClipHeightFixed, tall.Alpha));
        Assert.Equal(new ImageItem(image, 640 - (int)Before(9600, horizontal), 1280, 12800, 6400, Grayscale: false), Assert.Single(tall.Items));
        Assert.Equal((640, 1280, 6400, 1280), (wide.ClipXFixed!.Value, wide.ClipYFixed, wide.ClipWidthFixed, wide.ClipHeightFixed));
        Assert.Equal(new ImageItem(image, 640, 1280 - (int)Before(1920, vertical), 6400, 3200, Grayscale: false), Assert.Single(wide.Items));
    }

    [Theory]
    [InlineData(3, 7, 10, 24, 0, -7)]
    [InlineData(7, 3, 24, 10, -7, 0)]
    [InlineData(23, 10, 23, 10, -6, 0)]
    public void The_side_that_does_not_fit_exactly_is_taken_up_and_half_of_what_is_over_is_taken_down(
        int pixelWidth, int pixelHeight, int width, int height, int x, int y)
    {
        // A box of 10 x 10 units (1/64 pt).
        var box = new ImageBox
        {
            Width = Length.Pt(10.0 / 64), Height = Length.Pt(10.0 / 64), Image = TestImages.Load(Flat(pixelWidth, pixelHeight)), Fit = ImageFit.Cover,
        };

        var item = Assert.IsType<ImageItem>(Assert.Single(Assert.IsType<GroupItem>(Assert.Single(ItemsOf(box))).Items));

        Assert.Equal((x, y, width, height), (item.XFixed, item.YFixed, item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void A_picture_that_covers_a_box_of_its_own_proportions_has_no_group()
    {
        var image = TestImages.Load(Flat(4, 2));

        var covered = Assert.Single(ItemsOf(Box(image, 40, 20, ImageFit.Cover)));

        Assert.Equal(new ImageItem(image, 640, 1280, 2560, 1280, Grayscale: false), covered);
    }

    [Fact]
    public void The_margin_is_added_to_the_clip_of_a_picture_that_covers_its_box()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Pt(5)).AddImage(Box(TestImages.Load(Flat(4, 2)), 50, 100, ImageFit.Cover, ImageAlign.TopLeft));

        var group = Assert.IsType<GroupItem>(Assert.Single(document.BuildDisplayLists()[0].Items));

        Assert.Equal((960, 1600), (group.ClipXFixed!.Value, group.ClipYFixed));
        Assert.Equal((960, 1600), (((ImageItem)group.Items[0]).XFixed, ((ImageItem)group.Items[0]).YFixed));
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(100, 1)]
    public void A_side_that_covers_more_than_a_number_of_32_bits_stops_at_the_largest_number(int pixelWidth, int pixelHeight)
    {
        var image = TestImages.Load(Flat(pixelWidth, pixelHeight));
        var (width, height) = pixelWidth < pixelHeight ? (1e300, 1.0) : (1.0, 1e300);

        foreach (var align in Enum.GetValues<ImageAlign>())
        {
            var box = new ImageBox { Width = Length.Pt(width), Height = Length.Pt(height), Image = image, Fit = ImageFit.Cover, Align = align };
            var group = Assert.IsType<GroupItem>(Assert.Single(ItemsOf(box)));
            var item = Assert.IsType<ImageItem>(Assert.Single(group.Items));
            Assert.Equal(int.MaxValue, pixelWidth < pixelHeight ? item.HeightFixed : item.WidthFixed);
        }
    }

    [Theory]
    [InlineData(ImageAlign.TopLeft)]
    [InlineData(ImageAlign.Center)]
    [InlineData(ImageAlign.BottomRight)]
    public void A_stretched_picture_is_the_box_whatever_the_alignment(ImageAlign align)
    {
        var image = TestImages.Load(Flat(4, 2));

        var item = Assert.Single(ItemsOf(Box(image, 50, 100, ImageFit.Stretch, align)));

        Assert.Equal(new ImageItem(image, 640, 1280, 3200, 6400, Grayscale: false), item);
    }

    [Theory]
    [InlineData(1.0, 255)]
    [InlineData(0.999, 255)]
    [InlineData(0.5, 128)]
    [InlineData(0.25, 64)]
    [InlineData(0.002, 1)]
    public void The_alpha_of_an_item_is_the_opacity_of_the_box_in_255_parts(double opacity, int alpha)
    {
        var box = Box(TestImages.Load(Flat(4, 2)), 40, 20, ImageFit.Contain) with { Opacity = opacity };

        Assert.Equal(alpha, Assert.IsType<ImageItem>(Assert.Single(ItemsOf(box))).Alpha);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.0019)]
    public void A_picture_that_cannot_be_seen_is_not_put_on_the_page(double opacity)
    {
        foreach (var fit in Enum.GetValues<ImageFit>())
        {
            Assert.Empty(ItemsOf(Box(TestImages.Load(Flat(4, 2)), 50, 100, fit) with { Opacity = opacity }));
        }
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(1.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void An_opacity_that_is_not_from_nothing_to_one_is_refused_and_nothing_is_added(double opacity)
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var box = Box(TestImages.Load(Flat(4, 2)), 40, 20, ImageFit.Contain) with { Opacity = opacity };

        var failure = Assert.Throws<ArgumentOutOfRangeException>(() => page.AddImage(box));

        Assert.Equal("box", failure.ParamName);
        Assert.Equal(0, ItemCount(document));
    }

    [Fact]
    public void A_fit_that_is_not_one_of_the_three_is_refused_even_for_a_picture_that_cannot_be_seen()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var image = TestImages.Load(Flat(4, 2));

        foreach (var fit in new[] { (ImageFit)3, (ImageFit)(-1) })
        {
            var box = Box(image, 40, 20, fit) with { Opacity = 0 };
            Assert.Equal("box", Assert.Throws<ArgumentOutOfRangeException>(() => page.AddImage(box)).ParamName);
        }

        Assert.Equal(0, ItemCount(document));
    }

    [Fact]
    public void A_covered_and_faded_picture_is_a_group_in_the_display_list_and_the_alpha_is_on_its_line()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        Put(document, Box(TestImages.Load(Flat(4, 2)), 50, 100, ImageFit.Cover) with { Opacity = 0.5, Grayscale = true });

        var text = DisplayListWriter.Write(document.BuildDisplayLists());

        Assert.Contains("group clip=640,1280,3200,6400 alpha=255\n", text, StringComparison.Ordinal);
        Assert.Contains("image x=-4160 y=1280 width=12800 height=6400 pixels=4x2 gray=1 sha256=", text, StringComparison.Ordinal);
        Assert.Contains(" alpha=128\n", text, StringComparison.Ordinal);
    }

    // ---- what a page does with a picture -------------------------------------------------------------------------------------

    [Fact]
    public void A_box_that_is_null_or_has_no_image_is_refused_and_nothing_is_added()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        var noBox = Assert.Throws<ArgumentNullException>(() => page.AddImage(null!));
        var noImage = Assert.Throws<ArgumentNullException>(() => page.AddImage(new ImageBox
        {
            Width = Length.Pt(10), Height = Length.Pt(10), Image = null!,
        }));

        Assert.Equal("box", noBox.ParamName);
        Assert.Equal("box", noImage.ParamName);
        Assert.Equal(0, ItemCount(document));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    [InlineData(-1, 10)]
    [InlineData(10, -1)]
    public void A_box_that_has_no_width_or_no_height_is_refused_and_nothing_is_added(double width, double height)
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var image = TestImages.Load(Flat(2, 2));

        var failure = Assert.Throws<ArgumentOutOfRangeException>(() => page.AddImage(new ImageBox
        {
            Width = Length.Pt(width), Height = Length.Pt(height), Image = image,
        }));

        Assert.Equal("box", failure.ParamName);
        Assert.Equal(0, ItemCount(document));
    }

    [Fact]
    public void An_alignment_that_is_not_one_of_the_nine_is_refused_and_nothing_is_added()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var image = TestImages.Load(Flat(2, 2));

        var failure = Assert.Throws<ArgumentOutOfRangeException>(() =>
            page.AddImage(new ImageBox { Width = Length.Pt(10), Height = Length.Pt(10), Image = image, Align = (ImageAlign)9 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            page.AddImage(new ImageBox { Width = Length.Pt(10), Height = Length.Pt(10), Image = image, Align = (ImageAlign)(-1) }));

        Assert.Equal("box", failure.ParamName);
        Assert.Equal(0, ItemCount(document));
    }

    [Fact]
    public void A_picture_is_an_item_of_the_page_in_the_order_in_which_it_was_added()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var image = TestImages.Load(Flat(2, 2));
        page.AddRectangle(new Rectangle { Width = Length.Pt(5), Height = Length.Pt(5), Fill = Color.Black });
        page.AddImage(new ImageBox { Width = Length.Pt(5), Height = Length.Pt(5), Image = image });
        page.AddLine(Length.Zero, Length.Zero, Length.Pt(5), Length.Pt(5), Length.Pt(1), Color.Black);

        var items = document.BuildDisplayLists()[0].Items;

        Assert.Equal([typeof(RectItem), typeof(ImageItem), typeof(LineItem)], items.Select(item => item.GetType()).ToArray());
        Assert.Same(image, ((ImageItem)items[1]).Image);
    }

    [Fact]
    public void The_grey_tone_of_a_box_is_the_grey_tone_of_its_item()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));
        var image = TestImages.Load(Flat(2, 2));
        page.AddImage(new ImageBox { Width = Length.Pt(5), Height = Length.Pt(5), Image = image });
        page.AddImage(new ImageBox { Width = Length.Pt(5), Height = Length.Pt(5), Image = image, Grayscale = true });

        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();

        Assert.Equal([false, true], items.Select(item => item.Grayscale).ToArray());
    }

    // ---- where a picture stands in its box ------------------------------------------------------------------------------------

    // The share of what the box has over that is before the picture, for each place: (horizontal, vertical) as 0, 1 (a half) or 2 (all of it).
    private static (int Horizontal, int Vertical) Share(ImageAlign align) => align switch
    {
        ImageAlign.TopLeft => (0, 0),
        ImageAlign.Top => (1, 0),
        ImageAlign.TopRight => (2, 0),
        ImageAlign.Left => (0, 1),
        ImageAlign.Center => (1, 1),
        ImageAlign.Right => (2, 1),
        ImageAlign.BottomLeft => (0, 2),
        ImageAlign.Bottom => (1, 2),
        _ => (2, 2),
    };

    private static long Before(long over, int share) => share switch
    {
        0 => 0,
        1 => over / 2,
        _ => over,
    };

    public static TheoryData<ImageAlign, string> NinePlacesInTwoBoxes()
    {
        var data = new TheoryData<ImageAlign, string>();
        foreach (var align in Enum.GetValues<ImageAlign>())
        {
            data.Add(align, "wider");
            data.Add(align, "higher");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NinePlacesInTwoBoxes))]
    public void A_picture_keeps_its_proportions_in_its_box(ImageAlign align, string box)
    {
        // A picture of 40 x 20 pixels (2 to 1). In a box 100 pt wide and 20 pt high it is 40 pt wide and 20 pt high (what the box has over is 60 pt
        // along); in a box 100 pt wide and 100 pt high it is 100 pt wide and 50 pt high (50 pt over, down).
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var (boxHeight, width, height) = box == "wider" ? (20.0, 40.0, 20.0) : (100.0, 100.0, 50.0);

        page.AddImage(new ImageBox
        {
            X = Length.Pt(10), Y = Length.Pt(20), Width = Length.Pt(100), Height = Length.Pt(boxHeight),
            Image = TestImages.Load(Flat(40, 20)), Align = align,
        });

        var item = OnlyImage(document);
        var (horizontal, vertical) = Share(align);
        Assert.Equal((Units(width), Units(height)), (item.WidthFixed, item.HeightFixed));
        Assert.Equal(Units(10) + Before(Units(100) - Units(width), horizontal), item.XFixed);
        Assert.Equal(Units(20) + Before(Units(boxHeight) - Units(height), vertical), item.YFixed);
    }

    [Fact]
    public void A_picture_that_fills_its_box_is_the_box()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox
        {
            X = Length.Pt(3), Y = Length.Pt(4), Width = Length.Pt(60), Height = Length.Pt(30),
            Image = TestImages.Load(Flat(6, 3)), Align = ImageAlign.BottomRight,
        });

        var item = OnlyImage(document);
        Assert.Equal((Units(3), Units(4), Units(60), Units(30)), ((long)item.XFixed, item.YFixed, item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void A_small_picture_is_enlarged()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox
        {
            Width = Length.Pt(200), Height = Length.Pt(200), Image = TestImages.Load(Flat(2, 2)), Align = ImageAlign.TopLeft,
        });

        var item = OnlyImage(document);
        Assert.Equal((Units(200), Units(200)), ((long)item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void A_large_picture_is_made_smaller()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox
        {
            Width = Length.Pt(10), Height = Length.Pt(10), Image = TestImages.Load(Flat(300, 150)), Align = ImageAlign.TopLeft,
        });

        var item = OnlyImage(document);
        Assert.Equal((Units(10), Units(5)), ((long)item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void A_picture_is_never_larger_than_the_box_and_the_side_that_does_not_fit_exactly_is_taken_down()
    {
        // 3 x 2 pixels in a box of 10 pt: 640 units wide, and 640 x 2 / 3 = 426.67 high, which is taken down to 426.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var image = TestImages.Load(Flat(3, 2));

        page.AddImage(new ImageBox { Width = Length.Pt(10), Height = Length.Pt(10), Image = image, Align = ImageAlign.TopLeft });
        // And the same picture turned on its side, in a box that is higher than wide: it is 426 units wide and 640 high in a box of 640 x 640 units.
        page.AddImage(new ImageBox
        {
            Width = Length.Pt(10), Height = Length.Pt(10), Image = TestImages.Load(Flat(2, 3)), Align = ImageAlign.TopLeft,
        });

        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();
        Assert.Equal((640, 426), (items[0].WidthFixed, items[0].HeightFixed));
        Assert.Equal((426, 640), (items[1].WidthFixed, items[1].HeightFixed));
    }

    public static TheoryData<ImageAlign, string> NinePlacesInTwoOddBoxes()
    {
        var data = new TheoryData<ImageAlign, string>();
        foreach (var align in Enum.GetValues<ImageAlign>())
        {
            data.Add(align, "across");
            data.Add(align, "down");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NinePlacesInTwoOddBoxes))]
    public void An_odd_unit_that_is_over_is_not_shared_in_the_middle_and_goes_to_the_far_side(ImageAlign align, string side)
    {
        // A square picture in a box of 6401 x 6400 units (or 6400 x 6401): the picture is 6400 x 6400, so one unit is over on one side, and half of
        // that unit is taken down to nothing, which leaves the picture at the near side when it is in the middle.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var odd = Length.Pt(6401.0 / 64);
        var even = Length.Pt(100);

        page.AddImage(new ImageBox
        {
            Width = side == "across" ? odd : even, Height = side == "across" ? even : odd, Image = TestImages.Load(Flat(5, 5)), Align = align,
        });

        var item = OnlyImage(document);
        var (horizontal, vertical) = Share(align);
        Assert.Equal((6400, 6400), (item.WidthFixed, item.HeightFixed));
        Assert.Equal(side == "across" ? Before(1, horizontal) : 0, item.XFixed);
        Assert.Equal(side == "across" ? 0 : Before(1, vertical), item.YFixed);
    }

    [Fact]
    public void A_picture_is_at_least_one_unit_wide_and_high()
    {
        // 4000 x 1 pixels in a box of 1 pt: 64 units wide and 64 x 1 / 4000 = 0.016 units high, which is taken up to one unit.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox
        {
            Width = Length.Pt(1), Height = Length.Pt(1), Image = TestImages.Load(Flat(4000, 1)), Align = ImageAlign.TopLeft,
        });
        page.AddImage(new ImageBox
        {
            Width = Length.Pt(1), Height = Length.Pt(1), Image = TestImages.Load(Flat(1, 4000)), Align = ImageAlign.TopLeft,
        });

        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();
        Assert.Equal((64, 1), (items[0].WidthFixed, items[0].HeightFixed));
        Assert.Equal((1, 64), (items[1].WidthFixed, items[1].HeightFixed));
    }

    [Fact]
    public void A_box_smaller_than_a_unit_is_a_box_of_one_unit()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox { Width = Length.Pt(0.001), Height = Length.Pt(0.001), Image = TestImages.Load(Flat(3, 3)) });

        var item = OnlyImage(document);
        Assert.Equal((1, 1), (item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void The_place_is_worked_out_in_whole_numbers_that_a_box_and_a_picture_of_any_size_do_not_overflow()
    {
        // A picture of 1 x 3,000,000 pixels in a box that is as wide as a box can be (4 x 10^12 units) and 2 x 10^9 units high: the product of the
        // units of the width and the pixels of the height is 1.2 x 10^19, more than the 9.2 x 10^18 that a number of 64 bits holds, and a product
        // that wraps round would take the box for the one that is limited by its width. It is limited by its height: the picture is 2 x 10^9 units
        // high and 2 x 10^9 / 3 x 10^6 = 666 (taken down) wide. The decoder does not take a side of more than a million pixels, so such a picture is
        // made here by what the file is said to hold (the place does not read it).
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var file = Flat(1, 1);
        var tall = new DocumentImage(file, ImageFormat.Png, 1, 3_000_000);
        var wide = new DocumentImage(file, ImageFormat.Png, 3_000_000, 1);
        var veryWide = Length.Pt(4e12 / 64);
        var high = Length.Pt(2e9 / 64);

        page.AddImage(new ImageBox { Width = veryWide, Height = high, Image = tall, Align = ImageAlign.TopLeft });
        page.AddImage(new ImageBox { Width = high, Height = veryWide, Image = wide, Align = ImageAlign.TopLeft });

        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();
        Assert.Equal((666, 2_000_000_000), (items[0].WidthFixed, items[0].HeightFixed));
        Assert.Equal((2_000_000_000, 666), (items[1].WidthFixed, items[1].HeightFixed));
    }

    [Fact]
    public void A_size_that_a_number_of_32_bits_cannot_hold_stops_at_the_largest_number()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);

        page.AddImage(new ImageBox
        {
            Width = Length.Pt(1e11), Height = Length.Pt(1e11), Image = TestImages.Load(Flat(1, 1)), Align = ImageAlign.TopLeft,
        });

        var item = OnlyImage(document);
        Assert.Equal((int.MaxValue, int.MaxValue), (item.WidthFixed, item.HeightFixed));
    }

    [Fact]
    public void A_box_that_is_partly_or_all_outside_the_page_is_kept_as_it_is()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Mm(10));

        page.AddImage(new ImageBox
        {
            X = Length.Pt(-50), Y = Length.Pt(-70), Width = Length.Pt(100), Height = Length.Pt(100),
            Image = TestImages.Load(Flat(2, 2)), Align = ImageAlign.TopLeft,
        });
        page.AddImage(new ImageBox
        {
            X = Length.Pt(1e6), Y = Length.Pt(1e6), Width = Length.Pt(10), Height = Length.Pt(10),
            Image = TestImages.Load(Flat(2, 2)), Align = ImageAlign.TopLeft,
        });

        var margin = Units(Length.Mm(10).Points);
        var items = document.BuildDisplayLists()[0].Items.OfType<ImageItem>().ToList();
        Assert.Equal(
            (margin - Units(50), margin - Units(70), Units(100), Units(100)),
            ((long)items[0].XFixed, items[0].YFixed, items[0].WidthFixed, items[0].HeightFixed));
        Assert.Equal(margin + Units(1e6), items[1].XFixed);
    }

    [Fact]
    public void The_margin_of_the_page_is_added_to_the_place_of_a_picture()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(20), Length.Pt(30), Length.Pt(40), Length.Pt(50));

        page.AddImage(new ImageBox
        {
            X = Length.Pt(5), Y = Length.Pt(6), Width = Length.Pt(10), Height = Length.Pt(10), Image = TestImages.Load(Flat(2, 2)),
        });

        var item = OnlyImage(document);
        Assert.Equal((Units(25), Units(36)), ((long)item.XFixed, item.YFixed));
    }

    [Fact]
    public void A_picture_that_is_put_on_a_page_does_not_change_when_the_box_is_changed_later()
    {
        // The box is a record that the caller may keep and change by `with`: what the page has is what the box said when it was added.
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Zero);
        var box = new ImageBox { Width = Length.Pt(10), Height = Length.Pt(10), Image = TestImages.Load(Flat(2, 2)), Align = ImageAlign.TopLeft };
        page.AddImage(box);
        var before = DisplayListWriter.Write(document.BuildDisplayLists());

        page.AddImage(box with { X = Length.Pt(50), Grayscale = true });

        Assert.StartsWith(before.TrimEnd('\n'), DisplayListWriter.Write(document.BuildDisplayLists()), StringComparison.Ordinal);
    }

    // ---- the display list ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_picture_is_a_line_of_the_display_list_with_its_place_its_size_its_tone_and_the_hash_of_its_file()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        var page = document.AddPage(PageSize.A4, Length.Pt(10));
        var file = Flat(4, 2);
        var image = TestImages.Load(file);
        page.AddImage(new ImageBox
        {
            X = Length.Pt(1), Y = Length.Pt(2), Width = Length.Pt(8), Height = Length.Pt(8), Image = image, Align = ImageAlign.TopLeft,
        });
        page.AddImage(new ImageBox
        {
            X = Length.Pt(1), Y = Length.Pt(20), Width = Length.Pt(8), Height = Length.Pt(8),
            Image = image, Align = ImageAlign.TopLeft, Grayscale = true,
        });

        var lines = DisplayListWriter.Write(document.BuildDisplayLists()).Split('\n');

        var hash = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        OrdinalAssert.Equal(
            [
                "display-list v1",
                $"page 1 width={Units(PageSize.A4.Width.Points)} height={Units(PageSize.A4.Height.Points)}",
                $"image x={Units(11)} y={Units(12)} width={Units(8)} height={Units(4)} pixels=4x2 gray=0 sha256={hash}",
                $"image x={Units(11)} y={Units(30)} width={Units(8)} height={Units(4)} pixels=4x2 gray=1 sha256={hash}",
                string.Empty,
            ],
            lines);
    }

    [Fact]
    public void The_line_of_a_picture_is_the_same_in_every_culture()
    {
        using var fonts = TestFonts.Collection();
        var document = NewDocument(fonts);
        document.AddPage(PageSize.A4, Length.Pt(10)).AddImage(new ImageBox
        {
            Width = Length.Pt(8), Height = Length.Pt(8), Image = TestImages.Load(Flat(4, 2)),
        });
        var expected = DisplayListWriter.Write(document.BuildDisplayLists());
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            foreach (var name in new[] { "tr-TR", "ar-SA", "fa-IR", "de-DE" })
            {
                Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(name);
                OrdinalAssert.Equal([expected], [DisplayListWriter.Write(document.BuildDisplayLists())]);
            }
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void The_pictures_sample_display_list_matches_golden_on_every_platform()
    {
        const string fileName = "display-list-pictures-v1.txt";
        using var fonts = TestFonts.Collection();
        var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(PictureSample.Build(fonts).Document.BuildDisplayLists()));
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), actual);
            Golden.FailAfterUpdate(fileName);
        }

        // Byte by byte: the line ends are not normalised. The hashes are those of the files that the tests write themselves, which are the same
        // everywhere.
        var expected = File.ReadAllBytes(Golden.OutputPath(fileName));
        if (!expected.AsSpan().SequenceEqual(actual))
        {
            var want = Encoding.UTF8.GetString(expected).Split('\n');
            var got = Encoding.UTF8.GetString(actual).Split('\n');
            var at = Enumerable.Range(0, Math.Min(want.Length, got.Length)).FirstOrDefault(i => want[i] != got[i], Math.Min(want.Length, got.Length));
            var wantLine = at < want.Length ? want[at] : "(end)";
            var gotLine = at < got.Length ? got[at] : "(end)";
            Assert.Fail($"The display list differs from {fileName} at line {at + 1}.\nexpected: {wantLine}\nactual:   {gotLine}");
        }
    }

    [Fact]
    public void The_pictures_sample_has_what_the_golden_files_are_meant_to_lock()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = PictureSample.Build(fonts);

        var items = document.BuildDisplayLists()[0].Items;
        var images = items.OfType<ImageItem>().ToList();

        Assert.Single(items.OfType<RectItem>());
        Assert.Equal(6, images.Count);
        Assert.Equal(2, images.Count(item => item.Grayscale)); // one picture of colours and one that is faded, in grey
        Assert.Equal(7, regions.Count);
        Assert.All(images, item => Assert.Equal(ImageFormat.Png, item.Image.Format));
        Assert.Empty(document.Warnings);

        // The small code is enlarged and the large one is made smaller (the golden image is to show both).
        var small = images[0];
        var large = images[1];
        Assert.True(small.WidthFixed > small.Image.PixelWidth * 64, "the small code is enlarged");
        Assert.True(large.WidthFixed < large.Image.PixelWidth * 64, "the large code is made smaller");
    }

    // ---- the check sums of a PNG, as docs/reports.md and docs/output.md say them ----------------------------------------------------------------

    // The documents say: a PNG with a block of its pixels or of its palette that fails its check sum is refused, and a block of another kind (a
    // comment, for example) is not checked.

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(number =>
    {
        var value = (uint)number;
        for (var bit = 0; bit < 8; bit++)
        {
            value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
        }

        return value;
    }).ToArray();

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var value = 0xFFFFFFFFu;
        foreach (var one in bytes)
        {
            value = CrcTable[(value ^ one) & 0xFF] ^ (value >> 8);
        }

        return ~value;
    }

    // A block of a PNG: its length, its name, its data and the check sum of the name and the data, which is wrong by one bit when it is told to be.
    private static byte[] PngBlock(string name, byte[] data, bool wrongCheckSum)
    {
        var body = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(name, body);
        data.CopyTo(body, 4);
        var block = new byte[8 + data.Length + 4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(block, data.Length);
        body.CopyTo(block, 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(8 + data.Length), Crc(body) ^ (wrongCheckSum ? 1u : 0u));
        return block;
    }

    // A picture of 8 by 8 pixels of four colours of a palette (colour type 3): the header, the palette, the pixels and the end. The check sum of one of
    // the blocks may be wrong.
    private static byte[] PalettePng(string blockWithWrongCheckSum = "", byte[]? extraBlock = null)
    {
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, 8);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 8);
        header[8] = 8; // the bit depth
        header[9] = 3; // the colour type: a palette
        byte[] palette = [200, 0, 0, 0, 200, 0, 0, 0, 200, 200, 200, 200];
        var rows = new byte[8 * 9];
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                rows[(row * 9) + 1 + column] = (byte)((column / 2) % 4);
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        file.Write(PngBlock("IHDR", header, blockWithWrongCheckSum == "IHDR"));
        file.Write(PngBlock("PLTE", palette, blockWithWrongCheckSum == "PLTE"));
        if (extraBlock is not null)
        {
            file.Write(extraBlock);
        }

        file.Write(PngBlock("IDAT", compressed.ToArray(), blockWithWrongCheckSum == "IDAT"));
        file.Write(PngBlock("IEND", [], blockWithWrongCheckSum == "IEND"));
        return file.ToArray();
    }

    [Fact]
    public void A_PNG_of_a_palette_with_every_check_sum_right_is_loaded()
    {
        var image = TestImages.Load(PalettePng());

        Assert.Equal(8, image.PixelWidth);
        Assert.Equal(8, image.PixelHeight);
    }

    [Theory]
    [InlineData("PLTE")]
    [InlineData("IDAT")]
    public void A_PNG_with_a_block_of_its_palette_or_its_pixels_that_fails_its_check_sum_is_refused(string block)
    {
        Assert.Throws<HattatImageException>(() => TestImages.Load(PalettePng(block)));
    }

    [Fact]
    public void A_PNG_with_a_block_of_another_kind_that_fails_its_check_sum_is_loaded()
    {
        // A comment (tEXt) and the end block are not checked: the picture is the same as the one with every check sum right.
        var comment = PngBlock("tEXt", "Comment\0a list of books"u8.ToArray(), wrongCheckSum: true);

        var withComment = TestImages.Load(PalettePng(extraBlock: comment));
        var withWrongEnd = TestImages.Load(PalettePng("IEND"));

        Assert.Equal(8, withComment.PixelWidth);
        Assert.Equal(8, withWrongEnd.PixelWidth);
    }
}
