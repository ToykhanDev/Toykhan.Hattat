using SkiaSharp;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The joins of vertical lines: a vertical line that begins where an opaque one of the same left edge, thickness and color that was drawn
/// before it on the page ends, or one unit (1/65,536 pt) below it, is drawn from 1 pt higher (or from the top of the earlier one, if that
/// is less than 1 pt long), so that the edges of the two, which are not on a pixel of the page, do not leave a pale seam. Where a line ends
/// and the order of drawing do not change.
/// </summary>
public sealed partial class ReportDrawingTests
{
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

    // The vertical lines of a page, as (top, bottom) in 1/64 of a point under the top margin, in the order in which they were drawn.
    private static List<(int Top, int Bottom)> Spans(ReportResult result, int page = 0) =>
        Drawn.Lines(Drawn.Lists(result)[page]).Select(line => (line.Y1Fixed - Margin, line.Y2Fixed - Margin)).ToList();

    private static (int Top, int Bottom) Span(double topPt, double bottomPt) => (Drawn.Fixed(topPt), Drawn.Fixed(bottomPt));

    // A template on a page of 595 x 842 pt, so that the content area, which is 802 pt high with the margins of 20 pt, is a whole number of points
    // and a section can end where the page footer begins.
    private static ReportTemplate WholePage(params ReportSection[] sections) =>
        Template(sections) with { PageSize = new PageSize(Length.Pt(595), Length.Pt(842)) };

