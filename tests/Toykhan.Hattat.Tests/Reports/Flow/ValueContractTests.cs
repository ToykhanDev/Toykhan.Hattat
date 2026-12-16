using System.Globalization;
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
        ["tag"] = ["A", string.Empty, null, DBNull.Value, "B", null, DBNull.Value],
        ["number"] = [1.5, 2.5f, (Half)1, 3u, 4ul, (sbyte)5, (short)6],
        ["unlike"] = [1.5, double.NaN, double.PositiveInfinity, float.NaN, (Half)2, double.NegativeInfinity, 1],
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

        OrdinalAssert.Equal(
            ["MissingColumn isbn 1", "MissingParameter year 1"],
            warnings.ToList().Select(w => $"{w.Kind} {w.Name} {w.Count}"));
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
        Assert.Equal(3, warning.Count);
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
        OrdinalAssert.Equal(["6"], [values.GetText(Count("price"), "Sections[2].Elements[1]", -1, 0, 6)]);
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

        // The three values that are not numbers (rows 2, 4 and 6) are told once, however many times the same sum is asked for: the footer of a
        // page is asked for on every page.
        for (var page = 0; page < 5; page++)
        {
            OrdinalAssert.Equal(["35.5"], [values.GetText(Sum("price"), Footer, -1, 0, 6)]);
        }

        Assert.Equal(3, Assert.Single(warnings.ToList()).Count);

        // Another range, or another path, is another sum, and its values are told again.
        values.GetText(Sum("price"), Footer, -1, 0, 3);
        values.GetText(Sum("price"), "Sections[5].Elements[0]", -1, 0, 6);
        OrdinalAssert.Equal(
            [$"{Footer} 4", "Sections[5].Elements[0] 3"],
            warnings.ToList().Select(w => $"{w.Path} {w.Count}"));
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
    public void A_report_without_a_row_warns_of_a_column_and_a_parameter_that_the_data_does_not_have_as_a_report_with_rows_does()
    {
        var (values, warnings) = Make(rows: 0);

        Assert.Empty(values.GetText(Column("isbn"), "Sections[0].Elements[0]", -1, 0, -1));
        Assert.Empty(values.GetText(Parameter("year"), "Sections[0].Elements[1]", -1, 0, -1));
        Assert.Empty(values.GetText(Sum("isbn"), "Sections[0].Elements[2]", -1, 0, -1));
        OrdinalAssert.Equal(["0"], [values.GetText(Count("isbn"), "Sections[0].Elements[3]", -1, 0, -1)]);
        Assert.Empty(values.GetText(Column("title"), "Sections[0].Elements[4]", -1, 0, -1));
        OrdinalAssert.Equal(["North"], [values.GetText(Parameter("shop"), "Sections[0].Elements[5]", -1, 0, -1)]);

        OrdinalAssert.Equal(
            ["MissingColumn isbn 3 Sections[0].Elements[0]", "MissingParameter year 1 Sections[0].Elements[1]"],
            warnings.ToList().Select(w => $"{w.Kind} {w.Name} {w.Count} {w.Path}"));
    }

    [Fact]
    public void A_value_is_empty_when_it_is_null_or_DBNull_and_not_when_it_is_an_empty_text()
    {
        var (values, warnings) = Make();

        // "A", "", "B" are values; null and DBNull (twice) are not.
        OrdinalAssert.Equal(["3"], [values.GetText(Count("tag"), "Sections[2].Elements[0]", -1, 0, 6)]);
        OrdinalAssert.Equal(["2"], [values.GetText(Count("tag"), "Sections[2].Elements[1]", -1, 0, 3)]);
        OrdinalAssert.Equal(["1"], [values.GetText(Count("tag"), "Sections[2].Elements[2]", -1, 4, 6)]);
        OrdinalAssert.Equal(["0"], [values.GetText(Count("tag"), "Sections[2].Elements[7]", -1, 2, 3)]);
        Assert.Empty(values.GetText(Column("tag"), "Sections[2].Elements[3]", 3, 0, 6));
        Assert.Empty(values.GetText(Column("tag"), "Sections[2].Elements[4]", 1, 0, 6));
        OrdinalAssert.Equal(["A"], [values.GetText(Column("tag"), "Sections[2].Elements[5]", 0, 0, 6)]);
        var byTag = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "tag" };
        Assert.Null(values.GetImageKey(byTag, "Sections[0].Elements[0]", 3));

        // The empty text is not a number: a sum over the three values counts "" once as not a number; null and DBNull are left out quietly.
        Assert.Empty(values.GetText(Sum("tag"), "Sections[2].Elements[6]", -1, 0, 6));
        Assert.Equal(3, Assert.Single(warnings.ToList()).Count);
    }

    [Fact]
    public void A_sum_adds_every_kind_of_number_and_leaves_out_what_is_not_finite_with_a_warning()
    {
        var (values, warnings) = Make();

        // 1.5 + 2.5f + (Half)1 + 3u + 4ul + (sbyte)5 + (short)6
        OrdinalAssert.Equal(["23"], [values.GetText(Sum("number"), "Sections[2].Elements[0]", -1, 0, 6)]);
        Assert.Empty(warnings.ToList());

        // 1.5 + (Half)2 + 1 are numbers; NaN (a double and a float) and the two infinities are not.
        OrdinalAssert.Equal(["4.5"], [values.GetText(Sum("unlike"), "Sections[2].Elements[1]", -1, 0, 6)]);
        Assert.Equal(4, Assert.Single(warnings.ToList()).Count);

        // Only the values that are not numbers: no sum, and a warning for each.
        Assert.Empty(values.GetText(Sum("unlike"), "Sections[2].Elements[2]", -1, 1, 3));
        OrdinalAssert.Equal(["Sections[2].Elements[1] 4", "Sections[2].Elements[2] 3"], warnings.ToList().Select(w => $"{w.Path} {w.Count}"));
    }

    // The sum of the values that one column of the data has, over a range of all its rows.
    private static (string Text, WarningCollector Warnings) SumOf(params object?[] column)
    {
        var warnings = new WarningCollector();
        var values = new ReferenceValues(
            new Dictionary<string, object?[]>(StringComparer.Ordinal) { ["amount"] = column },
            new Dictionary<string, string>(StringComparer.Ordinal),
            column.Length,
            warnings);
        return (values.GetText(Sum("amount"), "Sections[4].Elements[0]", -1, 0, column.Length - 1), warnings);
    }

    [Fact]
    public void A_sum_adds_each_integer_type_that_there_is_and_the_native_and_big_ones_too()
    {
        // nint 1 + nuint 2 + Int128 3 + UInt128 4 + BigInteger 5 + byte 6 + ushort 7 + int 8 + long 9 + uint 10
        var (text, warnings) = SumOf((nint)1, (nuint)2, (Int128)3, (UInt128)4, new System.Numerics.BigInteger(5), (byte)6, (ushort)7, 8, 9L, 10u);

        OrdinalAssert.Equal(["55"], [text]);
        Assert.Empty(warnings.ToList());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void A_sum_counts_each_kind_of_number_on_its_own(int which)
    {
        // Each of them is an object of its own type: the arms of a switch that has a type of its own to make would all become the one that every
        // other converts to.
        object[] kinds =
        [
            (nint)40,
            (nuint)40,
            (Int128)40,
            (UInt128)40,
            new System.Numerics.BigInteger(40),
            (byte)40,
            (ushort)40,
        ];

        var (text, warnings) = SumOf(2, kinds[which - 1]);

        OrdinalAssert.Equal(["42"], [text]);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void A_half_that_is_not_a_number_or_is_infinite_is_not_a_number_in_a_sum()
    {
        var (text, warnings) = SumOf(1, Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity, (Half)2);

        OrdinalAssert.Equal(["3"], [text]);
        Assert.Equal(3, Assert.Single(warnings.ToList()).Count);
    }

    [Fact]
    public void A_value_that_is_too_large_for_a_number_is_a_data_error_with_the_column_and_without_the_value()
    {
        object?[][] columns =
        [
            [1, 1e300],
            [1, double.MaxValue],
            [1, float.MaxValue, 1e30f],
            [1, Int128.MaxValue],
            [1, UInt128.MaxValue],
            [1, System.Numerics.BigInteger.Pow(10, 40)],
            [1, -System.Numerics.BigInteger.Pow(10, 40)],
        ];

        foreach (var column in columns)
        {
            var exception = Assert.Throws<ReportDataException>(() => SumOf(column));
            OrdinalAssert.Equal(["amount"], [exception.Column ?? string.Empty]);
            Assert.DoesNotContain("E+", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("1000000", exception.Message, StringComparison.Ordinal);
        }
    }

    private static ReportDataException TooLargeIn(object?[] column, IReadOnlyList<int>? dataOrder, int firstRow, int lastRow)
    {
        var values = new ReferenceValues(
            new Dictionary<string, object?[]>(StringComparer.Ordinal) { ["amount"] = column },
            new Dictionary<string, string>(StringComparer.Ordinal),
            column.Length,
            new WarningCollector(),
            dataOrder);
        return Assert.Throws<ReportDataException>(() => values.GetText(Sum("amount"), "Sections[4].Elements[0]", -1, firstRow, lastRow));
    }

    [Fact]
    public void The_row_of_a_value_that_is_too_large_is_its_place_in_the_data_and_not_among_the_rows_that_were_put_in_order()
    {
        // The data has the rows B (1e300), D, A and C, in that order, and the rows that were put in order are A, B, C, D: the value is in the
        // second of them and the first of the data.
        var exception = TooLargeIn([1, 1e300, 3, 4], new[] { 2, 0, 3, 1 }, 0, 3);

        Assert.Equal(0, exception.RowIndex);
        OrdinalAssert.Equal(["amount"], [exception.Column ?? string.Empty]);
        Assert.Contains("row 0 ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_row_of_a_value_that_is_too_large_is_its_place_in_the_data_of_a_range_that_does_not_start_at_the_first_row()
    {
        // The range is the rows 2 and 3; the value is in the last of them, whose place in the data is 1.
        var exception = TooLargeIn([1, 2, 3, 1e300], new[] { 2, 0, 3, 1 }, 2, 3);

        Assert.Equal(1, exception.RowIndex);
        Assert.Contains("row 1 ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_row_of_a_value_that_is_too_large_is_its_place_in_the_rows_when_the_data_gives_no_other_order()
    {
        var exception = TooLargeIn([1, 2, 3, 1e300, 5], null, 1, 4);

        Assert.Equal(3, exception.RowIndex);
        Assert.Contains("row 3 ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sum_that_is_too_large_for_a_number_is_a_data_error_with_the_column_and_without_the_sum()
    {
        var exception = Assert.Throws<ReportDataException>(() => SumOf(decimal.MaxValue, decimal.MaxValue));

        OrdinalAssert.Equal(["amount"], [exception.Column ?? string.Empty]);
        Assert.Null(exception.RowIndex);
        Assert.DoesNotContain("79228", exception.Message, StringComparison.Ordinal);
        Assert.Throws<ReportDataException>(() => SumOf(decimal.MinValue, decimal.MinValue));

        // The largest number that fits, and a sum that comes back into the range, are no error.
        OrdinalAssert.Equal([decimal.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture)], [SumOf(decimal.MaxValue).Text]);
        OrdinalAssert.Equal(["0"], [SumOf(decimal.MaxValue, decimal.MinValue).Text]);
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

    [Fact]
    public void The_key_of_an_image_from_a_column_is_the_text_as_it_is_and_the_other_values_written_without_a_format_and_in_the_invariant_culture()
    {
        object?[] keys = ["  Book 7 ", 12, 1234567.5, 1234.50m, 0.1f, new DateOnly(2026, 12, 3), true];
        var warnings = new WarningCollector();
        var values = new ReferenceValues(
            new Dictionary<string, object?[]>(StringComparer.Ordinal) { ["cover"] = keys },
            new Dictionary<string, string>(StringComparer.Ordinal),
            keys.Length,
            warnings);
        var element = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "cover" };

        string?[] written = Enumerable.Range(0, keys.Length).Select(row => values.GetImageKey(element, "Sections[2].Elements[3]", row)).ToArray();
        var before = CultureInfo.CurrentCulture;
        try
        {
            // A culture that writes the decimal separator as a comma and groups the digits does not change a key.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string?[] again = Enumerable.Range(0, keys.Length).Select(row => values.GetImageKey(element, "Sections[2].Elements[3]", row)).ToArray();

            OrdinalAssert.Equal(written.Select(key => key ?? "-"), again.Select(key => key ?? "-"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        OrdinalAssert.Equal(
            ["  Book 7 ", "12", "1234567.5", "1234.5", "0.1", "12/03/2026", "True"],
            written.Select(key => key ?? "-"));
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void The_key_of_an_image_from_a_date_is_the_short_date_of_the_invariant_culture_without_the_time_and_the_offset()
    {
        // The value is read as a clock and a calendar first (the offset is not applied), and then written as a date that is not formatted is:
        // with the short pattern of the culture (here the invariant one) and without the time.
        object?[] keys =
        [
            new DateTime(2026, 12, 3, 10, 30, 0, DateTimeKind.Unspecified),
            new DateTime(2026, 12, 3, 23, 59, 59, DateTimeKind.Utc),
            new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Local),
            new DateTimeOffset(2026, 12, 3, 1, 30, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8)),
            new DateOnly(2026, 12, 3),
        ];

        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            OrdinalAssert.Equal(Enumerable.Repeat("12/03/2026", keys.Length), KeysOf(keys));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_key_of_an_image_from_a_floating_point_number_is_its_shortest_digits_and_never_an_exponent_when_it_fits_a_decimal()
    {
        object?[] keys =
        [
            0.1 + 0.2, 1e20, 1e-7, -0.0, 0.0, -0f, (Half)(-0.0), -2.5, double.NaN, double.PositiveInfinity, 1234567.5f, 1e-30, 1e28, 1e300, -1e29,
            float.MaxValue,
        ];

        OrdinalAssert.Equal(
            [
                "0.30000000000000004", "100000000000000000000", "0.0000001", "0", "0", "0", "0", "-2.5", "NaN", "Infinity", "1234567.5", "0",
                "10000000000000000000000000000", "1E+300", "-1E+29", "3.4028235E+38",
            ],
            KeysOf(keys));
    }

    [Fact]
    public void A_number_that_fits_a_decimal_is_written_with_its_digits_and_never_with_an_exponent_and_one_that_does_not_with_its_shortest_digits()
    {
        double[] fitting = [1e20, 1e-5, 1e-7, 1e-30, 1e28, 1.5e-5, -2.5e21, 1234567890123456.8];
        double[] large = [1e300, double.MaxValue, 7.922816251426434e28, -1e29];

        OrdinalAssert.Equal(
            [
                "100000000000000000000", "0.00001", "0.0000001", "0", "10000000000000000000000000000", "0.000015", "-2500000000000000000000",
                "1234567890123456.8",
            ],
            TextsOf(fitting.Cast<object?>().ToArray()));
        OrdinalAssert.Equal(
            ["1E+300", "1.7976931348623157E+308", "7.922816251426434E+28", "-1E+29"],
            TextsOf(large.Cast<object?>().ToArray()));
        OrdinalAssert.Equal(
            ["3.4028235E+38", "0.1", "0.1", "1000000000000000", "1234567.5"],
            TextsOf([float.MaxValue, 0.1f, (Half)0.1, 1e15f, 1234567.5f]));
    }

    [Fact]
    public void A_floating_point_number_is_made_a_decimal_by_its_shortest_digits_and_not_by_the_conversion_of_dotnet_that_keeps_15_digits()
    {
        // The conversion of .NET makes 9007199254740992.0 of 9007199254740990 and 1234567890123456.8 of 1234567890123460 (15 digits).
        OrdinalAssert.Equal(["9007199254740992"], [SumOf(9007199254740992.0).Text]);
        OrdinalAssert.Equal(["1234567890123456.8"], [SumOf(1234567890123456.8).Text]);
        OrdinalAssert.Equal(["0.30000000000000004"], [SumOf(0.1 + 0.2).Text]);
        OrdinalAssert.Equal(["0.3"], [SumOf(0.1, 0.2).Text]);
        OrdinalAssert.Equal(["0.3"], [SumOf(0.1f, 0.2f).Text]);
        OrdinalAssert.Equal(["0.2"], [SumOf((Half)0.1, (Half)0.1).Text]);
        OrdinalAssert.Equal(["100000000000000000001"], [SumOf(1e20, 1).Text]);
    }

    // The texts that a column of the data has in each of its rows, as a column element prints them.
    private static IEnumerable<string> TextsOf(object?[] column)
    {
        var values = new ReferenceValues(
            new Dictionary<string, object?[]>(StringComparer.Ordinal) { ["amount"] = column },
            new Dictionary<string, string>(StringComparer.Ordinal),
            column.Length,
            new WarningCollector());

        return Enumerable.Range(0, column.Length)
            .Select(row => values.GetText(Column("amount"), "Sections[2].Elements[0]", row, 0, column.Length - 1))
            .ToList();
    }

    // The keys that a column of an image element has in the rows that are all of it.
    private static IEnumerable<string> KeysOf(object?[] column)
    {
        var values = new ReferenceValues(
            new Dictionary<string, object?[]>(StringComparer.Ordinal) { ["cover"] = column },
            new Dictionary<string, string>(StringComparer.Ordinal),
            column.Length,
            new WarningCollector());
        var element = new ImageElement { Width = Length.Mm(5), Height = Length.Mm(5), Column = "cover" };

        return Enumerable.Range(0, column.Length).Select(row => values.GetImageKey(element, "Sections[2].Elements[3]", row) ?? "-").ToList();
    }
}
