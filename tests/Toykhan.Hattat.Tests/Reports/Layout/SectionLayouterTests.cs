using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.LayoutRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// The layout of a section: which lines of a text are printed, how much a box grows, what slides down under it, how high the section is, and where
/// the lines stand in their boxes. A line of the text of these tests is 12 pt high, a whole number of units (<see cref="LineUnits"/>), so a number
/// that a test expects is worked out by hand from the height of a box and the number of lines.
/// </summary>
public sealed class SectionLayouterTests
{
    private const long Line = LineUnits;
    private const long Fit = ReportUnits.FitTolerance;

    // An Arabic sentence of nine words ("hello world, this is a long Arabic text for testing the distribution of lines"), written with escapes.
    private const string Arabic =
        "\U00000645\U00000631\U0000062D\U00000628\U00000627 \U00000628\U00000627\U00000644\U00000639\U00000627\U00000644\U00000645 "
        + "\U00000647\U00000630\U00000627 \U00000646\U00000635 \U00000639\U00000631\U00000628\U0000064A "
        + "\U00000637\U00000648\U0000064A\U00000644 \U00000644\U00000627\U0000062E\U0000062A\U00000628\U00000627\U00000631 "
        + "\U0000062A\U00000648\U00000632\U0000064A\U00000639 \U00000627\U00000644\U00000623\U00000633\U00000637\U00000631";

    private static string Path(int element, int section = 0) => ReportPaths.Element(section, element);

