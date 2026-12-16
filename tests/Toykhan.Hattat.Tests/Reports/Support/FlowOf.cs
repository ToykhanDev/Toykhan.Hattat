using System.Globalization;
using System.Text;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// Makes the flow of a report by hand, and writes a flow as lines of text, for the tests of the three parts that meet in the flow: the data side
/// builds one, the layout divides one into pages, and the drawing reads one. A flow is made as the data side would make it, in the order in which the
/// sections are printed: the report header, then each group opened, its details, and the group closed, and the report footer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Making.</b> <c>FlowOf.For(template, rowCount).ReportHeader().Open(1, 0, 4).Open(2, 0,
/// 4).Detail(0)...Close(2).Close(1).ReportFooter().Done()</c>. A section is looked for in the template by its kind and level; one that the template
/// does not have, or that is not to be printed (<see cref="ReportSection.Print"/>), gives no block, and the group that it belongs to is there all the
/// same (without a header). The blocks are given the rows and the groups that the contract says (<see cref="FlowBlock"/>), so a flow that is made
/// here is right as the contract is. Opening and closing have to be in order: a level is opened inside the level above and closed before it, and a
/// detail is in a group of each level of the template.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Describe"/> has a line for each block: <c>5: GroupFooter 2 s5 row 6 of 0..6 in [1#1@0 2#1@1]</c> is the block of
/// <c>Body[5]</c> (<c>R</c> for the report header), the kind and, for a group, the level, the place of the section (<c>s5</c>), the row of the
/// values, the range of the rows, and the groups that it is in, each as <c>level#number@header</c>: the number tells the groups of a level apart (the
/// first that is met is 1, the next 2), and the header is the place in the body of the block that is the header of the group, or <c>-</c> if the
/// group has none. Two groups that are the same object have the same number, so a line tells whether blocks share a group.
/// </para>
/// </remarks>
internal sealed class FlowOf
{
    private readonly ReportTemplate _template;
    private readonly int _rowCount;
    private readonly List<Opened> _open = [];
    private readonly List<FlowBlock> _body = [];
    private FlowBlock? _reportHeader;

    // The first row that no group of the top level and no detail outside the groups has passed yet.
    private int _rootNext;

    private FlowOf(ReportTemplate template, int rowCount)
    {
        _template = template;
        _rowCount = rowCount;
    }

    // A group that is open: its range of rows is what its footer has; Next is the first row that nothing inside it has passed yet.
    private sealed class Opened(FlowGroup group, int firstRow, int lastRow)
    {
        internal FlowGroup Group { get; } = group;

        internal int FirstRow { get; } = firstRow;

        internal int LastRow { get; } = lastRow;

        internal int Next { get; set; } = firstRow;
    }

    /// <summary>Starts a flow of a template and a number of rows.</summary>
    /// <param name="template">The template. Its sections are what the blocks are made from.</param>
    /// <param name="rowCount">The number of the rows of the data; 0 for a report without rows.</param>
    internal static FlowOf For(ReportTemplate template, int rowCount) => new(template, rowCount);

    /// <summary>The block of the report header, with the first row for its values and the whole report for its range.</summary>
    internal FlowOf ReportHeader()
    {
        _reportHeader = Block(ReportSectionKind.ReportHeader, 0, _rowCount > 0 ? 0 : -1, 0, _rowCount - 1, []);
        return this;
    }

    /// <summary>Opens the group of a level over a range of rows: its header block comes, if the template prints one.</summary>
    /// <param name="level">The level, which is the level of the groups that are open, plus one.</param>
    /// <param name="firstRow">The first row of the group.</param>
    /// <param name="lastRow">The last row of the group.</param>
    internal FlowOf Open(int level, int firstRow, int lastRow)
    {
        if (level != _open.Count + 1 || level > _template.Groups.Count)
        {
            throw new InvalidOperationException(
                $"Level {level} cannot be opened inside {_open.Count} open group(s) of a template of {_template.Groups.Count}.");
        }

        if (firstRow < 0 || lastRow < firstRow || lastRow >= _rowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(lastRow), $"Rows {firstRow}..{lastRow} are not in {_rowCount} rows.");
        }

