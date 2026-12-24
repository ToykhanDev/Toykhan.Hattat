using System.Buffers.Binary;
using System.Text;

namespace Toykhan.Hattat.Fonts;

/// <summary>What the library needs to know about a face to choose between the faces of a collection.</summary>
/// <param name="Family">The family name: the typographic family (name ID 16) when the font has one, else name ID 1.</param>
/// <param name="Weight">The weight, from 1 to 1000: 400 is regular, 700 is bold.</param>
/// <param name="Italic">True for an italic or oblique face.</param>
/// <param name="IsVariable">True for a variable font (one with an 'fvar' table).</param>
internal sealed record FontMetadata(string Family, int Weight, bool Italic, bool IsVariable);

/// <summary>
/// Reads the family, weight and style of a face from its tables. The tables come from the file, so every length and
/// offset is checked before it is used; a font whose family name cannot be read is refused.
/// </summary>
internal static class FontMetadataReader
{
    private const uint TagTtcf = 0x74746366; // 'ttcf'
    private const uint TagName = 0x6E616D65; // 'name'
    private const uint TagOs2 = 0x4F532F32; // 'OS/2'
    private const uint TagHead = 0x68656164; // 'head'
    private const uint TagFvar = 0x66766172; // 'fvar'

    private const int NameIdFamily = 1;
    private const int NameIdTypographicFamily = 16;
    private const int WindowsPlatform = 3;
    private const int EnglishUnitedStates = 0x0409;

    // The 'name' table: a 6-byte header (format, record count, offset of the string storage) and 12-byte records
    // (platform, encoding, language, name ID, string length, string offset).
    private const int NameHeaderSize = 6;
    private const int NameRecordSize = 12;

    // Where the values are in the tables.
    private const int Os2WeightClassOffset = 4;
    private const int Os2FsSelectionOffset = 62;
    private const int HeadMacStyleOffset = 44;

    private const int DefaultWeight = 400;

    /// <summary>
    /// Reads the metadata of a face. The family is the typographic family (name ID 16) when the 'name' table has a usable
    /// record for it, else name ID 1; of the records of that ID a Windows (platform 3) record in English (0x409) is
    /// preferred, else the first Unicode record. The weight is OS/2.usWeightClass limited to 1..1000 (400 without an OS/2
    /// table). The face is italic when OS/2.fsSelection bit 0 or head.macStyle bit 1 is set. It is variable when it has an
    /// 'fvar' table.
    /// </summary>
    /// <exception cref="HattatFontException">The font has no 'name' table, a damaged one, or no family name in it.</exception>
    public static FontMetadata Read(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        var data = face.Data.Span;
        if (!TryFindDirectory(data, face.FaceIndex, out var directory))
        {
            throw new HattatFontException("The font's table directory is damaged.");
        }

        if (!TryFindTable(data, directory, TagName, out var name))
        {
            throw new HattatFontException("The font has no 'name' table, so its family name is not known.");
        }

        var family = ReadFamily(name)
            ?? throw new HattatFontException("The font has no usable family name: its 'name' table holds no Unicode record for name ID 16 or 1.");

        var weight = DefaultWeight;
        var italic = false;
        if (TryFindTable(data, directory, TagOs2, out var os2))
        {
            if (os2.Length >= Os2WeightClassOffset + 2)
            {
                weight = Math.Clamp((int)BinaryPrimitives.ReadUInt16BigEndian(os2[Os2WeightClassOffset..]), 1, 1000);
            }

            if (os2.Length >= Os2FsSelectionOffset + 2)
            {
                italic = (BinaryPrimitives.ReadUInt16BigEndian(os2[Os2FsSelectionOffset..]) & 1) != 0;
            }
        }

        if (TryFindTable(data, directory, TagHead, out var head) && head.Length >= HeadMacStyleOffset + 2)
        {
            italic |= (BinaryPrimitives.ReadUInt16BigEndian(head[HeadMacStyleOffset..]) & 2) != 0;
        }

        return new FontMetadata(family, weight, italic, TryFindTable(data, directory, TagFvar, out _));
    }

