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

    public static readonly string[] MixedPieces = { "Consignee ", "شركة النور", " Trading 123" };
}
