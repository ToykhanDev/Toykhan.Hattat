using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Random pages against two things. The first is a reference that is written on its own: it works out, from the template and from how much the
/// text at the top of a section grows, where each element of the page is printed and what it paints; links the vertical lines into chains by
/// looking at every pair; says for each run of a chain, by looking at every element of the sections of its pieces, whether a place is left for
/// its line; and says what the page draws, in order. The page is compared with that, and the order that the reference gives is held to the
/// meaning of the template: for every piece and every element of its section that is under it or across it, which of the two is on top is what
/// the template says. The second is the same report with no vertical line that can join (each is one level short of opaque): every element that
/// is not a vertical line is where it is there, and nothing else moves. It does not use the code of the renderer.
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
        Rule(length, Pick(random, new[] { 10.0, 12.0, 30.0 }), Pick(random, new[] { 2.0, 4.0, 6.0 }), Pick(random, RuleColors), y, stretch);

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
            switch (random.Next(23))
            {
                case 0 or 1 or 2 or 3 or 21:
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
                case 14 or 15 or 16 or 17:
                    // A cell that ends where a rule begins, or begins where it ends, or is a point or less from it: beside the rule.
                    var cellLeft = Pick(random, new[] { 0.0, 0, 14, 14, 16, 32, 34 });
                    var cellWidth = cellLeft == 0 ? Pick(random, new[] { 10.0, 12, 30, 9.5 }) : Pick(random, new[] { 20.0, 60 });
                    var cellFill = Color.FromHex(random.Next(5) == 0 ? "#FF0000" : "#FFFF00");
                    elements.Add(Frame(cellLeft, 0, cellWidth, height, Color.Transparent, 0, cellFill));
                    break;
                case 9:
                    var textTop = Math.Min(Pick(random, new[] { 0.0, 10, 20, 30, 48 }), height - 12);
                    elements.Add(Label("A", x: Pick(random, new[] { 0.0, 9, 16 }), y: textTop, width: 40) with
                    {
                        Background = random.Next(4) == 0 ? Color.Transparent : Pick(random, RandomPaints),
                    });
                    break;
                case 11 or 12 or 13:
                    // Letters only: a text with no background that crosses the rules of the section, short or long, from a place that is not on a
                    // grid of 1/64 pt.
                    var words = Pick(random, new[] { "A", "A", "AAAA", "Shelf of the long name" });
                    elements.Add(Label(
                        words,
                        x: Pick(random, new[] { 0.0, 5, 9, 13, 9.3, 13.17, 4.61, 20.7 }),
                        y: Math.Min(Pick(random, new[] { 0.0, 10, 20 }), height - 12),
                        width: words.Length > 5 ? 140 : 40));
                    break;
                case 22:
                    // A narrow letter (less than a point wide, as the paint takes it) centred in a box that is as wide as a rule: wholly inside it.
                    elements.Add(Label(
                        Pick(random, new[] { "l", ".", "-" }),
                        x: Pick(random, new[] { 10.0, 12, 30 }),
                        y: Math.Min(Pick(random, new[] { 0.0, 10, 20 }), height - 12),
                        width: Pick(random, new[] { 2.0, 4, 6 })) with
                    {
                        Align = TextAlign.Center,
                        Style = BookshopOrder.Style(6),
                    });
                    break;
                case 18:
                    // Something thin that lies wholly inside a rule: a fill of half a point, a point or two across, as high as the section or less.
                    var thinLeft = Pick(random, new[] { 10.5, 11, 12, 12.5, 13 });
                    elements.Add(Frame(
                        thinLeft,
                        Pick(random, new[] { 0.0, 0, 10 }),
                        Pick(random, new[] { 0.5, 1, 1, 2 }),
                        Math.Min(height - 10, Pick(random, new[] { 20.0, 100 })),
                        Color.Transparent,
                        0,
                        Pick(random, RandomPaints)));
                    break;
                case 19 or 20:
                    // A short horizontal line wholly inside a rule, or crossing its edge by a little.
                    var shortThickness = Pick(random, new[] { 0.5, 1, 2 });
                    elements.Add(Bar(
                        Math.Min(Pick(random, new[] { 0.0, 5, 10, 21 }), height - shortThickness),
                        shortThickness,
                        Pick(random, new[] { 10.5, 11, 12, 9, 13 }),
                        Pick(random, new[] { 0.5, 1, 2, 3 }),
                        Pick(random, RandomPaints)));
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
    // place there, the sides of its box in units from the top left of the content area, the areas that it paints, and, for a text that has no
    // background, the areas of its letters (read from where the page puts the glyphs, once the page is drawn).
    private sealed record Printed(
        int At,
        int Section,
        int Index,
        ReportElement Element,
        long Left,
        long Right,
        long Top,
        long Bottom,
        List<RefArea> Areas)
    {
        public List<RefArea> Letters { get; } = [];
    }

    // A stroke is a line of either direction or a band of an outline: the paint that a rule must not be drawn over, where it touches it.
    private readonly record struct RefArea(long Left, long Right, long Top, long Bottom, Color Color, bool Stroke = false);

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
        return new Printed(at, section, index, element, left, left + width, top, bottom, AreasOf(element, left, left + width, top, bottom));
    }

    // What an element paints, as areas: the box of a line of either direction, a fill, an outline as its four bands inside the edge, the box of
    // a text that has a background, and the box of a picture that is drawn. The lines and the bands are strokes.
    private static List<RefArea> AreasOf(ReportElement element, long left, long right, long top, long bottom)
    {
        var areas = new List<RefArea>();
        switch (element)
        {
            case LineElement { Color.Alpha: > 0 } line:
                areas.Add(new RefArea(left, right, top, bottom, line.Color, true));
                break;
            case RectangleElement frame:
                if (frame.Fill.Alpha > 0)
                {
                    areas.Add(new RefArea(left, right, top, bottom, frame.Fill));
                }

                var stroke = U(frame.StrokeWidth.Points);
                if (frame.Stroke.Alpha > 0 && stroke > 0)
                {
                    // The outline is inside the box: four bands, each as wide as the outline and no wider than the box.
                    var (down, side) = (Math.Min(stroke, bottom - top), Math.Min(stroke, right - left));
                    areas.Add(new RefArea(left, right, top, top + down, frame.Stroke, true));
                    areas.Add(new RefArea(left, right, bottom - down, bottom, frame.Stroke, true));
                    areas.Add(new RefArea(left, left + side, top, bottom, frame.Stroke, true));
                    areas.Add(new RefArea(right - side, right, top, bottom, frame.Stroke, true));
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

    // The letters of the texts that have no background, from the glyphs of the page as it is drawn when no vertical line joins (the texts are in the
    // order of the page, a line of a text is a run of glyphs, and a run begins at its first letter and goes as far as the sum of its advances): the
    // letters of a line go from half a point in from where the first letter is to half a point in from where the last ends, and from the highest
    // ink of its glyphs to the lowest, as the font gives the bounds of each glyph and the run puts the glyph (the baseline of the line is where
    // the run is drawn). A line whose glyphs have no ink has no letters.
    private static void ReadLetters(List<Printed> page, DisplayList list)
    {
        var runs = list.Items.OfType<GlyphRunItem>().ToList();
        var at = 0;
        foreach (var element in page.Where(e => e.Element is ReportTextElement))
        {
            var text = (StaticTextElement)element.Element;
            for (var line = text.Text.Count(c => c == '\n') + 1; line > 0; line--, at++)
            {
                var run = runs[at];
                if (text.Background.Alpha > 0)
                {
                    continue;
                }

                var advance = 0L;
                for (var glyph = 0; glyph < run.Run.GlyphIds.Length; glyph++)
                {
                    advance += run.Run.AdvancesFixed[glyph];
                }

                var step = ReportUnits.PerPoint / 64;
                var (first, end) = ((run.XFixed - Margin) * step, (run.XFixed + advance - Margin) * step);
                var baseline = (run.BaselineYFixed - Margin) * step;
                if (end - first > ReportUnits.PerPoint && InkOf(run.Run) is { } ink)
                {
                    element.Letters.Add(new RefArea(
                        first + (ReportUnits.PerPoint / 2),
                        end - (ReportUnits.PerPoint / 2),
                        baseline - (ink.Up * step),
                        baseline + (ink.Down * step),
                        Color.Transparent));
                }
            }
        }

        Assert.Equal(runs.Count, at);
    }

    // How far the ink of a run goes above its baseline and below it, each as a whole number of 1/64 pt taken outward (the page counts in them): the
    // bounds of each glyph, as HarfBuzz gives them in the units of the font, are scaled to the size of the run and moved up by the offset that the
    // run gives the glyph. A glyph that has no box (a space) has no ink; a run of such glyphs has none.
    private static (long Up, long Down)? InkOf(GlyphRun run)
    {
        using var lease = run.Face.Acquire();
        var (up, down) = (double.NegativeInfinity, double.NegativeInfinity);
        for (var glyph = 0; glyph < run.GlyphIds.Length; glyph++)
        {
            if (!lease.HbFont.TryGetGlyphExtents(run.GlyphIds[glyph], out var extents) || (extents.Width == 0 && extents.Height == 0))
            {
                continue;
            }

            var perUnit = run.SizePt / (double)run.Face.UnitsPerEm;
            up = Math.Max(up, run.Y[glyph] + (extents.YBearing * perUnit));
            down = Math.Max(down, -run.Y[glyph] - ((extents.YBearing + extents.Height) * perUnit));
        }

        // A thousandth of a step is taken off before the rounding, so that the noise of the double product of the scale and of the float offsets does
        // not widen a bound that is a whole number of steps.
        return double.IsNegativeInfinity(up) ? null : ((long)Math.Ceiling((up * 64) - (1.0 / 1024)), (long)Math.Ceiling((down * 64) - (1.0 / 1024)));
    }

    private static bool IsPiece(Printed element) =>
        element.Element is LineElement { Orientation: LineOrientation.Vertical, Color.Alpha: 255 } && element.Bottom > element.Top;

    private const long RandomReach = ReportUnits.PerPoint;

    // The letters of a line that overlap a piece by no more than this (two steps of the page) are not over it: the page rounds by a step.
    private const long RandomSlack = 2 * ReportUnits.PerPoint / 64;

    // How near an area is to a piece: 0 if it is not (no common height above 0, or no common width once the piece is a point wider on each side), 1
    // if it is beside the piece (it overlaps it by no more than half of its width and a point, a unit more for rounding), 2 if it is across it. A
    // stroke (a line of either direction, or a band of an outline) is across a piece when it overlaps it or is within a point of a side of it, and
    // so is anything that lies wholly inside it.
    private static int NearTo(Printed piece, RefArea area, RandomCounts counts)
    {
        var along = Math.Min(piece.Bottom, area.Bottom) > Math.Max(piece.Top, area.Top);
        var wide = Math.Min(piece.Right + RandomReach, area.Right) > Math.Max(piece.Left - RandomReach, area.Left);
        if (!along || !wide)
        {
            return 0;
        }

        var overlap = Math.Min(piece.Right, area.Right) - Math.Max(piece.Left, area.Left);
        var limit = Math.Min((piece.Right - piece.Left) / 2, RandomReach) + 1;
        var inside = overlap > 1 && area.Left >= piece.Left && area.Right <= piece.Right;
        var stroke = area.Stroke;
        if (overlap <= limit)
        {
            counts.Inside += inside ? 1 : 0;
            counts.ThinLines += stroke && overlap > 1 && !inside ? 1 : 0;
            counts.Touching += stroke && overlap is >= -1 and <= 1 ? 1 : 0;
            counts.Apart += stroke && overlap < -1 ? 1 : 0;
        }

        return stroke || inside || overlap > limit ? 2 : 1;
    }

    // What an element is to a piece: whether it has paint beside or across it, and whether it has letters across it or over it at all.
    private readonly record struct Meeting(bool Beside, bool Across, bool LettersOver, bool LettersAcross);

    private static Meeting MeetingOf(Printed piece, Printed other, RandomCounts counts)
    {
        var line = (LineElement)piece.Element;
        var (beside, across) = (false, false);
        foreach (var area in other.Areas)
        {
            if (area.Color.Alpha == 255 && area.Color.Equals(line.Color))
            {
                continue;
            }

            var near = NearTo(piece, area, counts);
            (beside, across) = (beside || near == 1, across || near == 2);
        }

        var (lettersOver, lettersAcross) = (false, false);
        foreach (var area in other.Letters)
        {
            var overlap = Math.Min(piece.Right, area.Right) - Math.Max(piece.Left, area.Left);
            if (overlap > RandomSlack && Math.Min(piece.Bottom, area.Bottom) > Math.Max(piece.Top, area.Top))
            {
                // Letters that lie wholly inside the piece are across it, however narrow, as paint is.
                var inside = area.Left >= piece.Left && area.Right <= piece.Right;
                var wide = overlap > Math.Min((piece.Right - piece.Left) / 2, RandomReach) + 1;
                counts.LettersInside += inside && !wide ? 1 : 0;
                lettersOver = true;
                lettersAcross |= wide || inside;
            }
        }

        // An element that has an area across the piece is across it, whatever else of it is beside it.
        return new Meeting(beside && !across, across, lettersOver, lettersAcross);
    }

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

    // What the pieces of a run say about the place of its line: the line is drawn before the element that is at the place (the number of the
    // elements of the page for the end of it).
    private sealed record RefRun(List<int> Pieces, int Place, int Rank, long Top, long Bottom, bool After, bool Fallback);

    private enum Side
    {
        Under,
        Across,
        Beside,
    }

    private sealed record Reference(
        List<Op> Drew,
        List<(int, int, int, int, int, Color)> Verticals,
        int[] OpOf,
        int[] OpEnd,
        List<(Printed Piece, Printed Other, Side Side)> Meetings);

    private sealed class RandomCounts
    {
        public int Pages { get; set; }

        public int Links { get; set; }

        public int Unit { get; set; }

        public int Ambiguous { get; set; }

        public int Runs { get; set; }

        public int Cut { get; set; }

        public int AfterAll { get; set; }

        public int Alone { get; set; }

        public int Inside { get; set; }

        public int ThinLines { get; set; }

        public int Touching { get; set; }

        public int Apart { get; set; }

        public int LettersBeside { get; set; }

        public int Meetings { get; set; }

        public int FooterRuns { get; set; }

        public int LettersAcross { get; set; }

        public int Crossing { get; set; }

        public int LettersInside { get; set; }

        public int Moved { get; set; }
    }

    // What the page draws, by the rule alone: the chains of pieces are found by looking at every pair, the runs are cut by asking, of every element
    // of the sections of the pieces of a run, which side of the line it must be on, and the elements are put in the order of drawing with the one
    // line where its place is.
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

        // Which elements of its section are on which side of a piece: under it, across it and after it, beside it and after it.
        var others = pieces.ToDictionary(
            i => i,
            i => page
                .Where(o => o.Section == page[i].Section && o.Index != page[i].Index)
                .Select(o => (Other: o, Meeting: MeetingOf(page[i], o, counts)))
                .ToList());

        // The place of the line of the pieces, or -1: right after the last of what is beside a piece and after it, but not before the place of the
        // last piece that has something under it (of the first if none has), if that is not after what is across a piece and after it. A piece alone
        // that has no such place is drawn where it is.
        int PlaceOf(List<int> run, out int rank, out bool fallback)
        {
            fallback = false;
            var under = run
                .Where(i => others[i].Any(o => o.Other.At < i && (o.Meeting.Beside || o.Meeting.Across || o.Meeting.LettersOver)))
                .ToList();
            var anchor = under.Count > 0 ? under[^1] : run[0];
            rank = anchor;
            var across = run
                .SelectMany(i => others[i].Where(o => o.Other.At > i && (o.Meeting.Across || o.Meeting.LettersAcross)))
                .Select(o => o.Other.At);
            var beside = run
                .SelectMany(i => others[i].Where(o => o.Other.At > i && (o.Meeting.Beside || (o.Meeting.LettersOver && !o.Meeting.LettersAcross))))
                .Select(o => o.Other.At)
                .ToList();
            var high = across.DefaultIfEmpty(int.MaxValue).Min();
            var after = beside.Count > 0 ? Math.Max(anchor, beside.Max() + 1) : anchor;
            if (after <= high)
            {
                return after;
            }

            fallback = run.Count == 1;
            return fallback ? anchor : -1;
        }

        var runs = new List<RefRun>();
        foreach (var head in pieces.Where(i => previous[i] == -1))
        {
            var chain = new List<int>();
            for (var at = head; at != -1; at = next[at])
            {
                chain.Add(at);
            }

            var start = 0;
            while (start < chain.Count)
            {
                var end = start;
                while (end + 1 < chain.Count && PlaceOf(chain.GetRange(start, end + 2 - start), out _, out _) >= 0)
                {
                    end++;
                }

                var members = chain.GetRange(start, end + 1 - start);
                var place = PlaceOf(members, out var rank, out var fallback);
                if (members.Count > 1 || place != members[0])
                {
                    var after = members.Any(i => others[i].Any(o => o.Other.At > i && o.Meeting.Beside))
                        || members.Any(i => others[i].Any(o => o.Other.At > i && o.Meeting.LettersOver && !o.Meeting.LettersAcross));
                    runs.Add(new RefRun(members, place, rank, page[chain[start]].Top, page[chain[end]].Bottom, after, fallback));
                    counts.Runs += members.Count > 1 ? 1 : 0;
                    counts.Alone += members.Count == 1 ? 1 : 0;
                    counts.Cut += end + 1 < chain.Count || start > 0 ? 1 : 0;
                    counts.FooterRuns += page[chain[end]].Section == footer ? 1 : 0;
                    counts.AfterAll += after ? 1 : 0;
                }

                start = end + 1;
            }
        }

        var runOf = new Dictionary<int, RefRun>();
        foreach (var run in runs)
        {
            run.Pieces.ForEach(i => runOf[i] = run);
        }

        var drew = new List<Op>();
        var verticals = new List<(int, int, int, int, int, Color)>();
        var opOf = Enumerable.Repeat(-1, page.Count).ToArray();
        var opEnd = Enumerable.Repeat(-1, page.Count).ToArray();
        for (var i = 0; i <= page.Count; i++)
        {
            foreach (var run in runs.Where(r => r.Place == i).OrderBy(r => r.Rank))
            {
                var first = page[run.Pieces[0]];
                var centre = first.Left + ((first.Right - first.Left) / 2);
                run.Pieces.ForEach(piece => (opOf[piece], opEnd[piece]) = (drew.Count, drew.Count));
                drew.Add(Op.Line);
                verticals.Add((
                    Margin + At(centre),
                    Margin + At(run.Top),
                    Margin + At(centre),
                    Margin + At(run.Bottom),
                    At(first.Right - first.Left),
                    ((LineElement)first.Element).Color));
            }

            if (i == page.Count)
            {
                break;
            }

            if (page[i].Element is ReportTextElement)
            {
                // The background, if it has one, and then the glyphs: the whole text is one op to the page, whatever its lines are.
                opOf[i] = drew.Count;
                if (DrawnKind(page[i].Element) is { } background)
                {
                    drew.Add(background);
                }

                opEnd[i] = drew.Count;
                drew.Add(Op.Text);
                continue;
            }

            if (DrawnKind(page[i].Element) is not { } kind || runOf.ContainsKey(i))
            {
                continue; // nothing is drawn, or the line is drawn as the line of its run
            }

            (opOf[i], opEnd[i]) = (drew.Count, drew.Count);
            drew.Add(kind);
            if (kind == Op.Line)
            {
                var centre = page[i].Left + ((page[i].Right - page[i].Left) / 2);
                verticals.Add((
                    Margin + At(centre),
                    Margin + At(page[i].Top),
                    Margin + At(centre),
                    Margin + At(page[i].Bottom),
                    At(page[i].Right - page[i].Left),
                    ((LineElement)page[i].Element).Color));
            }
        }

        var meetings = new List<(Printed, Printed, Side)>();
        foreach (var piece in pieces)
        {
            foreach (var (other, meeting) in others[piece])
            {
                var before = other.At < piece;
                var lettersBeside = meeting.LettersOver && !meeting.LettersAcross;
                if (before && (meeting.Beside || meeting.Across || meeting.LettersOver))
                {
                    meetings.Add((page[piece], other, Side.Under));
                }
                else if (!before && (meeting.Across || meeting.LettersAcross))
                {
                    meetings.Add((page[piece], other, Side.Across));
                    counts.LettersAcross += meeting.LettersAcross ? 1 : 0;
                    counts.Crossing += other.Element is LineElement { Orientation: LineOrientation.Vertical, Color.Alpha: 255 } ? 1 : 0;
                }
                else if (!before && (meeting.Beside || lettersBeside) && runOf.TryGetValue(piece, out var run) && !run.Fallback)
                {
                    meetings.Add((page[piece], other, Side.Beside));
                    counts.LettersBeside += lettersBeside ? 1 : 0;
                }
            }
        }

        return new Reference(drew, verticals, opOf, opEnd, meetings);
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

    // The same element with a vertical line that is one level short of opaque: it is not a piece of any rule, so nothing joins, and everything is
    // drawn where the template puts it.
    private static ReportElement Unjoined(ReportElement element) =>
        element is LineElement { Orientation: LineOrientation.Vertical, Color.Alpha: 255 } line
        ? line with { Color = Color.FromRgb(line.Color.Red, line.Color.Green, line.Color.Blue, 254) }
        : element;

    // What is drawn that is not a vertical line, as a list of descriptions, in the order of drawing.
    private static List<string> NotVertical(DisplayList list) => list.Items
        .Where(item => item is not LineItem line || line.X1Fixed != line.X2Fixed)
        .Select(item => item.ToString() ?? string.Empty)
        .ToList();

    [Fact]
    public void Random_pages_draw_the_pieces_of_a_rule_as_the_rule_says_and_move_nothing_but_the_lines_of_the_rules()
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
            var apart = WholePage(plan.Select(p => Section(p.Kind, p.Height, p.Elements.Select(Unjoined).ToArray())).ToArray());
            var result = Render(fonts, template, Rows(rows), options => options with { Images = key => key == "p" ? image : null });
            var unjoined = Render(fonts, apart, Rows(rows), options => options with { Images = key => key == "p" ? image : null });
            counts.Pages++;
            var (elements, footer) = PrintedPage(plan, rows);
            ReadLetters(elements, Drawn.Lists(unjoined)[0]);
            var reference = Reason(elements, footer, counts);
            reference = reference with { Drew = Collapsed(reference.Drew) };

            var list = Drawn.Lists(result)[0];
            var kinds = Collapsed(Ops(result));
            var verticals = Drawn.Lines(list)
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

            // Nothing is moved but the lines of the rules: what is not a vertical line is drawn in the same order, and as it is, whether the pieces
            // join or not.
            if (!NotVertical(list).SequenceEqual(NotVertical(Drawn.Lists(unjoined)[0])))
            {
                counts.Moved++;
                mismatches.Add($"page {counts.Pages}: what is not a vertical line is not drawn as it is when no piece joins");
            }

            // The meaning: for each piece, what is under it or across it is on the side that the template says: what is under it is drawn before the
            // line, and what is across it and after it is drawn after the line; what is beside it and after it is drawn before the line, where a
            // place is left for that.
            foreach (var (piece, other, side) in reference.Meetings)
            {
                counts.Meetings++;
                var pieceAt = reference.OpOf[piece.At];
                var ok = side switch
                {
                    Side.Under => reference.OpEnd[other.At] >= 0 && reference.OpEnd[other.At] < pieceAt,
                    Side.Beside => reference.OpEnd[other.At] < 0 || (pieceAt >= 0 && reference.OpEnd[other.At] < pieceAt),
                    _ => reference.OpOf[other.At] >= 0 && pieceAt >= 0 && pieceAt < reference.OpOf[other.At],
                };
                if (!ok)
                {
                    mismatches.Add(
                        $"page {counts.Pages}: section {piece.Section}, elements {piece.Index} and {other.Index} ({side}) are not in template order");
                }
            }
        }

        Assert.True(mismatches.Count == 0, string.Join('\n', mismatches.Take(5)));
        Assert.Equal(0, counts.Moved);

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
        Need(counts.Runs, 1_500, "runs of two pieces or more");
        Need(counts.Cut, 300, "runs that are not the whole of their chain");
        Need(counts.AfterAll, 100, "lines that are drawn after what is beside them");
        Need(counts.Alone, 100, "pieces alone that have their line at another place than their own");
        Need(counts.Inside, 100, "things that are wholly inside a rule and across it");
        Need(counts.ThinLines, 100, "lines of a point or less that cross a rule");
        Need(counts.Touching, 100, "lines and bands of outlines that touch a side of a rule, or are a unit from it");
        Need(counts.Apart, 100, "lines and bands of outlines that are more than a unit from a rule and within a point of it, and are across it");
        Need(counts.LettersBeside, 100, "letters that overlap a piece without crossing it");
        Need(counts.Meetings, 5_000, "pieces and paint that meet");
        Need(counts.FooterRuns, 100, "runs that end in the page footer");
        Need(counts.LettersAcross, 100, "letters that are across a piece");
        Need(counts.LettersInside, 100, "narrow letters that lie wholly inside a rule and are across it");
        Need(counts.Crossing, 50, "rules that cross a piece");
        Assert.Empty(thin);
    }
}
