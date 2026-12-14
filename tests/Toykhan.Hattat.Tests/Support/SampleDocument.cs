namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The invented document that the golden files of the document tests use: two pages. The first is A4 landscape with a 10 mm
/// margin: a title in bold, a navy line under it, a light grey rectangle, one text box for each of four languages, a box with
/// text of both directions (44 mm wide, at most four lines), a right-aligned box of Arabic with a number in it, and a box that is
/// cut with an ellipsis. The second is A5 portrait with one box. Boxes lie one under the other, so that no two lines of text have
/// the same baseline, and nothing lies on the grey rectangle (which stands where there is no text).
/// </summary>
internal static class SampleDocument
{
    /// <summary>The colour of the line under the title.</summary>
    public static readonly Color Navy = Color.FromHex("#1F3A5F");

    /// <summary>The fill of the grey rectangle.</summary>
    public static readonly Color LightGrey = Color.FromHex("#F2F2F2");

    /// <summary>The text of the box that is cut: it needs more than two lines of 50 mm.</summary>
    public const string LongEnglish = "The container left Mersin Port on the morning tide and reached the quay by the afternoon";

    public const string English = "Container TEST 481 loaded at Mersin Port, 24.300 kg";

    public const string PageTwo = "The second page holds one box of text. It is centred in a width of 100 mm and wraps over a few lines.";

    /// <summary>Builds the document. The collection must be that of <see cref="TestFonts.Collection"/> (or have the same fonts).</summary>
    public static Document Build(FontCollection fonts)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4.Landscape(), Length.Mm(10));

        page.AddText(new TextBox
        {
            X = Length.Zero,
            Y = Length.Zero,
            Width = Length.Mm(277),
            Text = "Cargo manifest, sample",
            Style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 17, Weight = 700, Color = Navy },
        });
        page.AddLine(Length.Zero, Length.Mm(10), Length.Mm(277), Length.Mm(10), Length.Mm(0.6), Navy);
        page.AddRectangle(new Rectangle
        {
            X = Length.Mm(130),
            Y = Length.Mm(14),
            Width = Length.Mm(147),
            Height = Length.Mm(40),
            Fill = LightGrey,
            Stroke = Color.FromHex("#B8B8B8"),
            StrokeWidth = Length.Mm(0.3),
        });

        Box(page, 14, 120, English, TestCollections.LatinFamily);
        Box(page, 24, 120, TestText.Turkish, TestCollections.LatinFamily);
        Box(page, 34, 120, TestText.ArabicNoLigature, TestCollections.ArabicFamily);
        Box(page, 44, 120, TestText.Chinese, TestCollections.CjkFamily);

        Box(page, 60, 44, TestText.MixedParagraph, TestCollections.LatinFamily, maxLines: 4);
        Box(page, 90, 100, TestText.RtlParagraph, TestCollections.ArabicFamily, align: TextAlign.Right);

        // A height of 12 mm holds two lines of 12 pt text (a line of Noto Sans is about 16.3 pt high, 12 mm is 34 pt).
        page.AddText(new TextBox
        {
            X = Length.Zero,
            Y = Length.Mm(110),
            Width = Length.Mm(50),
            Height = Length.Mm(12),
            Text = LongEnglish,
            Style = Style(TestCollections.LatinFamily),
        });

        var second = document.AddPage(PageSize.A5, Length.Mm(12));
        second.AddText(new TextBox
        {
            X = Length.Mm(12),
            Y = Length.Mm(10),
            Width = Length.Mm(100),
            Text = PageTwo,
            Style = Style(TestCollections.LatinFamily),
            Align = TextAlign.Center,
        });

        return document;
    }

    private static TextStyle Style(string family) => new() { FontFamily = family, Size = 12 };

    private static void Box(Page page, double yMm, double widthMm, string text, string family, int? maxLines = null, TextAlign align = TextAlign.Start) =>
        page.AddText(new TextBox
        {
            Y = Length.Mm(yMm),
            Width = Length.Mm(widthMm),
            Text = text,
            Style = Style(family),
            MaxLines = maxLines,
            Align = align,
        });
}
