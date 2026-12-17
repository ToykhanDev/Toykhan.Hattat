using SkiaSharp;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The exception to the joins of vertical lines: a line whose last point is painted over by an element that comes after it in its own section is not
/// kept for the lines that go on from it, because a line that went up over it would cut what was painted there. The column lines are a pale grey
/// 4 pt wide at 10 pt from the left, 100 pt long in a section that is 100 pt high, so that the last point of a line is the band from 99 to 100.
/// </summary>
public sealed partial class ReportDrawingTests
{
    private static readonly Color PaleGrey = Color.FromHex("#B0B0B0");
    private const double Unit = 1.0 / ReportUnits.PerPoint;

    // A column line of the section, as the finding has it: pale, opaque, 4 pt wide from 10 pt, as long as the section.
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

    // The vertical lines of a page as (top, bottom), in the order of drawing: the horizontal ones are left out.
    private static List<(int Top, int Bottom)> Verticals(ReportResult result, int page = 0) =>
        Drawn.Lines(Drawn.Lists(result)[page])
            .Where(line => line.X1Fixed == line.X2Fixed)
            .Select(line => (line.Y1Fixed - Margin, line.Y2Fixed - Margin))
            .ToList();

    // Three rows of a section that is 100 pt high with one column line: joined at both places, or each line from its own top.
    private static readonly (int, int)[] JoinedRows = [Span(0, 100), Span(99, 200), Span(199, 300)];
    private static readonly (int, int)[] ApartRows = [Span(0, 100), Span(100, 200), Span(200, 300)];

