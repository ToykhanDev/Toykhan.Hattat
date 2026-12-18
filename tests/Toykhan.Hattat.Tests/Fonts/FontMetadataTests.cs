using System.Buffers.Binary;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Fonts;

public class FontMetadataTests
{
    // The 16-bit fields of a record of the 'name' table (see TestFonts.NameRecords).
    private const int PlatformField = 0;
    private const int EncodingField = 2;
    private const int LanguageField = 4;
    private const int NameIdField = 6;

    private const int Os2WeightClassOffset = 4;
    private const int Os2FsSelectionOffset = 62;
    private const int HeadMacStyleOffset = 44;

    [Theory]
    [InlineData("NotoSans-Regular.ttf", "Noto Sans", 400, false, false)]
    [InlineData("NotoSans-Bold.ttf", "Noto Sans", 700, false, false)]
    [InlineData("NotoSans-Italic.ttf", "Noto Sans", 400, true, false)]
    [InlineData("HattatTestVariable.ttf", "Noto Sans", 400, false, true)]
    [InlineData("NotoSansArabic-Regular.ttf", "Noto Sans Arabic", 400, false, false)]
    [InlineData("DejaVuSans.ttf", "DejaVu Sans", 400, false, false)] // name ID 16 as well, with Macintosh records ahead of the Windows ones
    [InlineData("HattatTestCJK-Regular.otf", "Noto Sans CJK SC", 400, false, false)] // the subset keeps the name table of the original
    public void Metadata_of_test_fonts(string file, string family, int weight, bool italic, bool isVariable)
    {
        using var face = FontFace.Load(TestFonts.Bytes(file));

        var metadata = FontMetadataReader.Read(face);

        Assert.Equal(new FontMetadata(family, weight, italic, isVariable), metadata);
    }

    [Fact]
    public void Each_face_of_a_collection_is_read_from_its_own_directory()
    {
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes("NotoSans-Regular.ttf"), TestFonts.Bytes("NotoSans-Bold.ttf"));
        using var first = FontFace.Load(collection, 0);
        using var second = FontFace.Load(collection, 1);

