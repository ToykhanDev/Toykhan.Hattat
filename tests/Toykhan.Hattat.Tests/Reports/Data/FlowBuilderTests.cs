using System.Collections.ObjectModel;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>The sections that are printed, in the order that they are printed, with the rows and the groups that the layout asks for.</summary>
public class FlowBuilderTests
{
    private static ReportFlow Build(ReportTemplate template, ReportData data) =>
        FlowBuilder.Build(template, DataKit.Read(data, template));

    private static void AssertFlow(ReportFlow expected, ReportFlow actual, ReportTemplate template)
    {
        OrdinalAssert.Equal(FlowOf.Describe(expected).Split('\n'), FlowOf.Describe(actual).Split('\n'));
        Assert.Equal(expected.RowCount, actual.RowCount);
        Assert.Empty(FlowOf.Problems(actual, template));
    }

    // A template of two groups (a, b) with the sections that it is given, and a table of four rows: the sorted rows are x1, x1, x2 and y1.
    private static ReportTemplate TwoGroups(params (ReportSectionKind Kind, int Level, bool Print)[] sections) =>
        DataKit.Keys(["a", "b"], [], sections.Select(section => DataKit.Section(section.Kind, section.Level, section.Print)).ToArray());

    private static ReportData TwoGroupsData() =>
        DataKit.Table(["a", "b"], ["y", 1], ["x", 1], ["x", 2], ["x", 1]);

    private static readonly (ReportSectionKind, int, bool)[] Everything =
    [
        (ReportSectionKind.ReportHeader, 0, true),
        (ReportSectionKind.PageHeader, 0, true),
        (ReportSectionKind.GroupHeader, 1, true),
        (ReportSectionKind.GroupHeader, 2, true),
        (ReportSectionKind.Detail, 0, true),
        (ReportSectionKind.GroupFooter, 2, true),
        (ReportSectionKind.GroupFooter, 1, true),
        (ReportSectionKind.ReportFooter, 0, true),
        (ReportSectionKind.PageFooter, 0, true),
    ];

    [Fact]
    public void The_flow_of_the_acceptance_layout()
    {
        var template = AcceptanceSample.Template();

        var flow = Build(template, AcceptanceSample.Data());

        AssertFlow(AcceptanceSample.Flow(template), flow, template);
        Assert.Equal(AcceptanceSample.RowCount, flow.RowCount);
    }