    // The elements of a section that has the column line, and whether the rows are joined. The name is the key of a theory.
    private static Dictionary<string, (ReportElement[] Elements, bool Joined)> LineEndCases => new()
    {
        // horizontal lines: what a line paints is its box, whatever its colour is, unless it is opaque and of the colour of the column line
        ["a black bar over the end"] = ([Column(), Bar(98, 2)], false),
        ["a bar of the colour of the line"] = ([Column(), Bar(98, 2, color: PaleGrey)], true),
        ["a translucent bar of the colour of the line"] = ([Column(), Bar(98, 2, color: Color.FromHex("#B0B0B080"))], false),
        ["a bar that is not opaque by one level"] = ([Column(), Bar(98, 2, color: Color.FromHex("#B0B0B0FE"))], false),
        ["a bar of the colour of the line with alpha 0"] = ([Column(), Bar(98, 2, color: Color.FromHex("#B0B0B000"))], true),
        ["a black bar with alpha 0"] = ([Column(), Bar(98, 2, color: Color.FromHex("#00000000"))], true),
        ["a bar of another colour by one level"] = ([Column(), Bar(98, 2, color: Color.FromHex("#B0B0B1"))], false),
        ["a black bar before the line in the template"] = ([Bar(98, 2), Column()], true),
        ["a bar elsewhere in the section"] = ([Column(), Bar(40, 2)], true),
        ["a bar beside the line at the end"] = ([Column(), Bar(98, 2, x: 50)], true),
        ["a bar that only touches the end from above"] = ([Column(), Bar(98, 1)], true),
        ["a bar that goes one unit into the end from above"] = ([Column(), new LineElement
        {
            Y = Length.Pt(98), Length = Length.Pt(100), Thickness = Length.Pt(1 + Unit), Color = Black,
        }], false),
        ["a bar that only touches the line from the left"] = ([Column(), Bar(99, 1, x: 0, length: 10)], true),
        ["a bar that goes one unit into the line from the left"] = ([Column(), new LineElement
        {
            Y = Length.Pt(99), Length = Length.Pt(10 + Unit), Thickness = Length.Pt(1), Color = Black,
        }], false),
        ["a bar that only touches the line from the right"] = ([Column(), Bar(99, 1, x: 14, length: 50)], true),
        ["a bar that goes one unit into the line from the right"] = ([Column(), new LineElement
        {
            X = Length.Pt(14 - Unit), Y = Length.Pt(99), Length = Length.Pt(50), Thickness = Length.Pt(1), Color = Black,
        }], false),
        ["a bar that is as thin as the end is, over it"] = ([Column(), Bar(99, 1, x: 0, length: 12)], false),

        // rectangles: the fill is the box, the outline is the four bands inside the edge, and the inside of an outline paints nothing
        ["a black fill over the end"] = ([Column(), Frame(0, 98, 100, 2, null, 0, Black)], false),
        ["a fill of the colour of the line"] = ([Column(), Frame(0, 98, 100, 2, null, 0, PaleGrey)], true),
        ["a translucent fill of the colour of the line"] = ([Column(), Frame(0, 98, 100, 2, null, 0, Color.FromHex("#B0B0B080"))], false),
        ["a fill with alpha 0"] = ([Column(), Frame(0, 98, 100, 2, null, 0, Color.FromHex("#00000000"))], true),
        ["a fill that is away from the end"] = ([Column(), Frame(0, 10, 100, 20, null, 0, Black)], true),
        ["a rectangle that has neither"] = ([Column(), Frame(0, 98, 100, 2, null, 0)], true),
        ["a fill that is wider than the end and lower edge on it"] = ([Column(), Frame(0, 90, 100, 9, null, 0, Black)], true),
        ["a fill that goes one unit into the end"] = ([Column(), new RectangleElement
        {
            Y = Length.Pt(90), Width = Length.Pt(100), Height = Length.Pt(9 + Unit), Fill = Black,
        }], false),
        ["an outline whose lower edge is at the end"] = ([Column(), Frame(0, 50, 100, 50, Black, 2)], false),
        ["an outline of the colour of the line at the end"] = ([Column(), Frame(0, 50, 100, 50, PaleGrey, 2)], true),
        ["an outline whose side edge lies on the line"] = ([Column(), Frame(12, 20, 30, 80, Black, 2)], false),
        ["an outline whose edges are all away from the end"] = ([Column(), Frame(0, 20, 100, 60, Black, 2)], true),
        ["an outline that has a width of 0"] = ([Column(), Frame(0, 50, 100, 50, Black, 0)], true),
        ["an outline with alpha 0"] = ([Column(), Frame(0, 50, 100, 50, Color.FromHex("#00000000"), 2)], true),
        ["an outline that is so wide that it is the whole rectangle"] = ([Column(), Frame(0, 90, 100, 10, Black, 8)], false),
        ["a fill of the colour of the line with an outline over the end"] = ([Column(), Frame(0, 50, 100, 50, Black, 2, PaleGrey)], false),
        ["a black fill with an outline of the colour of the line"] = ([Column(), Frame(0, 50, 100, 50, PaleGrey, 2, Black)], false),
        ["a fill and an outline of the colour of the line"] = ([Column(), Frame(0, 50, 100, 50, PaleGrey, 2, PaleGrey)], true),

        // texts: the box of a text that has a background, as it is printed, and never the letters
        ["a text with a background over the end"] = ([Column(), Label("Shelf", x: 0, y: 88) with { Background = Black }], false),
        ["a text without a background over the end"] = ([Column(), Label("Shelf", x: 0, y: 88)], true),
        ["a text with a background of the colour of the line"] = ([Column(), Label("Shelf", x: 0, y: 88) with { Background = PaleGrey }], true),
        ["a text with a translucent background"] = ([Column(), Label("Shelf", x: 0, y: 88) with { Background = Color.FromHex("#00000080") }], false),
        ["a text with a background with alpha 0"] = ([Column(), Label("Shelf", x: 0, y: 88) with { Background = Color.FromHex("#00000000") }], true),
        ["a text with a background that is away from the end"] = ([Column(), Label("Shelf", x: 0, y: 10) with { Background = Black }], true),
        ["a column text with a background over the end"] = ([Column(), Cell("title", x: 0, y: 88) with { Background = Black }], false),
        ["an empty text with a background over the end"] = ([Column(), Label(string.Empty, x: 0, y: 88) with { Background = Black }], false),
        ["a text with a background that is beside the line"] =
            ([Column(), Label("Shelf", x: 14, y: 88, width: 100) with { Background = Black }], true),

        // a line of the other direction takes part as a painter
        ["a black vertical line over the end"] = ([Column(), Rule(100, 12, 4, Black)], false),
        ["a vertical line of the colour of the line over the end"] = ([Column(), Rule(100, 12, 4, PaleGrey)], true),
    };

    public static TheoryData<string> LineEndCaseNames => new(LineEndCases.Keys);

