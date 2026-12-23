using System.Globalization;
using System.Text;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// What the tests of the division into pages work with: a template whose sections have the heights that a test says (in whole units, so the numbers
/// of a test are worked out by hand and a section may pass the room by the margin of a fit and by one unit more), a flow of it made with
/// <see cref="FlowOf"/>, and the pages that <see cref="Paginator"/> makes of it, written as lines of text. The sections that a test writes down have
/// no elements: the paginator reads the height of the layout, and not the section.
/// </summary>
internal sealed class PaginatorRig
{
    /// <summary>A cell, the unit of work of a test, in units: far more than the margin of a fit (<see cref="ReportUnits.FitTolerance"/>).</summary>
    internal const long Cell = 1_000_000;

    private readonly long[] _heights;

    /// <summary>A section that is written down for a template: the section, and the height that its layout is given.</summary>
    internal readonly record struct Spec(ReportSection Section, long Height);

    /// <summary>The pages that a run made, with the warnings and what was asked of the layout.</summary>
    internal sealed class Run(ReportFlow flow, IReadOnlyList<ReportPage> pages, IReadOnlyList<ReportWarning> warnings, IReadOnlyList<FlowBlock> asked)
    {
        /// <summary>The flow that was divided.</summary>
        internal ReportFlow Flow { get; } = flow;

        /// <summary>The pages.</summary>
        internal IReadOnlyList<ReportPage> Pages { get; } = pages;

        /// <summary>The warnings of the collector, after the run.</summary>
        internal IReadOnlyList<ReportWarning> Warnings { get; } = warnings;

        /// <summary>The blocks that the layout was asked for, in the order of the calls.</summary>
        internal IReadOnlyList<FlowBlock> Asked { get; } = asked;

        /// <summary>A line for each page: <see cref="Describe"/>.</summary>
        internal string[] Lines => Pages.Select(Describe).ToArray();

        /// <summary>The place in the body of the flow of the first section of each page that is not printed again, or -1 if there is none.</summary>
        internal int[] Starts => Pages.Select(page => page.Body.FirstOrDefault(placed => !placed.Repeated) is { } first
            ? IndexOf(Flow, first.Block)
            : -1).ToArray();
    }

    /// <summary>Makes a rig of a template of <paramref name="groups"/> levels of groups and the sections, in the order given.</summary>
    internal PaginatorRig(int groups, params Spec[] sections)
    {
        _heights = sections.Select(spec => spec.Height).ToArray();
        Template = new ReportTemplate
        {
            PageSize = PageSize.A4,
            Groups = Enumerable.Range(1, groups)
                .Select(level => new ReportSortKey(string.Create(CultureInfo.InvariantCulture, $"group{level}")))
                .ToArray(),
            Sections = sections.Select(spec => spec.Section).ToArray(),
        };
    }

    /// <summary>The template. Its page size and margins are of no use to the division into pages.</summary>
    internal ReportTemplate Template { get; }

    /// <summary>The height of a number of cells, in units.</summary>
    internal static long Cells(int count) => count * Cell;

    /// <summary>A section of a kind and a level, with the height that its layout has, in units.</summary>
    internal static Spec Of(ReportSectionKind kind, int level, long height, bool start = false, bool repeat = false, bool print = true) => new(
        new ReportSection
        {
            Kind = kind,
            GroupLevel = level,
            Height = Length.Mm(10),
            StartOnNewPage = start,
            RepeatOnEveryPage = repeat,
            Print = print,
        },
        height);

    /// <summary>The report header.</summary>
    internal static Spec ReportHeader(long height, bool print = true) => Of(ReportSectionKind.ReportHeader, 0, height, print: print);

    /// <summary>The header of the group of a level.</summary>
    internal static Spec Header(int level, long height, bool start = false, bool repeat = false, bool print = true) =>
        Of(ReportSectionKind.GroupHeader, level, height, start, repeat, print);

    /// <summary>The detail.</summary>
    internal static Spec Detail(long height, bool start = false, bool print = true) => Of(ReportSectionKind.Detail, 0, height, start, print: print);

    /// <summary>The footer of the group of a level.</summary>
    internal static Spec Footer(int level, long height, bool print = true) => Of(ReportSectionKind.GroupFooter, level, height, print: print);

    /// <summary>The report footer.</summary>
    internal static Spec ReportFooter(long height, bool print = true) => Of(ReportSectionKind.ReportFooter, 0, height, print: print);

    /// <summary>
    /// A flow of a template of one detail and no group, over a number of rows; with the groups of the template, for the tests that need them,
    /// <see cref="FlowOf"/> is used as it is.
    /// </summary>
    internal ReportFlow Rows(int count)
    {
        var flow = FlowOf.For(Template, count);
        for (var row = 0; row < count; row++)
        {
            flow.Detail(row);
        }

        return flow.Done();
    }

    /// <summary>The flow of a template that has the groups of the template, made by <see cref="FlowOf"/>.</summary>
    internal FlowOf Flow(int rowCount) => FlowOf.For(Template, rowCount);

