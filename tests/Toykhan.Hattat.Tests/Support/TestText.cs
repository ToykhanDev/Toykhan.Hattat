namespace Toykhan.Hattat.Tests.Support;

/// <summary>Invented sample texts shared by the gate tests.</summary>
internal static class TestText
{
    public const string Turkish = "Türkçe İstanbul şğüöçı ĞÜŞİÖÇ 24.300 kg";
    public const string ArabicNoLigature = "شركة النور للتجارة";
    public const string ArabicLamAlef = "بيان الشحنة ميناء جدة الإسلامي";
    public const string Chinese = "中文货物舱单上海港";

    /// <summary>Latin, Arabic and Latin with digits, as one string in logical order (32 UTF-16 code units).</summary>
    public const string MixedParagraph = "Consignee شركة النور Trading 123";

    /// <summary>An Arabic paragraph with a number in it (29 UTF-16 code units).</summary>
    public const string RtlParagraph = "رقم الحاوية 4821 في ميناء جدة";

    /// <summary>One word of 62 Latin letters and digits that has no break opportunity at all (62 UTF-16 code units).</summary>
    public const string LongToken = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>
    /// Chinese text that ends in an ideographic full stop (18 UTF-16 code units). Only characters that the test CJK font
    /// (<c>HattatTestCJK-Regular.otf</c>) has a glyph for, so that it is shaped with real glyphs: the font is a small subset.
    /// </summary>
    public const string CjkParagraph = "上海港货物舱单，中文货物舱单上海港。";

    public static readonly string[] MixedPieces = { "Consignee ", "شركة النور", " Trading 123" };
}
