using System.Globalization;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Random templates and random tables, made into pages by the whole of the chain that makes a report (the rows put in order and in groups, the layout
/// of every section, and the division into pages), and what has to be true of every one of them: each section is on a page once and in order, a
/// header that is printed again is one that the rules choose, the rows that a page header and a page footer are laid out with are those of the page,
/// and what is drawn is what the division says. The same properties as those of <see cref="Layout.PaginatorPropertyTests"/>, which divides flows that
/// are made by hand, here with flows that the data makes, and with the heights that the layout gives.
/// </summary>
public sealed class ReportPropertyTests
{
    private const int Seed = 20261218;
    private const int Cases = 600;
    private const int DrawEvery = 3; // one case in this many is drawn as well as divided

    // What the cases had in them, so that a test that no longer reaches a rule is told.
    private sealed class Seen
    {
        internal int Pages { get; set; }

        internal int Repeated { get; set; }

        internal int Dropped { get; set; }

        internal int Started { get; set; }

        internal int TooTall { get; set; }

        internal int WithReportHeader { get; set; }

        internal int WithPageBands { get; set; }

        internal int Grown { get; set; }
    }

    private sealed record Made(ReportTemplate Template, ReportData Data, int Groups);

    [Fact]
    public void Random_templates_and_tables_are_made_into_pages_by_the_rules_of_the_pages()
    {
        using var fonts = TestFonts.Collection();
        var random = new Random(Seed);
        var seen = new Seen();

        for (var i = 0; i < Cases; i++)
        {
            var label = string.Create(CultureInfo.InvariantCulture, $"seed {Seed}, case {i}");
            var made = Make(random);
            Assert.True(TemplateValidator.Validate(made.Template, fonts).Count == 0, $"{label}: the template is not right");
            var options = new ReportOptions { Fonts = fonts, Culture = CultureInfo.InvariantCulture };

            var plan = ReportRenderer.Plan(made.Template, made.Data, options, CancellationToken.None);
            Verify(made, plan, label, seen);

            if (i % DrawEvery == 0)
            {
                VerifyDrawing(made, plan, options, label);
            }
        }

        // The cases are made so that every rule is at work in a good many of them.
        Assert.True(seen.Pages > Cases, $"pages: {seen.Pages}");
        Assert.True(seen.Repeated > 30, $"pages with a header that is printed again: {seen.Repeated}");
        Assert.True(seen.Dropped > 3, $"pages that left a header out: {seen.Dropped}");
        Assert.True(seen.Started > 30, $"pages that a section starts: {seen.Started}");
        Assert.True(seen.TooTall > 3, $"sections that are too tall: {seen.TooTall}");
        Assert.True(seen.WithReportHeader > 100, $"reports that have a report header: {seen.WithReportHeader}");
        Assert.True(seen.WithPageBands > 100, $"reports that have a page header or a page footer: {seen.WithPageBands}");
        Assert.True(seen.Grown > 100, $"sections that have grown: {seen.Grown}");
    }

    // ---- making the cases ------------------------------------------------------------------------------------------------------------------

    private static ReportSection Section(
        ReportSectionKind kind,
        int level,
        double height,
        bool print = true,
        bool start = false,
        bool repeat = false,
        int lines = 1,
        bool canGrow = false,
        ReportElement[]? more = null)
    {
        var text = string.Join('\n', Enumerable.Range(1, lines).Select(line => $"L{line}"));
        var label = new StaticTextElement
        {
            Text = text,
            Width = Length.Pt(100),
            Height = Length.Pt(12),
            Style = BookshopOrder.Style(),
            CanGrow = canGrow,
        };
        ReportElement[] elements = [label, .. more ?? []];
        return new ReportSection
        {
            Kind = kind,
            GroupLevel = level,
            Height = Length.Pt(height),
            Print = print,
            StartOnNewPage = start,
            RepeatOnEveryPage = repeat,
            Elements = elements,
        };
    }

    private static ColumnElement Title() => new()
    {
        Column = "title",
        X = Length.Pt(110),
        Width = Length.Pt(100),
        Height = Length.Pt(12),
        Style = BookshopOrder.Style(),
    };

    private static Made Make(Random random)
    {
        var groups = random.Next(0, 4);
        var sections = new List<ReportSection>();

        double Band(ReportSectionKind kind) => kind is ReportSectionKind.PageHeader or ReportSectionKind.PageFooter
            ? 12 + (random.Next(0, 3) * 6)
            : 14 + (random.Next(0, 9) * 8);

        if (random.Next(3) == 0)
        {
            sections.Add(Section(
                ReportSectionKind.ReportHeader,
                0,
                Band(ReportSectionKind.ReportHeader),
                print: random.Next(6) != 0,
                canGrow: random.Next(2) == 0));
        }

        if (random.Next(4) == 0)
        {
            sections.Add(Section(ReportSectionKind.PageHeader, 0, Band(ReportSectionKind.PageHeader), random.Next(6) != 0, false, false, 1, false));
        }

        for (var level = 1; level <= groups; level++)
        {
            if (random.Next(10) < 8)
            {
                sections.Add(Section(
                    ReportSectionKind.GroupHeader,
                    level,
                    Band(ReportSectionKind.GroupHeader),
                    random.Next(8) != 0,
                    start: random.Next(5) == 0,
                    repeat: random.Next(5) < 2,
                    lines: random.Next(1, 4),
                    canGrow: random.Next(3) == 0));
            }
        }

        var detailHeight = 14 + (random.Next(0, 6) * 6);
        sections.Add(Section(
            ReportSectionKind.Detail,
            0,
            detailHeight,
            more: [Title()]));

        for (var level = groups; level >= 1; level--)
        {
            if (random.Next(2) == 0)
            {
                sections.Add(Section(
                    ReportSectionKind.GroupFooter,
                    level,
                    Band(ReportSectionKind.GroupFooter),
                    print: random.Next(8) != 0,
                    lines: random.Next(1, 3),
                    canGrow: random.Next(3) == 0));
            }
        }

        if (random.Next(3) == 0)
        {
            sections.Add(Section(ReportSectionKind.ReportFooter, 0, Band(ReportSectionKind.ReportFooter), print: random.Next(6) != 0));
        }

        if (random.Next(4) == 0)
        {
            sections.Add(Section(ReportSectionKind.PageFooter, 0, Band(ReportSectionKind.PageFooter), random.Next(6) != 0, false, false, 1, false));
        }

        // The template does not put its sections in an order, so the cases do not either: the places of the sections are mixed now and then.
        if (random.Next(5) == 0)
        {
            for (var at = sections.Count - 1; at > 0; at--)
            {
                var other = random.Next(at + 1);
                (sections[at], sections[other]) = (sections[other], sections[at]);
            }
        }

        var template = new ReportTemplate
        {
            PageSize = new PageSize(Length.Pt(240), Length.Pt(random.Next(120, 260))),
            MarginLeft = Length.Pt(10),
            MarginTop = Length.Pt(10),
            MarginRight = Length.Pt(10),
            MarginBottom = Length.Pt(10),
            Groups = Enumerable.Range(1, groups).Select(level => TemplateSamples.Key($"g{level}")).ToList(),
            Sorting = [TemplateSamples.Key("title")],
            Sections = sections,
        };

        var rows = random.Next(8) == 0 ? 0 : random.Next(1, 41);
        var data = new ReportData(
            ["g1", "g2", "g3", "title"],
            Enumerable.Range(0, rows).Select(row => (IReadOnlyList<object?>)new object?[]
            {
                $"a{random.Next(1, 4)}",
                $"b{random.Next(1, 4)}",
                $"c{random.Next(1, 3)}",
                $"Row {row:D3}",
            }).ToList());
        return new Made(template, data, groups);
    }

    // ---- what is true of every division ----------------------------------------------------------------------------------------------------

    private static bool StartsPage(FlowBlock block) =>
        block.Section.StartOnNewPage && block.Section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.Detail;

    private static List<FlowBlock> Repeats(FlowBlock block) => block.Inside
        .Select(group => group.Header)
        .Where(header => header is not null && header.Section.RepeatOnEveryPage)
        .Select(header => header!)
        .ToList();

    private static void Verify(Made made, ReportPlan plan, string label, Seen seen)
    {
        var template = made.Template;
        var flow = plan.Flow;
        var pages = plan.Pages;
        var blocks = flow.Body;
        void Fail(string what) => Assert.Fail($"{label}: {what}");

        // The room of the page: the content area less the page header and the page footer, which keep the height of their design.
        long Of(Length length) => ReportUnits.Of(length);
        var content = Of(template.PageSize.Height) - Of(template.MarginTop) - Of(template.MarginBottom);
        long BandHeight(ReportSectionKind kind) => template.Sections
            .Where(section => section.Kind == kind && section.Print)
            .Select(section => Of(section.Height))
            .FirstOrDefault();
        var pageHeader = BandHeight(ReportSectionKind.PageHeader);
        var pageFooter = BandHeight(ReportSectionKind.PageFooter);
        var body = Math.Max(0, content - pageHeader - pageFooter);
        seen.WithPageBands += pageHeader + pageFooter > 0 ? 1 : 0;
        seen.WithReportHeader += flow.ReportHeader is null ? 0 : 1;

        if (pages.Count == 0)
        {
            Fail("there is no page");
        }

        // Every section is on a page once, in the order of the flow; a header that is printed again is before them, and is one that was printed
        // before.
        var pageOf = new int[blocks.Count];
        var firstOwn = new FlowBlock?[pages.Count];
        var layouts = new Dictionary<FlowBlock, LaidOutSection>();
        var rowOfNone = flow.RowCount > 0 ? 0 : -1;
        var next = 0;
        for (var k = 0; k < pages.Count; k++)
        {
            var page = pages[k];
            if (k == 0 ? !ReferenceEquals(page.ReportHeader?.Block, flow.ReportHeader) : page.ReportHeader is not null)
            {
                Fail($"page {k} has the wrong report header");
            }

            var reportHeaderHeight = page.ReportHeader?.Layout.Height ?? 0;
            if (page.ReportHeader is { } placedHeader && (placedHeader.Top != 0 || placedHeader.Repeated))
            {
                Fail($"the report header is not at the top of page {k}");
            }

            if (page.PageHeaderTop != reportHeaderHeight)
            {
                Fail($"the page header of page {k} stands at {page.PageHeaderTop}, not at {reportHeaderHeight}");
            }

            var top = pageHeader + reportHeaderHeight;
            var total = reportHeaderHeight;
            var ownSeen = false;
            FlowBlock? lastOwn = null;
            foreach (var placed in page.Body)
            {
                if (placed.Top != top)
                {
                    Fail($"page {k}: a section stands at {placed.Top}, not at {top}");
                }

                top += placed.Layout.Height;
                total += placed.Layout.Height;
                seen.Grown += placed.Layout.Height > Of(placed.Block.Section.Height) ? 1 : 0;
                if (placed.Repeated)
                {
                    if (ownSeen || !layouts.TryGetValue(placed.Block, out var first) || !ReferenceEquals(first, placed.Layout))
                    {
                        Fail($"page {k}: a header that is printed again is after a section, was not printed before, or is another layout");
                    }

                    continue;
                }

                ownSeen = true;
                if (next >= blocks.Count || !ReferenceEquals(blocks[next], placed.Block))
                {
                    Fail($"page {k}: the sections are not the blocks of the flow, once each and in order (from block {next})");
                }

                layouts[placed.Block] = placed.Layout;
                pageOf[next] = k;
                firstOwn[k] ??= placed.Block;
                lastOwn = placed.Block;
                next++;
            }

            // A page is as full as the room allows; one that is fuller is a single section that is too tall for any page.
            if (!ReportUnits.Fits(total, body))
            {
                var alone = page.ReportHeader is null ? page.Body.Count == 1 && !page.Body[0].Repeated : page.Body.Count == 0;
                if (!alone)
                {
                    Fail($"page {k} takes {total} of {body} and is not a single section that is too tall");
                }

                seen.TooTall++;
            }

            if (page.ReportHeader is null && firstOwn[k] is null && !(pages.Count == 1 && blocks.Count == 0))
            {
                Fail($"page {k} is empty");
            }

            // The rows that the page header and the page footer are laid out with.
            var headerRow = page.ReportHeader?.Block.ValueRow ?? firstOwn[k]?.ValueRow ?? rowOfNone;
            var footerRow = lastOwn?.ValueRow ?? page.ReportHeader?.Block.ValueRow ?? rowOfNone;
            if (page.HeaderRow != headerRow || page.FooterRow != footerRow)
            {
                Fail($"page {k}: rows {page.HeaderRow} and {page.FooterRow}, not {headerRow} and {footerRow}");
            }
        }

        if (next != blocks.Count)
        {
            Fail($"{blocks.Count - next} blocks are on no page");
        }

        // The headers that a page prints again are those of the groups of its first section, from the outermost, the outermost left out as long as
        // they do not fit with it; the first page prints none.
        if (pages[0].Body.Any(placed => placed.Repeated))
        {
            Fail("the first page prints a header again");
        }

        for (var k = 1; k < pages.Count; k++)
        {
            var x = firstOwn[k]!;
            var repeats = Repeats(x);
            var dropped = 0;
            var sum = repeats.Sum(header => layouts[header].Height);
            while (dropped < repeats.Count && !ReportUnits.Fits(sum + layouts[x].Height, body))
            {
                sum -= layouts[repeats[dropped]].Height;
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
        }

        // A section that starts a page is the first on its page, and the page is not the one that a report header is on.
        for (var i = 0; i < blocks.Count; i++)
        {
            if (StartsPage(blocks[i]))
            {
                seen.Started++;
                if (!ReferenceEquals(firstOwn[pageOf[i]], blocks[i]) || pages[pageOf[i]].ReportHeader is not null)
                {
                    Fail($"block {i} starts a page and is not the first on page {pageOf[i]}");
                }
            }
        }

        seen.Pages += pages.Count;
    }

    // What is drawn is what the division says: the text of every detail is on the page of its section, once, and the same case made again gives the
    // same display lists, byte for byte.
    private static void VerifyDrawing(Made made, ReportPlan plan, ReportOptions options, string label)
    {
        var result = Report.Render(made.Template, made.Data, options);
        var lists = result.Document.BuildDisplayLists();
        Assert.True(lists.Count == plan.Pages.Count, $"{label}: {lists.Count} pages are drawn, and the division has {plan.Pages.Count}");

        var detailTexts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var page = 0; page < lists.Count; page++)
        {
            foreach (var text in Support.Drawn.Texts(lists[page]).Where(text => text.StartsWith("Row ", StringComparison.Ordinal)))
            {
                Assert.False(detailTexts.ContainsKey(text), $"{label}: {text} is drawn twice");
                detailTexts[text] = page;
            }
        }

        var printedRows = plan.Flow.Body.Count(block => block.Section.Kind == ReportSectionKind.Detail);
        Assert.True(detailTexts.Count == printedRows, $"{label}: {detailTexts.Count} details are drawn, and the flow has {printedRows}");
        for (var page = 0; page < plan.Pages.Count; page++)
        {
            var onPage = plan.Pages[page].Body.Count(placed => !placed.Repeated && placed.Block.Section.Kind == ReportSectionKind.Detail);
            var drawn = detailTexts.Values.Count(drawnPage => drawnPage == page);
            Assert.True(onPage == drawn, $"{label}: page {page} has {onPage} details by the division and {drawn} drawn");
        }

        var again = Report.Render(made.Template, made.Data, options).Document.BuildDisplayLists();
        var same = string.Equals(DisplayListWriter.Write(lists), DisplayListWriter.Write(again), StringComparison.Ordinal);
        Assert.True(same, $"{label}: the same report is drawn in two ways");
    }
}
