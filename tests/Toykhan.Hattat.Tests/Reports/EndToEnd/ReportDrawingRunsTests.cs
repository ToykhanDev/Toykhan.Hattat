using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// A rule that runs through several sections: the opaque vertical lines that go on from one another on a page (the same left edge, thickness and
/// color, and one begins where the other ends, or one unit, 1/65,536 pt, below it) are drawn as one line from the top of the first to the end of the
/// last. What the lines go on from is here; what paints over them or under them, and so where the one line is drawn, is in the tests of the paint.
/// </summary>
public sealed partial class ReportDrawingTests
{
    private const double Unit = 1.0 / ReportUnits.PerPoint;
    private static readonly Color PaleGrey = Color.FromHex("#B0B0B0");

    // A vertical rule that starts at the top of its section and is as long as the section is high, unless it is told otherwise.
    private static LineElement Rule(
        double length,
        double x = 10,
        double thickness = 4,
        Color? color = null,
        double y = 0,
        bool stretch = false) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Orientation = LineOrientation.Vertical,
        Length = Length.Pt(length),
        Thickness = Length.Pt(thickness),
        Color = color ?? Red,
        StretchToSection = stretch,
    };

    // A column line of a section that is 100 pt high, as the tables of the paint have it: pale, opaque, 4 pt wide from 10 pt, as long as the section.
    private static LineElement Column(double length = 100, double y = 0, bool stretch = false) => Rule(length, 10, 4, PaleGrey, y, stretch);

    // A horizontal line: where it is put, how thick it is, and how wide.
    private static LineElement Bar(double y, double thickness, double x = 0, double length = 100, Color? color = null) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Length = Length.Pt(length),
        Thickness = Length.Pt(thickness),
        Color = color ?? Black,
    };

    private static RectangleElement Frame(
        double x,
        double y,
        double width,
        double height,
        Color? stroke,
        double strokeWidth,
        Color? fill = null) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Width = Length.Pt(width),
        Height = Length.Pt(height),
        Stroke = stroke ?? Color.Transparent,
        StrokeWidth = Length.Pt(strokeWidth),
        Fill = fill ?? Color.Transparent,
    };

    private static ReportSection Rows100(params ReportElement[] elements) => Section(ReportSectionKind.Detail, 100, elements);

    // The vertical lines of a page as (top, bottom) in 1/64 of a point under the top margin, in the order of drawing: the horizontal ones are left
    // out. With a color, only the lines of that color.
    private static List<(int Top, int Bottom)> Verticals(ReportResult result, int page = 0, Color? color = null) =>
        Drawn.Lines(Drawn.Lists(result)[page])
            .Where(line => line.X1Fixed == line.X2Fixed && (color is null || line.Color.Equals(color.Value)))
            .Select(line => (line.Y1Fixed - Margin, line.Y2Fixed - Margin))
            .ToList();

    private static (int Top, int Bottom) Span(double topPt, double bottomPt) => (Drawn.Fixed(topPt), Drawn.Fixed(bottomPt));

    // A template on a page of 595 x 842 pt, so that the content area, which is 802 pt high with the margins of 20 pt, is a whole number of points
    // and a section can end where the page footer begins.
    private static ReportTemplate WholePage(params ReportSection[] sections) =>
        Template(sections) with { PageSize = new PageSize(Length.Pt(595), Length.Pt(842)) };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    public void Lines_that_go_on_from_one_another_are_one_line_from_the_top_of_the_first_to_the_end_of_the_last(int rows)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100)));

        var result = Render(fonts, template, Rows(rows));

        Assert.Equal([Span(0, 100 * rows)], Verticals(result));
    }

    [Fact]
    public void A_line_of_a_section_that_has_grown_and_a_line_that_stretches_with_it_are_one_line_with_the_whole_span()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Section(ReportSectionKind.Detail, 100, growing, Rule(100, stretch: true)));

        var result = Render(fonts, template, Rows(2));

        // The text has grown by 20 pt and the line with the section, which is 120 pt high now: the second section begins at 120, where the line of
        // the first ends.
        Assert.Equal([Span(0, 240)], Verticals(result));
        Assert.Single(Drawn.Lines(Drawn.Lists(result)[0]));
    }

    [Fact]
    public void Three_sections_one_of_which_has_grown_are_one_line_with_the_whole_span()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 60, Rule(60)),
            Section(ReportSectionKind.Detail, 100, growing, Rule(100, stretch: true)));

        var result = Render(fonts, template, Rows(2));

        Assert.Equal([Span(0, 300)], Verticals(result));
        Assert.Single(Drawn.Lines(Drawn.Lists(result)[0]));
    }

    public static TheoryData<string, string, double, double, bool> LinesThatAreNotOne => new()
    {
        { "#FF0000", "#FF0000", 10, 4, true },
        { "#FF0000", "#0000FF", 10, 4, false },
        { "#FF0000", "#FF0001", 10, 4, false },
        { "#FF0001", "#FF0000", 10, 4, false },
        { "#FF0000", "#FF0000", 10 + Unit, 4, false },
        { "#FF0000", "#FF0000", 10 - Unit, 4, false },
        { "#FF0000", "#FF0000", 11, 4, false },
        { "#FF0000", "#FF0000", 10, 4 + Unit, false },
        { "#FF0000", "#FF0000", 10, 4 - Unit, false },
        { "#FF0000", "#FF0000", 10, 5, false },
        { "#FF000080", "#FF000080", 10, 4, false },
        { "#FF000080", "#FF0000", 10, 4, false },
        { "#FF0000", "#FF000080", 10, 4, false },
        { "#FF0000FE", "#FF0000FE", 10, 4, false },
    };

    [Theory]
    [MemberData(nameof(LinesThatAreNotOne))]
    public void Lines_that_differ_in_the_left_edge_thickness_or_color_by_the_least_step_or_are_not_opaque_stay_two_lines(
        string above,
        string below,
        double x,
        double thickness,
        bool one)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 50, Rule(50, color: Color.FromHex(above))),
            Section(ReportSectionKind.Detail, 50, Rule(50, x, thickness, Color.FromHex(below))));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal(one ? [Span(0, 100)] : [Span(0, 50), Span(50, 100)], Verticals(result));
    }

    [Fact]
    public void A_gap_of_one_unit_goes_on()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 - Unit)),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        // The line above ends a unit before its section does. A unit is less than a 1/64 of a point, so the page cannot tell, and the line below,
        // which begins where the section does, goes on from it.
        Assert.Equal([Span(0, 150)], Verticals(result));
    }

    [Fact]
    public void A_line_that_begins_one_unit_under_where_the_line_above_ends_goes_on()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100)),
            Section(ReportSectionKind.Detail, 50, Rule(50 - Unit, y: Unit)));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal([Span(0, 150)], Verticals(result));
    }

    [Fact]
    public void An_overlap_of_one_unit_does_not_go_on()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 + Unit)),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        var lines = Verticals(result);
        Assert.Equal(2, lines.Count);
        Assert.Equal(Drawn.Fixed(100), lines[1].Top);
    }

    [Fact]
    public void A_gap_of_two_units_does_not_go_on()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 - (2 * Unit))),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        var lines = Verticals(result);
        Assert.Equal(2, lines.Count);
        Assert.Equal(Drawn.Fixed(100), lines[1].Top);
    }

    [Theory]
    [InlineData(10, 5, 15)]
    [InlineData(5, 15, 20)]
    [InlineData(3, 7, 10)]
    [InlineData(0, 15, 15)]
    [InlineData(7, 11, 18)]
    public void A_line_that_is_designed_in_millimetres_to_end_where_its_section_does_goes_on_whatever_the_rounding(
        double y,
        double length,
        double section)
    {
        // Y, length and height are each rounded down to a unit, so the sum of the first two may be a unit short of the third. The line of the next
        // section, which begins at 0 and goes as far as that section does, must go on from this one all the same.
        using var fonts = TestFonts.Collection();
        var template = Template(
            Mm(ReportSectionKind.ReportHeader, section, Ruler(y, length)),
            Mm(ReportSectionKind.Detail, 8, Ruler(0, 8)));

        var result = Render(fonts, template, Rows(1));

        Assert.Single(Verticals(result));
    }

    [Fact]
    public void Every_whole_millimetre_design_of_a_line_that_ends_with_its_section_goes_on()
    {
        // The same for the pairs of Y and length from 1 to 20 mm whose sum is a section height of up to 40 mm: no pair is left in two lines.
        using var fonts = TestFonts.Collection();
        var apart = new List<string>();
        for (var y = 1; y <= 20; y++)
        {
            for (var length = 1; length <= 20; length++)
            {
                var template = Template(
                    Mm(ReportSectionKind.ReportHeader, y + length, Ruler(y, length)),
                    Mm(ReportSectionKind.Detail, 8, Ruler(0, 8)));
                if (Verticals(Render(fonts, template, Rows(1))).Count != 1)
                {
                    apart.Add($"{y}+{length}");
                }
            }
        }

        Assert.Empty(apart);
    }

    private static LineElement Ruler(double yMm, double lengthMm) => Rule(1) with { Y = Length.Mm(yMm), Length = Length.Mm(lengthMm) };

    private static ReportSection Mm(ReportSectionKind kind, double heightMm, params ReportElement[] elements) =>
        new() { Kind = kind, Height = Length.Mm(heightMm), Elements = elements };

    // ---- which line goes on from which ------------------------------------------------------------------------------------------------

    [Fact]
    public void Of_two_lines_that_end_where_a_line_begins_the_one_that_is_drawn_first_is_the_one_that_it_goes_on_from()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100), Rule(50, y: 50)),
            Section(ReportSectionKind.Detail, 100, Rule(100)));

        var result = Render(fonts, template, Rows(1));

        // The line of the detail goes on from the first of the two (0 to 100) and not from the second (50 to 100): the one line is drawn where the
        // first of its pieces is, and the second line of the header is alone.
        Assert.Equal([Span(0, 200), Span(50, 100)], Verticals(result));
    }

    [Fact]
    public void Of_two_lines_that_begin_where_a_line_ends_the_one_that_is_drawn_first_is_the_one_that_goes_on_from_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100)),
            Section(ReportSectionKind.Detail, 100, Rule(100), Rule(50)));

        var result = Render(fonts, template, Rows(1));

        // The line of the header goes on to the first line of the detail (100 to 200) and not to the second (100 to 150), which is alone.
        Assert.Equal([Span(0, 200), Span(100, 150)], Verticals(result));
    }

    [Fact]
    public void Each_line_is_in_one_chain_at_most_and_the_first_of_each_pair_goes_with_the_first_of_the_other()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100), Rule(50, y: 50)),
            Section(ReportSectionKind.Detail, 100, Rule(100), Rule(50)));

        var result = Render(fonts, template, Rows(1));

        // Two lines end at 100 (0 to 100, 50 to 100) and two begin there (100 to 200, 100 to 150): the first of each pair goes with the first, and
        // the second with the second, and not across, and no line is in two chains.
        Assert.Equal([Span(0, 200), Span(50, 150)], Verticals(result));
    }

    [Fact]
    public void Of_two_lines_that_are_equal_in_every_row_each_goes_on_from_the_one_of_its_place_in_the_order_of_drawing()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Rule(100), Rule(100)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300), Span(0, 300)], Verticals(result));
    }

    [Fact]
    public void The_report_header_the_page_header_the_body_and_the_page_footer_are_one_line_where_each_goes_on_from_the_one_above()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.ReportHeader, 40, Rule(40)),
            Section(ReportSectionKind.PageHeader, 60, Rule(60)),
            Section(ReportSectionKind.Detail, 125, Rule(125)),
            Section(ReportSectionKind.PageFooter, 77, Rule(77)));

        var result = Render(fonts, template, Rows(5));

        // The report header (40) and the page header (60) are 100 pt, and the five rows go to 725, where the page footer, which is 77 pt high at the
        // foot of the content area (802), begins.
        Assert.Equal([Span(0, 802)], Verticals(result));
    }

    [Fact]
    public void A_page_footer_that_does_not_begin_where_the_body_ends_is_a_line_of_its_own()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.ReportHeader, 40, Rule(40)),
            Section(ReportSectionKind.PageHeader, 60, Rule(60)),
            Section(ReportSectionKind.Detail, 125, Rule(125)),
            Section(ReportSectionKind.PageFooter, 52, Rule(52)));

        var result = Render(fonts, template, Rows(2));

        // The body ends at 350 and the page footer is at the foot of the page, from 750.
        Assert.Equal([Span(0, 350), Span(750, 802)], Verticals(result));
    }

    [Fact]
    public void The_header_of_a_group_that_is_printed_again_on_the_next_page_is_one_line_with_the_page_header_and_the_rows_under_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 50, Rule(50)),
            Group(ReportSectionKind.GroupHeader, 50, repeat: true, Rule(50)),
            Section(ReportSectionKind.Detail, 300, Rule(300))) with
        {
            Groups = [TemplateSamples.Key("g")],
        };
        var rows = Enumerable.Range(1, 3).Select(i => (IReadOnlyList<object?>)["a", $"Row {i}"]).ToList();

        var result = Render(fonts, template, new ReportData(["g", "title"], rows));

        // Page 1: the page header, the header of the group and two rows (700 pt). Page 2: the page header, the header of the group again, and the
        // third row (400 pt). Each page has one line, and the two do not go on from one another.
        Assert.Equal(2, Drawn.Lists(result).Count);
        Assert.Equal([Span(0, 700)], Verticals(result));
        Assert.Equal([Span(0, 400)], Verticals(result, 1));
    }

    [Fact]
    public void Two_lines_of_one_section_that_go_on_from_one_another_are_one_line_in_every_row()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(50), Rule(50, y: 50)));

        Assert.Equal([Span(0, 100)], Verticals(Render(fonts, template, Rows(1))));
        Assert.Equal([Span(0, 300)], Verticals(Render(fonts, template, Rows(3))));
    }

    [Fact]
    public void A_line_of_one_page_does_not_go_on_from_a_line_of_the_page_before_and_each_page_has_one_line_of_its_own()
    {
        using var fonts = TestFonts.Collection();

        // The report header (page 1 only) is a line from 0 to 100, and the page header, which is under it on that page, has no line. On page 2 the
        // page header is at the top, and the first row of the body, with a line, begins at 100, where the line of the report header ended on page
        // 1: it does not go on from it.
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100)),
            Section(ReportSectionKind.PageHeader, 100, Label("Page")),
            Section(ReportSectionKind.Detail, 350, Rule(350)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(2, Drawn.Lists(result).Count);
        Assert.Equal([Span(0, 100), Span(200, 550)], Verticals(result));
        Assert.Equal([Span(100, 800)], Verticals(result, 1));
    }

    [Fact]
    public void The_rows_of_a_report_of_many_pages_are_one_line_on_each_page_and_none_goes_across()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100)));

        var result = Render(fonts, template, Rows(20));

        // Eight rows of 100 pt are on a page of 802 pt.
        Assert.Equal(3, Drawn.Lists(result).Count);
        Assert.Equal([Span(0, 800)], Verticals(result));
        Assert.Equal([Span(0, 800)], Verticals(result, 1));
        Assert.Equal([Span(0, 400)], Verticals(result, 2));
    }

    [Fact]
    public void A_line_that_is_not_opaque_is_drawn_as_it_is_and_no_line_goes_on_from_it_or_to_it()
    {
        using var fonts = TestFonts.Collection();
        var translucent = Color.FromHex("#FF000080");
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100, color: translucent)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result));
    }

    [Fact]
    public void A_horizontal_line_is_drawn_as_it_is_and_does_not_take_part()
    {
        using var fonts = TestFonts.Collection();
        var horizontal = new LineElement { X = Length.Pt(10), Y = Length.Pt(0), Length = Length.Pt(50), Thickness = Length.Pt(4), Color = Red };
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100), horizontal));

        var result = Render(fonts, template, Rows(2));

        // The one line is drawn where the rule of the first row is, and the rule of the second row draws nothing; the horizontal lines, which are
        // centred 2 pt below the top of each row, are where they were.
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(
            [
                (Margin + Drawn.Fixed(12), Y(0), Margin + Drawn.Fixed(12), Y(200), Drawn.Fixed(4)),
                (Margin + Drawn.Fixed(10), Y(2), Margin + Drawn.Fixed(60), Y(2), Drawn.Fixed(4)),
                (Margin + Drawn.Fixed(10), Y(102), Margin + Drawn.Fixed(60), Y(102), Drawn.Fixed(4)),
            ],
            lines.Select(Shape));
    }

    // ---- the warnings and their order -------------------------------------------------------------------------------------------------

    [Fact]
    public void The_warnings_of_the_page_header_the_body_and_the_page_footer_come_in_the_order_in_which_the_page_is_made_with_lines_in_each()
    {
        using var fonts = TestFonts.Collection();
        var narrow = Label("A text that does not fit the box", x: 30, y: 0, width: 20, height: 12);
        var template = Template(
            Section(ReportSectionKind.PageHeader, 30, Column(30), narrow),
            Section(ReportSectionKind.Detail, 400, Column(400), Number("{page} of {pages}", 5) with { X = Length.Pt(30), Y = Length.Pt(40) }),
            Section(ReportSectionKind.PageFooter, 30, Column(30), narrow with { Y = Length.Pt(10) }, Picture(60, 0, 20, 20, "none")));

        var result = Render(fonts, template, Rows(2), options => options with { Images = _ => null });

        // The page header is laid out first, and its text is cut. The page number of the body is cut when the page is drawn, under it. The page
        // footer is laid out last: its text is cut, and its picture is not found. Both pages say it, so each has the count of 2.
        Assert.Equal(2, Drawn.Lists(result).Count);
        Assert.Equal(
            [
                (ReportWarningKind.TextCut, 2),
                (ReportWarningKind.TextCut, 2),
                (ReportWarningKind.TextCut, 2),
                (ReportWarningKind.MissingImage, 2),
            ],
            result.Warnings.Select(warning => (warning.Kind, warning.Count)));
        OrdinalAssert.Equal(
            [ReportPaths.Element(0, 1), ReportPaths.Element(1, 1), ReportPaths.Element(2, 1), ReportPaths.Element(2, 2)],
            result.Warnings.Select(warning => warning.Path));
    }

    [Fact]
    public void In_a_band_the_pictures_that_are_missing_are_said_before_the_page_numbers_that_are_cut_in_the_page_header_and_in_the_page_footer()
    {
        using var fonts = TestFonts.Collection();

        // The page number is before the picture in the template, so that the order of the elements is not what the warnings follow.
        var numberAndPicture = new ReportElement[] { Number("{page} of {pages}", 5) with { X = Length.Pt(30) }, Picture(60, 0, 20, 20, "none") };
        var template = Template(
            Section(ReportSectionKind.PageHeader, 30, numberAndPicture),
            Section(ReportSectionKind.Detail, 400, Column(400)),
            Section(ReportSectionKind.PageFooter, 30, numberAndPicture));

        var result = Render(fonts, template, Rows(2), options => options with { Images = _ => null });

        // In each band the pictures are looked for first, and the page numbers are fitted in their boxes after them; both pages say all of it.
        Assert.Equal(2, Drawn.Lists(result).Count);
        Assert.Equal(
            [
                (ReportWarningKind.MissingImage, 2),
                (ReportWarningKind.TextCut, 2),
                (ReportWarningKind.MissingImage, 2),
                (ReportWarningKind.TextCut, 2),
            ],
            result.Warnings.Select(warning => (warning.Kind, warning.Count)));
        OrdinalAssert.Equal(
            [ReportPaths.Element(0, 1), ReportPaths.Element(0, 0), ReportPaths.Element(2, 1), ReportPaths.Element(2, 0)],
            result.Warnings.Select(warning => warning.Path));
    }

    [Fact]
    public void The_warnings_of_the_page_numbers_of_the_report_header_come_before_those_of_the_page_header_that_is_laid_out_for_the_page()
    {
        using var fonts = TestFonts.Collection();
        var narrow = Label("A text that does not fit the box", x: 30, y: 0, width: 20, height: 12);
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 30, Number("{page} of {pages}", 5) with { X = Length.Pt(30) }),
            Section(ReportSectionKind.PageHeader, 30, narrow),
            Section(ReportSectionKind.Detail, 100, Column(100)));

        var result = Render(fonts, template, Rows(2));

        // The report header is put on the page before the page header is laid out: the number of the report header is said first.
        Assert.Equal([ReportWarningKind.TextCut, ReportWarningKind.TextCut], result.Warnings.Select(warning => warning.Kind));
        OrdinalAssert.Equal([ReportPaths.Element(0, 0), ReportPaths.Element(1, 0)], result.Warnings.Select(warning => warning.Path));
    }
}