    [Fact]
    public void A_vertical_line_that_begins_where_another_ends_is_drawn_one_point_higher_and_ends_where_it_did()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100)));

        var result = Render(fonts, template, Rows(3));

        // The first line has nothing to join. The second begins at 100 where the first ends, and the third at 200 where the second ends: each goes
        // up by 1 pt, and each ends where its section does.
        Assert.Equal([Span(0, 100), Span(99, 200), Span(199, 300)], Spans(result));
    }

    [Fact]
    public void A_line_is_joined_to_the_one_above_it_when_its_section_has_grown_between_them()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Section(ReportSectionKind.Detail, 100, growing, Rule(100, stretch: true)));

        var result = Render(fonts, template, Rows(2));

        // The text has grown by 20 pt and the line with the section, which is 120 pt high now: the second section begins at 120, where the line of
        // the first ends.
        Assert.Equal([Span(0, 120), Span(119, 240)], Spans(result));
    }

    [Fact]
    public void The_overlap_of_a_line_is_worked_out_from_where_the_line_above_it_ends_in_the_layout_and_not_from_where_it_was_drawn()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 0.5, Rule(0.5)));

        var result = Render(fonts, template, Rows(3));

        // Each line is 0.5 pt long, so the overlap is the length of the line above and not 1 pt. The second line is drawn 1 pt long (from 0 to
        // 1), but the third goes up by 0.5 pt, the length that the second has in the layout, and not by the 1 pt that it is drawn: from 0.5, not 0.
        Assert.Equal([Span(0, 0.5), Span(0, 1), Span(0.5, 1.5)], Spans(result));
    }

    [Fact]
    public void A_line_that_goes_on_from_one_that_is_shorter_than_one_point_goes_up_by_its_length()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 0.5, Rule(0.5)),
            Section(ReportSectionKind.Detail, 40, Rule(40)));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal([Span(0, 0.5), Span(0, 40.5)], Spans(result));
    }

    public static TheoryData<string, string, double, double, bool> LinesThatDoNotJoin => new()
    {
        { "#FF0000", "#FF0000", 10, 4, true },
        { "#FF0000", "#0000FF", 10, 4, false },
        { "#FF0000", "#FF0001", 10, 4, false },
        { "#FF0000", "#FF0000", 11, 4, false },
        { "#FF0000", "#FF0000", 10.001, 4, false },
        { "#FF0000", "#FF0000", 10, 5, false },
        { "#FF0000", "#FF0000", 10, 4.001, false },
        { "#FF000080", "#FF000080", 10, 4, false },
        { "#FF000080", "#FF0000", 10, 4, false },
        { "#FF0000", "#FF000080", 10, 4, false },
        { "#FF0000FE", "#FF0000FE", 10, 4, false },
    };

    [Theory]
    [MemberData(nameof(LinesThatDoNotJoin))]
    public void A_line_of_another_left_edge_thickness_or_color_and_a_line_that_is_not_opaque_are_not_joined(
        string above,
        string below,
        double x,
        double thickness,
        bool joined)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 50, Rule(50, color: Color.FromHex(above))),
            Section(ReportSectionKind.Detail, 50, Rule(50, x, thickness, Color.FromHex(below))));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal([Span(0, 50), joined ? Span(49, 100) : Span(50, 100)], Spans(result));
    }

    [Fact]
    public void A_gap_of_one_unit_is_a_join_and_the_line_goes_up_by_a_point()
    {
        using var fonts = TestFonts.Collection();
        var unit = 1.0 / ReportUnits.PerPoint;
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 - unit)),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        // The line above ends a unit before its section does. A unit is less than a 1/64 of a point, so the page cannot tell, and the line below,
        // which begins where the section does, is joined to it all the same.
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(Margin + Drawn.Fixed(99), lines[1].Y1Fixed);
    }

    [Fact]
    public void An_overlap_of_one_unit_is_not_a_join()
    {
        using var fonts = TestFonts.Collection();
        var unit = 1.0 / ReportUnits.PerPoint;
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 + unit)),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(Margin + Drawn.Fixed(100), lines[1].Y1Fixed);
    }

    [Fact]
    public void A_gap_of_two_units_is_not_a_join()
    {
        using var fonts = TestFonts.Collection();
        var unit = 1.0 / ReportUnits.PerPoint;
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100 - (2 * unit))),
            Section(ReportSectionKind.Detail, 50, Rule(50)));

        var result = Render(fonts, template, Rows(1));

        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(Margin + Drawn.Fixed(100), lines[1].Y1Fixed);
    }

    [Theory]
    [InlineData(10, 5, 15)]
    [InlineData(5, 15, 20)]
    [InlineData(3, 7, 10)]
    [InlineData(0, 15, 15)]
    [InlineData(7, 11, 18)]
    public void A_line_that_is_designed_in_millimetres_to_end_where_its_section_does_is_joined_whatever_the_rounding(
        double y,
        double length,
        double section)
    {
        // Y, length and height are each rounded down to a unit, so the sum of the first two may be a unit short of the third. The line of the next
        // section, which begins at 0 and goes as far as that section does, must overlap this one by a point on the page.
        using var fonts = TestFonts.Collection();
        var template = Template(
            Mm(ReportSectionKind.ReportHeader, section, Ruler(y, length)),
            Mm(ReportSectionKind.Detail, 8, Ruler(0, 8)));

        var result = Render(fonts, template, Rows(1));

        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(Drawn.Fixed(1), lines[0].Y2Fixed - lines[1].Y1Fixed);
    }

    [Fact]
    public void Every_whole_millimetre_design_of_a_line_that_ends_with_its_section_is_joined()
    {
        // The same as above for the pairs of Y and length from 1 to 20 mm whose sum is a section height of up to 40 mm: no pair is left with a seam.
        using var fonts = TestFonts.Collection();
        var seams = new List<string>();
        for (var y = 1; y <= 20; y++)
        {
            for (var length = 1; length <= 20; length++)
            {
                var template = Template(
                    Mm(ReportSectionKind.ReportHeader, y + length, Ruler(y, length)),
                    Mm(ReportSectionKind.Detail, 8, Ruler(0, 8)));
                var lines = Drawn.Lines(Drawn.Lists(Render(fonts, template, Rows(1)))[0]);
                if (lines[0].Y2Fixed - lines[1].Y1Fixed != Drawn.Fixed(1))
                {
                    seams.Add($"{y}+{length}");
                }
            }
        }

        Assert.Empty(seams);
    }

    private static LineElement Ruler(double yMm, double lengthMm) => Rule(1) with { Y = Length.Mm(yMm), Length = Length.Mm(lengthMm) };

    private static ReportSection Mm(ReportSectionKind kind, double heightMm, params ReportElement[] elements) =>
        new() { Kind = kind, Height = Length.Mm(heightMm), Elements = elements };

    [Fact]
    public void A_line_is_joined_to_the_longest_of_the_lines_that_end_where_it_begins()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 0.5, Rule(0.5), Rule(0.25, y: 0.25)),
            Section(ReportSectionKind.Detail, 40, Rule(40)));

        var result = Render(fonts, template, Rows(1));

        // The two lines end together at 0.5 pt. The one that begins there goes up by the longer of them (0.5 pt) and not by the one that was
        // drawn last (0.25 pt), whatever the order of the lines is.
        Assert.Equal([Span(0, 0.5), Span(0.25, 0.5), Span(0, 40.5)], Spans(result));
    }

    [Fact]
    public void A_line_is_joined_to_a_line_of_the_same_section_that_ends_where_it_begins()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(50), Rule(50, y: 50)));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal([Span(0, 50), Span(49, 100)], Spans(result));
    }

    [Fact]
    public void A_line_that_is_not_opaque_is_drawn_as_it_is_and_is_not_kept_for_the_lines_that_go_on_from_it()
    {
        using var fonts = TestFonts.Collection();
        var translucent = Color.FromHex("#FF000080");
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100, color: translucent)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Spans(result));
    }

    [Fact]
    public void The_report_header_the_page_header_the_body_and_the_page_footer_are_joined_at_each_place_where_a_line_goes_on()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.ReportHeader, 40, Rule(40)),
            Section(ReportSectionKind.PageHeader, 60, Rule(60)),
            Section(ReportSectionKind.Detail, 125, Rule(125)),
            Section(ReportSectionKind.PageFooter, 52, Rule(52)));

        var result = Render(fonts, template, Rows(2));

        // The report header, which is above the page header, is 40 pt high and the page header ends at 100, where the first row begins; the second
        // row ends at 350. The page footer is at the bottom of the page, from 750, which is not where a row ends, so it is not joined.
        Assert.Equal([Span(0, 40), Span(39, 100), Span(99, 225), Span(224, 350), Span(750, 802)], Spans(result));
    }

    [Fact]
    public void The_page_footer_is_joined_to_the_last_row_of_the_body_when_it_begins_where_the_row_ends()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.Detail, 125, Rule(125)),
            Section(ReportSectionKind.PageFooter, 52, Rule(52)));

        var result = Render(fonts, template, Rows(6));

        // The footer begins at 750 (802 minus 52) and the sixth row, which is the last one on the page, ends there. The footer is drawn last.
        Assert.Equal(
            [Span(0, 125), Span(124, 250), Span(249, 375), Span(374, 500), Span(499, 625), Span(624, 750), Span(749, 802)],
            Spans(result));
    }

    [Fact]
    public void The_joins_are_those_of_the_page_and_a_line_of_a_page_is_never_joined_to_a_line_of_the_page_before()
    {
        using var fonts = TestFonts.Collection();

        // The report header (page 1 only) is a line from 0 to 100, and the page header, which is under it on that page, has no line. On page 2 the
        // page header is at the top, and the first row of the body, with a line, begins at 100, where the line of the report header ended on page
        // 1. It has no line above it on its own page: it is not joined.
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100)),
            Section(ReportSectionKind.PageHeader, 100, Label("Page")),
            Section(ReportSectionKind.Detail, 350, Rule(350)));

        var result = Render(fonts, template, Rows(3));

        var pages = Drawn.Lists(result);
        Assert.Equal(2, pages.Count);
        Assert.Equal([Span(0, 100), Span(200, 550)], Spans(result));
        Assert.Equal([Span(100, 450), Span(449, 800)], Spans(result, 1));
    }

    [Fact]
    public void A_horizontal_line_is_drawn_as_it_is_and_does_not_take_part_in_the_joins()
    {
        using var fonts = TestFonts.Collection();
        var horizontal = new LineElement { X = Length.Pt(10), Y = Length.Pt(0), Length = Length.Pt(50), Thickness = Length.Pt(4), Color = Red };
        var template = Template(Section(ReportSectionKind.Detail, 100, Rule(100), horizontal));

        var result = Render(fonts, template, Rows(2));

        // Four lines in the order of the template, each row: the rule and then the horizontal line, which is centred 2 pt below its top. The second
        // rule goes up by 1 pt; the horizontal lines, which begin where their sections do, do not.
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal(
            [
                (Margin + Drawn.Fixed(12), Y(0), Margin + Drawn.Fixed(12), Y(100), Drawn.Fixed(4)),
                (Margin + Drawn.Fixed(10), Y(2), Margin + Drawn.Fixed(60), Y(2), Drawn.Fixed(4)),
                (Margin + Drawn.Fixed(12), Y(99), Margin + Drawn.Fixed(12), Y(200), Drawn.Fixed(4)),
                (Margin + Drawn.Fixed(10), Y(102), Margin + Drawn.Fixed(60), Y(102), Drawn.Fixed(4)),
            ],
            lines.Select(Shape));
    }

    // ---- what the reader of the page sees ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_rule_of_two_sections_has_the_same_color_in_every_row_of_pixels_where_the_edge_of_the_section_is_in_the_middle_of_a_pixel()
    {
        using var fonts = TestFonts.Collection();

        // At 150 dpi a pixel is 0.48 pt. The sections are 40.24 pt high and the top margin is 20 pt, so the edge between them is at 60.24 pt, which
        // is 125.5 pixels: the row of pixels that has it is half the end of the first line and half the beginning of the second, and without a
        // join it is paler than the rest of the rule. The rule is 4 pt wide, which is more than 8 pixels, and the column of pixels that is looked
        // at is inside it. The data is made up.
        var template = Template(Section(ReportSectionKind.Detail, 40.24, Rule(40.24, x: 20, thickness: 4, color: Black)));
        var result = Render(fonts, template, Rows(2));

        var png = result.Document.RenderPage(0, 150);
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        var column = 87; // 42 pt, the middle of the rule, is 87.5 pixels
        var first = 43; // the rule begins at 41.67 pixels and the row 41 is a third of it: the rows from 43 are whole
        var last = 208; // the rule ends at 209.33 pixels
        var colors = Enumerable.Range(first, last - first + 1).Select(row => bitmap.GetPixel(column, row)).Distinct().ToList();

        Assert.Equal([new SKColor(0, 0, 0)], colors);
    }
}
