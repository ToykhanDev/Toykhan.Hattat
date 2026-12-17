using Toykhan.Hattat.Reports;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// The state of a page for the joins of vertical lines, asked as the renderer asks it: where a line is drawn from, in units, when the lines that were
/// drawn before it on the page are known. The report is drawn in <see cref="ReportDrawingTests"/>.
/// </summary>
public class VerticalLineJoinsTests
{
    private const long Point = ReportUnits.PerPoint;
    private static readonly Color Red = Color.FromHex("#FF0000");

    [Fact]
    public void A_line_that_begins_where_an_opaque_line_of_the_same_kind_ended_is_drawn_one_point_higher()
    {
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(10 * Point, 4 * Point, Red, 0, 100 * Point));
        Assert.Equal((100 * Point) - Point, joins.Start(10 * Point, 4 * Point, Red, 100 * Point, 100 * Point));
        Assert.Equal((200 * Point) - Point, joins.Start(10 * Point, 4 * Point, Red, 200 * Point, 50 * Point));
    }

    [Fact]
    public void A_line_that_is_shorter_than_one_point_is_the_overlap_of_the_line_that_goes_on_from_it_and_the_true_length_is_kept()
    {
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(0, Point, Red, 0, Point / 2));
        Assert.Equal(0, joins.Start(0, Point, Red, Point / 2, Point / 2));

        // The second line is drawn a point long, but is half a point long where it is: the third goes up by half a point.
        Assert.Equal(Point / 2, joins.Start(0, Point, Red, Point, Point / 2));
    }

    [Fact]
    public void The_longest_of_the_lines_that_end_at_one_place_decides_whatever_the_order_in_which_they_were_drawn()
    {
        foreach (var order in new[] { new[] { 0, 1 }, new[] { 1, 0 } })
        {
            var joins = new VerticalLineJoins();
            (long Top, long Length)[] lines = [(0, Point / 2), (Point / 4, Point / 4)];
            foreach (var index in order)
            {
                joins.Start(0, Point, Red, lines[index].Top, lines[index].Length);
            }

            Assert.Equal(0, joins.Start(0, Point, Red, Point / 2, 10 * Point));
        }
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, -1)]
    [InlineData(0, 0, 2)]
    [InlineData(0, 0, -2)]
    [InlineData(0, 0, 3)]
    public void A_line_of_another_edge_or_thickness_or_that_overlaps_by_a_unit_or_is_two_units_away_is_not_joined(
        long left,
        long thickness,
        long gap)
    {
        var joins = new VerticalLineJoins();
        joins.Start(10 * Point, 4 * Point, Red, 0, 100 * Point);

        Assert.Equal((100 * Point) + gap, joins.Start((10 * Point) + left, (4 * Point) + thickness, Red, (100 * Point) + gap, 10 * Point));
    }

    [Fact]
    public void A_line_that_begins_one_unit_after_the_end_of_a_line_is_joined_as_if_it_began_where_that_ends()
    {
        // The Y, the length and the height of a design in millimetres are rounded down one by one, so a line that was drawn to end where its
        // section does can end one unit short of it. A page cannot tell one unit from none, and the pale seam is there all the same.
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(10 * Point, 4 * Point, Red, 0, 100 * Point));
        Assert.Equal((100 * Point) + 1 - Point, joins.Start(10 * Point, 4 * Point, Red, (100 * Point) + 1, 100 * Point));
    }

    [Fact]
    public void A_line_that_is_joined_across_a_gap_of_one_unit_is_the_overlap_of_the_line_that_goes_on_from_it_by_its_true_length()
    {
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(0, Point, Red, 0, Point / 2));
        Assert.Equal(1, joins.Start(0, Point, Red, (Point / 2) + 1, 10 * Point));
    }

    [Fact]
    public void The_longest_of_the_lines_that_end_at_the_place_and_one_unit_before_it_decides()
    {
        foreach (var order in new[] { new[] { 0, 1 }, new[] { 1, 0 } })
        {
            var joins = new VerticalLineJoins();
            (long Top, long Length)[] lines = [(0, (Point / 2) - 1), (Point / 4, Point / 4)];
            foreach (var index in order)
            {
                joins.Start(0, Point, Red, lines[index].Top, lines[index].Length);
            }

            // One ends at Point / 2 and is a quarter of a point long; the other ends one unit before it and is longer: it decides.
            Assert.Equal(1, joins.Start(0, Point, Red, Point / 2, 10 * Point));
        }
    }

    [Fact]
    public void A_line_of_another_color_is_not_joined()
    {
        var joins = new VerticalLineJoins();
        joins.Start(0, Point, Red, 0, 100 * Point);

        Assert.Equal(100 * Point, joins.Start(0, Point, Color.FromHex("#FF0001"), 100 * Point, 10 * Point));
    }

    [Theory]
    [InlineData(254)]
    [InlineData(128)]
    [InlineData(0)]
    public void A_line_that_is_not_opaque_is_drawn_where_it_is_and_is_not_kept(byte alpha)
    {
        var joins = new VerticalLineJoins();
        var color = Color.FromRgb(255, 0, 0, alpha);

        Assert.Equal(0, joins.Start(0, Point, color, 0, 100 * Point));
        Assert.Equal(100 * Point, joins.Start(0, Point, color, 100 * Point, 100 * Point));
        Assert.Equal(100 * Point, joins.Start(0, Point, Red, 100 * Point, 100 * Point));
    }

    [Fact]
    public void A_line_that_has_no_length_is_not_kept()
    {
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(0, Point, Red, 0, 0));
        Assert.Equal(0, joins.Start(0, Point, Red, 0, -Point));
        Assert.Equal(0, joins.Start(0, Point, Red, 0, 10 * Point));
    }

    [Fact]
    public void The_joins_of_one_page_are_not_those_of_another()
    {
        var first = new VerticalLineJoins();
        var second = new VerticalLineJoins();
        first.Start(0, Point, Red, 0, 100 * Point);

        Assert.Equal(100 * Point, second.Start(0, Point, Red, 100 * Point, 100 * Point));
    }

    [Fact]
    public void A_line_is_joined_by_its_true_place_for_a_long_chain_of_them()
    {
        var joins = new VerticalLineJoins();
        const int lines = 20_000;
        const long length = 3 * Point;

        for (var line = 0; line < lines; line++)
        {
            var top = line * length;
            Assert.Equal(line == 0 ? 0 : top - Point, joins.Start(0, Point, Red, top, length));
        }
    }

    [Fact]
    public void A_line_that_is_painted_over_is_not_kept_for_the_lines_that_go_on_from_it()
    {
        var joins = new VerticalLineJoins();

        Assert.Equal(0, joins.Start(10 * Point, 4 * Point, Red, 0, 100 * Point, paintedOver: true));
        Assert.Equal(100 * Point, joins.Start(10 * Point, 4 * Point, Red, 100 * Point, 100 * Point));
    }

    [Fact]
    public void A_line_that_is_painted_over_still_goes_on_from_a_line_that_was_kept()
    {
        var joins = new VerticalLineJoins();
        joins.Start(10 * Point, 4 * Point, Red, 0, 100 * Point);

        Assert.Equal((100 * Point) - Point, joins.Start(10 * Point, 4 * Point, Red, 100 * Point, 100 * Point, paintedOver: true));
        Assert.Equal(200 * Point, joins.Start(10 * Point, 4 * Point, Red, 200 * Point, 10 * Point));
    }

    [Fact]
    public void A_line_that_is_painted_over_does_not_take_the_place_of_an_equal_line_that_was_kept()
    {
        var joins = new VerticalLineJoins();
        joins.Start(0, Point, Red, Point / 4, Point / 4);
        joins.Start(0, Point, Red, 0, Point / 2, paintedOver: true);

        // Both lines end at half a point. The one that was kept is a quarter of a point long and the one that was painted over is longer: the next
        // line goes up by the quarter of a point, and not by the half.
        Assert.Equal(Point / 4, joins.Start(0, Point, Red, Point / 2, 10 * Point));
    }

    [Fact]
    public void A_line_that_is_not_opaque_is_drawn_where_it_is_whether_or_not_it_is_painted_over()
    {
        var joins = new VerticalLineJoins();
        joins.Start(0, Point, Red, 0, 100 * Point);
        var translucent = Color.FromHex("#FF000080");

        Assert.Equal(100 * Point, joins.Start(0, Point, translucent, 100 * Point, 10 * Point, paintedOver: true));
    }
}
