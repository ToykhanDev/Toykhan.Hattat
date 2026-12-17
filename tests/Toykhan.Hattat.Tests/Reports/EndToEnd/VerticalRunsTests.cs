using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.EndToEnd.RunRig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Which pieces of the rules of a page are drawn as one line, and where, asked of the runs as the renderer asks it: from the sections of a page
/// that are made by hand, in units. The report is drawn in <see cref="ReportDrawingTests"/>, where the same rule is held with real layouts, with
/// pixels, and with random pages.
/// </summary>
public class VerticalRunsTests
{
    private const long Row = 100 * Point;

    // A section 100 pt high that begins at the given row, with the elements given as they are printed: a template element is as high as the
    // section and begins at its top, and an element that is already printed (a text with its lines, a rule that is given a height) is as it is.
    private static PageSection Rows(int row, params object[] elements) => Section(
        row * Row,
        Row,
        elements.Select(element => element as LaidOutElement ?? Placed((ReportElement)element, 0, Row)).ToArray());

    // The lines of the runs of the page: for each, the element that it is drawn before, as its section and its place in it, and its span.
    private static List<(int Section, int Before, long Top, long Bottom)> Of(params PageSection[] sections) =>
        Lines(VerticalRuns.Of(sections, Extents), sections);

    private static (int Section, int Before, long Top, long Bottom) Line(int section, int before, int firstRow, int endRow) =>
        (section, before, firstRow * Row, endRow * Row);

    [Fact]
    public void A_page_with_no_piece_or_with_one_has_no_run()
    {
        Assert.Empty(Of(Rows(0, Bar(0, 50, 2, Red))));
        Assert.Empty(Of(Rows(0, Rule())));
        Assert.Empty(Of());
        Assert.False(VerticalRuns.Of([Rows(0, Rule())], Extents).Absorbs(0, 0));
    }

    [Fact]
    public void Rules_that_go_on_from_one_another_are_one_line_from_the_top_of_the_first_to_the_end_of_the_last_where_the_first_is()
    {
        PageSection[] sections = [Rows(0, Rule()), Rows(1, Rule()), Rows(2, Rule())];
        var runs = VerticalRuns.Of(sections, Extents);

        Assert.Equal([Line(0, 0, 0, 3)], Lines(runs, sections));
        Assert.True(runs.Absorbs(0, 0));
        Assert.True(runs.Absorbs(1, 0));
        Assert.True(runs.Absorbs(2, 0));
    }

    [Fact]
    public void A_piece_is_found_by_its_section_and_its_place_in_it()
    {
        PageSection[] sections = [Rows(0, Bar(0, 50, 2, Red), Rule()), Rows(1, Rule(), Bar(0, 50, 2, Red))];
        var runs = VerticalRuns.Of(sections, Extents);

        // The rule is over a bar in the first section, and under one in the second: the line goes where the first piece is, after its bar.
        Assert.Equal([Line(0, 1, 0, 2)], Lines(runs, sections));
        Assert.False(runs.Absorbs(0, 0));
        Assert.True(runs.Absorbs(0, 1));
        Assert.True(runs.Absorbs(1, 0));
        Assert.False(runs.Absorbs(1, 1));
        Assert.False(runs.Absorbs(5, 5));
    }

    [Fact]
    public void A_line_that_is_not_opaque_or_not_vertical_or_has_no_height_is_not_a_piece()
    {
        PageSection[] sections =
        [
            Rows(0, Rule(50, 4, Color.FromHex("#B0B0B080")), Bar(10, 50, 4, Grey), Rule()),
            Section(Row, Row, Placed(Rule(50, 4, Color.FromHex("#B0B0B080")), 0, Row), Placed(Rule(), 0, 0), Placed(Rule(), 0, Row)),
        ];
        var runs = VerticalRuns.Of(sections, Extents);

        // Only the last element of each section is a piece, and the line that is not high enough to be one is not in the way of the others.
        Assert.Equal([Line(0, 2, 0, 2)], Lines(runs, sections));
        Assert.False(runs.Absorbs(0, 0));
        Assert.False(runs.Absorbs(0, 1));
        Assert.True(runs.Absorbs(0, 2));
        Assert.False(runs.Absorbs(1, 0));
        Assert.False(runs.Absorbs(1, 1));
        Assert.True(runs.Absorbs(1, 2));
    }

