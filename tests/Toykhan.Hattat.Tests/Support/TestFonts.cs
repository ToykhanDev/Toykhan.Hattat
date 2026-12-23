using System.Buffers.Binary;
using System.Text;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>The fonts under assets/fonts. Callers dispose the faces they ask for.</summary>
internal static class TestFonts
{
    private const uint TagTtcf = 0x74746366; // 'ttcf'

    public static FontFace Latin() => FontFace.Load(Bytes("NotoSans-Regular.ttf"));

    public static FontFace Arabic() => FontFace.Load(Bytes("NotoSansArabic-Regular.ttf"));

    /// <summary>A font whose Arabic has true lam-alef ligature glyphs: two letters, one glyph.</summary>
    public static FontFace ArabicLigature() => FontFace.Load(Bytes("DejaVuSans.ttf"));

    public static FontFace Cjk() => FontFace.Load(Bytes("HattatTestCJK-Regular.otf"));

    /// <summary>
    /// The fonts of the sample document: Noto Sans (regular and bold), Noto Sans Arabic and the test CJK font. The fallback chain
    /// is Noto Sans, Noto Sans Arabic, the CJK font. The caller disposes the collection.
    /// </summary>
    public static FontCollection Collection()
    {
        var fonts = new FontCollection();
        fonts.Add(Bytes("NotoSans-Regular.ttf"));
        fonts.Add(Bytes("NotoSans-Bold.ttf"));
        fonts.Add(Bytes("NotoSansArabic-Regular.ttf"));
        fonts.Add(Bytes("HattatTestCJK-Regular.otf"));
        fonts.SetFallback(TestCollections.LatinFamily, TestCollections.ArabicFamily, TestCollections.CjkFamily);
        return fonts;
    }

    /// <summary>
    /// Noto Sans (regular and bold) only, with Noto Sans as the whole fallback chain: Arabic and Chinese characters are missing,
    /// which is what the tests of missing characters need. The caller disposes the collection.
    /// </summary>
    public static FontCollection LatinOnlyCollection()
    {
        var fonts = new FontCollection();
        fonts.Add(Bytes("NotoSans-Regular.ttf"));
        fonts.Add(Bytes("NotoSans-Bold.ttf"));
        fonts.SetFallback(TestCollections.LatinFamily);
        return fonts;
    }

    /// <summary>The path of a font file under assets/fonts, as copied next to the test assembly.</summary>
    public static string FilePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "assets", "fonts", fileName);

    /// <summary>The bytes of a font file, in an array of its own that the caller may change.</summary>
    public static byte[] Bytes(string fileName) => File.ReadAllBytes(FilePath(fileName));

    /// <summary>The distinct glyph ids the font's character map gives for the code points of the text (no shaping).</summary>
    public static ushort[] GlyphIds(FontFace face, string text)
    {
        var ids = new List<ushort>();
        foreach (var rune in text.EnumerateRunes())
        {
            if (face.HbFont.TryGetGlyph((uint)rune.Value, out var glyph) && !ids.Contains((ushort)glyph))
            {
                ids.Add((ushort)glyph);
            }
        }

        return ids.ToArray();
    }

    /// <summary>
    /// Builds a font collection from complete font files: the header ('ttcf', version 1.0, the face count and one
    /// offset per face), then each file as it is. A table record holds an offset from the start of its file, so every
    /// record is moved by the position its file now has; each file starts on a multiple of four, so tables stay aligned.
    /// </summary>
    public static byte[] BuildTrueTypeCollection(params byte[][] fonts)
    {
        var offsets = new int[fonts.Length];
        var position = 12 + (4 * fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            offsets[i] = position;
            position += (fonts[i].Length + 3) & ~3;
        }

        var collection = new byte[position];
        WriteCollectionHeader(collection, fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12 + (4 * i)), (uint)offsets[i]);
            fonts[i].CopyTo(collection, offsets[i]);
            MoveTableRecords(collection, offsets[i]);
        }

        return collection;
    }

    /// <summary>
    /// Builds a font collection of <paramref name="faceCount"/> faces that are all the one face of <paramref name="font"/>: the header
    /// gives the same offset for each of them, and the file holds the font once. Each of its faces is a font that loads, and a file
    /// claims as many faces as it likes for the price of four bytes each (the most that a file may list is
    /// <c>FontCollection.MaxFacesPerFile</c>): a collection of that many faces without that many fonts.
    /// </summary>
    public static byte[] BuildTrueTypeCollectionOfOneFace(byte[] font, int faceCount)
    {
        var start = 12 + (4 * faceCount);
        var collection = new byte[start + ((font.Length + 3) & ~3)];
        WriteCollectionHeader(collection, faceCount);
        for (var i = 0; i < faceCount; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12 + (4 * i)), (uint)start);
        }

        font.CopyTo(collection, start);
        MoveTableRecords(collection, start);
        return collection;
    }

    /// <summary>The start of a font collection file: 'ttcf', version 1.0 and the face count. The offsets of the faces follow.</summary>
    private static void WriteCollectionHeader(byte[] collection, int faceCount)
    {
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(0), TagTtcf);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(8), (uint)faceCount);
    }

    /// <summary>
    /// The table records of a font that was copied into a collection hold an offset from the start of the font file. Each is moved by
    /// the position that the font has in the collection.
    /// </summary>
    private static void MoveTableRecords(byte[] collection, int fontStart)
    {
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(collection.AsSpan(fontStart + 4));
        for (var t = 0; t < tableCount; t++)
        {
            var field = collection.AsSpan(fontStart + 12 + (16 * t) + 8, 4); // the record's offset field
            BinaryPrimitives.WriteUInt32BigEndian(field, BinaryPrimitives.ReadUInt32BigEndian(field) + (uint)fontStart);
        }
    }

    /// <summary>
    /// The position of the record of a table in the directory of a font file that holds one face (the record is 16
    /// bytes: tag, checksum, offset and length). The test fails if the font has no such table.
    /// </summary>
    public static int DirectoryRecord(byte[] font, string tag)
    {
        var wanted = BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(tag));
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + (16 * i);
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record)) == wanted)
            {
                return record;
            }
        }

        throw new InvalidOperationException($"The test font has no '{tag}' table.");
    }

    /// <summary>
    /// The positions of the records of the 'name' table of a font file that holds one face that have the name ID, in the
    /// order of the table. A record is 12 bytes of 16-bit fields: platform, encoding, language, name ID, the length of
    /// the string and its offset in the string storage.
    /// </summary>
    public static int[] NameRecords(byte[] font, int nameId)
    {
        var table = TableRange(font, "name").Offset;
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(table + 2));
        return Enumerable.Range(0, count)
            .Select(i => table + 6 + (12 * i))
            .Where(record => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(record + 6)) == nameId)
            .ToArray();
    }

    /// <summary>Where a table of a font file that holds one face lies in the file. The test fails if the font has no such table.</summary>
    public static (int Offset, int Length) TableRange(byte[] font, string tag)
    {
        var record = DirectoryRecord(font, tag);
        return ((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12)));
    }
}
