using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using static Toykhan.Hattat.Tests.Reports.EndToEnd.RunRig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What a section paints over a piece of a rule and under it, asked of the paint as the renderer asks it: from sections that are made by hand, with
/// the elements as they are printed, in units. The report is drawn in <see cref="ReportDrawingTests"/>.
/// </summary>
public class SectionPaintTests
{
    private const long Unit = 1;
    private static readonly Color PaleRed = Color.FromHex("#B0B0B1");

    private static SectionPaint Paint(long top, DocumentImage?[]? images, params LaidOutElement[] elements) =>
        new(Laid(200 * Point, elements), top, images);

    private static SectionPaint Paint(params LaidOutElement[] elements) => Paint(0, null, elements);

    // The piece is 4 pt wide at 10 pt from the left unless it is given another place, and the question is asked of the element at the given place.
    private static bool Over(
        SectionPaint paint,
        int index,
        long top,
        long bottom,
        Color? color = null,
        long left = 10 * Point,
        long thickness = 4 * Point) => paint.PaintsOver(index, left, thickness, color ?? Grey, top, bottom);

    private static bool Under(
        SectionPaint paint,
        int index,
        long top,
        long bottom,
        Color? color = null,
        long left = 10 * Point,
        long thickness = 4 * Point) => paint.PaintsUnder(index, left, thickness, color ?? Grey, top, bottom);

    private static LaidOutElement Fill(Color color, long top = 0, long height = 100 * Point, double x = 0, double width = 100) =>
        Placed(Frame(x, width, color), top, height);

    private static LaidOutElement Piece(long top = 0, long height = 100 * Point) => Placed(Rule(), top, height);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void What_comes_after_the_piece_is_over_it_and_what_comes_before_it_is_under_it(bool before, bool after)
    {
        var elements = new List<LaidOutElement>();
        if (before)
        {
            elements.Add(Fill(Yellow));
        }

        var index = elements.Count;
        elements.Add(Piece());
        if (after)
        {
            elements.Add(Fill(Black));
        }

        var paint = Paint([.. elements]);

        Assert.Equal(after, Over(paint, index, 0, 100 * Point));
        Assert.Equal(before, Under(paint, index, 0, 100 * Point));
    }

    [Fact]
    public void An_element_is_neither_over_nor_under_itself_and_elements_that_come_after_or_before_are_told_apart_at_each_place()
    {
        var paint = Paint(Fill(Yellow), Piece(), Fill(Black));

        // The line at the middle has the color of the question here only for the first question; it is of another color for the others.
        Assert.False(Over(Paint(Piece()), 0, 0, 100 * Point, Red));
        Assert.False(Under(Paint(Piece()), 0, 0, 100 * Point, Red));
        Assert.True(Over(paint, 0, 0, 100 * Point));
        Assert.False(Under(paint, 0, 0, 100 * Point));
        Assert.True(Over(paint, 1, 0, 100 * Point));
        Assert.True(Under(paint, 1, 0, 100 * Point));
        Assert.False(Over(paint, 2, 0, 100 * Point));
        Assert.True(Under(paint, 2, 0, 100 * Point));
    }

    [Fact]
    public void A_line_of_another_color_that_is_after_the_piece_is_over_it_whatever_its_direction()
    {
        Assert.True(Over(Paint(Piece(), Placed(Rule(10, 4, Black), 0, 100 * Point)), 0, 0, 100 * Point));
        Assert.True(Over(Paint(Piece(), Placed(Bar(0, 100, 2, Black), 10 * Point, 2 * Point)), 0, 0, 100 * Point));
    }

    [Fact]
    public void An_element_is_where_it_is_printed_in_the_section_and_the_section_is_where_it_is_on_the_page()
    {
        var bar = Placed(Bar(0, 100, 2, Black), 50 * Point, 2 * Point);
        var paint = Paint(100 * Point, null, Piece(), bar);

        // The line is 2 pt high, 50 pt down the section, and the section is 100 pt down the page.
        Assert.False(Over(paint, 0, 100 * Point, 140 * Point));
        Assert.True(Over(paint, 0, 140 * Point, 160 * Point));
        Assert.False(Over(paint, 0, 0, 100 * Point));
        Assert.False(Over(paint, 0, 152 * Point, 200 * Point));
    }

