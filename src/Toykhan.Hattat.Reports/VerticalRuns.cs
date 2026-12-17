namespace Toykhan.Hattat.Reports;

/// <summary>A vertical line that is drawn between two elements of a page, as the one line of a run of pieces.</summary>
/// <param name="Left">The left edge, in units.</param>
/// <param name="Thickness">The thickness, in units.</param>
/// <param name="Color">The color.</param>
/// <param name="Top">Where the line begins, in units from the top of the content area.</param>
/// <param name="Bottom">Where the line ends, in the same units.</param>
/// <param name="Rank">Which of the lines that are drawn at the same place is drawn first: the lower.</param>
internal readonly record struct RunLine(long Left, long Thickness, Color Color, long Top, long Bottom, long Rank);

/// <summary>
/// Which pieces of the vertical lines of a page are drawn as one line. A column rule of a report is a vertical line in each of the sections that
/// lie one under the other, and where one ends and the next begins is a place that no pixel of the page has: drawn as separate lines, the two edges
/// there each cover a part of the pixel row that they share, and the two parts do not add up to a whole one, so a pale seam shows across the rule.
/// Drawn as one line, the rule has the pixels of one line.
/// </summary>
/// <remarks>
/// <para>
/// The pieces that go on from one another (see <see cref="LineChains"/>) are drawn as one line, from the top of the first to the end of the last,
/// at one place in the order of drawing, and nothing is drawn where the pieces were. Only this line changes its place: every other element is
/// drawn where the template puts it. The elements of the section of each piece decide the place (see <see cref="SectionPaint"/>). The line is
/// after everything that is under a piece, at the last piece that has something under it or at the first if none has; before everything that is
/// across a piece and comes after it; and, for what is beside a piece and comes after it, before all of it, or, where that is not possible,
/// right after the last of it, so that no row has the line half under and half over.
/// </para>
/// <para>
/// A chain is cut from the top down: a piece joins the run as long as such a place is left, and else a new run begins with it. A run of one piece
/// is drawn where it is. Two rules that cross keep the order of the template: where they meet, the later is across the earlier, so the line of
/// the earlier is before it, and the earlier is under the later, so the line of the later is after it; if both lines are between the same two
/// elements, the one whose last piece with something under it comes first is drawn first.
/// </para>
/// <para>
/// A page with no vertical line costs a look at its elements. Otherwise the cost is that of its pieces and, for those in a chain, of the
/// elements of their own sections for each piece.
/// </para>
/// </remarks>
internal sealed class VerticalRuns
{
    private static readonly VerticalRuns None = new([], []);

    // The pieces that are in a run of two or more draw nothing where they are: their section and their place in it.
    private readonly HashSet<long> _absorbed;

    // The lines of the runs, by the element that they are drawn before: the place in the page of the element, and for the end of a section, of the
    // place after its last element. Each list is in the order in which its lines are drawn.
    private readonly Dictionary<long, List<RunLine>> _lines;

    private VerticalRuns(HashSet<long> absorbed, Dictionary<long, List<RunLine>> lines)
    {
        _absorbed = absorbed;
        _lines = lines;
    }

    /// <summary>Whether a vertical line is a piece of a run of two or more, and so draws nothing where it is.</summary>
    /// <param name="section">The place of the section in the sections of the page.</param>
    /// <param name="element">The place of the line in its section.</param>
    /// <returns><see langword="true"/> for a piece of a run of two pieces or more.</returns>
    internal bool Absorbs(int section, int element) => _absorbed.Count > 0 && _absorbed.Contains(Key(section, element));

    /// <summary>The lines of the runs that are drawn before an element of a page.</summary>
    /// <param name="section">The place of the section in the sections of the page.</param>
    /// <param name="element">The place of the element in its section; the number of the elements of the section for the end of the section.</param>
    /// <returns>The lines, in the order in which they are drawn; <see langword="null"/> for most of the places.</returns>
    internal List<RunLine>? Before(int section, int element) =>
        _lines.Count > 0 && _lines.TryGetValue(Key(section, element), out var lines) ? lines : null;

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
        var absorbed = new HashSet<long>();
        var lines = new Dictionary<long, List<RunLine>>();
        var paints = new SectionPaint?[sections.Count];
        for (var head = 0; head < pieces.Count; head++)
        {
            if (chains.Previous[head] < 0 && chains.Next[head] >= 0)
            {
                Cut(head, pieces, chains, sections, paints, absorbed, lines);
            }
        }