    // ---- the growth of a box --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void One_line_never_grows_its_box()
    {
        using var rig = new LayoutRig();
        var style = Style(8, 1.3);

        var laid = rig.Lay(Section(10, Label("one line", 0, 3.5, style: style)));

        var element = Assert.Single(laid.Elements);
        var text = Assert.IsType<TextLayout>(element.Text);
        Assert.True(FirstLine(text) > U(3.5) + Fit, "the case of the name: the only line is higher than its box and the margin of 0.1 mm");
        Assert.Equal(1, text.LineCount);
        Assert.Equal(U(3.5), element.Height);
        Assert.Equal(U(10), laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Theory]
    [InlineData(25.0, 5)]
    [InlineData(21.1, 5)]
    [InlineData(12.0, 2)]
    [InlineData(4.3, 1)]
    public void Lines_that_fit_the_box_do_not_grow_it(double boxMm, int lines)
    {
        // 21.1 mm is 59.8 pt, and five lines are 60 pt: they pass the box by less than 0.1 mm, which is the margin of a fit.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(boxMm + 5, Label(Lines(lines), 0, boxMm)));

        var element = Assert.Single(laid.Elements);
        Assert.Equal(lines, Assert.IsType<TextLayout>(element.Text).LineCount);
        Assert.Equal(U(boxMm), element.Height);
        Assert.Equal(U(boxMm + 5), laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Theory]
    [InlineData(8.5, 5, 3)]
    [InlineData(21.0, 5, 1)]
    [InlineData(21.1, 5, 0)]
    [InlineData(4.0, 3, 2)]
    [InlineData(25.0, 12, 7)]
    public void Growth_is_the_height_of_the_lines_after_those_that_fit(double boxMm, int lines, int linesOver)
    {
        // 8.5 mm (24.1 pt) holds two lines of 12 pt; 21.0 mm (59.5 pt) holds four, as five pass it by 0.17 mm; 4 mm holds none, and a box has one
        // line at least.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(boxMm + 2, Label(Lines(lines), 0, boxMm)));

        var element = Assert.Single(laid.Elements);
        Assert.Equal(lines, Assert.IsType<TextLayout>(element.Text).LineCount);
        Assert.Equal(U(boxMm) + (linesOver * Line), element.Height);
        Assert.Equal(U(boxMm + 2) + (linesOver * Line), laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void Side_by_side_the_tallest_growth_counts()
    {
        using var rig = new LayoutRig();
        var left = Label(Lines(3), 0, 5, widthMm: 80);
        var right = Label(Lines(5), 0, 5, xMm: 100, widthMm: 80);
        var below = Label("below", 5, 5, widthMm: 190, grows: false);

        var laid = rig.Lay(Section(10, left, right, below));

        Assert.Equal(U(5) + (2 * Line), laid.Elements[0].Height);
        Assert.Equal(U(5) + (4 * Line), laid.Elements[1].Height);
        Assert.Equal(U(5) + (4 * Line), laid.Elements[2].Top);
        Assert.Equal(U(5), laid.Elements[2].Height);
        Assert.Equal(U(10) + (4 * Line), laid.Height);
    }

    [Fact]
    public void An_element_beside_a_growing_one_with_no_overlap_sideways_is_pushed_down_as_well()
    {
        // The documents say it: only the vertical positions are compared, so a box that stands lower than a growing box, in a place that the growing box
        // does not reach sideways, slides by the growth all the same.
        using var rig = new LayoutRig();
        var growing = Label(Lines(4), 0, 5, widthMm: 80);
        var apart = Label("apart", 5, 5, xMm: 100, widthMm: 80, grows: false);

        var laid = rig.Lay(Section(10, growing, apart));

        Assert.Equal(U(5) + (3 * Line), laid.Elements[1].Top);
        Assert.Equal(U(10) + (3 * Line), laid.Height);
    }

    [Fact]
    public void One_under_the_other_growth_adds_up()
    {
        using var rig = new LayoutRig();
        var first = Label(Lines(3), 0, 5);
        var second = Label(Lines(4), 5, 5);
        var third = Label("last", 10, 5, grows: false);

        var laid = rig.Lay(Section(15, first, second, third));

        Assert.Equal(0, laid.Elements[0].Top - U(0));
        Assert.Equal(U(5) + (2 * Line), laid.Elements[1].Top);
        Assert.Equal(U(5) + (3 * Line), laid.Elements[1].Height);
        Assert.Equal(U(10) + (5 * Line), laid.Elements[2].Top);
        Assert.Equal(U(15) + (5 * Line), laid.Height);
    }

    [Theory]
    [InlineData(4.0, 4.0)]
    [InlineData(35.0, 4.0)]
    public void Boxes_that_touch_push_each_other(double upperTopMm, double upperHeightMm)
    {
        // The two pairs of the measurement of the design: a box of 4 mm on one of 4 mm (8 mm), and one of 4 mm below the 35 mm line (39 mm).
        using var rig = new LayoutRig();
        var upper = Label(Lines(3), upperTopMm, upperHeightMm);
        var lower = Label("lower", upperTopMm + upperHeightMm, 4, grows: false);

        var laid = rig.Lay(Section(upperTopMm + upperHeightMm + 4, upper, lower));

        Assert.Equal(U(upperHeightMm) + (2 * Line), laid.Elements[0].Height);
        Assert.Equal(U(upperTopMm + upperHeightMm) + (2 * Line), laid.Elements[1].Top);
    }

    [Fact]
    public void Boxes_on_the_tenth_of_a_millimetre_grid_that_touch_push_each_other_by_what_the_upper_one_grows()
    {
        // A box of tenths of a millimetre whose lower edge is the upper edge of the next one: the lengths are rounded down to units one by one, and
        // the sum of two of them is not the number of units of the sum. The upper box has four lines and holds as many as its height says.
        using var rig = new LayoutRig();
        for (var top = 0; top <= 200; top += 7)
        {
            for (var height = 10; height <= 200; height++)
            {
                var upperHeightMm = height / 10.0;
                var lowerTopMm = (top + height) / 10.0;
                var section = Section(lowerTopMm + 1, Label("a\nb\nc\nd", top / 10.0, upperHeightMm), Rectangle(lowerTopMm, 1));

                var laid = rig.Lay(section);

                var fit = Math.Clamp((U(upperHeightMm) + Fit) / Line, 1, 4);
                var growth = (4 - fit) * Line;
                Assert.True(
                    laid.Elements[1].Top == U(lowerTopMm) + growth && laid.Elements[0].Height == U(upperHeightMm) + growth,
                    $"top {top / 10.0} mm, height {upperHeightMm} mm: lower box at {laid.Elements[1].Top}, expected {U(lowerTopMm) + growth}");
            }
        }
    }

    [Fact]
    public void Boxes_at_one_height_do_not_push_each_other()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(10, Label(Lines(3), 0, 5, widthMm: 80), Label(Lines(3), 0, 5, xMm: 100, widthMm: 80)));

        Assert.Equal(0, laid.Elements[0].Top);
        Assert.Equal(0, laid.Elements[1].Top);
        Assert.Equal(U(10) + (2 * Line), laid.Height);
    }

    [Fact]
    public void A_box_that_reaches_into_the_next_by_more_than_a_twentieth_of_a_millimetre_does_not_push_it()
    {
        // The upper box passes the top edge of the lower by 0.06 mm: they are not above and below, so the one that grows does not push the other.
        using var rig = new LayoutRig();
        var upper = Label(Lines(3), 0, 5);
        var lower = Label("lower", 4.94, 3, grows: false);
        var closer = Label("closer", 4.96, 3, grows: false);

        var laid = rig.Lay(Section(8, upper, lower, closer));

        Assert.Equal(U(4.94), laid.Elements[1].Top);
        Assert.Equal(U(4.96) + (2 * Line), laid.Elements[2].Top);
    }

    [Fact]
    public void An_element_below_two_that_grow_slides_by_the_larger_of_the_two_and_not_their_sum()
    {
        using var rig = new LayoutRig();
        var left = Label(Lines(4), 0, 5, widthMm: 80);
        var right = Label(Lines(2), 2, 3, xMm: 100, widthMm: 80);
        var below = Rectangle(5, 3);

        var laid = rig.Lay(Section(8, left, right, below));

        Assert.Equal(U(5) + (3 * Line), laid.Elements[2].Top);
        Assert.Equal(U(8) + (3 * Line), laid.Height);
    }

    [Theory]
    [InlineData(ReportSectionKind.ReportHeader)]
    [InlineData(ReportSectionKind.GroupHeader)]
    [InlineData(ReportSectionKind.Detail)]
    [InlineData(ReportSectionKind.GroupFooter)]
    [InlineData(ReportSectionKind.ReportFooter)]
    public void Every_section_but_the_page_header_and_the_page_footer_grows_with_its_texts(ReportSectionKind kind)
    {
        // Three lines in a box of one: the section grows by the two lines that the box does not hold, a note at the foot of a report included.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(kind, 5, Label(Lines(3), 0, 5)));

        Assert.Equal(3, Assert.IsType<TextLayout>(laid.Elements[0].Text).LineCount);
        Assert.Equal(U(5) + (2 * Line), laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Theory]
    [InlineData(" ", 1)]
    [InlineData("\n", 1)]
    [InlineData("\n\n\n", 3)]
    public void A_text_of_spaces_and_line_ends_is_not_an_empty_text(string text, int lines)
    {
        // Only "" has nothing to print: a space and a line end are lines, as high as any, and they grow a box that holds one.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(5, Label(text, 0, 5)));

        Assert.Equal(lines, Assert.IsType<TextLayout>(laid.Elements[0].Text).LineCount);
        Assert.Equal(U(5) + ((lines - 1) * Line), laid.Height);
    }

    [Theory]
    [InlineData(ReportSectionKind.Detail, false)]
    [InlineData(ReportSectionKind.PageFooter, true)]
    public void A_text_that_does_not_grow_is_cut_at_the_width_and_not_wrapped_in_a_section_when_lines_are_left_out_too(
        ReportSectionKind kind,
        bool grows)
    {
        // The same text in a detail whose element does not grow and in a page footer whose element does (the page footer does not grow, so it is as
        // if the element did not): the first line is cut at the width, the second is the second paragraph, and each ends with one ellipsis.
        using var rig = new LayoutRig();
        const string text = "a line that is much too wide for the box of thirty millimetres\nL2\nL3\nL4";

        var laid = rig.Lay(Section(kind, 10, Label(text, 0, 8.5, widthMm: 30, grows: grows)));

        var layout = Assert.IsType<TextLayout>(laid.Elements[0].Text);
        Assert.Equal(2, layout.LineCount);
        Assert.Equal("L2", LineText(layout, 1));
        Assert.All(layout.LayoutLines, line => Assert.Equal(1, line.Fragments.Count(fragment => fragment.TextLength == 0)));
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Theory]
    [InlineData(ReportUnits.OrderTolerance, true)]
    [InlineData(ReportUnits.OrderTolerance + 1, false)]
    public void An_element_is_under_a_box_that_grows_to_the_margin_of_the_order_and_to_the_unit(long over, bool pushed)
    {
        // The lower element starts above the bottom of the upper one by the margin of the order: it slides. By one unit more it does not.
        using var rig = new LayoutRig();
        var upper = Label(Lines(3), 0, 5);
        var lower = Rectangle(1, 2) with { Y = ReportUnits.ToLength(U(5) - over) };

        var laid = rig.Lay(Section(8, upper, lower));

        Assert.Equal(U(5) - over + (pushed ? 2 * Line : 0), laid.Elements[1].Top);
    }

    // ---- the page limit -------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(7, 7, false)]
    [InlineData(8, 7, true)]
    [InlineData(20, 7, true)]
    [InlineData(3, 3, false)]
    public void A_form_that_fills_the_body_keeps_the_lines_that_fit(int lines, int printed, bool cut)
    {
        // A form as high as the body of the page, an address box of 25 mm with lines of 10 pt: seven fit (70 pt in 70.9 pt) and eight do not.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(257, Label(Lines(lines), 10, 25, style: Style(8, 1.25))), bodyMm: 257);

        var element = Assert.Single(laid.Elements);
        var text = Assert.IsType<TextLayout>(element.Text);
        Assert.Equal(printed, text.LineCount);
        Assert.Equal(cut, text.IsTruncated);
        Assert.Equal(U(25), element.Height);
        Assert.Equal(U(257), laid.Height);
        var warnings = rig.Warnings.ToList();
        if (cut)
        {
            var warning = Assert.Single(warnings);
            Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
            Assert.Equal(Path(0), warning.Path);
            Assert.Equal(1, warning.Count);
        }
        else
        {
            Assert.Empty(warnings);
        }
    }

    [Theory]
    [InlineData(28.38, 4, 2)]
    [InlineData(28.34, 3, 1)]
    [InlineData(20.0, 2, 0)]
    public void Growth_stops_at_the_room_that_the_body_has_left_and_the_margin_of_a_tenth_of_a_millimetre(double bodyMm, int printed, int linesOver)
    {
        // The section is 20 mm and the body bodyMm: 8.38 mm (23.75 pt) of room holds two lines of 12 pt to a margin of 0.1 mm, and 8.34 mm (23.64 pt)
        // holds one.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(20, Label(Lines(10), 0, 8.5)), bodyMm);

        var element = Assert.Single(laid.Elements);
        Assert.Equal(printed, Assert.IsType<TextLayout>(element.Text).LineCount);
        Assert.Equal(U(8.5) + (linesOver * Line), element.Height);
        Assert.Equal(U(20) + (linesOver * Line), laid.Height);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_section_that_is_higher_than_the_body_has_no_room_to_grow()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(40, Label(Lines(10), 0, 8.5)), bodyMm: 30);

        var element = Assert.Single(laid.Elements);
        Assert.Equal(2, Assert.IsType<TextLayout>(element.Text).LineCount);
        Assert.Equal(U(8.5), element.Height);
        Assert.Equal(U(40), laid.Height);
    }

    [Fact]
    public void The_room_that_is_left_is_shared_by_what_is_above()
    {
        // A section of 20 mm in a body of 39.05 mm: room of 19.05 mm, which is 54 pt. The first box grows by two lines (24 pt); the second slides by
        // that, and may grow by what is left: 30 pt, two more lines.
        using var rig = new LayoutRig();
        var first = Label(Lines(3), 0, 5);
        var second = Label(Lines(6), 5, 5);

        var laid = rig.Lay(Section(20, first, second), bodyMm: 39.05);

        Assert.Equal(U(5) + (2 * Line), laid.Elements[0].Height);
        Assert.Equal(U(5) + (2 * Line), laid.Elements[1].Top);
        Assert.Equal(3, Assert.IsType<TextLayout>(laid.Elements[1].Text).LineCount);
        Assert.Equal(U(5) + (2 * Line), laid.Elements[1].Height);
        Assert.Equal(U(20) + (4 * Line), laid.Height);
        Assert.Equal(Path(1), Assert.Single(rig.Warnings.ToList()).Path);
    }

    [Theory]
    [InlineData(ReportSectionKind.PageHeader)]
    [InlineData(ReportSectionKind.PageFooter)]
    public void A_page_header_and_a_page_footer_do_not_grow(ReportSectionKind kind)
    {
        // The check of the template refuses a text that grows in them; the layout holds to it all the same, and wraps nothing.
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(kind, 10, Label(Lines(5), 0, 8.5)), bodyMm: 500);

        var element = Assert.Single(laid.Elements);
        Assert.Equal(2, Assert.IsType<TextLayout>(element.Text).LineCount);
        Assert.Equal(U(8.5), element.Height);
        Assert.Equal(U(10), laid.Height);
        var warning = Assert.Single(rig.Warnings.ToList());
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal(1, warning.Count);
    }

    // ---- the lines of a text --------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("alpha\nbeta", 2)]
    [InlineData("alpha\r\nbeta", 2)]
    [InlineData("alpha\rbeta", 2)]
    [InlineData("alpha\n\nbeta", 3)]
    [InlineData("alpha\n", 1)]
    public void A_line_feed_starts_a_line_in_a_box_that_does_not_grow(string text, int lines)
    {
        // The box of 14 mm holds three lines of 12 pt: the lines of the text are printed as they are, without a warning (a carriage return and a line
        // feed are one).
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(14, Label(text, 0, 14, grows: false)));

        var layout = Assert.IsType<TextLayout>(Assert.Single(laid.Elements).Text);
        Assert.Equal(lines, layout.LineCount);
        Assert.False(layout.IsTruncated);
        Assert.Empty(rig.Warnings.ToList());
        Assert.StartsWith("alpha", LineText(layout, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_that_the_box_does_not_hold_is_cut_with_an_ellipsis_and_a_warning_when_it_does_not_grow()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(10, Label(Lines(5), 0, 10, grows: false)));

        var element = Assert.Single(laid.Elements);
        var layout = Assert.IsType<TextLayout>(element.Text);
        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(U(10), element.Height);
        Assert.Equal(U(10), laid.Height);
        Assert.Equal(ReportWarningKind.TextCut, Assert.Single(rig.Warnings.ToList()).Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Spaces_in_a_row_are_kept(bool grows)
    {
        using var rig = new LayoutRig();

        var wide = rig.Lay(Section(10, Label("  a   b  ", 0, 8, grows: grows)));
        var narrow = rig.Lay(Section(10, Label("a b", 0, 8, grows: grows)));

        var layout = Assert.IsType<TextLayout>(Assert.Single(wide.Elements).Text);
        Assert.Equal("  a   b  ", layout.Text);
        Assert.Equal(1, layout.LineCount);
        Assert.Equal(0, layout.Lines[0].TextStart);
        Assert.Equal("  a   b  ".Length, layout.Lines[0].TextLength);
        Assert.True(layout.Lines[0].Width.Points > Assert.IsType<TextLayout>(Assert.Single(narrow.Elements).Text).Lines[0].Width.Points + 5);
    }

    [Fact]
    public void An_empty_text_has_nothing_to_print_grows_nothing_and_does_not_warn()
    {
        using var rig = new LayoutRig();
        var empty = Label(string.Empty, 0, 5) with { Background = Color.Black };

        var laid = rig.Lay(Section(10, empty, Label("below", 5, 5, grows: false)));

        Assert.Null(laid.Elements[0].Text);
        Assert.Equal(U(5), laid.Elements[0].Height);
        Assert.Equal(U(5), laid.Elements[1].Top);
        Assert.Equal(U(10), laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void A_text_that_does_not_grow_is_not_wrapped_and_one_that_grows_is()
    {
        using var rig = new LayoutRig();
        const string sentence = "a sentence that is far too long for the width of this narrow box of the form";

        var fixedBox = rig.Lay(Section(20, Label(sentence, 0, 8, widthMm: 20, grows: false)));
        var growing = rig.Lay(Section(20, Label(sentence, 0, 8, widthMm: 20, grows: true)));

        var kept = Assert.IsType<TextLayout>(Assert.Single(fixedBox.Elements).Text);
        Assert.Equal(1, kept.LineCount);
        Assert.True(kept.IsTruncated);
        var wrapped = Assert.IsType<TextLayout>(Assert.Single(growing.Elements).Text);
        Assert.True(wrapped.LineCount > 2);
        Assert.False(wrapped.IsTruncated);
        Assert.Equal(ReportWarningKind.TextCut, Assert.Single(rig.Warnings.ToList()).Kind);
    }

    // ---- the place of the lines in the box ------------------------------------------------------------------------------------------------

    [Fact]
    public void Middle_and_top_start_a_one_line_row_at_one_height()
    {
        // A box of 5 mm holds one line. Side by side, one has three lines and grows, one has one, and each is Middle or Top: the first lines are at
        // one height.
        using var rig = new LayoutRig();

        foreach (var vertical in new[] { VerticalAlign.Middle, VerticalAlign.Top })
        {
            var tall = Label(Lines(3), 0, 5, widthMm: 80, vertical: vertical);
            var single = Label("one line", 0, 5, xMm: 100, widthMm: 80, vertical: vertical);

            var laid = rig.Lay(Section(5, tall, single));

            Assert.Equal(U(5) + (2 * Line), laid.Elements[0].Height);
            Assert.Equal(laid.Elements[0].TextTop, laid.Elements[1].TextTop);
            var expected = vertical == VerticalAlign.Middle ? (U(5) - Line) >> 1 : 0;
            Assert.Equal(laid.Elements[0].Top + expected, laid.Elements[0].TextTop);
        }
    }

    [Fact]
    public void Middle_in_a_box_that_holds_several_lines_centres_the_lines_that_fit_and_there_is_no_common_start()
    {
        // 10 mm holds two lines. Middle centres what fits: one line stands lower than the first of two (the design says so: there is no guarantee).
        using var rig = new LayoutRig();
        var oneLine = Label("one", 0, 10, widthMm: 80, vertical: VerticalAlign.Middle);
        var twoLines = Label(Lines(2), 0, 10, xMm: 100, widthMm: 80, vertical: VerticalAlign.Middle);
        var growing = Label(Lines(5), 0, 10, xMm: 200, widthMm: 80, vertical: VerticalAlign.Middle);

        var laid = rig.Lay(Section(10, oneLine, twoLines, growing));

        Assert.Equal((U(10) - Line) >> 1, laid.Elements[0].TextTop);
        Assert.Equal((U(10) - (2 * Line)) >> 1, laid.Elements[1].TextTop);
        Assert.Equal(laid.Elements[1].TextTop, laid.Elements[2].TextTop);
        Assert.Equal(U(10) + (3 * Line), laid.Elements[2].Height);
    }

    [Fact]
    public void The_place_of_the_first_line_is_the_top_of_the_box_after_it_has_slid()
    {
        using var rig = new LayoutRig();
        var upper = Label(Lines(3), 0, 5);
        var lower = Label(Lines(1), 5, 8, vertical: VerticalAlign.Middle);
        var top = Label("top", 5, 5, xMm: 100);

        var laid = rig.Lay(Section(13, upper, lower, top));

        var slide = 2 * Line;
        Assert.Equal(U(5) + slide, laid.Elements[1].Top);
        Assert.Equal(U(5) + slide + ((U(8) - Line) >> 1), laid.Elements[1].TextTop);
        Assert.Equal(laid.Elements[2].Top, laid.Elements[2].TextTop);
    }

    // ---- the other elements ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_stretched_frame_reaches_the_grown_section()
    {
        using var rig = new LayoutRig();
        var frame = Rectangle(0, 30, stretch: true);
        var grown = Label(Lines(3), 5, 5);
        var below = Rectangle(10, 20, stretch: true, xMm: 120, widthMm: 10);
        var plain = Rectangle(10, 20, xMm: 140, widthMm: 10);

        var laid = rig.Lay(Section(30, frame, grown, below, plain));

        var slide = 2 * Line;
        Assert.Equal(0, laid.Elements[0].Top);
        Assert.Equal(U(30) + slide, laid.Elements[0].Height);
        Assert.Equal(U(30) + slide, laid.Height);
        // A frame whose top edge is below the text slides with it, and its bottom edge goes down by the growth of the section: it keeps its height.
        Assert.Equal(U(10) + slide, laid.Elements[2].Top);
        Assert.Equal(U(20), laid.Elements[2].Height);
        Assert.Equal(U(10) + U(20) + slide, laid.Elements[2].Top + laid.Elements[2].Height);
        // A rectangle that is not stretched slides and keeps its height; it does not grow with the section.
        Assert.Equal(U(10) + slide, laid.Elements[3].Top);
        Assert.Equal(U(20), laid.Elements[3].Height);
    }

    [Fact]
    public void A_stretched_line_below_moves_with_the_growth()
    {
        using var rig = new LayoutRig();
        var grown = Label(Lines(3), 0, 5, widthMm: 80);
        var below = VerticalLine(5, 15, stretch: true, xMm: 150);
        var whole = VerticalLine(0, 20, stretch: true, xMm: 160);
        var fixedLine = VerticalLine(5, 15, xMm: 170);
        var rule = HorizontalLine(5, thicknessMm: 0.3);

        var laid = rig.Lay(Section(20, grown, below, whole, fixedLine, rule));

        var slide = 2 * Line;
        Assert.Equal(U(5) + slide, laid.Elements[1].Top);
        Assert.Equal(U(15), laid.Elements[1].Height);
        Assert.Equal(U(20) + slide, laid.Height);
        Assert.Equal(U(5) + U(15) + slide, laid.Elements[1].Top + laid.Elements[1].Height);
        Assert.Equal(0, laid.Elements[2].Top);
        Assert.Equal(U(20) + slide, laid.Elements[2].Height);
        Assert.Equal(U(5) + slide, laid.Elements[3].Top);
        Assert.Equal(U(15), laid.Elements[3].Height);
        Assert.Equal(U(5) + slide, laid.Elements[4].Top);
        Assert.Equal(U(0.3), laid.Elements[4].Height);
    }

    [Fact]
    public void A_stretched_element_does_not_push_what_is_under_it()
    {
        // The part that a frame is stretched by is not a growth of the frame: the box under the frame is not pushed by it (only by what is above it).
        using var rig = new LayoutRig();
        var grown = Label(Lines(3), 6, 5, widthMm: 80);
        var frame = Rectangle(0, 8, stretch: true, xMm: 100, widthMm: 10);
        var under = Label("under", 8, 5, xMm: 150, grows: false);

        var laid = rig.Lay(Section(13, grown, frame, under));

        Assert.Equal(U(8), laid.Elements[2].Top);
        Assert.Equal(U(8) + (2 * Line), laid.Elements[1].Height);
    }

    [Fact]
    public void A_picture_and_a_line_slide_with_the_growth_and_keep_their_own_height()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(20, Label(Lines(3), 0, 5, widthMm: 80), Picture(5, 10), HorizontalLine(5, thicknessMm: 0)));

        Assert.Equal(U(5) + (2 * Line), laid.Elements[1].Top);
        Assert.Equal(U(10), laid.Elements[1].Height);
        Assert.Null(laid.Elements[1].Text);
        Assert.Equal(U(5) + (2 * Line), laid.Elements[2].Top);
        Assert.Equal(0, laid.Elements[2].Height);
    }

    // ---- the number of lines that is asked for --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Max_lines_holds_for_every_text(bool grows)
    {
        // A static text, a column, a parameter and an aggregate, each with three lines to print and a limit of two.
        using var rig = new LayoutRig();
        var texts = new ReportTextElement[]
        {
            Label(Lines(3), 0, 20, grows: grows, maxLines: 2),
            new ColumnElement
            {
                Column = "title",
                Y = Length.Mm(20),
                Width = Length.Mm(100),
                Height = Length.Mm(20),
                Style = Style(),
                CanGrow = grows,
                MaxLines = 2,
            },
            new ParameterElement
            {
                Name = "note",
                Y = Length.Mm(40),
                Width = Length.Mm(100),
                Height = Length.Mm(20),
                Style = Style(),
                CanGrow = grows,
                MaxLines = 2,
            },
            new AggregateElement
            {
                Function = AggregateFunction.Count,
                Y = Length.Mm(60),
                Width = Length.Mm(100),
                Height = Length.Mm(20),
                Style = Style(),
                CanGrow = grows,
                MaxLines = 2,
            },
        };
        rig.Values.Texts[Path(1)] = Lines(3);
        rig.Values.Texts[Path(2)] = Lines(3);
        rig.Values.Texts[Path(3)] = Lines(3);

        var laid = rig.Lay(Section(80, texts));

        foreach (var element in laid.Elements)
        {
            var layout = Assert.IsType<TextLayout>(element.Text);
            Assert.Equal(2, layout.LineCount);
            Assert.True(layout.IsTruncated);
        }

        Assert.Equal(4, rig.Warnings.ToList().Count(warning => warning.Kind == ReportWarningKind.TextCut && warning.Count == 1));
    }

    [Theory]
    [InlineData(10, 6, 6, false)]
    [InlineData(3, 3, 3, false)]
    [InlineData(1, 1, 4, true)]
    [InlineData(4, 4, 6, true)]
    public void The_most_lines_is_a_limit_and_not_a_number_of_lines_to_print(int maxLines, int printed, int lines, bool cut)
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(50, Label(Lines(lines), 0, 5, maxLines: maxLines)));

        var layout = Assert.IsType<TextLayout>(Assert.Single(laid.Elements).Text);
        Assert.Equal(printed, layout.LineCount);
        Assert.Equal(cut, layout.IsTruncated);
        Assert.Equal(U(5) + ((printed - 1) * Line), laid.Elements[0].Height);
        Assert.Equal(cut ? 1 : 0, rig.Warnings.ToList().Count);
    }

    [Fact]
    public void The_most_lines_and_the_room_together_give_the_fewest_lines()
    {
        // Room for two lines to grow (the box holds two of its own, so four) and a limit of three: three; with a limit of six: four.
        using var rig = new LayoutRig();

        var limit = rig.Lay(Section(20, Label(Lines(8), 0, 8.5, maxLines: 3)), bodyMm: 28.38);
        var room = rig.Lay(Section(20, Label(Lines(8), 0, 8.5, maxLines: 6)), bodyMm: 28.38);

        Assert.Equal(3, Assert.IsType<TextLayout>(limit.Elements[0].Text).LineCount);
        Assert.Equal(U(8.5) + Line, limit.Elements[0].Height);
        Assert.Equal(4, Assert.IsType<TextLayout>(room.Elements[0].Text).LineCount);
        Assert.Equal(U(8.5) + (2 * Line), room.Elements[0].Height);
    }

    [Fact]
    public void Cut_text_is_counted_once_per_element()
    {
        // One element is cut for its lines, one for its width and its lines at once, one is not cut; and the same section is laid out again for a
        // second print.
        using var rig = new LayoutRig();
        const string wide = "a line that is much too wide for its box of three centimetres";
        var byLines = Label(Lines(9), 0, 20, widthMm: 100, grows: false);
        var byBoth = Label(wide + "\n" + Lines(9), 20, 20, widthMm: 30, grows: false);
        var whole = Label("short", 40, 5, grows: false);
        var section = Section(50, byLines, byBoth, whole);

        rig.Lay(section);

        var first = rig.Warnings.ToList();
        OrdinalAssert.Equal([Path(0), Path(1)], first.Select(warning => warning.Path));
        Assert.All(first, warning => Assert.Equal(1, warning.Count));
        Assert.All(first, warning => Assert.Equal(ReportWarningKind.TextCut, warning.Kind));
        Assert.All(first, warning => Assert.Null(warning.Name));

        rig.Lay(section);

        Assert.All(rig.Warnings.ToList(), warning => Assert.Equal(2, warning.Count));
    }

    // ---- scripts that wrap and break differently --------------------------------------------------------------------------------------------

    [Fact]
    public void Arabic_text_grows_the_box_by_the_lines_after_those_that_fit()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(10, Label(Arabic, 0, 5, widthMm: 30)));

