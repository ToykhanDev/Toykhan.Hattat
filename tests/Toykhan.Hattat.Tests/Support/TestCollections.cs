namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Font collections of the test fonts, made the way an application makes them, with the fallback chains that the text
/// layout tests use. The caller disposes the collection.
/// </summary>
internal static class TestCollections
{
    /// <summary>The names the test fonts register under (the family names of their <c>name</c> tables).</summary>
    public const string LatinFamily = "Noto Sans";

    public const string ArabicFamily = "Noto Sans Arabic";

    public const string CjkFamily = "Noto Sans CJK SC";

    /// <summary>The fonts (as files of assets/fonts) in a collection, in the order given; no fallback chain.</summary>
    public static FontCollection Of(params string[] files)
    {
        var fonts = new FontCollection();
        foreach (var file in files)
        {
            fonts.Add(TestFonts.Bytes(file));
        }

        return fonts;
    }

    /// <summary>Noto Sans and Noto Sans Arabic; the fallback chain is Noto Sans, then Noto Sans Arabic.</summary>
    public static FontCollection LatinArabic()
    {
        var fonts = Of("NotoSans-Regular.ttf", "NotoSansArabic-Regular.ttf");
        fonts.SetFallback(LatinFamily, ArabicFamily);
        return fonts;
    }

    /// <summary>Noto Sans, Noto Sans Arabic and the test CJK font; the fallback chain is in that order.</summary>
    public static FontCollection LatinArabicCjk()
    {
        var fonts = Of("NotoSans-Regular.ttf", "NotoSansArabic-Regular.ttf", "HattatTestCJK-Regular.otf");
        fonts.SetFallback(LatinFamily, ArabicFamily, CjkFamily);
        return fonts;
    }
}
