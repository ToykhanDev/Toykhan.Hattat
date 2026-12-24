using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What the reader of a page sees where a rule runs through the rows of a table whose cells meet it in other ways than by its edges: the cells end
/// in the middle of it or a little way from it, a black line is drawn cell by cell across it, a text that is long in one row only crosses it, the
/// header has no black line and the rows have one, the report has two pages with a footer on the last, and a number ends in the middle of it. The
/// rows of a table, and the pages of a report, must look the same, because the rule is the same in all of them.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // The middle of the rule in these tests, in points from the left margin: with the margin it is a multiple of 12 pt, which is on a pixel at 96
    // and at 150 dpi, so that two lines that meet there have no seam. The sides of the rule are not on a pixel.
    private const double ViewMiddle = 16;

    private static double ViewX(double thickness) => ViewMiddle - (thickness / 2);

    // The rule of a row, black so that every pixel that it covers shows, as tall as a row of whole pixels.
    private static LineElement ViewRule(double thickness, Color? color = null) =>
        Rule(TallRow, ViewX(thickness), thickness, color ?? Black, stretch: true);

    private static ReportTemplate Tall(params ReportSection[] sections) => Template(sections) with { MarginTop = Length.Pt(TallRow) };

    // The page image that the page of the given number has, as pixels.
    private static SKBitmap PageImage(ReportResult result, int page, int dpi) =>
        SKBitmap.Decode(result.Document.RenderPage(page, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");

    // Where an edge of one row meets the next row, the same pixel is composed in another order and comes a few levels off (3 on one system, 4 on
    // another): that is not what the reader sees, and a rule that is cut or covered is off by tens of levels.
    private const int Tolerance = 5;

    private static bool Alike(SKColor one, SKColor other) =>
        Math.Abs(one.Red - other.Red) <= Tolerance && Math.Abs(one.Green - other.Green) <= Tolerance && Math.Abs(one.Blue - other.Blue) <= Tolerance;

    // How many pixels of a block of a page are not the same in another, and the first of them, for the message. Most lines of two pages are the
    // same to the byte, and are passed over as bytes: a call for the color of each pixel of each page takes most of the time of these tests.
    private static (int Count, string First) Different(SKBitmap one, int oneTop, SKBitmap other, int otherTop, int height, int width)
    {
        var (count, first) = (0, string.Empty);
        var sameFormat = one.ColorType == other.ColorType && one.AlphaType == other.AlphaType;
        for (var row = 0; row < height; row++)
        {
            if (sameFormat && LineBytes(one, oneTop + row, width).SequenceEqual(LineBytes(other, otherTop + row, width)))
            {
                continue;
            }

            for (var column = 0; column < width; column++)
            {
                if (!Alike(one.GetPixel(column, oneTop + row), other.GetPixel(column, otherTop + row)))
                {
                    count++;
                    first = first.Length > 0
                        ? first
                        : $"first at column {column}, line {row}: {one.GetPixel(column, oneTop + row)} and {other.GetPixel(column, otherTop + row)}";
                }
            }
        }

        return (count, first);
    }

    // The comparison above reads the rows of two images as bytes before it reads them as colors: what it counts and reports must be what a
    // comparison of every pixel counts, the few levels of an edge included.
    [Fact]
    public void Two_blocks_of_pixels_differ_in_the_pixels_that_are_more_than_the_tolerance_apart()
    {
        using var one = new SKBitmap(4, 3);
        using var other = new SKBitmap(4, 3);
        one.Erase(new SKColor(100, 100, 100));
        other.Erase(new SKColor(100, 100, 100));
        NothingDiffers();

        other.SetPixel(3, 1, new SKColor(100, 100, 100 + Tolerance));
        NothingDiffers();

        other.SetPixel(2, 2, new SKColor(100, 100 - Tolerance - 1, 100));
        other.SetPixel(3, 2, new SKColor(100 + Tolerance + 1, 100, 100));
        var (count, first) = Different(one, 0, other, 0, 3, 4);
        Assert.Equal(2, count);
        Assert.Contains("first at column 2, line 2:", first, StringComparison.Ordinal);

        // Outside the block that is asked for, nothing is looked at; a block may start on different lines in the two images.
        Assert.Equal(0, Different(one, 0, other, 0, 2, 4).Count);
        Assert.Equal(0, Different(one, 0, other, 0, 3, 2).Count);
        Assert.Equal(2, Different(one, 0, other, 1, 2, 4).Count);

        void NothingDiffers()
        {
            var (number, message) = Different(one, 0, other, 0, 3, 4);
            Assert.Equal(0, number);
            Assert.Empty(message);
        }
    }

    private static ReadOnlySpan<byte> LineBytes(SKBitmap bitmap, int row, int width) =>
        bitmap.GetPixelSpan().Slice(row * bitmap.RowBytes, width * bitmap.BytesPerPixel);

    // The two images are the same, pixel for pixel, but for a level or two at an edge.
    private static void AssertSamePage(SKBitmap expected, SKBitmap actual)
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        var (count, where) = Different(expected, 0, actual, 0, expected.Height, expected.Width);
        Assert.True(count == 0, $"the page differs from the one that has the rule drawn once in {count} pixels, {where}");
    }

    // The width in pixels of the part of a row that has the rule, the cells beside it, and the text.
    private static int ViewWidth(int dpi) => (int)((MarginPt + 100) * dpi / 72.0);

    // Cells on each side of the rule: they meet it by its edges, in the middle of it, or a little way from it.
    private static (ReportElement Left, ReportElement Right) ViewCells(string meet, double thickness) => meet switch
    {
        "middle" => (Box(Pale, 0, 0, ViewMiddle, TallRow), Box(Pale, ViewMiddle, 0, 60, TallRow)),
        "apart" => (Box(Pale, 0, 0, ViewX(thickness) - 0.2, TallRow), Box(Pale, ViewX(thickness) + thickness + 0.2, 0, 60, TallRow)),
        _ => (Box(Pale, 0, 0, ViewX(thickness), TallRow), Box(Pale, ViewX(thickness) + thickness, 0, 60, TallRow)),
    };

    public static TheoryData<int, string, double, bool> MeetingCells
    {
        get
        {
            var data = new TheoryData<int, string, double, bool>();
            foreach (var dpi in new[] { 96, 150 })
            {
                foreach (var meet in new[] { "middle", "apart", "edge" })
                {
                    foreach (var thickness in new[] { 0.5, 0.75, 1.5 })
                    {
                        data.Add(dpi, meet, thickness, true);
                        data.Add(dpi, meet, thickness, false);
                    }
                }
            }

            return data;
        }
    }

    // Rows of [cell, rule, cell] with a black line across the foot of each, and a page header of the same without the line: the upper part of the
    // header and of every row must be the same, whatever the cells meet the rule by.
    [Theory]
    [MemberData(nameof(MeetingCells))]
    public void A_rule_between_cells_looks_the_same_in_the_header_and_in_every_row_whether_or_not_the_rows_have_a_black_line_under_them(
        int dpi,
        string meet,
        double thickness,
        bool header)
    {
        using var fonts = TestFonts.Collection();
        var (left, right) = ViewCells(meet, thickness);
        var rule = ViewRule(thickness, Color.FromHex("#404040")); // not the color of the black line, which would not be in its way
        var rows = Section(ReportSectionKind.Detail, TallRow, left, rule, right, Bar(TallRow - 1.5, 1.5, x: 0, length: 100));
        var template = header
            ? Tall(Section(ReportSectionKind.PageHeader, TallRow, left, rule, right), rows)
            : Tall(rows);

        using var shown = PageImage(Render(fonts, template, Rows(8)), 0, dpi);
        var height = (int)(TallRow * dpi / 72.0);
        var upper = height * 2 / 3;
        var first = header ? 1 : 0;
        var width = ViewWidth(dpi);

        // The line at the foot is not looked at: the upper two thirds of every block, from the header down, must be as the first row's is.
        for (var row = 0; row < first + 8; row++)
        {
            var (different, where) = Different(shown, height + (row * height), shown, height + (first * height), upper, width);
            Assert.True(different == 0, $"block {row} differs from the first row in {different} pixels, {where} (cells meet the rule by: {meet})");
        }
    }

    // A black line across the foot of a row, drawn in two parts that end in the middle of the rule: it is over the rule in every row, as the
    // black lines of a table in which the rule is one line, drawn first, are.
    [Theory]
    [InlineData(96, 0.5)]
    [InlineData(150, 0.5)]
    [InlineData(96, 0.75)]
    [InlineData(150, 0.75)]
    [InlineData(96, 1.5)]
    [InlineData(150, 1.5)]
    public void A_black_line_drawn_cell_by_cell_that_ends_in_the_middle_of_a_rule_is_over_it_in_every_row(int dpi, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var (left, right) = ViewCells("edge", thickness);
        const double middle = ViewMiddle;
        var line = TallRow - 1.5;
        var table = Render(fonts, Tall(Section(
            ReportSectionKind.Detail,
            TallRow,
            left,
            ViewRule(thickness, PaleGrey),
            right,
            Bar(line, 1.5, x: 0, length: middle),
            Bar(line, 1.5, x: middle, length: 100 - middle))), Rows(8));

        // One rule, drawn once, and the black lines of the rows over it, as they are in the template of every row.
        var elements = new List<ReportElement>();
        for (var row = 0; row < 8; row++)
        {
            elements.Add(Box(Pale, 0, row * TallRow, ViewX(thickness), TallRow));
            elements.Add(Box(Pale, ViewX(thickness) + thickness, row * TallRow, 60, TallRow));
        }

        elements.Add(Rule(8 * TallRow, ViewX(thickness), thickness, PaleGrey));
        for (var row = 0; row < 8; row++)
        {
            elements.Add(Bar((row * TallRow) + line, 1.5, x: 0, length: 100));
        }

        var single = Render(fonts, Tall(Section(ReportSectionKind.Detail, 8 * TallRow, [.. elements])), Rows(1));
        using var shown = PageImage(table, 0, dpi);
        using var reference = PageImage(single, 0, dpi);

        AssertSamePage(reference, shown);
    }

    // A table with a long text in one row only: the text is across the rule where it is, which is the only row that has anything across the rule,
    // and the rule looks the same in every row, whatever the cells meet it by. The upper part of each row is compared, which has the rule and the
    // cells and not the text.
    [Theory]
    [InlineData(96, "middle", 0.75, 1)]
    [InlineData(150, "middle", 0.75, 1)]
    [InlineData(96, "edge", 0.75, 1)]
    [InlineData(150, "edge", 0.75, 1)]
    [InlineData(96, "middle", 1.5, 5)]
    [InlineData(150, "middle", 1.5, 5)]
    [InlineData(96, "apart", 1.5, 3)]
    [InlineData(150, "apart", 1.5, 3)]
    [InlineData(96, "edge", 0.5, 8)]
    [InlineData(150, "edge", 0.5, 8)]
    public void A_text_that_is_long_in_one_row_only_leaves_the_rule_looking_the_same_in_every_row(int dpi, string meet, double thickness, int longRow)
    {
        using var fonts = TestFonts.Collection();
        var (left, right) = ViewCells(meet, thickness);
        var rows = Section(
            ReportSectionKind.Detail,
            TallRow,
            left,
            ViewRule(thickness),
            right,
            Cell("text", x: 0, y: 20, width: 80, height: 12));

        using var shown = PageImage(Render(fonts, Tall(rows), LongInRows(longRow)), 0, dpi);
        var height = (int)(TallRow * dpi / 72.0);
        var upper = (int)(18 * dpi / 72.0);
        var width = ViewWidth(dpi);

        for (var row = 1; row < 8; row++)
        {
            var (different, where) = Different(shown, height, shown, height + (row * height), upper, width);
            Assert.True(
                different == 0,
                $"row {row} differs from the first row in {different} pixels, {where} (long text in row {longRow}, cells: {meet})");
        }
    }

    // The two pages of a report: the rows are [rule, cell, cell], the last page has a report footer of [cell, rule] and the first has none. The
    // same row of the two pages must look the same.
    [Theory]
    [InlineData(96, "middle", 0.75)]
    [InlineData(150, "middle", 0.75)]
    [InlineData(96, "edge", 1.5)]
    [InlineData(150, "edge", 1.5)]
    [InlineData(96, "apart", 0.5)]
    [InlineData(150, "apart", 0.5)]
    public void The_pages_of_a_report_look_the_same_where_the_last_has_a_footer_with_a_rule(int dpi, string meet, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var (left, right) = ViewCells(meet, thickness);
        var template = Tall(
            Section(ReportSectionKind.Detail, TallRow, ViewRule(thickness), left, right),
            Section(ReportSectionKind.ReportFooter, TallRow, left, ViewRule(thickness)));
        var result = Render(fonts, template, Rows(25));

        Assert.True(result.Document.Pages.Count >= 2);
        using var first = PageImage(result, 0, dpi);
        using var last = PageImage(result, 1, dpi);
        var height = (int)(TallRow * dpi / 72.0);
        var width = ViewWidth(dpi);

        // The rows that the second page has are the first rows of it, which are the same as the rows of the first page.
        for (var row = 0; row < 3; row++)
        {
            var (different, where) = Different(first, height + (row * height), last, height + (row * height), height, width);
            Assert.True(different == 0, $"row {row} of the last page differs from that of the first in {different} pixels, {where} (cells: {meet})");
        }
    }

    // In the order that the report sorts them in.
    private static readonly string[] Numbers = ["1", "1", "1", "1", "11", "11", "11", "11"];

    // A number that is right-aligned and ends in the middle of a rule of 1 pt, which has half a point of it on each side, and a black line across
    // the foot of the row in two parts that end there too: the letters do not touch the rule, so the rule is one line, and the black lines are over
    // it in every row, as they are when the rule is drawn once. The numbers are of different lengths, so their ends are rounded in different
    // ways; the ink of a one ends well before the end of the letter.
    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    public void A_number_that_ends_in_the_middle_of_a_rule_of_one_point_does_not_cut_it_under_a_black_line_drawn_in_two_parts(int dpi)
    {
        using var fonts = TestFonts.Collection();
        const double middle = ViewMiddle;
        const double line = TallRow - 1.5;
        var data = new ReportData(["title"], Numbers.Select(n => (IReadOnlyList<object?>)[n]).ToList());
        var table = Render(fonts, Tall(Section(
            ReportSectionKind.Detail,
            TallRow,
            Cell("title", x: 0, y: 8, width: middle) with { Align = TextAlign.Right },
            ViewRule(1, PaleGrey),
            Bar(line, 1.5, x: 0, length: middle),
            Bar(line, 1.5, x: middle, length: 100 - middle))), data);

        var elements = new List<ReportElement>();
        for (var row = 0; row < 8; row++)
        {
            elements.Add(Label(Numbers[row], x: 0, y: (row * TallRow) + 8, width: middle) with { Align = TextAlign.Right });
        }

        elements.Add(Rule(8 * TallRow, ViewX(1), 1, PaleGrey));
        for (var row = 0; row < 8; row++)
        {
            elements.Add(Bar((row * TallRow) + line, 1.5, x: 0, length: 100));
        }

        var single = Render(fonts, Tall(Section(ReportSectionKind.Detail, 8 * TallRow, [.. elements])), ReportDrawingTests.Rows(1));
        using var shown = PageImage(table, 0, dpi);
        using var reference = PageImage(single, 0, dpi);

        AssertSamePage(reference, shown);
    }

    private static long Redness(SKBitmap bitmap)
    {
        var total = 0L;
        foreach (var pixel in bitmap.Pixels) // all of them in one call
        {
            total += Math.Max(0, pixel.Red - pixel.Green);
        }

        return total;
    }

    // A fill or a short line that lies wholly inside a thick rule, after it in the template, is over it, though it is thin: the rule is not drawn
    // over it in any row, and the pixels that it covers all of are all there, as they are without the rule.
    [Theory]
    [InlineData(96, "fill", 0.5)]
    [InlineData(150, "fill", 0.5)]
    [InlineData(96, "fill", 1)]
    [InlineData(150, "fill", 1)]
    [InlineData(96, "line", 1)]
    [InlineData(150, "line", 1)]
    [InlineData(96, "line", 0.5)]
    [InlineData(150, "line", 0.5)]
    public void Something_thin_that_lies_wholly_inside_a_thick_rule_is_over_it_in_every_row(int dpi, string kind, double size)
    {
        using var fonts = TestFonts.Collection();
        const double thickness = 6;
        var x = ViewX(thickness);
        ReportElement thin = kind == "fill"
            ? Box(Color.FromHex("#FF0000"), x + 2, 0, size, TallRow)
            : Bar(TallRow / 2, 2, x: x + 2, length: size, color: Color.FromHex("#FF0000"));

        ReportSection Rows(bool rule) => Section(
            ReportSectionKind.Detail,
            TallRow,
            [Box(Pale, 0, 0, x, TallRow), .. rule ? new ReportElement[] { ViewRule(thickness, PaleGrey) } : [], thin]);

        using var with = PageImage(Render(fonts, Tall(Rows(true)), ReportDrawingTests.Rows(8)), 0, dpi);
        using var without = PageImage(Render(fonts, Tall(Rows(false)), ReportDrawingTests.Rows(8)), 0, dpi);

        // What is red is how much red there is over green, which does not depend on what the pixel is over, and is the same with the rule or without.
        Assert.True(Redness(without) > 0);
        Assert.InRange(Redness(with), Redness(without) * 0.98, Redness(without) * 1.02);
    }

    [Theory]
    [InlineData(96, "l", 6, 2)]
    [InlineData(150, "l", 6, 4)]
    [InlineData(96, "l", 6, 6)]
    [InlineData(150, "l", 6, 6)]
    [InlineData(96, ".", 6, 6)]
    [InlineData(150, ".", 6, 6)]
    [InlineData(96, "-", 6, 6)]
    [InlineData(150, "-", 6, 6)]
    public void A_narrow_letter_in_the_middle_of_a_thick_rule_is_over_it_in_every_row(int dpi, string letter, double size, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var x = ViewX(thickness);
        var red = BookshopOrder.Style(size) with { Color = Color.FromHex("#FF0000") };
        var text = Label(letter, x, 0, thickness, TallRow) with { Align = TextAlign.Center, Style = red };

        ReportSection Rows(bool rule) => Section(
            ReportSectionKind.Detail,
            TallRow,
            [Box(Pale, 0, 0, x, TallRow), .. rule ? new ReportElement[] { ViewRule(thickness, PaleGrey) } : [], text]);

        using var with = PageImage(Render(fonts, Tall(Rows(true)), ReportDrawingTests.Rows(8)), 0, dpi);
        using var without = PageImage(Render(fonts, Tall(Rows(false)), ReportDrawingTests.Rows(8)), 0, dpi);

        // The letter is red over the rule, and as red as it is without the rule: the rule is under it in all of the eight rows.
        Assert.True(Redness(without) > 0);
        Assert.InRange(Redness(with), Redness(without) * 0.9, Redness(without) * 1.1);
    }
}
