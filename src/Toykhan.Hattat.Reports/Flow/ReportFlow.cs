using System.Globalization;
using System.Runtime.CompilerServices;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// A group of rows that the data side found, as the blocks of the flow know it: a block that is in the group has it in
/// <see cref="FlowBlock.Inside"/>. The group is one object for all the blocks that are in it, so the groups are told apart, and told to be the same,
/// by the object (a group of level 2 is not the same as the next group of level 2); this is how the layout tells that the header that it has printed
/// is the header of the group of the block that comes next.
/// </summary>
internal sealed class FlowGroup
{
    /// <summary>Makes the group of a level. The header is given afterwards, by the one that builds the flow.</summary>
    /// <param name="level">The level of the group: 1 for the outermost group, at most 3.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not from 1 to 3.</exception>
    internal FlowGroup(int level)
    {
        if (level is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "A group has a level from 1 to 3.");
        }

        Level = level;
    }

    /// <summary>The level of the group: 1 is the outermost group, and the level of a group inside another is above that of the other.</summary>
    internal int Level { get; }

    /// <summary>
    /// The block of the header of the group, the one that the flow has in <see cref="ReportFlow.Body"/> (the same object); null if the header is not
    /// printed: the template has no header of the level, or it is not to be printed (<see cref="ReportSection.Print"/>). The group is there all the
    /// same: the sums of the rows that it has are asked for by the blocks that are in it. It is set by the one that builds the flow, before the flow
    /// is given to anyone, and not after.
    /// </summary>
    internal FlowBlock? Header { get; set; }
}

/// <summary>
/// One section that is to be printed once, in its place in the flow, with what the values of its texts and its images are asked with. It is made by
/// the data side (from the rows that were put in order and divided in groups) and read by the layout and by the one that draws; it has no text and no
/// value. A block is told apart from every other by its object (not by what it holds): two blocks that have the same rows are two blocks.
/// </summary>
/// <param name="Section">The section of the template, the object that <see cref="ReportTemplate.Sections"/> has. It is to be printed
/// (<see cref="ReportSection.Print"/>).</param>
/// <param name="SectionIndex">The place of the section in <see cref="ReportTemplate.Sections"/>, from 0; the path of its elements has it
/// (<see cref="ReportPaths"/>).</param>
/// <param name="ValueRow">The row that the values of the columns come from, as a number among the rows that were put in order, from 0: the first row
/// of the group for a group header, the last for a group footer, the row itself for a detail, the first row of the report for the report header and
/// the last for the report footer. -1 when the report has no row. No row is, then, the row of the values of a column: they are empty.</param>
/// <param name="FirstRow">The first row that a sum or a count of the section covers, from 0: that of its group for a group header and a group footer,
/// and of the report for every other section. For a detail it is the row.</param>
/// <param name="LastRow">The last row that a sum or a count of the section covers, as <paramref name="FirstRow"/> says. The range is whole: it has
/// the rows from the first to the last, both included. With no row it is -1 and <paramref name="FirstRow"/> is 0, an empty range.</param>
/// <param name="Inside">The groups that the block is in, from the outermost to the innermost: the groups that a header that is printed again on a new
/// page is chosen from. A detail has all the groups of the template. A group footer of level l has the groups from level 1 to l, its own too. A group
/// header of level l has the groups from level 1 to l - 1. The report header, and the report footer, have none. The list is not changed after the
/// flow is made.</param>
internal sealed record FlowBlock(
    ReportSection Section,
    int SectionIndex,
    int ValueRow,
    int FirstRow,
    int LastRow,
    IReadOnlyList<FlowGroup> Inside)
{
    /// <summary>Whether another block is this block: the same object.</summary>
    public bool Equals(FlowBlock? other) => ReferenceEquals(this, other);

    /// <summary>The hash code of the object.</summary>
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

    /// <summary>The kind of the section and its place, the row of its values and its range of rows; it does not go into the groups.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Section.Kind} Sections[{SectionIndex}] row {ValueRow} of {FirstRow}..{LastRow}");
}

/// <summary>
/// The sections of a report that are to be printed, in the order in which they are printed, as the data side finds them. It is all that the layout
/// needs to know of the rows, and what it does not need is not in it.
/// </summary>
/// <param name="ReportHeader">The block of the report header, or null if the template has none or it is not printed. It is not in
/// <paramref name="Body"/>: it is printed before the body, on the first page.</param>
/// <param name="Body">The group headers, the details, the group footers and the report footer, in the order in which they are printed, and only the
/// sections that are printed. A header comes before the rows of its group, and a footer after. The page header and the page footer are not in it: the
/// layout takes them from the template and asks for their values with the row that it chooses (<see cref="IReportValues.GetText"/>), the first
/// section of a page for the header and the last for the footer, with the whole report for the range of their sums. The sections of a repeated
/// header are not counted for that, the report header is (on the first page), and a page that has none of those sections has the row of the report
/// header, or else 0 if there are rows, or else -1.</param>
/// <param name="RowCount">The number of the rows of the data. 0 when there is none; then the flow has the report header and the report footer, if
/// they are printed, and nothing else.</param>
internal sealed record ReportFlow(FlowBlock? ReportHeader, IReadOnlyList<FlowBlock> Body, int RowCount);