    [Fact]
    public void Something_that_is_across_the_rule_after_it_in_its_section_puts_the_line_before_it_where_the_first_piece_is()
    {
        var lines = Of(Rows(0, Rule(), Bar(0, 100, 2, Black)), Rows(1, Rule(), Bar(0, 100, 2, Black)));

        // Each piece is under a black line, and none is over anything: the one line is the first piece, and it is before both black lines.
        Assert.Equal([Line(0, 0, 0, 2)], lines);
    }

    [Fact]
    public void Something_that_paints_under_the_rule_before_it_in_its_section_puts_the_line_after_it_where_the_last_piece_is()
    {
        var lines = Of(Rows(0, Frame(0, 100, Yellow), Rule()), Rows(1, Frame(0, 100, Yellow), Rule()));

        Assert.Equal([Line(1, 1, 0, 2)], lines);
    }

    [Fact]
    public void A_piece_that_is_over_something_and_under_something_cuts_the_run_on_both_sides_only_where_the_places_do_not_meet()
    {
        // The middle section has a fill before the rule and a black line after it, so the rule is over one and under the other; the sections
        // above and below it have nothing, and their rules can go with it.
        var lines = Of(Rows(0, Rule()), Rows(1, Frame(0, 100, Yellow), Rule(), Bar(0, 100, 2, Black)), Rows(2, Rule()));

        Assert.Equal([Line(1, 1, 0, 3)], lines);
    }

    [Fact]
    public void A_run_is_cut_where_the_one_line_would_be_after_what_an_earlier_piece_is_under_and_before_what_a_later_piece_is_over()
    {
        // The first piece is under a black line, the second is over a fill: no one line can be before the black line and after the fill, so the
        // second begins a run of its own, and the third, which has nothing, goes with it, drawn where the second is.
        var lines = Of(Rows(0, Rule(), Bar(0, 100, 2, Black)), Rows(1, Frame(0, 100, Yellow), Rule()), Rows(2, Rule()));

        Assert.Equal([Line(1, 1, 1, 3)], lines);
    }

    [Fact]
    public void Paint_of_the_color_of_the_rule_and_paint_that_the_rule_does_not_meet_is_not_in_the_way()
    {
        var lines = Of(
            Rows(0, Rule(), Bar(0, 100, 2, Grey)),
            Rows(1, Frame(0, 100, Yellow), Rule()),
            Rows(2, Rule(), Bar(15, 20, 2, Black)),
            Rows(3, Rule(), Bar(0, 9, 2, Black)));

        // The bar of row 0 is the color of the rule, and the bars of rows 2 and 3 are a point from the right and the left edge of it: the only piece
        // that is over something is that of row 1, which is where the one line is.
        Assert.Equal([Line(1, 1, 0, 4)], lines);
    }

    [Fact]
    public void Only_the_section_of_a_piece_is_looked_at_for_what_is_over_or_under_it()
    {
        // The second section is as high as a section that runs into the next one: its black line is where the rule of the third section is. The
        // sections of a page do not overlap, so the line is not looked at for the third, and the one line is where the first piece is.
        PageSection[] sections = [Rows(0, Rule()), Rows(1, Bar(0, 100, 2, Black)), Rows(1, Rule())];
        var runs = VerticalRuns.Of(sections, Extents);

        Assert.Equal([Line(0, 0, 0, 2)], Lines(runs, sections));
        Assert.True(runs.Absorbs(2, 0));
    }