    [Theory]
    [InlineData(0, 40 * Point, false)]
    [InlineData(0, (40 * Point) + Unit, true)]
    [InlineData(42 * Point, 100 * Point, false)]
    [InlineData((42 * Point) - Unit, 100 * Point, true)]
    public void Areas_that_only_touch_the_piece_at_its_top_or_bottom_do_not_meet_it_and_those_a_unit_in_do(long top, long bottom, bool over)
    {
        var paint = Paint(Piece(), Placed(Bar(0, 100, 2, Black), 40 * Point, 2 * Point));

        Assert.Equal(over, Over(paint, 0, top, bottom));
    }

    // A side edge of a line is hardly ever on a pixel, and the pixel that it is in is the one of the area beside it as well: an area that is within a
    // point of the side edge of the piece paints some of it, and one that is a point away or more does not. The piece is 10 to 14 pt from the left.
    [Theory]
    [InlineData(15, false)]
    [InlineData(14.99998474121, true)]
    [InlineData(14, true)]
    [InlineData(13.99998474121, true)]
    [InlineData(0, true)]
    public void An_area_that_is_within_a_point_of_the_right_edge_of_the_piece_paints_some_of_it_and_one_that_is_a_point_away_does_not(
        double barLeft,
        bool over)
    {
        var paint = Paint(Piece(), Placed(Bar(barLeft, 20, 2, Black), 40 * Point, 2 * Point));

        Assert.Equal(over, Over(paint, 0, 0, 100 * Point));
    }

    [Theory]
    [InlineData(0, 9, false)]
    [InlineData(0, 9.00001525879, true)]
    [InlineData(0, 10, true)]
    [InlineData(0, 14, true)]
    public void An_area_that_is_within_a_point_of_the_left_edge_of_the_piece_paints_some_of_it_and_one_that_is_a_point_away_does_not(
        double barLeft,
        double barLength,
        bool over)
    {
        var paint = Paint(Piece(), Placed(Bar(barLeft, barLength, 2, Black), 40 * Point, 2 * Point));

        Assert.Equal(over, Over(paint, 0, 0, 100 * Point));
    }

    [Theory]
    [InlineData(0, 14, true)]
    [InlineData(0.5, 14.5, true)]
    [InlineData(1, 15, false)]
    public void A_cell_on_each_side_of_the_piece_is_under_it_if_it_comes_before_it_and_over_it_if_it_comes_after_it_when_it_is_near_the_edge(
        double gapOnLeft,
        double rightBegins,
        bool paints)
    {
        // The piece is 10 to 14 pt from the left; the left cell ends gapOnLeft before it and the right one begins where rightBegins says.
        var left = Fill(Yellow, x: 0, width: 10 - gapOnLeft);
        var right = Fill(Yellow, x: rightBegins, width: 50);

        var before = Paint(left, right, Piece());
        var after = Paint(Piece(), left, right);

        Assert.Equal(paints, Under(before, 2, 0, 100 * Point));
        Assert.False(Over(before, 2, 0, 100 * Point));
        Assert.Equal(paints, Over(after, 0, 0, 100 * Point));
        Assert.False(Under(after, 0, 0, 100 * Point));
    }

    [Fact]
    public void An_outline_that_has_no_fill_paints_its_four_bands_inside_its_edge_and_not_what_is_in_the_middle()
    {
        var outline = Placed(Frame(0, 100, null, Black, 1), 0, 100 * Point);
        var paint = Paint(Piece(0, 100 * Point), outline);

        Assert.False(Over(paint, 0, 20 * Point, 80 * Point)); // in the hollow
        Assert.True(Over(paint, 0, 0, 10 * Point)); // across the band at the top
        Assert.True(Over(paint, 0, 90 * Point, 100 * Point)); // across the band at the bottom
        Assert.True(Over(paint, 0, 20 * Point, 80 * Point, left: 0, thickness: 4 * Point)); // along the band at the left
        Assert.True(Over(paint, 0, 20 * Point, 80 * Point, left: 98 * Point, thickness: 4 * Point)); // along the band at the right
        Assert.False(Over(paint, 0, 20 * Point, 80 * Point, left: 101 * Point, thickness: 4 * Point)); // a point from the box
    }

    [Fact]
    public void An_outline_that_is_wider_than_its_box_paints_the_box_and_nothing_outside_it()
    {
        // A box 3 pt wide and 3 pt high with an outline of 5 pt: the bands are the box.
        var box = Placed(Frame(12, 3, null, Black, 5) with { Height = Length.Pt(3) }, 50 * Point, 3 * Point);
        var paint = Paint(Piece(), box);

        Assert.True(Over(paint, 0, 51 * Point, 52 * Point));
        Assert.False(Over(paint, 0, 51 * Point, 52 * Point, left: 16 * Point, thickness: 2 * Point)); // a point from the right edge
        Assert.False(Over(paint, 0, 40 * Point, 50 * Point)); // touches the top edge
        Assert.False(Over(paint, 0, 53 * Point, 60 * Point)); // touches the bottom edge
    }

