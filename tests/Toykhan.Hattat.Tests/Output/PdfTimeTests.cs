using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// How the time of a save grows. Skia looks, for every cluster of a run of text, at the clusters of all the glyphs of the run to find where its
/// text ends, so that a run of n glyphs costs n squared: 4 ms for 2,000 glyphs, 1 s for 32,000. A run is as long as a line, and a line is as long
/// as the width of its box, which can be far wider than a page, so the library draws a long run in parts.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class PdfTimeTests
{
    [Fact]
    public void The_time_to_save_one_long_line_grows_in_step_with_its_length()
    {
        using var fonts = TestFonts.Collection();

        // 0.1 pt text: 60,000 glyphs are some 3,300 pt wide, which the widest page holds (what is off the page is not drawn, and costs nothing).
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 0.1 };

        LinearTime.AssertLinear(
            "save a PDF with one line of text",
            size: 60_000,
            create: characters =>
            {
                var document = new Document(new DocumentOptions { Fonts = fonts });
                var page = document.AddPage(new PageSize(Length.Pt(14400), Length.Pt(100)), Length.Zero);
                var layout = page.AddText(new TextBox { Width = Length.Pt(1e8), Text = string.Concat(Enumerable.Repeat("abcdefghij", characters / 10)), Style = style });
                Assert.Equal(1, layout.LineCount);
                return document;
            },
            work: document =>
            {
                using var stream = new MemoryStream();
                document.SavePdf(stream);
                return stream.Length;
            });
    }

    // The pages are drawn one after the other and each page writes its own bytes (and the async save copies only the bytes that are new after each
    // page): the time is in step with the number of pages, in both.
    [Fact]
    public void The_time_to_save_many_pages_grows_in_step_with_their_number()
    {
        using var fonts = TestFonts.Collection();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 10 };
        Document Create(int pages)
        {
            var document = new Document(new DocumentOptions { Fonts = fonts });
            for (var i = 1; i <= pages; i++)
            {
                document.AddPage(PageSize.A5, Length.Mm(10)).AddText(new TextBox { Width = Length.Pt(200), Text = $"Page number {i}", Style = style });
            }

            return document;
        }

        LinearTime.AssertLinear(
            "save a PDF of many pages",
            size: 3_000,
            create: Create,
            work: document =>
            {
                using var stream = new MemoryStream();
                document.SavePdf(stream);
                return stream.Length;
            });

        LinearTime.AssertLinear(
            "save a PDF of many pages, page by page",
            size: 3_000,
            create: Create,
            work: document =>
            {
                using var stream = new MemoryStream();
                document.SavePdfAsync(stream).GetAwaiter().GetResult(); // a memory stream does not wait: the whole save is done in the call
                return stream.Length;
            });
    }
}
