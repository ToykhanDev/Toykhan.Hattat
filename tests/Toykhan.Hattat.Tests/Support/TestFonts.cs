using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>The fonts under assets/fonts. Callers dispose the faces they ask for.</summary>
internal static class TestFonts
{
    public static FontFace Latin() => FontFace.Load(Bytes("NotoSans-Regular.ttf"));

    public static FontFace Arabic() => FontFace.Load(Bytes("NotoSansArabic-Regular.ttf"));

    public static FontFace Cjk() => FontFace.Load(Bytes("HattatTestCJK-Regular.otf"));

    public static byte[] Bytes(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", "fonts", fileName));
}
