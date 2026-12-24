using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// A report prints the style of a text as it is, so an underlined text is underlined on every line of a box that grows; and the lines that run
/// through sections are cut at the letters, not at the underline, so they are where they are without it.
/// </summary>
public sealed partial class ReportDrawingTests
{
    [Theory]
    [InlineData(0)] // the letters run across the rule
    [InlineData(20)] // the rule is left of the letters
    public void An_underlined_box_that_grows_has_every_line_underlined_and_leaves_the_rules_as_they_are(double x)
    {
        using var fonts = TestFonts.Collection();
        var data = new ReportData(
            ["title", "text"],
            Enumerable.Range(1, 3)
                .Select(i => (IReadOnlyList<object?>)[$"Row {i:D2}", "A new paperback for the second shelf of the bookshop by the window"])
                .ToList());

        ReportResult Print(bool underline) => Render(fonts, Template(Section(
            ReportSectionKind.Detail,
            20,
            Column(20, stretch: true),
            Cell("text", x: x, width: 60) with { CanGrow = true, Style = BookshopOrder.Style() with { Color = Red, Underline = underline } })), data);

        var plain = Print(underline: false);
        var underlined = Print(underline: true);

        var items = Drawn.Lists(underlined)[0].Items;
        var rectangles = items.OfType<RectItem>().ToList();
        var baselines = items.OfType<GlyphRunItem>().Select(run => run.BaselineYFixed).Distinct().ToList();
        Assert.True(baselines.Count > 6); // each of the three boxes has grown
        // The underline of Noto Sans at 10 pt is 1 pt under the baseline and 0.5 pt thick, in the colour of the text.
        Assert.Equal(baselines.Select(baseline => (baseline + 64, 32, Red)), rectangles.Select(rect => (rect.YFixed, rect.HeightFixed, rect.Fill)));

        Assert.Equal(Verticals(plain), Verticals(underlined));
        Assert.Equal(Ops(plain), Ops(underlined, without: Op.Fill));
    }

    private static List<Op> Ops(ReportResult result, Op without) => Ops(result).Where(op => op != without).ToList();
}