    /// <summary>
    /// Divides a flow into pages. The flow is checked first: a flow that the contract does not allow is not divided. The height of a block is that of
    /// its section in the template, unless the test gives the heights of the blocks.
    /// </summary>
    /// <param name="flow">The flow.</param>
    /// <param name="content">The height of the content area of a page, in units.</param>
    /// <param name="pageHeader">The height of the page header, in units.</param>
    /// <param name="pageFooter">The height of the page footer, in units.</param>
    /// <param name="height">The height of a block, or null for the height of its section.</param>
    /// <param name="onAsked">Called after the layout of a block is asked for, with the number of calls so far (for the tests that cancel).</param>
    /// <param name="token">The token.</param>
    /// <param name="check">Whether the flow is checked first: a test that divides one flow many times checks it once.</param>
    internal Run Paginate(
        ReportFlow flow,
        long content,
        long pageHeader = 0,
        long pageFooter = 0,
        Func<FlowBlock, long>? height = null,
        Action<int>? onAsked = null,
        CancellationToken token = default,
        bool check = true) =>
        Divide(
            flow,
            check ? Template : null,
            block => height?.Invoke(block) ?? _heights[block.SectionIndex],
            content,
            pageHeader,
            pageFooter,
            onAsked,
            token);

    /// <summary>Divides a flow into pages with the heights that are given for the blocks; the flow is checked against a template if given.</summary>
    internal static Run Divide(
        ReportFlow flow,
        ReportTemplate? template,
        Func<FlowBlock, long> height,
        long content,
        long pageHeader = 0,
        long pageFooter = 0,
        Action<int>? onAsked = null,
        CancellationToken token = default)
    {
        if (template is not null)
        {
            Assert.Empty(FlowOf.Problems(flow, template));
        }

        var warnings = new WarningCollector();
        var asked = new List<FlowBlock>();
        LaidOutSection LayOut(FlowBlock block)
        {
            asked.Add(block);
            var laid = new LaidOutSection(block.Section, block.SectionIndex, height(block), []);
            onAsked?.Invoke(asked.Count);
            return laid;
        }

        var pages = Paginator.Paginate(flow, LayOut, content, pageHeader, pageFooter, warnings, token);
        return new Run(flow, pages, warnings.ToList(), asked);
    }

    /// <summary>The place of a block in the body of a flow, or -1 for the report header.</summary>
    internal static int IndexOf(ReportFlow flow, FlowBlock block)
    {
        for (var i = 0; i < flow.Body.Count; i++)
        {
            if (ReferenceEquals(flow.Body[i], block))
            {
                return i;
            }
        }

        return ReferenceEquals(flow.ReportHeader, block) ? -1 : throw new InvalidOperationException("The block is not in the flow.");
    }

    /// <summary>
    /// A page as a line of text: <c>RH</c> for the report header, then the sections of the body, each as its kind (<c>GH1</c> and <c>GF2</c> for the
    /// header and the footer of a level, <c>D</c> for the detail, <c>RF</c> for the report footer) and a star for a header that is printed again;
    /// details that follow each other are <c>D x3</c>.
    /// </summary>
    internal static string Describe(ReportPage page)
    {
        var parts = new List<string>();
        if (page.ReportHeader is not null)
        {
            parts.Add("RH");
        }

        var i = 0;
        while (i < page.Body.Count)
        {
            var label = Label(page.Body[i]);
            var j = i;
            while (j + 1 < page.Body.Count && string.Equals(Label(page.Body[j + 1]), label, StringComparison.Ordinal) && !page.Body[j + 1].Repeated)
            {
                j++;
            }

            parts.Add(j > i ? string.Create(CultureInfo.InvariantCulture, $"{label} x{j - i + 1}") : label);
            i = j + 1;
        }

        return string.Join(' ', parts);
    }

    private static string Label(PlacedSection placed)
    {
        var section = placed.Block.Section;
        var level = section.GroupLevel.ToString(CultureInfo.InvariantCulture);
        var label = section.Kind switch
        {
            ReportSectionKind.ReportHeader => "RH",
            ReportSectionKind.GroupHeader => "GH" + level,
            ReportSectionKind.Detail => "D",
            ReportSectionKind.GroupFooter => "GF" + level,
            ReportSectionKind.ReportFooter => "RF",
            _ => throw new InvalidOperationException("A page of the body has no page header and no page footer."),
        };
        return placed.Repeated ? label + "*" : label;
    }

    /// <summary>The warnings of a kind, as <c>path count</c>, in the order in which they were told.</summary>
    internal static string[] Told(Run run, ReportWarningKind kind) => run.Warnings
        .Where(warning => warning.Kind == kind)
        .Select(warning => string.Create(CultureInfo.InvariantCulture, $"{warning.Path} {warning.Count}"))
        .ToArray();

    /// <summary>The flow of the acceptance layout, the heights of the sections of its template, and the numbers of its page.</summary>
    internal static class Acceptance
    {
        /// <summary>The height of the content area of an A4 page with margins of 10 mm, in units.</summary>
        internal static long Content => ReportUnits.Of(PageSize.A4.Height) - (2 * ReportUnits.Of(Length.Mm(10)));

        /// <summary>The height of the page header and of the page footer, in units.</summary>
        internal static long Band => ReportUnits.Of(Length.Mm(10));

        /// <summary>The height of a section of the template of the acceptance layout, in units.</summary>
        internal static long Height(FlowBlock block) => ReportUnits.Of(block.Section.Height);

        /// <summary>Writes the pages of a run as lines, one for each: the places in the flow of its sections (a star is a repeated header).</summary>
        internal static string[] Places(Run run)
        {
            var lines = new List<string>();
            foreach (var page in run.Pages)
            {
                var text = new StringBuilder();
                foreach (var placed in page.Body)
                {
                    if (text.Length > 0)
                    {
                        text.Append(' ');
                    }

                    text.Append(IndexOf(run.Flow, placed.Block).ToString(CultureInfo.InvariantCulture)).Append(placed.Repeated ? "*" : string.Empty);
                }

                lines.Add(text.ToString());
            }

            return lines.ToArray();
        }
    }
}