    [Theory]
    [MemberData(nameof(LineEndCaseNames))]
    public void A_line_is_joined_only_when_nothing_that_comes_after_it_paints_over_its_last_point(string name)
    {
        using var fonts = TestFonts.Collection();
        var (elements, joined) = LineEndCases[name];
        var template = Template(Rows100(elements));

        var result = Render(fonts, template, Rows(3));

        // The line that is the one that is looked at is the first of each row; the rows of a vertical line that is a painter are not looked at.
        var column = Verticals(result).Where((_, index) => index % elements.OfType<LineElement>().Count(IsVertical) == 0).ToList();
        Assert.Equal(joined ? JoinedRows : ApartRows, column);
    }

    private static bool IsVertical(LineElement line) => line.Orientation == LineOrientation.Vertical;

    [Fact]
    public void A_bar_in_the_colour_of_the_line_leaves_the_rule_of_one_colour_joined_from_top_to_bottom_and_another_colour_does_not()
    {
        using var fonts = TestFonts.Collection();
        var same = Template(Rows100(Rule(100, 20, 4, Black), Bar(98, 2)));
        var other = Template(Rows100(Rule(100, 20, 4, PaleGrey), Bar(98, 2)));

        Assert.Equal(JoinedRows, Verticals(Render(fonts, same, Rows(3))));
        Assert.Equal(ApartRows, Verticals(Render(fonts, other, Rows(3))));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_count_that_has_a_background_over_the_end_of_a_line_stops_the_join_and_one_that_has_none_does_not(bool background, bool joined)
    {
        using var fonts = TestFonts.Collection();
        var count = new AggregateElement
        {
            Function = AggregateFunction.Count,
            Y = Length.Pt(88),
            Width = Length.Pt(100),
            Height = Length.Pt(12),
            Style = BookshopOrder.Style(),
            Background = background ? Black : Color.Transparent,
        };
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Column(), count),
            Section(ReportSectionKind.Detail, 100, Column()));