        return absorbed.Count == 0 ? None : new VerticalRuns(absorbed, lines);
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

    // What the pieces of a run say about the place of its line, as places in the page (see Key). The place of the line is a place between two
    // elements, named by the element that comes after it.
    private struct Run
    {
        public int First;
        public int Last;
        public int Count;
        public long Anchor; // the place of the last piece that has something under it, or of the first piece if none has
        public long Across = long.MaxValue; // the first element that is across a piece and after it
        public long BesideFirst = long.MaxValue; // the first element that is beside a piece and after it
        public long BesideLast = -1; // the last element that is beside a piece and after it

        public Run()
        {
        }

        // The place of the line, or -1 if the pieces have none: before all that is beside, if that is before what is across, and else after it.
        public readonly long Place()
        {
            if (Anchor <= Across && Anchor <= BesideFirst)
            {
                return Anchor;
            }

            var after = Math.Max(Anchor, BesideLast + 1);
            return BesideLast >= 0 && after <= Across ? after : -1;
        }
    }

    // Cuts one chain, from its first piece down, into runs, and puts the runs of two pieces or more in the lines.
    private static void Cut(
        int head,
        List<LinePiece> pieces,
        LineChains chains,
        IReadOnlyList<PageSection> sections,
        SectionPaint?[] paints,
        HashSet<long> absorbed,
        Dictionary<long, List<RunLine>> lines)
    {
        var run = new Run { First = head };
        for (var at = head; at >= 0; at = chains.Next[at])
        {
            var piece = pieces[at];
            paints[piece.Section] ??= new SectionPaint(sections[piece.Section]);
            var facts = paints[piece.Section]!.Of(piece.Element, piece.Left, piece.Thickness, piece.Color, piece.Top, piece.Bottom);
            if (run.Count == 0)
            {
                run = Begin(at, piece, facts);
                continue;
            }

            var next = Add(run, at, piece, facts);
            if (next.Place() < 0)
            {
                Close(run, pieces, chains, absorbed, lines);
                next = Begin(at, piece, facts);
            }

            run = next;
        }

        Close(run, pieces, chains, absorbed, lines);
    }

    private static Run Begin(int at, LinePiece piece, PieceFacts facts) => Add(new Run { First = at }, at, piece, facts);

    private static Run Add(Run run, int at, LinePiece piece, PieceFacts facts)
    {
        var anchor = Key(piece.Section, piece.Element);
        run.Anchor = run.Count == 0 || facts.LastUnder >= 0 ? anchor : run.Anchor;
        run.Across = Math.Min(run.Across, facts.FirstAcross == int.MaxValue ? long.MaxValue : Key(piece.Section, facts.FirstAcross));
        if (facts.LastBeside >= 0)
        {
            run.BesideFirst = Math.Min(run.BesideFirst, Key(piece.Section, facts.FirstBeside));
            run.BesideLast = Math.Max(run.BesideLast, Key(piece.Section, facts.LastBeside));
        }

        run.Last = at;
        run.Count++;
        return run;
    }

    // Puts a run in the lines, and its pieces in the absorbed. A run of one piece is drawn where it is.
    private static void Close(
        Run run,
        List<LinePiece> pieces,
        LineChains chains,
        HashSet<long> absorbed,
        Dictionary<long, List<RunLine>> lines)
    {
        if (run.Count < 2)
        {
            return;
        }

        var first = pieces[run.First];
        var line = new RunLine(first.Left, first.Thickness, first.Color, first.Top, pieces[run.Last].Bottom, run.Anchor);
        var place = run.Place();
        if (!lines.TryGetValue(place, out var here))
        {
            lines[place] = here = [];
        }

        // Of two lines between the same elements, the one that has less under it is drawn first: if two rules cross, the one that is under the
        // other has the last piece with something under it before that of the other.
        var at = here.FindIndex(other => other.Rank > line.Rank);
        here.Insert(at < 0 ? here.Count : at, line);
        var piece = run.First;
        for (var n = 0; n < run.Count; n++, piece = chains.Next[piece])
        {
            absorbed.Add(Key(pieces[piece].Section, pieces[piece].Element));
        }
    }
}
