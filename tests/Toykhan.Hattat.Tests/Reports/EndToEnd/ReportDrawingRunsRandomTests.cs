using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Random pages against a reference that is written on its own. The reference works out, from the template and from how much the text at the top of a
/// section grows, where each element of the page is printed and what it paints; links the vertical lines into chains by looking at every pair; looks
/// for a carrier of each run by trying every piece of it; and says what the page draws, in order. The page is compared with that, and the order that
/// the reference gives is held to the meaning of the template: for every piece and every element of its section that paints some of its area, which
/// of the two is on top is what the template says. It does not use the code of the renderer.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // A section that has a text at the top that grows by 20 pt: what is under it (at 20 pt or lower) slides by that, and the bottom of what stretches
    // goes down by it. Everything is on a grid of half a point, with a few lengths a unit off it, so every sum is exact.
    private const double RandomGrowth = 20;
    private const double RandomContent = 802;

    // The grey is written out here, and not taken from the field that has it, so that the order in which the static fields of the files of this class
    // are made does not matter.
    private static readonly Color[] RuleColors =
    [
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#000000"),
        Color.FromHex("#FF0000"),
        Color.FromHex("#B0B0B080"),
        Color.FromHex("#B0B0B0FE"),
    ];

    private static readonly Color[] RandomPaints =
    [
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#000000"),
        Color.FromHex("#FF0000"),
        Color.FromHex("#B0B0B080"),
        Color.FromHex("#B0B0B000"),
        Color.Transparent,
    ];

    private static T Pick<T>(Random random, IReadOnlyList<T> values) => values[random.Next(values.Count)];

    private static LineElement RandomRule(Random random, double length, double y, bool stretch) =>
        Rule(length, Pick(random, new[] { 10.0, 12.0, 30.0 }), Pick(random, new[] { 2.0, 4.0 }), Pick(random, RuleColors), y, stretch);

    // The elements of a random section: rules that run the height of the section (and a unit more or less, or from a unit down) so that they go on
    // from one section to the next, rules of other lengths, and what paints or does not, in a random order.
    //
    // A designed section is a rule of the height of the section with, or without, something that lies under it and something that lies over it, and
    // little else: the pages of those have long chains that are cut at many places.
    private static List<ReportElement> RandomSectionElements(Random random, double height, bool growing, bool designed)
    {
        var elements = new List<ReportElement>();
        var count = designed ? random.Next(0, 3) : random.Next(2, 9);
        if (designed)
        {
            elements.Add(Rule(height, 10, 4, PaleGrey, 0, growing));
        }

        for (var i = 0; i < count; i++)
        {
            switch (random.Next(14))
            {
                case 0 or 1 or 2 or 3:
                    var offset = Pick(random, new[] { 0.0, 0, 0, 0, 0, -Unit, Unit, -2 * Unit });
                    var down = random.Next(8) == 0 ? Unit : 0;
                    elements.Add(RandomRule(random, height + offset - down, down, growing && random.Next(5) > 0));
                    break;
                case 4:
                    elements.Add(RandomRule(random, Math.Min(height, Pick(random, new[] { 5.0, 10, 20, 30, 40 })), 0, random.Next(2) == 0));
                    break;
                case 5:
                    var length = Math.Min(height, Pick(random, new[] { 5.0, 10, 20 }));
                    elements.Add(RandomRule(random, length, height - length, random.Next(2) == 0));
                    break;
                case 6 or 7:
                    var thickness = Pick(random, new[] { 1.0, 2.0 });
                    var barTop = Pick(random, new[] { 0.0, 1, 5, 10, 21, 40, 55, 58, 59 });
                    elements.Add(Bar(
                        barTop + thickness <= height ? barTop : 0,
                        thickness,
                        Pick(random, new[] { 0.0, 5, 8, 9, 14, 16 }),
                        Pick(random, new[] { 5.0, 10, 30, 100 }),
                        Pick(random, RandomPaints)));
                    break;
                case 8:
                    var top = Math.Min(Pick(random, new[] { 0.0, 10, 20, 40, 50, 55 }), height - 2);
                    elements.Add(Frame(
                        Pick(random, new[] { 0.0, 8, 12 }),
                        top,
                        Pick(random, new[] { 4.0, 6, 30, 100 }),
                        Math.Min(Pick(random, new[] { 2.0, 5, 10 }), height - top),
                        Pick(random, RandomPaints),
                        Pick(random, new[] { 0.0, 1, 2, 3 }),
                        random.Next(2) == 0 ? Pick(random, RandomPaints) : null) with { StretchToSection = random.Next(3) == 0 });
                    break;
                case 9:
                    var textTop = Math.Min(Pick(random, new[] { 0.0, 10, 20, 30, 48 }), height - 12);
                    elements.Add(Label("A", x: Pick(random, new[] { 0.0, 9, 16 }), y: textTop, width: 40) with
                    {
                        Background = random.Next(4) == 0 ? Color.Transparent : Pick(random, RandomPaints),
                    });
                    break;
                case 11 or 12 or 13:
                    // Letters only: a text with no background that crosses the rules of the section.
                    elements.Add(Label(
                        "A",
                        x: Pick(random, new[] { 0.0, 5, 9, 13 }),
                        y: Math.Min(Pick(random, new[] { 0.0, 10, 20 }), height - 12),
                        width: 40));
                    break;
                default:
                    elements.Add(Picture(
                        Pick(random, new[] { 0.0, 9 }),
                        Math.Min(Pick(random, new[] { 0.0, 10, 30, 50 }), height - 10),
                        Pick(random, new[] { 5.0, 30 }),
                        Pick(random, new[] { 3.0, 10 }),
                        random.Next(3) == 0 ? "q" : "p"));
                    break;
            }
        }

        if (designed && random.Next(4) == 0)
        {
            // Letters before the rules, which the rule lies over in the template (the rules of a designed section are first, otherwise).
            elements.Insert(
                0,
                Label("A", x: Pick(random, new[] { 0.0, 5, 9, 13 }), y: Math.Min(Pick(random, new[] { 0.0, 10, 20 }), height - 12), width: 40));
        }

        if (growing)
        {
            // The growing text may be anywhere in the order of the template.
            elements.Insert(random.Next(elements.Count + 1), Label("A\nB\nC\nD", x: 60, y: 0, width: 100, height: 20) with { CanGrow = true });
        }

        // What lies under the rules of the section (before them) and what lies over them (after them): a black line across the section, or a fill.
        var cover = designed ? 5 : 3;
        if (random.Next(10) < cover)
        {
            elements.Insert(0, RandomCover(random, height));
        }

        if (random.Next(10) < cover)
        {
            elements.Add(RandomCover(random, height));
        }

        return elements;
    }

    private static ReportElement RandomCover(Random random, double height) => random.Next(2) == 0
        ? Bar(Pick(random, new[] { 0.0, 5, 10 }), 2, 0, 100, Pick(random, new[] { Color.FromHex("#000000"), Color.FromHex("#FF0000") }))
        : Frame(0, 0, 100, Math.Min(height, 30), Color.Transparent, 0, Color.FromHex("#FFFF00"));

    // ---- the reference ----------------------------------------------------------------------------------------------------------------

    // An element of the page as it is printed: its place in the list of the page (which is the order of drawing), the section that it is in and its
    // place there, the sides of its box in units from the top left of the content area, and the areas that it paints.
    private sealed record Printed(
        int At,
        int Section,
        int Index,
        ReportElement Element,
        long Left,
        long Right,
        long Top,
        long Bottom,
        List<RefArea> Areas,
        RefArea? Letters);

    private readonly record struct RefArea(long Left, long Right, long Top, long Bottom, Color Color);

    private sealed record RandomSectionPlan(ReportSectionKind Kind, double Height, bool Growing, IReadOnlyList<ReportElement> Elements);

    private static long Growth(bool growing) => growing ? U(RandomGrowth) : 0;

    // Where an element is printed in a section whose top is given: it slides by the growth if its design top is at the bottom of the text that
    // grows or lower, and its bottom edge goes with it, or goes down by the growth of the section if it stretches.
    private static Printed PrintedAt(int at, int section, int index, ReportElement element, long sectionTop, bool growing)
    {
        long left, width, height;
        var stretch = false;
        switch (element)
        {
            case LineElement { Orientation: LineOrientation.Vertical } rule:
                (left, width, height, stretch) = (U(rule.X.Points), U(rule.Thickness.Points), U(rule.Length.Points), rule.StretchToSection);
                break;
            case LineElement bar:
                (left, width, height) = (U(bar.X.Points), U(bar.Length.Points), U(bar.Thickness.Points));
                break;
            case RectangleElement frame:
                (left, width, height, stretch) = (U(frame.X.Points), U(frame.Width.Points), U(frame.Height.Points), frame.StretchToSection);
                break;
            case ImageElement picture:
                (left, width, height) = (U(picture.X.Points), Math.Max(1, U(picture.Width.Points)), Math.Max(1, U(picture.Height.Points)));
                break;
            case ReportTextElement text:
                (left, width, height) = (U(text.X.Points), U(text.Width.Points), U(text.Height.Points));
                break;
            default:
                throw new InvalidOperationException("An element that the random sections do not make.");
        }

        var y = U(element.Y.Points);
        var growth = Growth(growing);
        var shift = growing && y >= U(RandomGrowth) ? growth : 0;
        var top = sectionTop + y + shift;
        var bottom = sectionTop + y + height + (stretch ? growth : shift);
        // The box of a text, as high as it has become if it grows, is where its letters are (a text that has a background paints too).
        RefArea? letters = element is ReportTextElement text2 && width > 0 && height > 0
            ? new RefArea(left, left + width, top, bottom + (text2.CanGrow ? growth : 0), Color.Transparent)
            : null;
        return new Printed(at, section, index, element, left, left + width, top, bottom, AreasOf(element, left, left + width, top, bottom), letters);
    }

    // What an element paints, as areas: the box of a line of either direction, a fill, an outline as its four bands inside the edge (which is the
    // whole box when the bands meet), the box of a text that has a background, and the box of a picture that is drawn.
    private static List<RefArea> AreasOf(ReportElement element, long left, long right, long top, long bottom)
    {
        var areas = new List<RefArea>();
        switch (element)
        {
            case LineElement { Color.Alpha: > 0 } line:
                areas.Add(new RefArea(left, right, top, bottom, line.Color));
                break;
            case RectangleElement frame:
                if (frame.Fill.Alpha > 0)
                {
                    areas.Add(new RefArea(left, right, top, bottom, frame.Fill));
                }

                var stroke = U(frame.StrokeWidth.Points);
                if (frame.Stroke.Alpha > 0 && stroke > 0)
                {
                    if (right - left > 2 * stroke && bottom - top > 2 * stroke)
                    {
                        areas.Add(new RefArea(left, right, top, top + stroke, frame.Stroke));
                        areas.Add(new RefArea(left, right, bottom - stroke, bottom, frame.Stroke));
                        areas.Add(new RefArea(left, left + stroke, top, bottom, frame.Stroke));
                        areas.Add(new RefArea(right - stroke, right, top, bottom, frame.Stroke));
                    }
                    else
                    {
                        areas.Add(new RefArea(left, right, top, bottom, frame.Stroke));
                    }
                }

                break;
            case ReportTextElement { Background.Alpha: > 0 } text:
                areas.Add(new RefArea(left, right, top, bottom, text.Background));
                break;
            case ImageElement { Key: "p" }:
                areas.Add(new RefArea(left, right, top, bottom, Color.Transparent));
                break;
        }

        return areas;
    }

    private static bool IsPiece(Printed element) =>
        element.Element is LineElement { Orientation: LineOrientation.Vertical, Color.Alpha: 255 } && element.Bottom > element.Top;

    // Whether an element paints some of the area of a piece: a common height above 0 and, across, a common width above 0 once the piece is a point
    // wider on each side (the pixel that a side edge is in is the one beside it as well); and not paint that is opaque and of the color of the piece.
    private static bool PaintsOn(Printed piece, Printed other)
    {
        var line = (LineElement)piece.Element;
        foreach (var area in other.Areas)
        {
            if (area.Color.Alpha == 255 && area.Color.Equals(line.Color))
            {
                continue;
            }

            var across = Math.Min(piece.Right + ReportUnits.PerPoint, area.Right) > Math.Max(piece.Left - ReportUnits.PerPoint, area.Left);
            var along = Math.Min(piece.Bottom, area.Bottom) > Math.Max(piece.Top, area.Top);
            if (across && along)
            {
                return true;
            }
        }

        return false;
    }

    // Whether the letters of an element are under or over a piece: the box of a text and the piece have a common area above 0.
    private static bool LettersOn(Printed piece, Printed other) =>
        other.Letters is { } box
        && Math.Min(piece.Right, box.Right) > Math.Max(piece.Left, box.Left)
        && Math.Min(piece.Bottom, box.Bottom) > Math.Max(piece.Top, box.Top);

    // What an element draws, if it draws anything that a display list has (the glyphs of a text are one op, put after its background, by the caller).
    private static Op? DrawnKind(ReportElement element) => element switch
    {
        LineElement { Color.Alpha: 0 } => null,
        LineElement { Orientation: LineOrientation.Vertical } => Op.Line,
        LineElement => Op.Bar,
        ImageElement { Key: "p" } => Op.Picture,
        RectangleElement { Fill.Alpha: 0 } frame when frame.Stroke.Alpha == 0 || frame.StrokeWidth.Points <= 0 => null,
        RectangleElement => Op.Fill,
        ReportTextElement { Background.Alpha: > 0 } => Op.Fill,
        _ => null,
    };

    // A random page: which sections it has, and how many rows. The page is as high as the content area is, and everything fits on it; one page in
    // two with a footer has a report header that is as high as makes the rows end exactly where the footer begins.
    private static (List<RandomSectionPlan> Plan, int Rows) RandomPage(Random random)
    {
        var plan = new List<RandomSectionPlan>();
        var designed = random.Next(2) == 0;
        var detail = Pick(random, new[] { 40.0, 50, 60, 80, 100 });
        var pageHeader = random.Next(4) == 0 ? 0 : Pick(random, new[] { 20.0, 30, 40, 60 });
        var pageFooter = random.Next(4) == 0 ? 0 : Pick(random, new[] { 20.0, 30, 40, 60 });
        var rowGrowing = random.Next(5) > 0;
        var rows = random.Next(1, 5);
        var reportHeader = random.Next(4) == 0 ? 0 : Pick(random, new[] { 20.0, 30, 40, 60 });
        var headerGrowing = random.Next(5) > 0;
        if (pageFooter > 0 && random.Next(2) == 0)
        {
            var row = detail + (rowGrowing ? RandomGrowth : 0);
            var room = RandomContent - pageFooter - pageHeader - (headerGrowing ? RandomGrowth : 0) - 20;
            rows = (int)(room / row);
            reportHeader = RandomContent - pageFooter - pageHeader - (rows * row) - (headerGrowing ? RandomGrowth : 0);
        }

        if (reportHeader > 0)
        {
            var elements = RandomSectionElements(random, reportHeader, headerGrowing, designed);
            plan.Add(new RandomSectionPlan(ReportSectionKind.ReportHeader, reportHeader, headerGrowing, elements));
        }

        if (pageHeader > 0)
        {
            var elements = RandomSectionElements(random, pageHeader, false, designed);
            plan.Add(new RandomSectionPlan(ReportSectionKind.PageHeader, pageHeader, false, elements));
        }

        plan.Add(new RandomSectionPlan(ReportSectionKind.Detail, detail, rowGrowing, RandomSectionElements(random, detail, rowGrowing, designed)));
        if (pageFooter > 0)
        {
            var elements = RandomSectionElements(random, pageFooter, false, designed);
            plan.Add(new RandomSectionPlan(ReportSectionKind.PageFooter, pageFooter, false, elements));
        }

        return (plan, rows);
    }

    // The elements of a page in the order of drawing, as they are printed, and the number of the section that is the page footer (or -1).
    private static (List<Printed> Elements, int Footer) PrintedPage(List<RandomSectionPlan> plan, int rows)
    {
        var elements = new List<Printed>();
        var section = 0;
        var top = 0L;
        foreach (var kind in new[] { ReportSectionKind.ReportHeader, ReportSectionKind.PageHeader, ReportSectionKind.Detail })
        {
            if (plan.FirstOrDefault(p => p.Kind == kind) is not { } one)
            {
                continue;
            }

            for (var row = 0; row < (kind == ReportSectionKind.Detail ? rows : 1); row++)
            {
                for (var i = 0; i < one.Elements.Count; i++)
                {
                    elements.Add(PrintedAt(elements.Count, section, i, one.Elements[i], top, one.Growing));
                }

                top += U(one.Height) + Growth(one.Growing);
                section++;
            }
        }

        if (plan.FirstOrDefault(p => p.Kind == ReportSectionKind.PageFooter) is not { } footer)
        {
            return (elements, -1);
        }

        var footerTop = U(RandomContent) - U(footer.Height);
        for (var i = 0; i < footer.Elements.Count; i++)
        {
            elements.Add(PrintedAt(elements.Count, section, i, footer.Elements[i], footerTop, false));
        }

        return (elements, section);
    }

    private sealed record Reference(
        List<Op> Drew,
        List<(int, int, int, int, int, Color)> Verticals,
        int[] OpOf,
        List<(Printed Piece, Printed Other)> Meetings);

    private sealed class RandomCounts
    {
        public int Pages { get; set; }

        public int Links { get; set; }

        public int Unit { get; set; }

        public int Ambiguous { get; set; }

        public int Runs { get; set; }

        public int Cut { get; set; }

        public int MiddleCarriers { get; set; }

        public int Meetings { get; set; }

        public int FooterRuns { get; set; }

        public int LettersKept { get; set; }

        public int LettersNotKept { get; set; }
    }

    // What the page draws, by the rule alone: the chains of pieces are found by looking at every pair, the runs are cut by trying every piece of them
    // as the carrier (the first that holds), and the elements are put in the order of drawing, with the one line where its carrier is.
    private static Reference Reason(List<Printed> page, int footer, RandomCounts counts)
    {
        var pieces = Enumerable.Range(0, page.Count).Where(i => IsPiece(page[i])).ToList();
        var next = pieces.ToDictionary(i => i, _ => -1);
        var previous = pieces.ToDictionary(i => i, _ => -1);
        foreach (var b in pieces)
        {
            var below = (LineElement)page[b].Element;
            var found = -1;
            var candidates = 0;
            foreach (var a in pieces.TakeWhile(a => a < b))
            {
                var above = (LineElement)page[a].Element;
                var same = page[a].Left == page[b].Left && page[a].Right == page[b].Right && above.Color.Equals(below.Color);
                var meets = page[b].Top == page[a].Bottom || page[b].Top == page[a].Bottom + 1;
                if (next[a] == -1 && same && meets)
                {
                    candidates++;
                    found = found < 0 ? a : found;
                }
            }

            if (found >= 0)
            {
                next[found] = b;
                previous[b] = found;
                counts.Links++;
                counts.Unit += page[b].Top == page[found].Bottom + 1 ? 1 : 0;
                counts.Ambiguous += candidates > 1 ? 1 : 0;
            }
        }

        var carrierOf = new Dictionary<int, int>();
        var spans = new Dictionary<int, (long Top, long Bottom)>();
        foreach (var head in pieces.Where(i => previous[i] == -1 && next[i] != -1))
        {
            var chain = new List<int>();
            for (var at = head; at != -1; at = next[at])
            {
                chain.Add(at);
            }

            var over = chain.Select(i => page.Any(o => o.Section == page[i].Section && o.Index > page[i].Index && PaintsOn(page[i], o))).ToList();
            var under = chain.Select(i => page.Any(o => o.Section == page[i].Section && o.Index < page[i].Index && PaintsOn(page[i], o))).ToList();

            var lettersOver = chain
                .Select(i => page.Any(o => o.Section == page[i].Section && o.Index > page[i].Index && LettersOn(page[i], o)))
                .ToList();
            var lettersUnder = chain
                .Select(i => page.Any(o => o.Section == page[i].Section && o.Index < page[i].Index && LettersOn(page[i], o)))
                .ToList();

            // The first piece of a stretch of the chain that nothing over is before and nothing under is after, or -1. With letters, the first
            // of those that also has no letters over before it and no letters under after it, if there is one.
            int Carrier(int first, int last, bool letters)
            {
                for (var c = first; c <= last; c++)
                {
                    if (!Enumerable.Range(first, c - first).Any(j => over[j] || (letters && lettersOver[j]))
                        && !Enumerable.Range(c + 1, last - c).Any(j => under[j] || (letters && lettersUnder[j])))
                    {
                        return c;
                    }
                }

                return -1;
            }

            var start = 0;
            while (start < chain.Count)
            {
                var end = start;
                while (end + 1 < chain.Count && Carrier(start, end + 1, false) >= 0)
                {
                    end++;
                }

                if (end > start)
                {
                    var carrier = Carrier(start, end, true);
                    if (carrier < 0)
                    {
                        carrier = Carrier(start, end, false);
                        counts.LettersNotKept++;
                    }
                    else if (carrier != Carrier(start, end, false))
                    {
                        counts.LettersKept++;
                    }

                    for (var i = start; i <= end; i++)
                    {
                        carrierOf[chain[i]] = chain[carrier];
                    }

                    spans[chain[carrier]] = (page[chain[start]].Top, page[chain[end]].Bottom);
                    counts.Runs++;
                    counts.MiddleCarriers += carrier > start && carrier < end ? 1 : 0;
                    counts.Cut += end + 1 < chain.Count || start > 0 ? 1 : 0;
                    counts.FooterRuns += page[chain[end]].Section == footer ? 1 : 0;
                }

                start = end + 1;
            }
        }

        var drew = new List<Op>();
        var verticals = new List<(int, int, int, int, int, Color)>();
        var opOf = Enumerable.Repeat(-1, page.Count).ToArray();
        for (var i = 0; i < page.Count; i++)
        {
            if (page[i].Element is ReportTextElement)
            {
                // The background, if it has one, and then the glyphs: the whole text is one op to the page, whatever its lines are.
                opOf[i] = drew.Count;
                if (DrawnKind(page[i].Element) is { } background)
                {
                    drew.Add(background);
                }

                drew.Add(Op.Text);
                continue;
            }

            if (DrawnKind(page[i].Element) is not { } kind || (carrierOf.TryGetValue(i, out var carrierPiece) && carrierPiece != i))
            {
                continue; // nothing is drawn, or the line is drawn by the carrier of its run
            }

            opOf[i] = drew.Count;
            drew.Add(kind);
            if (kind == Op.Line)
            {
                var (top, bottom) = spans.TryGetValue(i, out var span) ? span : (page[i].Top, page[i].Bottom);
                var centre = page[i].Left + ((page[i].Right - page[i].Left) / 2);
                verticals.Add((
                    Margin + At(centre),
                    Margin + At(top),
                    Margin + At(centre),
                    Margin + At(bottom),
                    At(page[i].Right - page[i].Left),
                    ((LineElement)page[i].Element).Color));
            }
        }

        // What a line that is in a run is drawn by is the line of its carrier, and where that is in the order of drawing is where the piece is.
        foreach (var (absorbed, carrier) in carrierOf)
        {
            opOf[absorbed] = opOf[carrier];
        }

        var meetings = new List<(Printed, Printed)>();
        foreach (var piece in pieces)
        {
            foreach (var other in page.Where(o => o.Section == page[piece].Section && o.Index != page[piece].Index && PaintsOn(page[piece], o)))
            {
                meetings.Add((page[piece], other));
            }
        }

        return new Reference(drew, verticals, opOf, meetings);
    }

    // The ops of a page with the glyphs of texts that follow one another as one: how many runs a text is drawn in is not what is looked at.
    private static List<Op> Collapsed(IEnumerable<Op> ops)
    {
        var collapsed = new List<Op>();
        foreach (var op in ops)
        {
            if (op != Op.Text || collapsed.Count == 0 || collapsed[^1] != Op.Text)
            {
                collapsed.Add(op);
            }
        }

        return collapsed;
    }

    [Fact]
    public void Random_pages_draw_the_pieces_of_a_rule_as_the_rule_says_and_keep_what_each_piece_is_over_and_under()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var random = new Random(17122026);
        var counts = new RandomCounts();
        var mismatches = new List<string>();
        while (counts.Pages < 3_000)
        {
            var (plan, rows) = RandomPage(random);
            var template = WholePage(plan.Select(p => Section(p.Kind, p.Height, p.Elements.ToArray())).ToArray());
            var result = Render(fonts, template, Rows(rows), options => options with { Images = key => key == "p" ? image : null });
            counts.Pages++;
            var (elements, footer) = PrintedPage(plan, rows);
            var reference = Reason(elements, footer, counts);
            reference = reference with { Drew = Collapsed(reference.Drew) };

            var kinds = Collapsed(Ops(result));
            var verticals = Drawn.Lines(Drawn.Lists(result)[0])
                .Where(line => line.X1Fixed == line.X2Fixed)
                .Select(line => (line.X1Fixed, line.Y1Fixed, line.X2Fixed, line.Y2Fixed, line.ThicknessFixed, line.Color))
                .ToList();
            if (!kinds.SequenceEqual(reference.Drew))
            {
                mismatches.Add(
                    $"page {counts.Pages}: the page draws {string.Join(' ', kinds)} and the reference has {string.Join(' ', reference.Drew)}");
            }
            else if (!verticals.SequenceEqual(reference.Verticals))
            {
                mismatches.Add(
                    $"page {counts.Pages}: the lines are {string.Join(' ', verticals)} and reference has {string.Join(' ', reference.Verticals)}");
            }

            // The meaning: for each piece and each element that paints some of it, the one that comes later in the template is on top.
            foreach (var (piece, other) in reference.Meetings)
            {
                counts.Meetings++;
                var pieceAt = reference.OpOf[piece.At];
                var otherAt = reference.OpOf[other.At];
                if (pieceAt < 0 || otherAt < 0 || (pieceAt < otherAt) != (piece.Index < other.Index))
                {
                    mismatches.Add(
                        $"page {counts.Pages}: section {piece.Section}, elements {piece.Index} and {other.Index} are not in template order");
                }
            }
        }

        Assert.Empty(mismatches.Take(5));

        // The pages must have the cases that the rule is about, many times each, or a page that agrees with the reference says little.
        var thin = new List<string>();
        void Need(int found, int least, string what)
        {
            if (found <= least)
            {
                thin.Add($"{found} {what} (more than {least} are needed)");
            }
        }

        Need(counts.Links, 3_000, "links from one piece to the next");
        Need(counts.Unit, 100, "links that are a unit apart");
        Need(counts.Ambiguous, 100, "links with more than one piece to go on from");
        Need(counts.Runs, 2_000, "runs of two pieces or more");
        Need(counts.Cut, 300, "runs that are not the whole of their chain");
        Need(counts.MiddleCarriers, 50, "runs whose carrier is in the middle");
        Need(counts.Meetings, 5_000, "pieces and paint that meet");
        Need(counts.FooterRuns, 100, "runs that end in the page footer");
        Need(counts.LettersKept, 100, "runs whose carrier is where the letters of the texts are kept");
        Need(counts.LettersNotKept, 100, "runs where no place keeps the letters of the texts");
        Assert.Empty(thin);
    }
}
