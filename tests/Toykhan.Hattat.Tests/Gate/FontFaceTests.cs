using System.Buffers.Binary;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

public class FontFaceTests
{
    private const uint TagHead = 0x68656164; // 'head'
    private const uint TagTtcf = 0x74746366; // 'ttcf'

    [Fact]
    public void Loads_truetype_font_and_reports_metrics()
    {
        using var face = TestFonts.Latin();
        Assert.Equal(1000, face.UnitsPerEm);
        Assert.True(face.GlyphCount > 1000);
        Assert.True(face.HasTrueTypeOutlines);
    }

    [Fact]
    public void Reports_cff_outlines_for_otf_font()
    {
        using var face = TestFonts.Cjk();
        Assert.False(face.HasTrueTypeOutlines);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    public void Rejects_bytes_that_are_not_a_font(byte[] data)
    {
        Assert.Throws<HattatFontException>(() => FontFace.Load(data));
    }

    [Fact]
    public void Rejects_truncated_font()
    {
        var half = TestFonts.Bytes("NotoSans-Regular.ttf").AsSpan(0, 4096).ToArray();
        Assert.Throws<HattatFontException>(() => FontFace.Load(half));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Rejects_face_index_outside_the_file(int index)
    {
        Assert.Throws<HattatFontException>(() => FontFace.Load(TestFonts.Bytes("NotoSans-Regular.ttf"), index));
    }

    // HarfBuzz replaces a units-per-em value it does not accept (outside 16..16384) with 1000 and reports no error,
    // so these tests change the value in the 'head' table itself, which is where the loader has to read it.
    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(16385)]
    public void Rejects_units_per_em_outside_the_valid_range(int unitsPerEm)
    {
        var font = WithUnitsPerEm(unitsPerEm);
        Assert.Throws<HattatFontException>(() => FontFace.Load(font));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(16384)]
    public void Accepts_units_per_em_at_the_limits(int unitsPerEm)
    {
        using var face = FontFace.Load(WithUnitsPerEm(unitsPerEm));
        Assert.Equal(unitsPerEm, face.UnitsPerEm);
    }

    [Fact]
    public void Rejects_a_head_table_too_short_to_hold_units_per_em()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(HeadRecord(font) + 12), 19); // the record's length field
        Assert.Throws<HattatFontException>(() => FontFace.Load(font));
    }

    [Fact]
    public void Loads_each_face_of_a_collection()
    {
        var collection = BuildCollection(TestFonts.Bytes("NotoSans-Regular.ttf"), TestFonts.Bytes("NotoSansArabic-Regular.ttf"));
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        Assert.NotEqual(latin.GlyphCount, arabic.GlyphCount); // otherwise loading the wrong face could not be told apart

        using var first = FontFace.Load(collection, 0);
        using var second = FontFace.Load(collection, 1);
        Assert.Equal(latin.GlyphCount, first.GlyphCount);
        Assert.Equal(arabic.GlyphCount, second.GlyphCount);
        Assert.Equal(0, first.FaceIndex);
        Assert.Equal(1, second.FaceIndex);
        Assert.Throws<HattatFontException>(() => FontFace.Load(collection, 2));
    }

    [Fact]
    public void Load_does_not_observe_later_changes_to_the_callers_buffer()
    {
        using var reference = TestFonts.Latin();
        var expected = HarfBuzzShaper.Shape(reference, TestText.Turkish, 12, RunDirection.LeftToRight);

        var bytes = TestFonts.Bytes("NotoSans-Regular.ttf");
        using var face = FontFace.Load(bytes);
        Array.Clear(bytes);

        // The face has not been used yet, so HarfBuzz reads its tables for the first time after the caller's array is gone.
        var run = HarfBuzzShaper.Shape(face, TestText.Turkish, 12, RunDirection.LeftToRight);
        Assert.Equal(expected.GlyphIds, run.GlyphIds);
        Assert.Equal(expected.X, run.X);
        Assert.Equal(TestFonts.Bytes("NotoSans-Regular.ttf"), face.Data.ToArray());
    }

    // Failures that are not about the font itself must reach the caller as they are: a damaged installation
    // is not a damaged font.
    [Theory]
    [InlineData(typeof(DllNotFoundException))]
    [InlineData(typeof(EntryPointNotFoundException))]
    [InlineData(typeof(BadImageFormatException))]
    [InlineData(typeof(TypeInitializationException))]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(InsufficientMemoryException))]
    [InlineData(typeof(HattatFontException))]
    public void Native_and_resource_failures_are_not_wrapped(Type type)
    {
        Assert.True(FontFace.IsPassThrough(CreateException(type)));
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(IndexOutOfRangeException))]
    [InlineData(typeof(OverflowException))]
    public void Other_failures_while_loading_are_wrapped(Type type)
    {
        Assert.False(FontFace.IsPassThrough(CreateException(type)));
    }

    [Fact]
    public async Task Disposing_a_face_while_other_threads_use_it_does_not_crash()
    {
        for (var round = 0; round < 200; round++)
        {
            var face = TestFonts.Latin();
            using var start = new ManualResetEventSlim();
            var shaped = 0;
            var workers = Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            {
                start.Wait();
                try
                {
                    for (var n = 0; n < 20; n++)
                    {
                        var run = HarfBuzzShaper.Shape(face, TestText.Turkish, 12, RunDirection.LeftToRight);
                        Interlocked.Increment(ref shaped);
                        if (i % 2 == 0)
                        {
                            FontSubsetter.Subset(face, run.GlyphIds);
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    // The only acceptable way to lose the race.
                }
            })).ToArray();

            start.Set();
            SpinWait.SpinUntil(() => Volatile.Read(ref shaped) > 0, TimeSpan.FromSeconds(5));
            face.Dispose();
            await Task.WhenAll(workers);
            Assert.Throws<ObjectDisposedException>(() => HarfBuzzShaper.Shape(face, "a", 12, RunDirection.LeftToRight));
        }
    }

    private static Exception CreateException(Type type) =>
        type == typeof(TypeInitializationException) ? new TypeInitializationException("Some.Type", null)
        : type == typeof(HattatFontException) ? new HattatFontException("A font error.")
        : (Exception)Activator.CreateInstance(type)!;

    /// <summary>The offset of the table record for 'head' in the directory of a font file that holds one face.</summary>
    private static int HeadRecord(byte[] font)
    {
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + (16 * i);
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record)) == TagHead)
            {
                return record;
            }
        }

        throw new InvalidOperationException("The test font has no 'head' table.");
    }

    /// <summary>A copy of Noto Sans whose 'head' table gives the units-per-em value.</summary>
    private static byte[] WithUnitsPerEm(int unitsPerEm)
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var headOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(HeadRecord(font) + 8));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(headOffset + 18), (ushort)unitsPerEm); // unitsPerEm follows 18 bytes of header fields
        return font;
    }

    /// <summary>
    /// Builds a font collection from complete font files: the header ('ttcf', version 1.0, the face count and one
    /// offset per face), then each file as it is. A table record holds an offset from the start of its file, so every
    /// record is moved by the position its file now has; each file starts on a multiple of four, so tables stay aligned.
    /// </summary>
    private static byte[] BuildCollection(params byte[][] fonts)
    {
        var offsets = new int[fonts.Length];
        var position = 12 + (4 * fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            offsets[i] = position;
            position += (fonts[i].Length + 3) & ~3;
        }

        var collection = new byte[position];
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(0), TagTtcf);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(8), (uint)fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12 + (4 * i)), (uint)offsets[i]);
            fonts[i].CopyTo(collection, offsets[i]);

            int tableCount = BinaryPrimitives.ReadUInt16BigEndian(collection.AsSpan(offsets[i] + 4));
            for (var t = 0; t < tableCount; t++)
            {
                var field = collection.AsSpan(offsets[i] + 12 + (16 * t) + 8, 4); // the record's offset field
                BinaryPrimitives.WriteUInt32BigEndian(field, BinaryPrimitives.ReadUInt32BigEndian(field) + (uint)offsets[i]);
            }
        }

        return collection;
    }
}
