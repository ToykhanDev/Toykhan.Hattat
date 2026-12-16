using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

/// <summary>
/// Shows that the contract between the data and the layout is enough: the three parts that are made apart (the data side, the layout and the drawing)
/// do what they have to with the types of the contract and nothing else. Each test does by hand, with only these types, what the part would do with
/// them, for the acceptance layout of the design (<see cref="AcceptanceSample"/>) and for the report that has no row.
/// </summary>
/// <remarks>
/// The part that is shown here is the one that the contract has to carry: the rows that a section is given (the row of its values and the range of
/// its sums), the header that is printed again on a new page, the rows of the page header and of the page footer, the image of an element, the text
/// of a page number, and the paths of the warnings. How the heights are added and where the page breaks fall is the layout's own; here the breaks are
/// the five pages of the design (<see cref="AcceptanceSample.PageStarts"/>).
/// </remarks>
public class ContractWalkthroughTests
{
    private static readonly ReportTemplate Template = AcceptanceSample.Template();
    private static readonly ReportFlow Flow = AcceptanceSample.Flow(Template);

    // The values of the acceptance report as the fake gives them: a column is its name and the row, a sum is its function, its column and its range,
    // and the cover of a row is the key that has the number of the row after the first.
    private static FakeValues Values() => new()
    {
        TextFor = ask => ask.Element switch
        {
            ColumnElement column => $"{column.Column}={ask.ValueRow}",
            AggregateElement sum => $"{sum.Function}({sum.Column})={ask.FirstRow}..{ask.LastRow}",
            _ => null,
        },
        KeyFor = ask => ask.ValueRow < 0 ? null : string.Create(CultureInfo.InvariantCulture, $"cover-{ask.ValueRow + 1:00}"),
    };

