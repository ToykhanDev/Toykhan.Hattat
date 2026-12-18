using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The report of the order forms made from the template and the rows, through every part of the engine (the data side, the layout, the division into
/// pages and the drawing), and read back from what was drawn: how many pages an order has, what each page has on it, and what does not go onto a
/// page that it does not belong on.
/// </summary>
public sealed class AcceptanceLayoutTests
{
    private static readonly string Ellipsis = ((char)0x2026).ToString();

    private static string Money(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);

    private static ReportResult Render(
        FontCollection fonts,
        ReportData data,
        ReportTemplate? template = null,
        BookshopOrder.ImageSet? images = null) =>
        Report.Render(template ?? BookshopOrder.Template(), data, BookshopOrder.Options(fonts, images));

    // ---- one order ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_short_order_has_two_pages()
    {
        using var fonts = TestFonts.Collection();
        var order = BookshopOrder.ShortOrder;

        var result = Render(fonts, BookshopOrder.Short());

        var pages = Drawn.Lists(result);
        Assert.Equal(2, pages.Count);
        Assert.Empty(result.Warnings);

        // The form: a page of its own, with what the customer gave and what the order comes to, and none of the books.
        var form = Drawn.Texts(pages[0]);
        Assert.Contains("Order form", form);
        Assert.Contains(order.Number, form);
        Assert.Contains(order.Customer, form);
        Assert.Contains("2026-03-14", form);
        Assert.Contains("2 Gull Walk", form);
        Assert.Contains(order.Books.Count.ToString(CultureInfo.InvariantCulture), form);
        Assert.Contains(order.Copies.ToString(CultureInfo.InvariantCulture), form);
        Assert.Contains(Money(order.Total), form);
        Assert.DoesNotContain("Books on the order", form);
        Assert.All(order.Books, book => Assert.DoesNotContain(book.Title, form));

        // The list: on the next page, the three books on the shelf, and the note.
        var list = Drawn.Texts(pages[1]);
        Assert.Contains("Books on the order", list);
        Assert.Contains("S1", list);
        Assert.All(order.Books, book => Assert.Contains(book.Title, list));
        Assert.Contains("Packed at desk 2", list);
        Assert.Contains("Handle with care.", list);
        Assert.Contains(Money(order.Total), list);
        Assert.DoesNotContain("Order form", list);
    }

    [Fact]
    public void A_long_order_repeats_the_list_header()
    {
        using var fonts = TestFonts.Collection();
        var order = BookshopOrder.LongOrder;

        var result = Render(fonts, BookshopOrder.Long());

        var pages = Drawn.Lists(result);
        Assert.Equal(3, pages.Count);
        Assert.Empty(result.Warnings);

        var first = Drawn.Texts(pages[1]);
        var second = Drawn.Texts(pages[2]);

        // The header of the list is at the top of both pages of the list, above what comes after it (the header of the page is above it).
        foreach (var page in new[] { first, second })
        {
            Assert.Contains("Books on the order", page);
            Assert.Contains("9", page);
            var firstBook = page.FindIndex(run => order.Books.Any(book => string.Equals(book.Title, run, StringComparison.Ordinal)));
            Assert.True(page.IndexOf("Books on the order") < firstBook);
            Assert.True(page.IndexOf("Harbourside Books") < page.IndexOf("Books on the order"));
        }

        // The list goes as far as the shelves take it: both shelves and seven books on the first page, the last two books and the note on the second.
        Assert.Contains("S1", first);
        Assert.Contains("S2", first);
        Assert.DoesNotContain("S1", second);
        Assert.DoesNotContain("S2", second);
        Assert.All(order.Books.Take(7), book => Assert.Contains(book.Title, first));
        Assert.All(order.Books.Skip(7), book => Assert.Contains(book.Title, second));
        Assert.DoesNotContain("Handle with care.", first);
        Assert.Contains("Handle with care.", second);
        Assert.Contains(Money(order.Total), second);

        // The books are in order of their titles on each shelf, and each is printed once.
        var titles = pages.SelectMany(Drawn.Texts)
            .Where(run => order.Books.Any(book => string.Equals(book.Title, run, StringComparison.Ordinal)))
            .ToList();
        OrdinalAssert.Equal(order.Books.Select(book => book.Title), titles);
    }

    // The header of the list has a background, which is a rectangle under its text, and a line: they are drawn again with it.
    [Fact]
    public void A_header_that_is_printed_again_has_its_background_and_its_line_again()
    {
        using var fonts = TestFonts.Collection();
        var grey = Color.FromHex("#E6E6E6");
        var red = Color.FromHex("#B03A2E");

        var pages = Drawn.Lists(Render(fonts, BookshopOrder.Long()));

        Assert.Equal(1, Drawn.Rectangles(pages[0]).Count(rectangle => rectangle.Fill == grey)); // the total, on the form
        foreach (var page in pages.Skip(1))
        {
            var backgrounds = Drawn.Rectangles(page).Where(rectangle => rectangle.Fill == grey).ToList();
            Assert.Single(backgrounds);
            Assert.Single(Drawn.Lines(page), line => line.Color == red);
        }
    }

    // ---- two orders in one file ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Two_orders_share_no_page_no_total_and_no_picture()
    {
        using var fonts = TestFonts.Collection();
        var images = new BookshopOrder.ImageSet();
        var long_ = BookshopOrder.LongOrder;
        var short_ = BookshopOrder.ShortOrder;

        var result = Render(fonts, BookshopOrder.Both(), images: images);

        var pages = Drawn.Lists(result);
        Assert.Equal(5, pages.Count);
        Assert.Empty(result.Warnings);
        var texts = Drawn.Texts(pages);

        // Each order is on its own pages: the long order on the first three, the short one on the last two.
        for (var page = 0; page < 5; page++)
        {
            var own = page < 3 ? long_ : short_;
            var other = page < 3 ? short_ : long_;
            Assert.Contains(own.Number, texts[page]);
            Assert.DoesNotContain(other.Number, texts[page]);
            Assert.DoesNotContain(other.Customer, texts[page]);
            Assert.All(other.Books, book => Assert.DoesNotContain(book.Title, texts[page]));
        }

        // Each has its own form, its own total and its own count of books and copies.
        Assert.Contains("Order form", texts[0]);
        Assert.Contains("Order form", texts[3]);
        Assert.DoesNotContain("Order form", texts[4]);
        Assert.Contains(Money(long_.Total), texts[0]);
        Assert.Contains(Money(long_.Total), texts[2]);
        Assert.Contains(Money(short_.Total), texts[3]);
        Assert.Contains(Money(short_.Total), texts[4]);
        Assert.DoesNotContain(Money(short_.Total), texts[0].Concat(texts[1]).Concat(texts[2]));
        Assert.DoesNotContain(Money(long_.Total), texts[3].Concat(texts[4]));
        Assert.Contains("9", texts[1]);
        Assert.Contains("9", texts[2]);
        Assert.Contains("3", texts[4]);

        // The note that closes a list is printed once for each, and the list header begins each list on a new page.
        Assert.Equal(1, Drawn.Count(pages.Take(3), "Handle with care."));
        Assert.Equal(1, Drawn.Count(pages.Skip(3), "Handle with care."));
        Assert.Equal(new[] { 0, 1, 1, 0, 1 }, pages.Select(page => Drawn.Count([page], "Books on the order")).ToArray());

        // The pictures: the logo is on the two forms and nowhere else, and each cover is on the page of its own book.
        var logo = images.Find("logo");
        Assert.Equal(new[] { 1, 0, 0, 1, 0 }, pages.Select(page => Drawn.Pictures(page).Count(item => ReferenceEquals(item.Image, logo))).ToArray());
        for (var page = 1; page < 5; page++)
        {
            if (page == 3)
            {
                continue;
            }

            var shown = Drawn.Pictures(pages[page]).Select(item => item.Image).ToList();
            var books = page < 3 ? long_.Books : short_.Books;
            var onPage = books.Where(book => texts[page].Contains(book.Title)).Select(book => images.Find(book.Cover)).ToList();
            Assert.Equal(onPage.Count, shown.Count);
            Assert.All(onPage, image => Assert.Contains(image, shown));
        }
    }

    [Fact]
    public void Page_numbers_know_the_last_page()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, BookshopOrder.Both());

        var texts = Drawn.Texts(Drawn.Lists(result));
        for (var page = 0; page < 5; page++)
        {
            Assert.Contains($"Page {page + 1} of 5", texts[page]);
            Assert.Single(texts[page], run => run.StartsWith("Page ", StringComparison.Ordinal));
        }
    }

    // The header of a page is of the first thing that is on it, and the footer of the last (the rows of the values of a column).
    [Fact]
    public void The_page_header_and_the_page_footer_are_those_of_the_rows_of_the_page()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, BookshopOrder.Both());

        var texts = Drawn.Texts(Drawn.Lists(result));
        var numbers = new[] { "ORD-1001", "ORD-1001", "ORD-1001", "ORD-1002", "ORD-1002" };
        var first = BookshopOrder.LongOrder.Customer;
        var second = BookshopOrder.ShortOrder.Customer;
        var customers = new[] { first, first, first, second, second };
        for (var page = 0; page < 5; page++)
        {
            // The page header is the first text of the page, and the customer in the page footer is the one before its number.
            OrdinalAssert.Equal(["Harbourside Books", numbers[page]], texts[page].Take(2));
            var footer = texts[page].Skip(texts[page].Count - 2).ToList();
            OrdinalAssert.Equal([customers[page], $"Page {page + 1} of 5"], footer);
        }
    }

    // ---- a form that fills the body --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_form_that_fills_the_body_is_one_page_and_prints_the_lines_that_fit()
    {
        using var fonts = TestFonts.Collection();
        var address = string.Join('\n', Enumerable.Range(1, 8).Select(i => $"Address line {i}"));
        var order = BookshopOrder.ShortOrder with { Address = address };

        var result = Render(fonts, BookshopOrder.Data(order));

        // The form is as high as the body, so it is a page and the list is the next: two pages, and no page for what the form could not hold.
        var pages = Drawn.Lists(result);
        Assert.Equal(2, pages.Count);
        var form = Drawn.Texts(pages[0]);
        Assert.All(Enumerable.Range(1, 7), i => Assert.Contains($"Address line {i}", string.Concat(form), StringComparison.Ordinal));
        Assert.DoesNotContain("Address line 8", string.Concat(form), StringComparison.Ordinal);

        // The box of 25 mm holds seven lines of 10 pt: the seventh ends with the mark of the cut, and it is told, with the place of the element.
        Assert.Contains("Address line 7" + Ellipsis, string.Concat(form), StringComparison.Ordinal);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal("Sections[1].Elements[9]", warning.Path);
        Assert.Equal(1, warning.Count);
        Assert.DoesNotContain("Address line", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_with_the_seven_lines_that_the_box_holds_prints_them_all_and_cuts_nothing()
    {
        using var fonts = TestFonts.Collection();
        var address = string.Join('\n', Enumerable.Range(1, 7).Select(i => $"Address line {i}"));
        var order = BookshopOrder.ShortOrder with { Address = address };

        var result = Render(fonts, BookshopOrder.Data(order));

        var form = string.Concat(Drawn.Texts(Drawn.Lists(result)[0]));
        Assert.All(Enumerable.Range(1, 7), i => Assert.Contains($"Address line {i}", form, StringComparison.Ordinal));
        Assert.DoesNotContain(Ellipsis, form, StringComparison.Ordinal);
        Assert.Empty(result.Warnings);
    }

    // ---- the acceptance sample -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_acceptance_sample_makes_five_pages_that_start_where_the_sample_says()
    {
        using var fonts = TestFonts.Collection();
        var options = BookshopOrder.Options(fonts);

        // The division into pages, as the report makes it: the first block of each page that is not a header printed again.
        var plan = ReportRenderer.Plan(AcceptanceSample.Template(), AcceptanceSample.Data(), options, CancellationToken.None);
        var starts = plan.Pages.Select(page => page.Body.First(placed => !placed.Repeated).Block)
            .Select(block => plan.Flow.Body.ToList().FindIndex(other => ReferenceEquals(other, block)))
            .ToArray();
        Assert.Equal(AcceptanceSample.PageStarts.ToArray(), starts);

        // And the drawing of those pages.
        var result = Report.Render(AcceptanceSample.Template(), AcceptanceSample.Data(), options);
        var pages = Drawn.Lists(result);
        Assert.Equal(5, pages.Count);
        Assert.Empty(result.Warnings);
        var texts = Drawn.Texts(pages);

        Assert.Contains("Order form", texts[0]);
        Assert.DoesNotContain("Books on the order", texts[0]);

        Assert.Contains("Books on the order", texts[1]);
        Assert.All(new[] { "Atlas of Quiet Harbours", "Bread and Binding", "Clockwork Orchard" }, title => Assert.Contains(title, texts[1]));
        Assert.DoesNotContain("Dune Light", texts[1]);

        // The header of the list is printed again above the header of the shelf that the page begins with.
        Assert.True(texts[2].IndexOf("Books on the order") < texts[2].IndexOf("S2"));
        Assert.All(new[] { "S2", "S3", "Dune Light", "Ember Letters", "Fathoms", "64.49" }, text => Assert.Contains(text, texts[2]));

        Assert.Contains("Order form", texts[3]);
        Assert.Contains("B-2002", texts[3]);

        Assert.All(new[] { "Books on the order", "S1", "Gardens of Salt", "Harbour Lamps", "20" }, text => Assert.Contains(text, texts[4]));

        // The page footer has the title of the last row of its page and the number of the page.
        var lastTitles = new[] { "Atlas of Quiet Harbours", "Clockwork Orchard", "Fathoms", "Gardens of Salt", "Harbour Lamps" };
        for (var page = 0; page < 5; page++)
        {
            OrdinalAssert.Equal([lastTitles[page], $"{page + 1} / 5"], texts[page].Skip(texts[page].Count - 2));
        }

        // A book with no cover has no picture: seven covers, and the images are those of the keys.
        Assert.Equal(7, pages.Sum(page => Drawn.Pictures(page).Count));
    }

    // ---- a report with no groups, and one with no rows -----------------------------------------------------------------------------

    private static ReportTemplate ListTemplate() => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Mm(10),
        MarginTop = Length.Mm(10),
        MarginRight = Length.Mm(10),
        MarginBottom = Length.Mm(10),
        Sorting = [TemplateSamples.Key("title")],
        Sections =
        [
            TemplateSamples.Section(ReportSectionKind.ReportHeader, 0, 15, TemplateSamples.Static("Stock list", widthMm: 100, heightMm: 8)),
            TemplateSamples.Section(ReportSectionKind.PageHeader, 0, 10, TemplateSamples.Static("Harbourside Books", widthMm: 100, heightMm: 6)),
            TemplateSamples.Section(
                ReportSectionKind.Detail,
                0,
                12,
                TemplateSamples.Column("title", widthMm: 120, heightMm: 6),
                TemplateSamples.Column("price", 130, widthMm: 30, heightMm: 6, format: new ReportFormat { Decimals = 2 })),
            TemplateSamples.Section(
                ReportSectionKind.ReportFooter,
                0,
                10,
                new AggregateElement
                {
                    Function = AggregateFunction.Count,
                    Width = Length.Mm(50),
                    Height = Length.Mm(6),
                    Style = TemplateSamples.Style(),
                },
                new AggregateElement
                {
                    Function = AggregateFunction.Sum,
                    Column = "price",
                    Format = new ReportFormat { Decimals = 2 },
                    X = Length.Mm(60),
                    Width = Length.Mm(50),
                    Height = Length.Mm(6),
                    Style = TemplateSamples.Style(),
                }),
            TemplateSamples.Section(
                ReportSectionKind.PageFooter,
                0,
                10,
                TemplateSamples.Column("title", widthMm: 100, heightMm: 6),
                new PageNumberElement
                {
                    X = Length.Mm(100),
                    Width = Length.Mm(90),
                    Height = Length.Mm(6),
                    Style = TemplateSamples.Style(),
                    Align = TextAlign.Right,
                }),
        ],
    };

    [Fact]
    public void A_template_without_groups_is_a_list()
    {
        using var fonts = TestFonts.Collection();
        const int Rows = 45;

        // The rows are not in order: 17 is a step that visits every place of a list of 45 once.
        var rows = Enumerable.Range(0, Rows).Select(i => (i * 17) % Rows)
            .Select(n => (IReadOnlyList<object?>)[$"Volume {n:D2}", n + 0.5m])
            .ToList();
        var data = new ReportData(["title", "price"], rows);

        var result = Report.Render(ListTemplate(), data, BookshopOrder.Options(fonts));

        // 20 rows go under the report header, 21 on the next page, and the last 4 and the report footer on the third.
        var pages = Drawn.Lists(result);
        Assert.Equal(3, pages.Count);
        Assert.Empty(result.Warnings);
        var texts = Drawn.Texts(pages);
        var volumes = texts.Select(page => page.Where(run => run.StartsWith("Volume ", StringComparison.Ordinal)).ToList()).ToList();

        // The page footer has the title of the last row of its page, and is drawn last: what is before it is the rows of the page, in order.
        var footers = volumes.Select(page => page[^1]).ToArray();
        var titles = volumes.SelectMany(page => page.Take(page.Count - 1)).ToList();
        OrdinalAssert.Equal(Enumerable.Range(0, Rows).Select(n => $"Volume {n:D2}"), titles);
        Assert.Equal(new[] { 20, 21, 4 }, volumes.Select(page => page.Count - 1).ToArray());
        OrdinalAssert.Equal(["Volume 19", "Volume 40", "Volume 44"], footers);

        // The report header is on the first page only, the report footer on the last only, the page header on each.
        Assert.Equal(new[] { 1, 0, 0 }, texts.Select(page => page.Count(run => run == "Stock list")).ToArray());
        Assert.Equal(new[] { 1, 1, 1 }, texts.Select(page => page.Count(run => run == "Harbourside Books")).ToArray());
        Assert.DoesNotContain("45", texts[0].Concat(texts[1]));
        Assert.Contains("45", texts[2]);
        Assert.Contains(Money(Enumerable.Range(0, Rows).Sum(n => n + 0.5m)), texts[2]);
        for (var page = 0; page < 3; page++)
        {
            Assert.Contains($"{page + 1} / 3", texts[page]);
        }
    }

    [Fact]
    public void No_rows_print_the_headers_and_the_footers()
    {
        using var fonts = TestFonts.Collection();
        var data = new ReportData(["title", "price"], []);

        var result = Report.Render(ListTemplate(), data, BookshopOrder.Options(fonts));

        // One page, with the sections that need no row: the headers, the report footer with its count of 0 and a sum of nothing (which is empty), the
        // page footer with the number of the page and no title, and no detail.
        var page = Assert.Single(Drawn.Lists(result));
        Assert.Empty(result.Warnings);
        OrdinalAssert.Equal(["Stock list", "Harbourside Books", "0", "1 / 1"], Drawn.Texts(page));
    }
}
