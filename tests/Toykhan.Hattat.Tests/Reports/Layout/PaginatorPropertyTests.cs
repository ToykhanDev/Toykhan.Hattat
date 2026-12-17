using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.PaginatorRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// Random flows, divided into pages, and what has to be true of every division: every block is on one page and in order, no
/// page is too full or empty, a page ends only where a rule says it has to, and the headers that are printed again are those of the rules and no
/// others. What is checked is worked out here from the heights and the flow, not by the code that is tested: the chains are found by a state
/// machine of their own, the room of a page is a sum, and each end of a page is shown to be one that a rule asks for.
/// </summary>
public sealed class PaginatorPropertyTests
{
    private const int Seed = 20261217;
    private const int Cases = 5_000;
    private const long Fit = ReportUnits.FitTolerance;

    // A flow and what it is divided with. The heights are those of the layouts: the section that each block has, and some more for the growth that a
    // section may have and for the last digits that a measure of text leaves.
    private sealed record Made(PaginatorRig Rig, ReportFlow Flow, Dictionary<FlowBlock, long> Heights, long Content, long PageHeader, long PageFooter)
    {
        internal long Body => Math.Max(0, Content - PageHeader - PageFooter);
    }

    // What the cases had in them, so that a test that no longer reaches a rule is told.
    private sealed class Seen
    {
        internal int Pages { get; set; }

        internal int Repeated { get; set; }

        internal int Dropped { get; set; }

        internal int TooTall { get; set; }

        internal int Split { get; set; }

        internal int Started { get; set; }

        internal int WithReportHeader { get; set; }

        internal int KeptTogether { get; set; }

        internal int Footers { get; set; }
    }

    [Fact]
    public void Random_flows_are_divided_by_the_rules_of_the_pages()
    {
        var random = new Random(Seed);
        var seen = new Seen();

        for (var i = 0; i < Cases; i++)
        {
            var label = string.Create(CultureInfo.InvariantCulture, $"seed {Seed}, case {i}");
            var made = Make(random, label);

            var run = made.Rig.Paginate(
                made.Flow,
                made.Content,
                made.PageHeader,
                made.PageFooter,
                height: block => made.Heights[block],
                check: false);

            Verify(made, run, label, seen);
        }

        // The cases are made so that every rule is at work in a good many of them.
        Assert.True(seen.Pages > Cases, $"pages: {seen.Pages}");
        Assert.True(seen.Repeated > 500, $"pages with a header that is printed again: {seen.Repeated}");
        Assert.True(seen.Dropped > 50, $"pages that left a header out: {seen.Dropped}");
        Assert.True(seen.TooTall > 100, $"sections that are too tall: {seen.TooTall}");
        Assert.True(seen.Split > 100, $"chains that are placed one by one over two pages: {seen.Split}");
        Assert.True(seen.Started > 200, $"pages that a section starts: {seen.Started}");
        Assert.True(seen.WithReportHeader > 500, $"reports that have a report header: {seen.WithReportHeader}");
        Assert.True(seen.KeptTogether > 200, $"chains that go to a new page whole: {seen.KeptTogether}");
        Assert.True(seen.Footers > 200, $"footers that take a row with them: {seen.Footers}");
    }

    // ---- making the cases ------------------------------------------------------------------------------------------------------------------

