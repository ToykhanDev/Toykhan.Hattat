using SkiaSharp;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>What the PDF and the page image have of underlined and struck through text.</summary>
public class TextDecorationOutputTests
{
    private const double Size = 40;

    private static readonly TextStyle Plain = new() { FontFamily = TestCollections.LatinFamily, Size = Size };

    private static Document Written(FontCollection fonts, string text, TextStyle style)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(PageSize.A4, Length.Zero).AddText(new TextBox { Width = Length.Pt(400), Text = text, Style = style });
        return document;
    }

    private static byte[] Pdf(Document document)
    {
        using var stream = new MemoryStream();
        document.SavePdf(stream);
        return stream.ToArray();
    }

    [Theory]
    [InlineData("The second shelf of the bookshop holds the new paperbacks of the order")]
    [InlineData("رقم الطلبية 4821 في مكتبة حرة")]
    [InlineData("Paperback كتاب النثر Reading 123")]
    public void The_text_of_the_pdf_is_the_same_with_the_lines(string text)
    {
        using var fonts = TestFonts.Collection();

        var plain = Pdf(Written(fonts, text, Plain));
        var decorated = Pdf(Written(fonts, text, Plain with { Underline = true, Strikethrough = true }));

        var expected = LogicalTextReader.ReadLines(plain);
        Assert.NotEmpty(expected);
        OrdinalAssert.Equal(expected, LogicalTextReader.ReadLines(decorated));
    }

    [Fact]
    public void The_pdf_has_the_lines_as_filled_paths()
    {
        using var fonts = TestFonts.Collection();

        using var plain = PdfDocument.Open(Pdf(Written(fonts, "Shelf", Plain)));
        using var decorated = PdfDocument.Open(Pdf(Written(fonts, "Shelf", Plain with { Underline = true, Strikethrough = true })));

        Assert.DoesNotContain(plain.GetPage(1).Paths, path => path.IsFilled && !path.IsClipping);
        Assert.Equal(2, decorated.GetPage(1).Paths.Count(path => path.IsFilled && !path.IsClipping));
    }

    [Fact]
    public void The_page_image_has_the_lines_where_the_text_has_a_space()
    {
        using var fonts = TestFonts.Collection();
        var style = Plain with { Underline = true, Strikethrough = true };
        var layout = TextLayout.Create("a    b", style, fonts);
        var line = layout.Lines[0];

        using var plain = SKBitmap.Decode(Written(fonts, "a    b", Plain).RenderPage(0, 72));
        using var decorated = SKBitmap.Decode(Written(fonts, "a    b", style).RenderPage(0, 72));

        // A pixel is a point. At 40 pt the underline of Noto Sans is from 4 to 6 pt under the baseline, the strikeout from 12.88 to 10.88 pt
        // above it, and the middle of the line is a space.
        var x = (int)(line.Width.Points / 2);
        var under = (int)(line.Baseline.Points + 5);
        var through = (int)(line.Baseline.Points - 11.88);
        Assert.True(Dark(decorated, x, under), "no underline");
        Assert.True(Dark(decorated, x, through), "no strikeout");
        Assert.False(Dark(plain, x, under));
        Assert.False(Dark(plain, x, through));
        Assert.False(Dark(decorated, x, (int)(line.Baseline.Points + 8)));
        Assert.False(Dark(decorated, x, (int)(line.Baseline.Points - 6)));

        static bool Dark(SKBitmap bitmap, int column, int row) => bitmap.GetPixel(column, row).Red < 128;
    }
}
