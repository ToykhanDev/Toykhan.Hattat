using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// The limit on the work of drawing what one drawing puts on a page. The tests look at the units that are counted and at what is refused, never at a
/// time. The page is A4 and, unless a test says otherwise, so is the box; the drawing is 1000 x 1414 units, so it fills the box.
/// </summary>
public class SvgCostTests
{
    private const string Sheet = "width=\"1000\" height=\"1414\" viewBox=\"0 0 1000 1414\"";
    private const string Full = "<rect width=\"1000\" height=\"1414\" fill=\"#F00\" fill-opacity=\".5\"/>";

    // A rectangle that is seen through, over the whole of an A4 box, takes a little more than a unit: 370 of them are accepted and no more.
    private const int MostRects = 370;

    private static readonly int PageWidth = Fixed.FromPoints(PageSize.A4.Width.Points);
    private static readonly int PageHeight = Fixed.FromPoints(PageSize.A4.Height.Points);

    private static DocumentImage Load(string content, string root = Sheet)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg xmlns=\"{SvgTrees.Namespace}\" {root}>{content}</svg>"));
        return DocumentImage.LoadSvg(stream);
    }

    // The units of a drawing in a box of the page; a box is the whole page unless given, in 1/64 pt.
    private static double Work(
        string content, string root = Sheet, (long X, long Y, long Width, long Height)? box = null, ImageFit fit = ImageFit.Contain)
    {
        var (x, y, width, height) = box ?? (0, 0, PageWidth, PageHeight);
        var drawing = Load(content, root).Drawing!;
        return SvgPlacer.Place(drawing, new SvgPlacement(x, y, width, height, fit, 1, 1, false, 255, PageWidth, PageHeight)).Cost;
    }

    private static string Times(int count, string content) => string.Concat(Enumerable.Repeat(content, count));

    private static string Each(int count, Func<int, FormattableString> content)
    {
        var text = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            text.Append(content(i).ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    // Numbers from 0 to below 1, the same in every run.
    private static Func<double> Numbers()
    {
        ulong state = 1;
        return () =>
        {
            state = unchecked((state * 6_364_136_223_846_793_005UL) + 1_442_695_040_888_963_407UL);
            return (state >> 11) * (1.0 / (1UL << 53));
        };
    }

    // One path of lines between points anywhere in a part of the drawing.
    private static string Scribble(int count, double width, double height, string attributes)
    {
        var next = Numbers();
        return $"<path {attributes} d=\"M0 0" + Each(count, _ => $"L{next() * width:0.##} {next() * height:0.##}") + "\"/>";
    }

    // One path of lines from the top of the drawing to its bottom and back.
    private static string Sweeps(int count, string attributes)
    {
        var next = Numbers();
        return $"<path {attributes} d=\"M0 0" + Each(count, i => $"L{next() * 1000:0.##} {(i % 2 == 0 ? 1414 : 0)}") + "\"/>";
    }

    private static string Coast(int commands, string attributes)
    {
        var next = Numbers();
        var y = 700.0;
        return $"<path {attributes} d=\"M10 700" + Each(commands - 1, i =>
        {
            y = Math.Clamp(y + (next() * 6) - 3, 100, 1300);
            return $"L{10 + (i * 980.0 / commands):0.##} {y:0.##}";
        }) + "\"/>";
    }

    private static Document Placed(FontCollection fonts, string content)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(PageSize.A4, Length.Pt(0)).AddImage(
            new ImageBox { Image = Load(content), Width = PageSize.A4.Width, Height = PageSize.A4.Height });
        return document;
    }

    private static void TooMuch(Action action) =>
        Assert.Contains("too much work to draw", Assert.Throws<HattatImageException>(action).Message, StringComparison.Ordinal);

    // ---- the limit -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_drawing_just_below_the_limit_is_accepted_and_one_just_above_it_is_refused()
    {
        using var fonts = TestFonts.Collection();

        Assert.InRange(Work(Times(MostRects, Full)), SvgCost.Limit - 2, SvgCost.Limit);
        Placed(fonts, Times(MostRects, Full));
        TooMuch(() => Work(Times(MostRects + 1, Full)));
        TooMuch(() => Placed(fonts, Times(MostRects + 1, Full)));
    }

    [Fact]
    public void The_same_drawing_is_accepted_in_a_small_box()
    {
        var small = (0L, 0L, 100L * 64, 100L * 64);

        Assert.InRange(Work(Times(MostRects + 1, Full), box: small), 0.1, 20);
    }

    [Fact]
    public void A_refused_drawing_leaves_the_page_and_the_warnings_as_they_were()
    {
        using var fonts = TestFonts.Collection();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4, Length.Pt(0));
        var image = Load("<text>Books</text>" + Times(MostRects + 1, Full));
        Assert.NotEmpty(image.Warnings);
        var before = DisplayListWriter.Write(document.BuildDisplayLists());

        TooMuch(() => page.AddImage(new ImageBox { Image = image, Width = PageSize.A4.Width, Height = PageSize.A4.Height }));

        Assert.Empty(document.Warnings);
        OrdinalAssert.Equal([before], [DisplayListWriter.Write(document.BuildDisplayLists())]);
    }

    [Theory]
    [InlineData("<path fill-rule=\"evenodd\" d=\"M1e308 0L-1e308 1e308L1e308 1e308L0 -1e308Z\"/>")]
    [InlineData("<path stroke=\"#000\" stroke-width=\"1e308\" stroke-miterlimit=\"1e308\" d=\"M0 0L1e308 1L0 1414\"/>")]
    [InlineData("<path transform=\"scale(1e300)\" stroke=\"#000\" stroke-width=\"1e300\" d=\"M0 0L1 1L0 1\"/>")]
    [InlineData("<g opacity=\".5\"><rect x=\"-1e300\" y=\"-1e300\" width=\"1e308\" height=\"1e308\" stroke=\"#000\"/></g>")]
    public void Numbers_without_end_do_not_make_the_sum_anything_but_a_number(string content) =>
        Assert.InRange(Work(content), 0, SvgCost.Limit);

    // ---- what is counted -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Only_the_part_that_a_covering_drawing_shows_is_counted()
    {
        // A drawing of 100 x 400 units that covers a square box shows the units 150 to 250 of its height.
        const string Tall = "width=\"100\" height=\"400\" viewBox=\"0 0 100 400\"";
        var square = (0L, 0L, (long)PageWidth, (long)PageWidth);

        var whole = Work("<rect width=\"100\" height=\"400\" fill-opacity=\".5\"/>", Tall, square, ImageFit.Cover);
        var shown = Work("<rect y=\"150\" width=\"100\" height=\"100\" fill-opacity=\".5\"/>", Tall, square, ImageFit.Cover);

        Assert.InRange(shown, 0.5, 1);
        Assert.Equal(shown, whole, 1e-9);
    }

    [Fact]
    public void What_is_beyond_the_page_is_not_counted()
    {
        var half = Work(Full, box: (PageWidth / 2, 0, PageWidth, PageHeight), fit: ImageFit.Stretch);
        var beyond = Work(Full, box: (PageWidth, PageHeight, PageWidth, PageHeight), fit: ImageFit.Stretch);

        Assert.InRange(half, 0.5, 0.6);
        Assert.InRange(beyond, 0, 0.01);
    }

    [Fact]
    public void A_box_larger_than_the_page_does_not_make_the_work_look_smaller()
    {
        // The box is ten times the page each way, so the page shows the tenth of the drawing at its corner.
        var huge = (0L, 0L, 10L * PageWidth, 10L * PageHeight);
        const string Corner = "<rect width=\"100\" height=\"141.4\" fill=\"#F00\" fill-opacity=\".5\"/>";

        Assert.InRange(Work(Times(MostRects, Corner), box: huge), SvgCost.Limit - 2, SvgCost.Limit);
        TooMuch(() => Work(Times(MostRects + 1, Corner), box: huge));
    }

    [Fact]
    public void A_paint_that_hides_what_is_under_it_takes_far_less_than_one_that_is_seen_through()
    {
        var hiding = Work(Times(100, "<rect width=\"1000\" height=\"1414\"/>"));
        var seenThrough = Work(Times(100, Full));

        Assert.InRange(hiding, 5, 15);
        Assert.InRange(seenThrough, 100, 120);
    }

    [Fact]
    public void Nothing_is_counted_for_a_paint_that_cannot_be_seen() =>
        Assert.InRange(Work(Times(1000, "<rect width=\"1000\" height=\"1414\" fill-opacity=\"0\"/>")), 0, 1);

    // ---- what a line reaches beyond its segments ------------------------------------------------------------------------------

    // Lines below the page, of which only a miter corner or a square end comes into it.
    private const string Spike =
        "<path d=\"M499.5 2130L500 2100L500.5 2130\" fill=\"none\" stroke=\"#f00\" stroke-opacity=\".5\" stroke-width=\"1000\""
        + " stroke-miterlimit=\"10000\"/>";

    private const string SquareEnd =
        "<path d=\"M500 7414l-10 10\" fill=\"none\" stroke=\"#f00\" stroke-opacity=\".5\" stroke-width=\"10000\""
        + " stroke-linecap=\"square\" stroke-linejoin=\"bevel\"/>";

    // One path of many parts, each at another place across the page.
    private static string OnePath(int count, string attributes, Func<double, FormattableString> part) =>
        $"<path fill=\"none\" stroke=\"#000\" {attributes} d=\"" + Each(count, i => part(10 + (i * 37 % 9800 / 10.0))) + "\"/>";

    [Theory]
    [InlineData(Spike, 208.91, 400)]
    [InlineData(SquareEnd, 158.23, 600)]
    public void Lines_outside_the_page_whose_corner_or_end_comes_into_it_are_counted(string line, double ofTwoHundred, int refused)
    {
        Assert.Equal(ofTwoHundred, Work(Times(200, line)), 0.01);
        TooMuch(() => Work(Times(refused, line)));
    }

    [Theory]
    [InlineData(1450, 12_000)]
    [InlineData(1300, 8000)]
    public void Many_sharp_miter_corners_in_one_path_cross_the_rows_that_their_tips_reach(int tip, int count)
    {
        var corners = OnePath(count, "stroke-width=\"40\" stroke-miterlimit=\"10000\"", x => $"M{x - .5} {tip + 30}L{x} {tip}L{x + .5} {tip + 30}");

        TooMuch(() => Work(corners));
    }

    // The sharp corner is at the middle point, at the start of a closed part, at the end of its closing line, where the line comes back to the
    // start before it is closed, and at the start and the end of a curve. {3} and {4} are far to the left and to the right of it.
    [Theory]
    [InlineData("M{0} 2130L{1} 2100L{2} 2130")]
    [InlineData("M{2} 2130L{1} 2100L{0} 2130")]
    [InlineData("M{1} 2100L{2} 2130L{0} 2130Z")]
    [InlineData("M{2} 2130L{0} 2130L{1} 2100Z")]
    [InlineData("M{1} 2100L{2} 2130L{0} 2130L{1} 2100Z")]
    [InlineData("M{0} 2130L{1} 2100C{2} 2130 {4} 2130 {4} 2130")]
    [InlineData("M{0} 2130L{1} 2100C{1} 2100 {2} 2130 {4} 2130")]
    [InlineData("M{3} 2130C{3} 2130 {0} 2130 {1} 2100L{2} 2130")]
    [InlineData("M{3} 2130C{0} 2130 {1} 2100 {1} 2100L{2} 2130")]
    [InlineData("M{0} 2130L{1} 2100L{1} 2100L{2} 2130")]
    public void Every_sharp_corner_of_a_line_counts_the_rows_up_to_its_tip(string part)
    {
        var corners = OnePath(4000, "stroke-width=\"40\" stroke-miterlimit=\"10000\"", x => Part(part, x - .5, x, x + .5, x - 10, x + 10));

        Assert.InRange(Work(corners), 120, 125);
    }

    // The renderer draws a curve that is all but a straight line as lines, whose directions its handles do not tell. These curves leave the corner
    // the way they came in, by their handles, and the renderer draws a corner that reaches the top of the page.
    [Fact]
    public void A_curve_that_is_all_but_straight_counts_its_corners_up_to_the_miter_limit()
    {
        var corners = OnePath(
            4000, "stroke-width=\"40\" stroke-miterlimit=\"10000\"",
            x => $"M{x - .828} 1480L{x} 1450C{x - .024} 1450.054 {x + 21.298} 1453.116 {x + 21.417} 1453.08");

        TooMuch(() => Work(corners));
    }

    [Theory]
    [InlineData("stroke-miterlimit=\"50\"")]
    [InlineData("stroke-linejoin=\"round\" stroke-miterlimit=\"10000\"")]
    [InlineData("stroke-linejoin=\"bevel\" stroke-miterlimit=\"10000\"")]
    public void A_corner_that_is_cut_off_or_round_has_no_tip(string attributes)
    {
        // The corners turn so far that their tips are 60 times half the width away.
        var corners = OnePath(4000, "stroke-width=\"40\" " + attributes, x => $"M{x - .5} 2130L{x} 2100L{x + .5} 2130");

        Assert.InRange(Work(corners), 0, 5);
    }

    // Square ends make the renderer look at the directions of a line; they do not give a bevel corner a tip.
    [Fact]
    public void Square_ends_give_no_tip_to_a_corner_that_is_cut_off()
    {
        string Corners(string cap) => OnePath(
            1000, "stroke-width=\"40\" stroke-linejoin=\"bevel\" stroke-miterlimit=\"10000\" stroke-linecap=\"" + cap + "\"",
            x => $"M{x - .5} 1330L{x} 1300L{x + .5} 1330");

        Assert.Equal(Work(Corners("butt")), Work(Corners("square")), 1.0);
    }

    // A curve has a corner at its ends only, however sharply its control points turn; and a closed part has no square ends.
    [Theory]
    [InlineData("stroke-width=\"40\" stroke-miterlimit=\"10000\"", "M{3} 2130C{0} 2130 {1} 2100 {2} 2130")]
    [InlineData("stroke-width=\"10000\" stroke-linecap=\"square\" stroke-linejoin=\"bevel\"", "M{1} 7414L{3} 7424Z")]
    public void There_is_no_tip_within_a_curve_and_no_square_end_of_a_closed_part(string attributes, string part)
    {
        var lines = OnePath(4000, attributes, x => Part(part, x - .5, x, x + .5, x - 10));

        Assert.InRange(Work(lines), 0, 10);
    }

    // The curve leaves the corner in the first and arrives at it in the second: either end of it counts.
    [Theory]
    [InlineData("M{0} 1480L{1} 1450C{2} 1450.054 {3} 1453.116 {4} 1453.08")]
    [InlineData("M{4} 1453.08C{3} 1453.116 {2} 1450.054 {1} 1450L{0} 1480")]
    public void Each_end_of_a_curve_that_is_all_but_straight_counts_up_to_the_miter_limit(string part)
    {
        var corners = OnePath(
            1000, "stroke-width=\"40\" stroke-miterlimit=\"10000\"", x => Part(part, x - .828, x, x - .024, x + 21.298, x + 21.417));

        Assert.InRange(Work(corners), 130, 135);
    }

    [Fact]
    public void A_sharp_corner_far_beside_the_page_is_not_counted()
    {
        var corners = "<path fill=\"none\" stroke=\"#000\" stroke-width=\"40\" stroke-miterlimit=\"100\" d=\"M0 0L10 10"
            + Each(4000, _ => $"M-9000 1450L-9000.5 1420L-9001 1450") + "\"/>";

        Assert.InRange(Work(corners), 0, 5);
    }

    // A square end of a slanted line reaches the square root of 2 times half the width: at its start, at its end and, on a dashed line, at the ends
    // of the dashes in a closed part.
    [Theory]
    [InlineData("M{1} 7414L{0} 7424", "")]
    [InlineData("M{0} 7424L{1} 7414", "")]
    [InlineData("M{1} 7414L{1} 7414L{0} 7424L{0} 7424", "")]
    [InlineData("M{1} 7414L{0} 7424Z", "stroke-dasharray=\"100000\"")]
    public void A_square_end_counts_the_rows_up_to_its_corner(string part, string dashes)
    {
        var attributes = "stroke-width=\"10000\" stroke-linecap=\"square\" stroke-linejoin=\"bevel\" " + dashes;
        var ends = OnePath(20_000, attributes, x => Part(part, x - 10, x));

        TooMuch(() => Work(ends));
    }

    private static FormattableString Part(string form, params double[] at) =>
        FormattableStringFactory.Create(form, [.. at.Cast<object>()]);

    // ---- real drawings take a third of the limit at most ----------------------------------------------------------------------

    [Fact]
    public void A_hundred_rectangles_that_are_seen_through_over_the_page_fit_well() =>
        Assert.InRange(Work(Times(100, Full)), 100, SvgCost.Limit / 3);

    [Fact]
    public void Sixty_two_faded_groups_within_each_other_fit_well() =>
        Assert.InRange(
            Work(Times(62, "<g opacity=\".99\">") + "<rect width=\"1000\" height=\"1414\"/>" + Times(62, "</g>")), 100, SvgCost.Limit / 3);

    [Fact]
    public void A_map_of_twenty_thousand_small_shapes_fits_well()
    {
        var map = Each(20_000, i => $"<path d=\"M{i % 141 * 7} {i / 141 * 9.9:0.#}h6v8h-6z\" fill=\"#6A6\" stroke=\"#000\" stroke-width=\".3\"/>");

        Assert.InRange(Work(map), 20, SvgCost.Limit / 3);
    }

    [Fact]
    public void Three_thousand_small_circles_that_are_seen_through_fit_well()
    {
        var circles = Each(
            3000, i => $"<circle cx=\"{(i % 50 * 20) + 10}\" cy=\"{(i / 50 * 23) + 10}\" r=\"8\" fill=\"#00F\" stroke=\"#000\" opacity=\".5\"/>");

        Assert.InRange(Work(circles), 5, SvgCost.Limit / 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fill=\"none\" stroke=\"#000\"")]
    public void Two_thousand_lines_over_the_height_of_the_page_in_one_path_fit_well(string attributes) =>
        Assert.InRange(Work(Sweeps(2000, attributes)), 80, SvgCost.Limit / 3);

    [Fact]
    public void Two_thousand_thin_slanted_lines_that_are_seen_through_fit_well()
    {
        var lines = Each(
            2000, i => $"<path d=\"M{i % 500} 0L{(i % 500) + 500} 1414\" fill=\"none\" stroke=\"#000\" stroke-width=\".5\" stroke-opacity=\".5\"/>");

        Assert.InRange(Work(lines), 60, SvgCost.Limit / 3);
    }

    [Theory]
    [InlineData("fill=\"none\" stroke=\"#000\"")]
    [InlineData("fill=\"#CCD\" stroke=\"#000\"")]
    public void A_coastline_of_fifty_thousand_commands_fits_well(string attributes) =>
        Assert.InRange(Work(Coast(50_000, attributes)), 5, SvgCost.Limit / 3);

    // ---- drawings that take minutes --------------------------------------------------------------------------------------------

    [Fact]
    public void Five_thousand_lines_over_the_height_of_the_page_in_one_path_are_about_the_limit()
    {
        Assert.InRange(Work(Sweeps(4000, "")), 250, SvgCost.Limit);
        TooMuch(() => Work(Sweeps(5000, "")));
        Assert.InRange(Work(Sweeps(4000, "fill=\"none\" stroke=\"#000\"")), 250, SvgCost.Limit);
        TooMuch(() => Work(Sweeps(5500, "fill=\"none\" stroke=\"#000\"")));
    }

    [Fact]
    public void Tens_of_thousands_of_rectangles_that_are_seen_through_are_refused() => TooMuch(() => Work(Times(49_998, Full)));

    [Theory]
    [InlineData("fill-rule=\"evenodd\"", 30_000, 1000, 700)]
    [InlineData("fill-rule=\"evenodd\"", 20_000, 1000, 1414)]
    public void Edges_that_cross_over_the_page_are_refused(string attributes, int count, double width, double height) =>
        TooMuch(() => Work(Scribble(count, width, height, attributes)));

    [Theory]
    [InlineData("", 250_000)]
    [InlineData("fill=\"none\" stroke=\"#000\"", 100_000)]
    [InlineData("fill=\"none\" stroke=\"#000\" stroke-linejoin=\"round\" stroke-linecap=\"round\"", 100_000)]
    public void Edges_piled_up_in_a_few_rows_are_refused(string attributes, int count)
    {
        TooMuch(() => Work(Scribble(count, 2, 2, attributes)));

        // One point far from the others does not hide that they are piled up.
        var far = Scribble(count, 2, 2, attributes).Replace("\"/>", "L0 0L1 1414L2 0\"/>", StringComparison.Ordinal);
        TooMuch(() => Work(far));
    }

    [Fact]
    public void Faded_groups_count_the_layer_that_each_has()
    {
        var layers = Times(200, "<g opacity=\".5\"><rect width=\"1000\" height=\"1414\"/></g>");

        TooMuch(() => Work(layers));
        Assert.InRange(Work(Times(200, "<g><rect width=\"1000\" height=\"1414\"/></g>")), 0, 30);
    }
}