    [Fact]
    public void A_fill_is_the_whole_box_and_an_outline_over_it_adds_nothing_outside_the_box()
    {
        var paint = Paint(Piece(), Placed(Frame(0, 100, Yellow, Black, 2), 0, 100 * Point));

        Assert.True(Over(paint, 0, 20 * Point, 80 * Point));
        Assert.False(Over(paint, 0, 100 * Point, 120 * Point));
    }

    [Theory]
    [InlineData("#B0B0B0", false)]
    [InlineData("#B0B0B080", true)]
    [InlineData("#B0B0B0FE", true)]
    [InlineData("#B0B0B000", false)]
    [InlineData("#B0B0B1", true)]
    [InlineData("#B1B0B0", true)]
    public void Paint_that_is_opaque_and_of_the_color_of_the_piece_or_that_cannot_be_seen_is_not_over_it(string color, bool over)
    {
        var paint = Paint(Piece(), Fill(Color.FromHex(color)));

        Assert.Equal(over, Over(paint, 0, 0, 100 * Point));
    }

    [Fact]
    public void A_translucent_piece_is_asked_about_as_any_other_and_the_exemption_is_for_a_color_that_is_the_same_and_opaque()
    {
        var translucent = Color.FromHex("#B0B0B080");
        var paint = Paint(Piece(), Fill(translucent));

        // The question is about a piece that is translucent here, which the renderer never asks; the paint is not exempt, as it is not opaque.
        Assert.True(Over(paint, 0, 0, 100 * Point, translucent));
    }

    [Fact]
    public void A_text_that_has_a_background_paints_the_box_as_high_as_it_has_grown_and_one_that_has_none_paints_nothing()
    {
        var grown = Placed(Label(0, 100, Yellow), 20 * Point, 40 * Point);
        var bare = Placed(Label(0, 100), 20 * Point, 40 * Point);
        var invisible = Placed(Label(0, 100, Color.FromHex("#FFFF0000")), 20 * Point, 40 * Point);

        Assert.True(Over(Paint(Piece(), grown), 0, 50 * Point, 60 * Point));
        Assert.False(Over(Paint(Piece(), grown), 0, 60 * Point, 100 * Point));
        Assert.False(Over(Paint(Piece(), bare), 0, 0, 100 * Point));
        Assert.False(Over(Paint(Piece(), invisible), 0, 0, 100 * Point));
    }

    [Fact]
    public void A_picture_that_is_drawn_paints_the_whole_of_its_box_and_one_that_is_not_drawn_paints_nothing()
    {
        var picture = Placed(Picture(0, 100), 0, 100 * Point);
        var image = Image();

        Assert.True(Over(Paint(0, [null, image], Piece(), picture), 0, 20 * Point, 80 * Point));
        Assert.False(Over(Paint(0, [null, null], Piece(), picture), 0, 20 * Point, 80 * Point));
        Assert.False(Over(Paint(0, null, Piece(), picture), 0, 20 * Point, 80 * Point));
    }

    [Fact]
    public void A_picture_that_is_less_than_a_unit_wide_or_high_is_a_unit_wide_or_high()
    {
        // 12 pt from the left and no width; 20 pt down and no height.
        var picture = Placed(Picture(12, 0), 20 * Point, 0);
        var paint = Paint(0, [null, Image()], Piece(), picture);

        Assert.True(Over(paint, 0, 0, 100 * Point));
        Assert.False(Over(paint, 0, 0, 20 * Point));
        Assert.False(Over(paint, 0, 0, 100 * Point, left: (13 * Point) + Unit, thickness: 2 * Point)); // a point from the box
    }

    [Fact]
    public void An_element_that_has_several_areas_is_over_or_under_a_piece_by_each_of_them_and_a_piece_is_asked_of_the_places_around_it()
    {
        // The outline above the middle element is under it by its four bands, the one below it is over it; the middle one is the rule.
        var above = Placed(Frame(0, 30, null, Black, 1), 0, 30 * Point);
        var below = Placed(Frame(0, 30, null, Black, 1), 70 * Point, 30 * Point);
        var paint = Paint(above, Piece(), below);

        Assert.True(Under(paint, 1, 0, 10 * Point));
        Assert.False(Over(paint, 1, 0, 10 * Point));
        Assert.True(Over(paint, 1, 90 * Point, 100 * Point));
        Assert.False(Under(paint, 1, 90 * Point, 100 * Point));
        Assert.False(Under(paint, 2, 90 * Point, 100 * Point)); // the outline at the foot is the element that is asked about
        Assert.False(Over(paint, 0, 0, 10 * Point));
        Assert.True(Over(paint, 0, 90 * Point, 100 * Point));
        Assert.True(Under(paint, 2, 0, 10 * Point));
        Assert.False(Under(paint, 0, 0, 100 * Point));
    }

