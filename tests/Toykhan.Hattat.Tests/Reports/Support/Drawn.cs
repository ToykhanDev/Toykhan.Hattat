using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// What a report drew, read from the display lists of its document (what the output is made from, and the same on every system): the texts of the
/// pages in the order of drawing, the rectangles, the lines and the pictures. A position is in 1/64 of a point from the top left corner of the page.
/// </summary>
internal static class Drawn
{
    /// <summary>The display list of each page.</summary>
    internal static IReadOnlyList<DisplayList> Lists(ReportResult result) => result.Document.BuildDisplayLists();

    /// <summary>
    /// The text of a run of glyphs. The run of a line that a line break ends has the break (one <c>\n</c>) at its end, as the display list carries
    /// it; what is read here is the line, without it.
    /// </summary>
    internal static string TextOf(GlyphRunItem item)
    {
        var text = Encoding.UTF8.GetString(item.Run.Utf8Text);
        return text.EndsWith('\n') ? text[..^1] : text;
    }

    /// <summary>The texts of a page in the order of drawing: one for each run of glyphs, and a line of text with a cut has the mark of the cut as a
    /// run of its own.</summary>
    internal static List<string> Texts(DisplayList page) => page.Items.OfType<GlyphRunItem>().Select(TextOf).ToList();

    /// <summary>The texts of every page.</summary>
    internal static List<List<string>> Texts(IReadOnlyList<DisplayList> pages) => pages.Select(Texts).ToList();

    /// <summary>The number of runs of glyphs on the pages whose text is exactly <paramref name="text"/>.</summary>
    internal static int Count(IEnumerable<DisplayList> pages, string text) =>
        pages.Sum(page => Texts(page).Count(run => string.Equals(run, text, StringComparison.Ordinal)));

    /// <summary>The place of the first run of a page whose text is <paramref name="text"/>, or -1.</summary>
    internal static int IndexOf(DisplayList page, string text) => Texts(page).FindIndex(run => string.Equals(run, text, StringComparison.Ordinal));

    /// <summary>The rectangles of a page, in the order of drawing.</summary>
    internal static List<RectItem> Rectangles(DisplayList page) => page.Items.OfType<RectItem>().ToList();

    /// <summary>The lines of a page, in the order of drawing.</summary>
    internal static List<LineItem> Lines(DisplayList page) => page.Items.OfType<LineItem>().ToList();

    /// <summary>The pictures of a page, in the order of drawing.</summary>
    internal static List<ImageItem> Pictures(DisplayList page) => page.Items.OfType<ImageItem>().ToList();

    /// <summary>The position of a length of points in 1/64 of a point, as the page makes it.</summary>
    internal static int Fixed(double points) => Toykhan.Hattat.Text.Layout.Fixed.FromPoints(points);

    /// <summary>The bytes of the PDF of a document.</summary>
    internal static byte[] Pdf(ReportResult result)
    {
        using var stream = new MemoryStream();
        result.Document.SavePdf(stream);
        return stream.ToArray();
    }

    /// <summary>The number of the objects of the file that are images.</summary>
    internal static int ImageObjects(byte[] pdf)
    {
        var needle = Encoding.ASCII.GetBytes("/Subtype /Image");
        var count = 0;
        for (var at = 0; at + needle.Length <= pdf.Length; at++)
        {
            if (pdf.AsSpan(at, needle.Length).SequenceEqual(needle))
            {
                count++;
            }
        }

        return count;
    }
}
