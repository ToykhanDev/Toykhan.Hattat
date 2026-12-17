namespace Toykhan.Hattat.Reports;

/// <summary>What a piece of a vertical line does when the page is drawn.</summary>
internal enum RunRole : byte
{
    /// <summary>The piece is drawn as it is: it is not in a run of two pieces or more.</summary>
    Alone = 0,

    /// <summary>The piece is drawn as the one line of its run, from the top of the first piece of the run to the end of the last.</summary>
    Carrier,

    /// <summary>The piece draws nothing: its run is drawn by the carrier of the run.</summary>
    Absorbed,
}

/// <summary>What the drawing does with one piece of a vertical line, and, for a carrier, where its line is drawn.</summary>
/// <param name="Role">What the piece does.</param>
/// <param name="Top">For a carrier, where the line begins, in units from the top of the content area.</param>
/// <param name="Bottom">For a carrier, where the line ends, in the same units.</param>
internal readonly record struct RunSlot(RunRole Role, long Top, long Bottom);

/// <summary>
/// Which pieces of the vertical lines of a page are drawn as one line. A column rule of a report is a vertical line in each of the sections that
/// lie one under the other, and where one ends and the next begins is a place that no pixel of the page has: drawn as separate lines, the two edges
/// there each cover a part of the pixel row that they share, and the two parts do not add up to a whole one, so a pale seam shows across the rule.
/// Drawn as one line, the rule has the pixels of one line. The sections, their layout and everything else on the page are as they were.
/// </summary>
/// <remarks>
/// <para>
/// The pieces that go on from one another (see <see cref="LineChains"/>) are drawn as one line, from the top of the first to the end of the last,
/// at the place in the order of drawing of one of them, the carrier. The others draw nothing. What an element is drawn over, or under, must not
/// change, so each piece is asked about the elements of its own section (see <see cref="SectionPaint"/>): if an element that comes after it paints
/// some of it, it is over it; if one that comes before it does, it is under it. A piece can be the carrier when no piece before it is over
/// something (the line would be under it, where the piece is over it), and no piece after it is under something (the line would be over it, where
/// the piece is under it). The sections of a page do not overlap, so only the section of a piece is looked at; a section that is higher than the
/// body of a page is the one case where they do, and it is not handled.
/// </para>
/// <para>
/// A chain is cut from the top down into runs, each as long as it can be: a piece is added to a run as long as the run still has a place for a
/// carrier, and where it has not, a new run begins with that piece. Of the places that can be the carrier, the first is the one that is used, so a
/// line goes where its first piece is as long as nothing is painted over it later, and a run with nothing over or under it is drawn at the place of
/// its first piece. A run of one piece is drawn as it is. Whether a run still has a place for a carrier is known from two numbers, the first piece
/// that is over something and the last that is under something: the places are those from the last to the first.
/// </para>
/// <para>
/// A page with no vertical line costs a look at its elements. Otherwise the cost is that of the pieces of the page, and, for the pieces that are in
/// a chain, that of the elements of their own sections for each piece. The sections that are looked at are those with a piece in a chain.
/// </para>
/// </remarks>
internal sealed class VerticalRuns
{
    private static readonly VerticalRuns None = new([]);

    // Only the pieces that are in a run of two or more are in the dictionary, by their section and their place in it.
    private readonly Dictionary<long, RunSlot> _slots;

    private VerticalRuns(Dictionary<long, RunSlot> slots) => _slots = slots;

    /// <summary>What the drawing does with a vertical line.</summary>
    /// <param name="section">The place of the section in the sections of the page.</param>
    /// <param name="element">The place of the line in its section.</param>
    /// <returns>What the line does; <see cref="RunRole.Alone"/> for a line that is not a piece, or a piece that is alone.</returns>
    internal RunSlot Of(int section, int element) => _slots.TryGetValue(Key(section, element), out var slot) ? slot : default;

    private static long Key(int section, int element) => ((long)section << 32) | (uint)element;

