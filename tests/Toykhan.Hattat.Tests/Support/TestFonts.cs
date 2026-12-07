using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>The fonts under assets/fonts. Callers dispose the faces they ask for.</summary>
internal static class TestFonts
{
    public static FontFace Latin() => FontFace.Load(Bytes("NotoSans-Regular.ttf"));

    public static FontFace Arabic() => FontFace.Load(Bytes("NotoSansArabic-Regular.ttf"));

    /// <summary>A font whose Arabic has true lam-alef ligature glyphs: two letters, one glyph.</summary>
    public static FontFace ArabicLigature() => FontFace.Load(Bytes("DejaVuSans.ttf"));

    public static FontFace Cjk() => FontFace.Load(Bytes("HattatTestCJK-Regular.otf"));

    public static byte[] Bytes(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", "fonts", fileName));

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
}
