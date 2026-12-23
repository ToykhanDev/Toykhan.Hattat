namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// A part of the sample document: where it is on its page, in points from the top left corner of the page (the margin is in it).
/// A box of text has its layout; a shape has none.
/// </summary>
internal sealed record SampleRegion(int Page, string Name, double X, double Y, double Width, double Height, TextLayout? Layout)
{
    /// <summary>The rectangle of the image of its page, in pixels at the dpi, that the part is compared in: 2 pixels more on each side.</summary>
    public (int X, int Y, int Width, int Height) Pixels(double dpi)
    {
        var scale = dpi / 72;
        return (
            (int)Math.Floor(X * scale) - 2,
            (int)Math.Floor(Y * scale) - 2,
            (int)Math.Ceiling(Width * scale) + 4,
            (int)Math.Ceiling(Height * scale) + 4);
    }
}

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

    /// <summary>
    /// The text of the box that is cut: it needs more than two lines of 50 mm, and its second line is so full that the mark does not fit after it, so that the line is cut inside its last word ("Monda" and
    /// the mark). The golden display list and the golden image keep a cut of that kind (see GoldenSamplesTests).
    /// </summary>
    public const string LongEnglish = "The paperback arrived at Book Corner on Monday and was on the shelf by the afternoon";

    public const string English = "Order TEST 481 listed at Book Corner, 24.300 pp";

    /// <summary>The text of the title, which is bold and 17 pt.</summary>
    public const string Title = "Bestseller list, sample";

    public const string PageTwo = "The second page holds one box of text. It is centred in a width of 100 mm and wraps over a few lines.";

    /// <summary>Builds the document. The collection must be that of <see cref="TestFonts.Collection"/> (or have the same fonts).</summary>
    public static Document Build(FontCollection fonts) => BuildWithRegions(fonts).Document;

    /// <summary>
    /// Builds the document, and tells where its parts are: the boxes of text (named after what they hold: "title", "english", "turkish", "arabic",
    /// "chinese", "mixed", "rtl", "ellipsis" and "page-two", with the layout of each) and the shapes ("rule" and "rectangle"). The height of a box is
    /// that of its layout. The text of the title is <see cref="Title"/> unless another is given (a test of the marks of a letter).
    /// </summary>
    public static (Document Document, IReadOnlyList<SampleRegion> Regions) BuildWithRegions(FontCollection fonts, string title = Title)
    {
        var regions = new List<SampleRegion>();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4.Landscape(), Length.Mm(10));
        var margin = Length.Mm(10).Points;

        var titleLayout = page.AddText(new TextBox
        {
            X = Length.Zero,
            Y = Length.Zero,
            Width = Length.Mm(277),
            Text = title,
            Style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 17, Weight = 700, Color = Navy },
        });
        regions.Add(new SampleRegion(0, "title", margin, margin, Length.Mm(277).Points, titleLayout.Height.Points, titleLayout));

        var ruleThickness = Length.Mm(0.6);
        page.AddLine(Length.Zero, Length.Mm(10), Length.Mm(277), Length.Mm(10), ruleThickness, Navy);
        regions.Add(new SampleRegion(0, "rule", margin, margin + Length.Mm(10).Points - (ruleThickness.Points / 2), Length.Mm(277).Points, ruleThickness.Points, null));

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
        regions.Add(new SampleRegion(0, "rectangle", margin + Length.Mm(130).Points, margin + Length.Mm(14).Points, Length.Mm(147).Points, Length.Mm(40).Points, null));

        Box(page, regions, "english", 14, 120, English, TestCollections.LatinFamily);
        Box(page, regions, "turkish", 24, 120, TestText.Turkish, TestCollections.LatinFamily);
        Box(page, regions, "arabic", 34, 120, TestText.ArabicNoLigature, TestCollections.ArabicFamily);
        Box(page, regions, "chinese", 44, 120, TestText.Chinese, TestCollections.CjkFamily);

        Box(page, regions, "mixed", 60, 44, TestText.MixedParagraph, TestCollections.LatinFamily, maxLines: 4);
        Box(page, regions, "rtl", 90, 100, TestText.RtlParagraph, TestCollections.ArabicFamily, align: TextAlign.Right);

        // A height of 12 mm holds two lines of 12 pt text (a line of Noto Sans is about 16.3 pt high, 12 mm is 34 pt).
        var cut = page.AddText(new TextBox
        {
            X = Length.Zero,
            Y = Length.Mm(110),
            Width = Length.Mm(50),
            Height = Length.Mm(12),
            Text = LongEnglish,
            Style = Style(TestCollections.LatinFamily),
        });
        regions.Add(new SampleRegion(0, "ellipsis", margin, margin + Length.Mm(110).Points, Length.Mm(50).Points, cut.Height.Points, cut));

        var second = document.AddPage(PageSize.A5, Length.Mm(12));
        var secondBox = second.AddText(new TextBox
        {
            X = Length.Mm(12),
            Y = Length.Mm(10),
            Width = Length.Mm(100),
            Text = PageTwo,
            Style = Style(TestCollections.LatinFamily),
            Align = TextAlign.Center,
        });
        regions.Add(new SampleRegion(1, "page-two", Length.Mm(12).Points + Length.Mm(12).Points, Length.Mm(12).Points + Length.Mm(10).Points, Length.Mm(100).Points, secondBox.Height.Points, secondBox));

        return (document, regions);
    }

    private static TextStyle Style(string family) => new() { FontFamily = family, Size = 12 };

    private static void Box(Page page, List<SampleRegion> regions, string name, double yMm, double widthMm, string text, string family, int? maxLines = null, TextAlign align = TextAlign.Start)
    {
        var layout = page.AddText(new TextBox
        {
            Y = Length.Mm(yMm),
            Width = Length.Mm(widthMm),
            Text = text,
            Style = Style(family),
            MaxLines = maxLines,
            Align = align,
        });
        var margin = Length.Mm(10).Points;
        regions.Add(new SampleRegion(0, name, margin, margin + Length.Mm(yMm).Points, Length.Mm(widthMm).Points, layout.Height.Points, layout));
    }
}
