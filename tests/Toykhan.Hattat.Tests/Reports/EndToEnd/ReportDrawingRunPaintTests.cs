using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What a rule that runs through several sections lies over and under. The column lines are a pale grey 4 pt wide at 10 pt from the left, 100 pt long
/// in a section that is 100 pt high. The one line that the pieces of a chain are drawn as is put where the order of drawing of the page can keep what
/// each piece was over and under: after what is under a piece, before what is across a piece and comes after it, and before or after all of what is
/// only beside a piece and comes after it. Where no such place is left, the pieces are drawn each on its own, as they are.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // Three rows of a section that is 100 pt high with one column line: one line from top to bottom, or each piece from its own top.
    private static readonly (int, int)[] OneLine = [Span(0, 300)];
    private static readonly (int, int)[] ApartRows = [Span(0, 100), Span(100, 200), Span(200, 300)];

    // The pieces of the column of the tables, and no other line: the lines whose centre is at 12 pt from the left and that are pale grey.
    private static List<(int Top, int Bottom)> TheColumn(ReportResult result, int page = 0) =>
        Drawn.Lines(Drawn.Lists(result)[page])
            .Where(line => line.X1Fixed == line.X2Fixed && line.X1Fixed == Margin + Drawn.Fixed(12) && line.Color.Equals(PaleGrey))
            .Select(line => (line.Y1Fixed - Margin, line.Y2Fixed - Margin))
            .ToList();

    // A fill that is under the column line of a section (it comes before the line in the template), and a black line that is over it.
    private static RectangleElement UnderFill => Frame(0, 20, 100, 10, null, 0, Yellow);

    private static LineElement OverBar => Bar(70, 2);

    private enum Near
    {
        None,
        Beside,
        Across,
    }

    private enum Op
    {
        Fill,
        Bar,
        Line,
        Picture,
        Text,
    }

    // What a page draws, in the order of drawing: a rectangle, a horizontal line, a vertical line, a picture, and a run of glyphs.
    private static List<Op> Ops(ReportResult result, int page = 0) => Drawn.Lists(result)[page].Items.Select(item => item switch
    {
        RectItem => Op.Fill,
        LineItem line => line.X1Fixed == line.X2Fixed ? Op.Line : Op.Bar,
        ImageItem => Op.Picture,
        _ => Op.Text,
    }).ToList();

    // The paint that is tried against the column line: what it is, and whether it paints some of the area of the line. The name is the key of a
    // theory.
    private static Dictionary<string, (ReportElement Paint, Near Near)> PaintCases => new()
    {
        // horizontal lines: what a line paints is its box, whatever its color is, unless it is opaque and of the color of the column line
        ["a black bar across the middle"] = (Bar(48, 2), Near.Across),
        ["a black bar across the end"] = (Bar(98, 2), Near.Across),
        ["a black bar across the top"] = (Bar(0, 2), Near.Across),
        ["a bar of the color of the line"] = (Bar(48, 2, color: PaleGrey), Near.None),
        ["a translucent bar of the color of the line"] = (Bar(48, 2, color: Color.FromHex("#B0B0B080")), Near.Across),
        ["a bar that is not opaque by one level"] = (Bar(48, 2, color: Color.FromHex("#B0B0B0FE")), Near.Across),
        ["a bar of the color of the line with alpha 0"] = (Bar(48, 2, color: Color.FromHex("#B0B0B000")), Near.None),
        ["a black bar with alpha 0"] = (Bar(48, 2, color: Color.FromHex("#00000000")), Near.None),
        ["a bar of another color by one level"] = (Bar(48, 2, color: Color.FromHex("#B0B0B1")), Near.Across),
        ["a bar beside the line"] = (Bar(48, 2, x: 50), Near.None),
        ["a bar that only touches the line from the left"] = (Bar(48, 2, x: 0, length: 10), Near.Across),
        ["a bar that ends a unit short of the line on the left"] = (new LineElement
        {
            Y = Length.Pt(48), Length = Length.Pt(10 - Unit), Thickness = Length.Pt(2), Color = Black,
        }, Near.Across),
        ["a bar that ends two units short of the line on the left"] = (new LineElement
        {
            Y = Length.Pt(48), Length = Length.Pt(10 - (2 * Unit)), Thickness = Length.Pt(2), Color = Black,
        }, Near.Across),
        ["a bar that ends a point from the line on the left"] = (Bar(48, 2, x: 0, length: 9), Near.None),
        ["a bar that ends within a point of the line on the left"] = (Bar(48, 2, x: 0, length: 9.5), Near.Across),
        ["a bar that ends a hair short of the line on the left"] = (Bar(48, 2, x: 0, length: 10 - 0.0005), Near.Across),
        ["a bar that ends just under a point from the line on the left"] = (Bar(48, 2, x: 0, length: 9 + (3 * Unit)), Near.Across),
        ["a bar that goes one unit into the line from the left"] = (new LineElement
        {
            Y = Length.Pt(48), Length = Length.Pt(10 + Unit), Thickness = Length.Pt(2), Color = Black,
        }, Near.Across),
        ["a bar that only touches the line from the right"] = (Bar(48, 2, x: 14, length: 50), Near.Across),
        ["a bar that begins a unit after the line on the right"] = (Bar(48, 2, x: 14 + Unit, length: 50), Near.Across),
        ["a bar that begins two units after the line on the right"] = (Bar(48, 2, x: 14 + (2 * Unit), length: 50), Near.Across),
        ["a bar that begins a point from the line on the right"] = (Bar(48, 2, x: 15, length: 50), Near.None),
        ["a bar that begins within a point of the line on the right"] = (Bar(48, 2, x: 14.5, length: 50), Near.Across),
        ["a bar that begins a hair after the line on the right"] = (Bar(48, 2, x: 14 + 0.0005, length: 50), Near.Across),
        ["a bar that begins just under a point from the line on the right"] = (Bar(48, 2, x: 15 - (3 * Unit), length: 50), Near.Across),
        ["a bar that goes one unit into the line from the right"] = (new LineElement
        {
            X = Length.Pt(14 - Unit), Y = Length.Pt(48), Length = Length.Pt(50), Thickness = Length.Pt(2), Color = Black,
        }, Near.Across),
        ["a bar that is as wide as the line is, across it"] = (Bar(48, 2, x: 0, length: 12), Near.Across),

        // rectangles: the fill is the box, the outline is the four bands inside the edge, and the inside of an outline paints nothing
        ["a black fill across the middle"] = (Frame(0, 40, 100, 20, null, 0, Black), Near.Across),
        ["a fill of the color of the line"] = (Frame(0, 40, 100, 20, null, 0, PaleGrey), Near.None),
        ["a translucent fill of the color of the line"] = (Frame(0, 40, 100, 20, null, 0, Color.FromHex("#B0B0B080")), Near.Across),
        ["a fill with alpha 0"] = (Frame(0, 40, 100, 20, null, 0, Color.FromHex("#00000000")), Near.None),
        ["a rectangle that has neither"] = (Frame(0, 40, 100, 20, null, 0), Near.None),
        ["a fill that goes one unit into the line from the right"] = (new RectangleElement
        {
            X = Length.Pt(14 - Unit), Y = Length.Pt(40), Width = Length.Pt(50), Height = Length.Pt(20), Fill = Black,
        }, Near.Beside),
        ["a fill that only touches the line from the right"] = (Frame(14, 40, 50, 20, null, 0, Black), Near.Beside),
        ["a fill that only touches the line from the left"] = (Frame(0, 40, 10, 20, null, 0, Black), Near.Beside),
        ["a fill that is within a point of the line on the right"] = (Frame(14.5, 40, 50, 20, null, 0, Black), Near.Beside),
        ["a fill that is within a point of the line on the left"] = (Frame(0, 40, 9.5, 20, null, 0, Black), Near.Beside),
        ["a fill that is a hair from the line on the right"] = (Frame(14.0005, 40, 50, 20, null, 0, Black), Near.Beside),
        ["a fill that is a point from the line on the right"] = (Frame(15, 40, 50, 20, null, 0, Black), Near.None),
        ["a fill that is a point from the line on the left"] = (Frame(0, 40, 9, 20, null, 0, Black), Near.None),
        ["a fill of the color of the line that only touches the line"] = (Frame(14, 40, 50, 20, null, 0, PaleGrey), Near.None),
        ["an outline whose top and bottom bands cross the line"] = (Frame(0, 40, 100, 20, Black, 2), Near.Across),
        ["an outline of the color of the line"] = (Frame(0, 40, 100, 20, PaleGrey, 2), Near.None),
        ["an outline whose side band lies on the line"] = (Frame(12, 20, 30, 60, Black, 2), Near.Across),
        ["an outline whose top band crosses the line"] = (Frame(0, 20, 100, 60, Black, 2), Near.Across),
        ["an outline that has a width of 0"] = (Frame(0, 40, 100, 20, Black, 0), Near.None),
        ["an outline with alpha 0"] = (Frame(0, 40, 100, 20, Color.FromHex("#00000000"), 2), Near.None),
        ["an outline that is so wide that it is the whole rectangle"] = (Frame(0, 40, 100, 10, Black, 8), Near.Across),
        ["a translucent outline across the line"] = (Frame(0, 40, 100, 20, Color.FromHex("#B0B0B080"), 2), Near.Across),
        ["a fill of the color of the line with an outline across it"] = (Frame(0, 40, 100, 20, Black, 2, PaleGrey), Near.Across),
        ["a black fill with an outline of the color of the line"] = (Frame(0, 40, 100, 20, PaleGrey, 2, Black), Near.Across),
        ["a fill and an outline of the color of the line"] = (Frame(0, 40, 100, 20, PaleGrey, 2, PaleGrey), Near.None),
        ["an outline whose bands only touch the line from the right"] = (Frame(14, 20, 60, 60, Black, 2), Near.Across),
        ["an outline whose bands only touch the line from the left"] = (Frame(0, 20, 10, 60, Black, 2), Near.Across),
        ["an outline whose bands end a unit from the line on the left"] = (Frame(0, 20, 10 - Unit, 60, Black, 2), Near.Across),
        ["an outline whose bands end two units from the line on the left"] = (Frame(0, 20, 10 - (2 * Unit), 60, Black, 2), Near.Across),
        ["an outline whose bands begin a unit from the line on the right"] = (Frame(14 + Unit, 20, 60, 60, Black, 2), Near.Across),
        ["an outline whose bands begin two units from the line on the right"] = (Frame(14 + (2 * Unit), 20, 60, 60, Black, 2), Near.Across),
        ["an outline whose bands are a hair from the line on the left"] = (Frame(0, 20, 10 - 0.01, 60, Black, 2), Near.Across),
        ["an outline whose bands are a hair from the line on the right"] = (Frame(14.01, 20, 60, 60, Black, 2), Near.Across),
        ["an outline whose bands are a point from the line on the right"] = (Frame(15, 20, 60, 60, Black, 2), Near.None),
        ["an outline whose bands are a point from the line on the left"] = (Frame(0, 20, 9, 60, Black, 2), Near.None),
        ["a narrow box on the left of the line with a wide outline"] = (Frame(5, 20, 3, 60, Black, 8), Near.None),
        ["a narrow box on the right of the line with a wide outline"] = (Frame(16, 20, 3, 60, Black, 8), Near.None),

        // texts: the box of a text that has a background, as it is printed; the letters of one that has none, as far as they go
        ["a text with a background across the middle"] = (Label("Shelf", x: 0, y: 40) with { Background = Black }, Near.Across),
        ["a text without a background"] = (Label("Shelf", x: 0, y: 40), Near.Across),
        ["a text with a background of the color of the line"] = (Label("Shelf", x: 0, y: 40) with { Background = PaleGrey }, Near.None),
        ["a text with a translucent background"] = (Label("Shelf", x: 0, y: 40) with { Background = Color.FromHex("#00000080") }, Near.Across),
        ["a text with a background with alpha 0"] = (Label("Shelf", x: 0, y: 40) with { Background = Color.FromHex("#00000000") }, Near.Across),
        ["a column text with a background"] = (Cell("title", x: 0, y: 40) with { Background = Black }, Near.Across),
        ["an empty text with a background"] = (Label(string.Empty, x: 0, y: 40) with { Background = Black }, Near.Across),
        ["a text with a background that is beside the line"] = (Label("Shelf", x: 15, y: 40, width: 100) with { Background = Black }, Near.None),
        ["a text with a background that only touches the line"] = (Label("Shelf", x: 14, y: 40, width: 100) with { Background = Black }, Near.Beside),
        ["a page number with a background"] = (Number("{page}", 100) with { Y = Length.Pt(40), Background = Black }, Near.Across),
        ["a page number without a background"] = (Number("{page}", 100) with { Y = Length.Pt(40) }, Near.None),

        // a line of the other direction takes part as a painter
        ["a black vertical line across the line"] = (Rule(100, 12, 4, Black), Near.Across),
        ["a vertical line of the color of the line"] = (Rule(100, 12, 4, PaleGrey), Near.None),
        ["a translucent vertical line across the line"] = (Rule(100, 12, 4, Color.FromHex("#00000080")), Near.Across),
        ["a black vertical line that only touches the line"] = (Rule(100, 14, 4, Black), Near.Across),
        ["a black vertical line that is a unit from the line"] = (Rule(100, 14 + Unit, 4, Black), Near.Across),
        ["a black vertical line that is two units from the line"] = (Rule(100, 14 + (2 * Unit), 4, Black), Near.Across),
        ["a black vertical line that only touches the line on the left"] = (Rule(100, 6, 4, Black), Near.Across),
        ["a black vertical line that is within a point of the line"] = (Rule(100, 14.5, 4, Black), Near.Across),
        ["a black vertical line that is within a point of the line on the left"] = (Rule(100, 5.5, 4, Black), Near.Across),
        ["a black vertical line that is a point from the line"] = (Rule(100, 15, 4, Black), Near.None),
    };

    private static AggregateElement Count(Color background) => new()
    {
        Function = AggregateFunction.Count,
        Y = Length.Pt(40),
        Width = Length.Pt(100),
        Height = Length.Pt(12),
        Style = BookshopOrder.Style(),
        Background = background,
    };

    public static TheoryData<string> PaintCaseNames => new(PaintCases.Keys);

    [Theory]
    [MemberData(nameof(PaintCaseNames))]
    public void Of_what_comes_after_the_line_what_is_across_it_keeps_the_pieces_apart_and_what_is_beside_it_puts_the_line_after_all_of_it(string name)
    {
        using var fonts = TestFonts.Collection();
        var (paint, near) = PaintCases[name];

        // The line has a fill under it in every row, which it has to lie over, so that if the paint after it is across it too, each piece has
        // something that it lies over and something that it lies under, and cannot be moved. What is only beside it can be before the line, and
        // the line is drawn after all of it, which is also after the fill.
        var template = Template(Rows100(UnderFill, Column(), paint));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(near == Near.Across ? ApartRows : OneLine, TheColumn(result));
        if (near == Near.Beside)
        {
            Assert.True(Drawn.Lists(result)[0].Items[^1] is LineItem line && line.Color.Equals(PaleGrey), "the line is not drawn last");
        }
    }

    [Theory]
    [MemberData(nameof(PaintCaseNames))]
    public void Of_what_comes_before_the_line_what_is_across_it_or_beside_it_keeps_the_pieces_apart_from_a_line_across_them(string name)
    {
        using var fonts = TestFonts.Collection();
        var (paint, near) = PaintCases[name];

        // The line has a black bar over it in every row, which it has to lie under, so that if the paint before it is near it too, each piece has
        // something that it lies over and something that it lies under.
        var template = Template(Rows100(paint, Column(), OverBar));

        Assert.Equal(near == Near.None ? OneLine : ApartRows, TheColumn(Render(fonts, template, Rows(3))));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_picture_that_is_drawn_paints_the_whole_of_its_box_and_one_that_is_missing_paints_nothing(bool before, bool drawn)
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();

        // The picture is twice as wide as it is high, and the box is 100 pt wide and 20 pt high: the picture is 40 pt wide, at the right edge of
        // the box (60 to 100 pt), and the line is 10 to 14 pt from the left, where the box is empty. A box that is not filled is as much paint as
        // one that is.
        var picture = Picture(0, 40, 100, 20, "wide") with { Align = ImageAlign.TopRight };
        var template = Template(before ? Rows100(picture, Column(), OverBar) : Rows100(UnderFill, Column(), picture));

        var result = Render(fonts, template, Rows(3), options => options with { Images = key => key == "wide" && drawn ? image : null });

        Assert.Equal(drawn ? ApartRows : OneLine, TheColumn(result));
    }

    [Theory]
    [InlineData(true, 14, true)]
    [InlineData(false, 14, true)]
    [InlineData(true, 14.5, true)]
    [InlineData(false, 14.5, true)]
    [InlineData(true, 15, false)]
    [InlineData(false, 15, false)]
    public void A_picture_whose_box_is_within_a_point_of_the_line_is_beside_it_and_one_that_is_a_point_away_is_not_near_it(
        bool before,
        double x,
        bool near)
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var picture = Picture(x, 40, 50, 20, "wide");
        var template = Template(before ? Rows100(picture, Column(), OverBar) : Rows100(UnderFill, Column(), picture));

        var result = Render(fonts, template, Rows(3), options => options with { Images = key => key == "wide" ? image : null });

        // A picture that is beside the line, and before it, is under it, and the black line is over it: each piece is on its own. After it, the
        // line is drawn after all of the pictures.
        Assert.Equal(near && before ? ApartRows : OneLine, TheColumn(result));
    }

    [Fact]
    public void A_bar_in_the_color_of_the_line_leaves_the_rule_one_line_and_another_color_does_not()
    {
        using var fonts = TestFonts.Collection();
        var same = Template(Rows100(Frame(0, 20, 100, 10, null, 0, Black), Rule(100, 20, 4, Black), Bar(48, 2)));
        var other = Template(Rows100(Frame(0, 20, 100, 10, null, 0, Black), Rule(100, 20, 4, PaleGrey), Bar(48, 2)));

        Assert.Equal([Span(0, 300)], Verticals(Render(fonts, same, Rows(3)), color: Black));
        Assert.Equal(ApartRows, Verticals(Render(fonts, other, Rows(3)), color: PaleGrey));
    }

    // ---- where the one line is drawn ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_rule_with_a_black_line_over_it_at_the_foot_of_every_row_is_one_line_per_column_under_every_black_line()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(), Rule(100, 30, 4, PaleGrey), Bar(98, 2)));

        var result = Render(fonts, template, Rows(3));

        // Two columns, each from the top of the first row to the bottom of the third, both before the first of the three black lines.
        Assert.Equal([Span(0, 300), Span(0, 300)], Verticals(result));
        Assert.Equal([Op.Line, Op.Line, Op.Bar, Op.Bar, Op.Bar], Ops(result));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_text_that_crosses_the_rule_is_over_it_in_every_row_or_under_it_in_every_row_as_in_the_template(bool before, bool header)
    {
        using var fonts = TestFonts.Collection();
        var text = Label("Shelf", x: 0, y: 40);
        var detail = Rows100(before ? [text, Column()] : [Column(), text]);
        var template = header ? Template(Section(ReportSectionKind.PageHeader, 40, Column(40)), detail) : Template(detail);

        var result = Render(fonts, template, Rows(3));

        // The letters cross the rule in every row, and are under it or over it as the template says in all of them: it is one line, which is drawn
        // after all of the texts if they are before the rule in the template, and before all of them if they are after it. This holds when the
        // first piece of the rule is in a section that has no text, and when it is in one that has.
        Assert.Equal([Span(0, header ? 340 : 300)], TheColumn(result));
        Assert.Equal(before ? [Op.Text, Op.Line] : [Op.Line, Op.Text], Collapsed(Ops(result)));
    }

    [Fact]
    public void A_rule_with_a_background_before_it_in_every_row_is_one_line_per_column_over_every_background()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), Rule(100, 30, 4, PaleGrey)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300), Span(0, 300)], Verticals(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Fill, Op.Line, Op.Line], Ops(result));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_black_line_after_the_column_in_one_section_and_a_fill_before_it_in_the_next_are_two_lines_and_the_other_way_round_is_one(bool cut)
    {
        using var fonts = TestFonts.Collection();
        var fill = Frame(0, 0, 100, 100, null, 0, Yellow);

        // The example of the documents: the piece of the first section lies under the black line and the piece of the second lies over the fill, and
        // no line is both. The other way round, the piece of the first section lies over the fill and the piece of the second lies under the black
        // line, and the one line is over the fill and under the black line.
        var template = cut
            ? Template(Section(ReportSectionKind.PageHeader, 100, Column(), Bar(98, 2)), Rows100(fill, Column()))
            : Template(Section(ReportSectionKind.PageHeader, 100, fill, Column()), Rows100(Column(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(1));

        Assert.Equal(cut ? [Span(0, 100), Span(100, 200)] : [Span(0, 200)], TheColumn(result));
    }

    [Fact]
    public void A_rule_with_a_background_before_it_and_a_black_line_over_it_in_every_row_is_a_piece_of_its_own_in_every_row()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(ApartRows, Verticals(result));
        Assert.Equal([Op.Fill, Op.Line, Op.Bar, Op.Fill, Op.Line, Op.Bar, Op.Fill, Op.Line, Op.Bar], Ops(result));
    }

    [Fact]
    public void A_chain_with_a_piece_that_lies_under_something_and_pieces_that_lie_over_something_is_cut_where_the_one_line_would_not_hold()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 60, Column(60), Bar(50, 2)),
            Section(ReportSectionKind.PageHeader, 40, Column(40)),
            Section(ReportSectionKind.Detail, 100, Frame(0, 0, 100, 100, null, 0, Yellow), Column()));

        var result = Render(fonts, template, Rows(2));

        // The piece of the report header lies under a black line, the piece of the page header lies under and over nothing, and the pieces of the
        // rows lie over a background. The first two are one line, drawn where the first is; the rows are one line, drawn where the last is.
        Assert.Equal([Span(0, 100), Span(100, 300)], Verticals(result));
        Assert.Equal([Op.Line, Op.Bar, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Fact]
    public void A_chain_whose_piece_in_the_middle_lies_over_something_and_under_something_is_one_line_drawn_where_that_piece_is()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 60, Column(60)),
            Section(ReportSectionKind.PageHeader, 40, Frame(0, 0, 100, 40, null, 0, Yellow), Column(40), Bar(30, 2)),
            Section(ReportSectionKind.Detail, 100, Column()));

        var result = Render(fonts, template, Rows(1));

        // The piece of the page header is over a background and under a black line: the line cannot be drawn before the background or after the
        // black line, and where the page header has it, it is over the one and under the other, and the pieces on both sides of it, which lie over
        // and under nothing, are drawn there too.
        Assert.Equal([Span(0, 200)], Verticals(result));
        Assert.Equal([Op.Fill, Op.Line, Op.Bar], Ops(result));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_piece_that_lies_over_a_fill_and_under_a_count_has_the_pieces_after_it_that_lie_over_a_fill_only_when_the_count_paints_nothing(
        bool background)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, UnderFill, Column(), Count(background ? Black : Color.Transparent)),
            Section(ReportSectionKind.Detail, 100, UnderFill, Column()));

        var result = Render(fonts, template, Rows(2));

        // With a background the piece of the report header is under the count and over a fill, and the pieces of the rows are over a fill: the
        // first is alone, and the rows are one line. Without it every piece lies over a fill only, and all three are one line.
        Assert.Equal(background ? [Span(0, 100), Span(100, 300)] : [Span(0, 300)], TheColumn(result));
    }

    [Fact]
    public void A_rectangle_that_stretches_with_a_section_that_has_grown_is_under_the_line_that_stretches_with_it_in_every_row()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100), X = Length.Pt(30) };
        var template = Template(Rows100(growing, Frame(0, 0, 100, 100, null, 0, Yellow) with { StretchToSection = true }, Column(stretch: true)));

        var result = Render(fonts, template, Rows(2));

        // Each row is 120 pt high now, and the one line is as long as the two rows are, 240 pt, after both backgrounds.
        Assert.Equal([Span(0, 240)], TheColumn(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Line], Ops(result).Where(op => op != Op.Text).ToList());
    }

    [Fact]
    public void A_text_that_has_grown_and_has_a_background_is_looked_at_as_high_as_it_has_become()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", y: 80, height: 20) with { CanGrow = true, Width = Length.Pt(100), Background = Black };
        var template = Template(Rows100(Column(stretch: true), growing));

        var result = Render(fonts, template, Rows(2));

        // The line is before the text, which paints the box of 80 to 120 pt over it, so that the line lies under it and is one line from the top of
        // the first row to the bottom of the second, before both backgrounds.
        Assert.Equal([Span(0, 240)], TheColumn(result));
        Assert.Equal([Op.Line, Op.Fill, Op.Fill], Ops(result).Where(op => op != Op.Text).ToList());
    }

    [Fact]
    public void A_line_that_is_not_opaque_is_not_changed_by_what_paints_over_it()
    {
        using var fonts = TestFonts.Collection();
        var translucent = Color.FromHex("#B0B0B080");
        var template = Template(Rows100(UnderFill, Rule(100, 10, 4, translucent), Bar(98, 2)));

        Assert.Equal(ApartRows, Verticals(Render(fonts, template, Rows(3)), color: translucent));
    }

    [Fact]
    public void A_line_that_is_painted_over_by_a_later_line_of_another_color_is_one_line_under_it_and_the_later_line_is_one_line_over_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(), Rule(100, 12, 4, Black)));

        var result = Render(fonts, template, Rows(2));

        // The pale line is before the black one and so under it: it is drawn where its first piece is. The black one is over it: its pieces have
        // the pale line under them, and it is drawn where its last piece is.
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        Assert.Equal([Span(0, 200), Span(0, 200)], Verticals(result));
        Assert.Equal(PaleGrey, lines[0].Color);
        Assert.Equal(Black, lines[1].Color);
    }
}