    [Fact]
    public void A_piece_that_is_drawn_on_the_page_in_two_sections_that_are_one_layout_is_a_piece_of_each()
    {
        // The same layout twice (a header that is printed again): each of the two has its own top, so their pieces are two, not one.
        var laid = Laid(Row, Placed(Rule(), 0, Row));

        var lines = Of(new PageSection(laid, 0, null, null), new PageSection(laid, Row, null, null));

        Assert.Equal([Line(0, 0, 0, 2)], lines);
    }

    [Fact]
    public void A_chain_of_thousands_of_pieces_is_one_run()
    {
        var sections = Enumerable.Range(0, 5_000).Select(row => Rows(row, Rule(), Frame(0, 100, null, Black, 1))).ToArray();
        var runs = VerticalRuns.Of(sections, Extents);

        // The outline is over the rule at its top and bottom: the first piece is under something, and no piece is over anything.
        Assert.Equal([Line(0, 0, 0, 5_000)], Lines(runs, sections));
        Assert.True(runs.Absorbs(4_999, 0));
    }

    // ---- what is beside a piece: it is before the line, where the line can be after it, and the one line is after all of it -------------

    [Fact]
    public void A_fill_up_to_the_rule_and_one_from_it_in_every_piece_put_the_one_line_after_the_last_of_them()
    {
        var cells = (Row: 0, Left: Frame(0, 10, Yellow), Right: Frame(14, 50, Yellow));
        PageSection[] sections = Enumerable.Range(0, 3).Select(row => Rows(row, cells.Left, Rule(), cells.Right)).ToArray();

        var lines = Of(sections);

        // The line is after the cell that is after the rule in the last piece, which is the end of the last section: all that is beside it is under.
        Assert.Equal([Line(2, 3, 0, 3)], lines);
    }

    [Fact]
    public void A_fill_before_the_rule_and_a_fill_after_it_that_is_beside_it_both_put_the_line_after_the_last_of_them()
    {
        var before = Of(Rows(0, Frame(0, 10, Yellow), Rule()), Rows(1, Frame(0, 10, Yellow), Rule()), Rows(2, Frame(0, 10, Yellow), Rule()));
        var after = Of(Rows(0, Rule(), Frame(14, 50, Yellow)), Rows(1, Rule(), Frame(14, 50, Yellow)), Rows(2, Rule(), Frame(14, 50, Yellow)));

        Assert.Equal([Line(2, 1, 0, 3)], before);
        Assert.Equal([Line(2, 2, 0, 3)], after);
    }

    [Fact]
    public void What_is_beside_the_rule_before_it_in_one_piece_and_after_it_in_another_is_not_a_mix()
    {
        // The first piece has a fill after it, which is beside it; the second has one before it, which is under it. The line is after the piece that
        // is under a fill, which is after the fill of the first piece too: the fill that is beside is all before the line.
        var lines = Of(Rows(0, Rule(), Frame(14, 50, Yellow)), Rows(1, Frame(0, 10, Yellow), Rule()));

        Assert.Equal([Line(1, 1, 0, 2)], lines);
    }

    [Fact]
    public void A_cell_that_is_beside_the_piece_and_a_line_across_it_in_the_next_piece_have_the_one_line_between_them()
    {
        // The first piece has a fill beside it that comes after it; the second has a black line across it, which is after the fill of the first. The
        // line is after the fill and before the black line: the end of the first section, and it is one line for both pieces.
        var lines = Of(Rows(0, Rule(), Frame(14, 50, Yellow)), Rows(1, Rule(), Bar(0, 100, 2, Black)));

        Assert.Equal([Line(0, 2, 0, 2)], lines);
    }

    [Fact]
    public void A_line_after_the_cells_is_not_after_what_is_across_the_rule_after_them_and_the_run_is_cut_where_it_cannot_be_both()
    {
        // A fill beside the rule, and a bar across it after the fill, in each piece: the line of each is after its fill and before its bar, and the
        // second cannot go with the first, as the fill of the second is after the bar of the first: two lines, each where it is after its fill.
        var lines = Of(Rows(0, Rule(), Frame(14, 50, Yellow), Bar(0, 100, 2, Black)), Rows(1, Rule(), Frame(14, 50, Yellow), Bar(0, 100, 2, Black)));

        Assert.Equal([Line(0, 2, 0, 1), Line(1, 2, 1, 2)], lines);
    }

