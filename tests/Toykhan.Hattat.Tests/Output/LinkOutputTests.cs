using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>Links put on a page with <see cref="Page.AddLink"/>: what the list, the PDF file and the page image have of them.</summary>
public class LinkOutputTests
{
    private static Page Page(out Document document)
    {
        document = new Document(new DocumentOptions { Fonts = new FontCollection() });
        return document.AddPage(PageSize.A4, Length.Pt(20));
    }

    private static LinkArea Area(string uri = "https://example.com/books") =>
        new() { X = Length.Pt(10), Y = Length.Pt(30), Width = Length.Pt(100), Height = Length.Pt(15), Uri = uri };

    [Fact]
    public void A_link_is_an_item_of_the_page_in_the_order_it_was_added_with_the_margin_and_the_ascii_address()
    {
        var page = Page(out _);
        page.AddRectangle(new Rectangle { Width = Length.Pt(5), Height = Length.Pt(5), Fill = Color.Black });
        page.AddLink(Area("https://kitap\U000000E7\U00000131.example/\U000000E7"));
        page.AddLink(Area() with { X = Length.Zero });
        page.AddRectangle(new Rectangle { Width = Length.Pt(5), Height = Length.Pt(5), Fill = Color.Black });

        var items = page.BuildDisplayList().Items;

        Assert.Equal(4, items.Count);
        Assert.IsType<RectItem>(items[0]);
        Assert.Equal(new LinkItem(30 * 64, 50 * 64, 100 * 64, 15 * 64, "https://xn--kitap-2ra23c.example/%C3%A7"), items[1]);
        Assert.Equal(new LinkItem(20 * 64, 50 * 64, 100 * 64, 15 * 64, "https://example.com/books"), items[2]);
        Assert.IsType<RectItem>(items[3]);
    }

    [Fact]
    public void A_side_that_rounds_to_nothing_is_one_64th_of_a_point()
    {
        var page = Page(out _);
        page.AddLink(Area() with { Width = Length.Pt(0.001), Height = Length.Pt(0.0001) });

        var link = Assert.IsType<LinkItem>(Assert.Single(page.BuildDisplayList().Items));

        Assert.Equal((1, 1), (link.WidthFixed, link.HeightFixed));
    }

    [Theory]
    [InlineData(0.0, 10.0)]
    [InlineData(10.0, 0.0)]
    [InlineData(-1.0, 10.0)]
    [InlineData(10.0, -1.0)]
    public void A_side_that_is_not_above_zero_is_refused_and_nothing_is_added(double width, double height)
    {
        var page = Page(out var document);

        var area = Area() with { Width = Length.Pt(width), Height = Length.Pt(height) };
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => page.AddLink(area));

        Assert.Equal("area", error.ParamName);
        Assert.Empty(page.BuildDisplayList().Items);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void An_address_that_is_refused_adds_nothing()
    {
        var page = Page(out var document);

        Assert.Equal("area", Assert.Throws<ArgumentException>(() => page.AddLink(Area("javascript:alert(1)"))).ParamName);
        Assert.Equal("area", Assert.Throws<ArgumentNullException>(() => page.AddLink(Area(null!))).ParamName);
        Assert.Equal("area", Assert.Throws<ArgumentNullException>(() => page.AddLink(null!)).ParamName);
        Assert.Empty(page.BuildDisplayList().Items);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public async Task The_pdf_has_the_area_and_the_address()
    {
        var page = Page(out var document);
        page.AddLink(Area("https://kitap\U000000E7\U00000131.example/raf?q=\U0000015F"));
        page.AddLink(Area("mailto:orders@example.com") with { Y = Length.Pt(100) });
        using var whole = new MemoryStream();
        document.SavePdf(whole);
        using var paged = new MemoryStream();
        await document.SavePdfAsync(paged);

        foreach (var pdf in new[] { whole.ToArray(), paged.ToArray() })
        {
            using var read = PdfDocument.Open(pdf);
            var links = read.GetPage(1).GetHyperlinks().OrderByDescending(link => link.Bounds.Bottom).ToArray();

            OrdinalAssert.Equal(["https://xn--kitap-2ra23c.example/raf?q=%C5%9F", "mailto:orders@example.com"], links.Select(link => link.Uri));

            // The area of the link is from 30 to 130 pt from the left and from 50 to 65 pt from the top of the page (margin 20 pt).
            var height = read.GetPage(1).Height;
            var bounds = links[0].Bounds;
            Assert.Equal(30, bounds.Left, 0.01);
            Assert.Equal(130, bounds.Right, 0.01);
            Assert.Equal(height - 65, bounds.Bottom, 0.01);
            Assert.Equal(height - 50, bounds.Top, 0.01);
        }
    }

    [Fact]
    public void A_link_changes_nothing_in_the_page_image()
    {
        var with = Page(out var linked);
        with.AddLink(Area());
        Page(out var plain);

        Assert.Equal(plain.RenderPage(0, 72), linked.RenderPage(0, 72));
    }
}