        var element = Assert.Single(laid.Elements);
        var layout = Assert.IsType<TextLayout>(element.Text);
        Assert.True(layout.LineCount >= 3, $"the text has {layout.LineCount} lines in 30 mm");
        Assert.All(layout.Lines, line => Assert.True(line.IsRightToLeft));
        Assert.False(layout.IsTruncated);
        var over = LineHeights(layout).Skip(1).Sum();
        Assert.Equal(U(5) + over, element.Height);
        Assert.Equal(U(10) + over, laid.Height);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void Chinese_text_breaks_between_characters_and_grows_the_box_by_the_lines_after_those_that_fit()
    {
        using var rig = new LayoutRig();
        var chinese = string.Concat(Enumerable.Repeat("\U00004E0A\U00004E2D\U00005355\U00006587\U00007269", 10));

        var laid = rig.Lay(Section(10, Label(chinese, 0, 5, widthMm: 30)));

        var element = Assert.Single(laid.Elements);
        var layout = Assert.IsType<TextLayout>(element.Text);
        Assert.True(layout.LineCount >= 5, $"the text has {layout.LineCount} lines in 30 mm");
        var over = LineHeights(layout).Skip(1).Sum();
        Assert.Equal(U(5) + over, element.Height);
        Assert.Equal(U(10) + over, laid.Height);
    }

