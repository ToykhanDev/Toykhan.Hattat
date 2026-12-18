using System.Buffers.Binary;
using System.Runtime;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

public class FontFaceTests
{
    private const uint TagHead = 0x68656164; // 'head'
    private const uint TagMaxp = 0x6D617870; // 'maxp'

    // What HarfBuzz requires of a 'head' table before it uses it (see Rejects_a_head_table_that_harfbuzz_does_not_accept).
    private const uint HeadMagicNumber = 0x5F0F3CF5;
    private const int HeadMagicNumberOffset = 12;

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
        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(font));
        Assert.Null(ex.InnerException);
        Assert.Contains($"it is {unitsPerEm};", ex.Message, StringComparison.Ordinal); // the message names the value, it is not a general one
    }

    [Theory]
    [InlineData(16)]
    [InlineData(16384)]
    public void Accepts_units_per_em_at_the_limits(int unitsPerEm)
    {
        using var face = FontFace.Load(WithUnitsPerEm(unitsPerEm));
        Assert.Equal(unitsPerEm, face.UnitsPerEm);
    }

    // HarfBuzz uses a 'head' table only when it is complete (54 bytes), has major version 1 and carries the magic number.
    // Any other 'head' table it treats as an empty one, and the face then reports units-per-em 1000 without an error.
    // The fonts here say 2048, so a face that reported 1000 would scale every measure wrongly. The first assertion
    // checks that HarfBuzz still behaves this way for the input, so a change in HarfBuzz shows up here.
    [Theory]
    [InlineData(19, 1, HeadMagicNumber)] // too short to hold units-per-em
    [InlineData(20, 1, HeadMagicNumber)] // long enough for units-per-em, but not a whole table
    [InlineData(53, 1, HeadMagicNumber)] // one byte short
    [InlineData(54, 1, 0u)] // no magic number
    [InlineData(54, 1, 0x5F0F3CF4u)] // magic number, one bit off
    [InlineData(54, 0, HeadMagicNumber)] // major version 0
    [InlineData(54, 2, HeadMagicNumber)] // major version 2
    public void Rejects_a_head_table_that_harfbuzz_does_not_accept(int length, int majorVersion, uint magicNumber)
    {
        var font = WithHead(2048, length, majorVersion, 0, magicNumber);
        Assert.True(
            HarfBuzzUnitsPerEm(font) == 1000,
            "HarfBuzz no longer replaces this 'head' table with an empty one; check what FontFace validates.");

        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(font));
        Assert.Null(ex.InnerException);
    }

    // The other direction: a 'head' table HarfBuzz does use must not be refused, and the value it reads is the one
    // in the table.
    [Theory]
    [InlineData(54, 0)] // the usual table
    [InlineData(60, 0)] // longer than the layout; HarfBuzz reads the first 54 bytes
    [InlineData(54, 1)] // a newer minor version; HarfBuzz looks at the major version only
    public void Accepts_a_head_table_that_harfbuzz_accepts(int length, int minorVersion)
    {
        var font = WithHead(2048, length, 1, minorVersion, HeadMagicNumber);
        Assert.Equal(2048, HarfBuzzUnitsPerEm(font));

        using var face = FontFace.Load(font);
        Assert.Equal(2048, face.UnitsPerEm);
    }

    // Skia (FreeType) reads the first of two records for the same table, while HarfBuzz finds a table by binary search
    // and reads the other record here. Text shaped at one units-per-em value and drawn at the other would have every
    // glyph in the wrong place, so a font whose 'head' tables disagree is refused. The first assertion checks that
    // HarfBuzz still reads another value than the first record.
    [Fact]
    public void Rejects_a_font_whose_two_head_tables_disagree_on_units_per_em()
    {
        var font = WithTwoHeadTables(2048, 4096);
        Assert.True(
            HarfBuzzUnitsPerEm(font) != 2048,
            "HarfBuzz now reads the first of two 'head' records; check what FontFace compares.");

        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(font));
        Assert.Null(ex.InnerException);
        Assert.Contains("2048", ex.Message, StringComparison.Ordinal);
    }

    // HarfBuzz finds a table by binary search, which needs the directory sorted by tag. In a directory that is not, it
    // can miss 'head' and then reports units-per-em 1000, while Skia (FreeType) finds the table wherever it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rejects_a_font_whose_unsorted_directory_hides_the_head_table_from_harfbuzz(bool swapWithLastRecord)
    {
        var font = WithHeadRecordSwapped(2048, swapWithLastRecord);
        Assert.True(
            HarfBuzzUnitsPerEm(font) == 1000,
            "HarfBuzz now finds 'head' in this unsorted directory; check what FontFace compares.");

        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(font));
        Assert.Null(ex.InnerException);
        Assert.Contains("2048", ex.Message, StringComparison.Ordinal);
    }

    // A failure raised inside Load's try block (here HarfBuzz reporting no glyphs) is the loader's own and reaches
    // the caller as it is: not wrapped a second time in "could not be loaded" with itself as the cause.
    [Fact]
    public void A_font_error_raised_while_loading_is_not_wrapped_again()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var maxp = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(TableRecord(font, TagMaxp) + 8));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(maxp + 4), 0); // numGlyphs follows the 4-byte version

        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(font));
        Assert.Equal("The font has no glyphs.", ex.Message);
        Assert.Null(ex.InnerException);
    }

    [Fact]
    public void Loads_each_face_of_a_collection()
    {
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes("NotoSans-Regular.ttf"), TestFonts.Bytes("NotoSansArabic-Regular.ttf"));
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

    // HarfBuzz reads a blob when it needs it, not when the blob is made, so a blob has to own its bytes or keep them in place until
    // it is released. HarfBuzzSharp's Blob.FromStream does neither: it gives HarfBuzz the address of an array that is pinned only
    // while the call runs. If the garbage collector runs before HarfBuzz has read the font (on another thread: any test that
    // allocates is enough), HarfBuzz reads freed memory and the test host ends with a segmentation fault, with no message. This
    // makes the collector run at that moment, and then reuses the memory that it freed.
    [Fact]
    public void The_units_per_em_that_harfbuzz_reads_do_not_depend_on_when_the_garbage_collector_runs()
    {
        var font = WithUnitsPerEm(2048);
        var reused = new List<byte[]>();

        var unitsPerEm = HarfBuzzUnitsPerEm(font, () => CollectAndReuseMemory(font.Length, reused));

        Assert.Equal(2048, unitsPerEm);
        GC.KeepAlive(reused);
    }

    // FontFace.Load pins its private copy of the font until HarfBuzz lets go of the blob. HarfBuzz reads the tables that it needs for
    // shaping (the character map, the glyphs, the advances) when it first needs them, which is long after Load has returned, so a
    // collection in between must not be able to move or free the bytes.
    [Theory]
    [InlineData("NotoSans-Regular.ttf", TestText.Turkish)] // 600 KB: on the large object heap, which a collection moves only when it is asked to
    [InlineData("HattatTestCJK-Regular.otf", TestText.Chinese)] // 22 KB: an ordinary object, which a compacting collection moves
    public void A_loaded_face_is_read_correctly_after_the_garbage_collector_has_moved_and_freed_memory(string file, string text)
    {
        using var reference = FontFace.Load(TestFonts.Bytes(file));
        var expected = HarfBuzzShaper.Shape(reference, text, 12, RunDirection.LeftToRight);

        var bytes = TestFonts.Bytes(file);
        MakeGarbage(bytes.Length); // below the font that is loaded next, so that a compacting collection has something to slide it over
        using var face = FontFace.Load(bytes); // not used yet: HarfBuzz has read no table that shaping needs
        var reused = new List<byte[]>();
        CollectAndReuseMemory(bytes.Length, reused);
        var run = HarfBuzzShaper.Shape(face, text, 12, RunDirection.LeftToRight);
        GC.KeepAlive(reused);

        Assert.Equal(expected.GlyphIds, run.GlyphIds);
        Assert.Equal(expected.X, run.X);
        Assert.Equal(expected.Advance, run.Advance);
    }

    private static byte[]? s_garbage;

    /// <summary>Arrays of the size of a font, and small ones, that nothing refers to once this has returned.</summary>
    private static void MakeGarbage(int size)
    {
        for (var i = 0; i < 4; i++)
        {
            s_garbage = new byte[size];
        }

        for (var i = 0; i < 200; i++)
        {
            s_garbage = new byte[512];
        }

        s_garbage = null;
    }

    /// <summary>
    /// What the garbage collector may do to a heap at any time, done at once: a collection of every generation that compacts the large
    /// object heap too (it moves what is not pinned and frees what nothing refers to), then arrays that are written over, which are
    /// put where the freed and the moved arrays were: some of the given size (the large object heap) and 2 MB of small ones. The
    /// arrays are kept in <paramref name="reused"/>.
    /// </summary>
    internal static void CollectAndReuseMemory(int size, List<byte[]> reused)
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < 4; i++)
        {
            var array = new byte[size];
            Array.Fill(array, (byte)0xAB);
            reused.Add(array);
        }

        for (var i = 0; i < 512; i++)
        {
            var array = new byte[4096];
            Array.Fill(array, (byte)0xAB);
            reused.Add(array);
        }
    }

    private static Exception CreateException(Type type) =>
        type == typeof(TypeInitializationException) ? new TypeInitializationException("Some.Type", null)
        : type == typeof(HattatFontException) ? new HattatFontException("A font error.")
        : (Exception)Activator.CreateInstance(type)!;

    /// <summary>The offset of the record for a table in the directory of a font file that holds one face.</summary>
    private static int TableRecord(byte[] font, uint tag)
    {
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + (16 * i);
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record)) == tag)
            {
                return record;
            }
        }

        throw new InvalidOperationException("The test font lacks a table.");
    }

    /// <summary>A copy of Noto Sans whose 'head' table gives the units-per-em value.</summary>
    private static byte[] WithUnitsPerEm(int unitsPerEm)
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var headOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(TableRecord(font, TagHead) + 8));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(headOffset + 18), (ushort)unitsPerEm); // unitsPerEm follows 18 bytes of header fields
        return font;
    }

    /// <summary>
    /// A copy of Noto Sans with the given units-per-em value, and a 'head' table changed to the given length (the
    /// length field of its record), version and magic number.
    /// </summary>
    private static byte[] WithHead(int unitsPerEm, int length, int majorVersion, int minorVersion, uint magicNumber)
    {
        var font = WithUnitsPerEm(unitsPerEm);
        var record = TableRecord(font, TagHead);
        var head = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(record + 12), (uint)length);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(head), (ushort)majorVersion); // the version is two 16-bit parts, major first
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(head + 2), (ushort)minorVersion);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(head + HeadMagicNumberOffset), magicNumber);
        return font;
    }

    /// <summary>
    /// A copy of Noto Sans whose directory lists 'head' twice, in two neighbouring records (so it stays sorted): the
    /// first with the first units-per-em value, the second with the second value, in a copy of the table that is
    /// appended to the file.
    /// </summary>
    private static byte[] WithTwoHeadTables(int firstUnitsPerEm, int secondUnitsPerEm)
    {
        var font = WithUnitsPerEm(firstUnitsPerEm);
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var headRecord = TableRecord(font, TagHead);
        var headIndex = (headRecord - 12) / 16;
        var headOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(headRecord + 8));
        var headLength = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(headRecord + 12));

        // A record more in the directory moves every table on by 16 bytes; the second 'head' table goes at the end.
        var oldDirectoryEnd = 12 + (16 * tableCount);
        var result = new byte[font.Length + 16 + headLength];
        font.AsSpan(0, 12).CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)(tableCount + 1));
        for (var i = 0; i <= tableCount; i++)
        {
            var record = result.AsSpan(12 + (16 * i), 16);
            if (i == headIndex + 1)
            {
                font.AsSpan(headRecord, 16).CopyTo(record);
                BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)(font.Length + 16));
            }
            else
            {
                font.AsSpan(12 + (16 * (i <= headIndex ? i : i - 1)), 16).CopyTo(record);
                BinaryPrimitives.WriteUInt32BigEndian(record[8..], BinaryPrimitives.ReadUInt32BigEndian(record[8..]) + 16);
            }
        }

        font.AsSpan(oldDirectoryEnd).CopyTo(result.AsSpan(oldDirectoryEnd + 16));
        font.AsSpan(headOffset, headLength).CopyTo(result.AsSpan(font.Length + 16));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(font.Length + 16 + 18), (ushort)secondUnitsPerEm);
        return result;
    }

    /// <summary>
    /// A copy of Noto Sans with the given units-per-em value whose 'head' record has traded places with the first or
    /// the last record of the directory, which leaves the directory unsorted.
    /// </summary>
    private static byte[] WithHeadRecordSwapped(int unitsPerEm, bool withLastRecord)
    {
        var font = WithUnitsPerEm(unitsPerEm);
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var headRecord = font.AsSpan(TableRecord(font, TagHead), 16);
        var otherRecord = font.AsSpan(12 + (16 * (withLastRecord ? tableCount - 1 : 0)), 16);
        var saved = headRecord.ToArray();
        otherRecord.CopyTo(headRecord);
        saved.CopyTo(otherRecord);
        return font;
    }

    /// <summary>
    /// The units-per-em value HarfBuzz itself reports for a font file (1000 when it does not accept the 'head' table).
    /// <paramref name="afterTheBlobIsMade"/> runs between the making of the blob and the reading of the font, for the test that
    /// lets the garbage collector run at that moment. The blob has its own copy of the bytes (HarfBuzz makes it, while the array is
    /// pinned): HarfBuzz reads a blob when it needs it, long after the call that made it.
    /// </summary>
    private static unsafe int HarfBuzzUnitsPerEm(byte[] font, Action? afterTheBlobIsMade = null)
    {
        HarfBuzzSharp.Blob blob;
        fixed (byte* data = font)
        {
            blob = new HarfBuzzSharp.Blob((IntPtr)data, font.Length, HarfBuzzSharp.MemoryMode.Duplicate);
        }

        using (blob)
        {
            afterTheBlobIsMade?.Invoke();
            using var face = new HarfBuzzSharp.Face(blob, 0);
            return face.UnitsPerEm;
        }
    }
}
