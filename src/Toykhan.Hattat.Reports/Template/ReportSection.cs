namespace Toykhan.Hattat.Reports;

/// <summary>What a section of a report is for.</summary>
public enum ReportSectionKind
{
    /// <summary>Printed once, at the start of the report, before everything else.</summary>
    ReportHeader,

    /// <summary>Printed at the top of every page.</summary>
    PageHeader,

    /// <summary>Printed before the first row of a group. It is a section of a group level, 1 for the outermost group.</summary>
    GroupHeader,

    /// <summary>Printed once for each row.</summary>
    Detail,

    /// <summary>Printed after the last row of a group. It is a section of a group level, 1 for the outermost group.</summary>
    GroupFooter,

    /// <summary>Printed once, at the end of the report, after everything else.</summary>
    ReportFooter,

    /// <summary>Printed at the bottom of every page.</summary>
    PageFooter,
}

/// <summary>A band of a report: a kind, a height, and the elements that are put in it.</summary>
public sealed record ReportSection
{
    private readonly IReadOnlyList<ReportElement> _elements = ReportLists.Empty<ReportElement>();

    /// <summary>What the section is for.</summary>
    public required ReportSectionKind Kind { get; init; }

    /// <summary>
    /// The group that the section belongs to: 1 to the number of <see cref="ReportTemplate.Groups"/> (at most 3) for a group header and a group
    /// footer, 1 for the outermost group; 0 for the other kinds. A kind and a level are used by one section only.
    /// </summary>
    public int GroupLevel { get; init; }

    /// <summary>The height that the section is designed with; above 0. A section that has elements that grow is higher when it is printed.</summary>
    public required Length Height { get; init; }

    /// <summary>Whether the section is printed. The default is true. A section that is not printed is checked like any other.</summary>
    public bool Print { get; init; } = true;

    /// <summary>Whether a new page is started before the section. Only a group header and a detail may have it.</summary>
    public bool StartOnNewPage { get; init; }

    /// <summary>Whether the section is printed again at the top of every page that the group goes on to. Only a group header may have it.</summary>
    public bool RepeatOnEveryPage { get; init; }

    /// <summary>The elements, in the order in which they are drawn: the later is drawn over the earlier. Copied when it is set.</summary>
    public IReadOnlyList<ReportElement> Elements
    {
        get => _elements;
        init => _elements = ReportLists.Copy(value, nameof(Elements));
    }
}
