using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class FlowOfTests
{
    // The flow of the acceptance layout as the design shows it, a line for each block: its place in the body, the kind and level of its section, the
    // place of the section, the row of its values, its range of rows, and the groups that it is in (level#which group of the level@the place of its
    // header).
    private static readonly string[] AcceptanceLines =
    [
        "rows 8",
        "0: GroupHeader 1 s1 row 0 of 0..5 in []",
        "1: GroupHeader 2 s2 row 0 of 0..5 in [1#1@0]",
        "2: GroupHeader 3 s3 row 0 of 0..2 in [1#1@0 2#1@1]",
        "3: Detail s4 row 0 of 0..0 in [1#1@0 2#1@1 3#1@2]",
        "4: Detail s4 row 1 of 1..1 in [1#1@0 2#1@1 3#1@2]",
        "5: Detail s4 row 2 of 2..2 in [1#1@0 2#1@1 3#1@2]",
        "6: GroupHeader 3 s3 row 3 of 3..4 in [1#1@0 2#1@1]",
        "7: Detail s4 row 3 of 3..3 in [1#1@0 2#1@1 3#2@6]",
        "8: Detail s4 row 4 of 4..4 in [1#1@0 2#1@1 3#2@6]",
        "9: GroupHeader 3 s3 row 5 of 5..5 in [1#1@0 2#1@1]",
        "10: Detail s4 row 5 of 5..5 in [1#1@0 2#1@1 3#3@9]",
        "11: GroupFooter 2 s5 row 5 of 0..5 in [1#1@0 2#1@1]",
        "12: GroupHeader 1 s1 row 6 of 6..7 in []",
        "13: GroupHeader 2 s2 row 6 of 6..7 in [1#2@12]",
        "14: GroupHeader 3 s3 row 6 of 6..7 in [1#2@12 2#2@13]",
        "15: Detail s4 row 6 of 6..6 in [1#2@12 2#2@13 3#4@14]",
        "16: Detail s4 row 7 of 7..7 in [1#2@12 2#2@13 3#4@14]",
        "17: GroupFooter 2 s5 row 7 of 6..7 in [1#2@12 2#2@13]",
    ];

    private static string[] Lines(ReportFlow flow) => FlowOf.Describe(flow).Split('\n');

    [Fact]
    public void FlowOf_builds_the_flow_of_the_acceptance_layout()
    {
        var flow = FlowOf.AcceptanceLayout();

        OrdinalAssert.Equal(AcceptanceLines, Lines(flow));
        Assert.Equal(AcceptanceSample.RowCount, flow.RowCount);
        Assert.Null(flow.ReportHeader);
    }

    [Fact]
    public void The_acceptance_flow_can_be_made_over_the_sections_of_a_template_that_is_given()
    {
        var template = AcceptanceSample.Template();

        var flow = AcceptanceSample.Flow(template);

        OrdinalAssert.Equal(AcceptanceLines, Lines(flow));
        Assert.All(flow.Body, block => Assert.Same(template.Sections[block.SectionIndex], block.Section));
        Assert.Empty(FlowOf.Problems(flow, template));
    }

    [Fact]
    public void The_template_of_the_acceptance_layout_is_right()
    {
        using var fonts = TestFonts.Collection();

        Assert.Empty(TemplateValidator.Validate(AcceptanceSample.Template(), fonts));
    }

    [Fact]
    public void The_sections_of_the_acceptance_template_are_at_the_places_that_are_named()
    {
        var sections = AcceptanceSample.Template().Sections;

        (ReportSectionKind Kind, int Level) Of(int place) => (sections[place].Kind, sections[place].GroupLevel);

        Assert.Equal((ReportSectionKind.PageHeader, 0), Of(AcceptanceSample.PageHeader));
        Assert.Equal((ReportSectionKind.GroupHeader, 1), Of(AcceptanceSample.Form));
        Assert.Equal((ReportSectionKind.GroupHeader, 2), Of(AcceptanceSample.ListHeader));
        Assert.Equal((ReportSectionKind.GroupHeader, 3), Of(AcceptanceSample.ShelfHeader));
        Assert.Equal((ReportSectionKind.Detail, 0), Of(AcceptanceSample.Book));
        Assert.Equal((ReportSectionKind.GroupFooter, 2), Of(AcceptanceSample.ListFooter));
        Assert.Equal((ReportSectionKind.PageFooter, 0), Of(AcceptanceSample.PageFooter));
        Assert.True(sections[AcceptanceSample.ListHeader].StartOnNewPage);
        Assert.True(sections[AcceptanceSample.ListHeader].RepeatOnEveryPage);
    }

    [Fact]
    public void The_data_of_the_acceptance_layout_put_in_order_makes_the_groups_of_its_flow()
    {
        var data = AcceptanceSample.Data();
        var columns = data.Columns.ToList();
        var rows = ReadRows(data)
            .OrderBy(row => (string)row[columns.IndexOf("order")]!, StringComparer.Ordinal)
            .ThenBy(row => (string)row[columns.IndexOf("list")]!, StringComparer.Ordinal)
            .ThenBy(row => (string)row[columns.IndexOf("shelf")]!, StringComparer.Ordinal)
            .ThenBy(row => (string)row[columns.IndexOf("title")]!, StringComparer.Ordinal)
            .ToList();
        var flow = AcceptanceSample.Flow();
        Assert.Equal(flow.RowCount, rows.Count);

        // The titles run from A to H.
        OrdinalAssert.Equal(
            ["A", "B", "C", "D", "E", "F", "G", "H"],
            rows.Select(row => ((string)row[columns.IndexOf("title")]!)[..1]));

        string[] Key(int row, int level) =>
            new[] { "order", "list", "shelf" }.Take(level).Select(name => (string)rows[row][columns.IndexOf(name)]!).ToArray();

        foreach (var block in flow.Body.Where(block => block.Section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.GroupFooter))
        {
            var level = block.Section.GroupLevel;
            for (var row = block.FirstRow; row <= block.LastRow; row++)
            {
                OrdinalAssert.Equal(Key(block.FirstRow, level), Key(row, level));
            }

            if (block.FirstRow > 0)
            {
                Assert.NotEqual(string.Join("/", Key(block.FirstRow, level)), string.Join("/", Key(block.FirstRow - 1, level)));
            }

            if (block.LastRow < rows.Count - 1)
            {
                Assert.NotEqual(string.Join("/", Key(block.LastRow, level)), string.Join("/", Key(block.LastRow + 1, level)));
            }
        }
    }

    private static List<object?[]> ReadRows(ReportData data) => data.Rows.Select(row => row.ToArray()).ToList();

    [Fact]
    public void A_group_is_one_object_for_all_its_blocks()
    {
        var flow = FlowOf.AcceptanceLayout();

        // The groups of the order A: the same object in every block that is in it, and the header of the group is the block of its header.
        var order = flow.Body[1].Inside[0];
        Assert.Same(flow.Body[0], order.Header);
        Assert.All(flow.Body.Skip(1).Take(11), block => Assert.Same(order, block.Inside[0]));
        Assert.NotSame(order, flow.Body[13].Inside[0]);
        Assert.Equal(1, order.Level);

        var list = flow.Body[2].Inside[1];
        Assert.Same(flow.Body[1], list.Header);
        Assert.Equal(2, list.Level);
        Assert.All(flow.Body.Skip(2).Take(10), block => Assert.Same(list, block.Inside[1]));

        // The shelves are three groups of one level, and the details of a shelf share theirs.
        var shelves = new[] { flow.Body[3].Inside[2], flow.Body[7].Inside[2], flow.Body[10].Inside[2] };
        Assert.Equal(3, shelves.Distinct().Count());
        Assert.Same(shelves[0], flow.Body[5].Inside[2]);
        Assert.Same(shelves[1], flow.Body[8].Inside[2]);
        Assert.Same(flow.Body[6], shelves[1].Header);
    }

    [Fact]
    public void A_block_is_the_same_as_another_only_when_it_is_the_same_object()
    {
        var template = AcceptanceSample.Template();
        var one = new FlowBlock(template.Sections[AcceptanceSample.Book], AcceptanceSample.Book, 2, 2, 2, []);
        var same = new FlowBlock(template.Sections[AcceptanceSample.Book], AcceptanceSample.Book, 2, 2, 2, []);

        Assert.False(one.Equals(same));
        Assert.True(one.Equals(one));
        Assert.NotEqual(one, same);
        Assert.Single(new HashSet<FlowBlock> { one, one });
        Assert.Equal(2, new HashSet<FlowBlock> { one, same }.Count);
    }

    [Fact]
    public void A_group_is_the_same_as_another_only_when_it_is_the_same_object()
    {
        Assert.NotEqual(new FlowGroup(2), new FlowGroup(2));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => new FlowGroup(0));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => new FlowGroup(4));
        Assert.Equal(3, new FlowGroup(3).Level);
        Assert.Null(new FlowGroup(1).Header);
    }

    [Fact]
    public void A_block_is_written_with_its_kind_its_place_its_row_and_its_range_and_not_with_its_groups()
    {
        var block = FlowOf.AcceptanceLayout().Body[11];

        OrdinalAssert.Equal(["GroupFooter Sections[5] row 5 of 0..5"], [block.ToString()]);
    }

    [Fact]
    public void Inside_has_the_groups_that_a_repeated_header_is_chosen_from_from_the_outer_to_the_inner()
    {
        var flow = FlowOf.AcceptanceLayout();
        var levels = flow.Body.Select(block => string.Join(",", block.Inside.Select(group => group.Level))).ToArray();

        // A detail has all the levels; a footer of level l has 1 to l; a header of level l has 1 to l - 1.
        OrdinalAssert.Equal(
            [
                string.Empty, "1", "1,2", "1,2,3", "1,2,3", "1,2,3", "1,2", "1,2,3", "1,2,3", "1,2", "1,2,3", "1,2",
                string.Empty, "1", "1,2", "1,2,3", "1,2,3", "1,2",
            ],
            levels);
    }

    [Fact]
    public void The_page_header_and_the_page_footer_are_not_in_the_flow()
    {
        var flow = FlowOf.AcceptanceLayout();

        Assert.DoesNotContain(flow.Body, block => block.Section.Kind is ReportSectionKind.PageHeader or ReportSectionKind.PageFooter);
        Assert.DoesNotContain(flow.Body, block => block.Section.Kind == ReportSectionKind.ReportHeader);
    }

    [Fact]
    public void A_section_that_is_not_printed_is_not_in_the_flow_and_its_group_is_there_without_a_header()
    {
        var template = TemplateSamples.EditSection(
            AcceptanceSample.Template(),
            AcceptanceSample.ShelfHeader,
            section => section with { Print = false });

        var flow = AcceptanceSample.Flow(template);

        Assert.DoesNotContain(flow.Body, block => block.Section.GroupLevel == 3 && block.Section.Kind == ReportSectionKind.GroupHeader);
        Assert.Equal(14, flow.Body.Count);
        var detail = flow.Body.First(block => block.Section.Kind == ReportSectionKind.Detail);
        Assert.Equal(3, detail.Inside.Count);
        Assert.Null(detail.Inside[2].Header);
        Assert.NotNull(detail.Inside[1].Header);
        Assert.Empty(FlowOf.Problems(flow, template));
    }

    [Fact]
    public void A_report_that_has_no_row_has_the_report_header_and_the_report_footer_with_no_row_and_an_empty_range()
    {
        var template = TemplateSamples.Valid();

        var flow = FlowOf.For(template, 0).ReportHeader().ReportFooter().Done();

        OrdinalAssert.Equal(
            [
                "rows 0",
                "R: ReportHeader s0 row -1 of 0..-1 in []",
                "0: ReportFooter s5 row -1 of 0..-1 in []",
            ],
            Lines(flow));
        Assert.Empty(FlowOf.Problems(flow, template));
    }

    [Fact]
    public void The_report_header_and_the_report_footer_have_the_whole_report_for_their_range_and_its_first_and_last_row_for_their_values()
    {
        var template = TemplateSamples.Valid();

        var flow = FlowOf.For(template, 5)
            .ReportHeader()
            .Open(1, 0, 4).Detail(0).Detail(1).Detail(2).Detail(3).Detail(4).Close(1)
            .ReportFooter()
            .Done();

        OrdinalAssert.Equal(
            [
                "rows 5",
                "R: ReportHeader s0 row 0 of 0..4 in []",
                "0: GroupHeader 1 s2 row 0 of 0..4 in []",
                "1: Detail s3 row 0 of 0..0 in [1#1@0]",
                "2: Detail s3 row 1 of 1..1 in [1#1@0]",
                "3: Detail s3 row 2 of 2..2 in [1#1@0]",
                "4: Detail s3 row 3 of 3..3 in [1#1@0]",
                "5: Detail s3 row 4 of 4..4 in [1#1@0]",
                "6: GroupFooter 1 s4 row 4 of 0..4 in [1#1@0]",
                "7: ReportFooter s5 row 4 of 0..4 in []",
            ],
            Lines(flow));
        Assert.Empty(FlowOf.Problems(flow, template));
    }

    [Fact]
    public void A_report_header_or_a_report_footer_that_is_not_printed_is_not_in_the_flow()
    {
        var template = TemplateSamples.EditSection(
            TemplateSamples.EditSection(TemplateSamples.Valid(), TemplateSamples.ReportHeader, section => section with { Print = false }),
            TemplateSamples.ReportFooter,
            section => section with { Print = false });

        var flow = FlowOf.For(template, 0).ReportHeader().ReportFooter().Done();

        Assert.Null(flow.ReportHeader);
        Assert.Empty(flow.Body);
        Assert.Equal(0, flow.RowCount);
    }

    [Fact]
    public void A_report_that_has_no_groups_has_details_that_have_no_groups()
    {
        var template = TemplateSamples.Valid() with { Groups = [], Sections = [TemplateSamples.Section(ReportSectionKind.Detail, 0, 7)] };

        var flow = FlowOf.For(template, 2).Detail(0).Detail(1).Done();

        OrdinalAssert.Equal(
            ["rows 2", "0: Detail s0 row 0 of 0..0 in []", "1: Detail s0 row 1 of 1..1 in []"],
            Lines(flow));
    }

    [Fact]
    public void The_flow_is_not_changed_by_what_the_builder_does_after_it()
    {
        var builder = FlowOf.For(TemplateSamples.Valid(), 1).Open(1, 0, 0).Detail(0).Close(1);
        var flow = builder.Done();
        var before = FlowOf.Describe(flow);

        builder.ReportFooter();

        OrdinalAssert.Equal([before], [FlowOf.Describe(flow)]);
        Assert.Equal(3, flow.Body.Count);
    }

    [Fact]
    public void The_builder_refuses_what_a_flow_cannot_be()
    {
        var template = AcceptanceSample.Template();

        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(2, 0, 2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(1, 0, 2).Open(1, 0, 2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(1, 0, 2).Open(2, 0, 2).Open(3, 0, 2).Open(4, 0, 2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Detail(0));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(1, 0, 2).Close(2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(1, 0, 2).ReportFooter());
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 3).Open(1, 0, 2).Done());
        Assert.Throws<ArgumentOutOfRangeException>("lastRow", () => FlowOf.For(template, 3).Open(1, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>("lastRow", () => FlowOf.For(template, 3).Open(1, 2, 1));
        Assert.Throws<ArgumentOutOfRangeException>("row", () => FlowOf.For(template, 3).Open(1, 0, 2).Open(2, 0, 2).Open(3, 0, 2).Detail(3));
    }

    [Fact]
    public void The_check_of_a_flow_finds_nothing_in_a_flow_that_is_right_and_something_in_every_flow_that_is_not()
    {
        var template = AcceptanceSample.Template();
        var good = AcceptanceSample.Flow(template);
        Assert.Empty(FlowOf.Problems(good, template));

        var detail = good.Body[3];
        var footer = good.Body[11];

        // A detail that is not in all the groups, and one whose row of values is not its row.
        AssertProblem(Replace(good, 3, detail with { Inside = detail.Inside.Take(2).ToArray() }), template, "Body[3]");
        AssertProblem(Replace(good, 3, detail with { ValueRow = 1 }), template, "Body[3]");

        // A group footer whose row of values is the first row of the group and not the last.
        AssertProblem(Replace(good, 11, footer with { ValueRow = 0 }), template, "Body[11]");

        // A section that is not the section of the template at its place, and one that is the page header.
        AssertProblem(Replace(good, 3, detail with { SectionIndex = AcceptanceSample.ShelfHeader }), template, "Body[3]");
        var pageHeader = good.Body[0] with { Section = template.Sections[AcceptanceSample.PageHeader], SectionIndex = AcceptanceSample.PageHeader };
        AssertProblem(
            Replace(good, 0, pageHeader),
            template,
            "Body[0]");

        // A header of a group that is not a block of the body.
        var fresh = AcceptanceSample.Flow(template);
        var group = fresh.Body[3].Inside[2];
        group.Header = new FlowBlock(template.Sections[AcceptanceSample.ShelfHeader], AcceptanceSample.ShelfHeader, 0, 0, 2, fresh.Body[2].Inside);
        AssertProblem(fresh, template, "Body[3]");

        // A group that has no header where the template prints one.
        var headless = AcceptanceSample.Flow(template);
        headless.Body[3].Inside[2].Header = null;
        AssertProblem(headless, template, "Body[3]");

        // A report that has no rows and a detail.
        AssertProblem(new ReportFlow(null, [detail with { ValueRow = -1, FirstRow = 0, LastRow = -1 }], 0), template, "Body[0]");

        // A report that has rows and a report header of the wrong rows.
        var withHeader = TemplateSamples.Valid();
        var reportHeader = new FlowBlock(withHeader.Sections[TemplateSamples.ReportHeader], TemplateSamples.ReportHeader, 0, 0, 1, []);
        AssertProblem(new ReportFlow(reportHeader, [], 3), withHeader, "the report header");
    }

    // Flows that are wrong as a whole, each over the acceptance template and with the problem that the check has to tell: what a block does not show
    // by itself. The flow is made again for each, because the groups of a flow are objects that a change reaches.
    private static readonly Dictionary<string, (Func<ReportTemplate, ReportFlow> Make, string Fragment)> WrongFlows = BuildWrongFlows();

    public static TheoryData<string> WrongFlowNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in WrongFlows.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    private static Dictionary<string, (Func<ReportTemplate, ReportFlow> Make, string Fragment)> BuildWrongFlows()
    {
        var flows = new Dictionary<string, (Func<ReportTemplate, ReportFlow> Make, string Fragment)>(StringComparer.Ordinal);
        void Wrong(string name, string fragment, Func<ReportTemplate, ReportFlow> make) => flows.Add(name, (make, fragment));
        ReportFlow Without(ReportFlow flow, Func<FlowBlock, int, bool> drop) =>
            flow with { Body = flow.Body.Where((block, i) => !drop(block, i)).ToArray() };

        Wrong("a-detail-is-missing", "the details", t => Without(AcceptanceSample.Flow(t), (_, i) => i == 4));
        Wrong("a-footer-is-missing", "has 0 footer(s)", t => Without(AcceptanceSample.Flow(t), (_, i) => i == 11));
        Wrong("every-footer-is-missing", "footer(s)", t =>
            Without(AcceptanceSample.Flow(t), (b, _) => b.Section.Kind == ReportSectionKind.GroupFooter));
        Wrong("a-footer-is-there-twice", "has 2 footer(s)", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            return flow with { Body = [.. flow.Body.Take(12), flow.Body[11] with { }, .. flow.Body.Skip(12)] };
        });
        Wrong("a-detail-is-there-twice", "the details", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            return flow with { Body = [.. flow.Body.Take(4), flow.Body[4] with { }, .. flow.Body.Skip(4)] };
        });
        Wrong("details-are-out-of-order", "the details", t =>
        {
            var body = AcceptanceSample.Flow(t).Body.ToArray();
            (body[3], body[5]) = (body[5], body[3]);
            return new ReportFlow(null, body, AcceptanceSample.RowCount);
        });
        Wrong("only-the-first-document-is-there", "the details", t => Without(AcceptanceSample.Flow(t), (_, i) => i >= 12));
        Wrong("the-body-is-empty-and-there-are-rows", "the details", t => AcceptanceSample.Flow(t) with { Body = [] });
        Wrong("a-footer-comes-before-its-rows", "comes after the row", t =>
        {
            var body = AcceptanceSample.Flow(t).Body.ToList();
            var footer = body[11];
            body.RemoveAt(11);
            body.Insert(3, footer);
            return new ReportFlow(null, body, AcceptanceSample.RowCount);
        });
        Wrong("an-inner-group-is-not-opened-again-with-the-outer-group", "other groups outside it", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            var secondOrder = new FlowGroup(1) { Header = flow.Body[12] };
            var (list, shelf) = (flow.Body[3].Inside[1], flow.Body[3].Inside[2]);
            FlowGroup[] inside = [secondOrder, list, shelf];
            return flow with { Body = [.. flow.Body.Take(13), flow.Body[15] with { Inside = inside }, flow.Body[16] with { Inside = inside }] };
        });
        Wrong("a-header-tells-rows-that-are-not-those-of-its-details", "by its header", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            var body = flow.Body.ToArray();
            body[1] = body[1] with { LastRow = 7 };
            foreach (var block in body.Skip(2).Take(10))
            {
                block.Inside[1].Header = body[1];
            }

            return flow with { Body = body };
        });
        Wrong("a-footer-tells-rows-that-are-not-those-of-its-details", "by its footer", t =>
        {
            var body = AcceptanceSample.Flow(t).Body.ToArray();
            body[11] = body[11] with { FirstRow = 4 };
            return new ReportFlow(null, body, AcceptanceSample.RowCount);
        });
        Wrong("a-header-is-the-header-of-two-groups", "header of 2 groups", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            flow.Body[15].Inside[0].Header = flow.Body[0];
            return flow;
        });
        Wrong("a-header-block-is-there-twice-for-one-group", "header block(s)", t =>
        {
            var flow = AcceptanceSample.Flow(t);
            return flow with { Body = [.. flow.Body.Take(1), flow.Body[0] with { }, .. flow.Body.Skip(1)] };
        });

        return flows;
    }

    [Theory]
    [MemberData(nameof(WrongFlowNames))]
    public void A_flow_that_is_wrong_as_a_whole_is_found(string name)
    {
        var template = AcceptanceSample.Template();
        var (make, fragment) = WrongFlows[name];

        var problems = FlowOf.Problems(make(template), template);

        Assert.True(
            problems.Any(problem => problem.Contains(fragment, StringComparison.Ordinal)),
            $"{name}: wanted '{fragment}', got [{string.Join(" | ", problems)}]");
    }

    // A report that prints nothing but the headers of its groups (a summary): no detail and no footer is in a group, so no block lists a group in
    // the groups that it is in, and the groups are told by their headers alone.
    private static ReportTemplate OnlyHeaders(int levels, bool footer = false)
    {
        var template = TemplateSamples.EditSection(TemplateSamples.Valid(), TemplateSamples.Detail, section => section with { Print = false });
        template = TemplateSamples.EditSection(template, TemplateSamples.GroupFooter, section => section with { Print = footer });
        if (levels == 2)
        {
            template = TemplateSamples.AddSection(
                template with { Groups = [TemplateSamples.Key("shelf"), TemplateSamples.Key("author")] },
                TemplateSamples.Section(ReportSectionKind.GroupHeader, 2, 6, TemplateSamples.Column("author", heightMm: 5)));
        }

        return template;
    }

    // Six rows in two groups of the first level (rows 0..2 and 3..5) and, with two levels, in two groups of the second level in each (0..1 and 2,
    // 3 and 4..5).
    private static ReportFlow OnlyHeadersFlow(ReportTemplate template)
    {
        var builder = FlowOf.For(template, 6).ReportHeader();
        if (template.Groups.Count == 1)
        {
            builder.Open(1, 0, 2).Detail(0).Detail(1).Detail(2).Close(1).Open(1, 3, 5).Detail(3).Detail(4).Detail(5).Close(1);
        }
        else
        {
            builder.Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1);
            builder.Open(1, 3, 5).Open(2, 3, 3).Detail(3).Close(2).Open(2, 4, 5).Detail(4).Detail(5).Close(2).Close(1);
        }

        return builder.ReportFooter().Done();
    }

    private static readonly Dictionary<string, (int Levels, bool Footer, Func<ReportFlow, ReportFlow> Change, string Fragment)> OnlyHeadersWrong =
        new(StringComparer.Ordinal)
    {
        ["the-second-group-is-missing"] = (
            1, false,
            flow => flow with { Body = [flow.Body[0], flow.Body[2]] }, "end at row 2 and should end at row 5"),
        ["no-group-is-there"] = (
            1, false,
            flow => flow with { Body = [flow.Body[2]] }, "prints a header"),
        ["a-group-is-there-twice"] = (
            1, false,
            flow => flow with { Body = [flow.Body[0], flow.Body[0] with { }, flow.Body[1], flow.Body[2]] },
            "starts at row 0 and should start at row 3"),
        ["the-ranges-of-two-groups-overlap"] = (
            1, false,
            flow => flow with { Body = [flow.Body[0] with { LastRow = 5 }, flow.Body[1], flow.Body[2]] },
            "starts at row 3 and should start at row 6"),
        ["the-range-of-a-group-is-too-short"] = (
            1, false,
            flow => flow with { Body = [flow.Body[0] with { LastRow = 0 }, flow.Body[1], flow.Body[2]] },
            "starts at row 3 and should start at row 1"),
        ["a-group-of-the-second-level-is-missing"] = (
            2, false,
            flow => flow with { Body = flow.Body.Where((_, i) => i != 2).ToArray() },
            "end at row 1 and should end at row 2"),
        ["the-groups-of-the-second-level-overlap"] = (
            2, false,
            flow => flow with { Body = flow.Body.Select((block, i) => i == 1 ? block with { LastRow = 2 } : block).ToArray() },
            "starts at row 2 and should start at row 3"),
        ["no-group-of-the-second-level-is-there"] = (
            2, false,
            flow => flow with { Body = flow.Body.Where(block => block.Section.GroupLevel != 2).ToArray() },
            "prints a header"),
        // A header block of nobody is not a group where other blocks tell the groups of its level: the footer of the level does, and so does a header
        // of the level inside it.
        ["a-header-is-there-twice-where-the-footer-tells-the-groups"] = (
            1, true,
            flow => flow with { Body = [flow.Body[0], flow.Body[0] with { }, .. flow.Body.Skip(1)] },
            "header block(s)"),
        ["a-header-is-there-twice-where-the-header-inside-tells-the-groups"] = (
            2, false,
            flow => flow with { Body = [flow.Body[0], flow.Body[0] with { }, .. flow.Body.Skip(1)] },
            "header block(s)"),
    };

    public static TheoryData<string> OnlyHeadersWrongNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in OnlyHeadersWrong.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public void A_report_that_prints_only_the_headers_of_its_groups_is_right_as_the_builder_makes_it(int levels, bool footer)
    {
        var template = OnlyHeaders(levels, footer);

        Assert.Empty(FlowOf.Problems(OnlyHeadersFlow(template), template));
    }

    [Theory]
    [MemberData(nameof(OnlyHeadersWrongNames))]
    public void A_report_that_prints_only_the_headers_of_its_groups_is_checked_by_them(string name)
    {
        var (levels, footer, change, fragment) = OnlyHeadersWrong[name];
        var template = OnlyHeaders(levels, footer);

        var problems = FlowOf.Problems(change(OnlyHeadersFlow(template)), template);

        Assert.True(
            problems.Any(problem => problem.Contains(fragment, StringComparison.Ordinal)),
            $"{name}: wanted '{fragment}', got [{string.Join(" | ", problems)}]");
    }

    // A report that prints headers and footers of its groups and no detail, or the footers alone, or an inner header and an outer footer: the blocks
    // that tell its groups are the footers or the headers, and a flow that has lost the one that tells them has lost the groups, which no group
    // that is there shows. With the outer header not printed, the first level has no header block at all.
    private const int InnerHeader = 7; // the header of the second level that OnlyHeaders adds after the sections of the sample

    private static ReportTemplate Summary(int levels, bool outerHeader)
    {
        var template = OnlyHeaders(levels, footer: true);
        return outerHeader
            ? template
            : TemplateSamples.EditSection(template, TemplateSamples.GroupHeader, section => section with { Print = false });
    }

    private static ReportFlow WithoutBlocks(ReportFlow flow, Func<FlowBlock, bool> drop) =>
        flow with { Body = flow.Body.Where(block => !drop(block)).ToArray() };

    private static bool IsFooter(FlowBlock block) => block.Section.Kind == ReportSectionKind.GroupFooter;

    private static bool IsInnerHeaderOfTheFirstGroup(ReportFlow flow, FlowBlock block) =>
        block.Section.Kind == ReportSectionKind.GroupHeader && block.Section.GroupLevel == 2
        && ReferenceEquals(block.Inside[0], flow.Body.First(IsFooter).Inside[0]);

    private static readonly Dictionary<string, (int Levels, bool OuterHeader, Func<ReportFlow, ReportFlow> Change, string Fragment)> SummaryWrong =
        new(StringComparer.Ordinal)
    {
        ["no-footer-is-there-where-the-headers-and-the-footers-are-printed"] = (
            1, true, flow => WithoutBlocks(flow, IsFooter), "no group of level 1 is in it"),
        ["no-footer-is-there-and-the-second-header-is-gone-too"] = (
            1, true,
            flow =>
            {
                var last = flow.Body.Last(block => block.Section.Kind == ReportSectionKind.GroupHeader);
                return WithoutBlocks(flow, block => IsFooter(block) || ReferenceEquals(block, last));
            },
            "no group of level 1 is in it"),
        ["a-footer-is-missing-where-the-headers-and-the-footers-are-printed"] = (
            1, true, flow => WithoutBlocks(flow, block => ReferenceEquals(block, flow.Body.Last(IsFooter))), "2 header block(s)"),
        ["no-footer-is-there-where-the-footers-alone-are-printed"] = (
            1, false, flow => WithoutBlocks(flow, IsFooter), "no group of level 1 is in it"),
        ["a-group-of-the-second-level-has-no-header-where-the-outer-footer-is-printed"] = (
            2, true, flow => WithoutBlocks(flow, block => IsInnerHeaderOfTheFirstGroup(flow, block)), "no group of level 2 is in it"),
        ["a-group-of-the-second-level-has-no-header-where-the-outer-header-is-not-printed"] = (
            2, false, flow => WithoutBlocks(flow, block => IsInnerHeaderOfTheFirstGroup(flow, block)), "no group of level 2 is in it"),
        ["an-outer-footer-is-missing-where-both-levels-are-printed"] = (
            2, true, flow => WithoutBlocks(flow, block => ReferenceEquals(block, flow.Body.First(IsFooter))), "has 0 footer(s) and should have 1"),
    };

    public static TheoryData<string> SummaryWrongNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in SummaryWrong.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public void A_report_that_prints_footers_and_headers_without_details_is_right_as_the_builder_makes_it(int levels, bool outerHeader)
    {
        var template = Summary(levels, outerHeader);

        Assert.Empty(FlowOf.Problems(OnlyHeadersFlow(template), template));
    }

    [Fact]
    public void A_group_with_no_group_inside_it_is_right_where_the_template_prints_nothing_of_the_level_inside_it()
    {
        // Two groups in the template, and the header and the footer of the first level only: the groups of the second level are in no block.
        var template = TemplateSamples.EditSection(
            Summary(2, outerHeader: true),
            InnerHeader,
            section => section with { Print = false });
        Assert.Equal(ReportSectionKind.GroupHeader, template.Sections[InnerHeader].Kind);
        Assert.Equal(2, template.Sections[InnerHeader].GroupLevel);

        Assert.Empty(FlowOf.Problems(OnlyHeadersFlow(template), template));
    }

    [Theory]
    [MemberData(nameof(SummaryWrongNames))]
    public void A_report_that_prints_footers_and_headers_without_details_is_checked_by_its_groups(string name)
    {
        var (levels, outerHeader, change, fragment) = SummaryWrong[name];
        var template = Summary(levels, outerHeader);

        var problems = FlowOf.Problems(change(OnlyHeadersFlow(template)), template);

        Assert.True(
            problems.Any(problem => problem.Contains(fragment, StringComparison.Ordinal)),
            $"{name}: wanted '{fragment}', got [{string.Join(" | ", problems)}]");
    }

    // Three levels of groups and no detail printed: a report that prints some of the headers and the footers of them. Six rows. The first group of
    // the first level is the rows 0..3, over the groups 0..1 and 2..3 of the second level, and the second is the rows 4..5, over one group of the
    // second level; each group of the third level is one row.
    private static ReportTemplate ThreeLevels(params (ReportSectionKind Kind, int Level)[] printed) =>
        new()
        {
            PageSize = PageSize.A4,
            Groups = [TemplateSamples.Key("a"), TemplateSamples.Key("b"), TemplateSamples.Key("c")],
            Sections =
            [
                .. printed.Select(section => TemplateSamples.Section(section.Kind, section.Level, 5)),
                TemplateSamples.Section(ReportSectionKind.Detail, 0, 5) with { Print = false },
            ],
        };

    private static ReportFlow ThreeLevelFlow(ReportTemplate template) =>
        FlowOf.For(template, 6)
            .Open(1, 0, 3).Open(2, 0, 1).Open(3, 0, 0).Detail(0).Close(3).Open(3, 1, 1).Detail(1).Close(3).Close(2)
            .Open(2, 2, 3).Open(3, 2, 2).Detail(2).Close(3).Open(3, 3, 3).Detail(3).Close(3).Close(2).Close(1)
            .Open(1, 4, 5).Open(2, 4, 5).Open(3, 4, 4).Detail(4).Close(3).Open(3, 5, 5).Detail(5).Close(3).Close(2).Close(1)
            .Done();

    private static bool IsFooterOfLevel(FlowBlock block, int level) => IsFooter(block) && block.Section.GroupLevel == level;

    private static readonly Dictionary<string, ((ReportSectionKind Kind, int Level)[] Printed, Func<ReportFlow, ReportFlow> Change, string Fragment)>
        ThreeLevelsWrong = new(StringComparer.Ordinal)
    {
        ["the-header-of-the-second-level-and-the-footer-of-the-third-level-are-printed-and-no-footer-is-there"] = (
            [(ReportSectionKind.GroupHeader, 2), (ReportSectionKind.GroupFooter, 3)],
            flow => WithoutBlocks(flow, IsFooter),
            "there are 0 group(s) and 3 header block(s)"),
        ["the-header-and-the-footer-of-the-second-level-are-printed-and-no-footer-is-there"] = (
            [(ReportSectionKind.GroupHeader, 2), (ReportSectionKind.GroupFooter, 2)],
            flow => WithoutBlocks(flow, IsFooter),
            "there are 0 group(s) and 3 header block(s)"),
        ["the-header-and-the-footer-of-the-third-level-are-printed-and-no-footer-is-there"] = (
            [(ReportSectionKind.GroupHeader, 3), (ReportSectionKind.GroupFooter, 3)],
            flow => WithoutBlocks(flow, IsFooter),
            "there are 0 group(s) and 6 header block(s)"),
        ["the-footers-of-the-first-and-third-level-are-printed-and-the-third-is-gone-from-the-first-group"] = (
            [(ReportSectionKind.GroupFooter, 1), (ReportSectionKind.GroupFooter, 3)],
            flow =>
            {
                var first = flow.Body.First(block => IsFooterOfLevel(block, 1)).Inside[0];
                return WithoutBlocks(flow, block => IsFooterOfLevel(block, 3) && ReferenceEquals(block.Inside[0], first));
            },
            "no group of level 2 is in it"),
    };

    public static TheoryData<string> ThreeLevelsWrongNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in ThreeLevelsWrong.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    [Fact]
    public void A_flow_of_three_levels_that_the_builder_makes_is_right_whichever_of_the_headers_and_footers_are_printed()
    {
        using var fonts = TestFonts.Collection();
        foreach (var (printed, _, _) in ThreeLevelsWrong.Values)
        {
            var template = ThreeLevels(printed);
            Assert.Empty(TemplateValidator.Validate(template, fonts));

            Assert.Empty(FlowOf.Problems(ThreeLevelFlow(template), template));
        }
    }

    [Theory]
    [MemberData(nameof(ThreeLevelsWrongNames))]
    public void A_flow_of_three_levels_that_has_lost_its_footers_is_found_where_no_detail_is_printed(string name)
    {
        var (printed, change, fragment) = ThreeLevelsWrong[name];
        var template = ThreeLevels(printed);

        var problems = FlowOf.Problems(change(ThreeLevelFlow(template)), template);

        Assert.True(
            problems.Any(problem => problem.Contains(fragment, StringComparison.Ordinal)),
            $"{name}: wanted '{fragment}', got [{string.Join(" | ", problems)}]");
    }

    [Fact]
    public void The_report_header_and_the_report_footer_are_there_when_the_template_prints_them_and_the_footer_is_last()
    {
        var template = TemplateSamples.Valid();
        var good = FlowOf.For(template, 2).ReportHeader().Open(1, 0, 1).Detail(0).Detail(1).Close(1).ReportFooter().Done();
        Assert.Empty(FlowOf.Problems(good, template));

        AssertProblem(good with { ReportHeader = null }, template, "the report header");
        AssertProblem(good with { Body = good.Body.Take(good.Body.Count - 1).ToArray() }, template, "the report footer");
        AssertProblem(good with { Body = [good.Body[^1], .. good.Body.Take(good.Body.Count - 1)] }, template, "the report footer");
        var withoutHeader = TemplateSamples.EditSection(template, TemplateSamples.ReportHeader, section => section with { Print = false });
        AssertProblem(good, withoutHeader, "the report header");
    }

    [Fact]
    public void The_groups_of_a_level_follow_each_other_over_the_rows_of_the_group_they_are_in()
    {
        // The details are not printed, so that only the groups tell the rows: two groups over rows 0..2 and 3..5.
        var template = TemplateSamples.EditSection(TemplateSamples.Valid(), TemplateSamples.Detail, section => section with { Print = false });
        var good = FlowOf.For(template, 6)
            .ReportHeader()
            .Open(1, 0, 2).Detail(0).Detail(1).Detail(2).Close(1)
            .Open(1, 3, 5).Detail(3).Detail(4).Detail(5).Close(1)
            .ReportFooter()
            .Done();
        Assert.Empty(FlowOf.Problems(good, template));

        var gap = good.Body.ToArray();
        gap[2] = gap[2] with { FirstRow = 4, ValueRow = 4 };
        gap[3] = gap[3] with { FirstRow = 4 };
        AssertProblemHas(good with { Body = gap }, template, "starts at row 4 and should start at row 3");
        var shorter = good.Body.ToArray();
        shorter[2] = shorter[2] with { LastRow = 4 };
        shorter[3] = shorter[3] with { LastRow = 4, ValueRow = 4 };
        AssertProblemHas(good with { Body = shorter }, template, "end at row 4 and should end at row 5");
    }

    [Fact]
    public void The_builder_refuses_the_flows_that_cover_the_rows_wrongly()
    {
        var template = AcceptanceSample.Template();

        // An inner group larger than the outer, a detail outside its group, the same detail three times, a group without a detail, rows in no group.
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 2).Open(2, 0, 5));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 2).Open(2, 0, 3));
        Assert.Throws<InvalidOperationException>(
            () => FlowOf.For(template, 6).Open(1, 0, 1).Open(2, 0, 1).Open(3, 0, 1).Detail(0).Detail(1).Detail(2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 2).Open(2, 0, 2).Open(3, 0, 2).Detail(5));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 5).Open(2, 0, 5).Open(3, 0, 5).Detail(1));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 5).Open(2, 0, 5).Open(3, 0, 5).Detail(0).Detail(0));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 5).Close(1));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 5).Open(2, 0, 5).Open(3, 0, 5).Detail(0).Close(3));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 2).Open(2, 0, 2).Open(3, 0, 2).Detail(0).Detail(1).Detail(2)
            .Close(3).Close(2).Close(1).Done());
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 1, 2));
        Assert.Throws<InvalidOperationException>(() => FlowOf.For(template, 6).Open(1, 0, 1).Open(2, 0, 1).Open(3, 0, 1).Detail(0).Detail(1)
            .Close(3).Open(3, 0, 1));
    }

    private static void AssertProblemHas(ReportFlow flow, ReportTemplate template, string fragment) =>
        Assert.Contains(FlowOf.Problems(flow, template), problem => problem.Contains(fragment, StringComparison.Ordinal));

    private static void AssertProblem(ReportFlow flow, ReportTemplate template, string startsWith) =>
        Assert.Contains(FlowOf.Problems(flow, template), problem => problem.StartsWith(startsWith, StringComparison.Ordinal));

    private static ReportFlow Replace(ReportFlow flow, int place, FlowBlock block)
    {
        var body = flow.Body.ToArray();
        body[place] = block;
        return flow with { Body = body };
    }
}