    /// <summary>Works out the runs of the vertical lines of a page.</summary>
    /// <param name="sections">The sections of the page, in the order in which they are drawn.</param>
    /// <returns>The runs.</returns>
    internal static VerticalRuns Of(IReadOnlyList<PageSection> sections)
    {
        var pieces = PiecesOf(sections);
        if (pieces.Count < 2)
        {
            return None;
        }

        var chains = new LineChains(pieces);
        var slots = new Dictionary<long, RunSlot>();
        var paints = new SectionPaint?[sections.Count];
        for (var head = 0; head < pieces.Count; head++)
        {
            if (chains.Previous[head] < 0 && chains.Next[head] >= 0)
            {
                Cut(head, pieces, chains, sections, paints, slots);
            }
        }

        return slots.Count == 0 ? None : new VerticalRuns(slots);
    }

    // The pieces of the page, in the order of drawing: the lines that are vertical, opaque, and printed with a height.
    private static List<LinePiece> PiecesOf(IReadOnlyList<PageSection> sections)
    {
        var pieces = new List<LinePiece>();
        for (var s = 0; s < sections.Count; s++)
        {
            var elements = sections[s].Layout.Elements;
            for (var i = 0; i < elements.Count; i++)
            {
                var element = elements[i];
                if (element is { Element: LineElement { Orientation: LineOrientation.Vertical, Color.Alpha: byte.MaxValue } line, Height: > 0 })
                {
                    var top = sections[s].Top + element.Top;
                    pieces.Add(new LinePiece(
                        s,
                        i,
                        ReportUnits.Of(line.X),
                        ReportUnits.Of(line.Thickness),
                        line.Color,
                        top,
                        top + element.Height));
                }
            }
        }

        return pieces;
    }

    // Cuts one chain, from its first piece down, into runs, and puts the runs of two pieces or more in the slots.
    private static void Cut(
        int head,
        List<LinePiece> pieces,
        LineChains chains,
        IReadOnlyList<PageSection> sections,
        SectionPaint?[] paints,
        Dictionary<long, RunSlot> slots)
    {
        var first = head;
        var count = 0;
        var firstOver = int.MaxValue; // the place in the run of the first piece that is over something
        var lastUnder = -1; // the place in the run of the last piece that is under something
        var last = head;
        for (var at = head; at >= 0; at = chains.Next[at])
        {
            var piece = pieces[at];
            paints[piece.Section] ??= new SectionPaint(sections[piece.Section].Layout, sections[piece.Section].Top, sections[piece.Section].Images);
            var paint = paints[piece.Section]!;
            var under = paint.PaintsUnder(piece.Element, piece.Left, piece.Thickness, piece.Color, piece.Top, piece.Bottom);

            // Whether the run, with this piece in it, has a place for a carrier: no piece before the carrier is over something, and no piece after
            // it is under something. Whether a piece is over something is only asked while no piece of the run is.
            var newLastUnder = under ? count : lastUnder;
            var newFirstOver = firstOver;
            if (firstOver == int.MaxValue && paint.PaintsOver(piece.Element, piece.Left, piece.Thickness, piece.Color, piece.Top, piece.Bottom))
            {
                newFirstOver = count;
            }

            if (count > 0 && newLastUnder > newFirstOver)
            {
                Close(first, last, count, lastUnder, pieces, chains, slots);

                // This piece begins the next run.
                first = at;
                count = 0;
                firstOver = paint.PaintsOver(piece.Element, piece.Left, piece.Thickness, piece.Color, piece.Top, piece.Bottom) ? 0 : int.MaxValue;
                lastUnder = under ? 0 : -1;
            }
            else
            {
                firstOver = newFirstOver;
                lastUnder = newLastUnder;
            }

            last = at;
            count++;
        }

        Close(first, last, count, lastUnder, pieces, chains, slots);
    }

    // Puts a run in the slots: the carrier is the first place that can be one, which is the last piece that is under something, or the first piece if
    // none is.
    private static void Close(
        int first,
        int last,
        int count,
        int lastUnder,
        List<LinePiece> pieces,
        LineChains chains,
        Dictionary<long, RunSlot> slots)
    {
        if (count < 2)
        {
            return;
        }

        var carrier = Math.Max(0, lastUnder);
        var line = new RunSlot(RunRole.Carrier, pieces[first].Top, pieces[last].Bottom);
        var place = 0;
        for (var at = first; place < count; at = chains.Next[at])
        {
            var piece = pieces[at];
            slots.Add(Key(piece.Section, piece.Element), place == carrier ? line : new RunSlot(RunRole.Absorbed, 0, 0));
            place++;
        }
    }
}
