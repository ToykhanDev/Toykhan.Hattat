using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// How a place in a template is written in a warning and in an error: the way that the check of the template writes it (<see cref="ReportTemplate"/>
/// has the list). The data and the layout write the paths of their warnings with these, so that a path is the same whoever says it.
/// </summary>
internal static class ReportPaths
{
    /// <summary>The path of a key of the groups, from 0: <c>Groups[0]</c>.</summary>
    internal static string Group(int index) => $"Groups[{Number(index)}]";

    /// <summary>The path of a key of the sorting, from 0: <c>Sorting[1]</c>.</summary>
    internal static string Sorting(int index) => $"Sorting[{Number(index)}]";

    /// <summary>The path of a section, by its place in <see cref="ReportTemplate.Sections"/>: <c>Sections[2]</c>.</summary>
    internal static string Section(int sectionIndex) => $"Sections[{Number(sectionIndex)}]";

    /// <summary>
    /// The path of an element, by the place of its section and its own place in <see cref="ReportSection.Elements"/>: <c>Sections[2].Elements[5]</c>.
    /// </summary>
    internal static string Element(int sectionIndex, int elementIndex) => $"{Section(sectionIndex)}.Elements[{Number(elementIndex)}]";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
