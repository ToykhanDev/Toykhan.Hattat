using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>First gate, criterion 2 (font side): subsets keep glyph ids so shaped runs stay valid.</summary>
public class FontSubsetterTests
{
    [Fact]
    public void Subset_is_much_smaller_than_the_original()
    {
        using var face = TestFonts.Latin();
        var subset = FontSubsetter.Subset(face, TestFonts.GlyphIds(face, TestText.Turkish));
        Assert.True(subset.Length < face.Data.Length / 4, $"{subset.Length} vs {face.Data.Length}");
    }

    [Fact]
    public void Subset_keeps_glyph_ids_and_advances()
    {
        using var face = TestFonts.Latin();
        var ids = TestFonts.GlyphIds(face, TestText.Turkish);
        using var sub = FontFace.Load(FontSubsetter.Subset(face, ids));
        foreach (var id in ids)
        {
            Assert.Equal(face.HbFont.GetHorizontalGlyphAdvance(id), sub.HbFont.GetHorizontalGlyphAdvance(id));
        }

        Assert.True(sub.GlyphCount > ids.Max());
    }

    [Fact]
    public void Empty_glyph_set_still_yields_a_loadable_font()
    {
        using var face = TestFonts.Latin();
        using var sub = FontFace.Load(FontSubsetter.Subset(face, Array.Empty<ushort>()));
        Assert.True(sub.GlyphCount >= 1);
    }

    [Fact]
    public void Glyph_id_beyond_the_font_is_ignored()
    {
        using var face = TestFonts.Latin();
        var subset = FontSubsetter.Subset(face, new ushort[] { 1, 65535 });
        using var sub = FontFace.Load(subset);
        Assert.True(sub.GlyphCount >= 2);
    }

    [Fact]
    public void Works_for_cff_font()
    {
        using var face = TestFonts.Cjk();
        using var sub = FontFace.Load(FontSubsetter.Subset(face, TestFonts.GlyphIds(face, TestText.Chinese)));
        Assert.False(sub.HasTrueTypeOutlines);
    }

    [Fact]
    public void Disposed_face_is_rejected()
    {
        var face = TestFonts.Latin();
        face.Dispose();
        Assert.Throws<ObjectDisposedException>(() => FontSubsetter.Subset(face, new ushort[] { 1 }));
    }

    [Fact]
    public void Can_run_from_many_threads()
    {
        using var face = TestFonts.Latin();
        var ids = TestFonts.GlyphIds(face, TestText.Turkish);
        var expected = FontSubsetter.Subset(face, ids);
        Parallel.For(0, 64, _ => Assert.Equal(expected, FontSubsetter.Subset(face, ids)));
    }
}
