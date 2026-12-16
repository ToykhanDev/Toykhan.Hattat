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

    private FlowOf(ReportTemplate template, int rowCount)
    {
        _template = template;
        _rowCount = rowCount;
    }

    // A group that is open: its range of rows is what its footer has.
    private sealed record Opened(FlowGroup Group, int FirstRow, int LastRow);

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
        if (Block(ReportSectionKind.GroupFooter, level, open.LastRow, open.FirstRow, open.LastRow, Groups()) is { } footer)
        {
            _body.Add(footer);
        }

        _open.RemoveAt(_open.Count - 1);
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

        return problems;
    }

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
