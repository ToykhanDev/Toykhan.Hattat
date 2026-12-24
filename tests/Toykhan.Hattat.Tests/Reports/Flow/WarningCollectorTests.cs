using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class WarningCollectorTests
{
    private const string Cover = "Sections[3].Elements[3]";
    private const string Title = "Sections[3].Elements[0]";
    private const string Footer = "Sections[4].Elements[0]";

    // A warning as a line, for the lists that are compared: kind, path, name, count.
    private static string[] Lines(WarningCollector collector) => collector.ToList()
        .Select(w => string.Create(CultureInfo.InvariantCulture, $"{w.Kind} {w.Path} {w.Name ?? "-"} x{w.Count}")).ToArray();

    [Fact]
    public void Warnings_of_one_element_are_counted()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");
        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");
        collector.Add(ReportWarningKind.TextCut, Title, null);
        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");

        OrdinalAssert.Equal(
            [
                "MissingImage Sections[3].Elements[3] cover x3",
                "TextCut Sections[3].Elements[0] - x1",
            ],
            Lines(collector));
    }

    [Fact]
    public void A_warning_has_its_kind_its_path_its_name_its_count_and_a_message()
    {
        var collector = new WarningCollector();
        collector.Add(ReportWarningKind.NotANumber, Footer, "price");
        collector.Add(ReportWarningKind.NotANumber, Footer, "price");

        var warning = Assert.Single(collector.ToList());

        Assert.Equal(ReportWarningKind.NotANumber, warning.Kind);
        OrdinalAssert.Equal([Footer, "price"], [warning.Path, warning.Name]);
        Assert.Equal(2, warning.Count);
        Assert.False(string.IsNullOrWhiteSpace(warning.Message));
    }

    [Fact]
    public void The_same_kind_in_two_places_is_two_warnings()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");
        collector.Add(ReportWarningKind.MissingImage, "Sections[5].Elements[0]", "cover");

        OrdinalAssert.Equal(
            ["MissingImage Sections[3].Elements[3] cover x1", "MissingImage Sections[5].Elements[0] cover x1"],
            Lines(collector));
    }

    [Fact]
    public void The_same_kind_and_place_with_two_names_is_two_warnings()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.TextCut, Title, "a");
        collector.Add(ReportWarningKind.TextCut, Title, "b");
        collector.Add(ReportWarningKind.TextCut, Title, null);

        Assert.Equal(3, collector.ToList().Count);
    }

    [Fact]
    public void Names_are_told_apart_by_their_code_units_and_not_by_the_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            var collector = new WarningCollector();

            collector.Add(ReportWarningKind.MissingImage, Cover, "Cover");
            collector.Add(ReportWarningKind.MissingImage, Cover, "cover");
            collector.Add(ReportWarningKind.MissingImage, Cover, "COVER");
            collector.Add(ReportWarningKind.MissingImage, Cover, "cover");

            OrdinalAssert.Equal(
                [
                    "MissingImage Sections[3].Elements[3] Cover x1",
                    "MissingImage Sections[3].Elements[3] cover x2",
                    "MissingImage Sections[3].Elements[3] COVER x1",
                ],
                Lines(collector));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_missing_column_is_one_warning_for_every_element_that_uses_it_and_keeps_the_place_that_met_it_first()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.MissingColumn, Title, "title");
        collector.Add(ReportWarningKind.MissingColumn, Footer, "title");
        collector.Add(ReportWarningKind.MissingColumn, Title, "title");
        collector.Add(ReportWarningKind.MissingColumn, Cover, "cover");

        OrdinalAssert.Equal(
            [
                "MissingColumn Sections[3].Elements[0] title x3",
                "MissingColumn Sections[3].Elements[3] cover x1",
            ],
            Lines(collector));
    }

    [Fact]
    public void A_missing_column_that_a_key_of_the_groups_and_an_element_name_is_a_count_for_each_place_that_names_it()
    {
        var collector = new WarningCollector();

        // The keys are told before the rows are read, so the path that stays is that of a key. The same column is not a key of the groups and of
        // the sorting both (the check of the template refuses it); an element that is asked for once is the other place.
        collector.Add(ReportWarningKind.MissingColumn, ReportPaths.Group(1), "shelf");
        collector.Add(ReportWarningKind.MissingColumn, Title, "shelf");
        collector.Add(ReportWarningKind.MissingColumn, ReportPaths.Sorting(2), "title");

        OrdinalAssert.Equal(
            [
                "MissingColumn Groups[1] shelf x2",
                "MissingColumn Sorting[2] title x1",
            ],
            Lines(collector));
    }

    [Fact]
    public void A_missing_parameter_is_one_warning_for_every_element_that_uses_it_and_keeps_the_place_that_met_it_first()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.MissingParameter, Footer, "printedBy");
        collector.Add(ReportWarningKind.MissingParameter, Title, "printedBy");

        OrdinalAssert.Equal(["MissingParameter Sections[4].Elements[0] printedBy x2"], Lines(collector));
    }

    [Fact]
    public void A_missing_column_and_a_missing_parameter_of_one_name_are_two_warnings()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.MissingColumn, Title, "price");
        collector.Add(ReportWarningKind.MissingParameter, Title, "price");

        Assert.Equal(2, collector.ToList().Count);
    }

    [Fact]
    public void The_warnings_are_in_the_order_in_which_each_was_first_met()
    {
        var collector = new WarningCollector();

        collector.Add(ReportWarningKind.TextCut, Title, null);
        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");
        collector.Add(ReportWarningKind.TextCut, Title, null);
        collector.Add(ReportWarningKind.SectionTooTall, "Sections[1]", null);
        collector.Add(ReportWarningKind.MissingImage, Cover, "cover");

        OrdinalAssert.Equal(
            [
                "TextCut Sections[3].Elements[0] - x2",
                "MissingImage Sections[3].Elements[3] cover x2",
                "SectionTooTall Sections[1] - x1",
            ],
            Lines(collector));
    }

    [Fact]
    public void A_collector_that_has_nothing_gives_an_empty_list()
    {
        Assert.Empty(new WarningCollector().ToList());
    }

    [Fact]
    public void A_list_that_was_given_is_not_changed_by_what_is_added_after_it()
    {
        var collector = new WarningCollector();
        collector.Add(ReportWarningKind.TextCut, Title, null);
        var first = collector.ToList();

        collector.Add(ReportWarningKind.TextCut, Title, null);
        collector.Add(ReportWarningKind.SectionTooTall, "Sections[1]", null);

        Assert.Single(first);
        Assert.Equal(1, first[0].Count);
        Assert.Equal(2, collector.ToList().Count);
        Assert.Equal(2, collector.ToList()[0].Count);
    }

    [Theory]
    [InlineData(ReportWarningKind.MissingColumn, "title", "The data has no column \"title\"; its value is empty.")]
    [InlineData(ReportWarningKind.MissingParameter, "printedBy", "The parameters have no parameter \"printedBy\"; its value is empty.")]
    [InlineData(ReportWarningKind.NotANumber, "price", "A value of the column \"price\" is not a number; it is left out of the sum.")]
    [InlineData(ReportWarningKind.NotANumber, null, "A value that is summed is not a number; it is left out of the sum.")]
    [InlineData(ReportWarningKind.MissingImage, "cover", "No image was found for \"cover\"; nothing is drawn.")]
    [InlineData(ReportWarningKind.MissingImage, null, "No image was found; nothing is drawn.")]
    [InlineData(
        ReportWarningKind.TextCut,
        null,
        "A text is cut with an ellipsis, because it is wider than its box or has more lines than may be printed.")]
    [InlineData(
        ReportWarningKind.SectionTooTall,
        null,
        "A section is higher than the body of a page; it is printed anyway and may go beyond the body of the page.")]
    [InlineData(
        ReportWarningKind.RepeatedHeaderDropped,
        null,
        "A header that is to be repeated does not fit on a page with what follows it; it is left out of the page.")]
    [InlineData(
        ReportWarningKind.ImagePartNotDrawn,
        "logo",
        "The image \"logo\" has parts that are not drawn, or not as the file says; the warnings of the document say which.")]
    [InlineData(
        ReportWarningKind.ImagePartNotDrawn,
        null,
        "An image has parts that are not drawn, or not as the file says; the warnings of the document say which.")]
    public void The_collector_writes_the_message_from_the_kind_and_the_name_only(ReportWarningKind kind, string? name, string expected)
    {
        var collector = new WarningCollector();

        collector.Add(kind, Cover, name);

        OrdinalAssert.Equal([expected], [collector.ToList()[0].Message]);
    }

    [Fact]
    public void A_message_is_the_same_in_every_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            var collector = new WarningCollector();
            for (var i = 0; i < 12; i++)
            {
                collector.Add(ReportWarningKind.NotANumber, Footer, "price");
            }

            OrdinalAssert.Equal(
                ["A value of the column \"price\" is not a number; it is left out of the sum."],
                [collector.ToList()[0].Message]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(ReportWarningKind.MissingColumn)]
    [InlineData(ReportWarningKind.MissingParameter)]
    public void A_missing_column_and_a_missing_parameter_have_to_say_which(ReportWarningKind kind)
    {
        var collector = new WarningCollector();

        Assert.Throws<ArgumentNullException>("name", () => collector.Add(kind, Title, null));
        Assert.Empty(collector.ToList());
    }

    [Fact]
    public void A_warning_has_to_have_a_path_and_a_kind_that_is_one_of_the_kinds()
    {
        var collector = new WarningCollector();

        Assert.Throws<ArgumentNullException>("path", () => collector.Add(ReportWarningKind.TextCut, null!, null));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => collector.Add((ReportWarningKind)99, Title, null));
        Assert.Empty(collector.ToList());
    }
}