    private static Made Make(Random random, string label)
    {
        var groups = random.Next(0, 4);
        var specs = new List<Spec>();
        if (random.Next(3) == 0)
        {
            specs.Add(ReportHeader(0, print: random.Next(6) != 0));
        }

        for (var level = 1; level <= groups; level++)
        {
            if (random.Next(10) < 8)
            {
                specs.Add(Header(level, 0, start: random.Next(5) == 0, repeat: random.Next(5) < 2, print: random.Next(8) != 0));
            }
        }

        if (random.Next(10) < 9)
        {
            specs.Add(Detail(0, start: random.Next(6) == 0, print: random.Next(10) != 0));
        }

        for (var level = groups; level >= 1; level--)
        {
            if (random.Next(2) == 0)
            {
                specs.Add(Footer(level, 0, print: random.Next(8) != 0));
            }
        }

        if (random.Next(3) == 0)
        {
            specs.Add(ReportFooter(0, print: random.Next(6) != 0));
        }

        // The template does not put its sections in an order, so the cases do not either: the places of the sections are mixed now and then.
        if (random.Next(4) == 0)
        {
            for (var at = specs.Count - 1; at > 0; at--)
            {
                var other = random.Next(at + 1);
                (specs[at], specs[other]) = (specs[other], specs[at]);
            }
        }

        var rig = new PaginatorRig(groups, specs.ToArray());
        var cells = specs.Select(_ => random.Next(1, 6)).ToArray();
        var rows = random.Next(8) == 0 ? 0 : random.Next(1, 31);
        var flow = MakeFlow(random, rig, groups, rows);
        var problems = FlowOf.Problems(flow, rig.Template);
        Assert.True(problems.Count == 0, $"{label}: the flow breaks the contract: {string.Join("; ", problems)}");

        var heights = new Dictionary<FlowBlock, long>();
        foreach (var block in flow.ReportHeader is null ? flow.Body : flow.Body.Prepend(flow.ReportHeader))
        {
            var height = cells[block.SectionIndex] * Cell;
            if (random.Next(10) < 2)
            {
                height += random.Next(1, 4) * Cell;
            }

            height += random.Next(8) switch
            {
                0 => Fit,
                1 => Fit + 1,
                2 => -1,
                3 => 1,
                _ => 0,
            };
            heights[block] = height;
        }

        var content = Cells(random.Next(6, 15));
        var pageHeader = random.Next(3) == 0 ? Cell : 0;
        var pageFooter = random.Next(3) == 0 ? Cell : 0;
        return new Made(rig, flow, heights, content, pageHeader, pageFooter);
    }

    // The groups of the rows: each row starts a group of some level (and of all the levels inside it), or goes on in the group that is open.
    private static ReportFlow MakeFlow(Random random, PaginatorRig rig, int groups, int rows)
    {
        var startLevel = new int[Math.Max(rows, 1)];
        startLevel[0] = 1;
        for (var row = 1; row < rows; row++)
        {
            startLevel[row] = groups == 0 || random.Next(100) < 55 ? groups + 1 : 1 + random.Next(groups);
        }

        // The last row of the group of a level that starts at a row: the row before the next that starts a group of that level or a level outside it.
        var endOf = new int[groups + 2, Math.Max(rows, 1)];
        for (var level = 1; level <= groups; level++)
        {
            var current = rows - 1;
            for (var row = rows - 1; row >= 0; row--)
            {
                if (row == 0 || startLevel[row] <= level)
                {
                    endOf[level, row] = current;
                    current = row - 1;
                }
            }
        }

        var flow = rig.Flow(rows).ReportHeader();
        for (var row = 0; row < rows; row++)
        {
            if (row > 0)
            {
                for (var level = groups; level >= startLevel[row]; level--)
                {
                    flow.Close(level);
                }
            }

            for (var level = startLevel[row]; level <= groups; level++)
            {
                flow.Open(level, row, endOf[level, row]);
            }

            flow.Detail(row);
        }

        if (rows > 0)
        {
            for (var level = groups; level >= 1; level--)
            {
                flow.Close(level);
            }
        }

        return flow.ReportFooter().Done();
    }

    // ---- what is true of every division ----------------------------------------------------------------------------------------------------

    // Where a section stands in the order of a chain, and its level: the headers go in (the level grows), then one detail, then the footers go out
    // (the level falls, and the report footer, at the level 0, is the outermost).
    private static (int Stage, int Level) Position(FlowBlock block) => block.Section.Kind switch
    {
        ReportSectionKind.GroupHeader => (0, block.Section.GroupLevel),
        ReportSectionKind.Detail => (1, 0),
        ReportSectionKind.GroupFooter => (2, block.Section.GroupLevel),
        _ => (2, 0),
    };

