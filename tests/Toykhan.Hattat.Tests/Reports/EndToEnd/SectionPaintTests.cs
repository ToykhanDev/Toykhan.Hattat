using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.EndToEnd.RunRig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What a section has under a piece of a rule and over it, asked of the paint as the renderer asks it: from sections that are made by hand, with
/// the elements as they are printed, in units. The report is drawn in <see cref="ReportDrawingTests"/>.
/// </summary>
public class SectionPaintTests
{
    private const long Unit = 1;
    private const int Nothing = int.MaxValue;
    private const double One = 1.0 / ReportUnits.PerPoint; // a unit, in points (a power of two, so that sums with it are exact)

    private static SectionPaint Paint(long top, DocumentImage?[]? images, PlacedText[]? numbers, params LaidOutElement[] elements) =>
        new(new PageSection(Laid(200 * Point, elements), top, images, numbers));

    private static SectionPaint Paint(params LaidOutElement[] elements) => Paint(0, null, null, elements);

    // The piece is 4 pt wide at 10 pt from the left unless it is given another place, and the question is asked of the element at the given place.
    private static PieceFacts Facts(
        SectionPaint paint,
        int index,
        long top = 0,
        long bottom = 100 * Point,
        Color? color = null,
        long left = 10 * Point,
        long thickness = 4 * Point) => paint.Of(index, left, thickness, color ?? Grey, top, bottom);

    private static LaidOutElement Fill(Color color, long top = 0, long height = 100 * Point, double x = 0, double width = 100) =>
        Placed(Frame(x, width, color), top, height);

    private static LaidOutElement Piece(long top = 0, long height = 100 * Point) => Placed(Rule(), top, height);

    private static readonly PieceFacts None = PieceFacts.None;

    // What an element that is after a piece is to it: across it, beside it, or nothing.
    private static PieceFacts Across(int element) => new(-1, element, -1);

    private static PieceFacts Beside(int element) => new(-1, Nothing, element);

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

        var facts = Facts(Paint([.. elements]), index);

