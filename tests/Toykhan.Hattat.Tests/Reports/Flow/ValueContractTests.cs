using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

/// <summary>
/// What <see cref="IReportValues"/> says of a value that is not right and of the count of its warning, with the values that keep to it
/// (<see cref="ReferenceValues"/>). The data side has to give the same answers.
/// </summary>
public class ValueContractTests
{
    private static readonly TextStyle Style = new() { FontFamily = "Test", Size = 10 };

    private static readonly Dictionary<string, object?[]> Columns = new(StringComparer.Ordinal)
    {
        ["price"] = [10, 20, "n/a", null, "", 5.5m, "free"],
        ["title"] = ["A", "B", "C", "D", "E", "F", "G"],
        ["note"] = [null, null, null, null, null, null, null],
    };

    private static ReportTextElement Column(string column) =>
        new ColumnElement { Column = column, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style };

    private static ReportTextElement Sum(string? column) => Aggregate(AggregateFunction.Sum, column);

    private static ReportTextElement Count(string? column) => Aggregate(AggregateFunction.Count, column);

    private static ReportTextElement Aggregate(AggregateFunction function, string? column) =>
        new AggregateElement { Function = function, Column = column, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style };

    private static ReportTextElement Parameter(string name) =>
        new ParameterElement { Name = name, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style };