    // Whether a section goes on the chain that the section before it is in, by the order of a chain: a later part, or the same part when it is
    // the headers (a deeper level) or the footers (a shallower level). Two details are not in one chain, and a section that starts a page is not
    // in the chain before it.
    private static bool Follows(FlowBlock previous, FlowBlock next)
    {
        var (before, beforeLevel) = Position(previous);
        var (after, afterLevel) = Position(next);
        return !StartsPage(next)
            && (after > before || (after == before && ((before == 0 && afterLevel > beforeLevel) || (before == 2 && afterLevel < beforeLevel))));
    }

    private static bool StartsPage(FlowBlock block) =>
        block.Section.StartOnNewPage && block.Section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.Detail;

    // The headers that are printed again for a block: of the groups that it is in, from the outermost, whose header is to be printed again.
    private static List<FlowBlock> Repeats(FlowBlock block) => block.Inside
        .Select(group => group.Header)
        .Where(header => header is not null && header.Section.RepeatOnEveryPage)
        .Select(header => header!)
        .ToList();

    // The height of the headers that stay on a page that is opened for a block: those of Repeats, the outermost left out as long as they do not fit
    // with the block. A header that is left out is not on the page, so it does not count against a chain that goes to it.
    private static long KeptRepeats(FlowBlock block, Func<FlowBlock, long> height, long body)
    {
        var repeats = Repeats(block);
        var sum = repeats.Sum(height);
        for (var left = 0; left < repeats.Count && !ReportUnits.Fits(sum + height(block), body); left++)
        {
            sum -= height(repeats[left]);
        }

        return sum;
    }

