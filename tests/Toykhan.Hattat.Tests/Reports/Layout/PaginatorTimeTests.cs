using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.PaginatorRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// How the time of the division into pages grows: with the number of the blocks, however the headers that are printed again and the sections that
/// are kept together are met. A report of a hundred thousand rows has a hundred thousand blocks and more.
/// </summary>
[Collection(LinearTime.CollectionName)]
public sealed class PaginatorTimeTests
{
    // Three levels of groups, a header of each that is printed again, rows in groups of ten, and footers: so each page opens with headers that are
    // printed again, and a chain of a header and its first row is kept together at the end of almost every page.
    private static (ReportFlow Flow, ReportTemplate Template) Make(int blocks, bool printDetail = true)
    {
        var rig = new PaginatorRig(
            3,
            ReportHeader(Cells(1)),
            Header(1, Cells(1), repeat: true),
            Header(2, Cells(1), repeat: true),
            Header(3, Cells(1), repeat: true),
            Detail(Cells(1), print: printDetail),
            Footer(3, Cells(1)),
            Footer(2, Cells(1)),
            Footer(1, Cells(1)),
            ReportFooter(Cells(1)));

        // A group of the third level has 10 rows: 12 blocks with its header and its footer. A group of the second level has 10 of them, and one of
        // the first level 10 of those.
        var perThird = printDetail ? 12 : 2;
        var thirds = Math.Max(1, blocks / perThird);
        var rows = thirds * 10;
        var flow = rig.Flow(rows).ReportHeader();
        var row = 0;
        for (var third = 0; third < thirds; third++)
        {
            var first = third % 100 == 0;
            var second = third % 10 == 0;
            if (third > 0)
            {
                flow.Close(3);
                if (second)
                {
                    flow.Close(2);
                    if (first)
                    {
                        flow.Close(1);
                    }
                }
            }

            if (first)
            {
                flow.Open(1, row, Math.Min(rows, row + 1000) - 1);
            }

            if (second)
            {
                flow.Open(2, row, Math.Min(rows, row + 100) - 1);
            }

            flow.Open(3, row, row + 9);
            for (var i = 0; i < 10; i++)
            {
                flow.Detail(row++);
            }
        }

        flow.Close(3).Close(2).Close(1);
        return (flow.ReportFooter().Done(), rig.Template);
    }

    [Fact]
    public void The_time_to_divide_into_pages_grows_in_step_with_the_number_of_blocks()
    {
        var result = LinearTime.AssertLinear(
            "divide a flow into pages",
            size: 100_000,
            create: blocks => Make(blocks).Flow,
            work: flow =>
            {
                var pages = Paginator.Paginate(
                    flow,
                    block => new LaidOutSection(block.Section, block.SectionIndex, Cells(1), []),
                    Cells(30),
                    Cells(1),
                    Cells(1),
                    new WarningCollector(),
                    CancellationToken.None);
                return pages.Count;
            });

        // A page holds about 25 rows under its headers, so the pages are far fewer than the blocks, and far more than one.
        Assert.InRange(result.Large, 3_000, 10_000);
        Assert.True(result.Large > result.Small * 5, $"{result.Small} and {result.Large} pages");
    }

    [Fact]
    public void The_time_to_divide_into_pages_grows_in_step_when_the_rows_are_not_printed()
    {
        // The same groups with no row on the page: the headers that go in and the footers that go out are the chains, and a chain is met once.
        var result = LinearTime.AssertLinear(
            "divide a flow whose rows are not printed",
            size: 100_000,
            create: blocks => Make(blocks, printDetail: false).Flow,
            work: flow =>
            {
                var pages = Paginator.Paginate(
                    flow,
                    block => new LaidOutSection(block.Section, block.SectionIndex, Cells(1), []),
                    Cells(30),
                    Cells(1),
                    Cells(1),
                    new WarningCollector(),
                    CancellationToken.None);
                return pages.Count;
            });

        Assert.InRange(result.Large, 1_000, 10_000);
        Assert.True(result.Large > result.Small * 5, $"{result.Small} and {result.Large} pages");
    }

    [Fact]
    public void The_time_to_divide_into_pages_grows_in_step_when_every_page_leaves_headers_out()
    {
        // The headers are as tall as the body: no page has room for any of them with a row, so each page opens with a warning for each header
        // (two rows to a page).
        var rig = new PaginatorRig(
            3,
            Header(1, Cells(10), repeat: true),
            Header(2, Cells(10), repeat: true),
            Header(3, Cells(10), repeat: true),
            Detail(Cells(5)));

        var result = LinearTime.AssertLinear(
            "divide a flow whose headers are left out",
            size: 40_000,
            create: rows =>
            {
                var flow = rig.Flow(rows).Open(1, 0, rows - 1).Open(2, 0, rows - 1).Open(3, 0, rows - 1);
                for (var row = 0; row < rows; row++)
                {
                    flow.Detail(row);
                }

                return flow.Close(3).Close(2).Close(1).Done();
            },
            work: flow =>
            {
                var warnings = new WarningCollector();
                var pages = Paginator.Paginate(
                    flow,
                    block => new LaidOutSection(
                        block.Section,
                        block.SectionIndex,
                        block.Section.Kind == ReportSectionKind.Detail ? Cells(5) : Cells(10),
                        []),
                    Cells(10),
                    0,
                    0,
                    warnings,
                    CancellationToken.None);
                return (pages.Count, warnings.ToList().Sum(warning => warning.Count));
            });

        Assert.True(result.Large.Item1 > 15_000, $"{result.Large.Item1} pages");
        Assert.True(result.Large.Item2 > 50_000, $"{result.Large.Item2} warnings");
    }
}