    [Fact]
    public void A_section_that_paints_nothing_is_over_and_under_nothing()
    {
        var paint = Paint();

        Assert.False(Over(paint, 0, 0, 100 * Point));
        Assert.False(Under(paint, 0, 0, 100 * Point));
        Assert.False(Over(paint, 5, 0, 100 * Point));
        Assert.False(Under(paint, 5, 0, 100 * Point));
    }

    private static bool LettersOver(SectionPaint paint, int index, long top, long bottom, long left = 10 * Point, long thickness = 4 * Point) =>
        paint.LettersOver(index, left, thickness, top, bottom);

    private static bool LettersUnder(SectionPaint paint, int index, long top, long bottom, long left = 10 * Point, long thickness = 4 * Point) =>
        paint.LettersUnder(index, left, thickness, top, bottom);

    [Fact]
    public void The_box_of_a_text_is_where_its_letters_are_over_the_piece_if_it_comes_after_it_and_under_it_if_it_comes_before_it()
    {
        var text = Placed(Label(0, 100), 20 * Point, 40 * Point);
        var before = Paint(text, Piece());
        var after = Paint(Piece(), text);

        Assert.True(LettersUnder(before, 1, 0, 100 * Point));
        Assert.False(LettersOver(before, 1, 0, 100 * Point));
        Assert.True(LettersOver(after, 0, 0, 100 * Point));
        Assert.False(LettersUnder(after, 0, 0, 100 * Point));

        // The text is no paint, with a background or without: that is asked of the paint.
        Assert.False(Under(before, 1, 0, 100 * Point));
        Assert.False(Over(after, 0, 0, 100 * Point));
    }

    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(0, 10.00001525879, true)]
    [InlineData(14, 20, false)]
    [InlineData(13.99998474121, 20, true)]
    [InlineData(50, 20, false)]
    public void The_letters_of_a_text_are_over_the_piece_only_where_the_box_has_a_common_area_above_0_with_it_and_touching_is_not_enough(
        double left,
        double width,
        bool over)
    {
        var paint = Paint(Piece(), Placed(Label(left, width), 20 * Point, 40 * Point));

        Assert.Equal(over, LettersOver(paint, 0, 0, 100 * Point));
    }

    [Theory]
    [InlineData(0, 20 * Point, false)]
    [InlineData(0, (20 * Point) + Unit, true)]
    [InlineData(60 * Point, 100 * Point, false)]
    [InlineData((60 * Point) - Unit, 100 * Point, true)]
    public void The_letters_of_a_text_are_over_the_piece_only_where_the_piece_reaches_the_box_along_it(long top, long bottom, bool over)
    {
        var paint = Paint(Piece(), Placed(Label(0, 100), 20 * Point, 40 * Point));

        Assert.Equal(over, LettersOver(paint, 0, top, bottom));
    }

    [Fact]
    public void The_letters_of_a_text_are_in_a_section_at_the_place_in_it_of_the_text_and_not_before_or_after()
    {
        var one = Placed(Label(0, 100), 0, 100 * Point);
        var paint = Paint(one, Piece(), one, Piece(), one);

        Assert.True(LettersUnder(paint, 1, 0, 100 * Point));
        Assert.True(LettersOver(paint, 1, 0, 100 * Point));
        Assert.True(LettersUnder(paint, 3, 0, 100 * Point));
        Assert.True(LettersOver(paint, 3, 0, 100 * Point));
        Assert.False(LettersUnder(paint, 0, 0, 100 * Point));
        Assert.False(LettersOver(paint, 4, 0, 100 * Point));
    }

    [Fact]
    public void A_section_with_no_text_has_no_letters_and_a_text_with_no_width_or_height_has_none_either()
    {
        Assert.False(LettersOver(Paint(Piece(), Fill(Black)), 0, 0, 100 * Point));
        Assert.False(LettersUnder(Paint(Fill(Black), Piece()), 1, 0, 100 * Point));
        Assert.False(LettersOver(Paint(Piece(), Placed(Label(0, 0), 0, 100 * Point)), 0, 0, 100 * Point));
        Assert.False(LettersOver(Paint(Piece(), Placed(Label(0, 100), 0, 0)), 0, 0, 100 * Point));
    }
}
