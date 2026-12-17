using System.Collections.ObjectModel;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// The design of a report: the page, the groups and the order of the rows, and the sections with the elements that are put in them. A
/// template is a value that does not change and is not changed by anything that happens to the lists it was made of, so one template may be
/// used for any number of reports, also at the same time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lists.</b> <see cref="Groups"/>, <see cref="Sorting"/> and <see cref="Sections"/> are copied when they are set, and so are the elements
/// of a section (<see cref="ReportSection.Elements"/>): a list that is changed afterwards does not change the template. A list that is null
/// is an <see cref="ArgumentNullException"/>. An item of a list that is null is not refused here; the check of the template reports it with its path.
/// </para>
/// <para>
/// <b>Check.</b> <see cref="Report.Render"/> checks the whole template before it reads a row, and reports all that is wrong with it at once
/// in a <see cref="ReportTemplateException"/>; the paths of its errors are <c>PageSize</c>, <c>MarginLeft</c>, <c>Groups</c> (more keys than the
/// most), <c>Groups[0]</c>, <c>Sorting[1]</c>, <c>Sections[2]</c> and <c>Sections[2].Elements[5]</c>. A width, a height or a length is above 0 when
/// it is at least one unit of the engine, 1/65,536 of a point: a size that is above 0 and less than that is an error.
/// </para>
/// <para>
/// <b>Equality.</b> Two templates are equal with <c>==</c> when their fields are, and the lists are compared as objects, not by what they hold: two
/// templates that are made apart from the same content are not equal, and a template is equal to the copy that <c>with</c> makes of it where it
/// changes nothing.
/// </para>
/// <para>
/// <b>Order of the sections.</b> What a section is for is told by its kind and its group level, and the order of <see cref="Sections"/> does not
/// change the output.
/// </para>
/// </remarks>
public sealed record ReportTemplate
{
    private readonly IReadOnlyList<ReportSortKey> _groups = ReportLists.Empty<ReportSortKey>();
    private readonly IReadOnlyList<ReportSortKey> _sorting = ReportLists.Empty<ReportSortKey>();
    private readonly IReadOnlyList<ReportSection> _sections = ReportLists.Empty<ReportSection>();

    /// <summary>The size of the pages. The default value of the type, which has no size, is an error.</summary>
    public required PageSize PageSize { get; init; }

    /// <summary>The left margin of the pages; 0 or more.</summary>
    public Length MarginLeft { get; init; }

    /// <summary>The top margin of the pages; 0 or more.</summary>
    public Length MarginTop { get; init; }

    /// <summary>The right margin of the pages; 0 or more.</summary>
    public Length MarginRight { get; init; }

    /// <summary>The bottom margin of the pages; 0 or more. The margins have to leave an area for the content.</summary>
    public Length MarginBottom { get; init; }

    /// <summary>
    /// The columns that the rows are grouped by, the outermost group first; at most three. The rows are put in order by these columns
    /// first (as <see cref="ReportSortKey.Descending"/> says), and then by <see cref="Sorting"/>. A column may be named once in
    /// <see cref="Groups"/> and <see cref="Sorting"/> together. Copied when it is set.
    /// </summary>
    public IReadOnlyList<ReportSortKey> Groups
    {
        get => _groups;
        init => _groups = ReportLists.Copy(value, nameof(Groups));
    }

    /// <summary>The columns that the rows of a group are put in order by, the first key first. Copied when it is set.</summary>
    public IReadOnlyList<ReportSortKey> Sorting
    {
        get => _sorting;
        init => _sorting = ReportLists.Copy(value, nameof(Sorting));
    }

    /// <summary>
    /// The sections. There is at most one section for each pair of kind and group level; a second one of the same pair is an error of the
    /// template. Copied when it is set.
    /// </summary>
    public required IReadOnlyList<ReportSection> Sections
    {
        get => _sections;
        init => _sections = ReportLists.Copy(value, nameof(Sections));
    }
}

/// <summary>A column that rows are put in order by, in a group or inside it.</summary>
/// <param name="Column">The name of the column, as it is in <see cref="ReportData.Columns"/>. It may not be empty.</param>
/// <param name="Descending">Whether the largest value comes first. The default is the smallest first.</param>
public sealed record ReportSortKey(string Column, bool Descending = false);

// What a template does with the lists it is given: it keeps a copy that nothing else can change.
internal static class ReportLists
{
    internal static IReadOnlyList<T> Empty<T>() => ReadOnlyCollection<T>.Empty;

    internal static IReadOnlyList<T> Copy<T>(IReadOnlyList<T>? list, string name)
    {
        ArgumentNullException.ThrowIfNull(list, name);
        return list.Count == 0 ? Empty<T>() : Array.AsReadOnly(list.ToArray());
    }
}