        // The groups of a level follow each other over the rows of the group that they are in (or of the report), and stay inside it.
        var expectedFirst = _open.Count == 0 ? _rootNext : _open[^1].Next;
        var outerLast = _open.Count == 0 ? _rowCount - 1 : _open[^1].LastRow;
        if (firstRow != expectedFirst || lastRow > outerLast)
        {
            throw new InvalidOperationException(
                $"A group of level {level} over rows {firstRow}..{lastRow} must start at row {expectedFirst} and end at row {outerLast} at most.");
        }

        var group = new FlowGroup(level);
        var header = Block(ReportSectionKind.GroupHeader, level, firstRow, firstRow, lastRow, Groups());
        if (header is not null)
        {
            _body.Add(header);
            group.Header = header;
        }

        _open.Add(new Opened(group, firstRow, lastRow));
        return this;
    }

    /// <summary>The block of a detail, in the groups that are open (all the groups of the template).</summary>
    /// <param name="row">The row.</param>
    internal FlowOf Detail(int row)
    {
        if (_open.Count != _template.Groups.Count)
        {
            throw new InvalidOperationException($"A detail is in {_template.Groups.Count} group(s), and {_open.Count} are open.");
        }

        if (row < 0 || row >= _rowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(row), $"Row {row} is not in {_rowCount} rows.");
        }

        // The details come in the order of the rows, each once, and inside the innermost group.
        var expected = _open.Count == 0 ? _rootNext : _open[^1].Next;
        if (row != expected || (_open.Count > 0 && row > _open[^1].LastRow))
        {
            throw new InvalidOperationException($"The next row of the details is {expected}, not {row}, and the innermost group has to hold it.");
        }

        if (_open.Count == 0)
        {
            _rootNext++;
        }
        else
        {
            _open[^1].Next++;
        }

        if (Block(ReportSectionKind.Detail, 0, row, row, row, Groups()) is { } block)
        {
            _body.Add(block);
        }

        return this;
    }

    /// <summary>
    /// Closes the innermost group: its footer block comes, if the template prints one, with the last row of the group for its values.
    /// </summary>
    /// <param name="level">The level of the group, as a check.</param>
    internal FlowOf Close(int level)
    {
        if (_open.Count == 0 || _open[^1].Group.Level != level)
        {
            throw new InvalidOperationException($"The innermost open group is not of level {level}.");
        }

        var open = _open[^1];
        if (open.Next != open.LastRow + 1)
        {
            throw new InvalidOperationException(
                $"The group over rows {open.FirstRow}..{open.LastRow} is closed with the rows from {open.Next} on not in any group or detail.");
        }

        if (Block(ReportSectionKind.GroupFooter, level, open.LastRow, open.FirstRow, open.LastRow, Groups()) is { } footer)
        {
            _body.Add(footer);
        }

        _open.RemoveAt(_open.Count - 1);
        if (_open.Count == 0)
        {
            _rootNext = open.LastRow + 1;
        }
        else
        {
            _open[^1].Next = open.LastRow + 1;
        }

        return this;
    }

    /// <summary>The block of the report footer, with the last row for its values and the whole report for its range.</summary>
    internal FlowOf ReportFooter()
    {
        if (_open.Count != 0)
        {
            throw new InvalidOperationException($"{_open.Count} group(s) are still open.");
        }

        if (Block(ReportSectionKind.ReportFooter, 0, _rowCount - 1, 0, _rowCount - 1, []) is { } block)
        {
            _body.Add(block);
        }

        return this;
    }

    /// <summary>The flow of the acceptance layout of the design (<see cref="AcceptanceSample"/>), over the sections of a new template.</summary>
    internal static ReportFlow AcceptanceLayout() => AcceptanceSample.Flow();

    /// <summary>The flow.</summary>
    internal ReportFlow Done()
    {
        if (_open.Count != 0)
        {
            throw new InvalidOperationException($"{_open.Count} group(s) are still open.");
        }

        if (_rootNext != _rowCount)
        {
            throw new InvalidOperationException($"The rows from {_rootNext} to {_rowCount - 1} are in no group and no detail.");
        }

        return new ReportFlow(_reportHeader, _body.ToArray(), _rowCount);
    }

    // The groups that are open, outermost first, as the list that a block has: one that is not changed afterwards.
    private IReadOnlyList<FlowGroup> Groups() => Array.AsReadOnly(_open.Select(open => open.Group).ToArray());

    // The block of the section of a kind and a level, or null if the template has none or it is not printed.
    private FlowBlock? Block(ReportSectionKind kind, int level, int valueRow, int firstRow, int lastRow, IReadOnlyList<FlowGroup> inside)
    {
        for (var i = 0; i < _template.Sections.Count; i++)
        {
            var section = _template.Sections[i];
            if (section.Kind == kind && section.GroupLevel == level)
            {
                return section.Print ? new FlowBlock(section, i, valueRow, firstRow, lastRow, inside) : null;
            }
        }

        return null;
    }

    /// <summary>
    /// A flow written as lines (joined with line feeds, none at the end): the number of the rows, then a line for each block, the report header
    /// first. The same flow is the same text every time, and two flows that differ in what a layout or a drawing can see differ in it.
    /// </summary>
    /// <param name="flow">The flow.</param>
    internal static string Describe(ReportFlow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var numbers = new Dictionary<FlowGroup, int>(ReferenceEqualityComparer.Instance);
        var perLevel = new int[4];
        var places = new Dictionary<FlowBlock, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < flow.Body.Count; i++)
        {
            places.TryAdd(flow.Body[i], i);
        }

        var lines = new List<string> { string.Create(CultureInfo.InvariantCulture, $"rows {flow.RowCount}") };
        if (flow.ReportHeader is { } header)
        {
            lines.Add("R: " + Line(header));
        }

        for (var i = 0; i < flow.Body.Count; i++)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{i}: ") + Line(flow.Body[i]));
        }

        return string.Join('\n', lines);

        string Line(FlowBlock block)
        {
            var text = new StringBuilder();
            text.Append(block.Section.Kind);
            if (block.Section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.GroupFooter)
            {
                text.Append(' ').Append(block.Section.GroupLevel.ToString(CultureInfo.InvariantCulture));
            }

            var range = string.Create(CultureInfo.InvariantCulture, $"{block.FirstRow}..{block.LastRow}");
            text.Append(string.Create(CultureInfo.InvariantCulture, $" s{block.SectionIndex} row {block.ValueRow} of {range} in ["));
            for (var i = 0; i < block.Inside.Count; i++)
            {
                var group = block.Inside[i];
                if (!numbers.TryGetValue(group, out var number))
                {
                    number = ++perLevel[group.Level];
                    numbers.Add(group, number);
                }

                var place = "-";
                if (group.Header is { } groupHeader)
                {
                    place = places.TryGetValue(groupHeader, out var at) ? at.ToString(CultureInfo.InvariantCulture) : "?";
                }

                text.Append(i == 0 ? string.Empty : " ").Append(string.Create(CultureInfo.InvariantCulture, $"{group.Level}#{number}@{place}"));
            }

            return text.Append(']').ToString();
        }
    }

    /// <summary>
    /// What is not right with a flow, as the contract says it has to be, for a template: the empty list if nothing is wrong. The data side's flows
    /// are held to it, and so are the flows that are made here. It says: each block is of a section of the template that is printed (the same object,
    /// at the place that the block says); the report header is first and the other kinds are in the body, the page header and the page footer not at
    /// all; the rows and the row of the values of each kind; the groups of each kind (<see cref="FlowBlock.Inside"/>), by their levels; the header of
    /// a group is a block of the body that is of its level and comes before the others that are in the group, and is null exactly when the template
    /// does not print one.
    /// </summary>
    /// <remarks>
    /// And the flow as a whole: the report header and the report footer are there exactly when the template prints them, and the footer is the last
    /// block; the details are the rows 0 to <see cref="ReportFlow.RowCount"/> - 1, each once and in order (the row of the values never goes back);
    /// each group has one header and one footer when the template prints them and not one more, the footer after everything that is in the group;
    /// the range of a group is the same whether its header, its footer or its details tell it; the groups of a level follow each other over exactly
    /// the rows of the group that they are in (of the report, for the top level); and a group is always with the same groups outside it, so a group
    /// of an inner level is not carried over to the next group of an outer level.
    /// </remarks>
    /// <param name="flow">The flow.</param>
    /// <param name="template">The template that it was made from.</param>
    internal static IReadOnlyList<string> Problems(ReportFlow flow, ReportTemplate template)
    {
        var problems = new List<string>();
        var all = new List<(string Label, FlowBlock Block, int Place)>();
        if (flow.ReportHeader is { } header)
        {
            all.Add(("the report header", header, -1));
        }

        for (var i = 0; i < flow.Body.Count; i++)
        {
            all.Add((string.Create(CultureInfo.InvariantCulture, $"Body[{i}]"), flow.Body[i], i));
        }

        var places = new Dictionary<FlowBlock, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < flow.Body.Count; i++)
        {
            places.TryAdd(flow.Body[i], i);
        }

        var seen = new HashSet<FlowGroup>(ReferenceEqualityComparer.Instance);
        foreach (var (label, block, place) in all)
        {
            var kind = block.Section.Kind;
            var known = (uint)block.SectionIndex < (uint)template.Sections.Count;
            if (!known || !ReferenceEquals(template.Sections[block.SectionIndex], block.Section))
            {
                problems.Add($"{label}: its section is not the section of the template at its place");
            }

            if (!block.Section.Print)
            {
                problems.Add($"{label}: its section is not printed");
            }

            var bodyKind = kind is not (ReportSectionKind.ReportHeader or ReportSectionKind.PageHeader or ReportSectionKind.PageFooter);
            if (place < 0 ? kind != ReportSectionKind.ReportHeader : !bodyKind)
            {
                problems.Add($"{label}: a block of kind {kind} is not where it is");
            }

            CheckRows(label, block, flow.RowCount, problems);
            var expectedLevels = kind switch
            {
                ReportSectionKind.Detail => template.Groups.Count,
                ReportSectionKind.GroupHeader => block.Section.GroupLevel - 1,
                ReportSectionKind.GroupFooter => block.Section.GroupLevel,
                _ => 0,
            };
            var levels = block.Inside.Select(group => group.Level).ToArray();
            if (!levels.SequenceEqual(Enumerable.Range(1, expectedLevels)))
            {
                problems.Add($"{label}: it is in the levels [{string.Join(",", levels)}] and should be in the levels 1 to {expectedLevels}");
                continue;
            }

            for (var level = 0; level < block.Inside.Count; level++)
            {
                var group = block.Inside[level];
                if (seen.Add(group))
                {
                    CheckGroup(label, group, block.Inside.Take(level).ToArray(), template, places, problems);
                }

                var headerPlace = group.Header is { } groupHeader && places.TryGetValue(groupHeader, out var at) ? at : -1;
                if (place >= 0 && headerPlace >= place)
                {
                    problems.Add($"{label}: the header of its group of level {group.Level} comes at Body[{headerPlace}], not before it");
                }
            }
        }

        CheckTheWhole(flow, template, all, places, problems);
        return problems;
    }

    // What a block cannot show by itself: the parts that are there, the rows that pass once and in order, and the groups as one thing.
    private static void CheckTheWhole(
        ReportFlow flow,
        ReportTemplate template,
        List<(string Label, FlowBlock Block, int Place)> all,
        Dictionary<FlowBlock, int> places,
        List<string> problems)
    {
        bool Prints(ReportSectionKind kind, int level) =>
            template.Sections.Any(section => section.Kind == kind && section.GroupLevel == level && section.Print);

        if (Prints(ReportSectionKind.ReportHeader, 0) != (flow.ReportHeader is not null))
        {
            problems.Add(Prints(ReportSectionKind.ReportHeader, 0)
                ? "the report header: the template prints one and the flow has none"
                : "the report header: the flow has one and the template prints none");
        }

        var footers = flow.Body.Select((block, place) => (block, place)).Where(x => x.block.Section.Kind == ReportSectionKind.ReportFooter).ToArray();
        if (Prints(ReportSectionKind.ReportFooter, 0))
        {
            if (footers.Length != 1 || footers[0].place != flow.Body.Count - 1)
            {
                problems.Add($"the report footer: the template prints one, and the flow has {footers.Length}, which is not one as the last block");
            }
        }

        if (flow.RowCount > 0 && Prints(ReportSectionKind.Detail, 0))
        {
            var rows = flow.Body.Where(block => block.Section.Kind == ReportSectionKind.Detail).Select(block => block.ValueRow).ToArray();
            if (!rows.SequenceEqual(Enumerable.Range(0, flow.RowCount)))
            {
                problems.Add(
                    $"the details: they are the rows [{string.Join(",", rows)}], and should be 0 to {flow.RowCount - 1}, each once and in order");
            }
        }

        var highest = int.MinValue;
        foreach (var (label, block, place) in all)
        {
            if (place >= 0 && flow.RowCount > 0)
            {
                if (block.ValueRow < highest)
                {
                    problems.Add($"{label}: its row of values {block.ValueRow} comes after the row {highest}; the rows do not go back");
                }

                highest = Math.Max(highest, block.ValueRow);
            }
        }

        CheckGroups(flow, template, all, places, problems);
    }

    // What is known of a group from the blocks that are in it.
    private sealed class GroupInfo(FlowGroup group, FlowGroup[] outer, string label)
    {
        internal FlowGroup Group { get; } = group;

        // The groups outside it, as the first block that names it has them.
        internal FlowGroup[] Outer { get; } = outer;

        // The first block that names it.
        internal string Label { get; } = label;

        // The places of the blocks that are in it, but for its own footer (its header is not in it).
        internal List<int> Members { get; } = [];

        internal List<(int Place, int FirstRow, int LastRow)> Footers { get; } = [];

        internal List<int> DetailRows { get; } = [];

        internal List<GroupInfo> Inner { get; } = [];

        internal (int First, int Last)? Range { get; set; }
    }

    private static void CheckGroups(
        ReportFlow flow,
        ReportTemplate template,
        List<(string Label, FlowBlock Block, int Place)> all,
        Dictionary<FlowBlock, int> places,
        List<string> problems)
    {
        var infos = new Dictionary<FlowGroup, GroupInfo>(ReferenceEqualityComparer.Instance);
        var order = new List<GroupInfo>();
        foreach (var (label, block, place) in all)
        {
            for (var k = 0; k < block.Inside.Count; k++)
            {
                var group = block.Inside[k];
                var outer = block.Inside.Take(k).ToArray();
                if (!infos.TryGetValue(group, out var info))
                {
                    info = new GroupInfo(group, outer, label);
                    infos.Add(group, info);
                    order.Add(info);
                }
                else if (!info.Outer.SequenceEqual(outer))
                {
                    problems.Add($"{label}: its group of level {group.Level} is with other groups outside it than in {info.Label}");
                }

                if (block.Section.Kind == ReportSectionKind.GroupFooter && k == block.Inside.Count - 1)
                {
                    info.Footers.Add((place, block.FirstRow, block.LastRow));
                }
                else
                {
                    info.Members.Add(place);
                }

                if (block.Section.Kind == ReportSectionKind.Detail)
                {
                    info.DetailRows.Add(block.ValueRow);
                }
            }
        }

        AddGroupsOfHeaders(template, all, infos, order);

        var claimed = new Dictionary<FlowBlock, int>(ReferenceEqualityComparer.Instance);
        var roots = new List<GroupInfo>();
        foreach (var info in order)
        {
            var level = info.Group.Level;
            var label = info.Label;
            if (info.Group.Header is { } header)
            {
                claimed[header] = claimed.GetValueOrDefault(header) + 1;
            }

            var printsFooter = template.Sections.Any(
                section => section.Kind == ReportSectionKind.GroupFooter && section.GroupLevel == level && section.Print);
            if (info.Footers.Count != (printsFooter ? 1 : 0))
            {
                problems.Add($"{label}: its group of level {level} has {info.Footers.Count} footer(s) and should have {(printsFooter ? 1 : 0)}");
            }

            if (info.Footers.Count > 0 && info.Members.Count > 0 && info.Footers.Min(footer => footer.Place) <= info.Members.Max())
            {
                problems.Add($"{label}: the footer of its group of level {level} does not come after all that is in the group");
            }

            var told = new List<(string Source, int First, int Last)>();
            if (info.Group.Header is { } own && places.ContainsKey(own))
            {
                told.Add(("header", own.FirstRow, own.LastRow));
            }

            foreach (var footer in info.Footers)
            {
                told.Add(("footer", footer.FirstRow, footer.LastRow));
            }

            if (info.DetailRows.Count > 0)
            {
                told.Add(("details", info.DetailRows.Min(), info.DetailRows.Max()));
                if (info.DetailRows.Count != info.DetailRows.Max() - info.DetailRows.Min() + 1)
                {
                    problems.Add(
                        $"{label}: the details of its group of level {level} are not the rows {told[^1].First} to {told[^1].Last} once each");
                }
            }

            var differs = told.FirstOrDefault(range => range.First != told[0].First || range.Last != told[0].Last);
            if (differs.Source is not null)
            {
                problems.Add(
                    $"{label}: its group of level {level} has the rows {told[0].First}..{told[0].Last} by its {told[0].Source}, "
                    + $"and {differs.First}..{differs.Last} by its {differs.Source}");
            }

            if (told.Count > 0)
            {
                info.Range = (told[0].First, told[0].Last);
            }

            if (info.Outer.Length == 0)
            {
                roots.Add(info);
            }
            else if (infos.TryGetValue(info.Outer[^1], out var parent))
            {
                parent.Inner.Add(info);
            }
        }

        foreach (var (header, count) in claimed)
        {
            if (count > 1)
            {
                problems.Add($"Body[{places[header]}]: it is the header of {count} groups");
            }
        }

        // A level whose header the template prints has a header block when there are rows, even when no group of it is told by any other block.
        if (flow.RowCount > 0)
        {
            foreach (var section in template.Sections.Where(
                         section => section.Kind == ReportSectionKind.GroupHeader && section.Print && section.GroupLevel <= template.Groups.Count))
            {
                var level = section.GroupLevel;
                if (flow.Body.All(block => block.Section.Kind != ReportSectionKind.GroupHeader || block.Section.GroupLevel != level))
                {
                    problems.Add($"the groups of level {level}: the template prints a header of the level, and the flow has no header block of it");
                }
            }
        }

        // A level whose header and footer are both printed has as many of the one as of the other: each group has both, whatever tells the groups.
        for (var level = 1; level <= 3; level++)
        {
            var thisLevel = level;
            var printsBoth = new[] { ReportSectionKind.GroupHeader, ReportSectionKind.GroupFooter }.All(
                kind => template.Sections.Any(section => section.Kind == kind && section.GroupLevel == thisLevel && section.Print));
            var headerBlocks = flow.Body.Count(block => block.Section.Kind == ReportSectionKind.GroupHeader && block.Section.GroupLevel == thisLevel);
            var footerBlocks = flow.Body.Count(block => block.Section.Kind == ReportSectionKind.GroupFooter && block.Section.GroupLevel == thisLevel);
            if (printsBoth && headerBlocks != footerBlocks)
            {
                problems.Add(
                    $"the groups of level {level}: the flow has {headerBlocks} header block(s) and {footerBlocks} footer block(s); "
                    + "a group has one of each");
            }
        }

        // The header blocks of a level that is told by its groups are one for each group, and the header of none of them is a block of nobody.
        foreach (var level in order.Select(info => info.Group.Level).Distinct())
        {
            var printsHeader = template.Sections.Any(
                section => section.Kind == ReportSectionKind.GroupHeader && section.GroupLevel == level && section.Print);
            var headers = flow.Body.Count(block => block.Section.Kind == ReportSectionKind.GroupHeader && block.Section.GroupLevel == level);
            var groups = order.Count(info => info.Group.Level == level);
            if (printsHeader && headers != groups)
            {
                problems.Add($"the groups of level {level}: there are {groups} group(s) and {headers} header block(s)");
            }
        }

        // The groups of a level follow each other over the rows of the group they are in, or of the report.
        // The level is that of the group that the children are in (0 for the report). When it has no group inside it and the template prints a
        // header or a footer of a level inside it, no block tells the groups: that is a flow that has lost them. (A detail names its groups, and a
        // flow that has none is told by the check of the details.)
        void Tile(List<GroupInfo> children, int first, int last, string where, int level)
        {
            if (children.Count == 0 && template.Sections.Any(section => section.Print
                    && (section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.GroupFooter) && section.GroupLevel > level))
            {
                problems.Add($"no group of level {level + 1} is in it, and the template prints a header or a footer of a level inside it, {where}");
            }

            var next = first;
            foreach (var child in children)
            {
                var range = RangeOf(child);
                if (range is not { } have)
                {
                    return;
                }

                if (have.First != next)
                {
                    problems.Add(
                        $"{child.Label}: its group of level {child.Group.Level} starts at row {have.First} and should start at row {next}, {where}");
                }

                next = have.Last + 1;
            }

            if (children.Count > 0 && next != last + 1)
            {
                var lastChild = children[^1];
                problems.Add(
                    $"{lastChild.Label}: the groups of level {lastChild.Group.Level} end at row {next - 1} and should end at row {last}, {where}");
            }
        }

        (int First, int Last)? RangeOf(GroupInfo info)
        {
            if (info.Range is { } known)
            {
                return known;
            }

            var inner = info.Inner.Select(RangeOf).ToArray();
            return inner.Length > 0 && inner.All(range => range is not null) ? (inner[0]!.Value.First, inner[^1]!.Value.Last) : null;
        }

        if (flow.RowCount > 0)
        {
            Tile(roots, 0, flow.RowCount - 1, "in the report", 0);
        }

        foreach (var info in order)
        {
            if (RangeOf(info) is { } range)
            {
                Tile(info.Inner, range.First, range.Last, $"in the group of level {info.Group.Level} of {info.Label}", info.Group.Level);
            }
        }
    }

    // A group that has no block in it but its own header (the report prints nothing else of it) is in no block's list of groups, so it is told by
    // its header: the header block stands for the group, with the groups outside it that the block has. It is so only for a level that nothing else
    // of the report is in: a header block that is the header of no group, at a level whose groups other blocks tell, is a block of nobody (it is
    // counted with the header blocks of the level). The groups of one level are all told by their headers or all by other blocks, so the order
    // of the groups of a level is that of the body either way.
    private static void AddGroupsOfHeaders(
        ReportTemplate template,
        List<(string Label, FlowBlock Block, int Place)> all,
        Dictionary<FlowGroup, GroupInfo> infos,
        List<GroupInfo> order)
    {
        var told = new HashSet<FlowBlock>(infos.Values.Select(info => info.Group.Header).OfType<FlowBlock>(), ReferenceEqualityComparer.Instance);
        foreach (var (label, block, _) in all)
        {
            var level = block.Section.GroupLevel;
            if (block.Section.Kind == ReportSectionKind.GroupHeader && level is >= 1 and <= 3 && OnlyHeaders(template, level) && told.Add(block))
            {
                var stand = new FlowGroup(level) { Header = block };
                var info = new GroupInfo(stand, block.Inside.ToArray(), label);
                infos.Add(stand, info);
                order.Add(info);
            }
        }
    }

    // Whether the groups of a level are told by nothing but their headers: the template prints no detail, no footer of the level or of a level inside
    // it, and no header of a level inside it (a block of any of them lists the groups that it is in).
    private static bool OnlyHeaders(ReportTemplate template, int level) =>
        !template.Sections.Any(section => section.Print && section.Kind switch
        {
            ReportSectionKind.Detail => true,
            ReportSectionKind.GroupFooter => section.GroupLevel >= level,
            ReportSectionKind.GroupHeader => section.GroupLevel > level,
            _ => false,
        });

    private static void CheckRows(string label, FlowBlock block, int rowCount, List<string> problems)
    {
        var kind = block.Section.Kind;
        if (rowCount == 0)
        {
            var ends = kind is ReportSectionKind.ReportHeader or ReportSectionKind.ReportFooter;
            if (!ends || block.ValueRow != -1 || block.FirstRow != 0 || block.LastRow != -1)
            {
                problems.Add($"{label}: with no rows only the report header and footer are there, with row -1 and the range 0..-1");
            }

            return;
        }

        var whole = block.FirstRow == 0 && block.LastRow == rowCount - 1;
        var inRange = block.FirstRow >= 0 && block.FirstRow <= block.LastRow && block.LastRow < rowCount;
        var right = kind switch
        {
            ReportSectionKind.ReportHeader => whole && block.ValueRow == 0,
            ReportSectionKind.ReportFooter => whole && block.ValueRow == rowCount - 1,
            ReportSectionKind.GroupHeader => inRange && block.ValueRow == block.FirstRow,
            ReportSectionKind.GroupFooter => inRange && block.ValueRow == block.LastRow,
            ReportSectionKind.Detail => inRange && block.FirstRow == block.LastRow && block.ValueRow == block.FirstRow,
            _ => false,
        };
        if (!right)
        {
            problems.Add($"{label}: row {block.ValueRow} of {block.FirstRow}..{block.LastRow} is not what a {kind} has in {rowCount} rows");
        }
    }

    private static void CheckGroup(
        string label,
        FlowGroup group,
        FlowGroup[] outer,
        ReportTemplate template,
        Dictionary<FlowBlock, int> places,
        List<string> problems)
    {
        var printed = template.Sections.Any(
            section => section.Kind == ReportSectionKind.GroupHeader && section.GroupLevel == group.Level && section.Print);
        if (group.Header is null)
        {
            if (printed)
            {
                problems.Add($"{label}: its group of level {group.Level} has no header and the template prints one");
            }

            return;
        }

        if (!printed)
        {
            problems.Add($"{label}: its group of level {group.Level} has a header and the template prints none");
        }

        if (!places.ContainsKey(group.Header))
        {
            problems.Add($"{label}: the header of its group of level {group.Level} is not a block of the body");
            return;
        }

        if (group.Header.Section.Kind != ReportSectionKind.GroupHeader || group.Header.Section.GroupLevel != group.Level)
        {
            problems.Add($"{label}: the header of its group of level {group.Level} is not the group header of that level");
        }

        if (!group.Header.Inside.SequenceEqual(outer, (IEqualityComparer<FlowGroup>)ReferenceEqualityComparer.Instance))
        {
            problems.Add($"{label}: the header of its group of level {group.Level} is not in the groups outside it that the block is in");
        }
    }
}
