using Toykhan.Hattat.Reports;
using static Toykhan.Hattat.Tests.Reports.EndToEnd.RunRig;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Which pieces go on from which, asked of the chains as the renderer asks it: from the pieces of a page in the order of drawing, in units. The
/// report is drawn in <see cref="ReportDrawingTests"/>.
/// </summary>
public class LineChainsTests
{
    private static (int[] Next, int[] Previous) Link(params LinePiece[] pieces)
    {
        var chains = new LineChains(pieces);
        return (chains.Next, chains.Previous);
    }

    [Fact]
    public void Pieces_that_meet_go_on_from_one_another_in_the_order_of_drawing()
    {
        var (next, previous) = Link(Piece(0, 100 * Point), Piece(100 * Point, 200 * Point), Piece(200 * Point, 250 * Point));

        Assert.Equal([1, 2, -1], next);
        Assert.Equal([-1, 0, 1], previous);
    }

    [Fact]
    public void A_piece_does_not_go_on_from_a_piece_that_is_drawn_after_it()
    {
        var (next, previous) = Link(Piece(100 * Point, 200 * Point), Piece(0, 100 * Point));

        Assert.Equal([-1, -1], next);
        Assert.Equal([-1, -1], previous);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    [InlineData(2, false)]
    [InlineData(-2, false)]
    [InlineData(3, false)]
    public void A_piece_that_begins_where_the_one_above_ends_or_one_unit_below_goes_on_and_nothing_else_does(long unitsBelowTheEnd, bool goesOn)
    {
        var (next, _) = Link(Piece(0, 100 * Point), Piece((100 * Point) + unitsBelowTheEnd, 200 * Point));

        Assert.Equal(goesOn ? 1 : -1, next[0]);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    public void A_piece_with_another_left_edge_thickness_or_color_by_the_least_step_does_not_go_on(long left, long thickness, long color)
    {
        var other = Piece(100 * Point, 200 * Point, (10 * Point) + left, (4 * Point) + thickness, color == 0 ? Grey : Color.FromHex("#B0B0B1"));

        var (next, _) = Link(Piece(0, 100 * Point), other);

        Assert.Equal([-1, -1], next);
    }

    [Fact]
    public void One_piece_goes_on_from_one_piece_and_is_gone_on_from_by_one_piece()
    {
        // Two pieces end where the third begins, and two begin where the first ends: each pair is made once, in the order of drawing.
        var (next, previous) = Link(
            Piece(0, 100 * Point), // 0
            Piece(0, 100 * Point), // 1
            Piece(100 * Point, 200 * Point), // 2 goes on from 0
            Piece(100 * Point, 200 * Point), // 3 goes on from 1
            Piece(100 * Point, 150 * Point)); // 4 goes on from nothing

        Assert.Equal([2, 3, -1, -1, -1], next);
        Assert.Equal([-1, -1, 0, 1, -1], previous);
    }

    [Fact]
    public void Of_the_pieces_that_wait_at_the_place_and_one_unit_above_it_the_one_that_is_drawn_first_is_gone_on_from()
    {
        var (levelFirst, _) = Link(Piece(0, 100 * Point), Piece(0, (100 * Point) - 1), Piece(100 * Point, 200 * Point));
        var (aboveFirst, _) = Link(Piece(0, (100 * Point) - 1), Piece(0, 100 * Point), Piece(100 * Point, 200 * Point));

        Assert.Equal([2, -1, -1], levelFirst);
        Assert.Equal([2, -1, -1], aboveFirst);
    }

    [Fact]
    public void A_piece_that_is_gone_on_from_no_longer_waits_and_the_next_that_waits_at_its_place_does()
    {
        var (next, _) = Link(
            Piece(0, 100 * Point),
            Piece(0, 100 * Point),
            Piece(0, 100 * Point),
            Piece(100 * Point, 200 * Point),
            Piece(100 * Point, 200 * Point),
            Piece(100 * Point, 200 * Point),
            Piece(100 * Point, 200 * Point));

        Assert.Equal([3, 4, 5, -1, -1, -1, -1], next);
    }

    [Fact]
    public void A_piece_that_begins_where_a_piece_that_is_gone_on_from_ends_goes_on_from_nothing()
    {
        // The last piece begins where the first ends, but the middle piece is the one that goes on from the first, and a piece is gone on from once.
        var (next, previous) = Link(
            Piece(0, 50 * Point),
            Piece(50 * Point, 100 * Point),
            Piece(100 * Point, 150 * Point),
            Piece(50 * Point, 60 * Point));

        Assert.Equal([1, 2, -1, -1], next);
        Assert.Equal([-1, 0, 1, -1], previous);
    }

    [Fact]
    public void The_pieces_are_linked_as_a_look_at_every_earlier_piece_links_them()
    {
        var random = new Random(17122026);
        var linked = 0;
        for (var round = 0; round < 2_000; round++)
        {
            var count = random.Next(1, 14);
            var pieces = new List<LinePiece>();
            for (var i = 0; i < count; i++)
            {
                var top = random.Next(0, 3) * 10 * Point;
                var span = (random.Next(1, 3) * 10 * Point) + random.Next(-1, 2);
                var left = (10 + (random.Next(8) == 0 ? 1 : 0)) * Point;
                pieces.Add(Piece(top + random.Next(-1, 3), top + span, left, color: random.Next(5) == 0 ? Red : Grey));
            }

            // The reference: each piece goes on from the first earlier piece that is not gone on from and that meets it.
            var expected = Enumerable.Repeat(-1, count).ToArray();
            for (var b = 0; b < count; b++)
            {
                for (var a = 0; a < b; a++)
                {
                    var meets = pieces[b].Top == pieces[a].Bottom || pieces[b].Top == pieces[a].Bottom + 1;
                    var sameEdge = pieces[a].Left == pieces[b].Left && pieces[a].Thickness == pieces[b].Thickness;
                    var same = sameEdge && pieces[a].Color.Equals(pieces[b].Color);
                    if (expected[a] < 0 && meets && same)
                    {
                        expected[a] = b;
                        linked++;
                        break;
                    }
                }
            }

            var (next, previous) = Link([.. pieces]);

            Assert.Equal(expected, next);
            for (var i = 0; i < count; i++)
            {
                Assert.Equal(next.Select((n, origin) => n == i ? origin : -1).SingleOrDefault(origin => origin >= 0, -1), previous[i]);
            }
        }

        Assert.True(linked > 1_000, $"{linked} links: the random pieces must meet often.");
    }
}
