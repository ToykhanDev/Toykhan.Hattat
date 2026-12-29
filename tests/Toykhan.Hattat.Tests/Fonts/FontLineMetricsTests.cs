using System.Buffers.Binary;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Fonts;

public class FontLineMetricsTests
{
    private const string Regular = "NotoSans-Regular.ttf"; // 1000 units per em
    private const string DejaVu = "DejaVuSans.ttf"; // 2048 units per em, OS/2 version 1

    // Where the two values of a line are in their table: the underline in 'post', the strikeout in 'OS/2'.
    private const int PostPosition = 8;
    private const int PostThickness = 10;
    private const int Os2Thickness = 26;
    private const int Os2Position = 28;

    [Theory]
    [InlineData("NotoSans-Regular.ttf", -100, 50, 322, 50)]
    [InlineData("NotoSans-Bold.ttf", -100, 50, 328, 50)]
    [InlineData("NotoSans-Italic.ttf", -100, 50, 322, 50)]
    [InlineData("HattatTestVariable.ttf", -100, 50, 322, 50)]
    [InlineData("NotoSansArabic-Regular.ttf", -100, 50, 322, 50)]
    [InlineData("DejaVuSans.ttf", -130, 90, 530, 102)]
    [InlineData("HattatTestCJK-Regular.otf", -125, 50, 325, 50)]
    public void Lines_of_test_fonts(string file, int underlineTop, int underlineThickness, int strikeoutTop, int strikeoutThickness)
    {
        using var face = FontFace.Load(TestFonts.Bytes(file));

        var metrics = FontLineMetrics.Read(face);

        Assert.Equal(new FontLineMetrics(underlineTop, underlineThickness, strikeoutTop, strikeoutThickness), metrics);
    }

    [Fact]
    public void Each_face_of_a_collection_is_read_from_its_own_tables()
    {
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(DejaVu));
        using var first = FontFace.Load(collection, 0);
        using var second = FontFace.Load(collection, 1);

