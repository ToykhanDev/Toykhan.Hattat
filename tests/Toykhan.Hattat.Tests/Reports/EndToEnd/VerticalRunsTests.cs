using Toykhan.Hattat.Reports;
using static Toykhan.Hattat.Tests.Reports.EndToEnd.RunRig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Which pieces of the rules of a page are drawn as one line, asked of the runs as the renderer asks it: from the sections of a page that are made by
/// hand, in units. The report is drawn in <see cref="ReportDrawingTests"/>, where the same rule is held with real layouts, with pixels, and with
/// random pages.
/// </summary>
public class VerticalRunsTests
{
    private const long Row = 100 * Point;

    // A section 100 pt high that begins at the given row, with the elements given as they are printed (all of them from the top of the section, as
    // high as the section, unless they are a rule that is given a height).
    private static PageSection Rows(int row, params ReportElement[] elements) =>
        Section(row * Row, Row, elements.Select(element => Placed(element, 0, Row)).ToArray());

    private static RunSlot Slot(VerticalRuns runs, int section, int element = 0) => runs.Of(section, element);

    [Fact]
    public void A_page_with_no_piece_or_with_one_has_no_run()
    {
        Assert.Equal(RunRole.Alone, Slot(VerticalRuns.Of([Rows(0, Bar(0, 50, 2, Red))]), 0).Role);
        Assert.Equal(RunRole.Alone, Slot(VerticalRuns.Of([Rows(0, Rule())]), 0).Role);
        Assert.Equal(RunRole.Alone, Slot(VerticalRuns.Of([]), 0).Role);
    }

    [Fact]
    public void Rules_that_go_on_from_one_another_are_one_line_from_the_top_of_the_first_to_the_end_of_the_last_where_the_first_is()
    {
        var runs = VerticalRuns.Of([Rows(0, Rule()), Rows(1, Rule()), Rows(2, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2).Role);
    }

    [Fact]
    public void A_piece_is_found_by_its_section_and_its_place_in_it()
    {
        var runs = VerticalRuns.Of([Rows(0, Bar(0, 50, 2, Red), Rule()), Rows(1, Rule(), Bar(0, 50, 2, Red))]);

        Assert.Equal(RunRole.Alone, Slot(runs, 0, 0).Role);
        Assert.Equal(RunRole.Carrier, Slot(runs, 0, 1).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 0).Role);
        Assert.Equal(RunRole.Alone, Slot(runs, 1, 1).Role);
        Assert.Equal(RunRole.Alone, Slot(runs, 5, 5).Role);
    }