    private static (ReferenceValues Values, WarningCollector Warnings) Make(int rows = 7)
    {
        var warnings = new WarningCollector();
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal) { ["shop"] = "North" };
        return (new ReferenceValues(Columns, parameters, rows, warnings), warnings);
    }

    [Fact]
    public void A_column_or_a_parameter_that_is_missing_prints_nothing_and_is_a_warning()
    {
        var (values, warnings) = Make();

        Assert.Empty(values.GetText(Column("isbn"), "Sections[2].Elements[0]", 1, 0, 6));
        Assert.Empty(values.GetText(Parameter("year"), "Sections[2].Elements[1]", 1, 0, 6));
        Assert.Empty(values.GetText(Column("note"), "Sections[2].Elements[2]", 1, 0, 6));

        Assert.Equal(
            ["MissingColumn isbn 1", "MissingParameter year 1"],
            warnings.ToList().Select(w => $"{w.Kind} {w.Name} {w.Count}").ToArray());
    }

    [Fact]
    public void A_sum_over_a_column_that_is_missing_is_empty_and_a_count_over_it_is_0()
    {
        var (values, warnings) = Make();

        Assert.Empty(values.GetText(Sum("isbn"), "Sections[2].Elements[0]", -1, 0, 6));
        OrdinalAssert.Equal(["0"], [values.GetText(Count("isbn"), "Sections[2].Elements[1]", -1, 0, 6)]);

        var warning = Assert.Single(warnings.ToList());
        OrdinalAssert.Equal(["isbn"], [warning.Name ?? string.Empty]);
        Assert.Equal(2, warning.Count);
    }

    [Fact]
    public void A_sum_leaves_out_the_empty_values_quietly_and_what_is_not_a_number_with_a_warning_and_adds_the_rest()
    {
        var (values, warnings) = Make();

        OrdinalAssert.Equal(["35.5"], [values.GetText(Sum("price"), "Sections[2].Elements[0]", -1, 0, 6)]);

        var warning = Assert.Single(warnings.ToList());
        Assert.Equal(ReportWarningKind.NotANumber, warning.Kind);
        Assert.Equal(2, warning.Count);
    }

    [Fact]
    public void A_sum_that_has_no_number_is_empty_and_a_range_that_is_empty_has_an_empty_sum_and_a_count_of_0()
    {
        var (values, warnings) = Make();

        Assert.Empty(values.GetText(Sum("price"), "Sections[2].Elements[0]", -1, 2, 2));
        Assert.Empty(values.GetText(Sum("note"), "Sections[2].Elements[1]", -1, 0, 6));
        OrdinalAssert.Equal(["0"], [values.GetText(Count(null), "Sections[2].Elements[2]", -1, 3, 2)]);
        OrdinalAssert.Equal(["0"], [values.GetText(Count("note"), "Sections[2].Elements[3]", -1, 0, 6)]);

        Assert.Equal(1, Assert.Single(warnings.ToList()).Count);
    }

    [Fact]
    public void A_count_is_the_rows_of_the_range_or_the_values_of_the_column_that_are_not_empty()
    {
        var (values, _) = Make();

        OrdinalAssert.Equal(["7"], [values.GetText(Count(null), "Sections[2].Elements[0]", -1, 0, 6)]);
        OrdinalAssert.Equal(["5"], [values.GetText(Count("price"), "Sections[2].Elements[1]", -1, 0, 6)]);
        OrdinalAssert.Equal(["3"], [values.GetText(Count(null), "Sections[2].Elements[2]", -1, 2, 4)]);
    }

    [Fact]
    public void A_report_without_a_row_has_empty_values_an_empty_sum_and_a_count_of_0()
    {
        var (values, warnings) = Make(rows: 0);

        Assert.Empty(values.GetText(Column("title"), "Sections[0].Elements[0]", -1, 0, -1));
        Assert.Empty(values.GetText(Sum("price"), "Sections[0].Elements[1]", -1, 0, -1));
        OrdinalAssert.Equal(["0"], [values.GetText(Count(null), "Sections[0].Elements[2]", -1, 0, -1)]);
        OrdinalAssert.Equal(["0"], [values.GetText(Count("title"), "Sections[0].Elements[3]", -1, 0, -1)]);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void What_is_not_a_number_is_counted_for_each_value_once_for_a_path_and_a_range_and_not_again_when_it_is_asked_for_again()
    {
        var (values, warnings) = Make();
        const string Footer = "Sections[4].Elements[0]";

        // The two values that are not numbers (rows 2 and 6) are told once, however many times the same sum is asked for: the footer of a page is
        // asked for on every page.
        for (var page = 0; page < 5; page++)
        {
            OrdinalAssert.Equal(["35.5"], [values.GetText(Sum("price"), Footer, -1, 0, 6)]);
        }

        Assert.Equal(2, Assert.Single(warnings.ToList()).Count);

        // Another range, or another path, is another sum, and its values are told again.
        values.GetText(Sum("price"), Footer, -1, 0, 3);
        values.GetText(Sum("price"), "Sections[5].Elements[0]", -1, 0, 6);
        Assert.Equal(
            [(Footer, 3), ("Sections[5].Elements[0]", 2)],
            warnings.ToList().Select(w => (w.Path, w.Count)).ToArray());
    }

    [Fact]
    public void The_warnings_of_a_page_footer_are_a_count_a_page_and_those_of_a_block_a_count_a_block()
    {
        var (values, warnings) = Make();

        // The footer of a page is asked for on every page: a column that the data does not have is one count on each of five pages.
        for (var page = 0; page < 5; page++)
        {
            values.GetText(Column("isbn"), "Sections[5].Elements[0]", 6, 0, 6);
        }

        // A block of the flow is asked for once (its layout is used again on the pages that it is repeated on).
        values.GetText(Column("isbn"), "Sections[1].Elements[0]", 0, 0, 2);

        Assert.Equal(6, Assert.Single(warnings.ToList()).Count);
    }

    [Fact]
    public void The_key_of_an_image_is_its_key_or_the_value_of_its_column_and_null_when_there_is_none()
    {
        var (values, warnings) = Make();
        var byKey = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Key = "logo" };
        var byColumn = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "title" };
        var empty = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "note" };
        var missing = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "isbn" };

        OrdinalAssert.Equal(["logo"], [values.GetImageKey(byKey, "Sections[0].Elements[0]", 3) ?? string.Empty]);
        OrdinalAssert.Equal(["D"], [values.GetImageKey(byColumn, "Sections[0].Elements[1]", 3) ?? string.Empty]);
        Assert.Null(values.GetImageKey(byColumn, "Sections[0].Elements[1]", -1));
        Assert.Null(values.GetImageKey(empty, "Sections[0].Elements[2]", 3));
        Assert.Null(values.GetImageKey(missing, "Sections[0].Elements[3]", 3));
        Assert.Equal(ReportWarningKind.MissingColumn, Assert.Single(warnings.ToList()).Kind);
    }
}