        Assert.Equal([Span(0, 100), joined ? Span(99, 200) : Span(100, 200)], Verticals(Render(fonts, template, Rows(1))));
    }

    [Fact]
    public void A_vertical_line_that_is_painted_over_by_a_later_line_of_another_colour_is_not_kept_and_the_later_line_is()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(), Rule(100, 12, 4, Black)));

        var result = Render(fonts, template, Rows(2));

        // The black line is last, and nothing paints over it: it is joined. The pale one has the black one over its end, and is drawn from its top.
        Assert.Equal([Span(0, 100), Span(0, 100), Span(100, 200), Span(99, 200)], Verticals(result));
    }

    [Fact]
    public void A_vertical_line_that_is_painted_over_still_goes_on_from_the_line_above_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Column()),
            Section(ReportSectionKind.Detail, 100, Column(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(2));

        // The header line is not painted over: the first line of the body is joined to it. That line is painted over, so the next one is not joined.
        Assert.Equal([Span(0, 100), Span(99, 200), Span(200, 300)], Verticals(result));
    }

    [Fact]
    public void A_column_line_that_is_shorter_than_a_point_is_all_end_and_any_paint_over_it_keeps_the_next_line_from_going_up()
    {
        using var fonts = TestFonts.Collection();
        var painted = Template(Section(ReportSectionKind.Detail, 0.5, Rule(0.5), Bar(0, 0.25, x: 0, length: 50)));

        // A bar over the top of a line of half a point is over the line that is its end. Without the bar the lines are joined by their length.
        Assert.Equal([Span(0, 0.5), Span(0.5, 1), Span(1, 1.5)], Verticals(Render(fonts, painted, Rows(3))));
    }

    [Fact]
    public void A_line_that_is_longer_than_a_point_has_for_its_end_only_the_last_point_and_a_bar_over_its_top_does_not_matter()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 1.5, Rule(1.5), Bar(0, 0.25, x: 0, length: 50)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 1.5), Span(0.5, 3), Span(2, 4.5)], Verticals(result));
    }

    // Two column lines in a section that is 100 pt high: one that is 0 to 50 pt, and one from 50 pt to the end. Both are in 10 to 14 pt from the
    // left. The outline is the paint that comes after the first line (the second line comes after it too, and is not looked at), and the second line
    // of the first row is drawn from where the test says: from 50 pt if the first was painted over at its end, or from 49 pt if it was not.
    private static Dictionary<string, (ReportElement[] Elements, double Start)> OutlineCases => new()
    {
        ["the top band of an outline over the end"] = ([Column(50), Frame(0, 49, 100, 40, Black, 1), Column(50, 50)], 50),
        ["the left band of an outline over the end"] = ([Column(50), Frame(12, 20, 60, 60, Black, 2), Column(50, 50)], 50),
        ["the right band of an outline over the end"] = ([Column(50), Frame(0, 20, 12, 60, Black, 1), Column(50, 50)], 50),
        ["side bands that only touch the line"] = ([Column(50), Frame(8, 20, 8, 60, Black, 2), Column(50, 50)], 49),
        ["a bottom band that only touches the end"] = ([Column(50), Frame(0, 20, 100, 29, Black, 2), Column(50, 50)], 49),
        ["an outline that is wider than the box it has"] = ([Column(50), Frame(0, 46, 100, 3, Black, 8), Column(50, 50)], 49),
        ["a translucent outline over the end"] = ([Column(50), Frame(0, 20, 100, 30, Color.FromHex("#B0B0B080"), 2), Column(50, 50)], 50),

        // The line is joined in each of these: a band that is wider than its box is the box, and a band in the colour of the line is not paint
        // over it. Each case has one band that is wrong if it alone is cut or coloured wrongly, which the shared 'along' and 'across' do not show.
        ["a narrow box on the left of the line with a wide outline"] = ([Column(50), Frame(5, 20, 3, 60, Black, 8), Column(50, 50)], 49),
        ["a low box under the end of the line with a wide outline"] = ([Column(50), Frame(0, 52, 100, 3, Black, 8), Column(50, 50)], 49),
        ["a top band in the colour of the line"] = ([Column(50), Frame(0, 49, 100, 40, PaleGrey, 2), Column(50, 50)], 49),
        ["a right band in the colour of the line"] = ([Column(50), Frame(0, 20, 12, 60, PaleGrey, 2), Column(50, 50)], 49),

        // The cut of the side bands at the width of the box: a band that is wider than the box is as wide as the box, not as thick as the outline.
        ["an outline wider than a narrow box beside the line"] = ([Column(50), Frame(16, 20, 3, 60, Black, 8), Column(50, 50)], 49),

        // A band is on the inside of the edge of the box: a band that is put on the edge itself would touch the line from the outside.
        ["a left band that only touches the end"] = ([Column(50), Frame(14, 20, 60, 60, Black, 2), Column(50, 50)], 49),
        ["a right band that only touches the end"] = ([Column(50), Frame(0, 20, 10, 60, Black, 2), Column(50, 50)], 49),
        ["a top band that only touches the end"] = ([Column(50), Frame(0, 50, 100, 40, Black, 2), Column(50, 50)], 49),
    };

    public static TheoryData<string> OutlineCaseNames => new(OutlineCases.Keys);

    [Theory]
    [MemberData(nameof(OutlineCaseNames))]
    public void An_outline_that_has_a_band_over_the_end_of_a_line_stops_the_join_and_one_that_only_touches_it_does_not(string name)
    {
        using var fonts = TestFonts.Collection();
        var (elements, start) = OutlineCases[name];

        // The first row only: the line from 50 pt is the second of the section, and the one that is looked at is the first.
        Assert.Equal(Span(start, 100), Verticals(Render(fonts, Template(Rows100(elements)), Rows(1)))[1]);
    }

    [Fact]
    public void A_rectangle_that_stretches_with_a_section_that_has_grown_is_as_high_as_it_has_become_and_not_as_it_was_designed()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(growing, Column(stretch: true), Frame(0, 0, 100, 100, null, 0, Black) with { StretchToSection = true }));

        // The rectangle is 100 pt from the top of the section as it is designed and 120 pt as it is printed, and it is over the end of the line
        // (119 to 120 pt), which is not so in 100 pt.
        Assert.Equal([Span(0, 120), Span(120, 240)], Verticals(Render(fonts, template, Rows(2))));
    }

    [Fact]
    public void The_outline_of_a_rectangle_that_stretches_with_a_section_that_has_grown_is_as_high_as_it_has_become()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(growing, Column(stretch: true), Frame(0, 0, 100, 100, Black, 2) with { StretchToSection = true }));

        // The bottom band is 118 to 120 pt as it is printed and 98 to 100 pt as it is designed, and the end of the line is 119 to 120 pt.
        Assert.Equal([Span(0, 120), Span(120, 240)], Verticals(Render(fonts, template, Rows(2))));
    }

    [Fact]
    public void The_side_bands_of_a_rectangle_that_stretches_with_a_section_that_has_grown_are_as_high_as_it_has_become()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(
            growing, Column(40, 50), Frame(12, 0, 60, 100, Black, 2) with { StretchToSection = true }, Column(10, 90)));

        // The left band of the outline is as high as the outline is printed (120 pt), so it paints over the end of the first line (109 to
        // 110 pt) and the line from 110 pt is not joined to it; at the designed 100 pt the band would end before the line does.
        Assert.Equal([Span(70, 110), Span(110, 120)], Verticals(Render(fonts, template, Rows(1))));
    }

    [Fact]
    public void The_right_band_of_a_rectangle_that_stretches_with_a_section_that_has_grown_is_as_high_as_it_has_become()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(
            growing, Column(40, 50), Frame(0, 0, 12, 100, Black, 2) with { StretchToSection = true }, Column(10, 90)));

        // Only the right band of this outline (10 to 12 pt) meets the line (10 to 14 pt); the left band (0 to 2 pt) does not. The right band is as
        // high as the outline is printed (120 pt), so it paints over the end of the first line (109 to 110 pt) and the line from 110 pt is not
        // joined to it; at the designed 100 pt the band would end before the line does.
        Assert.Equal([Span(70, 110), Span(110, 120)], Verticals(Render(fonts, template, Rows(1))));
    }

    [Fact]
    public void A_text_that_has_grown_and_has_a_background_is_as_high_as_it_has_become_and_not_as_it_was_designed()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", y: 80, height: 20) with { CanGrow = true, Width = Length.Pt(100), Background = Black };
        var template = Template(Rows100(Column(stretch: true), growing));

        // The text is 80 to 100 pt as it is designed and 80 to 120 pt as it is printed, and the end of the line is 119 to 120 pt.
        Assert.Equal([Span(0, 120), Span(120, 240)], Verticals(Render(fonts, template, Rows(2))));
    }

    [Fact]
    public void A_line_that_is_shorter_than_a_point_has_for_its_end_only_itself_and_paint_that_is_above_it_does_not_count()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(0.5, 49.5), Bar(49, 0.25), Column(50, 50)));

        // The bar is from 49 to 49.25 pt, within the last point before the end of the line (which is 49.5 to 50 pt) but not over the line.
        Assert.Equal(Span(49.5, 100), Verticals(Render(fonts, template, Rows(1)))[1]);
    }

    [Fact]
    public void A_picture_whose_box_is_over_the_end_of_a_line_stops_the_join_also_where_the_picture_does_not_fill_the_box()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();

        // The picture is twice as wide as it is high, and the box is 100 pt wide and 20 pt high: the picture is 40 pt wide, at the right edge of
        // the box (60 to 100 pt), and the line is 10 to 14 pt from the left, where the box is empty.
        var template = Template(Rows100(Column(), Picture(0, 80, 100, 20, "wide") with { Align = ImageAlign.TopRight }));

        var drawn = Render(fonts, template, Rows(3), options => options with { Images = key => key == "wide" ? image : null });

        Assert.Equal(ApartRows, Verticals(drawn));
    }

    [Fact]
    public void A_line_is_looked_at_where_the_layout_has_put_the_elements_after_a_text_has_grown()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var slides = Template(Rows100(growing, Column(stretch: true), Bar(98, 2)));
        var away = Template(Rows100(growing, Column(stretch: true), Bar(60, 2)));

        // The text grows by 20 pt. The bar under it slides by 20 pt and the line stretches to the bottom of the section, which is 120 pt: the bar
        // is over the end of the line (the line is looked at where it is, and not where the template has it). A bar at 60 pt has slid to 80 pt.
        Assert.Equal([Span(0, 120), Span(120, 240)], Verticals(Render(fonts, slides, Rows(2))));
        Assert.Equal([Span(0, 120), Span(119, 240)], Verticals(Render(fonts, away, Rows(2))));
    }

    [Fact]
    public void A_bar_that_is_where_the_end_of_the_line_was_designed_to_be_but_has_not_slid_is_not_over_the_end_that_has_gone_down()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", y: 80, height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(growing, Column(stretch: true), Bar(98, 2)));

        var result = Render(fonts, template, Rows(2));

        // The text is as high as the bar, and not above it, so the bar does not slide: it is at 98 to 100 and the end of the line is at 119 to 120.
        Assert.Equal([Span(0, 120), Span(119, 240)], Verticals(result));
    }

    [Fact]
    public void A_rectangle_that_stretches_with_the_section_is_looked_at_where_it_has_stretched_to()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", y: 0, height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var stretched = Frame(0, 80, 100, 20, null, 0, Black) with { StretchToSection = true };
        var template = Template(Rows100(growing, Column(stretch: true), stretched));

        var result = Render(fonts, template, Rows(2));

        // The rectangle is under the text and its top edge slides by 20 pt, and its bottom edge goes down with the section by the same: it is 100 to
        // 120 pt, and it is over the end of the line, which is 119 to 120 pt.
        Assert.Equal([Span(0, 120), Span(120, 240)], Verticals(result));
    }

    [Fact]
    public void Of_two_equal_lines_the_first_painted_over_and_the_second_after_the_paint_the_second_is_joined()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 50, Column(50), Bar(48, 2), Column(50)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(
            [Span(0, 50), Span(0, 50), Span(49, 100), Span(49, 100), Span(99, 150), Span(99, 150)],
            Verticals(result));
    }

    [Fact]
    public void Of_two_equal_lines_the_first_painted_over_and_the_second_after_the_paint_the_next_line_goes_up_by_the_length_of_the_second()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 50, Column(50), Bar(48, 2), Column(0.5, y: 49.5)));

        var result = Render(fonts, template, Rows(3));

        // The second line is half a point long and ends where the first does: the next row's line goes up by that, and not by the length of the
        // first, which was painted over and is not kept.
        Assert.Equal(
            [Span(0, 50), Span(49.5, 50), Span(49.5, 100), Span(99.5, 100), Span(99.5, 150), Span(149.5, 150)],
            Verticals(result));
    }

    [Fact]
    public void The_lines_that_are_not_painted_over_keep_being_joined_when_one_of_a_section_is()
    {
        using var fonts = TestFonts.Collection();
        var other = Rule(100, 40, 4, PaleGrey);
        var template = Template(Rows100(Column(), other, Bar(98, 2, x: 0, length: 20)));

        var result = Render(fonts, template, Rows(2));

        // The bar is over the first line only (it is 20 pt long from the left, and the other line is at 40 pt).
        Assert.Equal([Span(0, 100), Span(0, 100), Span(100, 200), Span(99, 200)], Verticals(result));
    }

    [Fact]
    public void A_page_number_that_has_a_background_over_the_end_of_a_line_of_the_page_header_stops_the_join()
    {
        using var fonts = TestFonts.Collection();
        var number = Number("{page}", 100) with { Y = Length.Pt(88), Background = Black };
        var painted = Template(
            Section(ReportSectionKind.PageHeader, 100, Column(), number),
            Section(ReportSectionKind.Detail, 100, Column()));
        var plain = Template(
            Section(ReportSectionKind.PageHeader, 100, Column(), number with { Background = Color.Transparent }),
            Section(ReportSectionKind.Detail, 100, Column()));

        Assert.Equal([Span(0, 100), Span(100, 200), Span(199, 300)], Verticals(Render(fonts, painted, Rows(2))));
        Assert.Equal([Span(0, 100), Span(99, 200), Span(199, 300)], Verticals(Render(fonts, plain, Rows(2))));
    }

    [Fact]
    public void A_picture_over_the_end_stops_the_join_and_a_picture_that_is_missing_does_not()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var template = Template(Rows100(Column(), Picture(0, 80, 100, 20, "wide")));

        var drawn = Render(fonts, template, Rows(3), options => options with { Images = key => key == "wide" ? image : null });
        var missing = Render(fonts, template, Rows(3), options => options with { Images = _ => null });

        Assert.Equal(ApartRows, Verticals(drawn));
        Assert.Equal(JoinedRows, Verticals(missing));
    }

    [Fact]
    public void A_picture_that_is_away_from_the_end_does_not_stop_the_join()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var template = Template(Rows100(Column(), Picture(0, 10, 100, 20, "wide")));

        var result = Render(fonts, template, Rows(3), options => options with { Images = key => key == "wide" ? image : null });

        Assert.Equal(JoinedRows, Verticals(result));
    }

    [Fact]
    public void The_inside_of_an_outline_that_covers_the_end_of_a_line_with_its_edges_away_from_it_paints_nothing_but_a_fill_does()
    {
        using var fonts = TestFonts.Collection();
        var outline = Template(Section(ReportSectionKind.Detail, 200, Column(), Frame(0, 20, 100, 150, Black, 2), Column(y: 100)));
        var filled = Template(Section(ReportSectionKind.Detail, 200, Column(), Frame(0, 20, 100, 150, Black, 2, Black), Column(y: 100)));

        // The second line of the section begins where the first ends (at 100 pt), and the end of the first lies in the middle of the rectangle.
        Assert.Equal([Span(0, 100), Span(99, 200)], Verticals(Render(fonts, outline, Rows(1))));
        Assert.Equal([Span(0, 100), Span(100, 200)], Verticals(Render(fonts, filled, Rows(1))));
    }

    [Fact]
    public void A_line_that_is_not_opaque_is_not_changed_by_what_paints_over_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Rule(100, 10, 4, Color.FromHex("#B0B0B080")), Bar(98, 2)));

        Assert.Equal(ApartRows, Verticals(Render(fonts, template, Rows(3))));
    }

    // ---- what the reader of the page sees ---------------------------------------------------------------------------------------------

    // The table of the finding: a pale rule 4 pt wide in every row, and a black line of 1 pt at the bottom of the row, over the end of the rule.
    private static ReportTemplate Table(double section, Color rule, Color bar) => Template(
        Section(ReportSectionKind.Detail, section, Rule(section, 20, 4, rule), Bar(section - 1, 1, x: 0, length: 100, color: bar)));

    // The colours of a column of pixels of the page, from the top of the page to the bottom.
    private static List<SKColor> PixelColumn(ReportResult result, int dpi, double xPoints)
    {
        var png = result.Document.RenderPage(0, dpi);
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        var column = (int)Math.Floor(xPoints * dpi / 72.0);
        return Enumerable.Range(0, bitmap.Height).Select(row => bitmap.GetPixel(column, row)).ToList();
    }

    [Theory]
    [InlineData(150)]
    [InlineData(96)]
    public void A_pale_rule_that_runs_through_rows_with_a_black_line_at_the_bottom_of_each_has_the_pixels_that_it_has_without_the_overlap(int dpi)
    {
        using var fonts = TestFonts.Collection();
        var section = 40.24; // the edge between two rows is in the middle of a pixel at 150 dpi, where the finding was made

        // The same page twice: once with the rule of each row that goes on from the one above it (the rows are joined if they may be), and once with
        // the rule of the second row one unit to the side, so that it is not joined to the first and begins at its own top. The pixels of the column
        // that is inside the rule are the same.
        var table = Render(fonts, Table(section, PaleGrey, Black), Rows(2));
        var apart = Render(fonts, Template(
            Section(ReportSectionKind.ReportHeader, section, Rule(section, 20, 4, PaleGrey), Bar(section - 1, 1, x: 0, length: 100, color: Black)),
            Section(ReportSectionKind.Detail, section, Rule(section, 20 + Unit, 4, PaleGrey), Bar(section - 1, 1, x: 0, length: 100, color: Black))),
            Rows(1));

        var shown = PixelColumn(table, dpi, 42);
        var reference = PixelColumn(apart, dpi, 42);

        Assert.Equal(reference, shown);

        // The black line is whole where nothing is over it: its rows of pixels have no grey from the rule below.
        var middle = (int)Math.Floor(((20 + section) - 0.5) * dpi / 72.0);
        Assert.Equal(new SKColor(0, 0, 0), shown[middle]);
    }

    [Theory]
    [InlineData(150)]
    [InlineData(96)]
    public void A_rule_of_one_colour_with_lines_of_that_colour_across_it_is_one_colour_from_the_top_row_to_the_bottom_row(int dpi)
    {
        using var fonts = TestFonts.Collection();
        var section = 40.24;

        var result = Render(fonts, Table(section, Black, Black), Rows(3));

        // The rule is black and the line across it at the foot of each row is black: the join stays, so that the seam between two sections has no
        // pale row, and the column that is looked at is black from the first row of the rule to the last.
        var shown = PixelColumn(result, dpi, 42);
        var first = (int)Math.Ceiling(20 * dpi / 72.0) + 1;
        var last = (int)Math.Floor((20 + (3 * section)) * dpi / 72.0) - 2;
        Assert.All(shown.Skip(first).Take(last - first + 1), color => Assert.Equal(new SKColor(0, 0, 0), color));
    }
}
