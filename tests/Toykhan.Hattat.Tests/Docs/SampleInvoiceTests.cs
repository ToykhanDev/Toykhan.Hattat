using System.Text;
using HelloHattat;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;

namespace Toykhan.Hattat.Tests.Docs;

/// <summary>The invoice that the sample program makes (<c>samples/HelloHattat</c>): the code is the file of the program, compiled into the
/// tests.</summary>
public class SampleInvoiceTests
{
    private static string Root { get; } = FindRepositoryRoot();

    [Fact]
    public void The_invoice_display_list_matches_golden_on_every_platform()
    {
        const string fileName = "display-list-invoice-v1.txt";
        using var fonts = Invoice.Fonts(FontFolder);
        var actual = new UTF8Encoding(false).GetBytes(DisplayListWriter.Write(Build(fonts).BuildDisplayLists()));
        if (Golden.UpdateRequested)
        {
            File.WriteAllBytes(Golden.SourcePath(fileName), actual);
            Golden.FailAfterUpdate(fileName);
        }

        var expected = File.ReadAllBytes(Golden.OutputPath(fileName));
        OrdinalAssert.Equal(Encoding.UTF8.GetString(expected).Split('\n'), Encoding.UTF8.GetString(actual).Split('\n'));
    }

    // What the sample is meant to show, so that a golden file that is written again cannot lose it.
    [Fact]
    public void The_invoice_has_a_vector_logo_an_underlined_title_dashed_lines_and_a_link_and_no_warning()
    {
        using var fonts = Invoice.Fonts(FontFolder);
        var document = Build(fonts);

        var page = Assert.Single(document.BuildDisplayLists());
        var items = DisplayItemTree.All(page.Items).ToList();

        Assert.Empty(document.Warnings);
        Assert.Contains(items, item => item is PathItem);
        Assert.DoesNotContain(items, item => item is ImageItem);
        Assert.Equal(2, items.OfType<LineItem>().Count(line => line.DashFixed > 0));
        Assert.Equal(Invoice.WebAddress, Assert.Single(items.OfType<LinkItem>()).Address, StringComparer.Ordinal);
        Assert.True(items.OfType<RectItem>().Count() >= 2, "The underlines of the title and of the address are filled rectangles.");
    }

    // The Arabic title is in a font with other measures than the numbers beside it: the cells of a row are placed by their baselines, not by their
    // tops.
    [Fact]
    public void The_cells_of_each_row_of_the_table_stand_on_one_baseline()
    {
        using var fonts = Invoice.Fonts(FontFolder);
        var items = DisplayItemTree.All(Assert.Single(Build(fonts).BuildDisplayLists()).Items).ToList();
        var rules = items.OfType<LineItem>().Where(line => line.DashFixed > 0).Select(line => line.Y1Fixed).Order().ToList();

        var cells = items.OfType<GlyphRunItem>().Where(run => run.BaselineYFixed > rules[0] && run.BaselineYFixed < rules[1]).ToList();

        // Three books, each with a title and three numbers.
        Assert.Equal(12, cells.Count);
        Assert.Equal([4, 4, 4], cells.GroupBy(run => run.BaselineYFixed).Select(row => row.Count()));
    }

    [Fact]
    public void The_invoice_file_has_the_information_and_the_link_and_is_the_same_every_time()
    {
        using var fonts = Invoice.Fonts(FontFolder);
        var first = Save(Build(fonts));
        var second = Save(Build(fonts));

        Assert.Equal(first, second);
        using var read = PdfDocument.Open(first);
        Assert.Equal("Invoice 481", read.Information.Title, StringComparer.Ordinal);
        Assert.Equal("The Quiet Shelf Bookshop", read.Information.Author, StringComparer.Ordinal);
        Assert.False(string.IsNullOrEmpty(read.Information.Subject));
        Assert.False(string.IsNullOrEmpty(read.Information.Keywords));
        Assert.Equal("HelloHattat", read.Information.Creator, StringComparer.Ordinal);
        Assert.Equal("D:20260304063000+00'00'", read.Information.CreationDate, StringComparer.Ordinal);
        var link = Assert.Single(read.GetPage(1).GetAnnotations(), annotation => annotation.Type == AnnotationType.Link);
        Assert.Equal(Invoice.WebAddress, Assert.IsType<UriAction>(link.Action).Uri, StringComparer.Ordinal);
    }

    private static string FontFolder => Path.Combine(Root, "tests", "Toykhan.Hattat.Tests", "assets", "fonts");

    private static Document Build(FontCollection fonts) => Invoice.Build(fonts, Path.Combine(Root, "samples", "HelloHattat", "logo.svg"));

    private static byte[] Save(Document document)
    {
        using var stream = new MemoryStream();
        document.SavePdf(stream);
        return stream.ToArray();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The folder of Toykhan.Hattat.slnx was not found above the test assembly.");
    }
}
