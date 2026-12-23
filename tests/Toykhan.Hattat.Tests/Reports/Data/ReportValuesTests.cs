using System.Globalization;
using System.Numerics;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>The text of the elements and the keys of the images, as the contract of <see cref="IReportValues"/> and the format say.</summary>
public class ReportValuesTests
{
    private static readonly TextStyle Style = new() { FontFamily = "Test", Size = 10 };
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private static ColumnElement Col(string column, ReportFormat? format = null) =>
        new() { Column = column, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style, Format = format };

    private static ParameterElement Param(string name, ReportFormat? format = null) =>
        new() { Name = name, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style, Format = format };

    private static AggregateElement Sum(string? column, ReportFormat? format = null) => Agg(AggregateFunction.Sum, column, format);

    private static AggregateElement Count(string? column, ReportFormat? format = null) => Agg(AggregateFunction.Count, column, format);

    private static AggregateElement Agg(AggregateFunction function, string? column, ReportFormat? format = null) =>
        new() { Function = function, Column = column, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style, Format = format };

    private static StaticTextElement Static(string text) => new() { Text = text, Width = Length.Mm(10), Height = Length.Mm(5), Style = Style };

    private static ImageElement Image(string? key, string? column) =>
        new() { Key = key, Column = column, Width = Length.Mm(10), Height = Length.Mm(5) };

    private sealed record Rig(ReportValues Values, WarningCollector Warnings, SortedRows Rows);

    private static Rig Make(ReportData data, ReportTemplate? template = null, ReportOptions? options = null)
    {
        var warnings = new WarningCollector();
        var rows = DataKit.Read(data, template ?? DataKit.Keys([], []), options, warnings);
        return new Rig(new ReportValues(rows, options ?? DataKit.Options(), warnings), warnings, rows);
    }