    /// <summary>Where the table directory of the face is: at the start of the file, or at the offset the collection header gives.</summary>
    internal static bool TryFindDirectory(ReadOnlySpan<byte> data, int faceIndex, out int directory)
    {
        directory = 0;
        if (data.Length < 12)
        {
            return false;
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(data) != TagTtcf)
        {
            return faceIndex == 0;
        }

        long entry = 12 + (4L * faceIndex);
        if (faceIndex < 0 || entry + 4 > data.Length)
        {
            return false;
        }

        var offset = BinaryPrimitives.ReadUInt32BigEndian(data[(int)entry..]);
        if (offset + 12L > data.Length)
        {
            return false;
        }

        directory = (int)offset;
        return true;
    }

    /// <summary>Finds the first table with the tag in the directory. False when there is none or its record lies outside the data.</summary>
    internal static bool TryFindTable(ReadOnlySpan<byte> data, int directory, uint tag, out ReadOnlySpan<byte> table)
    {
        table = default;
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(data[(directory + 4)..]);
        for (var i = 0; i < tableCount; i++)
        {
            long position = directory + 12L + (16L * i);
            if (position + 16 > data.Length)
            {
                return false;
            }

            var record = data.Slice((int)position, 16);
            if (BinaryPrimitives.ReadUInt32BigEndian(record) != tag)
            {
                continue;
            }

            long offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            long length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            if (offset + length > data.Length)
            {
                return false;
            }

            table = data.Slice((int)offset, (int)length);
            return true;
        }

        return false;
    }

    private static string? ReadFamily(ReadOnlySpan<byte> name)
    {
        if (name.Length < NameHeaderSize)
        {
            throw new HattatFontException("The font's 'name' table is truncated.");
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(name[2..]);
        if (NameHeaderSize + (long)NameRecordSize * count > name.Length)
        {
            throw new HattatFontException("The font's 'name' table is truncated.");
        }

        int storage = BinaryPrimitives.ReadUInt16BigEndian(name[4..]);
        return ReadName(name, count, storage, NameIdTypographicFamily) ?? ReadName(name, count, storage, NameIdFamily);
    }

    /// <summary>The string of the name ID: the first Windows English one, else the first Unicode one; null when there is none that can be read.</summary>
    private static string? ReadName(ReadOnlySpan<byte> name, int count, int storage, int nameId)
    {
        string? first = null;
        for (var i = 0; i < count; i++)
        {
            var record = name.Slice(NameHeaderSize + (NameRecordSize * i), NameRecordSize);
            if (BinaryPrimitives.ReadUInt16BigEndian(record[6..]) != nameId)
            {
                continue;
            }

            int platform = BinaryPrimitives.ReadUInt16BigEndian(record);
            int encoding = BinaryPrimitives.ReadUInt16BigEndian(record[2..]);
            if (!IsUnicode(platform, encoding))
            {
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            int offset = BinaryPrimitives.ReadUInt16BigEndian(record[10..]);
            if ((long)storage + offset + length > name.Length)
            {
                continue; // a string that lies outside the table is damaged; the other records may still be fine
            }

            var text = Encoding.BigEndianUnicode.GetString(name.Slice(storage + offset, length)).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (platform == WindowsPlatform && BinaryPrimitives.ReadUInt16BigEndian(record[4..]) == EnglishUnitedStates)
            {
                return text;
            }

            first ??= text;
        }

        return first;
    }

    /// <summary>
    /// True for the records that hold UTF-16 text: every encoding of the Unicode platform, and the Windows platform's
    /// symbol, Unicode BMP and Unicode full repertoire encodings (0, 1 and 10). Macintosh records and the other Windows
    /// encodings use other character sets and are not read.
    /// </summary>
    private static bool IsUnicode(int platform, int encoding) =>
        platform == 0 || (platform == WindowsPlatform && encoding is 0 or 1 or 10);
}
