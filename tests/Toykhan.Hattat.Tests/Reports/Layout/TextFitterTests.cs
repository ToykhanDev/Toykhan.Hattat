using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.LayoutRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// The fitting of a text in its box without a section around it: the lines that fit, the lines that are printed for a room that is left, the
/// place of the lines in the height of the box, the cut and its warning, and the placing of a text that is known after the layout, which is what a
/// page number is. A line of the text of these tests is 12 pt high (<see cref="LineUnits"/>).
/// </summary>
public sealed class TextFitterTests
{
    private const long Line = LineUnits;
    private const long Fit = ReportUnits.FitTolerance;
    private const string Where = "Sections[3].Elements[1]";

    private static readonly string Eight = Lines(8);

    private static TextLayoutOptions Reference(ReportTextElement element, bool wrap, int? maxLines = null) => new()
    {
        MaxWidth = ReportUnits.ToLength(ReportUnits.Of(element.Width)),
        MaxLines = maxLines,
        Wrap = wrap,
        Align = element.Align,
        Direction = element.Direction,
    };

    // What a line is as far as its text, its width and its height go: a text that is cut is the layout that is made with the most lines.
    private static IEnumerable<(int Start, int Length, Length Width, Length Height)> Shapes(TextLayout layout) =>
        layout.Lines.Select(line => (line.TextStart, line.TextLength, line.Width, line.Height));

    // ---- the lines that fit ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(25.0, 5)]
    [InlineData(21.07, 5)]
    [InlineData(21.06, 4)]
    [InlineData(8.4, 2)]
    [InlineData(8.3, 1)]
    [InlineData(3.0, 1)]
    public void The_lines_that_fit_are_those_that_pass_the_box_by_a_tenth_of_a_millimetre_at_most(double boxMm, int fit)
    {
        // Five lines are 60 pt: 21.07 mm (59.73 pt) and the margin of 0.1 mm (0.28 pt) hold them, 21.06 mm (59.70 pt) and the margin do not. A box
        // has one line at least.
        using var rig = new LayoutRig();

        var natural = rig.Fitter.Measure(Label(Eight, 0, boxMm), Eight, canGrow: true);

        Assert.Equal(fit, natural.LinesThatFit);
        Assert.Equal(8, Assert.IsType<TextLayout>(natural.Layout).LineCount);
    }

    [Fact]
    public void The_lines_that_fit_are_not_more_than_the_lines_that_there_are()
    {
        using var rig = new LayoutRig();

        var natural = rig.Fitter.Measure(Label(Lines(2), 0, 25), Lines(2), canGrow: true);

        Assert.Equal(2, natural.LinesThatFit);
    }

    [Fact]
    public void The_lines_that_fit_follow_the_height_of_the_line_that_the_style_gives()
    {
        // A box of 12.1 mm (34.3 pt) holds two lines of 12 pt, which are 24 pt, and one line of 24 pt, because two make 48 pt.
        using var rig = new LayoutRig();
        const string text = "L1\nL2";
        var small = Label(text, 0, 12.1);
        var tall = Label(text, 0, 12.1, style: Style(20, 1.2));

        var smallNatural = rig.Fitter.Measure(small, text, canGrow: true);
        var tallNatural = rig.Fitter.Measure(tall, text, canGrow: true);

        Assert.Equal(2, smallNatural.LinesThatFit);
        Assert.Equal(1, tallNatural.LinesThatFit);
        Assert.Equal(24 * ReportUnits.PerPoint, ReportUnits.Of(Assert.IsType<TextLayout>(tallNatural.Layout).Lines[0].Height));
    }