    private static void Verify(Made made, Run run, string label, Seen seen)
    {
        var flow = made.Flow;
        var body = made.Body;
        var blocks = flow.Body;
        var count = blocks.Count;
        var pages = run.Pages;
        long H(FlowBlock block) => made.Heights[block];
        void Fail(string what) => Assert.Fail($"{label}: {what}");

        // The layout is asked for once for each block, the report header first and then in the order of the flow.
        var expectedAsk = flow.ReportHeader is null ? blocks.ToList() : blocks.Prepend(flow.ReportHeader).ToList();
        if (run.Asked.Count != expectedAsk.Count || expectedAsk.Where((block, at) => !ReferenceEquals(block, run.Asked[at])).Any())
        {
            Fail($"the layout was asked for {run.Asked.Count} blocks, and the flow has {expectedAsk.Count}, in another order or twice");
        }

        var place = new Dictionary<FlowBlock, int>();
        for (var i = 0; i < count; i++)
        {
            place[blocks[i]] = i;
        }

        // ---- the shape of the pages, the order of the blocks and the room that a page takes -----------------------------------------------

        if (pages.Count == 0)
        {
            Fail("there is no page");
        }

        var rowOfNone = flow.RowCount > 0 ? 0 : -1;
        var pageOf = new int[count];
        var used = new long[pages.Count];
        var firstOwn = new FlowBlock?[pages.Count];
        var layouts = new Dictionary<FlowBlock, LaidOutSection>();
        var next = 0;
        for (var k = 0; k < pages.Count; k++)
        {
            var page = pages[k];
            if (k == 0 ? !ReferenceEquals(page.ReportHeader?.Block, flow.ReportHeader) : page.ReportHeader is not null)
            {
                Fail($"page {k} has the wrong report header");
            }

            var reportHeaderHeight = page.ReportHeader is { } header ? H(header.Block) : 0;
            if (page.ReportHeader is { } placedHeader
                && (placedHeader.Top != 0 || placedHeader.Repeated || placedHeader.Layout.Height != reportHeaderHeight))
            {
                Fail($"the report header is not at the top of page {k}, or is not as it was laid out");
            }

            if (page.PageHeaderTop != reportHeaderHeight)
            {
                Fail($"the page header of page {k} stands at {page.PageHeaderTop}, not at {reportHeaderHeight}");
            }

            var top = made.PageHeader + reportHeaderHeight;
            var total = reportHeaderHeight;
            var ownSeen = false;
            FlowBlock? lastOwn = null;
            foreach (var placed in page.Body)
            {
                if (placed.Top != top || placed.Layout.Height != H(placed.Block))
                {
                    Fail($"page {k}: a section stands at {placed.Top}, not at {top}, or has another height than it was laid out with");
                }

                top += placed.Layout.Height;
                total += placed.Layout.Height;
                if (placed.Repeated)
                {
                    if (ownSeen || !layouts.TryGetValue(placed.Block, out var first) || !ReferenceEquals(first, placed.Layout))
                    {
                        Fail($"page {k}: a header that is printed again is after a section, was not printed before, or is another layout");
                    }

                    continue;
                }

                ownSeen = true;
                if (next >= count || !ReferenceEquals(blocks[next], placed.Block))
                {
                    Fail($"page {k}: the sections are not the blocks of the flow, once each and in order (from block {next})");
                }

                layouts[placed.Block] = placed.Layout;
                pageOf[next] = k;
                firstOwn[k] ??= placed.Block;
                lastOwn = placed.Block;
                next++;
            }

            used[k] = total;

            // A page is as full as the room allows, with the margin of a fit; one that is fuller is a single section that is too tall for any page.
            if (!ReportUnits.Fits(total, body))
            {
                var alone = page.ReportHeader is null
                    ? page.Body.Count == 1 && !page.Body[0].Repeated
                    : page.Body.Count == 0;
                if (!alone)
                {
                    Fail($"page {k} takes {total} of {body} and is not a single section that is too tall");
                }
            }

            // Nothing is left empty, but the one page of a report that has nothing to print.
            if (page.ReportHeader is null && firstOwn[k] is null && !(pages.Count == 1 && count == 0))
            {
                Fail($"page {k} is empty");
            }

            var headerRow = page.ReportHeader?.Block.ValueRow ?? firstOwn[k]?.ValueRow ?? rowOfNone;
            var footerRow = lastOwn?.ValueRow ?? page.ReportHeader?.Block.ValueRow ?? rowOfNone;
            if (page.HeaderRow != headerRow || page.FooterRow != footerRow)
            {
                Fail($"page {k}: rows {page.HeaderRow} and {page.FooterRow}, not {headerRow} and {footerRow}");
            }
        }

        if (next != count)
        {
            Fail($"{count - next} blocks are on no page");
        }

        if (count == 0 && flow.ReportHeader is null && (pages.Count != 1 || pages[0].Body.Count != 0))
        {
            Fail("a report that has nothing to print is not one page without sections");
        }

        // ---- the chains ----------------------------------------------------------------------------------------------------------------

        var chainStart = new int[count];
        var chainTotal = new long[count];
        var chainEnd = new int[count];
        for (var i = 0; i < count; i++)
        {
            var continues = i > 0 && Follows(blocks[i - 1], blocks[i]);
            chainStart[i] = continues ? chainStart[i - 1] : i;
            chainTotal[chainStart[i]] += H(blocks[i]);
            chainEnd[chainStart[i]] = i;
        }

        // ---- where a page ends -----------------------------------------------------------------------------------------------------------

        var expectedDropped = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var k = 1; k < pages.Count; k++)
        {
            var x = firstOwn[k]!;
            var at = place[x];
            var start = chainStart[at];
            var total = chainTotal[start];
            var repeatsOfStart = KeptRepeats(blocks[start], H, body);
            var room = used[k - 1];

            // Why the page ended before this section.
            bool justified;
            if (start == at)
            {
                var chainFitsNewPage = ReportUnits.Fits(repeatsOfStart + total, body);
                justified = StartsPage(x)
                    || (!ReportUnits.Fits(room + total, body) && (chainFitsNewPage || !ReportUnits.Fits(room + H(x), body)));
                if (StartsPage(x))
                {
                    seen.Started++;
                }
                else if (ReportUnits.Fits(repeatsOfStart + total, body) && total > H(x))
                {
                    seen.KeptTogether++;
                }
            }
            else
            {
                justified = !ReportUnits.Fits(room + H(x), body) && !ReportUnits.Fits(repeatsOfStart + total, body);
            }

            if (!justified)
            {
                Fail(
                    $"page {k - 1} ends before block {at} (chain {start}..{chainEnd[start]} of {total}, {room} of {body} used, " +
                    $"{repeatsOfStart} repeated), which no rule asks for");
            }

            // The headers that this page prints again: those of the groups of the section, the outermost left out as long as they do not fit with it.
            var repeats = Repeats(x);
            var dropped = 0;
            var sum = repeats.Sum(H);
            while (dropped < repeats.Count && !ReportUnits.Fits(sum + H(x), body))
            {
                sum -= H(repeats[dropped]);
                var path = ReportPaths.Section(repeats[dropped].SectionIndex);
                expectedDropped[path] = expectedDropped.GetValueOrDefault(path) + 1;
                dropped++;
            }

            var printed = pages[k].Body.TakeWhile(placed => placed.Repeated).Select(placed => placed.Block).ToList();
            var expected = repeats.Skip(dropped).ToList();
            if (printed.Count != expected.Count || expected.Where((block, index) => !ReferenceEquals(block, printed[index])).Any())
            {
                Fail($"page {k} prints {printed.Count} headers again, and the rules say {expected.Count} (of {repeats.Count})");
            }

            seen.Repeated += printed.Count > 0 ? 1 : 0;
            seen.Dropped += dropped > 0 ? 1 : 0;
            if (x.Section.Kind == ReportSectionKind.Detail && blocks.Skip(at + 1).Take(1).Any(b => b.Section.Kind == ReportSectionKind.GroupFooter))
            {
                seen.Footers++;
            }
        }

