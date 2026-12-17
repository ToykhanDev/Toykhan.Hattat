using SkiaSharp;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What the reader of the page sees where a rule runs through several sections. The side edges of the rules here are not on whole pixels, and neither
/// are the heights at which the sections meet, so a rule that is drawn in pieces shows it: a row of pixels that is half the end of one piece and half
/// the beginning of the next is paler than the rest, and a row that is covered twice is darker. The rule must have the pixels of one line.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // A section height that is a whole number of units (a multiple of 1/8 pt), so that a page with one tall line and a page with a line in each of
    // three sections have their edges at the same places.
    private const double Rung = 40.125;

    // The colours of the pixels of one column of the page image, from the top of the page to the bottom.
    private static List<SKColor> PixelsOfColumn(SKBitmap bitmap, int column) =>
        Enumerable.Range(0, bitmap.Height).Select(row => bitmap.GetPixel(column, row)).ToList();

    private static SKBitmap Image(ReportResult result, int dpi) =>
        SKBitmap.Decode(result.Document.RenderPage(0, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");

    // How far a place of the page, in points, is into its pixel: 0.5 is the middle of a pixel, and 0 or near 1 is on the edge of one.
    private static double IntoPixel(double points, int dpi)
    {
        var pixels = points * dpi / 72.0;
        return pixels - Math.Floor(pixels);
    }

    // The left margin of the pages of the tests, in points: the left edge of a rule on the page is this and its X.
    private const double MarginPt = 20;

    // X and thickness of a rule, in points from the left margin. At 96 and at 150 dpi the left edge, the right edge and the two places where the
    // sections meet are each between a tenth and nine tenths into a pixel.
    public static TheoryData<int, double, double> RuleGeometries => new()
    {
        { 150, 12.37, 0.8 },
        { 96, 12.37, 0.8 },
        { 150, 12.37, 1.1 },
        { 96, 12.37, 1.1 },
        { 150, 14.62, 0.75 },
        { 96, 14.62, 0.75 },
        { 150, 10.3, 2.2 },
        { 96, 10.3, 2.2 },
    };

    [Theory]
    [MemberData(nameof(RuleGeometries))]
    public void A_rule_of_three_sections_has_the_same_pixels_in_every_row_along_it_and_the_pixels_of_one_line(int dpi, double x, double thickness)
    {
        using var fonts = TestFonts.Collection();

        // The page has to be a hard case: the side edges of the rule and the places where the sections meet are in the middle of pixels.
        Assert.InRange(IntoPixel(MarginPt + x, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + x + thickness, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + Rung, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + (2 * Rung), dpi), 0.1, 0.9);

        var table = Render(fonts, Template(Section(ReportSectionKind.Detail, Rung, Rule(Rung, x, thickness, Black))), Rows(3));
        var single = Render(fonts, Template(Section(ReportSectionKind.Detail, 3 * Rung, Rule(3 * Rung, x, thickness, Black))), Rows(1));
        using var shown = Image(table, dpi);
        using var reference = Image(single, dpi);

        // The first row of pixels that the rule covers all of, and the last: the rows at the two ends are covered in part by the ends of the rule.
        var first = (int)Math.Ceiling(MarginPt * dpi / 72.0);
        var last = (int)Math.Floor((MarginPt + (3 * Rung)) * dpi / 72.0) - 1;
        var columns = new[] { x, x + (thickness / 2), x + thickness }
            .Select(edge => (int)Math.Floor((MarginPt + edge) * dpi / 72.0))
            .Distinct()
            .ToList();
        foreach (var column in columns)
        {
            var along = PixelsOfColumn(shown, column).Skip(first).Take(last - first + 1).ToList();
            Assert.Single(along.Distinct());
            Assert.Equal(PixelsOfColumn(reference, column), PixelsOfColumn(shown, column));
        }
    }

    [Theory]
    [InlineData(150)]
    [InlineData(96)]
    public void A_page_where_black_lines_cross_a_rule_of_three_sections_is_the_page_where_the_rule_is_one_line_drawn_before_them(int dpi)
    {
        using var fonts = TestFonts.Collection();
        const double x = 12.37;
        const double thickness = 4.75;
        Assert.InRange(IntoPixel(MarginPt + x, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + Rung, dpi), 0.1, 0.9);

        // Each row has a grey line down its whole height and a black line of 1 pt across the foot of it, over the grey one. The page that it is
        // compared with has the grey line once, and the black lines after it.
        var table = Render(fonts, Template(
            Section(ReportSectionKind.Detail, Rung, Rule(Rung, x, thickness, PaleGrey), Bar(Rung - 1, 1, x: 0, length: 100))), Rows(3));
        var single = Render(fonts, Template(Section(
            ReportSectionKind.Detail,
            3 * Rung,
            Rule(3 * Rung, x, thickness, PaleGrey),
            Bar(Rung - 1, 1, x: 0, length: 100),
            Bar((2 * Rung) - 1, 1, x: 0, length: 100),
            Bar((3 * Rung) - 1, 1, x: 0, length: 100))), Rows(1));

        using var shown = Image(table, dpi);
        using var reference = Image(single, dpi);

        Assert.Equal(reference.Bytes, shown.Bytes);
    }
}
