using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The one place of a rule that runs through several sections: the cells beside it, the letters across it, and the lines that cross it. The column
/// lines are a pale grey 4 pt wide at 10 pt from the left (left edge 10 pt, right edge 14 pt), 100 pt long in a section that is 100 pt high.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // A cell that is filled up to the left edge of the column line, and one that is filled from its right edge.
    private static RectangleElement CellLeft(Color? fill = null) => Frame(0, 0, 10, 100, null, 0, fill ?? Yellow);

    private static RectangleElement CellRight(Color? fill = null) => Frame(14, 0, 50, 100, null, 0, fill ?? Yellow);

    [Fact]
    public void A_rule_between_cells_that_are_filled_up_to_it_is_one_line_drawn_after_the_last_fill()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(CellLeft(), Column(), CellRight()));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    // Ten rows whose cell has text in the fifth row only: the text is Shelf there and nothing in the others.
    private static ReportData TextInRow(int row) => new(
        ["title", "text"],
        Enumerable.Range(1, 10).Select(i => (IReadOnlyList<object?>)[$"Row {i:D2}", i == row ? "Shelf" : string.Empty]).ToList());

    [Fact]
    public void A_background_before_the_rule_and_letters_across_it_in_one_row_cut_the_rule_under_that_row()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(
            ReportSectionKind.Detail,
            50,
            Frame(0, 0, 100, 50, null, 0, Yellow),
            Column(50),
            Cell("text", x: 0, y: 20)));

        var result = Render(fonts, template, TextInRow(5));

        // The letters are over the rule in row 5, and the rule is over the background in every row: the rule is one line down to row 5 and one line
        // from row 6, each drawn after the background of its last row.
        Assert.Equal([Span(0, 250), Span(250, 500)], TheColumn(result));
    }

    [Fact]
    public void A_background_before_the_rule_and_letters_across_it_after_it_in_every_row_leave_each_row_its_own_piece()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), Cell("title", x: 0, y: 40)));

        var result = Render(fonts, template, Rows(3));

        // In each row the rule is over the background and under the letters. One line cannot be both in every row, so every row draws its own piece
        // between its background and its letters.
        Assert.Equal(ApartRows, TheColumn(result));
        Assert.Equal([Op.Fill, Op.Line, Op.Text, Op.Fill, Op.Line, Op.Text, Op.Fill, Op.Line, Op.Text], Collapsed(Ops(result)));
    }

    private static Op[] Repeat(int times, params Op[] ops) => Enumerable.Range(0, times).SelectMany(_ => ops).ToArray();

    // The cells of a table of rows that are height high: one that is filled up to the left edge of the column line and one from its right edge.
    private static RectangleElement CellLeftOf(double height) => Frame(0, 0, 10, height, null, 0, Yellow);

    private static RectangleElement CellRightOf(double height) => Frame(14, 0, 50, height, null, 0, Yellow);

    [Fact]
    public void A_background_before_the_rule_and_a_black_line_across_it_after_it_leave_each_row_its_own_piece()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(ApartRows, TheColumn(result));
        Assert.Equal(Repeat(3, Op.Fill, Op.Line, Op.Bar), Ops(result));
    }

    [Fact]
    public void A_cell_that_is_filled_up_to_the_rule_only_before_it_has_the_line_drawn_after_all_of_the_fills()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Rows100(CellLeft(), Column())), Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Fact]
    public void A_cell_that_is_filled_from_the_rule_only_after_it_has_the_line_drawn_after_all_of_the_fills()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Rows100(Column(), CellRight())), Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Theory]
    [InlineData(0.2)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    public void Cells_that_are_a_fraction_of_a_point_from_the_rule_are_beside_it(double gap)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 10 - gap, 100, null, 0, Yellow), Column(), Frame(14 + gap, 0, 50, 100, null, 0, Yellow)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal(Repeat(6, Op.Fill).Append(Op.Line), Ops(result));
    }

    [Fact]
    public void Cells_that_are_more_than_a_point_from_the_rule_are_not_near_it()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 8, 100, null, 0, Yellow), Column(), Frame(16, 0, 50, 100, null, 0, Yellow)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(OneLine, TheColumn(result));

        // Nothing that is near the rule is under it or over it, so the line is where its first piece is: after the first cell, before the others.
        Assert.Equal(Repeat(1, Op.Fill).Append(Op.Line).Concat(Repeat(5, Op.Fill)), Ops(result));
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(0.75, true)]
    [InlineData(1.5, true)]
    [InlineData(2.0, true)]
    [InlineData(6.0, false)]
    public void A_rule_that_is_centred_on_the_border_of_two_cells_is_one_line_unless_the_cells_cover_more_than_a_point_of_it(
        double thickness,
        bool oneLine)
    {
        using var fonts = TestFonts.Collection();
        var rule = Rule(100, 50 - (thickness / 2), thickness, PaleGrey);
        var template = Template(Rows100(Frame(0, 0, 50, 100, null, 0, Yellow), rule, Frame(50, 0, 50, 100, null, 0, Yellow)));

        var result = Render(fonts, template, Rows(3));

        if (oneLine)
        {
            Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
            Assert.Equal(Repeat(6, Op.Fill).Append(Op.Line), Ops(result));
        }
        else
        {
            // A line 6 pt wide has 3 pt of each side under the cells that meet at its middle: the cell after it covers half of it, and in every row
            // the line is under that cell, so the line keeps to its row.
            Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
            Assert.Equal(Repeat(3, Op.Fill, Op.Line, Op.Fill), Ops(result));
        }
    }

    [Fact]
    public void A_thick_rule_whose_left_half_is_covered_by_a_cell_before_it_is_one_line_over_the_cells()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 13, 100, null, 0, Yellow), Rule(100, 10, 6, PaleGrey)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Fact]
    public void Texts_with_a_background_that_reach_the_rule_from_each_side_are_cells_and_the_line_is_drawn_after_them()
    {
        using var fonts = TestFonts.Collection();
        var left = Label("A", x: 0, width: 10, height: 100) with { Background = Yellow };
        var right = Label("B", x: 14, width: 50, height: 100) with { Background = Yellow };

        var result = Render(fonts, Template(Rows100(left, Column(), right)), Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal(Repeat(3, Op.Fill, Op.Text, Op.Fill, Op.Text).Append(Op.Line), Collapsed(Ops(result)));
    }

    [Fact]
    public void Cells_in_the_header_the_rows_and_the_footer_are_all_before_the_one_line_of_the_whole_page()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.ReportHeader, 40, CellLeftOf(40), Column(40), CellRightOf(40)),
            Section(ReportSectionKind.PageHeader, 60, CellLeftOf(60), Column(60), CellRightOf(60)),
            Section(ReportSectionKind.Detail, 125, CellLeftOf(125), Column(125), CellRightOf(125)),
            Section(ReportSectionKind.PageFooter, 77, CellLeftOf(77), Column(77), CellRightOf(77)));

        var result = Render(fonts, template, Rows(5));

        Assert.Equal([Span(0, 802)], Verticals(result, color: PaleGrey));
        Assert.Equal(Repeat(16, Op.Fill).Append(Op.Line), Ops(result));
    }

    [Fact]
    public void A_cell_before_the_rule_in_the_footer_only_has_the_one_line_drawn_after_it_and_the_rest_of_the_footer_after_the_line()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.PageHeader, 100, Column(100)),
            Section(ReportSectionKind.Detail, 125, Column(125)),
            Section(ReportSectionKind.PageFooter, 77, CellLeftOf(77), Column(77), Label("Foot", x: 40, width: 40)));

        var result = Render(fonts, template, Rows(5));

        Assert.Equal([Span(0, 802)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Fill, Op.Line, Op.Text], Collapsed(Ops(result)));
    }

    [Fact]
    public void A_black_line_across_the_rule_in_the_header_cuts_it_under_the_header_when_the_rows_have_cells_after_the_line_is_drawn()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.PageHeader, 40, Column(40), Bar(20, 2)),
            Section(ReportSectionKind.Detail, 100, CellLeft(), Column(), CellRight()));

        var result = Render(fonts, template, Rows(3));

        // The line has to be before the black line in the header and after the cells of the last row, which is not a place: the header keeps its
        // piece, and the rows are one line after all of their cells.
        Assert.Equal([Span(0, 40), Span(40, 340)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Line, Op.Bar, Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Fact]
    public void A_black_line_across_the_rule_in_the_header_cuts_it_under_the_header_when_the_rows_have_cells_only_after_the_rule()
    {
        using var fonts = TestFonts.Collection();
        var template = WholePage(
            Section(ReportSectionKind.PageHeader, 40, Column(40), Bar(20, 2)),
            Section(ReportSectionKind.Detail, 100, Column(), CellRight()));

        var result = Render(fonts, template, Rows(3));

        // The rows have the line over their cells whether it is cut under the header or not: it is after the cells of the last row.
        Assert.Equal([Span(0, 40), Span(40, 340)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Line, Op.Bar, Op.Fill, Op.Fill, Op.Fill, Op.Line], Ops(result));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_header_of_two_rows_with_a_black_line_between_them_cuts_the_rule_there_and_the_rest_is_one_line_down_the_rows(bool cells)
    {
        using var fonts = TestFonts.Collection();
        var rows = cells
            ? Section(ReportSectionKind.Detail, 20, CellLeftOf(20), Column(20), CellRightOf(20))
            : Section(ReportSectionKind.Detail, 20, Column(20));
        var template = WholePage(
            Section(ReportSectionKind.PageHeader, 60, Column(30), Bar(29.5, 1), Column(30, y: 30)),
            rows);

        var result = Render(fonts, template, Rows(30));

        // The first piece is over nothing and under the black line; the second is over the black line. One line cannot be under the black line and
        // over it, so the header is cut between its rows, and the rest of the rule is one line from there to the last row.
        Assert.Equal([Span(0, 30), Span(30, 660)], Verticals(result, color: PaleGrey));
        var ops = Ops(result);
        Assert.Equal([Op.Line, Op.Bar], ops.Take(2));
        Assert.Equal(cells ? [Op.Fill, Op.Line] : [Op.Line], cells ? ops.Skip(ops.Count - 2) : ops.Skip(2));
    }

    [Fact]
    public void A_black_line_along_the_bottom_edge_of_the_rows_is_over_the_one_line_of_the_rule_when_nothing_is_under_the_rule()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(3));

        // The line is before every black line, as the first piece is before its black line and the others are over the pieces in the template.
        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Line, Op.Bar, Op.Bar, Op.Bar], Ops(result));
    }

    [Fact]
    public void Two_pieces_of_the_rule_in_one_section_with_cells_beside_them_are_one_line_with_those_of_the_next_rows()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(CellLeft(), Column(50), Column(50, y: 50), CellRight()));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal(Repeat(6, Op.Fill).Append(Op.Line), Ops(result));
    }

    // ---- letters ----------------------------------------------------------------------------------------------------------------------

    // The width in points of the glyphs that a text prints on one line, from the display list of a page that has it alone.
    private static double WidthOf(FontCollection fonts, string text)
    {
        var result = Render(fonts, Template(Section(ReportSectionKind.Detail, 20, Label(text))), Rows(1));
        var run = Drawn.Lists(result)[0].Items.OfType<GlyphRunItem>().Single();
        return run.Run.AdvancesFixed.Sum(advance => (double)advance) / 64;
    }

    [Fact]
    public void Letters_across_the_rule_before_it_in_every_row_have_the_one_line_drawn_after_the_last_of_them()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Rows100(Cell("title", x: 0, y: 40), Column())), Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Text, Op.Line], Collapsed(Ops(result)));
    }

    [Fact]
    public void Letters_across_the_rule_after_it_in_every_row_have_the_one_line_drawn_before_all_of_them()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Rows100(Column(), Cell("title", x: 0, y: 40))), Rows(3));

        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Line, Op.Text], Collapsed(Ops(result)));
    }

    [Fact]
    public void Letters_across_the_rule_in_one_row_of_ten_are_before_the_line_or_after_it_as_the_template_has_them()
    {
        using var fonts = TestFonts.Collection();
        var before = Template(Section(ReportSectionKind.Detail, 50, Cell("text", x: 0, y: 20), Column(50)));
        var after = Template(Section(ReportSectionKind.Detail, 50, Column(50), Cell("text", x: 0, y: 20)));

        var textBefore = Render(fonts, before, TextInRow(5));
        var textAfter = Render(fonts, after, TextInRow(5));

        Assert.Equal([Span(0, 500)], TheColumn(textBefore));
        Assert.Equal([Op.Text, Op.Line], Ops(textBefore));
        Assert.Equal([Span(0, 500)], TheColumn(textAfter));
        Assert.Equal([Op.Line, Op.Text], Ops(textAfter));
    }

    [Theory]
    [InlineData(TextAlign.Left, TextDirection.Auto, 0.0, false)]
    [InlineData(TextAlign.Start, TextDirection.Auto, 0.0, false)]
    [InlineData(TextAlign.Right, TextDirection.Auto, 1.0, false)]
    [InlineData(TextAlign.End, TextDirection.Auto, 1.0, false)]
    [InlineData(TextAlign.Center, TextDirection.Auto, 0.5, false)]
    [InlineData(TextAlign.Start, TextDirection.RightToLeft, 1.0, false)]
    [InlineData(TextAlign.End, TextDirection.RightToLeft, 0.0, false)]
    [InlineData(TextAlign.Left, TextDirection.Auto, 0.0, true)]
    [InlineData(TextAlign.Right, TextDirection.Auto, 1.0, true)]
    [InlineData(TextAlign.Center, TextDirection.Auto, 0.5, true)]
    [InlineData(TextAlign.End, TextDirection.RightToLeft, 0.0, true)]
    public void Letters_are_where_the_text_is_aligned_in_its_box_so_they_are_across_the_rule_only_when_they_are_over_it(
        TextAlign align,
        TextDirection direction,
        double share,
        bool far)
    {
        using var fonts = TestFonts.Collection();
        const double Slack = 20;
        var width = WidthOf(fonts, "Shelf");

        // The box is wider than the text by the slack, and the text stands in it at the share of the slack that its alignment gives. The box is put
        // so that the text is over the rule, which is from 80 to 84, or, when it is far, 40 pt to the left of it.
        var x = 82 - (width / 2) - (share * Slack) - (far ? 40 : 0);
        var text = Label("Shelf", x: x, y: 40, width: width + Slack) with { Align = align, Direction = direction };
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Rule(100, 80, 4, PaleGrey), text));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(far ? [Span(0, 300)] : [Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
    }

    [Fact]
    public void A_text_of_several_printed_lines_of_which_one_is_over_the_rule_is_across_it()
    {
        using var fonts = TestFonts.Collection();
        var crossing = Label("A\nShelfShelfShelf\nA", x: 0, y: 20, height: 40);
        var short_ = Label("A\nA\nA", x: 0, y: 20, height: 40);

        var one = Render(fonts, Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), crossing)), Rows(3));
        var none = Render(fonts, Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), short_)), Rows(3));

        Assert.Equal(ApartRows, TheColumn(one));
        Assert.Equal(OneLine, TheColumn(none));
    }

    [Fact]
    public void A_text_that_has_nothing_to_print_is_not_over_the_rule()
    {
        using var fonts = TestFonts.Collection();
        var nothing = new ReportData(["title", "text"], [[ "Row 01", string.Empty ], [ "Row 02", string.Empty ], [ "Row 03", string.Empty ]]);
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column(), Cell("text", x: 0, y: 40)));

        var result = Render(fonts, template, nothing);

        Assert.Equal(OneLine, TheColumn(result));
    }

    [Fact]
    public void A_page_number_that_is_over_the_rule_is_across_it_as_much_as_a_text_is()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Rule(100, 2, 4, PaleGrey), Number()));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Numbers_that_end_at_the_rule_and_begin_at_it_on_a_grid_of_millimetres_are_beside_it_and_not_across_it(bool background)
    {
        using var fonts = TestFonts.Collection();
        var row = Length.Mm(8).Points;
        var numbers = Label("12345", width: Length.Mm(25).Points) with
        {
            X = Length.Mm(40 - 0.175 - 25),
            Y = Length.Mm(1.5),
            Height = Length.Mm(5),
            Align = TextAlign.Right,
            Background = background ? Yellow : Color.Transparent,
        };
        var amounts = numbers with { X = Length.Mm(40 + 0.175), Align = TextAlign.Left };
        var rule = Rule(row, Length.Mm(40 - 0.175).Points, Length.Mm(0.35).Points, PaleGrey);
        var template = Template(Section(ReportSectionKind.Detail, row, numbers, rule, amounts));

        var result = Render(fonts, template, Rows(4));

        // The numbers are against the rule from each side, within the unit that rounding may add. Without a background nothing of them is over the
        // rule, and the line is where its first piece is; with one, the rule is over the numbers on the left and under those on the right.
        var lines = Verticals(result, color: PaleGrey);
        Assert.Single(lines);
        Assert.Equal(0, lines[0].Top);
        Assert.Equal(
            background ? Repeat(4, Op.Fill, Op.Text, Op.Fill, Op.Text).Append(Op.Line).ToArray() : [Op.Text, Op.Line, Op.Text],
            Collapsed(Ops(result)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_thin_black_rule_over_a_thick_grey_one_keeps_the_order_of_the_template_when_both_are_one_line(bool blackFirst)
    {
        using var fonts = TestFonts.Collection();
        var grey = Rule(100, 10, 8, PaleGrey);
        var black = Rule(100, 12, 2, Black);
        var template = Template(Rows100(blackFirst ? [black, grey] : [grey, black]));

        var result = Render(fonts, template, Rows(3));

        // Each is one line down the three rows, and the one that comes later in the template is drawn after the other, as it is in every row.
        var colors = Drawn.Lines(Drawn.Lists(result)[0]).Select(line => line.Color).ToList();
        Assert.Equal(blackFirst ? [Black, PaleGrey] : [PaleGrey, Black], colors);
        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([Span(0, 300)], Verticals(result, color: Black));
    }

    [Fact]
    public void A_fill_before_two_rules_that_cross_leaves_the_thick_one_its_own_pieces_and_the_thin_one_over_it_is_one_line()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Rule(100, 10, 8, PaleGrey), Rule(100, 12, 2, Black)));

        var result = Render(fonts, template, Rows(3));

        // In every row the thick rule is over the fill and under the thin one, so it cannot be one line over the fills of all rows and under the thin
        // line, which is one line after them: each row has its piece of the thick rule, and the thin rule is one line over all of them.
        Assert.Equal(ApartRows, Verticals(result, color: PaleGrey));
        Assert.Equal(OneLine, Verticals(result, color: Black));
        Assert.Equal([Op.Fill, Op.Line, Op.Fill, Op.Line, Op.Fill, Op.Line, Op.Line], Ops(result));
    }
}
