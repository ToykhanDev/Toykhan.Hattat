using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The one place of a rule when what lies near it is thin, lies in the way of its letters by a hair, or is what the rows of a table do not all have:
/// paint that is inside the rule, a line across it, letters that only just reach it, and the sections and pages that the rule runs through. The
/// place never depends on the rows that happen to be around: every row of a table has the rule over its cells, and over its letters that reach it.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // The rule of these tests: the pale one of the tables, with the edges and the thickness that a test says.
    private static LineElement PaleRule(double x, double thickness) => Rule(100, x, thickness, PaleGrey);

    // The paint of the first group: a thing that lies wholly inside a rule of 6 pt from 10 pt (10 to 16), however thin.
    public static TheoryData<string, double, double, bool> ThinInsideTheRule => new()
    {
        { "a fill of half a point in the middle", 12.75, 0.5, false },
        { "a fill of a point in the middle", 12.5, 1, false },
        { "a fill of a point at the inner edge", 15, 1, false },
        { "a fill of a point at the outer edge", 10, 1, false },
        { "a bar of half a point", 12.75, 0.5, true },
        { "a bar of a point", 12.5, 1, true },
    };

    private static ReportElement InsideThe6PtRule(double x, double size, bool bar) =>
        bar ? Bar(50, 1, x, size, Red) : Frame(x, 0, size, 100, null, 0, Red);

    [Theory]
    [MemberData(nameof(ThinInsideTheRule))]
    public void What_lies_wholly_inside_a_rule_and_after_it_is_across_it_and_the_one_line_is_drawn_before_it(
        string name,
        double x,
        double size,
        bool bar)
    {
        Assert.NotEmpty(name);
        using var fonts = TestFonts.Collection();
        var thing = InsideThe6PtRule(x, size, bar);
        var template = Template(Rows100(PaleRule(10, 6), thing));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Line, ..Repeat(3, bar ? Op.Bar : Op.Fill)], Ops(result));
    }

    [Theory]
    [MemberData(nameof(ThinInsideTheRule))]
    public void What_lies_wholly_inside_a_rule_and_after_it_is_over_it_in_every_row_when_a_cell_is_under_the_rule(
        string name,
        double x,
        double size,
        bool bar)
    {
        Assert.NotEmpty(name);
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(CellLeft(), PaleRule(10, 6), InsideThe6PtRule(x, size, bar)));

        var result = Render(fonts, template, Rows(3));

        // The cell is under the rule and the thing is over it, in every row: the rule cannot be one line, and every row keeps what it has.
        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal(Repeat(3, Op.Fill, Op.Line, bar ? Op.Bar : Op.Fill), Ops(result));
    }

    [Theory]
    [MemberData(nameof(ThinInsideTheRule))]
    public void What_lies_wholly_inside_a_rule_and_before_it_is_under_the_one_line_that_is_drawn_after_it(
        string name,
        double x,
        double size,
        bool bar)
    {
        Assert.NotEmpty(name);
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(InsideThe6PtRule(x, size, bar), PaleRule(10, 6)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([..Repeat(3, bar ? Op.Bar : Op.Fill), Op.Line], Ops(result));
    }

    // A frame whose outline has a band that reaches the rule from the side and a band that lies across it is across it: it is one element.
    [Fact]
    public void A_frame_that_has_a_band_beside_the_rule_and_a_band_across_it_is_across_it_and_does_not_cut_the_rule()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(Column(), Frame(12, 0, 8, 100, Black, 1)));

        var result = Render(fonts, template, Rows(3));

        // The left band of the frame is 1 pt wide beside the rule, and its top and bottom bands cross the rule by 2 pt.
        Assert.Equal(OneLine, TheColumn(result));
        Assert.Equal([Op.Line, Op.Fill, Op.Fill, Op.Fill], Ops(result));
    }

    // ---- letters that only just reach the rule ----------------------------------------------------------------------------------------

    // Where the right edge of the cell on the left is: the first of these is a whole point and the others add steps of 1/64 pt and a little more, so
    // that the rounding of the letters to 1/64 pt, which the page does, lies on each side of the rule in turn.
    public static TheoryData<double> Borders => new()
    {
        70, 70.137, 70.274, 70.411, 70.548, 70.685, 70.822, 70.959, 30.31, 111.83,
    };

    [Theory]
    [MemberData(nameof(Borders))]
    public void Letters_that_end_where_the_rule_begins_do_not_cut_it_whatever_the_rounding_of_the_letters(double border)
    {
        using var fonts = TestFonts.Collection();
        var numbers = Label("Shelf 42", 0, 40, border, 12) with { Align = TextAlign.Right };
        var template = Template(Rows100(numbers, PaleRule(border - 0.5, 1), Bar(98, 2)));

        var result = Render(fonts, template, Rows(8));

        // A rule of 1 pt that is centred on the border of the cells has the numbers of the cell on its left end at its middle: half a point of
        // the rule is theirs, which the letters do not fill. The black line across the rule is over it, in every row.
        Assert.Equal([Span(0, 800)], Verticals(result, color: PaleGrey));
    }

    [Theory]
    [MemberData(nameof(Borders))]
    public void Letters_that_begin_where_the_rule_ends_do_not_cut_it_whatever_the_rounding_of_the_letters(double border)
    {
        using var fonts = TestFonts.Collection();
        var amounts = Label("Shelf 42", border, 40, 60, 12);
        var template = Template(Rows100(PaleRule(border - 0.5, 1), Bar(98, 2), amounts));

        var result = Render(fonts, template, Rows(8));

        Assert.Equal([Span(0, 800)], Verticals(result, color: PaleGrey));
    }

    // The text begins this far into a rule of 2 pt from 10 pt (10 to 12) and is left aligned, or ends this far in and is right aligned: its letters,
    // taken half a point in from each end, overlap the rule by that much less half a point, which is no more than half its thickness.
    public static TheoryData<bool, double> LettersThatOverlapTheRuleAfterIt => new()
    {
        { true, 10.5 },
        { true, 11 },
        { false, 11.5 },
        { false, 10.9 },
    };

    [Theory]
    [MemberData(nameof(LettersThatOverlapTheRuleAfterIt))]
    public void Letters_after_the_rule_that_overlap_it_without_crossing_it_are_under_the_one_line_in_every_row(bool leftAligned, double edge)
    {
        using var fonts = TestFonts.Collection();
        var text = leftAligned
            ? Label("Shelf 42", edge, 40, 50, 12)
            : Label("Shelf 42", 0, 40, edge, 12) with { Align = TextAlign.Right };
        var template = Template(Rows100(CellLeft(), PaleRule(10, 2), text));

        var result = Render(fonts, template, Rows(8));

        // The letters are over the rule in the template, in every row: so none of the rows has the rule over them, or the rule would be over the
        // letters of the rows above the last one and under the letters of the last. The rule is one line, after the letters of all the rows, over
        // the fills.
        Assert.Equal([Span(0, 800)], Verticals(result, color: PaleGrey));
        Assert.Equal(Op.Line, Ops(result)[^1]);
        Assert.Single(Ops(result), Op.Line);
    }

    // A narrow letter centred on a thick rule, after it, over a cell that is under the rule: the letter lies wholly inside the rule, so it is
    // across it, as a fill or a line as thin is, and the rule is drawn before it in every row. The letters are less than a point wide, as the paint
    // takes them, for the 6 pt ones.
    public static TheoryData<string, double, double> NarrowLetterOnTheRule => new()
    {
        { "l", 6, 2 },
        { "l", 6, 4 },
        { "l", 6, 6 },
        { ".", 6, 4 },
        { "-", 6, 6 },
        { "I", 9, 6 },
    };

    [Theory]
    [MemberData(nameof(NarrowLetterOnTheRule))]
    public void A_narrow_letter_that_lies_wholly_inside_the_rule_and_after_it_is_over_it_in_every_row(string letter, double size, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var text = Label(letter, 10, 40, thickness, 12) with { Align = TextAlign.Center, Style = BookshopOrder.Style(size) };
        var template = Template(Rows100(CellLeft(), PaleRule(10, thickness), text));

        var result = Render(fonts, template, Rows(3));

        // The cell is under the rule and the letter is over it, in every row: the rule cannot be one line, and every row keeps what it has.
        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal(Repeat(3, Op.Fill, Op.Line, Op.Text), Ops(result));
    }

    // ---- where the letters are, from top to bottom -------------------------------------------------------------------------------

    // A header of two printed lines (the long first line is as wide as the rule's place, the short second line is not), with the rule beginning
    // on the second line, over a table whose rows have cells under the rule: the letters of the first line end above the rule, so they are not
    // over it. The heights are those of a font of 9 pt that is asked for 12.26 pt, and more; those that are less have letters that go lower.
    [Theory]
    [InlineData(12.3)]
    [InlineData(12.5)]
    [InlineData(12.7)]
    [InlineData(18)]
    [InlineData(27)]
    public void The_letters_of_a_printed_line_that_ends_above_the_rule_are_not_over_it(double lineHeight)
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style(9) with { LineHeight = lineHeight / 9 };
        var heading = Label("Shelf of the long name\nx", 0, 0, 100, 2 * lineHeight) with { Align = TextAlign.Center, Style = style };
        var template = Template(
            Section(
                ReportSectionKind.PageHeader,
                2 * lineHeight,
                Frame(0, 0, 100, 2 * lineHeight, null, 0, Yellow),
                Rule(lineHeight, 20, 2, PaleGrey, y: lineHeight),
                heading),
            Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Rule(100, 20, 2, PaleGrey)));

        var result = Render(fonts, template, Rows(3));

        // The first printed line is above the rule, and the second line is under the first and is not as wide as it: it does not reach the rule.
        var lines = Verticals(result, color: PaleGrey);
        Assert.Single(lines);
        Assert.Equal(Drawn.Fixed(lineHeight), lines[0].Top);
    }

    // The room that a font asks for is more than its ink, and a rule that begins under a heading is not cut by room where no letter is. The
    // heading is as above (two printed lines, the first as wide as the place of the rule, the second short) and the rule begins at the foot of the
    // first row, in the header and in the rows. The lowest ink of the first line is at about 9 pt (capitals, with a line height of 1.2) or at about
    // 11.8 pt (a line that has letters that go under the baseline, with no line height): above the rule, though the ascent and descent of the
    // font put the letters of the line well below it. The text, the line height (0 for the one that the font asks for), and the row.
    public static TheoryData<string, double, double> HeadingsAboveARule => new()
    {
        { "COPIES AND PRICES", 1.2, 11 },
        { "COPIES AND PRICES", 1.0, 11 },
        { "Copies and prices of the books", 0, 12 },
        { "Copies and prices of the books", 0, 12.2 },
    };

    private static ReportTemplate HeadingOverARule(string text, double lineHeight, double row)
    {
        var style = BookshopOrder.Style(9) with { LineHeight = lineHeight > 0 ? lineHeight : null };
        var heading = Label(text + "\nx", 0, 0, 200, 40) with { Align = TextAlign.Center, Style = style };
        return Template(
            Section(ReportSectionKind.PageHeader, 40, Frame(0, 0, 200, 40, null, 0, Yellow), Rule(40 - row, 60, 2, PaleGrey, y: row), heading),
            Rows100(Frame(0, 0, 200, 100, null, 0, Yellow), Rule(100, 60, 2, PaleGrey)));
    }

    [Theory]
    [MemberData(nameof(HeadingsAboveARule))]
    public void A_heading_whose_ink_ends_above_the_rule_does_not_cut_it_though_the_room_of_its_font_reaches_it(
        string text,
        double lineHeight,
        double row)
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, HeadingOverARule(text, lineHeight, row), Rows(3));

        // The rule is one line from where it begins in the header to the end of the last row.
        Assert.Equal([Span(row, 340)], Verticals(result, color: PaleGrey));
    }

    // The same headings with a line height or a row that leaves the lowest letters over the rule: the ink of the first line goes to about 11.05 pt
    // with 1.2, to about 11.5 pt with 1.3 and to about 11.8 pt with none, and the rule begins at 11 pt. The rule is cut under the header.
    public static TheoryData<string, double, double> HeadingsOverARule => new()
    {
        { "Copies and prices of the books", 1.2, 11 },
        { "Copies and prices of the books", 1.3, 11 },
        { "Copies and prices of the books", 0, 11 },
    };

    [Theory]
    [MemberData(nameof(HeadingsOverARule))]
    public void A_heading_whose_ink_reaches_the_rule_cuts_it_under_the_header(string text, double lineHeight, double row)
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, HeadingOverARule(text, lineHeight, row), Rows(3));

        // The letters are over the rule of the header, so that rule is a piece of its own, and the rule of the rows is the other line.
        Assert.Equal([Span(row, 40), Span(40, 340)], Verticals(result, color: PaleGrey));
    }

    // The letters of a text are taken a printed line at a time: from its first letter to its last, and from its highest ink to its lowest. A
    // letter that goes under the baseline anywhere on the line cuts a rule that begins between the baseline and that lowest ink, though only
    // capitals are over the rule itself. A line of capitals alone does not cut it.
    [Theory]
    [InlineData("HHHH pppp", true)]
    [InlineData("HHHH HHHH", false)]
    public void A_letter_that_goes_under_the_baseline_elsewhere_on_the_line_cuts_a_rule_that_passes_under_the_other_letters_of_it(
        string text,
        bool cut)
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style(9);

        // The rule begins half way between the baseline and the lowest ink of the line that has the letters that hang, which is the same for the
        // line of capitals, whose lowest ink is the baseline. The rule is under the first capitals, 10 to 12 pt from the left.
        var hanging = TextLayout.Create("HHHH pppp", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(200) }).Lines[0];
        Assert.True(hanging.InkBottom > hanging.Baseline);
        var row = hanging.Baseline.Points + ((hanging.InkBottom.Points - hanging.Baseline.Points) / 2);
        var heading = Label(text, 0, 0, 200, 40) with { Style = style };
        var template = Template(
            Section(ReportSectionKind.PageHeader, 40, Frame(0, 0, 200, 40, null, 0, Yellow), Rule(40 - row, 10, 2, PaleGrey, y: row), heading),
            Rows100(Frame(0, 0, 200, 100, null, 0, Yellow), Rule(100, 10, 2, PaleGrey)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal(cut ? [Span(row, 40), Span(40, 340)] : [Span(row, 340)], Verticals(result, color: PaleGrey));
    }

    // A heading of 6 pt in a box as wide as a rule of 2 pt, with the rule beginning where its line box ends: the line boxes are as high as the
    // size of the text (6 pt) up to 8.1 pt, and the font asks for 8.2 pt, so its room goes below the foot of the box, and its letters do not.
    // The letters are wholly inside the rule, so they are across it, and the rule is cut where they reach it, which they do not.
    public static TheoryData<string, double> NarrowHeadings
    {
        get
        {
            var data = new TheoryData<string, double>();
            foreach (var letter in new[] { "l", "-", "." })
            {
                foreach (var box in new[] { 6.0, 7, 8, 8.1 })
                {
                    data.Add(letter, box);
                }
            }

            return data;
        }
    }

    private static ReportTemplate NarrowHeadingOverARule(string letter, double box)
    {
        var heading = Label(letter, 10, 0, 2, box) with { Align = TextAlign.Center, Style = BookshopOrder.Style(6) with { LineHeight = box / 6 } };
        return Template(
            Section(ReportSectionKind.PageHeader, box + 20, Rule(20, 10, 2, PaleGrey, y: box), heading),
            Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Rule(100, 10, 2, PaleGrey)));
    }

    [Theory]
    [MemberData(nameof(NarrowHeadings))]
    public void A_narrow_letter_over_the_beginning_of_a_rule_does_not_cut_it_where_its_line_box_ends_above_the_rule(string letter, double box)
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, NarrowHeadingOverARule(letter, box), Rows(3));

        Assert.Equal([Span(box, box + 320)], Verticals(result, color: PaleGrey));
    }

    // A letter that goes under the baseline far enough to reach the rule does cut it, with the same boxes: the comma (about a seventh of its size
    // under the baseline) and the j (about a quarter of it).
    [Theory]
    [InlineData(",", 6)]
    [InlineData("j", 6)]
    [InlineData("j", 7)]
    public void A_narrow_letter_that_goes_under_its_baseline_into_the_rule_cuts_it(string letter, double box)
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, NarrowHeadingOverARule(letter, box), Rows(3));

        Assert.Equal([Span(box, box + 20), Span(box + 20, box + 320)], Verticals(result, color: PaleGrey));
    }

    // Cells that are filled up to the edges of the rule are beside it: the rule is one line, drawn after all of them, whatever they touch.
    [Fact]
    public void Cells_that_are_filled_up_to_the_edges_of_the_rule_leave_it_one_line_drawn_after_all_of_them()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Rows100(CellLeft(), Column(), CellRight())), Rows(3));

        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([..Repeat(6, Op.Fill), Op.Line], Ops(result));
    }

    // ---- a line across the rule, cell by cell ------------------------------------------------------------------------------------------

    public static TheoryData<double> BorderThicknesses => new() { 0.5, 0.75, 1.5 };

    [Theory]
    [MemberData(nameof(BorderThicknesses))]
    public void A_black_line_that_is_drawn_cell_by_cell_and_ends_in_the_middle_of_the_rule_is_over_it_in_every_row(double thickness)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(
            Frame(0, 0, 100, 100, null, 0, Yellow),
            PaleRule(50 - (thickness / 2), thickness),
            Bar(98, 2, 0, 50),
            Bar(98, 2, 50, 50)));

        var result = Render(fonts, template, Rows(3));

        // The black lines meet in the middle of the rule, and each is across it by half its thickness: they are over the rule, so that the rule does
        // not cut them. The rule is under them in every row, and over the fill.
        Assert.Equal([Span(0, 100), Span(100, 200), Span(200, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal(Repeat(3, Op.Fill, Op.Line, Op.Bar, Op.Bar), Ops(result));
    }

    [Theory]
    [MemberData(nameof(BorderThicknesses))]
    public void A_black_line_that_ends_in_the_middle_of_the_rule_is_over_it_with_no_fill_under_the_rule(double thickness)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Rows100(PaleRule(50 - (thickness / 2), thickness), Bar(98, 2, 0, 50), Bar(98, 2, 50, 50)));

        var result = Render(fonts, template, Rows(3));

        Assert.Equal([Span(0, 300)], Verticals(result, color: PaleGrey));
        Assert.Equal([Op.Line, ..Repeat(3, Op.Bar).Concat(Repeat(3, Op.Bar))], Ops(result));
    }

    // ---- the same place in every row ----------------------------------------------------------------------------------------------------

    // Eight rows of a table whose cells are filled up to the rule and from it, and in which the letters of the rows that the data names reach across
    // the rule: the rule is over the fills in every row, and the rows are not told apart by the letters of another row.
    private static ReportData LongInRows(params int[] rows) => new(
        ["title", "text"],
        Enumerable.Range(1, 8)
            .Select(i => (IReadOnlyList<object?>)[$"Row {i:D2}", rows.Contains(i) ? "Shelf of the long name" : string.Empty])
            .ToList());

    private static ReportSection CellsWithATextAcross() => Rows100(CellLeft(), Column(), CellRight(), Cell("text", x: 0, y: 40, width: 60));

    [Fact]
    public void A_text_across_the_rule_in_the_first_row_only_leaves_the_rule_over_the_fills_in_every_row()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(CellsWithATextAcross()), LongInRows(1));

        // The text is over the rule where it is across it and the rule is over the cells, so row 1 has the line after its fills and before its text;
        // the rest of the rule is one line, after the fills of its last row.
        Assert.Equal([Span(0, 100), Span(100, 800)], Verticals(result, color: PaleGrey));
        var ops = Collapsed(Ops(result));
        Assert.Equal([Op.Fill, Op.Fill, Op.Line, Op.Text], ops.Take(4));
        Assert.Equal([Op.Fill, Op.Fill, Op.Line], ops.TakeLast(3));
    }

    [Fact]
    public void A_text_across_the_rule_in_a_row_in_the_middle_leaves_the_rule_over_the_fills_in_every_row()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(CellsWithATextAcross()), LongInRows(5, 6));

        Assert.Equal([Span(0, 500), Span(500, 600), Span(600, 800)], Verticals(result, color: PaleGrey));

        // In every row, whatever is across the rule, the line is after the two fills of the row and before nothing of them.
        var ops = Ops(result);
        for (var at = 0; at < ops.Count; at++)
        {
            if (ops[at] == Op.Line)
            {
                Assert.Equal(Op.Fill, ops[at - 1]);
            }
        }
    }

    // A header of cells, and rows of cells with a black line along their foot: the header has no line of its own. The rule of every row is over the
    // cells of its row, the black line across its foot is over the rule.
    [Fact]
    public void A_header_and_rows_that_have_the_same_cells_have_the_rule_over_the_cells_in_every_one_of_them()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 30, Frame(0, 0, 10, 30, null, 0, Yellow), Column(30), Frame(14, 0, 50, 30, null, 0, Yellow)),
            Rows100(CellLeft(), Column(), CellRight(), Bar(98, 2)));

        var result = Render(fonts, template, Rows(5));

        Assert.Equal([Span(0, 130), Span(130, 230), Span(230, 330), Span(330, 430), Span(430, 530)], Verticals(result, color: PaleGrey));
        Assert.Equal(
            [Op.Fill, Op.Fill, Op.Fill, Op.Fill, Op.Line, Op.Bar, .. Repeat(4, Op.Fill, Op.Fill, Op.Line, Op.Bar)],
            Ops(result));
    }

    [Fact]
    public void A_footer_of_the_last_page_only_leaves_the_pages_of_a_report_the_same_place_for_the_rule()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Rows100(Column(), CellRight(), CellLeft()),
            Section(ReportSectionKind.ReportFooter, 100, Frame(0, 0, 10, 100, null, 0, Yellow), Column()));

        // 12 rows of 100 pt are two pages (8 and 4), and the footer is on the second.
        var result = Render(fonts, template, Rows(12));

        foreach (var page in new[] { 0, 1 })
        {
            var ops = Ops(result, page);
            Assert.Equal(Op.Line, ops[^1]);
            Assert.Single(ops, Op.Line);
        }
    }

    // ---- the rule over the number of the page -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(VerticalAlign.Top, false)]
    [InlineData(VerticalAlign.Middle, true)]
    public void A_page_number_is_across_the_rule_where_it_is_printed_in_its_box_and_not_where_the_box_begins(VerticalAlign align, bool across)
    {
        using var fonts = TestFonts.Collection();
        var number = Number(width: 60) with { Y = Length.Pt(0), Height = Length.Pt(30), VerticalAlign = align };
        var template = Template(
            Section(ReportSectionKind.PageHeader, 30, Rule(15, 10, 4, PaleGrey, y: 15), number),
            Rows100(Frame(0, 0, 100, 100, null, 0, Yellow), Column()));

        var result = Render(fonts, template, Rows(3));

        // The rule of the header is in the lower half of its section, and the number is at the top of its box or in the middle of it. The number is
        // over the rule, and the rows are over nothing and under the rule: one line cannot be over the number and under the cells of the rows below.
        Assert.Equal(across ? [Span(15, 30), Span(30, 330)] : [Span(15, 330)], Verticals(result, color: PaleGrey));
    }
}