    // What the layout does when a page is opened above a section: the headers of the groups that the section is in that are to be printed again, from
    // the outermost to the innermost. A header is printed again if its group is marked for it and the header was printed before (it has its place in
    // the body before the section): a header that is the section itself, or that comes after it, is not.
    private static List<FlowBlock> RepeatedHeaders(ReportFlow flow, int next)
    {
        var repeated = new List<FlowBlock>();
        foreach (var group in flow.Body[next].Inside)
        {
            if (group.Header is { } header && header.Section.RepeatOnEveryPage && PlaceOf(flow, header) < next)
            {
                repeated.Add(header);
            }
        }

        return repeated;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int PlaceOf(ReportFlow flow, FlowBlock block)
    {
        for (var i = 0; i < flow.Body.Count; i++)
        {
            if (ReferenceEquals(flow.Body[i], block))
            {
                return i;
            }
        }

        return -1;
    }

    // What the drawing does with a block: it asks for the text of each element with the rows that the block has, and for the image of each image
    // element; a page number is not asked for. A line of what is drawn for each element.
    private static List<string> Draw(FlowBlock block, IReportValues values, ImageResolver images) =>
        Draw(block.Section, block.SectionIndex, block.ValueRow, block.FirstRow, block.LastRow, values, images);

    private static List<string> Draw(
        ReportSection section,
        int sectionIndex,
        int valueRow,
        int firstRow,
        int lastRow,
        IReportValues values,
        ImageResolver images)
    {
        var drawn = new List<string>();
        for (var i = 0; i < section.Elements.Count; i++)
        {
            var path = ReportPaths.Element(sectionIndex, i);
            switch (section.Elements[i])
            {
                case PageNumberElement page:
                    drawn.Add("page " + page.Pattern);
                    break;
                case ReportTextElement text:
                    drawn.Add(values.GetText(text, path, valueRow, firstRow, lastRow));
                    break;
                case ImageElement image:
                    drawn.Add(images.Find(values.GetImageKey(image, path, valueRow), image, path) is null ? "no image" : "image");
                    break;
            }
        }

        return drawn;
    }

    // The page header and the page footer of a page: the layout gives the row, the range is the whole report.
    private static (List<string> Header, List<string> Footer) PageBands(
        ReportFlow flow,
        int headerRow,
        int footerRow,
        IReportValues values,
        ImageResolver images) =>
        (
            Draw(Template.Sections[AcceptanceSample.PageHeader], AcceptanceSample.PageHeader, headerRow, 0, flow.RowCount - 1, values, images),
            Draw(Template.Sections[AcceptanceSample.PageFooter], AcceptanceSample.PageFooter, footerRow, 0, flow.RowCount - 1, values, images));

    private static ImageResolver Images(WarningCollector warnings, params string[] known) =>
        new(key => known.Contains(key, StringComparer.Ordinal) ? ImageStubs.New() : null, warnings);

    [Fact]
    public void The_five_pages_of_the_design_start_where_the_acceptance_sample_says_and_the_first_blocks_are_what_the_design_shows()
    {
        var starts = AcceptanceSample.PageStarts;

        Assert.Equal(5, starts.Count);
        Assert.Equal(
            [
                (ReportSectionKind.GroupHeader, 1),
                (ReportSectionKind.GroupHeader, 2),
                (ReportSectionKind.GroupHeader, 3),
                (ReportSectionKind.GroupHeader, 1),
                (ReportSectionKind.GroupHeader, 2),
            ],
            starts.Select(place => (Flow.Body[place].Section.Kind, Flow.Body[place].Section.GroupLevel)));
    }

    [Fact]
    public void The_rows_of_the_page_header_and_the_page_footer_of_each_page_come_from_the_first_and_the_last_block_of_the_page()
    {
        var starts = AcceptanceSample.PageStarts;
        var rows = new List<(int Header, int Footer)>();
        for (var page = 0; page < starts.Count; page++)
        {
            var first = Flow.Body[starts[page]];
            var last = Flow.Body[(page + 1 < starts.Count ? starts[page + 1] : Flow.Body.Count) - 1];
            rows.Add((first.ValueRow, last.ValueRow));
        }

        Assert.Equal([(0, 0), (0, 2), (3, 5), (6, 6), (6, 7)], rows);
    }

    [Fact]
    public void The_page_header_and_the_page_footer_are_asked_for_with_the_row_of_the_page_and_the_whole_report_for_their_range()
    {
        var values = Values();
        var warnings = new WarningCollector();

        // The third page: its first block is the header of the shelf S2 (row 3) and its last the note of the list (row 5).
        var (header, footer) = PageBands(Flow, 3, 5, values, Images(warnings));

        OrdinalAssert.Equal(["order=3"], header);
        OrdinalAssert.Equal(["title=5", "page {page} / {pages}"], footer);
        OrdinalAssert.Equal(
            [
                "text Sections[0].Elements[0] row 3 of 0..7",
                "text Sections[6].Elements[0] row 5 of 0..7",
            ],
            values.Asked());
    }

    [Fact]
    public void The_header_that_is_printed_again_has_the_values_of_its_own_group_and_not_those_of_the_row_that_comes_next()
    {
        var values = Values();
        var images = Images(new WarningCollector());

        // The third page opens above the header of the shelf S2 (the sixth block of the body, row 3 of the list that is rows 0 to 5).
        var repeated = RepeatedHeaders(Flow, AcceptanceSample.PageStarts[2]);

        var header = Assert.Single(repeated);
        Assert.Same(Flow.Body[1], header);
        OrdinalAssert.Equal(["Books on the order", "Count()=0..5"], Draw(header, values, images));
        OrdinalAssert.Equal(["text Sections[2].Elements[0] row 0 of 0..5", "text Sections[2].Elements[1] row 0 of 0..5"], values.Asked());
    }

    [Fact]
    public void The_headers_that_are_printed_again_are_chosen_from_the_groups_of_the_block_that_comes_next_and_are_in_their_order()
    {
        // Before each block of the body, the headers that a new page above it would print again.
        var repeated = Enumerable.Range(0, Flow.Body.Count)
            .Select(place => string.Join(",", RepeatedHeaders(Flow, place).Select(header => Number(PlaceOf(Flow, header)))))
            .ToArray();

        // The list header (the second block) is printed again above everything that is in its list, and not above itself, nor above the note of the
        // list's group... the note is in the list, so it is printed above that too; the form of B and the list header of B are not in A's list.
        OrdinalAssert.Equal(
            [
                string.Empty, string.Empty, "1", "1", "1", "1", "1", "1", "1", "1", "1", "1",
                string.Empty, string.Empty, "13", "13", "13", "13",
            ],
            repeated);
    }

    [Fact]
    public void A_header_of_a_group_whose_header_is_not_printed_is_not_among_the_headers_that_are_printed_again()
    {
        var template = TemplateSamples.EditSection(Template, AcceptanceSample.ListHeader, section => section with { Print = false });
        var flow = AcceptanceSample.Flow(template);

        var detail = flow.Body.First(block => block.Section.Kind == ReportSectionKind.Detail);
        Assert.Equal(3, detail.Inside.Count);
        Assert.Null(detail.Inside[1].Header);
        Assert.Empty(RepeatedHeaders(flow, flow.Body.ToList().IndexOf(detail)));
    }

    [Fact]
    public void A_block_is_drawn_with_the_row_and_the_range_that_it_has_and_a_sum_of_a_group_is_the_sum_of_its_range()
    {
        var values = Values();
        var images = Images(new WarningCollector(), "cover-03");

        // The note of the list of A: its values are those of the last row, its sums those of the whole list.
        var note = Flow.Body[11];
        OrdinalAssert.Equal(["Sum(price)=0..5", "Count()=0..5"], Draw(note, values, images));

        // A book: its row, and the range of that row.
        OrdinalAssert.Equal(["title=2", "price=2", "image"], Draw(Flow.Body[5], values, images));
    }

    [Fact]
    public void The_image_of_an_element_is_asked_for_by_the_row_and_found_by_its_key_and_what_is_missing_is_a_warning_at_the_path_of_the_element()
    {
        var values = new FakeValues();
        values.Keys["Sections[4].Elements[2]"] = "cover-99";
        var warnings = new WarningCollector();
        var images = Images(warnings, "cover-03");

        var drawn = Draw(Flow.Body[3], values, images);
        var found = images.Find("cover-03", (ImageElement)Template.Sections[AcceptanceSample.Book].Elements[2], "Sections[4].Elements[2]");

        Assert.Equal("no image", drawn[2]);
        Assert.NotNull(found);
        var warning = Assert.Single(warnings.ToList());
        Assert.Equal(ReportWarningKind.MissingImage, warning.Kind);
        OrdinalAssert.Equal(["Sections[4].Elements[2]", "cover"], [warning.Path, warning.Name]);
        Assert.DoesNotContain("cover-99", warning.Message, StringComparison.Ordinal);
        Assert.Contains(values.KeyAsks, ask => ask.ValueRow == 0 && ask.Path == "Sections[4].Elements[2]");
    }

    [Fact]
    public void A_book_that_has_no_cover_is_no_warning()
    {
        var values = new FakeValues();
        values.Keys["Sections[4].Elements[2]"] = string.Empty;
        var warnings = new WarningCollector();

        var drawn = Draw(Flow.Body[7], values, Images(warnings, "cover-04"));

        Assert.Equal("no image", drawn[2]);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void The_text_of_a_page_number_is_not_asked_of_the_values_and_the_pattern_is_in_the_element()
    {
        var values = Values();

        var (_, footer) = PageBands(Flow, 0, 0, values, Images(new WarningCollector()));

        Assert.Equal(2, values.TextAsks.Count);
        Assert.DoesNotContain(values.TextAsks, ask => ask.Element is PageNumberElement);
        OrdinalAssert.Equal(["page {page} / {pages}"], [footer[1]]);
        var element = Assert.IsType<PageNumberElement>(Template.Sections[AcceptanceSample.PageFooter].Elements[1]);
        Assert.Throws<InvalidOperationException>(() => values.GetText(element, "Sections[6].Elements[1]", 0, 0, 7));
    }

    [Fact]
    public void A_report_that_has_no_row_is_drawn_with_no_row_and_an_empty_range()
    {
        var template = TemplateSamples.Valid();
        var flow = FlowOf.For(template, 0).ReportHeader().ReportFooter().Done();
        var values = Values();
        var images = Images(new WarningCollector());

        var header = Draw(flow.ReportHeader!, values, images);
        var footer = Draw(flow.Body[0], values, images);

        OrdinalAssert.Equal(["Hattat Books: open orders"], header);
        OrdinalAssert.Equal(
            ["text Sections[0].Elements[0] row -1 of 0..-1", "text Sections[5].Elements[0] row -1 of 0..-1"],
            values.Asked());
        Assert.Single(footer);

        // The page header and the page footer: the row of the report header, which is -1, and the range of no rows.
        var pageHeader = template.Sections[TemplateSamples.PageHeader];
        Draw(pageHeader, TemplateSamples.PageHeader, flow.ReportHeader!.ValueRow, 0, flow.RowCount - 1, values, images);
        Assert.Equal(3, values.Asked().Count);
        OrdinalAssert.Equal(["text Sections[1].Elements[0] row -1 of 0..-1"], [values.Asked()[2]]);
    }

    [Fact]
    public void The_paths_of_the_warnings_that_the_three_parts_give_name_a_place_that_is_in_the_template()
    {
        var warnings = new WarningCollector();
        var block = Flow.Body[3];

        // The data side meets a column that is not there, in an element; the layout cuts a text and finds a section too tall and a header that does
        // not fit; the drawing does not find an image. Each says where from the block that it has and the number of the element.
        warnings.Add(ReportWarningKind.MissingColumn, ReportPaths.Element(block.SectionIndex, 0), "title");
        warnings.Add(ReportWarningKind.TextCut, ReportPaths.Element(block.SectionIndex, 0), null);
        warnings.Add(ReportWarningKind.SectionTooTall, ReportPaths.Section(block.SectionIndex), null);
        warnings.Add(ReportWarningKind.RepeatedHeaderDropped, ReportPaths.Section(Flow.Body[1].SectionIndex), null);
        warnings.Add(ReportWarningKind.MissingImage, ReportPaths.Element(block.SectionIndex, 2), "cover");

        foreach (var warning in warnings.ToList())
        {
            var place = Resolve(Template, warning.Path);
            Assert.NotNull(place);
        }

        Assert.Same(block.Section.Elements[2], Resolve(Template, ReportPaths.Element(block.SectionIndex, 2)));
        Assert.Same(block.Section, Resolve(Template, ReportPaths.Section(block.SectionIndex)));
    }

    // The place that a path of a section or an element is in a template; null if there is none.
    private static object? Resolve(ReportTemplate template, string path)
    {
        var match = Regex.Match(path, @"^Sections\[(\d+)\](?:\.Elements\[(\d+)\])?$", RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return null;
        }

        var section = template.Sections[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)];
        return match.Groups[2].Success ? section.Elements[int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)] : section;
    }

    [Fact]
    public void The_data_side_needs_the_flow_to_say_nothing_but_rows_and_groups()
    {
        // The contract has no text and no value: a flow holds rows (numbers), the sections of the template and the groups, and the values are asked
        // for.
        // Every member counts, the internal and the private ones too (not only the public): a value could be kept there as well. The one thing that
        // a record has that is not a member of the flow is the type that it compares by (EqualityContract), which is left aside.
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var flowTypes = new[] { typeof(FlowBlock), typeof(FlowGroup), typeof(ReportFlow) };
        var memberTypes = flowTypes
            .SelectMany(type => type.GetProperties(All).Where(property => !string.Equals(property.Name, "EqualityContract", StringComparison.Ordinal))
                .Select(property => property.PropertyType)
                .Concat(type.GetFields(All).Select(field => field.FieldType)))
            .Distinct()
            .ToList();

        Assert.DoesNotContain(typeof(string), memberTypes);
        Assert.DoesNotContain(typeof(object), memberTypes);
        Assert.DoesNotContain(typeof(decimal), memberTypes);
    }
}