    [Fact]
    public void An_outer_change_opens_the_inner_groups_again()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, TwoGroupsData());

        // Rows in order: x1 x1 x2 (sorted by a and b, and the two x1 rows keep their order) and y1. The inner group b = 1 is opened again for y.
        var expected = FlowOf.For(template, 4)
            .ReportHeader()
            .Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
            .Open(1, 3, 3).Open(2, 3, 3).Detail(3).Close(2).Close(1)
            .ReportFooter()
            .Done();
        AssertFlow(expected, flow, template);
        Assert.Equal(3, flow.Body.Count(block => block.Section is { Kind: ReportSectionKind.GroupHeader, GroupLevel: 2 }));
        Assert.Equal(2, flow.Body.Count(block => block.Section is { Kind: ReportSectionKind.GroupHeader, GroupLevel: 1 }));
    }

    [Fact]
    public void Sections_that_are_not_printed_are_not_in_the_flow()
    {
        var template = TwoGroups(
            (ReportSectionKind.ReportHeader, 0, false),
            (ReportSectionKind.PageHeader, 0, false),
            (ReportSectionKind.GroupHeader, 1, true),
            (ReportSectionKind.GroupHeader, 2, false),
            (ReportSectionKind.Detail, 0, true),
            (ReportSectionKind.GroupFooter, 2, true),
            (ReportSectionKind.GroupFooter, 1, false),
            (ReportSectionKind.ReportFooter, 0, true));

        var flow = Build(template, TwoGroupsData());

        var expected = FlowOf.For(template, 4)
            .ReportHeader()
            .Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
            .Open(1, 3, 3).Open(2, 3, 3).Detail(3).Close(2).Close(1)
            .ReportFooter()
            .Done();
        AssertFlow(expected, flow, template);
        Assert.Null(flow.ReportHeader);
        Assert.All(flow.Body, block => Assert.True(block.Section.Print));
        Assert.DoesNotContain(flow.Body, block => block.Section is { Kind: ReportSectionKind.GroupHeader, GroupLevel: 2 });
        Assert.DoesNotContain(flow.Body, block => block.Section is { Kind: ReportSectionKind.GroupFooter, GroupLevel: 1 });
    }

    [Fact]
    public void A_group_header_that_is_not_printed_has_no_block_and_the_group_is_there_all_the_same_for_the_blocks_that_are_in_it()
    {
        var template = TwoGroups(
            (ReportSectionKind.GroupHeader, 1, false),
            (ReportSectionKind.GroupHeader, 2, false),
            (ReportSectionKind.Detail, 0, true),
            (ReportSectionKind.GroupFooter, 1, true));

        var flow = Build(template, TwoGroupsData());

        // The details of the first group of level 1 (rows 0 to 2) are in two groups of level 2 and the one group of level 1; the header of none is a
        // block, and the group of each has none (its sums are still asked for through the blocks that are in it).
        var details = flow.Body.Where(block => block.Section.Kind == ReportSectionKind.Detail).ToArray();
        Assert.Equal(4, details.Length);
        Assert.All(details, detail => Assert.All(detail.Inside, group => Assert.Null(group.Header)));
        Assert.Same(details[0].Inside[0], details[2].Inside[0]);
        Assert.Same(details[0].Inside[1], details[1].Inside[1]);
        Assert.NotSame(details[1].Inside[1], details[2].Inside[1]);
        Assert.NotSame(details[2].Inside[0], details[3].Inside[0]);
        var footers = flow.Body.Where(block => block.Section.Kind == ReportSectionKind.GroupFooter).ToArray();
        Assert.Equal(2, footers.Length);
        Assert.Same(details[0].Inside[0], footers[0].Inside[0]);
        AssertFlow(
            FlowOf.For(template, 4).Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
                .Open(1, 3, 3).Open(2, 3, 3).Detail(3).Close(2).Close(1).Done(),
            flow,
            template);
    }

    [Fact]
    public void A_group_header_is_a_block_of_the_flow_and_the_header_of_its_group()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, TwoGroupsData());

        var detail = flow.Body.First(block => block.Section.Kind == ReportSectionKind.Detail);
        Assert.Equal(2, detail.Inside.Count);
        Assert.Same(flow.Body[0], detail.Inside[0].Header);
        Assert.Same(flow.Body[1], detail.Inside[1].Header);
        Assert.Equal(ReportSectionKind.GroupHeader, flow.Body[0].Section.Kind);
        // The header of level 2 is in the group of level 1, and the header of level 1 is in no group.
        Assert.Empty(flow.Body[0].Inside);
        Assert.Same(detail.Inside[0], Assert.Single(flow.Body[1].Inside));
    }

    [Fact]
    public void No_rows_give_the_report_footer_only()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, DataKit.Table(["a", "b"]));

        // With no row there is no group, no detail: the report header and the report footer, with no row for the values and the range 0..-1.
        var expected = FlowOf.For(template, 0).ReportHeader().ReportFooter().Done();
        AssertFlow(expected, flow, template);
        Assert.Equal(0, flow.RowCount);
        var header = Assert.IsType<FlowBlock>(flow.ReportHeader);
        Assert.Equal((-1, 0, -1), (header.ValueRow, header.FirstRow, header.LastRow));
        var footer = Assert.Single(flow.Body);
        Assert.Equal(ReportSectionKind.ReportFooter, footer.Section.Kind);
        Assert.Equal((-1, 0, -1), (footer.ValueRow, footer.FirstRow, footer.LastRow));
        Assert.Empty(footer.Inside);
    }

    [Fact]
    public void No_rows_and_no_report_footer_give_a_flow_with_nothing_in_its_body()
    {
        var template = TwoGroups(
            (ReportSectionKind.ReportHeader, 0, false),
            (ReportSectionKind.Detail, 0, true),
            (ReportSectionKind.ReportFooter, 0, false));

        var flow = Build(template, DataKit.Table(["a", "b"]));

        Assert.Null(flow.ReportHeader);
        Assert.Empty(flow.Body);
        Assert.Equal(0, flow.RowCount);
    }

    [Fact]
    public void The_report_header_has_the_first_row_and_the_report_footer_the_last_and_both_have_the_whole_report()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, TwoGroupsData());

        var header = Assert.IsType<FlowBlock>(flow.ReportHeader);
        var footer = flow.Body[^1];
        Assert.Equal((0, 0, 3), (header.ValueRow, header.FirstRow, header.LastRow));
        Assert.Equal((3, 0, 3), (footer.ValueRow, footer.FirstRow, footer.LastRow));
        Assert.Empty(header.Inside);
        Assert.Empty(footer.Inside);
        Assert.Equal(4, flow.RowCount);
    }

    [Fact]
    public void A_template_without_groups_has_its_details_in_no_group()
    {
        var template = DataKit.Keys(
            [],
            ["n"],
            DataKit.Section(ReportSectionKind.ReportHeader),
            DataKit.Section(ReportSectionKind.Detail),
            DataKit.Section(ReportSectionKind.ReportFooter));

        var flow = Build(template, DataKit.Table(["n"], [3], [1], [2]));

        AssertFlow(FlowOf.For(template, 3).ReportHeader().Detail(0).Detail(1).Detail(2).ReportFooter().Done(), flow, template);
        Assert.All(flow.Body, block => Assert.Empty(block.Inside));
    }

    [Fact]
    public void A_template_that_has_no_detail_has_the_groups_alone()
    {
        var template = TwoGroups(
            (ReportSectionKind.GroupHeader, 1, true),
            (ReportSectionKind.GroupFooter, 1, true));

        var flow = Build(template, TwoGroupsData());

        var expected = FlowOf.For(template, 4)
            .Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
            .Open(1, 3, 3).Open(2, 3, 3).Detail(3).Close(2).Close(1)
            .Done();
        AssertFlow(expected, flow, template);
        Assert.Equal(4, flow.Body.Count);
    }

    [Fact]
    public void The_footer_of_a_group_has_the_last_row_of_the_group_and_its_range_and_the_header_has_the_first()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, TwoGroupsData());

        // Body: 0 header 1 (x), 1 header 2 (x1), 2 detail, 3 detail, 4 footer 2, 5 header 2 (x2), 6 detail, 7 footer 2, 8 footer 1, ...
        Assert.Equal(("GroupHeader 1 s2 row 0 of 0..2 in []"), Line(flow.Body[0]));
        Assert.Equal(("GroupHeader 2 s3 row 0 of 0..1 in [1]"), Line(flow.Body[1]));
        Assert.Equal(("GroupFooter 2 s5 row 1 of 0..1 in [1 2]"), Line(flow.Body[4]));
        Assert.Equal(("GroupHeader 2 s3 row 2 of 2..2 in [1]"), Line(flow.Body[5]));
        Assert.Equal(("GroupFooter 1 s6 row 2 of 0..2 in [1]"), Line(flow.Body[8]));

        static string Line(FlowBlock block) => string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{block.Section.Kind} {block.Section.GroupLevel} s{block.SectionIndex} row {block.ValueRow} of {block.FirstRow}..{block.LastRow} in "
            + $"[{string.Join(' ', block.Inside.Select(group => group.Level))}]");
    }

    [Fact]
    public void The_lists_of_groups_of_the_blocks_cannot_be_changed()
    {
        var template = TwoGroups(Everything);

        var flow = Build(template, TwoGroupsData());

        // A list that is a read-only wrapper cannot be changed by whoever holds it, and cannot be cast to an array that can.
        foreach (var block in flow.Body.Append(flow.ReportHeader!))
        {
            Assert.IsType<ReadOnlyCollection<FlowGroup>>(block.Inside);
        }
    }

    [Fact]
    public void A_report_with_a_group_of_one_row_and_one_of_many_has_each_group_once()
    {
        var template = TwoGroups(Everything);
        var rows = Enumerable.Range(0, 7).Select(i => new object?[] { i < 6 ? "x" : "y", i % 2 }).ToArray();

        var flow = Build(template, DataKit.Table(["a", "b"], rows));

        Assert.Empty(FlowOf.Problems(flow, template));
        Assert.Equal(7, flow.Body.Count(block => block.Section.Kind == ReportSectionKind.Detail));
    }

    // ---- any template, any data -------------------------------------------------------------------------------------------------

    private static ReportTemplate RandomTemplate(Random random, int groups)
    {
        var sections = new List<ReportSection>();
        void Maybe(ReportSectionKind kind, int level)
        {
            if (random.Next(0, 10) < 8)
            {
                sections.Add(DataKit.Section(kind, level, random.Next(0, 10) < 8));
            }
        }

        Maybe(ReportSectionKind.ReportHeader, 0);
        Maybe(ReportSectionKind.ReportFooter, 0);
        Maybe(ReportSectionKind.Detail, 0);
        Maybe(ReportSectionKind.PageHeader, 0);
        Maybe(ReportSectionKind.PageFooter, 0);
        for (var level = 1; level <= groups; level++)
        {
            Maybe(ReportSectionKind.GroupHeader, level);
            Maybe(ReportSectionKind.GroupFooter, level);
        }

        // The order of the sections does not matter to the flow.
        var shuffled = sections.OrderBy(_ => random.Next()).ToArray();
        return new ReportTemplate
        {
            PageSize = PageSize.A4,
            Groups = Enumerable.Range(1, groups).Select(level => new ReportSortKey("g" + level, random.Next(0, 2) == 0)).ToArray(),
            Sorting = random.Next(0, 3) switch
            {
                0 => [],
                1 => [new ReportSortKey("s", random.Next(0, 2) == 0)],
                _ => [new ReportSortKey("s", random.Next(0, 2) == 0), new ReportSortKey("t", random.Next(0, 2) == 0)],
            },
            Sections = shuffled,
        };
    }

    private static object? Small(Random random) => random.Next(0, 6) switch
    {
        0 => null,
        1 => 0,
        2 => 1,
        3 => 2,
        4 => "a",
        _ => "b",
    };

    [Fact]
    public void The_flow_is_right_for_any_template_and_any_data()
    {
        // 1,500 templates (0 to 3 groups, 0 to 2 sorting columns, each going up or down, every section there or not, printed or not) and tables
        // (0 to 30 rows) from a seed that is fixed; half of the tables have a few values of the same type in each key, and the other half have
        // values of mixed types (so that a 1 of two types is one value), and the texts are told apart by code units or by a comparer that does not
        // read the case. The flow is checked by what the contract says of a flow (FlowOf.Problems), which does not read the rows, and by the rows,
        // as the data gave them and not as the sorting put them: the rows are in the order that a stable sorting by the keys, in their direction,
        // gives (groups first), two details are in the same group of a level exactly when the keys of the rows are equal from the first level to it,
        // and the groups of a level are as many as the different beginnings of the keys that the rows have.
        var random = new Random(20261217);
        var columns = new[] { "g1", "g2", "g3", "s", "t" };
        for (var round = 0; round < 1500; round++)
        {
            var groups = random.Next(0, 4);
            var template = RandomTemplate(random, groups);
            var rowCount = random.Next(0, 31);
            var mixed = random.Next(0, 2) == 0;
            var rows = Enumerable.Range(0, rowCount)
                .Select(_ => Enumerable.Range(0, columns.Length).Select(_ => mixed ? DataKit.Mixed(random) : Small(random)).ToArray())
                .ToArray();
            var textComparer = random.Next(0, 2) == 0 ? null : StringComparer.OrdinalIgnoreCase;
            var data = DataKit.Table(columns, rows);

            var sorted = DataKit.Read(data, template, DataKit.Options(comparer: textComparer));
            var flow = FlowBuilder.Build(template, sorted);

            var problems = FlowOf.Problems(flow, template);
            Assert.True(problems.Count == 0, $"Round {round}: {string.Join(" | ", problems)}");

            // The keys of the template, groups first, and the value of each in each row of the data.
            var comparer = new CellComparer(textComparer);
            var keys = template.Groups.Concat(template.Sorting)
                .Select(key => (Cells: rows.Select(row => CellValue.Of(row[Array.IndexOf(columns, key.Column)])).ToArray(), key.Descending))
                .ToArray();

            // The order: a stable sorting of the places of the data by the first key and then by each of the others, as LINQ gives it.
            IEnumerable<int> expected = Enumerable.Range(0, rowCount);
            for (var key = 0; key < keys.Length; key++)
            {
                var cells = keys[key].Cells;
                var ordered = expected as IOrderedEnumerable<int>;
                expected = (key, keys[key].Descending) switch
                {
                    (0, false) => expected.OrderBy(place => cells[place], comparer),
                    (0, true) => expected.OrderByDescending(place => cells[place], comparer),
                    (_, false) => ordered!.ThenBy(place => cells[place], comparer),
                    (_, true) => ordered!.ThenByDescending(place => cells[place], comparer),
                };
            }

            var order = expected.ToArray();
            Assert.True(
                order.SequenceEqual(Enumerable.Range(0, rowCount).Select(sorted.DataIndex)),
                $"Round {round}: the rows are not in the order of the keys.");

            // Two rows of the data are in the same group of a level when none of the keys from the first to that level tells them apart.
            bool Same(int left, int right, int level) =>
                Enumerable.Range(0, level).All(key => comparer.Compare(keys[key].Cells[left], keys[key].Cells[right]) == 0);

            var details = flow.Body.Where(block => block.Section.Kind == ReportSectionKind.Detail).ToArray();
            for (var i = 0; i + 1 < details.Length; i++)
            {
                var left = sorted.DataIndex(details[i].ValueRow);
                var right = sorted.DataIndex(details[i + 1].ValueRow);
                for (var level = 1; level <= groups; level++)
                {
                    var same = ReferenceEquals(details[i].Inside[level - 1], details[i + 1].Inside[level - 1]);
                    Assert.True(same == Same(left, right, level), $"Round {round}: the details {i} and {i + 1} at level {level}.");
                }
            }

            // The number of the groups of each level is the number of the different beginnings (the keys up to the level) in the rows of the data.
            for (var level = 1; level <= groups; level++)
            {
                var firsts = new List<int>();
                foreach (var place in Enumerable.Range(0, rowCount))
                {
                    if (!firsts.Any(first => Same(first, place, level)))
                    {
                        firsts.Add(place);
                    }
                }

                var printsHeader = Prints(template, ReportSectionKind.GroupHeader, level);
                var printsFooter = Prints(template, ReportSectionKind.GroupFooter, level);
                Assert.True(
                    CountOf(flow, ReportSectionKind.GroupHeader, level) == (printsHeader ? firsts.Count : 0),
                    $"Round {round}: the headers of level {level}.");
                Assert.True(
                    CountOf(flow, ReportSectionKind.GroupFooter, level) == (printsFooter ? firsts.Count : 0),
                    $"Round {round}: the footers of level {level}.");
            }
        }

        static bool Prints(ReportTemplate template, ReportSectionKind kind, int level) =>
            template.Sections.Any(section => section.Kind == kind && section.GroupLevel == level && section.Print);

        static int CountOf(ReportFlow flow, ReportSectionKind kind, int level) =>
            flow.Body.Count(block => block.Section.Kind == kind && block.Section.GroupLevel == level);
    }
}
