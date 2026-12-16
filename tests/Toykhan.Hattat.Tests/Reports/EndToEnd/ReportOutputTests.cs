using System.Runtime.InteropServices;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What the orders of the bookshop come to as files: the display lists that they are drawn from (the same on every system, and kept as golden files),
/// the images of their pages (judged by the limits of the system that they are made on), and the text that two independent readers find in their PDF
/// files.
/// </summary>
public sealed class ReportOutputTests
{
    private static readonly string[] OrderPages =
        ["page-orders-1.png", "page-orders-2.png", "page-orders-3.png", "page-orders-4.png", "page-orders-5.png"];

    private static ReportResult Make(FontCollection fonts, ReportData data) =>
        Report.Render(BookshopOrder.Template(), data, BookshopOrder.Options(fonts));

    // ---- the display lists, as golden files -----------------------------------------------------------------------------------------

    private static void AssertGoldenDisplayList(string fileName, ReportData data)
    {
        using var fonts = TestFonts.Collection();
        var result = Make(fonts, data);
        Assert.Empty(result.Warnings);
        var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(result.Document.BuildDisplayLists()));
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), actual);
            Golden.FailAfterUpdate(fileName);
        }

        // Byte by byte: the line ends are not normalised (.gitattributes gives eol=lf for the files of the repository).
        var expected = File.ReadAllBytes(Golden.OutputPath(fileName));
        if (!expected.AsSpan().SequenceEqual(actual))
        {
            var want = Encoding.UTF8.GetString(expected).Split('\n');
            var got = Encoding.UTF8.GetString(actual).Split('\n');
            var at = Enumerable.Range(0, Math.Min(want.Length, got.Length)).FirstOrDefault(i => want[i] != got[i], Math.Min(want.Length, got.Length));
            var expectedLine = at < want.Length ? want[at] : "(end)";
            var actualLine = at < got.Length ? got[at] : "(end)";
            Assert.Fail($"The display list differs from {fileName} at line {at + 1}.\nexpected: {expectedLine}\nactual:   {actualLine}");
        }
    }

    [Fact]
    public void The_golden_display_list_of_a_short_order()
    {
        AssertGoldenDisplayList("display-list-order-short-v1.txt", BookshopOrder.Short());
    }

    [Fact]
    public void The_golden_display_list_of_a_long_order()
    {
        AssertGoldenDisplayList("display-list-order-long-v1.txt", BookshopOrder.Long());
    }

    [Fact]
    public void The_golden_display_list_of_two_orders_in_one_file()
    {
        AssertGoldenDisplayList("display-list-orders-v1.txt", BookshopOrder.Both());
    }

    // ---- the images of the pages -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_pages_of_two_orders_match_their_golden_images()
    {
        const double Dpi = 96;
        using var fonts = TestFonts.Collection();
        var document = Make(fonts, BookshopOrder.Both()).Document;
        Assert.Equal(OrderPages.Length, document.Pages.Count);
        var images = Enumerable.Range(0, OrderPages.Length).Select(page => document.RenderPage(page, Dpi)).ToArray();
        if (Golden.UpdateRequested)
        {
            for (var page = 0; page < images.Length; page++)
            {
                File.WriteAllBytes(Golden.SourcePath(OrderPages[page]), images[page]);
            }

            Golden.FailAfterUpdate(string.Join(" and ", OrderPages));
        }

        var system = GoldenImages.Current;
        Assert.True(
            system is not null,
            $"No limits are set for golden images on this system ({RuntimeInformation.OSDescription}, "
            + $"{RuntimeInformation.ProcessArchitecture}): add it to GoldenImages.Classify.");

        // Only the limits of Linux x64, where the golden images are made, are set here: they are strict. The other kinds of system have no limits for
        // these pages until the first run of CI on them has measured what they give, and a part with no limits is a failure that says so. Each page
        // is a part of its own, so that a fault on one cannot hide in the ink of the others. What is drawn is the same on every system (the display
        // lists above are compared byte for byte on all of them), so a fault of the drawing is in the image of Linux x64 as well.
        var parts = new List<JudgedPart>();
        for (var page = 0; page < OrderPages.Length; page++)
        {
            var golden = File.ReadAllBytes(Golden.OutputPath(OrderPages[page]));
            var measurement = GoldenImages.MeasurePage($"page {page + 1} of the orders", images[page], golden);
            parts.Add(new JudgedPart(measurement, GoldenImages.LimitsOf(system.Value, measurement.Name) ?? Fallback(system.Value)));
        }

        GoldenImages.Log(system.Value, parts);
        var failure = GoldenImages.FailureMessage(system.Value, parts);
        Assert.True(failure is null, failure);
    }

    // The limits of a part that GoldenImages has none for: strict on Linux x64, where the golden images are made, and none anywhere else.
    private static ImageLimits? Fallback(ImageSystem system) => system == ImageSystem.LinuxX64 ? GoldenImages.Strict : null;

    // ---- the PDF files, read by others ------------------------------------------------------------------------------------------------

    private static int Occurrences(string text, string needle)
    {
        var count = 0;
        var at = text.IndexOf(needle, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    [Fact]
    public void The_text_of_the_pages_is_read_back()
    {
        using var fonts = TestFonts.Collection();
        var pdf = Drawn.Pdf(Make(fonts, BookshopOrder.Both()));

        using var read = PdfDocument.Open(pdf);
        Assert.Equal(5, read.NumberOfPages);
        var pages = Enumerable.Range(1, 5).Select(page => LogicalTextReader.Read(pdf, page)).ToArray();
        var everything = string.Concat(pages);
        var first = string.Concat(pages.Take(3));
        var second = string.Concat(pages.Skip(3));

        // Every book is in the file once; each page has its own number, once; and the orders do not mix: the long order is on the first three pages
        // and the short one on the last two.
        foreach (var book in BookshopOrder.LongOrder.Books.Concat(BookshopOrder.ShortOrder.Books))
        {
            Assert.Equal(1, Occurrences(everything, book.Title));
        }

        for (var page = 0; page < 5; page++)
        {
            Assert.Equal(1, Occurrences(pages[page], $"Page {page + 1} of 5"));
        }

        Assert.All(BookshopOrder.LongOrder.Books, book => Assert.Contains(book.Title, first, StringComparison.Ordinal));
        Assert.All(BookshopOrder.ShortOrder.Books, book => Assert.Contains(book.Title, second, StringComparison.Ordinal));
        Assert.Contains(BookshopOrder.LongOrder.Customer, first, StringComparison.Ordinal);
        Assert.DoesNotContain(BookshopOrder.LongOrder.Customer, second, StringComparison.Ordinal);
        Assert.Contains(BookshopOrder.ShortOrder.Customer, second, StringComparison.Ordinal);
        Assert.DoesNotContain(BookshopOrder.ShortOrder.Customer, first, StringComparison.Ordinal);
    }

    [RequiresPopplerFact]
    public void The_text_of_the_pages_is_read_back_by_poppler()
    {
        using var fonts = TestFonts.Collection();
        var pdf = Drawn.Pdf(Make(fonts, BookshopOrder.Both()));

        var lines = PopplerText.PdfToText(pdf);
        var text = string.Join('\n', lines);

        // The same findings as of the first reader: each book once, the numbers of the pages once and in order.
        foreach (var book in BookshopOrder.LongOrder.Books.Concat(BookshopOrder.ShortOrder.Books))
        {
            Assert.Equal(1, Occurrences(text, book.Title));
        }

        var numbers = Enumerable.Range(1, 5)
            .Select(page => Array.FindIndex(lines, line => line.Contains($"Page {page} of 5", StringComparison.Ordinal)))
            .ToArray();
        Assert.All(numbers, number => Assert.True(number >= 0));
        Assert.Equal(numbers.Order().ToArray(), numbers);

        // The orders do not mix: what comes before the footer of the third page is the long order, and what comes after it the short one.
        var firstOrder = string.Join('\n', lines.Take(numbers[2] + 1));
        var secondOrder = string.Join('\n', lines.Skip(numbers[2] + 1));
        Assert.Equal(0, Occurrences(firstOrder, BookshopOrder.ShortOrder.Customer));
        Assert.Equal(0, Occurrences(secondOrder, BookshopOrder.LongOrder.Customer));
        Assert.All(BookshopOrder.LongOrder.Books, book => Assert.Contains(book.Title, firstOrder, StringComparison.Ordinal));
        Assert.All(BookshopOrder.ShortOrder.Books, book => Assert.Contains(book.Title, secondOrder, StringComparison.Ordinal));
    }
}