        Assert.Equal(new FontMetadata("Noto Sans", 400, false, false), FontMetadataReader.Read(first));
        Assert.Equal(new FontMetadata("Noto Sans", 700, false, false), FontMetadataReader.Read(second));
    }

    [Fact]
    public void The_typographic_family_is_preferred_to_the_family_name()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        SetField(font, NameRecord(font, 4), NameIdField, 16); // the record that says "Noto Sans Regular" becomes name ID 16

        Assert.Equal("Noto Sans Regular", Read(font).Family);
    }

    [Fact]
    public void The_family_name_is_used_when_the_typographic_family_cannot_be_read()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var record = NameRecord(font, 4);
        SetField(font, record, NameIdField, 16);
        SetField(font, record, PlatformField, 1); // Macintosh: not a Unicode record

        Assert.Equal("Noto Sans", Read(font).Family);
    }

    [Fact]
    public void The_windows_english_record_is_preferred_to_an_earlier_record()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var earlier = NameRecord(font, 1); // "Noto Sans"
        var later = NameRecord(font, 4); // "Noto Sans Regular"
        Assert.True(earlier < later);
        SetField(font, earlier, LanguageField, 0x407); // German: no longer the Windows English record
        SetField(font, later, NameIdField, 1); // a second record for name ID 1, Windows English

        Assert.Equal("Noto Sans Regular", Read(font).Family);
    }

    [Fact]
    public void The_first_unicode_record_is_used_when_there_is_no_windows_english_record()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var earlier = NameRecord(font, 1); // "Noto Sans"
        var later = NameRecord(font, 4); // "Noto Sans Regular"
        SetField(font, earlier, LanguageField, 0x407); // German
        SetField(font, later, NameIdField, 1);
        SetField(font, later, LanguageField, 0x40C); // French

        Assert.Equal("Noto Sans", Read(font).Family);
    }

    [Fact]
    public void A_record_of_the_unicode_platform_is_read()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var record = NameRecord(font, 1);
        SetField(font, record, PlatformField, 0);
        SetField(font, record, EncodingField, 3);
        SetField(font, record, LanguageField, 0);

        Assert.Equal("Noto Sans", Read(font).Family);
    }

    [Fact]
    public void A_font_with_no_unicode_family_record_is_rejected()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        SetField(font, NameRecord(font, 1), PlatformField, 1); // Macintosh: not a Unicode record

        var ex = Assert.Throws<HattatFontException>(() => Read(font));

        Assert.Contains("family", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_font_without_a_name_table_is_rejected()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        Rename(font, "name", "nama"); // the directory stays in order, so HarfBuzz still finds the other tables

        var ex = Assert.Throws<HattatFontException>(() => Read(font));

        Assert.Contains("name", ex.Message, StringComparison.Ordinal);
    }

    // The name table comes from the file and is not to be trusted: a damaged one is a font error, not an exception from
    // reading outside the table.
    [Theory]
    [InlineData("record count larger than the table")]
    [InlineData("string storage outside the table")]
    [InlineData("table shorter than its header")]
    public void A_damaged_name_table_is_rejected(string damage)
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        var (table, _) = TestFonts.TableRange(font, "name");
        switch (damage)
        {
            case "record count larger than the table":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(table + 2), 0xFFFF);
                break;
            case "string storage outside the table":
                BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(table + 4), 0xFFFF);
                break;
            default:
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(TestFonts.DirectoryRecord(font, "name") + 12), 4); // the length field of the record
                break;
        }

        Assert.Throws<HattatFontException>(() => Read(font));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(100, 100)]
    [InlineData(900, 900)]
    [InlineData(1000, 1000)]
    [InlineData(1001, 1000)]
    [InlineData(65535, 1000)]
    public void The_weight_class_is_limited_to_1_to_1000(int weightClass, int expected)
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(TestFonts.TableRange(font, "OS/2").Offset + Os2WeightClassOffset), (ushort)weightClass);

        Assert.Equal(expected, Read(font).Weight);
    }

    [Theory]
    [InlineData("NotoSans-Regular.ttf", false)]
    [InlineData("NotoSans-Bold.ttf", false)] // the weight is not taken from anywhere else: bold without an OS/2 table is 400
    [InlineData("NotoSans-Italic.ttf", true)] // the head table still says italic
    public void Without_an_os2_table_the_weight_is_400_and_italic_comes_from_head(string file, bool italic)
    {
        var font = TestFonts.Bytes(file);
        Rename(font, "OS/2", "OS/1"); // the directory stays in order, so HarfBuzz still finds the other tables

        var metadata = Read(font);

        Assert.Equal(400, metadata.Weight);
        Assert.Equal(italic, metadata.Italic);
    }

    // Either flag is enough: OS/2.fsSelection bit 0 (ITALIC) or head.macStyle bit 1.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void A_face_is_italic_when_either_flag_says_so(bool fsSelectionItalic, bool macStyleItalic, bool expected)
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        SetBit(font, TestFonts.TableRange(font, "OS/2").Offset + Os2FsSelectionOffset, 0, fsSelectionItalic);
        SetBit(font, TestFonts.TableRange(font, "head").Offset + HeadMacStyleOffset, 1, macStyleItalic);

        Assert.Equal(expected, Read(font).Italic);
    }

    // The bold bit of macStyle (bit 0) and the other bits of fsSelection say nothing about italic.
    [Fact]
    public void Other_style_bits_do_not_make_a_face_italic()
    {
        var font = TestFonts.Bytes("NotoSans-Regular.ttf");
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(TestFonts.TableRange(font, "OS/2").Offset + Os2FsSelectionOffset), 0xFFFE);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(TestFonts.TableRange(font, "head").Offset + HeadMacStyleOffset), 0xFFFD);

        Assert.False(Read(font).Italic);
    }

    // A variable font is told by its 'fvar' table, not by anything else about it.
    [Fact]
    public void A_font_is_variable_when_it_has_an_fvar_table()
    {
        var variable = TestFonts.Bytes("HattatTestVariable.ttf");
        Assert.True(Read(variable).IsVariable);

        Rename(variable, "fvar", "fvaq"); // the directory stays in order
        Assert.False(Read(variable).IsVariable);
    }

    [Fact]
    public void Reading_the_metadata_of_nothing_is_an_error()
    {
        Assert.Throws<ArgumentNullException>(() => FontMetadataReader.Read(null!));
    }

    private static FontMetadata Read(byte[] font)
    {
        using var face = FontFace.Load(font);
        return FontMetadataReader.Read(face);
    }

    /// <summary>The position of the only record of the 'name' table that has the name ID.</summary>
    private static int NameRecord(byte[] font, int nameId) => TestFonts.NameRecords(font, nameId).Single();

    private static void SetField(byte[] font, int record, int field, int value) =>
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(record + field), (ushort)value);

    private static void SetBit(byte[] font, int position, int bit, bool on)
    {
        var value = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(position));
        value = on ? (ushort)(value | (1 << bit)) : (ushort)(value & ~(1 << bit));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(position), value);
    }

    private static void Rename(byte[] font, string tag, string newTag) =>
        Encoding.ASCII.GetBytes(newTag, font.AsSpan(TestFonts.DirectoryRecord(font, tag), 4));
}