        Assert.Equal(before ? 0 : -1, facts.LastUnder);
        Assert.Equal(after ? index + 1 : Nothing, facts.FirstAcross);
    }

    [Fact]
    public void An_element_is_neither_over_nor_under_itself_and_elements_that_come_after_or_before_are_told_apart_at_each_place()
    {
        var paint = Paint(Fill(Yellow), Piece(), Fill(Black));

        // The piece at the middle has the color that is asked about only for the first question; it is of another color for the others.
        Assert.Equal(None, Facts(Paint(Piece()), 0, color: Red));
        Assert.Equal(Across(2), Facts(paint, 0));
        Assert.Equal(new PieceFacts(0, 2, -1), Facts(paint, 1));
        Assert.Equal(new PieceFacts(1, Nothing, -1), Facts(paint, 2, color: Red));
    }

    [Fact]
    public void A_line_of_another_color_that_is_after_the_piece_is_across_it_whatever_its_direction()
    {
        Assert.Equal(Across(1), Facts(Paint(Piece(), Placed(Rule(10, 4, Black), 0, 100 * Point)), 0));
        Assert.Equal(Across(1), Facts(Paint(Piece(), Placed(Bar(0, 100, 2, Black), 10 * Point, 2 * Point)), 0));
    }

    [Fact]
    public void An_element_is_where_it_is_printed_in_the_section_and_the_section_is_where_it_is_on_the_page()
    {
        var bar = Placed(Bar(0, 100, 2, Black), 50 * Point, 2 * Point);
        var paint = Paint(100 * Point, null, null, Piece(), bar);

        // The line is 2 pt high, 50 pt down the section, and the section is 100 pt down the page.
        Assert.Equal(None, Facts(paint, 0, 100 * Point, 140 * Point));
        Assert.Equal(Across(1), Facts(paint, 0, 140 * Point, 160 * Point));
        Assert.Equal(None, Facts(paint, 0, 0, 100 * Point));
        Assert.Equal(None, Facts(paint, 0, 152 * Point, 200 * Point));
    }

    [Theory]
    [InlineData(0, 40 * Point, false)]
    [InlineData(0, (40 * Point) + Unit, true)]
    [InlineData(42 * Point, 100 * Point, false)]
    [InlineData((42 * Point) - Unit, 100 * Point, true)]
    public void Areas_that_only_touch_the_piece_at_its_top_or_bottom_do_not_meet_it_and_those_a_unit_in_do(long top, long bottom, bool meets)
    {
        var paint = Paint(Piece(), Placed(Bar(0, 100, 2, Black), 40 * Point, 2 * Point));

        Assert.Equal(meets ? Across(1) : None, Facts(paint, 0, top, bottom));
    }

    // A side edge of a line is hardly ever on a pixel, and the pixel that it is in is the one of the area beside it as well: an area that reaches to
    // within a point of the side edge of the piece, and does not overlap it by more than half of it and a point, is beside it. One that is a point
    // away or more is not near it, and one that overlaps it by more is across it. The piece is 10 to 14 pt from the left.
    [Theory]
    [InlineData(15, "none")]
    [InlineData(15 - One, "beside")]
    [InlineData(14, "beside")]
    [InlineData(14 - One, "beside")]
    [InlineData(13, "beside")]
    [InlineData(13 - One, "beside")]
    [InlineData(13 - (2 * One), "across")]
    [InlineData(12, "across")]
    [InlineData(0, "across")]
    public void An_area_that_reaches_the_right_edge_of_the_piece_is_beside_it_up_to_a_point_across_it_and_is_across_it_when_it_covers_more(
        double barLeft,
        string kind)
    {
        var paint = Paint(Piece(), Fill(Black, 40 * Point, 2 * Point, barLeft, 20));

        Assert.Equal(Expected(kind, 1), Facts(paint, 0));
    }

    [Theory]
    [InlineData(9, "none")]
    [InlineData(9 + One, "beside")]
    [InlineData(10, "beside")]
    [InlineData(11, "beside")]
    [InlineData(11 + One, "beside")]
    [InlineData(11 + (2 * One), "across")]
    [InlineData(12, "across")]
    [InlineData(14, "across")]
    public void An_area_that_reaches_the_left_edge_of_the_piece_is_beside_it_up_to_a_point_across_it_and_is_across_it_when_it_covers_more(
        double barLength,
        string kind)
    {
        var paint = Paint(Piece(), Fill(Black, 40 * Point, 2 * Point, 0, barLength));

        Assert.Equal(Expected(kind, 1), Facts(paint, 0));
    }

    private static PieceFacts Expected(string kind, int element) => kind switch
    {
        "beside" => Beside(element),
        "across" => Across(element),
        _ => None,
    };

    // A line of either direction and the band of an outline are strokes. A stroke that overlaps the piece, or is anywhere within a point of a side
    // edge of it, is across the piece and not beside it, so that it is drawn over the piece and not under it: a rule that stops a hair short of
    // it is not drawn on another pixel for that. A fill, the box of a text and a picture are only beside the piece there. The piece is 10 to 14 pt
    // from the left. The gap is how far the paint is from the edge, in units: 0 touches it, 1 is a unit short of it, and -1 goes a unit into the
    // piece. A gap of a point is not near.
    public static TheoryData<string, string, int> PaintNextToThePiece
    {
        get
        {
            var data = new TheoryData<string, string, int>();
            foreach (var kind in new[] { "bar", "vertical line", "outline", "fill", "text background", "picture" })
            {
                foreach (var side in new[] { "left", "right" })
                {
                    foreach (var gap in new[] { -1, 0, 1, 2, 33, 197, 655, 1_311, 32_768, (int)Point - 1, (int)Point })
                    {
                        data.Add(kind, side, gap);
                    }
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(PaintNextToThePiece))]
    public void A_stroke_within_a_point_of_the_piece_is_across_it_and_a_fill_is_beside_it_and_a_point_away_is_not_near(
        string kind,
        string side,
        int gap)
    {
        // What is on the left ends at the left edge of the piece, less the gap, and what is on the right begins at the right edge, plus the gap.
        var edge = side == "left" ? 10 - (gap * One) : 14 + (gap * One);
        var (x, width) = side == "left" ? (0.0, edge) : (edge, 50.0);
        DocumentImage?[]? images = kind == "picture" ? [null, Image()] : null;
        LaidOutElement paint = kind switch
        {
            "bar" => Placed(Bar(x, width, 2, Black), 40 * Point, 2 * Point),
            "vertical line" => Placed(Rule(side == "left" ? edge - 1 : edge, 1, Black), 0, 100 * Point),
            "outline" => Placed(Frame(x, width, null, Black, 2), 40 * Point, 20 * Point),
            "fill" => Placed(Frame(x, width, Black), 40 * Point, 2 * Point),
            "text background" => Placed(Label(x, width, Yellow), 40 * Point, 12 * Point),
            _ => Placed(Picture(x, width), 40 * Point, 20 * Point),
        };

        var facts = Facts(Paint(0, images, null, Piece(), paint), 0);

        var stroke = kind is "bar" or "vertical line" or "outline";
        Assert.Equal(gap >= Point ? None : stroke ? Across(1) : Beside(1), facts);
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(0.75, true)]
    [InlineData(1.5, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void A_line_centred_on_the_border_of_two_cells_has_both_beside_it_up_to_two_points_thick_and_across_it_when_it_is_thicker(
        double thickness,
        bool beside)
    {
        // The border is at 10 pt; the cell on its left ends there, and the one on its right begins there. Each covers half of the line.
        var left = (long)((10 - (thickness / 2)) * Point);
        var width = (long)(thickness * Point);
        var rule = Placed(Rule(10 - (thickness / 2), thickness, Grey), 0, 100 * Point);
        var cells = new[] { Fill(Yellow, x: 0, width: 10), Fill(Yellow, x: 10, width: 50) };

        var before = Facts(Paint(cells[0], cells[1], rule), 2, left: left, thickness: width);
        var after = Facts(Paint(rule, cells[0], cells[1]), 0, left: left, thickness: width);

        Assert.Equal(1, before.LastUnder);
        Assert.Equal(beside ? new PieceFacts(-1, Nothing, 2) : Across(1), after);
    }

    [Theory]
    [InlineData(0, 14, true)]
    [InlineData(0.5, 14.5, true)]
    [InlineData(1, 15, false)]
    public void A_cell_on_each_side_of_the_piece_is_under_it_if_it_comes_before_it_and_beside_it_if_it_comes_after_it_when_it_is_near_the_edge(
        double gapOnLeft,
        double rightBegins,
        bool meets)
    {
        // The piece is 10 to 14 pt from the left; the left cell ends gapOnLeft before it and the right one begins where rightBegins says.
        var left = Fill(Yellow, x: 0, width: 10 - gapOnLeft);
        var right = Fill(Yellow, x: rightBegins, width: 50);

        var before = Facts(Paint(left, right, Piece()), 2);
        var after = Facts(Paint(Piece(), left, right), 0);

        Assert.Equal(meets ? 1 : -1, before.LastUnder);
        Assert.Equal(Nothing, before.FirstAcross);
        Assert.Equal(meets ? new PieceFacts(-1, Nothing, 2) : None, after);
    }

    [Fact]
    public void An_outline_that_has_no_fill_paints_its_four_bands_inside_its_edge_and_not_what_is_in_the_middle()
    {
        var outline = Placed(Frame(0, 100, null, Black, 1), 0, 100 * Point);
        var paint = Paint(Piece(0, 100 * Point), outline);

        Assert.Equal(None, Facts(paint, 0, 20 * Point, 80 * Point)); // in the hollow
        Assert.Equal(Across(1), Facts(paint, 0, 0, 10 * Point)); // across the band at the top
        Assert.Equal(Across(1), Facts(paint, 0, 90 * Point, 100 * Point)); // across the band at the bottom
        Assert.Equal(Across(1), Facts(paint, 0, 20 * Point, 80 * Point, left: -3 * Point, thickness: 7 * Point / 2)); // the band at the left, 1 pt
        Assert.Equal(Across(1), Facts(paint, 0, 20 * Point, 80 * Point, left: (99 * Point) + (Point / 2), thickness: 4 * Point)); // the right band
        Assert.Equal(Across(1), Facts(paint, 0, 20 * Point, 80 * Point, left: 0, thickness: 4 * Point)); // the band is wholly inside a rule of 4 pt
        Assert.Equal(None, Facts(paint, 0, 20 * Point, 80 * Point, left: 101 * Point, thickness: 4 * Point)); // a point from the box
    }

    [Fact]
    public void An_outline_that_is_wider_than_its_box_paints_the_box_and_nothing_outside_it()
    {
        // A box 3 pt wide and 3 pt high with an outline of 5 pt: the bands are the box.
        var box = Placed(Frame(12, 3, null, Black, 5) with { Height = Length.Pt(3) }, 50 * Point, 3 * Point);
        var paint = Paint(Piece(), box);

        Assert.Equal(Across(1), Facts(paint, 0, 51 * Point, 52 * Point));
        Assert.Equal(None, Facts(paint, 0, 51 * Point, 52 * Point, left: 16 * Point, thickness: 2 * Point)); // a point from the right edge
        Assert.Equal(None, Facts(paint, 0, 40 * Point, 50 * Point)); // touches the top edge
        Assert.Equal(None, Facts(paint, 0, 53 * Point, 60 * Point)); // touches the bottom edge
    }

    [Fact]
    public void A_fill_is_the_whole_box_and_an_outline_over_it_adds_nothing_outside_the_box()
    {
        var paint = Paint(Piece(), Placed(Frame(0, 100, Yellow, Black, 2), 0, 100 * Point));

        Assert.Equal(Across(1), Facts(paint, 0, 20 * Point, 80 * Point));
        Assert.Equal(None, Facts(paint, 0, 100 * Point, 120 * Point));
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

        Assert.Equal(over ? Across(1) : None, Facts(paint, 0));
    }

    [Fact]
    public void A_translucent_piece_is_asked_about_as_any_other_and_the_exemption_is_for_a_color_that_is_the_same_and_opaque()
    {
        var translucent = Color.FromHex("#B0B0B080");
        var paint = Paint(Piece(), Fill(translucent));

        // The question is about a piece that is translucent here, which the renderer never asks; the paint is not exempt, as it is not opaque.
        Assert.Equal(Across(1), Facts(paint, 0, color: translucent));
    }

    [Fact]
    public void A_text_that_has_a_background_paints_the_box_as_high_as_it_has_grown_and_one_that_has_none_paints_nothing()
    {
        var grown = Placed(Label(0, 100, Yellow), 20 * Point, 40 * Point);
        var bare = Placed(Label(0, 100), 20 * Point, 40 * Point);
        var invisible = Placed(Label(0, 100, Color.FromHex("#FFFF0000")), 20 * Point, 40 * Point);

        Assert.Equal(Across(1), Facts(Paint(Piece(), grown), 0, 50 * Point, 60 * Point));
        Assert.Equal(None, Facts(Paint(Piece(), grown), 0, 60 * Point, 100 * Point));
        Assert.Equal(None, Facts(Paint(Piece(), bare), 0));
        Assert.Equal(None, Facts(Paint(Piece(), invisible), 0));
    }

    [Fact]
    public void A_picture_that_is_drawn_paints_the_whole_of_its_box_and_one_that_is_not_drawn_paints_nothing()
    {
        var picture = Placed(Picture(0, 100), 0, 100 * Point);
        var image = Image();

        Assert.Equal(Across(1), Facts(Paint(0, [null, image], null, Piece(), picture), 0, 20 * Point, 80 * Point));
        Assert.Equal(None, Facts(Paint(0, [null, null], null, Piece(), picture), 0, 20 * Point, 80 * Point));
        Assert.Equal(None, Facts(Paint(0, null, null, Piece(), picture), 0, 20 * Point, 80 * Point));
    }

    [Fact]
    public void A_picture_that_is_less_than_a_unit_wide_or_high_is_a_unit_wide_or_high()
    {
        // 12 pt from the left and no width; 20 pt down and no height.
        var picture = Placed(Picture(12, 0), 20 * Point, 0);
        var paint = Paint(0, [null, Image()], null, Piece(), picture);

        Assert.Equal(Beside(1), Facts(paint, 0));
        Assert.Equal(None, Facts(paint, 0, 0, 20 * Point));
        Assert.Equal(None, Facts(paint, 0, 0, 100 * Point, left: (13 * Point) + Unit, thickness: 2 * Point)); // a point from the box
    }

    [Fact]
    public void An_element_that_has_several_areas_is_over_or_under_a_piece_by_each_of_them_and_a_piece_is_asked_of_the_places_around_it()
    {
        // The outline above the middle element is under it by its four bands, the one below it is over it; the middle one is the rule.
        var above = Placed(Frame(0, 30, null, Black, 1), 0, 30 * Point);
        var below = Placed(Frame(0, 30, null, Black, 1), 70 * Point, 30 * Point);
        var paint = Paint(above, Piece(), below);

        Assert.Equal(new PieceFacts(0, Nothing, -1), Facts(paint, 1, 0, 10 * Point));
        Assert.Equal(Across(2), Facts(paint, 1, 90 * Point, 100 * Point));
        Assert.Equal(None, Facts(paint, 2, 90 * Point, 100 * Point)); // the outline at the foot is the element that is asked about
        Assert.Equal(None, Facts(paint, 0, 0, 10 * Point));
        Assert.Equal(Across(2), Facts(paint, 0, 90 * Point, 100 * Point) with { LastUnder = -1 });
    }

    [Fact]
    public void A_section_that_paints_nothing_has_nothing_over_or_under_a_piece()
    {
        Assert.Equal(None, Facts(Paint(), 0));
        Assert.Equal(None, Facts(Paint(), 5));
    }

    // ---- the other rules: a rule that crosses a piece is across it, whatever the sizes, so that two rules keep the order of the template ----------

    [Fact]
    public void A_vertical_rule_that_covers_part_of_the_piece_is_across_it_even_if_it_is_not_more_than_a_point()
    {
        // A grey rule 6 pt wide at 10 to 16, and a black one 1 pt wide at 12 to 13 over it: not more than a point, and as thin as a border line.
        var thick = Piece();
        var thin = Placed(Rule(12, 1, Black), 0, 100 * Point);

        Assert.Equal(Across(1), Facts(Paint(thick, thin), 0, thickness: 6 * Point));
        Assert.Equal(new PieceFacts(0, Nothing, -1), Facts(Paint(thin, thick), 1, thickness: 6 * Point));
    }

    [Fact]
    public void A_vertical_rule_that_only_touches_the_piece_is_across_it_as_any_other_line_is_and_so_is_one_that_is_not_opaque()
    {
        var touching = Placed(Rule(14, 1, Black), 0, 100 * Point);
        var pale = Placed(Rule(12, 1, Color.FromHex("#00000080")), 0, 100 * Point);

        Assert.Equal(Across(1), Facts(Paint(Piece(), touching), 0));
        Assert.Equal(Across(1), Facts(Paint(Piece(), pale), 0, thickness: 6 * Point));
    }

    // ---- the letters of the texts: from the lines that the text engine makes, taken half a point in from each end -----------------------------

    // A text of letters from the left, in a box of the given left edge and width, whose lines are 12 pt high; a piece is asked of it at 10 to 14 pt.
    private static LaidOutElement Words(FontCollection fonts, double x, double width, TextAlign align = TextAlign.Left, Color? background = null) =>
        Printed(fonts, "Shelf Shelf Shelf", x, width, align, background);

    [Fact]
    public void The_letters_of_a_text_that_are_across_the_piece_are_over_it_if_they_come_after_it_and_under_it_if_they_come_before_it()
    {
        using var fonts = TestFonts.Collection();
        var text = Words(fonts, 0, 100);

        Assert.Equal(Across(1), Facts(Paint(Piece(), text), 0));
        Assert.Equal(new PieceFacts(0, Nothing, -1), Facts(Paint(text, Piece()), 1));
    }

    [Fact]
    public void The_letters_of_a_text_are_looked_at_from_where_the_first_letter_is_and_not_from_the_box()
    {
        using var fonts = TestFonts.Collection();

        // The box is as wide as the page, and the letters are on the right: they are 30 pt wide or less, and the rule is far from them.
        var right = Words(fonts, 0, 200, TextAlign.Right);
        var left = Words(fonts, 0, 200);

        Assert.Equal(None, Facts(Paint(Piece(), right), 0));
        Assert.Equal(Across(1), Facts(Paint(Piece(), left), 0));
    }

    [Theory]
    [InlineData(10.3, false)] // the letters end at 9.8 pt, half a point in from the box
    [InlineData(10.9, true)] // the letters end at 10.4 pt, 0.4 pt into the piece
    [InlineData(12.4, true)] // 1.9 pt into the piece: not more than a point or half of it
    [InlineData(13, true)] // 2.5 pt into the piece
    public void The_letters_that_end_in_the_piece_are_counted_from_half_a_point_in_and_are_across_it_only_if_they_cover_more_than_a_point(
        double boxRight,
        bool meets)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf", 0, boxRight, TextAlign.Right);
        var overlap = boxRight - 0.5 - 10;

        var after = Facts(Paint(Piece(), text), 0);
        var before = Facts(Paint(text, Piece()), 1);

        Assert.Equal(meets ? 0 : -1, before.LastUnder);
        Assert.Equal(meets && overlap > 1 ? 1 : Nothing, after.FirstAcross);
    }

    [Fact]
    public void A_text_that_has_a_background_paints_it_and_its_letters_are_not_looked_at()
    {
        using var fonts = TestFonts.Collection();
        var filled = Words(fonts, 0, 8, TextAlign.Left, Yellow);

        // The box is 8 pt wide and does not reach the piece, and the letters would have: they are not looked at.
        Assert.Equal(None, Facts(Paint(Piece(), filled), 0));
        Assert.Equal(Across(1), Facts(Paint(Piece(), Words(fonts, 0, 20, TextAlign.Left, Yellow)), 0));
    }

    [Fact]
    public void The_letters_of_a_line_are_over_the_piece_only_where_the_piece_reaches_the_line_along_it()
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf Shelf Shelf", 0, 100, top: 20 * Point);
        var paint = Paint(Piece(), text);

        // The line is from the top of its highest ink to the bottom of its lowest, as the engine measures it.
        var top = (20 * Point) + ReportUnits.Of(text.Text!.Lines[0].InkTop);
        var bottom = (20 * Point) + ReportUnits.Of(text.Text!.Lines[0].InkBottom);

        Assert.Equal(None, Facts(paint, 0, 0, top - (Point / 2)));
        Assert.Equal(Across(1), Facts(paint, 0, 0, top + (Point / 2)));
        Assert.Equal(Across(1), Facts(paint, 0, bottom - (Point / 2), 200 * Point));
        Assert.Equal(None, Facts(paint, 0, bottom + (Point / 2), 200 * Point));
    }

    // Where the letters of a text end, as the paint takes them (half a point in from the end of the line).
    private static long LettersEnd(LaidOutElement text)
    {
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, (ReportTextElement)text.Element, text.Text!, 0);
        return areas[0].Right - (Point / 2);
    }

    [Theory]
    [InlineData(0, "none")]
    [InlineData(1000, "none")]
    [InlineData(2048, "none")]
    [InlineData(2049, "beside")]
    [InlineData(9000, "beside")]
    [InlineData(65536, "beside")]
    [InlineData(65538, "across")]
    public void Letters_after_the_piece_are_beside_it_when_they_overlap_it_by_more_than_two_steps_of_the_page_and_across_it_by_more_than_a_point(
        long overlap,
        string kind)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf Shelf Shelf", 0, 100);
        var paint = Paint(Piece(), text);

        // The piece is moved to the left to overlap the end of the letters by what is asked.
        var facts = Facts(paint, 0, left: LettersEnd(text) - overlap, thickness: 6 * Point);

        Assert.Equal(Expected(kind, 1), facts);
    }

    [Theory]
    [InlineData(2048, "none")]
    [InlineData(2049, "under")]
    [InlineData(65538, "under")]
    public void Letters_before_the_piece_are_under_it_only_when_they_overlap_it_by_more_than_two_steps_of_the_page(long overlap, string kind)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf Shelf Shelf", 0, 100);
        var paint = Paint(text, Piece());

        var facts = Facts(paint, 1, left: LettersEnd(text) - overlap, thickness: 6 * Point);

        Assert.Equal(kind == "under" ? 0 : -1, facts.LastUnder);
        Assert.Equal(Nothing, facts.FirstAcross);
    }

    [Theory]
    [InlineData(0.49, false)]
    [InlineData(0.54, true)]
    public void Letters_are_taken_half_a_point_in_from_the_right_end_of_the_line(double reach, bool touch)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf Shelf Shelf", 0, 100);
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, (ReportTextElement)text.Element, text.Text!, 0);

        // The piece begins reach points before the end of the letters of the line: the margin is half a point, and what is above it is over the
        // piece by more than the two steps that the page rounds by if it is 0.54 and is not over it at all if it is 0.49.
        var facts = Facts(Paint(Piece(), text), 0, left: areas[0].Right - ReportUnits.Of(Length.Pt(reach)), thickness: 6 * Point);

        Assert.Equal(touch ? Beside(1) : None, facts);
    }

    [Theory]
    [InlineData(0.49, false)]
    [InlineData(0.54, true)]
    public void Letters_are_taken_half_a_point_in_from_the_left_end_of_the_line(double reach, bool touch)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, "Shelf Shelf Shelf", 40, 100);
        var areas = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(areas, (ReportTextElement)text.Element, text.Text!, 0);

        // The piece ends reach points after the left end of the letters of the line.
        var facts = Facts(Paint(Piece(), text), 0, left: areas[0].Left + ReportUnits.Of(Length.Pt(reach)) - (4 * Point), thickness: 4 * Point);

        Assert.Equal(touch ? Beside(1) : None, facts);
    }

    [Fact]
    public void Of_the_lines_of_a_text_only_the_one_that_crosses_the_piece_is_looked_at()
    {
        using var fonts = TestFonts.Collection();

        // A line of one letter, which ends before the piece begins, and a line that goes across it, in either order.
        var shortFirst = Paint(Piece(), Printed(fonts, "A\nShelf Shelf", 0, 100));
        var shortLast = Paint(Piece(), Printed(fonts, "Shelf Shelf\nA", 0, 100));

        Assert.Equal(None, Facts(shortFirst, 0, 0, 4 * Point));
        Assert.Equal(Across(1), Facts(shortFirst, 0, 0, 100 * Point));
        Assert.Equal(None, Facts(shortLast, 0, 16 * Point, 100 * Point));
        Assert.Equal(Across(1), Facts(shortLast, 0, 0, 100 * Point));
    }

    [Fact]
    public void A_text_with_no_lines_or_no_letters_has_none()
    {
        using var fonts = TestFonts.Collection();

        Assert.Equal(None, Facts(Paint(Piece(), Placed(Label(0, 100), 0, 100 * Point)), 0));
        Assert.Equal(None, Facts(Paint(Piece(), Printed(fonts, string.Empty, 0, 100)), 0));
        Assert.Equal(None, Facts(Paint(Piece(), Printed(fonts, "  ", 0, 100)), 0));
        Assert.Equal(None, Facts(Paint(Piece(), Printed(fonts, "Shelf", 0, 100) with { Text = null }), 0));
    }

    [Fact]
    public void The_letters_of_a_page_number_are_where_the_page_has_put_them_in_their_box()
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style();
        var number = new PageNumberElement { Pattern = "1234", X = Length.Pt(0), Width = Length.Pt(100), Height = Length.Pt(1), Style = style };
        var layout = TextLayout.Create("1234", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(100), Align = TextAlign.Left });
        var placed = new LaidOutElement(number, "Sections[0].Elements[0]", 0, 100 * Point, null, 0);
        var numbers = new PlacedText[] { default, new PlacedText(layout, 0, 0) };

        var paint = Paint(0, null, numbers, Piece(), placed);

        Assert.Equal(Across(1), Facts(paint, 0, 0, 12 * Point));
        Assert.Equal(None, Facts(paint, 0, 40 * Point, 100 * Point));
    }

    [Fact]
    public void The_letters_of_a_page_number_that_is_in_the_middle_of_its_box_are_where_the_page_has_moved_them_to_and_not_where_the_box_begins()
    {
        using var fonts = TestFonts.Collection();
        var style = BookshopOrder.Style();
        var number = new PageNumberElement { Pattern = "1234", X = Length.Pt(0), Width = Length.Pt(100), Height = Length.Pt(1), Style = style };
        var layout = TextLayout.Create("1234", style, fonts, new TextLayoutOptions { MaxWidth = Length.Pt(100), Align = TextAlign.Left });
        var placed = new LaidOutElement(number, "Sections[0].Elements[0]", 0, 100 * Point, null, 0);
        var numbers = new PlacedText[] { default, new PlacedText(layout, 40 * Point, 0) };

        var paint = Paint(0, null, numbers, Piece(), placed);

        // The number is 40 pt down in its box: the top of the box has nothing over the piece, and the place of the number has.
        Assert.Equal(None, Facts(paint, 0, 0, 20 * Point));
        Assert.Equal(Across(1), Facts(paint, 0, 40 * Point, 52 * Point));
    }

    [Fact]
    public void An_element_that_has_one_area_across_the_piece_and_another_beside_it_is_across_it_whatever_the_order_of_the_areas()
    {
        // An outline of 1 pt in a box 100 pt wide, and a piece of 4 pt at 99 pt: the band at the top and the one at the bottom are 1 pt over the
        // piece, which is beside it, and the band at the right is wholly in it, which is across it. The areas of an element are looked at as one.
        var outline = Placed(Frame(0, 100, null, Black, 1), 0, 100 * Point);

        var facts = Facts(Paint(Piece(0, 100 * Point), outline), 0, 0, 100 * Point, left: 99 * Point, thickness: 4 * Point);

        Assert.Equal(Across(1), facts);
    }

    // A letter that is narrower than the room that a piece takes is wholly inside it, and a piece that has it after it cannot be drawn over it.
    // The width of the letters, taken half a point in from each end, is less than a point for these (at 6 pt), and more for the others.
    [Theory]
    [InlineData("l", 6, 2)]
    [InlineData("l", 6, 4)]
    [InlineData("l", 6, 6)]
    [InlineData(".", 6, 4)]
    [InlineData("-", 6, 4)]
    [InlineData("-", 6, 6)]
    [InlineData(".", 9, 6)]
    [InlineData("I", 9, 6)]
    public void A_letter_that_lies_wholly_inside_the_piece_is_across_it_however_narrow_it_is(string letter, double size, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var text = Printed(fonts, letter, 10, thickness, TextAlign.Center, textStyle: BookshopOrder.Style(size));
        var area = new List<(long Left, long Right, long Top, long Bottom)>();
        TextLetters.Add(area, (ReportTextElement)text.Element, text.Text!, 0);

        // The letters, in from the ends by half a point, are in the piece: they are in the middle of the box, and the box is the piece.
        Assert.Single(area);
        Assert.InRange(area[0].Left + (Point / 2), 10 * Point, ((long)(10 + thickness) * Point) - 1);

        Assert.Equal(Across(1), Facts(Paint(Piece(), text), 0, left: 10 * Point, thickness: (long)(thickness * Point)));
        Assert.Equal(new PieceFacts(0, Nothing, -1), Facts(Paint(text, Piece()), 1, left: 10 * Point, thickness: (long)(thickness * Point)));
    }

    [Fact]
    public void A_narrow_letter_that_is_not_wholly_inside_the_piece_is_beside_it_when_it_overlaps_it_by_a_little()
    {
        using var fonts = TestFonts.Collection();

        // The letter is about half a point wide as the paint takes it, and its box ends so that the letter ends 0.25 pt in the piece, which it also
        // begins before: it is not inside it, and is over it by more than the page can tell, and by less than a point.
        var text = Printed(fonts, "l", 0, 10.75, TextAlign.Right, textStyle: BookshopOrder.Style(6));

        Assert.Equal(Beside(1), Facts(Paint(Piece(), text), 0, left: 10 * Point, thickness: 6 * Point));
    }
}
