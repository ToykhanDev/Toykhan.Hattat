using System.Text;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>The information of the PDF of a report: what the options give is given to the document, and nothing else.</summary>
public sealed class ReportDocumentInformationTests
{
    private static readonly ReportTemplate Template = new()
    {
        PageSize = PageSize.A5,
        Sections =
        [
            new ReportSection
            {
                Kind = ReportSectionKind.Detail,
                Height = Length.Pt(20),
                Elements =
                [
                    new ColumnElement
                    {
                        Column = "title", Width = Length.Pt(200), Height = Length.Pt(18), Style = new TextStyle { FontFamily = "Noto Sans" },
                    },
                ],
            },
        ],
    };

    private static readonly ReportData Data = new(["title"], [["Atlas of Quiet Harbours"]]);

    private static ReportOptions Given(FontCollection fonts) => new()
    {
        Fonts = fonts,
        Title = "Order 481",
        Author = "The Quiet Shelf Bookshop",
        Subject = "Books ordered by A. Reader",
        Keywords = "books, order 481",
        Creator = "Order desk",
        Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
    };

    private static byte[] Save(ReportOptions options)
    {
        using var stream = new MemoryStream();
        Report.Render(Template, Data, options).Document.SavePdf(stream);
        return stream.ToArray();
    }

    [Fact]
    public void The_six_fields_of_the_options_are_in_the_file()
    {
        using var fonts = TestFonts.Collection();

        using var read = PdfDocument.Open(Save(Given(fonts)));

        Assert.Equal("Order 481", read.Information.Title, StringComparer.Ordinal);
        Assert.Equal("The Quiet Shelf Bookshop", read.Information.Author, StringComparer.Ordinal);
        Assert.Equal("Books ordered by A. Reader", read.Information.Subject, StringComparer.Ordinal);
        Assert.Equal("books, order 481", read.Information.Keywords, StringComparer.Ordinal);
        Assert.Equal("Order desk", read.Information.Creator, StringComparer.Ordinal);
        Assert.Equal("D:20260304063000+00'00'", read.Information.CreationDate, StringComparer.Ordinal);
    }

    // The same bytes as those of a document of the core that is made of the same text and is given no information.
    [Fact]
    public void Options_that_give_none_of_them_write_no_information_and_read_no_clock()
    {
        using var fonts = TestFonts.Collection();
        var options = new ReportOptions { Fonts = fonts };

        var file = Save(options);

        Assert.Null(options.Title);
        Assert.Null(options.Author);
        Assert.Null(options.Subject);
        Assert.Null(options.Keywords);
        Assert.Null(options.Creator);
        Assert.Null(options.Created);
        var text = Encoding.Latin1.GetString(file);
        foreach (var key in new[] { "/Title", "/Author", "/Subject", "/Keywords", "/Creator", "/CreationDate", "/ModDate" })
        {
            Assert.DoesNotContain(key, text, StringComparison.Ordinal);
        }

        Assert.Equal(file, Save(options));
    }

    [Fact]
    public void The_same_options_give_the_same_bytes_and_a_copy_keeps_them()
    {
        using var fonts = TestFonts.Collection();
        var options = Given(fonts);

        var file = Save(options);

        Assert.Equal(file, Save(options));
        Assert.Equal(file, Save(options with { }));
        var renamed = options with { Title = "Order 482" };
        Assert.Equal("Order 482", renamed.Title, StringComparer.Ordinal);
        Assert.Equal("The Quiet Shelf Bookshop", renamed.Author, StringComparer.Ordinal);
    }
}