    [Fact]
    public void A_thick_bar_that_is_half_covered_is_across_the_rule_and_not_beside_it()
    {
        // The rule is 4 pt wide from 10. A bar from 6 to 12 covers half of it, which is more than a point: it is across the rule, so the line has to
        // be before it, and the second piece, which is over a fill, has to be after the first bar: each piece is drawn as it is. A bar from 6 to 11
        // covers a point, and is beside the rule: the one line is after both bars.
        var across = Of(Rows(0, Rule(), Frame(6, 6, Black)), Rows(1, Frame(0, 100, Yellow), Rule(), Frame(6, 6, Black)));
        var beside = Of(Rows(0, Rule(), Frame(6, 5, Black)), Rows(1, Frame(0, 100, Yellow), Rule(), Frame(6, 5, Black)));

        Assert.Empty(across);
        Assert.Equal([Line(1, 3, 0, 2)], beside);
    }

    // ---- the lines that cross: the one that is later in the template is over the one that is earlier ------------------------------------------

    private static LaidOutElement Thin(double x = 11.5, double thickness = 1) => Placed(Rule(x, thickness, Black), 0, Row);

    private static LaidOutElement Thick(double x = 10, double thickness = 6) => Placed(Rule(x, thickness, Grey), 0, Row);

    [Fact]
    public void A_thin_rule_over_a_thick_one_in_every_section_is_drawn_after_it_and_both_are_one_line()
    {
        PageSection[] sections = [Rows(0, Thick(), Thin()), Rows(1, Thick(), Thin()), Rows(2, Thick(), Thin())];
        var runs = VerticalRuns.Of(sections, Extents);
        var lines = Lines(runs, sections);

        // The grey one is before the first black piece, which is the first element that is over it, and the black one is at its last piece, where
        // the grey one is under it: the black one is after the grey one.
        Assert.Equal([Line(0, 0, 0, 3), Line(2, 1, 0, 3)], lines);
        Assert.True(runs.Absorbs(0, 0) && runs.Absorbs(0, 1) && runs.Absorbs(2, 0) && runs.Absorbs(2, 1));
    }

    [Fact]
    public void A_thick_rule_that_cannot_be_one_line_is_drawn_piece_by_piece_before_the_thin_one_that_is_one_line()
    {
        // The grey rule has a fill before it in each section, so its line would be after the last of them, which is after the black piece of the
        // first section, which is across it: the grey pieces are drawn where they are, before the black pieces, and the black line is after them.
        PageSection[] sections = Enumerable.Range(0, 3).Select(row => Rows(row, Frame(0, 10, Yellow), Thick(), Thin())).ToArray();
        var runs = VerticalRuns.Of(sections, Extents);

        Assert.Equal([Line(2, 2, 0, 3)], Lines(runs, sections));
        Assert.False(runs.Absorbs(0, 1));
        Assert.True(runs.Absorbs(0, 2));
    }

    [Fact]
    public void Two_rules_that_are_drawn_between_the_same_two_elements_are_drawn_in_the_order_of_the_template()
    {
        // Two rules at 10 and 30 pt, with a fill between them (14 to 30 pt) before both and one after both: both lines go after the last fill, at
        // the end of the last section, and the rule that is first in the template is drawn first.
        PageSection[] sections = Enumerable.Range(0, 3)
            .Select(row => Rows(row, Frame(14, 16, Yellow), Rule(10, 4, Grey), Rule(30, 4, Red), Frame(14, 16, Yellow)))
            .ToArray();

        var here = VerticalRuns.Of(sections, Extents).Before(2, 4);

        Assert.NotNull(here);
        Assert.Equal([Grey, Red], here!.Select(line => line.Color).ToArray());
    }

