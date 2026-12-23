namespace Toykhan.Hattat.Reports;

/// <summary>
/// Makes the flow of a report from its template and its rows that are in order: the sections that are printed, in the order in which they are
/// printed, each as a block with the row of its values, the range of its rows, and the groups that it is in (the contract is
/// <see cref="ReportFlow"/>).
/// </summary>
internal static class FlowBuilder
{
    private static readonly IReadOnlyList<FlowGroup> NoGroups = Array.AsReadOnly(Array.Empty<FlowGroup>());

    /// <summary>Makes the flow.</summary>
    /// <param name="template">The template. A section whose <see cref="ReportSection.Print"/> is false has no block; the page header and the page
    /// footer are not in the flow (the layout puts them on the pages).</param>
    /// <param name="rows">The rows in order, with the places where the groups start.</param>
    /// <returns>The flow. A report without rows has the report header and the report footer only, with no row for their values (-1) and the range
    /// 0 to -1.</returns>
    internal static ReportFlow Build(ReportTemplate template, SortedRows rows)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(rows);

        var levels = template.Groups.Count;
        var reportHeader = Printed(template, ReportSectionKind.ReportHeader, 0);
        var reportFooter = Printed(template, ReportSectionKind.ReportFooter, 0);
        var detail = Printed(template, ReportSectionKind.Detail, 0);
        var headers = new int[levels + 1];
        var footers = new int[levels + 1];
        for (var level = 1; level <= levels; level++)
        {
            headers[level] = Printed(template, ReportSectionKind.GroupHeader, level);
            footers[level] = Printed(template, ReportSectionKind.GroupFooter, level);
        }

        var count = rows.Count;
        var body = new List<FlowBlock>();
        FlowBlock? Block(int section, int valueRow, int first, int last, IReadOnlyList<FlowGroup> inside) =>
            section < 0 ? null : new FlowBlock(template.Sections[section], section, valueRow, first, last, inside);

        var header = Block(reportHeader, count > 0 ? 0 : -1, 0, count - 1, NoGroups);
        if (count == 0)
        {
            if (Block(reportFooter, -1, 0, -1, NoGroups) is { } onlyFooter)
            {
                body.Add(onlyFooter);
            }

            return new ReportFlow(header, body.ToArray(), 0);
        }

        // The last row of the group that starts at a row, for each level: found from the end, so that a header is made with its range.
        var ends = new int[count * Math.Max(levels, 1)];
        var current = new int[levels + 1];
        Array.Fill(current, count - 1);
        for (var row = count - 1; row >= 0; row--)
        {
            var change = rows.GroupChange(row);
            for (var level = Math.Max(change, 1); level <= levels && change != 0; level++)
            {
                ends[(row * levels) + level - 1] = current[level];
                current[level] = row - 1;
            }
        }

        // The groups that are open (index = level - 1), the row that each started at, and the lists of the groups that blocks are in: the list of the
        // first k open groups is made once and used by every block until a group of a level up to k changes.
        var open = new FlowGroup[levels];
        var started = new int[levels];
        var lists = new IReadOnlyList<FlowGroup>?[levels + 1];
        lists[0] = NoGroups;
        IReadOnlyList<FlowGroup> Inside(int groups) => lists[groups] ??= Array.AsReadOnly(open[..groups]);

        void Close(int level, int lastRow)
        {
            if (Block(footers[level], lastRow, started[level - 1], lastRow, Inside(level)) is { } footer)
            {
                body.Add(footer);
            }
        }

        for (var row = 0; row < count; row++)
        {
            var change = rows.GroupChange(row);
            if (change != 0)
            {
                // The inner groups are closed first, and the outer groups of the change are opened first.
                if (row > 0)
                {
                    for (var level = levels; level >= change; level--)
                    {
                        Close(level, row - 1);
                    }
                }

                for (var level = change; level <= levels; level++)
                {
                    // Only the list of the groups up to this level is made again: the lists of the outer levels have the same groups still, and
                    // those of the inner levels are made again by the iterations that come.
                    lists[level] = null;

                    var group = new FlowGroup(level);
                    if (Block(headers[level], row, row, ends[(row * levels) + level - 1], Inside(level - 1)) is { } groupHeader)
                    {
                        body.Add(groupHeader);
                        group.Header = groupHeader;
                    }

                    open[level - 1] = group;
                    started[level - 1] = row;
                }
            }

            if (Block(detail, row, row, row, Inside(levels)) is { } detailBlock)
            {
                body.Add(detailBlock);
            }
        }

        for (var level = levels; level >= 1; level--)
        {
            Close(level, count - 1);
        }

        if (Block(reportFooter, count - 1, 0, count - 1, NoGroups) is { } footerBlock)
        {
            body.Add(footerBlock);
        }

        return new ReportFlow(header, body.ToArray(), count);
    }

    // The place in the template of the section of a kind and a level, or -1 if the template has none or does not print it.
    private static int Printed(ReportTemplate template, ReportSectionKind kind, int level)
    {
        for (var i = 0; i < template.Sections.Count; i++)
        {
            var section = template.Sections[i];
            if (section.Kind == kind && section.GroupLevel == level)
            {
                return section.Print ? i : -1;
            }
        }

        return -1;
    }
}