    private static ReportOptions Options(
        CultureInfo? culture = null,
        ReportFormat? format = null,
        Func<ReportValue, string?>? formatter = null,
        (string Name, object? Value)[]? parameters = null) =>
        DataKit.Options(culture) with
        {
            DefaultFormat = format ?? new ReportFormat(),
            Formatter = formatter,
            Parameters = (parameters ?? []).ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal),
        };

    // The text of an element: by default the row 0 and the whole report as the range (a last row below 0 is the last row of the rows).
    private static string Text(
        Rig rig,
        ReportTextElement element,
        int valueRow = 0,
        int first = 0,
        int last = -1,
        string path = "Sections[0].Elements[0]") =>
        rig.Values.GetText(element, path, valueRow, first, last < 0 ? rig.Rows.Count - 1 : last);

    // ---- what is not asked of the values --------------------------------------------------------------------------------------------

    [Fact]
    public void A_static_text_is_as_it_is()
    {
        var rig = Make(DataKit.Table(["a"], ["x"]));

        DataKit.Is("Order form", Text(rig, Static("Order form")));
        DataKit.Is("  two\nlines  ", Text(rig, Static("  two\nlines  ")));
        DataKit.Is(string.Empty, Text(rig, Static(string.Empty)));
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void The_text_of_a_page_number_is_not_asked_of_the_values()
    {
        var rig = Make(DataKit.Table(["a"], ["x"]));
        var element = new PageNumberElement { Width = Length.Mm(10), Height = Length.Mm(5), Style = Style };

        Assert.Throws<InvalidOperationException>(() => rig.Values.GetText(element, "Sections[0].Elements[0]", 0, 0, 0));
    }

    // ---- a block of the flow: the row and the range that its section gives ----------------------------------------------------------

    private static ReportTemplate SectionsWithValues()
    {
        ReportElement[] elements = [Col("title"), Sum("price"), Count("price"), Count(null)];
        return DataKit.Keys(
            ["shelf"],
            ["title"],
            TemplateSamples.Section(ReportSectionKind.ReportHeader, 0, 10, elements),
            TemplateSamples.Section(ReportSectionKind.GroupHeader, 1, 10, elements),
            TemplateSamples.Section(ReportSectionKind.Detail, 0, 10, Col("title"), Col("price")),
            TemplateSamples.Section(ReportSectionKind.GroupFooter, 1, 10, elements),
            TemplateSamples.Section(ReportSectionKind.ReportFooter, 0, 10, elements));
    }

    private static ReportData Shelves() => DataKit.Table(
        ["shelf", "title", "price"],
        ["S2", "d", null],
        ["S1", "b", 20],
        ["S3", "e", "n/a"],
        ["S2", "c", 5.5m],
        ["S1", "a", 10]);

    private static IReadOnlyList<string> Lines(Rig rig, ReportTemplate template)
    {
        var flow = FlowBuilder.Build(template, rig.Rows);
        var blocks = new List<FlowBlock>();
        if (flow.ReportHeader is not null)
        {
            blocks.Add(flow.ReportHeader);
        }

        blocks.AddRange(flow.Body);
        return blocks.Select(block => string.Join(
            "|",
            block.Section.Elements.Select((element, place) => rig.Values.GetText(
                (ReportTextElement)element,
                ReportPaths.Element(block.SectionIndex, place),
                block.ValueRow,
                block.FirstRow,
                block.LastRow)))).ToArray();
    }

    [Fact]
    public void A_block_has_the_values_of_the_row_and_the_totals_of_the_range_that_its_section_gives()
    {
        var template = SectionsWithValues();
        var rig = Make(Shelves(), template);

        // The report header has the first row and the whole report; a group header the first row of the group and the group, a group footer the last
        // row of the group and the group, a detail its row, and the report footer the last row and the whole report.
        OrdinalAssert.Equal(
            [
                "a|35.5|4|5",
                "a|30|2|2",
                "a|10",
                "b|20",
                "b|30|2|2",
                "c|5.5|1|2",
                "c|5.5",
                "d|",
                "d|5.5|1|2",
                "e||1|1",
                "e|n/a",
                "e||1|1",
                "e|35.5|4|5",
            ],
            Lines(rig, template));
    }

    [Fact]
    public void What_is_not_a_number_in_a_total_is_told_with_the_path_of_the_element_that_asked_for_it_and_once_for_a_range()
    {
        var template = SectionsWithValues();
        var rig = Make(Shelves(), template);

        Lines(rig, template);
        Lines(rig, template);

        // The report header, the header and the footer of the shelf S3 and the report footer sum the value that is "n/a"; the group header has
        // one path for the three shelves, and only the shelf that has the value tells it. Asking for all the blocks a second time adds nothing.
        OrdinalAssert.Equal(
            [
                "NotANumber Sections[0].Elements[1] price x1",
                "NotANumber Sections[1].Elements[1] price x1",
                "NotANumber Sections[3].Elements[1] price x1",
                "NotANumber Sections[4].Elements[1] price x1",
            ],
            DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void The_page_header_and_the_page_footer_have_the_row_that_the_layout_gives_and_the_whole_report()
    {
        var rig = Make(Shelves(), SectionsWithValues());

        // The page header of the second page: the row of the first section on the page, and the whole report for the totals.
        DataKit.Is("b", Text(rig, Col("title"), valueRow: 1, first: 0, last: 4));
        DataKit.Is("35.5", Text(rig, Sum("price"), valueRow: 1, first: 0, last: 4));
        DataKit.Is("4", Text(rig, Count("price"), valueRow: 1, first: 0, last: 4));
        DataKit.Is("5", Text(rig, Count(null), valueRow: 1, first: 0, last: 4));
    }

    [Fact]
    public void A_missing_column_of_the_page_footer_is_a_count_a_page_and_its_sum_that_has_values_that_are_not_numbers_is_told_once()
    {
        var rig = Make(Shelves(), SectionsWithValues());

        for (var page = 0; page < 3; page++)
        {
            DataKit.Is(string.Empty, Text(rig, Col("isbn"), valueRow: 4, first: 0, last: 4, path: "Sections[5].Elements[0]"));
            DataKit.Is("35.5", Text(rig, Sum("price"), valueRow: 4, first: 0, last: 4, path: "Sections[5].Elements[1]"));
        }

        OrdinalAssert.Equal(
            ["MissingColumn Sections[5].Elements[0] isbn x3", "NotANumber Sections[5].Elements[1] price x1"],
            DataKit.Lines(rig.Warnings));
    }

    // ---- sums ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_sum_adds_every_type_of_number_in_a_decimal()
    {
        object?[] values =
        [
            1, 2L, 3.5m, 4.25, 0.5f, (Half)1, (byte)1, (sbyte)-1, (short)1, (ushort)1, 1u, 1UL,
            (nint)1, (nuint)1, (Int128)1, (UInt128)1, BigInteger.One,
        ];
        var rig = Make(DataKit.Table(["v"], values.Select(value => new object?[] { value }).ToArray()));

        // The numbers are added as decimals, so that what a floating point number is is its shortest digits: 0.5f is 0.5.
        DataKit.Is("21.25", Text(rig, Sum("v"), first: 0, last: values.Length - 1));
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void A_sum_is_made_with_decimals_so_that_one_tenth_and_two_tenths_are_three_tenths()
    {
        var rig = Make(DataKit.Table(["v"], [0.1], [0.2]));

        DataKit.Is("0.3", Text(rig, Sum("v")));
        DataKit.Is("0.30", Text(rig, Sum("v", new ReportFormat { Decimals = 2 })));
    }

    [Fact]
    public void A_sum_without_numbers_is_empty()
    {
        var rig = Make(DataKit.Table(["v"], [null], [DBNull.Value], [string.Empty], ["12"], [true]));

        DataKit.Is(string.Empty, Text(rig, Sum("v"), first: 0, last: 1));
        DataKit.Is(string.Empty, Text(rig, Sum("v"), first: 0, last: 4));
        DataKit.Is(string.Empty, Text(rig, Sum("v"), first: 3, last: 2));
        DataKit.Is("0", Text(rig, Count("v"), first: 3, last: 2));
        DataKit.Is(string.Empty, Text(rig, Sum(null)));

        // A report without a row: no value, no sum.
        var none = Make(DataKit.Table(["v"]));
        DataKit.Is(string.Empty, none.Values.GetText(Sum("v"), "Sections[0].Elements[0]", -1, 0, -1));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_skipped_and_counted()
    {
        object?[] values =
        [
            10, "12", "n/a", true, new DateTime(2026, 12, 3), double.NaN, double.PositiveInfinity, float.NegativeInfinity,
            Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity, string.Empty, 'c', DayOfWeek.Monday, null, DBNull.Value, 5,
        ];
        var rig = Make(DataKit.Table(["v"], values.Select(value => new object?[] { value }).ToArray()));

        DataKit.Is("15", Text(rig, Sum("v"), first: 0, last: values.Length - 1, path: "Sections[0].Elements[0]"));

        // The empty values (null and DBNull) are left out quietly; the other 13 are each a count.
        OrdinalAssert.Equal(["NotANumber Sections[0].Elements[0] v x13"], DataKit.Lines(rig.Warnings));

        // Asked again for the same path and the same range it adds nothing; a path of its own, or a range of its own, adds what it has.
        DataKit.Is("15", Text(rig, Sum("v"), first: 0, last: values.Length - 1, path: "Sections[0].Elements[0]"));
        DataKit.Is("15", Text(rig, Sum("v"), first: 0, last: values.Length - 1, path: "Sections[1].Elements[0]"));
        DataKit.Is("10", Text(rig, Sum("v"), first: 0, last: 2, path: "Sections[0].Elements[0]"));
        OrdinalAssert.Equal(
            ["NotANumber Sections[0].Elements[0] v x15", "NotANumber Sections[1].Elements[0] v x13"],
            DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void A_count_counts_the_values_that_are_not_empty_or_the_rows_of_the_range_and_tells_nothing_of_what_is_not_a_number()
    {
        var rig = Make(DataKit.Table(["v"], [null], [string.Empty], ["x"], [DBNull.Value], [0], [double.NaN]));

        DataKit.Is("4", Text(rig, Count("v"), first: 0, last: 5));
        DataKit.Is("2", Text(rig, Count("v"), first: 0, last: 2));
        DataKit.Is("6", Text(rig, Count(null), first: 0, last: 5));
        DataKit.Is("3", Text(rig, Count(null), first: 2, last: 4));
        DataKit.Is("0", Text(rig, Count(null), first: 4, last: 3));
        Assert.Empty(rig.Warnings.ToList());
    }

    [Theory]
    [InlineData(1e29)]
    [InlineData(-1e29)]
    [InlineData(1e300)]
    [InlineData(double.MaxValue)]
    public void A_value_that_does_not_fit_a_decimal_is_an_error_of_the_data_that_names_its_column_and_the_place_of_its_row_and_not_the_value(
        double value)
    {
        AssertTooLarge(value);
        if (float.IsFinite((float)value))
        {
            AssertTooLarge((float)value);
        }
    }

    [Fact]
    public void Integers_and_floating_point_numbers_of_other_types_that_do_not_fit_a_decimal_are_errors_of_the_data_too()
    {
        AssertTooLarge(BigInteger.Pow(10, 40));
        AssertTooLarge(-BigInteger.Pow(10, 40));
        AssertTooLarge(Int128.MaxValue);
        AssertTooLarge(Int128.MinValue);
        AssertTooLarge(UInt128.MaxValue);
        AssertTooLarge(float.MaxValue);
        AssertTooLarge(-float.MaxValue);

        // A whole number that is beyond what a double holds is too large and not an infinity that is skipped as a value that is not a number.
        AssertTooLarge(BigInteger.Pow(10, 400));
        AssertTooLarge(-BigInteger.Pow(10, 400));
    }

    [Fact]
    public void The_number_after_the_greatest_decimal_and_the_number_before_the_least_are_too_large_in_every_type_that_can_have_them()
    {
        AssertTooLarge((Int128)decimal.MaxValue + 1);
        AssertTooLarge((UInt128)decimal.MaxValue + 1);
        AssertTooLarge(new BigInteger(decimal.MaxValue) + 1);
        AssertTooLarge((Int128)decimal.MinValue - 1);
        AssertTooLarge(new BigInteger(decimal.MinValue) - 1);
    }

    [Fact]
    public void The_greatest_and_the_least_decimal_are_added_in_every_type_that_can_have_them_and_so_are_the_limits_of_the_types_of_whole_numbers()
    {
        // Each value alone in a range: the sum is the number that the value is.
        (object Value, string Text)[] cases =
        [
            (decimal.MaxValue, "79228162514264337593543950335"),
            (decimal.MinValue, "-79228162514264337593543950335"),
            ((Int128)decimal.MaxValue, "79228162514264337593543950335"),
            ((Int128)decimal.MinValue, "-79228162514264337593543950335"),
            ((UInt128)decimal.MaxValue, "79228162514264337593543950335"),
            (new BigInteger(decimal.MaxValue), "79228162514264337593543950335"),
            (new BigInteger(decimal.MinValue), "-79228162514264337593543950335"),
            (nuint.MaxValue, "18446744073709551615"),
            (nuint.MinValue, "0"),
            (nint.MaxValue, "9223372036854775807"),
            (nint.MinValue, "-9223372036854775808"),
            (uint.MaxValue, "4294967295"),
            (ulong.MaxValue, "18446744073709551615"),
            (long.MinValue, "-9223372036854775808"),
        ];
        foreach (var (value, text) in cases)
        {
            var rig = Make(DataKit.Table(["v"], [value]));

            DataKit.Is(text, Text(rig, Sum("v")));
            Assert.Empty(rig.Warnings.ToList());
        }
    }

    private static void AssertTooLarge(object value)
    {
        // The row of the value is the second in the data, and the first when the rows are put in order by the name.
        var template = DataKit.Keys([], ["k"]);
        var rig = Make(DataKit.Table(["k", "price"], ["z", 1], ["a", value]), template);

        var thrown = Assert.Throws<ReportDataException>(() => Text(rig, Sum("price"), first: 0, last: 1));

        Assert.Equal(1, thrown.RowIndex);
        DataKit.Is("price", thrown.Column);
        DataKit.Is("A value in row 1 of the column 'price' is too large to be added.", thrown.Message);

        // A range that does not have the row has no error, and the count is of the values and does not read them.
        DataKit.Is("1", Text(rig, Sum("price"), first: 1, last: 1));
        DataKit.Is("2", Text(rig, Count("price"), first: 0, last: 1));
    }

    [Fact]
    public void A_sum_that_does_not_fit_names_its_column_and_no_value()
    {
        var rig = Make(DataKit.Table(["price"], [decimal.MaxValue], [decimal.MaxValue], [1], [decimal.MinValue]));

        var thrown = Assert.Throws<ReportDataException>(() => Text(rig, Sum("price"), first: 0, last: 3));

        Assert.Null(thrown.RowIndex);
        DataKit.Is("price", thrown.Column);
        DataKit.Is("The sum of the column 'price' is too large.", thrown.Message);

        // A range that does not overflow has its sum all the same.
        DataKit.Is("79228162514264337593543950335", Text(rig, Sum("price"), first: 0, last: 0));
        DataKit.Is("-79228162514264337593543950334", Text(rig, Sum("price"), first: 2, last: 3, path: "Sections[2].Elements[0]"));
    }

    [Fact]
    public void A_value_that_does_not_fit_is_an_error_of_the_row_that_the_data_gave_and_not_of_the_row_among_those_in_order()
    {
        var data = DataKit.Table(["k", "price"], ["c", 1], ["b", 1e29], ["a", 2]);
        var rig = Make(data, DataKit.Keys([], ["k"]));

        var thrown = Assert.Throws<ReportDataException>(() => Text(rig, Sum("price"), first: 1, last: 2));

        Assert.Equal(1, thrown.RowIndex);
        DataKit.Is("A value in row 1 of the column 'price' is too large to be added.", thrown.Message);
    }

    [Fact]
    public void The_total_of_a_column_over_a_range_is_worked_out_once_whatever_the_number_of_elements_and_pages_that_ask_for_it()
    {
        var rig = Make(Shelves());

        for (var page = 0; page < 3; page++)
        {
            Text(rig, Sum("price"), first: 0, last: 4, path: "Sections[0].Elements[0]");
            Text(rig, Sum("price"), first: 0, last: 4, path: "Sections[1].Elements[0]");
        }

        Assert.Equal(1, rig.Values.Scans);

        Text(rig, Count("price"), first: 0, last: 4);
        Text(rig, Count("price"), first: 0, last: 4, path: "Sections[2].Elements[0]");
        Assert.Equal(2, rig.Values.Scans);

        Text(rig, Sum("price"), first: 0, last: 1);
        Text(rig, Sum("title"), first: 0, last: 4);
        Text(rig, Count(null), first: 0, last: 4);
        Assert.Equal(4, rig.Values.Scans);
    }

    // ---- what is missing ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_missing_column_or_parameter_prints_nothing_and_warns_once_for_a_name_with_the_count_of_the_calls()
    {
        var rig = Make(DataKit.Table(["a"], ["x"]), options: Options(parameters: [("shop", "North")]));

        DataKit.Is(string.Empty, Text(rig, Col("isbn"), path: "Sections[2].Elements[0]"));
        DataKit.Is(string.Empty, Text(rig, Col("isbn"), path: "Sections[3].Elements[0]"));
        DataKit.Is(string.Empty, Text(rig, Param("year"), path: "Sections[2].Elements[1]"));
        DataKit.Is("North", Text(rig, Param("shop")));
        DataKit.Is(string.Empty, Text(rig, Sum("isbn"), path: "Sections[2].Elements[2]"));
        DataKit.Is("0", Text(rig, Count("isbn"), path: "Sections[2].Elements[3]"));

        OrdinalAssert.Equal(
            ["MissingColumn Sections[2].Elements[0] isbn x4", "MissingParameter Sections[2].Elements[1] year x1"],
            DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void A_column_that_is_in_the_data_with_a_name_that_differs_in_case_is_missing()
    {
        var rig = Make(DataKit.Table(["Price"], [5]));

        DataKit.Is(string.Empty, Text(rig, Col("price")));
        DataKit.Is("5", Text(rig, Col("Price")));
        OrdinalAssert.Equal(["MissingColumn Sections[0].Elements[0] price x1"], DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void A_report_without_rows_has_empty_values_an_empty_sum_and_a_count_of_0_and_warns_of_what_is_missing()
    {
        var rig = Make(DataKit.Table(["price", "title"]), options: Options(parameters: [("shop", "North")]));

        DataKit.Is(string.Empty, Ask(rig, Col("price")));
        DataKit.Is(string.Empty, Ask(rig, Sum("price")));
        DataKit.Is("0", Ask(rig, Count("price")));
        DataKit.Is("0", Ask(rig, Count(null)));
        DataKit.Is("North", Ask(rig, Param("shop")));
        DataKit.Is(string.Empty, Ask(rig, Col("isbn")));
        DataKit.Is(string.Empty, Ask(rig, Param("year")));
        OrdinalAssert.Equal(
            ["MissingColumn Sections[0].Elements[0] isbn x1", "MissingParameter Sections[0].Elements[0] year x1"],
            DataKit.Lines(rig.Warnings));

        static string Ask(Rig rig, ReportTextElement element) => rig.Values.GetText(element, "Sections[0].Elements[0]", -1, 0, -1);
    }

    [Fact]
    public void A_parameter_is_written_as_a_value_is_and_one_that_is_empty_is_given_all_the_same()
    {
        var rig = Make(
            DataKit.Table(["a"], ["x"]),
            options: Options(
                German,
                new ReportFormat { Decimals = 1 },
                null,
                [
                    ("count", 1234.56),
                    ("when", new DateTime(2026, 12, 3, 10, 30, 0)),
                    ("who", "Ann"),
                    ("none", null),
                    ("gone", DBNull.Value),
                    ("flag", true),
                ]));

        DataKit.Is("1234,6", Text(rig, Param("count")));
        DataKit.Is("1.234,56", Text(rig, Param("count", new ReportFormat { Decimals = 2, UseGrouping = true })));
        DataKit.Is("03.12.2026", Text(rig, Param("when")));
        DataKit.Is("Ann", Text(rig, Param("who")));
        DataKit.Is(string.Empty, Text(rig, Param("none")));
        DataKit.Is(string.Empty, Text(rig, Param("gone")));
        DataKit.Is("True", Text(rig, Param("flag")));
        Assert.Empty(rig.Warnings.ToList());
    }

    // ---- the format --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_format_of_an_element_is_taken_field_by_field_over_the_default_format_and_what_neither_gives_is_the_value_as_it_is()
    {
        var date = new DateTime(2026, 12, 3, 10, 30, 0);
        var data = DataKit.Table(["n", "d"], [1234.56, date]);
        var both = new ReportFormat { Decimals = 1, UseGrouping = true, DatePattern = "yyyy" };

        var plain = Make(data);
        var defaulted = Make(data, options: Options(format: both));

        DataKit.Is("1234.56", Text(plain, Col("n")));
        DataKit.Is("12/03/2026", Text(plain, Col("d")));
        DataKit.Is("1,234.6", Text(defaulted, Col("n")));
        DataKit.Is("2026", Text(defaulted, Col("d")));
        DataKit.Is("1,234.560", Text(defaulted, Col("n", new ReportFormat { Decimals = 3 })));
        DataKit.Is("1234.6", Text(defaulted, Col("n", new ReportFormat { UseGrouping = false })));
        DataKit.Is("12/2026", Text(defaulted, Col("d", new ReportFormat { DatePattern = "MM/yyyy" })));
        DataKit.Is("1235", Text(defaulted, Col("n", new ReportFormat { Decimals = 0, UseGrouping = false })));
        DataKit.Is("1,234.56", Text(plain, Col("n", new ReportFormat { UseGrouping = true })));
    }

    [Fact]
    public void A_total_and_a_count_are_numbers_that_the_format_is_applied_to()
    {
        var rig = Make(DataKit.Table(["v"], [1000], [234.5m]), options: Options(format: new ReportFormat { UseGrouping = true }));

        DataKit.Is("1,234.5", Text(rig, Sum("v")));
        DataKit.Is("1,234.50", Text(rig, Sum("v", new ReportFormat { Decimals = 2 }), path: "Sections[0].Elements[1]"));
        DataKit.Is("2.0", Text(rig, Count("v", new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[2]"));
    }

    [Fact]
    public void The_culture_of_the_options_gives_the_separators_and_the_culture_of_the_thread_gives_none()
    {
        var date = new DateTime(2026, 12, 3, 10, 30, 0);
        var data = DataKit.Table(["n", "d", "t"], [1234567.5, date, "text"]);
        var grouped = new ReportFormat { UseGrouping = true };
        var before = CultureInfo.CurrentCulture;
        try
        {
            var texts = new List<string>();
            foreach (var name in new[] { "tr-TR", "ar-SA", "de-DE", string.Empty })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                var invariant = Make(data, options: Options(format: grouped));
                var german = Make(data, options: Options(German, grouped));
                texts.Add(
                    string.Join(
                        "|",
                        Text(invariant, Col("n")),
                        Text(invariant, Col("d")),
                        Text(german, Col("n")),
                        Text(german, Col("d")),
                        Text(german, Col("t")),
                        Text(german, Sum("n"), path: "Sections[0].Elements[1]")));
            }

            Assert.All(texts, text => DataKit.Is(texts[0], text));
            DataKit.Is("1,234,567.5|12/03/2026|1.234.567,5|03.12.2026|text|1.234.567,5", texts[0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_date_that_the_calendar_of_the_culture_does_not_have_is_written_with_the_pattern_and_does_not_stop_the_report()
    {
        var persian = new CultureInfo("fa-IR");
        var data = DataKit.Table(["d"], [new DateTime(1, 1, 1)], [new DateTime(2026, 12, 3)]);
        var iso = new ReportFormat { DatePattern = "yyyy-MM-dd" };
        var rig = Make(data, options: Options(persian, parameters: [("since", new DateOnly(1, 1, 1))]));

        DataKit.Is("01/01/0001", Text(rig, Col("d"), valueRow: 0));
        DataKit.Is("0001-01-01", Text(rig, Col("d", iso), valueRow: 0));
        DataKit.Is("1405-09-12", Text(rig, Col("d", iso), valueRow: 1));
        DataKit.Is("0001-01-01", Text(rig, Param("since", iso)));
        DataKit.Is("01/01/0001", ValueFormatter.Key(new DateTime(1, 1, 1)));
        Assert.Empty(rig.Warnings.ToList());
    }

    // ---- the formatter of the application ----------------------------------------------------------------------------------------

    private static string InvariantText(object value) =>
        value is IFormattable text ? text.ToString(null, CultureInfo.InvariantCulture) : value.ToString()!;

    private static string Describe(ReportValue value) => string.Join(
        "|",
        value.Source,
        value.Name ?? "-",
        value.Function?.ToString() ?? "-",
        value.Value is null ? "null" : value.Value.GetType().Name + ":" + InvariantText(value.Value),
        value.Format.Decimals?.ToString(CultureInfo.InvariantCulture) ?? "-",
        value.Format.UseGrouping?.ToString() ?? "-",
        value.Format.DatePattern ?? "-");

    [Fact]
    public void The_formatter_is_asked_first_and_null_means_the_default()
    {
        var asked = new List<string>();
        var rig = Make(
            DataKit.Table(["title", "price"], ["A", 10], ["B", null]),
            options: Options(
                null,
                new ReportFormat { UseGrouping = true, DatePattern = "yyyy" },
                value =>
                {
                    asked.Add(Describe(value));
                    return value.Name == "title" ? "T-" + (string)value.Value! : value.Source == ReportValueSource.Parameter ? string.Empty : null;
                },
                [("shop", "North"), ("gone", DBNull.Value)]));

        DataKit.Is("T-A", Text(rig, Col("title"), valueRow: 0));
        DataKit.Is("10.00", Text(rig, Col("price", new ReportFormat { Decimals = 2 }), valueRow: 0));
        DataKit.Is(string.Empty, Text(rig, Col("price"), valueRow: 1));
        DataKit.Is(string.Empty, Text(rig, Param("shop")));
        DataKit.Is(string.Empty, Text(rig, Param("gone")));
        DataKit.Is("10", Text(rig, Sum("price"), first: 0, last: 1));
        DataKit.Is(string.Empty, Text(rig, Sum("price"), first: 1, last: 1, path: "Sections[1].Elements[0]"));
        DataKit.Is("1", Text(rig, Count("price"), first: 0, last: 1));
        DataKit.Is("2", Text(rig, Count(null), first: 0, last: 1));
        DataKit.Is("Order", Text(rig, Static("Order")));

        // The value is as the data gives it (an int is an int); an empty value is null; the format is that of the element over the default
        // format; and the function and the name are of the aggregate: the name of the column, and none for the count of rows. The static text
        // is not asked.
        OrdinalAssert.Equal(
            [
                "Column|title|-|String:A|-|True|yyyy",
                "Column|price|-|Int32:10|2|True|yyyy",
                "Column|price|-|null|-|True|yyyy",
                "Parameter|shop|-|String:North|-|True|yyyy",
                "Parameter|gone|-|null|-|True|yyyy",
                "Aggregate|price|Sum|Decimal:10|-|True|yyyy",
                "Aggregate|price|Sum|null|-|True|yyyy",
                "Aggregate|price|Count|Int32:1|-|True|yyyy",
                "Aggregate|-|Count|Int32:2|-|True|yyyy",
            ],
            asked);
    }

    [Fact]
    public void The_formatter_is_asked_in_a_report_without_rows_for_a_column_a_sum_and_a_count_with_no_value()
    {
        var asked = new List<string>();
        var rig = Make(
            DataKit.Table(["price"]),
            options: Options(
                formatter: value =>
                {
                    asked.Add(Describe(value));
                    return "F";
                }));

        // There is no row, so there is no value of a column (-1) and no sum; the count of nothing is 0 and is a number that the formatter gets.
        DataKit.Is("F", rig.Values.GetText(Col("price"), "Sections[0].Elements[0]", -1, 0, -1));
        DataKit.Is("F", rig.Values.GetText(Sum("price"), "Sections[0].Elements[0]", -1, 0, -1));
        DataKit.Is("F", rig.Values.GetText(Count("price"), "Sections[0].Elements[0]", -1, 0, -1));
        DataKit.Is("F", rig.Values.GetText(Count(null), "Sections[0].Elements[0]", -1, 0, -1));

        OrdinalAssert.Equal(
            [
                "Column|price|-|null|-|-|-",
                "Aggregate|price|Sum|null|-|-|-",
                "Aggregate|price|Count|Int32:0|-|-|-",
                "Aggregate|-|Count|Int32:0|-|-|-",
            ],
            asked);
    }

    [Fact]
    public void Zero_is_written_with_the_format_that_is_given_as_any_other_number_is()
    {
        var two = new ReportFormat { Decimals = 2 };
        var grouped = new ReportFormat { Decimals = 1, UseGrouping = true };
        var rig = Make(DataKit.Table(["v", "w"], [0, 0.0], [0m, 0L]), options: Options(parameters: [("zero", 0)]));

        DataKit.Is("0.00", Text(rig, Col("v", two), valueRow: 0));
        DataKit.Is("0.00", Text(rig, Col("w", two), valueRow: 0));
        DataKit.Is("0.00", Text(rig, Col("v", two), valueRow: 1));
        DataKit.Is("0.00", Text(rig, Col("w", two), valueRow: 1));
        DataKit.Is("0.0", Text(rig, Col("v", grouped), valueRow: 0));
        DataKit.Is("0.00", Text(rig, Param("zero", two)));
        DataKit.Is("0.00", Text(rig, Sum("v", two), first: 0, last: 0));
        DataKit.Is("0.00", Text(rig, Count("v", two), first: 1, last: 0));
        DataKit.Is("0.0", Text(rig, Count("v", grouped), first: 1, last: 0));
    }

    // ---- the count and the default format ---------------------------------------------------------------------------------------

    private static ReportData Rows(int count) => DataKit.Table(["v"], Enumerable.Range(0, count).Select(i => new object?[] { i }).ToArray());

    [Fact]
    public void The_decimals_of_a_count_come_from_its_element_and_never_from_the_default_format()
    {
        var rig = Make(DataKit.Table(["v"], [1], [2], [null]), options: Options(format: new ReportFormat { Decimals = 3 }));

        DataKit.Is("2", Text(rig, Count("v")));
        DataKit.Is("3", Text(rig, Count(null), path: "Sections[0].Elements[1]"));
        DataKit.Is("2.0", Text(rig, Count("v", new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[2]"));
        DataKit.Is("3", Text(rig, Count(null, new ReportFormat { UseGrouping = true }), path: "Sections[0].Elements[3]"));
        DataKit.Is("3.00", Text(rig, Count(null, new ReportFormat { Decimals = 2 }), path: "Sections[0].Elements[4]"));
        DataKit.Is("3", Text(rig, Count(null, new ReportFormat { Decimals = 0 }), path: "Sections[0].Elements[5]"));
    }

    [Fact]
    public void The_grouping_of_a_count_still_comes_from_the_default_format_and_the_element_may_say_otherwise()
    {
        var rig = Make(Rows(1234), options: Options(format: new ReportFormat { Decimals = 2, UseGrouping = true }));

        DataKit.Is("1,234", Text(rig, Count(null), last: 1233));
        DataKit.Is("1,234", Text(rig, Count("v"), last: 1233, path: "Sections[0].Elements[1]"));
        DataKit.Is("1234", Text(rig, Count(null, new ReportFormat { UseGrouping = false }), path: "Sections[0].Elements[2]"));
        DataKit.Is("1,234.0", Text(rig, Count(null, new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[3]"));
        DataKit.Is("1234.00", Text(rig, Count(null, new ReportFormat { Decimals = 2, UseGrouping = false }), path: "Sections[0].Elements[4]"));
    }

    [Fact]
    public void A_count_with_no_default_format_is_as_it_was_and_a_sum_takes_the_decimals_of_the_default_format_as_it_did()
    {
        var plain = Make(Rows(1234));
        var twoDecimals = Make(DataKit.Table(["v"], [1000], [234.5m]), options: Options(format: new ReportFormat { Decimals = 2 }));

        DataKit.Is("1234", Text(plain, Count(null)));
        DataKit.Is("1234.0", Text(plain, Count(null, new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[1]"));
        DataKit.Is("1234.50", Text(twoDecimals, Sum("v")));
        DataKit.Is("1234.5", Text(twoDecimals, Sum("v", new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[1]"));
        DataKit.Is("2", Text(twoDecimals, Count("v"), path: "Sections[0].Elements[2]"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_format_object_gives_a_count_and_a_number_their_own_decimals_whichever_of_them_is_asked_first(bool countFirst)
    {
        // The default format has 2 decimals, which are meant for amounts: the sum and the column take them, the count does not. The format of
        // the elements is one object (it has no decimals of its own), so a text that is kept for a count must not be handed to a number.
        var rig = Make(DataKit.Table(["v"], [1000], [234.5m]), options: Options(format: new ReportFormat { Decimals = 2 }));
        var shared = new ReportFormat { UseGrouping = true };
        string count = string.Empty, sum = string.Empty, cell = string.Empty;

        void AskCount() => count = Text(rig, Count("v", shared), path: "Sections[0].Elements[0]");
        void AskNumbers()
        {
            sum = Text(rig, Sum("v", shared), path: "Sections[0].Elements[1]");
            cell = Text(rig, Col("v", shared), path: "Sections[0].Elements[2]");
        }

        if (countFirst)
        {
            AskCount();
            AskNumbers();
        }
        else
        {
            AskNumbers();
            AskCount();
        }

        DataKit.Is("2", count);
        DataKit.Is("1,234.50", sum);
        DataKit.Is("1,000.00", cell);
    }

    [Fact]
    public void The_count_of_a_missing_column_is_written_as_any_count_is_and_the_formatter_is_not_asked_for_it()
    {
        var asked = 0;
        var rig = Make(
            DataKit.Table(["a"], ["x"]),
            options: Options(
                format: new ReportFormat { Decimals = 2, UseGrouping = true },
                formatter: _ =>
                {
                    asked++;
                    return "formatted";
                }));

        DataKit.Is("0", Text(rig, Count("isbn")));
        DataKit.Is("0.0", Text(rig, Count("isbn", new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[1]"));
        DataKit.Is("0.000", Text(rig, Count("isbn", new ReportFormat { Decimals = 3, UseGrouping = false }), path: "Sections[0].Elements[2]"));
        DataKit.Is(string.Empty, Text(rig, Sum("isbn", new ReportFormat { Decimals = 1 }), path: "Sections[0].Elements[3]"));

        Assert.Equal(0, asked);

        // One warning for the column, one count for each call that needed it.
        OrdinalAssert.Equal(["MissingColumn Sections[0].Elements[0] isbn x4"], DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void The_format_that_the_formatter_is_given_for_a_count_is_the_one_that_the_engine_would_use()
    {
        var asked = new List<string>();
        var rig = Make(
            DataKit.Table(["price"], [10], [null]),
            options: Options(
                format: new ReportFormat { Decimals = 2, UseGrouping = true, DatePattern = "yyyy" },
                formatter: value =>
                {
                    asked.Add(Describe(value));
                    return null;
                }));

        DataKit.Is("2", Text(rig, Count(null)));
        DataKit.Is("1", Text(rig, Count("price"), path: "Sections[0].Elements[1]"));
        DataKit.Is("1.0", Text(rig, Count("price", new ReportFormat { Decimals = 1, UseGrouping = false }), path: "Sections[0].Elements[2]"));
        DataKit.Is("10.00", Text(rig, Sum("price"), path: "Sections[0].Elements[3]"));
        DataKit.Is("0", Text(rig, Count(null), first: 1, last: 0, path: "Sections[0].Elements[4]"));

        // The decimals of a count are those of the element and none from the default format; its grouping and its date pattern are merged as ever,
        // and a sum is merged as ever.
        OrdinalAssert.Equal(
            [
                "Aggregate|-|Count|Int32:2|-|True|yyyy",
                "Aggregate|price|Count|Int32:1|-|True|yyyy",
                "Aggregate|price|Count|Int32:1|1|False|yyyy",
                "Aggregate|price|Sum|Decimal:10|2|True|yyyy",
                "Aggregate|-|Count|Int32:0|-|True|yyyy",
            ],
            asked);
    }

    [Fact]
    public void The_text_that_the_formatter_gives_for_a_count_is_used_whatever_the_formats_are()
    {
        var rig = Make(
            DataKit.Table(["v"], [1]),
            options: Options(
                format: new ReportFormat { Decimals = 4 },
                formatter: value => value.Function == AggregateFunction.Count ? "n=" + value.Value : null));

        DataKit.Is("n=1", Text(rig, Count("v", new ReportFormat { Decimals = 2 })));
        DataKit.Is("1.0000", Text(rig, Sum("v"), path: "Sections[0].Elements[1]"));
    }

    [Fact]
    public void The_formatter_is_not_asked_for_a_column_or_a_parameter_that_is_missing()
    {
        var asked = 0;
        var rig = Make(
            DataKit.Table(["a"], ["x"]),
            options: Options(
                formatter: _ =>
                {
                    asked++;
                    return "formatted";
                }));

        DataKit.Is(string.Empty, Text(rig, Col("isbn")));
        DataKit.Is(string.Empty, Text(rig, Param("year")));
        DataKit.Is(string.Empty, Text(rig, Sum("isbn")));
        DataKit.Is("0", Text(rig, Count("isbn")));

        Assert.Equal(0, asked);
        OrdinalAssert.Equal(
            ["MissingColumn Sections[0].Elements[0] isbn x3", "MissingParameter Sections[0].Elements[0] year x1"],
            DataKit.Lines(rig.Warnings));
    }

    [Fact]
    public void What_the_formatter_throws_comes_out_as_it_is()
    {
        var thrown = new InvalidOperationException("The formatter is wrong.");
        var rig = Make(DataKit.Table(["a"], ["x"]), options: Options(formatter: _ => throw thrown));

        var caught = Assert.Throws<InvalidOperationException>(() => Text(rig, Col("a")));

        Assert.Same(thrown, caught);
    }

    // ---- the key of an image -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_key_of_an_image_is_its_key_or_the_value_of_its_column_and_null_when_there_is_none()
    {
        var date = new DateTime(2026, 12, 3, 23, 59, 0);
        var offset = new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8));
        var everything = new ReportFormat { Decimals = 2, UseGrouping = true, DatePattern = "yyyy" };

        // The formatter, the format and the culture are never used for a key: the formatter would throw.
        var rig = Make(
            DataKit.Table(["cover", "n", "d", "o", "none"], [" a b ", 1234567.5, date, offset, null]),
            options: Options(German, everything, _ => throw new InvalidOperationException()));

        DataKit.Is("fixed", rig.Values.GetImageKey(Image("fixed", "cover"), "Sections[0].Elements[0]", 0));
        DataKit.Is(" a b ", rig.Values.GetImageKey(Image(null, "cover"), "Sections[0].Elements[0]", 0));
        DataKit.Is("1234567.5", rig.Values.GetImageKey(Image(null, "n"), "Sections[0].Elements[0]", 0));
        DataKit.Is("12/03/2026", rig.Values.GetImageKey(Image(null, "d"), "Sections[0].Elements[0]", 0));
        DataKit.Is("12/03/2026", rig.Values.GetImageKey(Image(null, "o"), "Sections[0].Elements[0]", 0));
        Assert.Null(rig.Values.GetImageKey(Image(null, "none"), "Sections[0].Elements[0]", 0));
        Assert.Null(rig.Values.GetImageKey(Image(null, "cover"), "Sections[0].Elements[0]", -1));
        Assert.Null(rig.Values.GetImageKey(Image(null, null), "Sections[0].Elements[0]", 0));
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void The_key_of_an_image_from_a_column_that_is_missing_is_null_and_a_warning()
    {
        var rig = Make(DataKit.Table(["cover"], ["a"]));

        Assert.Null(rig.Values.GetImageKey(Image(null, "photo"), "Sections[2].Elements[3]", 0));
        Assert.Null(rig.Values.GetImageKey(Image(null, "photo"), "Sections[2].Elements[4]", 0));

        OrdinalAssert.Equal(["MissingColumn Sections[2].Elements[3] photo x2"], DataKit.Lines(rig.Warnings));
    }

    // ---- the standard: what the contract says, written as the smallest object that does it ----------------------------------------------

    // A value that no decimal holds: the tables of the test have it seldom, as an error ends what a table is asked.
    private static bool IsLarge(object? value) => value is BigInteger || value is double and (>= 1e29 or <= -1e29);

    private static object? Tame(Random random)
    {
        while (true)
        {
            var value = DataKit.Mixed(random);
            if (!IsLarge(value) || random.Next(0, 40) == 0)
            {
                return value;
            }
        }
    }

    private static string Outcome(Func<string?> ask)
    {
        try
        {
            return "text " + (ask() ?? "<null>");
        }
        catch (ReportDataException exception)
        {
            var row = exception.RowIndex?.ToString(CultureInfo.InvariantCulture) ?? "-";
            return string.Join("|", "error", exception.Message, exception.Column ?? "-", row);
        }
    }

    [Fact]
    public void The_values_say_what_the_standard_of_the_contract_says_for_any_table_and_any_order_of_questions()
    {
        var random = new Random(20261218);
        var names = new[] { "c0", "c1", "c2" };
        for (var table = 0; table < 300; table++)
        {
            var count = random.Next(0, 9);
            var data = DataKit.Table(names, Enumerable.Range(0, count).Select(_ => names.Select(_ => Tame(random)).ToArray()).ToArray());
            var warnings = new WarningCollector();
            var rig = Make(data, DataKit.Keys([], ["c0"]), Options(parameters: [("p", "North")]));
            var rows = rig.Rows;
            var columns = names.ToDictionary(
                name => name,
                name => Enumerable.Range(0, rows.Count).Select(row => rows.Value(row, name)).ToArray(),
                StringComparer.Ordinal);
            var reference = new ReferenceValues(
                columns,
                new Dictionary<string, string> { ["p"] = "North" },
                rows.Count,
                warnings,
                Enumerable.Range(0, rows.Count).Select(rows.DataIndex).ToArray());

            ReportElement[] elements =
            [
                .. names.Select(name => (ReportElement)Col(name)),
                .. names.Select(name => (ReportElement)Sum(name)),
                .. names.Select(name => (ReportElement)Count(name)),
                Count(null), Param("p"), Param("year"), Col("nope"), Sum("nope"), Count("nope"), Static("text"),
                Image(null, "c1"), Image("key", "c1"), Image(null, null), Image(null, "nope"),
                .. names.Select(name => (ReportElement)Count(name, new ReportFormat { Decimals = 1 })),
                Count(null, new ReportFormat { Decimals = 2 }), Count("nope", new ReportFormat { Decimals = 3 }),
            ];
            Assert.Equal(count, rows.Count);

            for (var ask = 0; ask < 60; ask++)
            {
                var place = random.Next(0, elements.Length);
                var path = ReportPaths.Element(0, place);
                var valueRow = random.Next(-1, count);
                var first = random.Next(0, count + 1);
                var last = random.Next(first - 1, count);
                if (random.Next(0, 4) == 0)
                {
                    (first, last) = (0, count - 1);
                }

                Func<IReportValues, string?> question = elements[place] switch
                {
                    ImageElement image => values => values.GetImageKey(image, path, valueRow),
                    ReportTextElement text => values => values.GetText(text, path, valueRow, first, last),
                    _ => throw new InvalidOperationException(),
                };
                var expected = Outcome(() => question(reference));
                var actual = Outcome(() => question(rig.Values));

                DataKit.Is(expected, actual);
                if (expected.StartsWith("error", StringComparison.Ordinal))
                {
                    break;
                }
            }

            OrdinalAssert.Equal(DataKit.Lines(warnings), DataKit.Lines(rig.Warnings));
        }
    }
}
