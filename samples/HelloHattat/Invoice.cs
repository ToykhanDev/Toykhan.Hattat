using Toykhan.Hattat;

namespace HelloHattat;

// The invoice of a bookshop. The texts are invented. So are the shop, the customer, the addresses and the figures. The tests of the library
// compile this file too and lock what it draws, so it reads nothing of the clock and nothing of the culture of the machine.
internal static class Invoice
{
    public const string WebAddress = "https://bookshop.example/orders/481";

    private const string Family = "Noto Sans";

    private static readonly Color Ink = Color.FromHex("#1F3A5F");

    // The fonts are those that the tests of the library use; an application supplies its own. The caller disposes the collection.
    public static FontCollection Fonts(string fontFolder)
    {
        var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf"));
        fonts.SetFallback(Family, "Noto Sans Arabic");
        return fonts;
    }

    public static Document Build(FontCollection fonts, string logoPath)
    {
        var document = new Document(new DocumentOptions
        {
            Fonts = fonts,
            Title = "Invoice 481",
            Author = "The Quiet Shelf Bookshop",
            Subject = "Books ordered by A. Reader",
            Keywords = "invoice, books, order 481",
            Creator = "HelloHattat",
            // A fixed moment, so that the same program always makes the same file.
            Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
        });
        var page = document.AddPage(PageSize.A4, Length.Mm(20));
        var regular = new TextStyle { FontFamily = Family, Size = 11 };
        var bold = regular with { Weight = 700 };

        using (var stream = File.OpenRead(logoPath))
        {
            page.AddImage(new ImageBox { Width = Length.Mm(36), Height = Length.Mm(18), Image = DocumentImage.LoadSvg(stream) });
        }

        page.AddText(new TextBox
        {
            X = Length.Mm(80),
            Width = page.ContentWidth - Length.Mm(80),
            Align = TextAlign.End,
            Text = "The Quiet Shelf Bookshop\n12 Inkwell Lane, Bookford\norders@bookshop.example",
            Style = regular,
        });

        var title = page.AddText(new TextBox
        {
            Y = Length.Mm(26),
            Width = page.ContentWidth,
            Text = "Invoice 481",
            Style = bold with { Size = 24, Color = Ink, Underline = true },
        });
        var y = Length.Mm(26) + title.Height + Length.Mm(3);
        y += page.AddText(new TextBox
        {
            Y = y,
            Width = page.ContentWidth,
            Text = "Date: 4 March 2026\nFor: A. Reader, 4 Margin Row, Bookford",
            Style = regular,
        }).Height + Length.Mm(8);

        y = Row(page, fonts, y, bold, "Title", "Qty", "Price", "Amount");
        page.AddLine(Length.Zero, y, page.ContentWidth, y, Length.Mm(0.4), Ink, LinePattern.Dashed);
        y += Length.Mm(2);
        y = Row(page, fonts, y, regular, "Atlas of Quiet Harbours", "1", "24.00", "24.00");
        y = Row(page, fonts, y, regular, "Bread and Binding", "2", "9.25", "18.50");
        y = Row(page, fonts, y, regular, "مكتبة الخطاط", "1", "12.00", "12.00");
        y += Length.Mm(1);
        page.AddLine(Length.Zero, y, page.ContentWidth, y, Length.Mm(0.4), Ink, LinePattern.Dashed);
        y = Row(page, fonts, y + Length.Mm(2), bold, "Total", "4", string.Empty, "54.50") + Length.Mm(8);

        y += page.AddText(new TextBox
        {
            Y = y,
            Width = page.ContentWidth,
            Text = "Text in one box may hold several scripts: English, Turkish (İğne, ışık) and Arabic (مكتبة الخطاط).",
            Style = regular,
        }).Height + Length.Mm(4);

        var address = page.AddText(new TextBox
        {
            Y = y,
            Width = page.ContentWidth,
            Text = WebAddress,
            Style = regular with { Color = Ink, Underline = true },
        });
        page.AddLink(new LinkArea { Y = y, Width = address.Width, Height = address.Height, Uri = WebAddress });

        return document;
    }

    // One row of the table: a title, and three numbers that end in their columns, all on the baseline of the title, which may be in a font with other
    // measures than theirs. It gives the place of the next row.
    private static Length Row(Page page, FontCollection fonts, Length y, TextStyle style, string title, string quantity, string price, string amount)
    {
        var first = page.AddText(new TextBox
        {
            Y = y,
            Width = Length.Mm(95),
            Align = TextAlign.Left,
            Text = title,
            Style = style,
        });
        var baseline = y + first.Lines[0].Baseline;
        var bottom = y + first.Height;
        foreach (var (x, width, text) in new[] { (100, 18, quantity), (120, 22, price), (146, 24, amount) })
        {
            if (text.Length > 0)
            {
                var top = baseline - TextLayout.Create(text, style, fonts).Lines[0].Baseline;
                var cell = page.AddText(new TextBox
                {
                    X = Length.Mm(x), Y = top, Width = Length.Mm(width), Align = TextAlign.Right, Text = text, Style = style,
                });
                bottom = top + cell.Height > bottom ? top + cell.Height : bottom;
            }
        }

        return bottom + Length.Mm(1.5);
    }
}