    // ---- the lines that are printed -------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_text_that_does_not_grow_prints_the_lines_that_fit_and_is_cut_with_a_warning()
    {
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5, grows: false);
        var natural = rig.Fitter.Measure(element, Eight, canGrow: false);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 1_000 * Line);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(0, placed.Growth);
        var warning = Assert.Single(rig.Warnings.ToList());
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal(Where, warning.Path);
        Assert.Equal(1, warning.Count);
        Assert.Null(warning.Name);
    }

    [Fact]
    public void A_box_that_does_not_grow_prints_one_line_even_when_the_first_line_is_higher_than_the_box()
    {
        // The documents say it: 3.5 mm (9.9 pt) holds no line of 10.4 pt, and the box still prints the first line, and cuts the lines that follow it.
        using var rig = new LayoutRig();
        var text = "one" + Environment.NewLine + "two";
        var element = Label(text, 0, 3.5, grows: false, style: Style(8, 1.3));
        var natural = rig.Fitter.Measure(element, text, canGrow: false);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.True(ReportUnits.Of(layout.Lines[0].Height) > U(3.5));
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(0, placed.Growth);
    }

    [Fact]
    public void A_text_that_grows_prints_all_its_lines_when_the_room_is_enough()
    {
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5);
        var natural = rig.Fitter.Measure(element, Eight, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 6 * Line);

        Assert.Equal(8, Assert.IsType<TextLayout>(placed.Layout).LineCount);
        Assert.Equal(6 * Line, placed.Growth);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Theory]
    [InlineData(0L, 4 * Line, 6)]
    [InlineData(0L, (4 * Line) - Fit, 6)]
    [InlineData(0L, (4 * Line) - Fit - 1, 5)]
    [InlineData(Line, 4 * Line, 5)]
    [InlineData(Line, (4 * Line) - Fit - 1, 4)]
    [InlineData(5 * Line, 4 * Line, 2)]
    [InlineData(0L, 0L, 2)]
    [InlineData(0L, Fit, 2)]
    [InlineData(0L, Line, 3)]
    public void What_is_printed_is_what_the_room_after_the_slide_holds_to_a_margin_of_a_tenth_of_a_millimetre(long shift, long share, int printed)
    {
        // The box holds two lines. A line more is a growth of 12 pt; the slide and the growth together may pass the room by 18,577 units and not by
        // one more, and a slide that is above the room leaves the lines of the box and no growth.
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5);
        var natural = rig.Fitter.Measure(element, Eight, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift, share);

        Assert.Equal(printed, Assert.IsType<TextLayout>(placed.Layout).LineCount);
        Assert.Equal(Math.Max(0, printed - 2) * Line, placed.Growth);
    }

    [Fact]
    public void A_text_that_is_cut_is_laid_out_again_with_the_lines_that_are_printed_and_an_ellipsis()
    {
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5);
        var natural = rig.Fitter.Measure(element, Eight, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 2 * Line);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        var reference = TextLayout.Create(Eight, element.Style, rig.Fonts, Reference(element, wrap: true, maxLines: 4));
        Assert.Equal(4, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(Shapes(reference), Shapes(layout));
        Assert.Equal(LineHeights(Assert.IsType<TextLayout>(natural.Layout)).Take(4), LineHeights(layout));
        Assert.Equal(reference.LayoutLines[3].Fragments.Count, layout.LayoutLines[3].Fragments.Count);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_text_that_is_not_cut_is_the_layout_that_was_made_for_the_measure()
    {
        using var rig = new LayoutRig();
        var element = Label(Lines(3), 0, 8.5);
        var natural = rig.Fitter.Measure(element, Lines(3), canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: Line);

        Assert.Same(natural.Layout, placed.Layout);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void The_most_lines_of_the_element_holds_in_the_measure_and_in_the_place()
    {
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5, maxLines: 3);

        var natural = rig.Fitter.Measure(element, Eight, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);
        var cutToTwo = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        Assert.Equal(3, Assert.IsType<TextLayout>(natural.Layout).LineCount);
        Assert.Equal(3, Assert.IsType<TextLayout>(placed.Layout).LineCount);
        Assert.Equal(Line, placed.Growth);
        Assert.Equal(2, Assert.IsType<TextLayout>(cutToTwo.Layout).LineCount);
        Assert.Equal(2, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_text_is_cut_once_when_it_is_cut_for_its_width_and_for_its_lines()
    {
        using var rig = new LayoutRig();
        var text = "a line that is much too wide for the box of thirty millimetres\nL2\nL3\nL4";
        var element = Label(text, 0, 8.5, widthMm: 30, grows: false);
        var natural = rig.Fitter.Measure(element, text, canGrow: false);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        Assert.Equal(2, Assert.IsType<TextLayout>(placed.Layout).LineCount);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_line_that_is_too_wide_is_cut_even_when_all_the_lines_are_printed()
    {
        using var rig = new LayoutRig();
        var text = "a line that is much too wide for the box of thirty millimetres";
        var element = Label(text, 0, 8.5, widthMm: 30, grows: false);
        var natural = rig.Fitter.Measure(element, text, canGrow: false);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void An_empty_text_has_no_lines_does_not_grow_and_does_not_warn()
    {
        using var rig = new LayoutRig();
        var element = Label(string.Empty, 0, 8.5, vertical: VerticalAlign.Middle);

        var natural = rig.Fitter.Measure(element, string.Empty, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        Assert.Null(natural.Layout);
        Assert.Null(placed.Layout);
        Assert.Equal(0, placed.Growth);
        Assert.Equal(0, placed.Offset);
        Assert.Empty(rig.Warnings.ToList());
    }

    // ---- the place of the lines in the box ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(VerticalAlign.Top)]
    [InlineData(VerticalAlign.Middle)]
    public void Middle_centres_the_lines_that_fit_and_top_starts_at_the_top_edge(VerticalAlign vertical)
    {
        using var rig = new LayoutRig();
        var element = Label(Lines(5), 0, 25, vertical: vertical);
        var natural = rig.Fitter.Measure(element, Lines(5), canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        // The 25 mm hold five lines (60 pt in 70.9 pt): the lines are centred as a block of them.
        Assert.Equal(vertical == VerticalAlign.Middle ? (U(25) - (5 * Line)) >> 1 : 0, placed.Offset);
    }

    [Fact]
    public void Middle_centres_the_lines_that_fit_and_not_the_lines_that_grow_the_box()
    {
        using var rig = new LayoutRig();
        var element = Label(Eight, 0, 8.5, vertical: VerticalAlign.Middle);
        var natural = rig.Fitter.Measure(element, Eight, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        Assert.Equal(8, Assert.IsType<TextLayout>(placed.Layout).LineCount);
        Assert.Equal((U(8.5) - (2 * Line)) >> 1, placed.Offset);
    }

    [Fact]
    public void A_line_that_is_higher_than_its_box_is_centred_on_it_and_stands_over_its_top_edge_by_half_the_difference()
    {
        // 3.5 mm (9.9 pt) and a line of 10.4 pt. The offset is the half of the difference rounded down, and it is below 0 here.
        using var rig = new LayoutRig();
        var element = Label("one", 0, 3.5, vertical: VerticalAlign.Middle, style: Style(8, 1.3));
        var natural = rig.Fitter.Measure(element, "one", canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        var line = ReportUnits.Of(Assert.IsType<TextLayout>(placed.Layout).Lines[0].Height);
        Assert.True(line > U(3.5));
        Assert.Equal((U(3.5) - line) >> 1, placed.Offset);
        Assert.True(placed.Offset < 0);
    }

    [Fact]
    public void The_offset_of_an_odd_number_of_units_goes_down()
    {
        // A box and a line whose difference is odd: the half is rounded toward the smaller number, below 0 as well (what a shift of one bit does).
        using var rig = new LayoutRig();
        var style = Style(10, 1.2);
        foreach (var box in new[] { Line + 1, Line + 3, Line - 3 })
        {
            var element = Label("one", 0, 1, vertical: VerticalAlign.Middle, style: style) with { Height = ReportUnits.ToLength(box) };
            var natural = rig.Fitter.Measure(element, "one", canGrow: true);

            var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

            Assert.Equal(Math.Floor((box - Line) / 2.0), placed.Offset);
        }
    }

    // ---- the element's own style, direction and alignment -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(TextAlign.Start)]
    [InlineData(TextAlign.End)]
    [InlineData(TextAlign.Center)]
    [InlineData(TextAlign.Right)]
    [InlineData(TextAlign.Left)]
    public void The_lines_are_aligned_in_the_width_of_the_box_as_the_element_says(TextAlign align)
    {
        using var rig = new LayoutRig();
        var element = Label("aligned", 0, 8.5, widthMm: 50, grows: false, align: align);
        var natural = rig.Fitter.Measure(element, "aligned", canGrow: false);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        var reference = TextLayout.Create("aligned", element.Style, rig.Fonts, Reference(element, wrap: false));
        var x = Assert.IsType<TextLayout>(placed.Layout).LayoutLines[0].Fragments[0].XFixed;
        Assert.Equal(reference.LayoutLines[0].Fragments[0].XFixed, x);
        Assert.Equal(align is TextAlign.Start or TextAlign.Left, x == 0);
    }

    [Theory]
    [InlineData(TextDirection.RightToLeft, true)]
    [InlineData(TextDirection.LeftToRight, false)]
    [InlineData(TextDirection.Auto, false)]
    public void The_direction_of_the_element_is_the_one_of_its_lines(TextDirection direction, bool rightToLeft)
    {
        using var rig = new LayoutRig();
        var element = Label("abc", 0, 8.5, direction: direction);
        var natural = rig.Fitter.Measure(element, "abc", canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        Assert.Equal(rightToLeft, Assert.IsType<TextLayout>(placed.Layout).Lines[0].IsRightToLeft);
    }

    [Fact]
    public void A_text_that_grows_is_wrapped_by_words_in_the_width_of_the_box()
    {
        using var rig = new LayoutRig();
        const string sentence = "one two three four five six seven eight nine ten eleven twelve";
        var element = Label(sentence, 0, 5, widthMm: 25);

        var natural = rig.Fitter.Measure(element, sentence, canGrow: true);

        var layout = Assert.IsType<TextLayout>(natural.Layout);
        Assert.True(layout.LineCount >= 4);
        Assert.False(layout.IsTruncated);
        for (var i = 0; i < layout.LineCount; i++)
        {
            Assert.True(layout.Lines[i].Width <= Length.Mm(25), $"line {i} is {layout.Lines[i].Width.Points} pt wide");
        }
    }

    // ---- a text that is known after the layout: the page number ----------------------------------------------------------------------------

    private static PageNumberElement Number(
        double heightMm = 5,
        double widthMm = 30,
        TextAlign align = TextAlign.Right,
        VerticalAlign vertical = VerticalAlign.Middle,
        TextDirection direction = TextDirection.Auto,
        int? maxLines = null) => new()
        {
            Width = Length.Mm(widthMm),
            Height = Length.Mm(heightMm),
            Style = Style(),
            Align = align,
            VerticalAlign = vertical,
            Direction = direction,
            MaxLines = maxLines,
            CanGrow = true,
        };

    [Fact]
    public void A_page_number_is_laid_out_by_the_rules_of_a_box_that_does_not_grow()
    {
        using var rig = new LayoutRig();
        var element = Number();

        var placed = rig.Fitter.PlaceFixed(element, Where, "3 / 12");

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        var reference = TextLayout.Create("3 / 12", element.Style, rig.Fonts, Reference(element, wrap: false));
        Assert.Equal(1, layout.LineCount);
        Assert.Equal(reference.LayoutLines[0].Fragments[0].XFixed, layout.LayoutLines[0].Fragments[0].XFixed);
        Assert.True(layout.LayoutLines[0].Fragments[0].XFixed > 0, "right aligned in 30 mm");
        Assert.Equal((U(5) - Line) >> 1, placed.Offset);
        Assert.Equal(0, placed.Growth);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void A_page_number_is_placed_as_a_text_that_does_not_grow_is_placed_by_the_section()
    {
        using var rig = new LayoutRig();
        var element = Number(heightMm: 8.5, vertical: VerticalAlign.Top);
        const string text = "page\n3 of\n12\nand more";

        var fixedPlace = rig.Fitter.PlaceFixed(element, Where, text);
        var viaMeasure = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: false), Where, shift: 0, share: 0);

        var layout = Assert.IsType<TextLayout>(fixedPlace.Layout);
        var other = Assert.IsType<TextLayout>(viaMeasure.Layout);
        Assert.Equal(2, layout.LineCount);
        Assert.Equal(other.LineCount, layout.LineCount);
        Assert.Equal(viaMeasure.Offset, fixedPlace.Offset);
        Assert.Equal(viaMeasure.Growth, fixedPlace.Growth);
        Assert.Equal(2, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_page_number_keeps_the_lines_that_fit_and_is_cut_with_a_warning_for_each_page()
    {
        using var rig = new LayoutRig();
        var element = Number(heightMm: 5);

        for (var page = 1; page <= 3; page++)
        {
            var placed = rig.Fitter.PlaceFixed(element, Where, "page\nnumber\ntext");
            var layout = Assert.IsType<TextLayout>(placed.Layout);
            Assert.Equal(1, layout.LineCount);
            Assert.True(layout.IsTruncated);
            Assert.Equal(0, placed.Growth);
        }

        var warning = Assert.Single(rig.Warnings.ToList());
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal(Where, warning.Path);
        Assert.Equal(3, warning.Count);
    }

    [Fact]
    public void A_page_number_that_is_wider_than_its_box_is_cut_with_an_ellipsis()
    {
        using var rig = new LayoutRig();
        var element = Number(widthMm: 12);

        var placed = rig.Fitter.PlaceFixed(element, Where, "Page 1234 of 5678 pages in all");

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.Equal(ReportWarningKind.TextCut, Assert.Single(rig.Warnings.ToList()).Kind);
    }

    [Fact]
    public void A_page_number_has_the_direction_and_the_most_lines_of_its_element()
    {
        using var rig = new LayoutRig();
        var element = Number(heightMm: 12, direction: TextDirection.RightToLeft, maxLines: 1);

        var placed = rig.Fitter.PlaceFixed(element, Where, "1\n2");

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.Equal(1, layout.LineCount);
        Assert.True(layout.Lines[0].IsRightToLeft);
        Assert.True(layout.IsTruncated);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void A_page_number_with_no_text_has_nothing_to_print()
    {
        using var rig = new LayoutRig();

        var placed = rig.Fitter.PlaceFixed(Number(), Where, string.Empty);

        Assert.Null(placed.Layout);
        Assert.Empty(rig.Warnings.ToList());
    }

    // ---- lines of two heights ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_lines_of_the_text_of_two_heights_are_of_two_heights()
    {
        using var rig = new LayoutRig();

        var heights = rig.MixedHeights();

        Assert.Equal(6, heights.Length);
        Assert.True(heights[1] - heights[0] > 2 * Fit, string.Join(' ', heights));
        Assert.Equal(heights[0], heights[2]);
        Assert.Equal(heights[1], heights[3]);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(-1, 3)]
    public void The_lines_that_fit_are_added_one_by_one_whatever_each_is_and_to_the_unit(int less, int fit)
    {
        // The four lines are two of each height; the box has them to the margin of a fit, and one unit less does not.
        using var rig = new LayoutRig();
        var heights = rig.MixedHeights();

        var natural = rig.Fitter.Measure(MixedLabel(heights.Take(4).Sum() - Fit + less), MixedText, canGrow: true);

        Assert.Equal(fit, natural.LinesThatFit);
    }

    [Fact]
    public void The_growth_is_the_sum_of_the_heights_of_the_lines_over_the_box_whatever_each_is()
    {
        using var rig = new LayoutRig();
        var heights = rig.MixedHeights();
        var natural = rig.Fitter.Measure(MixedLabel(heights[0]), MixedText, canGrow: true);

        var all = rig.Fitter.Place(natural, Where, shift: 0, share: long.MaxValue / 4);
        var four = rig.Fitter.Place(natural, Where, shift: 0, share: heights[1] + heights[2] + heights[3]);

        Assert.Equal(heights.Skip(1).Sum(), all.Growth);
        Assert.Equal(heights[1] + heights[2] + heights[3], four.Growth);
        Assert.Equal(4, Assert.IsType<TextLayout>(four.Layout).LineCount);
    }

    [Fact]
    public void The_lines_that_the_room_does_not_hold_are_taken_back_by_their_own_heights()
    {
        // The room is a margin of a fit and a unit short of the three lines after the first: the third is taken back, and its height is the one that
        // goes from the growth (the first is another height).
        using var rig = new LayoutRig();
        var heights = rig.MixedHeights();
        var natural = rig.Fitter.Measure(MixedLabel(heights[0]), MixedText, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: heights[1] + heights[2] + heights[3] - Fit - 1);

        Assert.Equal(heights[1] + heights[2], placed.Growth);
        Assert.Equal(3, Assert.IsType<TextLayout>(placed.Layout).LineCount);
    }

    [Fact]
    public void Middle_centres_the_lines_that_fit_by_the_sum_of_their_heights()
    {
        using var rig = new LayoutRig();
        var heights = rig.MixedHeights();
        var box = heights[0] + heights[1] + (heights[2] / 2);
        var natural = rig.Fitter.Measure(MixedLabel(box, vertical: VerticalAlign.Middle), MixedText, canGrow: true);

        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 0);

        Assert.Equal(2, natural.LinesThatFit);
        Assert.Equal((box - heights[0] - heights[1]) >> 1, placed.Offset);
    }

    // ---- a text that does not grow does not wrap ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_text_that_does_not_grow_is_cut_at_the_width_and_not_wrapped_when_lines_are_left_out_too(bool fixedBox)
    {
        // The first line is wider than the box, and the box holds two lines of four: the line is cut, and not wrapped into a line of its own, so the
        // second line is the second paragraph. Each of the two lines ends with one ellipsis.
        using var rig = new LayoutRig();
        const string text = "a line that is much too wide for the box of thirty millimetres\nL2\nL3\nL4";
        var element = Label(text, 0, 8.5, widthMm: 30, grows: false);

        var layout = Assert.IsType<TextLayout>(fixedBox
            ? rig.Fitter.PlaceFixed(Number(heightMm: 8.5, widthMm: 30), Where, text).Layout
            : rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: false), Where, shift: 0, share: 0).Layout);

        Assert.Equal(2, layout.LineCount);
        Assert.Equal("L2", LineText(layout, 1));
        Assert.All(layout.LayoutLines, line => Assert.Equal(1, line.Fragments.Count(fragment => fragment.TextLength == 0)));
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Theory]
    [InlineData("\n\n\n", 3)]
    [InlineData("\n", 1)]
    [InlineData(" ", 1)]
    public void A_text_of_spaces_and_line_ends_is_a_text_and_has_its_lines(string text, int lines)
    {
        using var rig = new LayoutRig();

        var natural = rig.Fitter.Measure(Label(text, 0, 5), text, canGrow: true);

        Assert.Equal(lines, Assert.IsType<TextLayout>(natural.Layout).LineCount);
    }

    // ---- what the report says about the characters that no font has ------------------------------------------------------------------------

    [Fact]
    public void The_way_of_the_report_with_a_character_that_no_font_has_is_the_way_of_the_fitter()
    {
        using var thrower = new LayoutRig(TestFonts.LatinOnlyCollection(), MissingGlyphBehavior.ThrowException);
        using var silent = new LayoutRig(TestFonts.LatinOnlyCollection(), MissingGlyphBehavior.UsePlaceholderSilently);
        using var warning = new LayoutRig(TestFonts.LatinOnlyCollection());
        const string text = "a \U00004E0A b";
        var element = Label(text, 0, 5);

        Assert.Throws<HattatFontException>(() => thrower.Fitter.Measure(element, text, canGrow: true));
        Assert.Throws<HattatFontException>(() => thrower.Fitter.PlaceFixed(Number(), Where, text));
        Assert.Empty(Assert.IsType<TextLayout>(silent.Fitter.PlaceFixed(Number(), Where, text).Layout).Warnings);
        Assert.NotEmpty(Assert.IsType<TextLayout>(warning.Fitter.PlaceFixed(Number(), Where, text).Layout).Warnings);
        Assert.Empty(warning.Warnings.ToList());
    }
}
