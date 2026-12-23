namespace Toykhan.Hattat.Tests.Support;

/// <summary>Invented sample texts shared by the gate tests.</summary>
internal static class TestText
{
    /// <summary>
    /// Turkish with the dotted capital I (twice), the dotless i, the g with a breve, the s with a cedilla, the umlauts and the c with a cedilla, and a number with a dot and a unit
    /// (39 UTF-16 code units, five spaces).
    /// </summary>
    public const string Turkish = "Türkçe İnceleme şğüöçı ĞÜŞİÖÇ 24.300 sf";

    /// <summary>
    /// Arabic with no lam-alef pair, so that DejaVu Sans draws one glyph for each letter (Noto Sans Arabic draws some letters with separate glyphs for their dots), and with a noon, whose
    /// dot is the mark of a letter that the image tests take away (see ImageOutputTests).
    /// </summary>
    public const string ArabicNoLigature = "كتاب النثر للقراءة";

    /// <summary>
    /// Arabic with two lam-alef pairs, a lam and an alef and a lam and an alef with a hamza below: DejaVu Sans has a ligature glyph for each of them, and Noto Sans Arabic draws each
    /// as separate glyphs. The tests of the ellipsizer compare its cuts of this text with the longest cut that fits at every width, and the ellipsizer may miss a longer cut that fits
    /// beyond one that does not (see "How the cut is found" in its remarks): a text in which that happens fails them though nothing is wrong, and this one is a text in which it does not.
    /// </summary>
    public const string ArabicLamAlef = "قائمة الإصدارات الكلاسيكية في المكتبة";

    /// <summary>
    /// Nine ideographs (9 UTF-16 code units), each one that the test CJK font (<c>HattatTestCJK-Regular.otf</c>) has a glyph for: the font is a small subset, and the tests may draw five of its ideographs. The
    /// five are all in it, and no two that are side by side are the same (see GoldenSamplesTests).
    /// </summary>
    public const string Chinese = "中文物单上中文物单";

    /// <summary>Latin, Arabic and Latin with digits, as one string in logical order (32 UTF-16 code units).</summary>
    public const string MixedParagraph = "Paperback كتاب النثر Reading 123";

    /// <summary>An Arabic paragraph with a number in it (29 UTF-16 code units).</summary>
    public const string RtlParagraph = "رقم الطلبية 4821 في مكتبة حرة";

    /// <summary>One word of 62 Latin letters and digits that has no break opportunity at all (62 UTF-16 code units).</summary>
    public const string LongToken = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>
    /// Chinese text that ends in an ideographic full stop (18 UTF-16 code units): seven ideographs, a fullwidth comma, nine ideographs and the full stop. Only characters that the test CJK font
    /// (<c>HattatTestCJK-Regular.otf</c>) has a glyph for, so that it is shaped with real glyphs: the font is a small subset. It uses all five ideographs that the tests may draw, and no two that are
    /// side by side are the same (see GoldenSamplesTests).
    /// </summary>
    public const string CjkParagraph = "中文物单上中文，中文物单上中文物单。";

    public static readonly string[] MixedPieces = { "Paperback ", "كتاب النثر", " Reading 123" };
}