        if (pages[0].Body.Any(placed => placed.Repeated))
        {
            Fail("the first page prints a header again");
        }

        // A chain that fits a page with the headers that are printed again is not placed over two pages.
        for (var start = 0; start < count; start = chainEnd[start] + 1)
        {
            if (pageOf[start] != pageOf[chainEnd[start]])
            {
                seen.Split++;
                if (ReportUnits.Fits(KeptRepeats(blocks[start], H, body) + chainTotal[start], body))
                {
                    Fail($"the chain {start}..{chainEnd[start]} is on pages {pageOf[start]} and {pageOf[chainEnd[start]]}, and fits a new page");
                }
            }
        }

        // A section that starts a page is the first on its page (and a report header makes the first page not empty).
        for (var i = 0; i < count; i++)
        {
            if (StartsPage(blocks[i]) && (!ReferenceEquals(firstOwn[pageOf[i]], blocks[i]) || pages[pageOf[i]].ReportHeader is not null))
            {
                Fail($"block {i} starts a page and is not the first on page {pageOf[i]}");
            }
        }

        // ---- what is told ----------------------------------------------------------------------------------------------------------------

        var expectedTall = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var block in expectedAsk)
        {
            if (!ReportUnits.Fits(H(block), body))
            {
                var path = ReportPaths.Section(block.SectionIndex);
                expectedTall[path] = expectedTall.GetValueOrDefault(path) + 1;
                seen.TooTall++;
            }
        }

        Compare(run, ReportWarningKind.SectionTooTall, expectedTall, Fail);
        Compare(run, ReportWarningKind.RepeatedHeaderDropped, expectedDropped, Fail);
        if (run.Warnings.Any(warning => warning.Name is not null
            || warning.Kind is not (ReportWarningKind.SectionTooTall or ReportWarningKind.RepeatedHeaderDropped)))
        {
            Fail("a warning of another kind, or with a name, is told");
        }

        seen.Pages += pages.Count;
        seen.WithReportHeader += flow.ReportHeader is null ? 0 : 1;
    }

    private static void Compare(Run run, ReportWarningKind kind, Dictionary<string, int> expected, Action<string> fail)
    {
        var told = run.Warnings
            .Where(warning => warning.Kind == kind)
            .ToDictionary(warning => warning.Path, warning => warning.Count, StringComparer.Ordinal);
        if (told.Count != expected.Count || expected.Any(pair => !told.TryGetValue(pair.Key, out var count) || count != pair.Value))
        {
            fail($"{kind}: told {Write(told)}, expected {Write(expected)}");
        }
    }

    private static string Write(Dictionary<string, int> counts) => string.Join(
        ", ",
        counts
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}")));
}
