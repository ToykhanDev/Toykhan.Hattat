namespace Toykhan.Hattat.Tests.Support;

/// <summary>Invented sample texts shared by the gate tests.</summary>
internal static class TestText
{
    public const string Turkish = "Türkçe İstanbul şğüöçı ĞÜŞİÖÇ 24.300 kg";
    public const string ArabicNoLigature = "شركة النور للتجارة";
    public const string ArabicLamAlef = "بيان الشحنة ميناء جدة الإسلامي";
    public const string Chinese = "中文货物舱单上海港";
    public static readonly string[] MixedPieces = { "Consignee ", "شركة النور", " Trading 123" };
}