    [Fact]
    public void A_cut_of_Arabic_text_that_does_not_grow_ends_with_the_lines_that_fit_and_one_warning()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(10, Label(Arabic, 0, 5, widthMm: 20, grows: false)));

        var layout = Assert.IsType<TextLayout>(Assert.Single(laid.Elements).Text);
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    // ---- what is asked and in which order -------------------------------------------------------------------------------------------------

    [Fact]
    public void Elements_stay_in_the_order_of_the_template()
    {
        // The calculation goes from the top, and the last of the template is the first by its place: the result keeps the order of the template.
        using var rig = new LayoutRig();
        var below = Label("below", 10, 5, grows: false);
        var middle = Rectangle(5, 5);
        var upper = Label(Lines(3), 0, 5);
        var section = Section(15, below, middle, upper);

        var laid = rig.Lay(section, sectionIndex: 4);

        Assert.Equal(3, laid.Elements.Count);
        for (var i = 0; i < 3; i++)
        {
            Assert.Same(section.Elements[i], laid.Elements[i].Element);
            Assert.Equal(ReportPaths.Element(4, i), laid.Elements[i].Path);
        }

        Assert.Equal(U(10) + (2 * Line), laid.Elements[0].Top);
        Assert.Equal(U(5) + (2 * Line), laid.Elements[1].Top);
        Assert.Equal(0, laid.Elements[2].Top);
        Assert.Same(section, laid.Section);
        Assert.Equal(4, laid.SectionIndex);
    }

    [Fact]
    public void The_texts_are_asked_in_the_order_of_the_template_with_the_row_and_the_range()
    {
        using var rig = new LayoutRig();
        var section = Section(
            30,
            Label("static", 20, 5, grows: false),
            new ColumnElement { Column = "title", Y = Length.Mm(10), Width = Length.Mm(100), Height = Length.Mm(5), Style = Style() },
            new PageNumberElement { Y = Length.Mm(15), Width = Length.Mm(100), Height = Length.Mm(5), Style = Style() },
            Picture(0, 5),
            new AggregateElement
            {
                Function = AggregateFunction.Sum,
                Column = "price",
                Width = Length.Mm(100),
                Height = Length.Mm(5),
                Style = Style(),
            },
            new ParameterElement { Name = "note", Y = Length.Mm(25), Width = Length.Mm(100), Height = Length.Mm(5), Style = Style() });

        var laid = rig.Lay(section, sectionIndex: 2, valueRow: 4, firstRow: 3, lastRow: 7);

        OrdinalAssert.Equal(
            [
                "text Sections[2].Elements[0] row 4 of 3..7",
                "text Sections[2].Elements[1] row 4 of 3..7",
                "text Sections[2].Elements[4] row 4 of 3..7",
                "text Sections[2].Elements[5] row 4 of 3..7",
            ],
            rig.Values.Asked());
        Assert.Empty(rig.Values.KeyAsks);
        Assert.Null(laid.Elements[2].Text);
        Assert.Null(laid.Elements[3].Text);
        Assert.NotNull(laid.Elements[1].Text);
        Assert.Equal(U(15), laid.Elements[2].Top);
        Assert.Equal(U(5), laid.Elements[2].Height);
    }

    [Fact]
    public void A_report_with_no_row_asks_with_the_row_and_the_range_that_it_has()
    {
        using var rig = new LayoutRig();

        rig.Lay(Section(10, Label("a", 0, 5, grows: false)), valueRow: -1, firstRow: 0, lastRow: -1);

        OrdinalAssert.Equal(["text Sections[0].Elements[0] row -1 of 0..-1"], rig.Values.Asked());
    }

    [Fact]
    public void The_text_that_the_values_give_is_the_text_that_is_laid_out()
    {
        using var rig = new LayoutRig();
        rig.Values.TextFor = ask => ask.Element is ColumnElement ? "from the data\nin two lines" : null;
        var section = Section(
            20,
            new ColumnElement { Column = "title", Width = Length.Mm(100), Height = Length.Mm(10), Style = Style() },
            Label("a static text", 10, 5));

        var laid = rig.Lay(section);

        var column = Assert.IsType<TextLayout>(laid.Elements[0].Text);
        Assert.Equal("from the data\nin two lines", column.Text);
        Assert.Equal(2, column.LineCount);
        Assert.Equal("a static text", Assert.IsType<TextLayout>(laid.Elements[1].Text).Text);
    }

    [Fact]
    public void A_section_is_laid_out_the_same_every_time()
    {
        using var rig = new LayoutRig();
        var section = Section(
            20,
            Label(Lines(4), 0, 5),
            Rectangle(5, 5, stretch: true),
            Label("two", 10, 5, grows: false, vertical: VerticalAlign.Middle));

        var first = rig.Lay(section);
        var second = rig.Lay(section);

        Assert.Equal(first.Height, second.Height);
        for (var i = 0; i < first.Elements.Count; i++)
        {
            Assert.Equal(first.Elements[i].Top, second.Elements[i].Top);
            Assert.Equal(first.Elements[i].Height, second.Elements[i].Height);
            Assert.Equal(first.Elements[i].TextTop, second.Elements[i].TextTop);
            Assert.Equal(first.Elements[i].Text?.LineCount, second.Elements[i].Text?.LineCount);
        }
    }

    [Fact]
    public void A_section_without_elements_is_as_high_as_it_is_designed()
    {
        using var rig = new LayoutRig();

        var laid = rig.Lay(Section(12.3));

        Assert.Empty(laid.Elements);
        Assert.Equal(U(12.3), laid.Height);
    }

    // ---- fonts ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_warnings_of_the_fonts_are_not_collected_by_the_layout()
    {
        // The Chinese character is in none of the fonts of the collection: the layout has the warning, and the warnings of the report do not (the one
        // that puts the layout on a page takes it).
        using var rig = new LayoutRig(TestFonts.LatinOnlyCollection());

        var laid = rig.Lay(Section(10, Label("a \U00004E0A b", 0, 5)));

        var layout = Assert.IsType<TextLayout>(Assert.Single(laid.Elements).Text);
        Assert.NotEmpty(layout.Warnings);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void A_character_that_no_font_has_is_dealt_with_as_the_report_says()
    {
        using var thrower = new LayoutRig(TestFonts.LatinOnlyCollection(), MissingGlyphBehavior.ThrowException);
        using var silent = new LayoutRig(TestFonts.LatinOnlyCollection(), MissingGlyphBehavior.UsePlaceholderSilently);
        var section = Section(10, Label("a \U00004E0A b", 0, 5));

        Assert.Throws<HattatFontException>(() => thrower.Lay(section));
        var laid = silent.Lay(section);

        Assert.Empty(Assert.IsType<TextLayout>(Assert.Single(laid.Elements).Text).Warnings);
    }

    // ---- the whole of it --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Random_sections_follow_the_rules_of_the_push_the_growth_and_the_cut()
    {
        // 600 sections of up to seven elements on the tenth of a millimetre grid, from a fixed seed. What is read back is worked out again from the
        // layout itself and from the lines (all of them of one height here, so the number that fit is a division): who is above whom, the slide of
        // each element, the growth of each text, the height of the section, and the cut.
        const int seed = 20261216;
        var random = new Random(seed);
        for (var round = 0; round < 600; round++)
        {
            using var rig = new LayoutRig();
            var plan = RandomSection(random, out var lineCounts, out var heightMm);
            var body = heightMm + (random.Next(0, 3) == 0 ? 0 : random.Next(0, 61));

            var laid = rig.Layouter.LayOut(plan, 0, 0, 0, 0, U(body));

            Verify(plan, lineCounts, laid, U(body), rig, $"seed {seed}, round {round}");
        }
    }

    private static ReportSection RandomSection(Random random, out int[] lineCounts, out double heightMm)
    {
        var count = random.Next(1, 8);
        var elements = new ReportElement[count];
        lineCounts = new int[count];
        var bottom = 0.0;
        for (var i = 0; i < count; i++)
        {
            var top = random.Next(0, 301) / 10.0;
            var height = random.Next(5, 121) / 10.0;
            bottom = Math.Max(bottom, top + height);
            var x = random.Next(0, 3) * 60.0;
            switch (random.Next(0, 7))
            {
                case 0:
                case 1:
                case 2:
                    var lines = random.Next(0, 10);
                    lineCounts[i] = lines;
                    elements[i] = Label(
                        lines == 0 ? string.Empty : Lines(lines),
                        top,
                        height,
                        x,
                        50,
                        grows: random.Next(0, 4) != 0,
                        maxLines: random.Next(0, 3) == 0 ? random.Next(1, 6) : null,
                        vertical: random.Next(0, 2) == 0 ? VerticalAlign.Top : VerticalAlign.Middle);
                    break;
                case 3:
                    elements[i] = Rectangle(top, height, random.Next(0, 2) == 0, x, 50);
                    break;
                case 4:
                    elements[i] = VerticalLine(top, height, random.Next(0, 2) == 0, x);
                    break;
                case 5:
                    elements[i] = HorizontalLine(top, 50, random.Next(0, 3) == 0 ? 0 : height);
                    break;
                default:
                    elements[i] = Picture(top, height, x);
                    break;
            }
        }

        var kinds = new[] { ReportSectionKind.Detail, ReportSectionKind.Detail, ReportSectionKind.GroupHeader, ReportSectionKind.PageFooter };
        heightMm = bottom + (random.Next(0, 4) * 2.5);
        return Section(kinds[random.Next(kinds.Length)], heightMm, elements);
    }

    private static void Verify(ReportSection plan, int[] lineCounts, LaidOutSection laid, long bodyUnits, LayoutRig rig, string where)
    {
        var count = plan.Elements.Count;
        Assert.Equal(count, laid.Elements.Count);
        var designTop = new long[count];
        var designHeight = new long[count];
        var shift = new long[count];
        var growth = new long[count];
        for (var i = 0; i < count; i++)
        {
            (designTop[i], designHeight[i]) = Box(plan.Elements[i]);
            shift[i] = laid.Elements[i].Top - designTop[i];
            Assert.True(shift[i] >= 0, $"{where}: element {i} went up");
        }

        var order = Enumerable.Range(0, count).OrderBy(i => designTop[i]).ThenBy(i => i).ToArray();
        var grows = plan.Kind is not (ReportSectionKind.PageHeader or ReportSectionKind.PageFooter);
        var room = grows ? Math.Max(0, bodyUnits - ReportUnits.Of(plan.Height)) : 0;
        var cuts = new List<int>();
        var done = new List<int>();
        foreach (var i in order)
        {
            var expectedShift = 0L;
            foreach (var j in done)
            {
                if (ReportUnits.IsAbove(designTop[j] + designHeight[j], designTop[i]))
                {
                    expectedShift = Math.Max(expectedShift, shift[j] + growth[j]);
                }
            }

            Assert.True(expectedShift == shift[i], $"{where}: element {i} slid {shift[i]}, expected {expectedShift}");
            if (plan.Elements[i] is StaticTextElement text)
            {
                growth[i] = VerifyText(text, lineCounts[i], laid.Elements[i], designHeight[i], shift[i], room, grows, cuts, i, where);
            }
            else
            {
                growth[i] = 0;
                if (!IsStretched(plan.Elements[i]))
                {
                    Assert.True(
                        laid.Elements[i].Height == designHeight[i],
                        $"{where}: element {i} has the height {laid.Elements[i].Height}, designed {designHeight[i]}");
                }

                Assert.Null(laid.Elements[i].Text);
            }

            done.Add(i);
        }

        var spread = 0L;
        for (var i = 0; i < count; i++)
        {
            spread = Math.Max(spread, shift[i] + growth[i]);
        }

        var designed = ReportUnits.Of(plan.Height);
        Assert.True(laid.Height == designed + spread, $"{where}: section height {laid.Height}, expected {designed + spread}");
        for (var i = 0; i < count; i++)
        {
            if (IsStretched(plan.Elements[i]))
            {
                var end = laid.Elements[i].Top + laid.Elements[i].Height;
                var expectedEnd = designTop[i] + designHeight[i] + spread;
                Assert.True(end == expectedEnd, $"{where}: the stretched element {i} ends at {end}, expected {expectedEnd}");
            }
        }

        var told = rig.Warnings.ToList();
        OrdinalAssert.Equal(cuts.Select(i => ReportPaths.Element(0, i)), told.Select(warning => warning.Path));
        Assert.All(
            told,
            warning => Assert.True(warning.Kind == ReportWarningKind.TextCut && warning.Count == 1, $"{where}: {warning.Kind} {warning.Count}"));
    }

    private static bool IsStretched(ReportElement element) =>
        element is RectangleElement { StretchToSection: true } or LineElement { StretchToSection: true, Orientation: LineOrientation.Vertical };

    // The growth of a text, after its own rules are read back from what the layout made of it.
    private static long VerifyText(
        StaticTextElement text,
        int lines,
        LaidOutElement laid,
        long designHeight,
        long shift,
        long room,
        bool sectionGrows,
        List<int> cuts,
        int index,
        string where)
    {
        if (lines == 0)
        {
            Assert.True(laid.Text is null && laid.Height == designHeight, $"{where}: element {index}, an empty text, has a layout or grows");
            return 0;
        }

        var layout = Assert.IsType<TextLayout>(laid.Text);
        var canGrow = text.CanGrow && sectionGrows;
        var fits = (int)Math.Clamp((designHeight + ReportUnits.FitTolerance) / Line, 1, lines);
        var most = Math.Min(lines, text.MaxLines ?? int.MaxValue);
        var expected = canGrow ? most : Math.Min(most, fits);
        while (canGrow && expected > fits && shift + ((expected - fits) * Line) > room + ReportUnits.FitTolerance)
        {
            expected--;
        }

        Assert.True(
            layout.LineCount == expected,
            $"{where}: element {index} prints {layout.LineCount} of {lines} lines, expected {expected} (fit {fits}, most {text.MaxLines})");
        var growth = Math.Max(0, expected - fits) * Line;
        Assert.True(laid.Height == designHeight + growth, $"{where}: element {index} has the height {laid.Height}, expected {designHeight + growth}");
        var offset = text.VerticalAlign == VerticalAlign.Middle ? (designHeight - (Math.Min(fits, expected) * Line)) >> 1 : 0;
        Assert.True(laid.TextTop == laid.Top + offset, $"{where}: element {index} starts its text at {laid.TextTop - laid.Top}, expected {offset}");
        if (expected < lines)
        {
            cuts.Add(index);
            Assert.True(layout.IsTruncated, $"{where}: element {index} is cut without it being said");
        }
        else
        {
            Assert.False(layout.IsTruncated);
        }

        return growth;
    }

    // The place and the height that an element is designed with, in units.
    private static (long Top, long Height) Box(ReportElement element) => element switch
    {
        ReportTextElement text => (ReportUnits.Of(text.Y), ReportUnits.Of(text.Height)),
        RectangleElement rectangle => (ReportUnits.Of(rectangle.Y), ReportUnits.Of(rectangle.Height)),
        ImageElement image => (ReportUnits.Of(image.Y), ReportUnits.Of(image.Height)),
        LineElement { Orientation: LineOrientation.Vertical } line => (ReportUnits.Of(line.Y), ReportUnits.Of(line.Length)),
        LineElement line => (ReportUnits.Of(line.Y), ReportUnits.Of(line.Thickness)),
        _ => throw new InvalidOperationException("an element that the test does not know"),
    };
}
