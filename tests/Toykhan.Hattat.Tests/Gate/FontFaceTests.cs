using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Gate;

public class FontFaceTests
{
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
}