        Assert.Equal(new FontLineMetrics(-100, 50, 322, 50), FontLineMetrics.Read(first));
        Assert.Equal(new FontLineMetrics(-130, 90, 530, 102), FontLineMetrics.Read(second));
    }

    // Defaults in em: thickness 0.05, the top of the underline at -0.075, the top of the strikeout at 0.30.
    [Fact]
    public void A_font_without_a_post_table_gets_the_default_underline()
    {
        var font = TestFonts.Bytes(Regular);
        Rename(font, "post", "posu");

        Assert.Equal(new FontLineMetrics(-75, 50, 322, 50), Read(font));
    }

    [Fact]
    public void A_font_without_an_OS2_table_gets_the_default_strikeout()
    {
        var font = TestFonts.Bytes(Regular);
        Rename(font, "OS/2", "OS/1");

        Assert.Equal(new FontLineMetrics(-100, 50, 300, 50), Read(font));
    }

    [Theory]
    [InlineData(0, -154, 102, 530, 102)]
    [InlineData(11, -154, 102, 530, 102)] // the thickness is cut in half
    [InlineData(12, -130, 90, 530, 102)] // the last byte that is read is there
    public void A_short_post_table_gets_the_default_underline(
        int length, int underlineTop, int underlineThickness, int strikeoutTop, int strikeoutThickness)
    {
        var font = TestFonts.Bytes(DejaVu);
        SetLength(font, "post", length);

        Assert.Equal(new FontLineMetrics(underlineTop, underlineThickness, strikeoutTop, strikeoutThickness), Read(font));
    }

    [Theory]
    [InlineData(0, 614, 102)]
    [InlineData(29, 614, 102)] // the position is cut in half
    [InlineData(30, 530, 102)]
    public void A_short_OS2_table_gets_the_default_strikeout(int length, int strikeoutTop, int strikeoutThickness)
    {
        var font = TestFonts.Bytes(DejaVu);
        SetLength(font, "OS/2", length);

        Assert.Equal(new FontLineMetrics(-130, 90, strikeoutTop, strikeoutThickness), Read(font));
    }

    [Fact]
    public void Version_0_of_the_OS2_table_has_the_strikeout_too()
    {
        var font = TestFonts.Bytes(DejaVu);
        SetValue(font, "OS/2", 0, 0);
        SetLength(font, "OS/2", 78);

        Assert.Equal(new FontLineMetrics(-130, 90, 530, 102), Read(font));
    }

    // A thickness from 1 unit to 0.2 em and a position from -1 em to 1 em are used. Otherwise both values of the line are the defaults,
    // and the other line is not touched. The font has 1000 units per em.
    [Theory]
    [InlineData(-120, 0, false)]
    [InlineData(-120, -40, false)]
    [InlineData(-120, short.MinValue, false)]
    [InlineData(-120, 1, true)]
    [InlineData(-120, 200, true)]
    [InlineData(-120, 201, false)]
    [InlineData(-1000, 40, true)]
    [InlineData(-1001, 40, false)]
    [InlineData(1000, 40, true)]
    [InlineData(1001, 40, false)]
    [InlineData(short.MinValue, 40, false)]
    [InlineData(0, 40, true)]
    public void An_implausible_underline_is_replaced_by_the_default(int position, int thickness, bool used)
    {
        var font = TestFonts.Bytes(Regular);
        SetValue(font, "post", PostPosition, position);
        SetValue(font, "post", PostThickness, thickness);

        var (top, height) = used ? (position, thickness) : (-75, 50);
        Assert.Equal(new FontLineMetrics(top, height, 322, 50), Read(font));
    }

    [Theory]
    [InlineData(280, 0, false)]
    [InlineData(280, -40, false)]
    [InlineData(280, 1, true)]
    [InlineData(280, 200, true)]
    [InlineData(280, 201, false)]
    [InlineData(1000, 40, true)]
    [InlineData(1001, 40, false)]
    [InlineData(-1000, 40, true)]
    [InlineData(-1001, 40, false)]
    [InlineData(short.MinValue, 40, false)]
    public void An_implausible_strikeout_is_replaced_by_the_default(int position, int thickness, bool used)
    {
        var font = TestFonts.Bytes(Regular);
        SetValue(font, "OS/2", Os2Position, position);
        SetValue(font, "OS/2", Os2Thickness, thickness);

        var (top, height) = used ? (position, thickness) : (300, 50);
        Assert.Equal(new FontLineMetrics(-100, 50, top, height), Read(font));
    }

    // 0.05, 0.075 and 0.30 of 2048 are 102.4, 153.6 and 614.4: each is rounded to the nearest unit.
    [Fact]
    public void Defaults_are_in_proportion_to_the_units_per_em()
    {
        var font = TestFonts.Bytes(DejaVu);
        SetValue(font, "post", PostThickness, 0);
        SetValue(font, "OS/2", Os2Thickness, 0);

        Assert.Equal(new FontLineMetrics(-154, 102, 614, 102), Read(font));
    }

    [Fact]
    public void A_face_is_read_once_even_from_several_threads()
    {
        using var face = TestFonts.Latin();
        var results = new FontLineMetrics[64];

        Parallel.For(0, results.Length, i => results[i] = FontLineMetrics.Read(face));

        Assert.All(results, metrics => Assert.Same(results[0], metrics));
        Assert.Same(results[0], FontLineMetrics.Read(face));
    }

    [Fact]
    public void A_disposed_face_is_refused_even_after_it_has_been_read()
    {
        var read = TestFonts.Latin();
        var unread = TestFonts.Latin();
        FontLineMetrics.Read(read);
        read.Dispose();
        unread.Dispose();

        Assert.Throws<ObjectDisposedException>(() => FontLineMetrics.Read(read));
        Assert.Throws<ObjectDisposedException>(() => FontLineMetrics.Read(unread));
    }

    [Fact]
    public void A_face_of_a_disposed_collection_is_refused()
    {
        var fonts = TestFonts.LatinOnlyCollection();
        var face = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;
        FontLineMetrics.Read(face);
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => FontLineMetrics.Read(face));
    }

    [Fact]
    public void A_null_face_is_refused() => Assert.Throws<ArgumentNullException>(() => FontLineMetrics.Read(null!));

    private static FontLineMetrics Read(byte[] font)
    {
        using var face = FontFace.Load(font);
        return FontLineMetrics.Read(face);
    }

    /// <summary>Gives a table another tag, so that the font has no table of the old one. The new tag keeps the directory sorted.</summary>
    private static void Rename(byte[] font, string tag, string newTag) =>
        Encoding.ASCII.GetBytes(newTag).CopyTo(font, TestFonts.DirectoryRecord(font, tag));

    private static void SetLength(byte[] font, string tag, int length) =>
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(TestFonts.DirectoryRecord(font, tag) + 12), (uint)length);

    private static void SetValue(byte[] font, string tag, int offset, int value) =>
        BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(TestFonts.TableRange(font, tag).Offset + offset), checked((short)value));
}
