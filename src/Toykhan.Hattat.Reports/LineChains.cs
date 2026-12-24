namespace Toykhan.Hattat.Reports;

/// <summary>
/// Which pieces of vertical lines go on from which: the pieces of a page that are one rule, where each one begins where another ends.
/// </summary>
/// <remarks>
/// <para>
/// A piece goes on from another when the other comes before it in the order of drawing, they have the same left edge, the same thickness, the same
/// color and the same pattern, and the piece begins where the other ends, or one unit (1/65,536 pt) below it. The unit is the rounding of a length
/// that was written as the sum of two (the top of a line and its length) against the height of a section that was written whole: a gap of that size
/// is not one that a page can show, and an overlap of one unit, which is a mistake of the other kind, is not forgiven.
/// </para>
/// <para>
/// A piece goes on from one piece at most, and one piece is gone on from by one piece at most, so the pieces form chains and never a tree. Where
/// there is a choice (two pieces that end at the same place, or two that begin at it) it is the order of drawing that makes it: a piece goes on from
/// the earliest-drawn piece that is still waiting to be gone on from. The same answer comes from taking the pieces in the order of drawing and
/// looking at every earlier piece; here the waiting pieces are kept by their place, a first-in first-out list for each, so the cost is a lookup for
/// each piece.
/// </para>
/// </remarks>
internal sealed class LineChains
{
    // What a waiting piece is found by: the rule that it belongs to, and where it ends.
    private readonly record struct Place(long Left, long Thickness, Color Color, LinePattern Pattern, long Bottom);

    // The first and the last piece that wait at a place, in the order of drawing.
    private readonly record struct Waiting(int First, int Last);

    /// <summary>For each piece, the piece that goes on from it, or -1.</summary>
    internal int[] Next { get; }

    /// <summary>For each piece, the piece that it goes on from, or -1.</summary>
    internal int[] Previous { get; }

    /// <summary>Links the pieces of a page.</summary>
    /// <param name="pieces">The pieces, in the order of drawing.</param>
    internal LineChains(IReadOnlyList<LinePiece> pieces)
    {
        var count = pieces.Count;
        Next = new int[count];
        Previous = new int[count];
        var following = new int[count];
        var waiting = new Dictionary<Place, Waiting>();
        for (var i = 0; i < count; i++)
        {
            var piece = pieces[i];
            Next[i] = -1;
            Previous[i] = -1;
            following[i] = -1;

            // The earliest-drawn of the pieces that wait where this one begins and one unit above that.
            var level = new Place(piece.Left, piece.Thickness, piece.Color, piece.Pattern, piece.Top);
            var above = level with { Bottom = piece.Top - 1 };
            var hasLevel = waiting.TryGetValue(level, out var atLevel);
            var hasAbove = waiting.TryGetValue(above, out var atAbove);
            if (hasLevel || hasAbove)
            {
                var fromLevel = hasLevel && (!hasAbove || atLevel.First < atAbove.First);
                var place = fromLevel ? level : above;
                var queue = fromLevel ? atLevel : atAbove;
                var earlier = queue.First;
                Next[earlier] = i;
                Previous[i] = earlier;
                if (following[earlier] < 0)
                {
                    waiting.Remove(place);
                }
                else
                {
                    waiting[place] = queue with { First = following[earlier] };
                }
            }

            // This piece waits to be gone on from, behind those that wait where it ends.
            var end = level with { Bottom = piece.Bottom };
            if (waiting.TryGetValue(end, out var behind))
            {
                following[behind.Last] = i;
                waiting[end] = behind with { Last = i };
            }
            else
            {
                waiting[end] = new Waiting(i, i);
            }
        }
    }
}