    // ---- the letters of the texts: they cut a run where one line cannot keep them as they are ---------------------------------------------------

    private static LaidOutElement Letters(FontCollection fonts) => Printed(fonts, "Shelf Shelf Shelf", 0, 100); // across the rule at 10 to 14 pt

    private static LaidOutElement FarLetters(FontCollection fonts) => Printed(fonts, "Shelf", 50, 40); // beside the rule

    [Fact]
    public void Letters_that_are_before_the_rule_in_every_piece_put_the_one_line_where_the_last_piece_is_so_that_it_is_over_all_of_them()
    {
        using var fonts = TestFonts.Collection();

        var lines = Of(Rows(0, Letters(fonts), Rule()), Rows(1, Letters(fonts), Rule()), Rows(2, Letters(fonts), Rule()));

        Assert.Equal([Line(2, 1, 0, 3)], lines);
    }

    [Fact]
    public void Letters_across_the_rule_after_it_in_every_piece_leave_the_one_line_where_the_first_piece_is_so_that_it_is_before_all_of_them()
    {
        using var fonts = TestFonts.Collection();

        var lines = Of(Rows(0, Rule(), Letters(fonts)), Rows(1, Rule(), Letters(fonts)), Rows(2, Rule(), Letters(fonts)));

        Assert.Equal([Line(0, 0, 0, 3)], lines);
    }

    [Fact]
    public void Letters_that_are_beside_the_rule_or_do_not_reach_it_do_not_move_the_one_line()
    {
        using var fonts = TestFonts.Collection();

        // A text that only touches the rule has no letters over it: the common area must be above 0.
        var lines = Of(
            Rows(0, FarLetters(fonts), Rule()),
            Rows(1, Printed(fonts, "Shelf", 14, 40), Rule()),
            Rows(2, Rule(), Printed(fonts, "A", 0, 10)));

        Assert.Equal([Line(0, 1, 0, 3)], lines);
    }

    [Fact]
    public void Letters_across_the_rule_after_it_in_one_piece_and_before_it_in_a_later_one_cut_the_run_at_the_later_one()
    {
        using var fonts = TestFonts.Collection();

        // Letters after the rule in the first piece and before it in the last: no one line can be before the first and after the last, so the
        // run is cut where the last piece comes in, and the first two are one line, before the letters of the first.
        var lines = Of(Rows(0, Rule(), Letters(fonts)), Rows(1, Rule()), Rows(2, Letters(fonts), Rule()));

        Assert.Equal([Line(0, 0, 0, 2)], lines);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Letters_before_the_rule_of_one_piece_put_the_one_line_at_that_piece_and_not_before_it(int piece)
    {
        using var fonts = TestFonts.Collection();
        var sections = Enumerable.Range(0, 3).Select(i => i == piece ? Rows(i, Letters(fonts), Rule()) : Rows(i, Rule())).ToArray();

        var lines = Of(sections);

        // The pieces before it and after it are in the one line, which is at that piece.
        Assert.Equal([Line(piece, 1, 0, 3)], lines);
    }

    [Fact]
    public void Letters_before_and_after_the_rule_of_one_piece_put_the_one_line_at_that_piece()
    {
        using var fonts = TestFonts.Collection();

        // The letters before the rule of the second piece keep the line from going before it, and the letters after the rule keep it from going
        // after it.
        var lines = Of(Rows(0, Rule()), Rows(1, Letters(fonts), Rule(), Letters(fonts)), Rows(2, Rule()), Rows(3, Rule()));

        Assert.Equal([Line(1, 1, 0, 4)], lines);
    }

    [Fact]
    public void Letters_of_a_section_are_looked_at_in_that_section_only()
    {
        using var fonts = TestFonts.Collection();

        var lines = Of(Rows(0, Rule()), Rows(1, Letters(fonts)), Rows(1, Rule()));

        Assert.Equal([Line(0, 0, 0, 2)], lines);
    }
}