    [Fact]
    public void A_line_that_is_not_opaque_or_not_vertical_or_has_no_height_is_not_a_piece()
    {
        var runs = VerticalRuns.Of(
        [
            Rows(0, Rule(50, 4, Color.FromHex("#B0B0B080")), Bar(10, 50, 4, Grey), Rule()),
            Section(Row, Row, Placed(Rule(50, 4, Color.FromHex("#B0B0B080")), 0, Row), Placed(Rule(), 0, 0), Placed(Rule(), 0, Row)),
        ]);

        // Only the last element of each section is a piece, and the line that is not high enough to be one is not in the way of the others.
        Assert.Equal(RunRole.Alone, Slot(runs, 0, 0).Role);
        Assert.Equal(RunRole.Alone, Slot(runs, 0, 1).Role);
        Assert.Equal(RunRole.Carrier, Slot(runs, 0, 2).Role);
        Assert.Equal(RunRole.Alone, Slot(runs, 1, 0).Role);
        Assert.Equal(RunRole.Alone, Slot(runs, 1, 1).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 2).Role);
    }

    [Fact]
    public void Something_that_paints_over_the_rule_after_it_in_its_section_puts_the_line_under_it_where_the_first_piece_is()
    {
        var runs = VerticalRuns.Of([Rows(0, Rule(), Bar(0, 100, 2, Black)), Rows(1, Rule(), Bar(0, 100, 2, Black))]);

        // Each piece is over a black line, and none is under anything: the one line is the first piece, and it is under both black lines.
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 2 * Row), Slot(runs, 0, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 0).Role);
    }

    [Fact]
    public void Something_that_paints_under_the_rule_before_it_in_its_section_puts_the_line_over_it_where_the_last_piece_is()
    {
        var runs = VerticalRuns.Of([Rows(0, Frame(0, 100, Yellow), Rule()), Rows(1, Frame(0, 100, Yellow), Rule())]);

        Assert.Equal(RunRole.Absorbed, Slot(runs, 0, 1).Role);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 2 * Row), Slot(runs, 1, 1));
    }

    [Fact]
    public void A_piece_that_is_over_something_and_under_something_cuts_the_run_on_both_sides()
    {
        // The middle section has a fill before the rule and a black line after it, so the rule is over one and under the other; the sections
        // above and below it have nothing, and their rules can go with it only on the side where nothing is in the way.
        var both = Rows(1, Frame(0, 100, Yellow), Rule(), Bar(0, 100, 2, Black));
        var runs = VerticalRuns.Of([Rows(0, Rule()), both, Rows(2, Rule())]);

        // The first and the middle piece: the carrier is the middle one (under something), which comes after the first (over nothing) and before
        // the last (under nothing): all three are one line, drawn where the middle one is.
        Assert.Equal(RunRole.Absorbed, Slot(runs, 0, 0).Role);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 1, 1));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 0).Role);
    }

    [Fact]
    public void A_run_is_cut_where_the_one_line_would_cover_what_a_later_piece_is_under_and_lie_under_what_an_earlier_piece_is_over()
    {
        // The first piece is over a black line, the second is under a fill: no one line can be under the black line and over the fill, so the
        // second begins a run of its own, and the third, which has nothing, goes with it, drawn where the second is.
        var runs = VerticalRuns.Of([Rows(0, Rule(), Bar(0, 100, 2, Black)), Rows(1, Frame(0, 100, Yellow), Rule()), Rows(2, Rule())]);

        Assert.Equal(RunRole.Alone, Slot(runs, 0, 0).Role);
        Assert.Equal(new RunSlot(RunRole.Carrier, Row, 3 * Row), Slot(runs, 1, 1));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 0).Role);
    }

    [Fact]
    public void Paint_of_the_color_of_the_rule_and_paint_that_the_rule_does_not_meet_is_not_in_the_way()
    {
        var runs = VerticalRuns.Of(
        [
            Rows(0, Rule(), Bar(0, 100, 2, Grey)),
            Rows(1, Frame(0, 100, Yellow), Rule()),
            Rows(2, Rule(), Bar(15, 20, 2, Black)),
            Rows(3, Rule(), Bar(0, 9, 2, Black)),
        ]);

        // The bar of row 0 is the color of the rule, and the bars of rows 2 and 3 are a point from the right and the left edge of it: the only piece
        // that is under something is that of row 1, which is where the one line is.
        Assert.Equal(RunRole.Absorbed, Slot(runs, 0, 0).Role);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 4 * Row), Slot(runs, 1, 1));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 0).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 3, 0).Role);
    }

    [Fact]
    public void Only_the_section_of_a_piece_is_looked_at_for_what_is_over_or_under_it()
    {
        // The second section is as high as a section that runs into the next one: its black line is where the rule of the third section is. The
        // sections of a page do not overlap, so the line is not looked at for the third, and the one line is where the first piece is.
        var runs = VerticalRuns.Of([Rows(0, Rule()), Rows(1, Bar(0, 100, 2, Black)), Rows(1, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 2 * Row), Slot(runs, 0, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 0).Role);
    }

    [Fact]
    public void A_piece_that_is_drawn_on_the_page_in_two_sections_that_are_one_layout_is_a_piece_of_each()
    {
        // The same layout twice (a header that is printed again): each of the two has its own top, so their pieces are two, not one.
        var laid = Laid(Row, Placed(Rule(), 0, Row));
        var runs = VerticalRuns.Of([new PageSection(laid, 0, null, null), new PageSection(laid, Row, null, null)]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 2 * Row), Slot(runs, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1).Role);
    }

    [Fact]
    public void A_chain_of_thousands_of_pieces_is_one_run()
    {
        var sections = Enumerable.Range(0, 5_000).Select(row => Rows(row, Rule(), Frame(0, 100, null, Black, 1))).ToArray();

        var runs = VerticalRuns.Of(sections);

        // The outline is over the rule at its top and bottom: the first piece is over something, and no piece is under anything.
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 5_000 * Row), Slot(runs, 0, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 4_999, 0).Role);
    }

    // ---- the letters of the texts: they choose the place of the one line among those that keep what paints, and they never cut a run -----------

    private static ReportElement Letters => Label(0, 100); // a text with no background, over the rule (10 to 14 pt)

    private static ReportElement FarLetters => Label(50, 40); // a text with no background, beside the rule

    [Fact]
    public void Letters_that_are_before_the_rule_in_every_piece_put_the_one_line_where_the_last_piece_is_so_that_it_is_over_all_of_them()
    {
        var runs = VerticalRuns.Of([Rows(0, Letters, Rule()), Rows(1, Letters, Rule()), Rows(2, Letters, Rule())]);

        Assert.Equal(RunRole.Absorbed, Slot(runs, 0, 1).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 1).Role);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 2, 1));
    }

    [Fact]
    public void Letters_that_are_after_the_rule_in_every_piece_leave_the_one_line_where_the_first_piece_is_so_that_it_is_under_all_of_them()
    {
        var runs = VerticalRuns.Of([Rows(0, Rule(), Letters), Rows(1, Rule(), Letters), Rows(2, Rule(), Letters)]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 0, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 0).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 0).Role);
    }

    [Fact]
    public void Letters_that_are_beside_the_rule_or_do_not_reach_it_do_not_move_the_one_line()
    {
        // A text that only touches the rule has no letters over it: the common area must be above 0.
        var runs = VerticalRuns.Of([Rows(0, FarLetters, Rule()), Rows(1, Label(14, 40), Rule()), Rows(2, Rule(), Label(0, 10))]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 0, 1));
    }

    [Fact]
    public void Letters_do_not_cut_a_run_whichever_side_of_the_rule_they_are_on_in_each_piece()
    {
        // Letters after the rule in the first piece and before it in the last: no place keeps both, and the rule is still one line, drawn where the
        // first place is that keeps what paints, which is the first piece.
        var runs = VerticalRuns.Of([Rows(0, Rule(), Letters), Rows(1, Rule()), Rows(2, Letters, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 0, 0));
        Assert.Equal(RunRole.Absorbed, Slot(runs, 1, 0).Role);
        Assert.Equal(RunRole.Absorbed, Slot(runs, 2, 1).Role);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Letters_before_the_rule_of_one_piece_put_the_one_line_at_that_piece_and_not_before_it(int piece)
    {
        var sections = Enumerable.Range(0, 3).Select(i => i == piece ? Rows(i, Letters, Rule()) : Rows(i, Rule())).ToArray();

        var runs = VerticalRuns.Of(sections);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, piece, 1));
    }

    [Fact]
    public void Letters_before_and_after_the_rule_of_one_piece_put_the_one_line_at_that_piece()
    {
        // The letters before the rule of the second piece keep the line from going before it, and the letters after the rule keep it from going
        // after it.
        var runs = VerticalRuns.Of([Rows(0, Rule()), Rows(1, Letters, Rule(), Letters), Rows(2, Rule()), Rows(3, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 4 * Row), Slot(runs, 1, 1));
    }

    [Fact]
    public void The_one_line_is_put_among_the_places_that_keep_what_paints_where_the_letters_are_kept_too()
    {
        // The second piece is over a fill and the fourth is under a black line: the line has to be after the fill of the second and before the black
        // line of the fourth, so the carrier is the second, third or fourth piece.
        var plain = VerticalRuns.Of(
            [Rows(0, Rule()), Rows(1, Frame(0, 100, Yellow), Rule()), Rows(2, Rule()), Rows(3, Rule(), Bar(0, 100, 2, Black))]);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 4 * Row), Slot(plain, 1, 1));

        // With letters before the rule of the third piece the carrier is the third piece, and not the second.
        var third = VerticalRuns.Of(
            [Rows(0, Rule()), Rows(1, Frame(0, 100, Yellow), Rule()), Rows(2, Letters, Rule()), Rows(3, Rule(), Bar(0, 100, 2, Black))]);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 4 * Row), Slot(third, 2, 1));

        // With letters before the rule of the last piece the carrier is the last piece, which is as far as what paints lets it go.
        var last = VerticalRuns.Of(
            [Rows(0, Rule()), Rows(1, Frame(0, 100, Yellow), Rule()), Rows(2, Rule()), Rows(3, Letters, Rule(), Bar(0, 100, 2, Black))]);
        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 4 * Row), Slot(last, 3, 1));
    }

    [Fact]
    public void Letters_do_not_move_the_one_line_out_of_the_places_that_keep_what_paints()
    {
        // The first piece is over a black line, so the one line is the first piece; letters before the rule of the last piece would put it at the
        // last, which is not a place that keeps the black line over it, so they are not kept.
        var runs = VerticalRuns.Of([Rows(0, Rule(), Bar(0, 100, 2, Black)), Rows(1, Rule()), Rows(2, Letters, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 3 * Row), Slot(runs, 0, 0));
    }

    [Fact]
    public void Letters_of_a_section_are_looked_at_in_that_section_only()
    {
        var runs = VerticalRuns.Of([Rows(0, Rule()), Rows(1, Letters), Rows(1, Rule())]);

        Assert.Equal(new RunSlot(RunRole.Carrier, 0, 2 * Row), Slot(runs, 0, 0));
    }
}
