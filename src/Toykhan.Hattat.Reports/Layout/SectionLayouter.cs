using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Reports;

/// <summary>An element of a section as it is printed.</summary>
/// <param name="Element">The element of the template.</param>
/// <param name="Path">The path of the element in the template (<see cref="ReportPaths.Element"/>).</param>
/// <param name="Top">The top of the element, in units from the top of the section: its design top and how far it slides down.</param>
/// <param name="Height">The height of the element, in units: its design height and what a text has grown, or what a rectangle or a vertical line
/// that stretches to the section has taken to reach the bottom of the section.</param>
/// <param name="Text">The lines that are printed, or null for what is not a text, for a page number (its text is known when the pages are counted)
/// and for a text that is empty.</param>
/// <param name="TextTop">The top of the first line, in units from the top of the section: <paramref name="Top"/> and the distance that the place
/// in the height of the box adds. The same as <paramref name="Top"/> for an element that is not a text.</param>
internal sealed record LaidOutElement(ReportElement Element, string Path, long Top, long Height, TextLayout? Text, long TextTop);

/// <summary>A section as it is printed: as high as it is designed and as much as its texts have grown, with its elements in the order of the
/// template.</summary>
/// <param name="Section">The section of the template.</param>
/// <param name="SectionIndex">The place of the section in the template.</param>
/// <param name="Height">The printed height, in units.</param>
/// <param name="Elements">The elements, in the order of the template.</param>
internal sealed record LaidOutSection(ReportSection Section, int SectionIndex, long Height, IReadOnlyList<LaidOutElement> Elements);

/// <summary>
/// Lays a section out for one row: asks the values for the texts, fits each in its box, slides what is under a box that grows, and gives the section
/// the height that it comes to. It is where a text that grows is limited by the room that the body of a page has left. A layout does not depend on
/// the page that a section is printed on, so it is made once and used again on every page.
/// </summary>
internal sealed class SectionLayouter
{
    private readonly IReportValues _values;
    private readonly TextFitter _fitter;

    /// <summary>Makes a layouter that asks the values for texts and tells what is cut to the collector.</summary>
    /// <param name="values">The values of the report.</param>
    /// <param name="fonts">The fonts of the report.</param>
    /// <param name="missingGlyphs">What a layout does with a character that no font has.</param>
    /// <param name="warnings">The collector that a cut text is told to.</param>
    internal SectionLayouter(IReportValues values, FontCollection fonts, MissingGlyphBehavior missingGlyphs, WarningCollector warnings)
    {
        ArgumentNullException.ThrowIfNull(values);
        _values = values;
        _fitter = new TextFitter(fonts, missingGlyphs, warnings);
    }

    /// <summary>
    /// Lays a section out. The texts are asked for in the order of the template, and then fitted and slid in the order of their design tops (the
    /// one that comes first in the template first, when two have the same top): an element slides by the most that the elements above it have slid
    /// and grown, and the section is as high as it is designed and as much as the most that any element has slid and grown. A page header and a
    /// page footer do not grow, and the other sections may grow by the room that the body has left over their design height.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="sectionIndex">The place of the section in the template, for the paths of its elements.</param>
    /// <param name="valueRow">The row that the values of columns come from, or -1 for none.</param>
    /// <param name="firstRow">The first row of the range that a sum or a count covers.</param>
    /// <param name="lastRow">The last row of the range.</param>
    /// <param name="bodyHeight">The height of the body of a page, in units.</param>
    /// <returns>The section as it is printed.</returns>
    internal LaidOutSection LayOut(ReportSection section, int sectionIndex, int valueRow, int firstRow, int lastRow, long bodyHeight)
    {
        ArgumentNullException.ThrowIfNull(section);
        var elements = section.Elements;
        var count = elements.Count;
        var designHeight = ReportUnits.Of(section.Height);
        var growing = section.Kind is not (ReportSectionKind.PageHeader or ReportSectionKind.PageFooter);
        var share = growing ? Math.Max(0, bodyHeight - designHeight) : 0;

        var tops = new long[count];
        var heights = new long[count];
        var paths = new string[count];
        var naturals = new NaturalText?[count];
        for (var i = 0; i < count; i++)
        {
            (tops[i], heights[i]) = DesignOf(elements[i]);
            paths[i] = ReportPaths.Element(sectionIndex, i);
            if (elements[i] is ReportTextElement text and not PageNumberElement)
            {
                var value = _values.GetText(text, paths[i], valueRow, firstRow, lastRow);
                naturals[i] = _fitter.Measure(text, value, growing && text.CanGrow);
            }
        }

        // The calculation order: by design top, and by place in the template when two have the same.
        var order = Enumerable.Range(0, count).OrderBy(i => tops[i]).ThenBy(i => i).ToArray();
        var shifts = new long[count];
        var placed = new PlacedText[count];
        var pushes = new long[count];
        var done = 0;
        foreach (var i in order)
        {
            // A stretched element has no growth of its own, so what it passes on down is only what the elements above it pass on, and those are above
            // whatever it is above (the order is by top): it pushes nobody that is not pushed by them already, and it needs no case of its own.
            long shift = 0;
            for (var d = 0; d < done; d++)
            {
                var above = order[d];
                if (ReportUnits.IsAbove(tops[above] + heights[above], tops[i]))
                {
                    shift = Math.Max(shift, pushes[above]);
                }
            }

            shifts[i] = shift;
            if (naturals[i] is { } natural)
            {
                placed[i] = _fitter.Place(natural, paths[i], shift, share);
            }

            pushes[i] = shift + placed[i].Growth;
            done++;
        }

        var growth = pushes.Length == 0 ? 0 : pushes.Max();
        var laid = new LaidOutElement[count];
        for (var i = 0; i < count; i++)
        {
            var top = tops[i] + shifts[i];
            var height = IsStretched(elements[i]) ? tops[i] + heights[i] + growth - top : heights[i] + placed[i].Growth;
            laid[i] = new LaidOutElement(elements[i], paths[i], top, height, placed[i].Layout, top + placed[i].Offset);
        }

        return new LaidOutSection(section, sectionIndex, designHeight + growth, laid);
    }

    // The top and the height of an element as it is designed, in units. A line is as high as its length if it is vertical and as high as it is thick
    // if it is horizontal.
    private static (long Top, long Height) DesignOf(ReportElement element) => element switch
    {
        ReportTextElement text => (ReportUnits.Of(text.Y), ReportUnits.Of(text.Height)),
        RectangleElement rectangle => (ReportUnits.Of(rectangle.Y), ReportUnits.Of(rectangle.Height)),
        ImageElement image => (ReportUnits.Of(image.Y), ReportUnits.Of(image.Height)),
        LineElement line => (ReportUnits.Of(line.Y), ReportUnits.Of(line.Orientation == LineOrientation.Vertical ? line.Length : line.Thickness)),
        _ => throw new ArgumentException("An element of the section is of a kind that the layout does not know."),
    };

    // A rectangle and a vertical line may stretch to the height of the section. A horizontal line that stretches is not a line that the template
    // validation lets through.
    private static bool IsStretched(ReportElement element) => element switch
    {
        RectangleElement rectangle => rectangle.StretchToSection,
        LineElement line => line.StretchToSection && line.Orientation == LineOrientation.Vertical,
        _ => false,
    };
}
