using System.Collections;
using System.Globalization;
using System.Numerics;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>Reading the rows once, putting them in order by the keys of the groups and of the sorting, and telling where a group starts.</summary>
public class RowSorterTests
{
    private static readonly string[] KCol = ["k", "n"];

    // Rows that tell how they were read: how many times, how far, and whether the reading was ended.
    private sealed class WatchedRows(IReadOnlyList<object?[]> rows, Action<int>? onYield = null) : IEnumerable<IReadOnlyList<object?>>
    {
        internal int Enumerations { get; private set; }

        internal int Pulled { get; private set; }

        internal bool Disposed { get; private set; }

        public IEnumerator<IReadOnlyList<object?>> GetEnumerator()
        {
            Enumerations++;
            return Iterate();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private IEnumerator<IReadOnlyList<object?>> Iterate()
        {
            try
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    Pulled++;
                    onYield?.Invoke(i);
                    yield return rows[i];
                }
            }
            finally
            {
                Disposed = true;
            }
        }
    }

    private static IReadOnlyList<int> DataOrder(SortedRows rows) => Enumerable.Range(0, rows.Count).Select(rows.DataIndex).ToArray();

    private static IReadOnlyList<int> Changes(SortedRows rows) => Enumerable.Range(0, rows.Count).Select(rows.GroupChange).ToArray();

    // ---- the order ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Equal_rows_keep_their_order()
    {
        // The key is the same in every row (and "a", "A" are equal by the comparer): the rows stay as they came, also in a descending key.
        object?[][] rows = [["x", 0], ["x", 1], ["x", 2], ["x", 3], ["x", 4]];
        var ascending = DataKit.Read(DataKit.Table(KCol, rows), DataKit.Keys([], ["k"]));
        var descending = DataKit.Read(
            DataKit.Table(KCol, rows),
            DataKit.Keys([], []) with { Sorting = [new ReportSortKey("k", Descending: true)] });
        var grouped = DataKit.Read(DataKit.Table(KCol, rows), DataKit.Keys(["k"], []));

        Assert.Equal([0, 1, 2, 3, 4], DataOrder(ascending));
        Assert.Equal([0, 1, 2, 3, 4], DataOrder(descending));
        Assert.Equal([0, 1, 2, 3, 4], DataOrder(grouped));

        var folded = DataKit.Read(
            DataKit.Table(KCol, ["a", 0], ["A", 1], ["a", 2], ["A", 3]),
            DataKit.Keys([], ["k"]),
            DataKit.Options(comparer: StringComparer.OrdinalIgnoreCase));
        Assert.Equal([0, 1, 2, 3], DataOrder(folded));
    }

    [Fact]
    public void The_rows_are_put_in_order_by_the_keys_of_the_groups_first_and_then_by_the_keys_of_the_sorting()
    {
        var data = DataKit.Table(
            ["shelf", "title", "price"],
            ["S2", "b", 1],
            ["S1", "d", 2],
            ["S2", "a", 3],
            ["S1", "c", 4],
            ["S1", "d", 5]);
        var template = DataKit.Keys(["shelf"], []) with { Sorting = [new ReportSortKey("title", Descending: true)] };

        var rows = DataDescribe(DataKit.Read(data, template));

        // Shelf S1 before S2, and in a shelf the titles from the last to the first; the two rows of the same title keep their order.
        OrdinalAssert.Equal(["S1 d 2", "S1 d 5", "S1 c 4", "S2 b 1", "S2 a 3"], rows);
    }

    // Five rows of the columns a, b and c. Where the groups of a go first, the sorting by b then c puts the rows of S1 in the order 4, 0, 2 and
    // those of S2 in the order 3, 1; the order that the data gave is not that of any key, and the two sorting columns each decide a place.
    private static ReportData ThreeColumns() => DataKit.Table(
        ["a", "b", "c"],
        ["S1", 1, 2],
        ["S2", 2, 1],
        ["S1", 3, 1],
        ["S2", 1, 2],
        ["S1", 1, 1]);

    private static ReportTemplate Template(ReportSortKey[] groups, ReportSortKey[] sorting) =>
        DataKit.Keys([], []) with { Groups = groups, Sorting = sorting };

    [Fact]
    public void The_groups_come_first_and_the_sorting_columns_are_compared_in_their_order_one_after_the_other()
    {
        var sorting = new[] { new ReportSortKey("b"), new ReportSortKey("c") };

        // Group a, sorting b and then c: S1 and then S2, and inside each by b and, where b is the same, by c.
        var grouped = DataKit.Read(ThreeColumns(), Template([new ReportSortKey("a")], sorting));
        Assert.Equal([4, 0, 2, 3, 1], DataOrder(grouped));
        Assert.Equal([1, 0, 0, 1, 0], Changes(grouped));

        // The same sorting with no group is by b and c alone, and the rows of a are mixed (0 before 3, as the data gave them): the groups are what
        // keeps them apart.
        var alone = DataKit.Read(ThreeColumns(), Template([], sorting));
        Assert.Equal([4, 0, 3, 1, 2], DataOrder(alone));

        // The sorting columns the other way round are another order: c first, and b where c is the same.
        var turned = DataKit.Read(ThreeColumns(), Template([new ReportSortKey("a")], [new ReportSortKey("c"), new ReportSortKey("b")]));
        Assert.Equal([4, 2, 0, 1, 3], DataOrder(turned));

        // One sorting column is not two: the rows that b calls equal stay in the order of the data.
        var one = DataKit.Read(ThreeColumns(), Template([new ReportSortKey("a")], [new ReportSortKey("b")]));
        Assert.Equal([0, 4, 2, 3, 1], DataOrder(one));
    }

    [Fact]
    public void A_group_that_is_descending_puts_its_values_from_the_last_to_the_first_and_its_sorting_goes_on_as_it_is_given()
    {
        var sorting = new[] { new ReportSortKey("b"), new ReportSortKey("c") };

        var rows = DataKit.Read(ThreeColumns(), Template([new ReportSortKey("a", Descending: true)], sorting));

        // S2 before S1, and in each of them the same order as when the group goes up.
        Assert.Equal([3, 1, 4, 0, 2], DataOrder(rows));
        Assert.Equal([1, 0, 1, 0, 0], Changes(rows));
    }

    [Fact]
    public void Each_key_has_its_own_direction_in_the_groups_and_in_the_sorting()
    {
        // The second group goes down: inside the shelf S1 the values of b are 3, 1, 1 and inside S2 they are 2, 1; the sorting by c goes up.
        var inner = DataKit.Read(
            ThreeColumns(),
            Template([new ReportSortKey("a"), new ReportSortKey("b", Descending: true)], [new ReportSortKey("c")]));
        Assert.Equal([2, 4, 0, 1, 3], DataOrder(inner));
        Assert.Equal([1, 2, 0, 1, 2], Changes(inner));

        // The second sorting column goes down and the first goes up: b is the same for the rows 0 and 4, and c then puts 0 before 4.
        var second = DataKit.Read(
            ThreeColumns(),
            Template([new ReportSortKey("a")], [new ReportSortKey("b"), new ReportSortKey("c", Descending: true)]));
        Assert.Equal([0, 4, 2, 3, 1], DataOrder(second));

        // The first sorting column goes down and the second goes up.
        var first = DataKit.Read(
            ThreeColumns(),
            Template([new ReportSortKey("a")], [new ReportSortKey("b", Descending: true), new ReportSortKey("c")]));
        Assert.Equal([2, 4, 0, 1, 3], DataOrder(first));

        // Every key down.
        var everything = DataKit.Read(
            ThreeColumns(),
            Template(
                [new ReportSortKey("a", Descending: true)],
                [new ReportSortKey("b", Descending: true), new ReportSortKey("c", Descending: true)]));
        Assert.Equal([1, 3, 2, 0, 4], DataOrder(everything));
    }

    private static IReadOnlyList<string> DataDescribe(SortedRows rows) => Enumerable.Range(0, rows.Count)
        .Select(row => string.Create(
            CultureInfo.InvariantCulture,
            $"{rows.Value(row, "shelf")} {rows.Value(row, "title")} {rows.Value(row, "price")}"))
        .ToArray();

    [Fact]
    public void An_empty_value_comes_first_and_a_descending_key_puts_it_last()
    {
        object?[][] values = [["b"], [null], ["a"], [DBNull.Value], ["c"]];

        var ascending = DataKit.Read(DataKit.Table(["v"], values), DataKit.Keys([], ["v"]));
        var descending = DataKit.Read(DataKit.Table(["v"], values), DataKit.Keys([], []) with { Sorting = [new ReportSortKey("v", true)] });

        OrdinalAssert.Equal(["null", "null", "'a'", "'b'", "'c'"], DataKit.Column(ascending, "v"));
        OrdinalAssert.Equal(["'c'", "'b'", "'a'", "null", "null"], DataKit.Column(descending, "v"));
        Assert.Equal([1, 3, 2, 0, 4], DataOrder(ascending));
        Assert.Equal([4, 0, 2, 1, 3], DataOrder(descending));
    }

    [Fact]
    public void Rows_of_mixed_types_are_put_in_the_order_of_the_classes()
    {
        object?[][] values =
        [
            ["text"], [new DateTime(2026, 12, 3)], [2.5], [true], [null], [-1], [false], [new DateOnly(2020, 1, 1)], [double.NaN], ["Text"], [3m],
        ];

        var rows = DataKit.Read(DataKit.Table(["v"], values), DataKit.Keys([], ["v"]));

        OrdinalAssert.Equal(
            [
                "null", "False:Boolean", "True:Boolean", "NaN:Double", "-1:Int32", "2.5:Double", "3:Decimal", "01/01/2020:DateOnly",
                "12/03/2026 00:00:00:DateTime", "'Text'", "'text'",
            ],
            DataKit.Column(rows, "v"));
    }

    [Fact]
    public void One_number_of_every_type_is_one_group_and_two_numbers_are_two()
    {
        object?[] ones = [1, 1L, 1.0, 1f, (Half)1, 1m, 1.00m, (byte)1, (nint)1, (Int128)1, (UInt128)1, BigInteger.One];
        object?[] others = [2, 1.5];
        var data = DataKit.Table(["v"], ones.Concat(others).Select(value => new object?[] { value }).ToArray());

        var rows = DataKit.Read(data, DataKit.Keys(["v"], []));

        // Twelve ones, then 1.5 and 2: three groups, the first row of each is where it starts.
        Assert.Equal([1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1], Changes(rows));
        Assert.Equal(12 + 2, rows.Count);
    }

    [Fact]
    public void Times_that_differ_by_a_second_are_two_groups_in_the_order_of_the_clock()
    {
        // A time of the day keeps its seconds and their fraction: 10:30:15 and 10:30:45 are not one value, and a time with no seconds is as it was.
        var data = DataKit.Table(
            ["v"],
            [new TimeOnly(10, 30, 45)],
            [new TimeOnly(10, 31)],
            [new TimeOnly(10, 30, 15)],
            [new TimeOnly(10, 30)],
            [new TimeOnly(10, 30, 15)],
            [new TimeOnly(10, 30, 15, 500)],
            [new TimeOnly(10, 30, 15, 250)],
            [new TimeOnly(9, 59, 59)]);

        var rows = DataKit.Read(data, DataKit.Keys(["v"], []));

        // The rows by their place in the data: 09:59:59, 10:30, the two 10:30:15 (in the order that they came), 10:30:15.250, 10:30:15.500,
        // 10:30:45 and 10:31.
        Assert.Equal([7, 3, 2, 4, 6, 5, 0, 1], DataOrder(rows));
        Assert.Equal([1, 1, 1, 0, 1, 1, 1, 1], Changes(rows));
    }

    [Fact]
    public void Texts_that_the_comparer_calls_equal_do_not_split_a_group()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var data = DataKit.Table(["k", "n"], ["a", 3], ["b", 9], ["A", 1], ["a", 2], ["B", 8]);

        // The group is by the key k, which the comparer reads without the case: "a", "A" and "a" are one group, "b" and "B" the other, in the
        // order in which they came (the comparer does not tell them apart, and nothing else does).
        var grouped = DataKit.Read(data, DataKit.Keys(["k"], []), DataKit.Options(comparer: comparer));
        OrdinalAssert.Equal(["'a'", "'A'", "'a'", "'b'", "'B'"], DataKit.Column(grouped, "k"));
        Assert.Equal([1, 0, 0, 1, 0], Changes(grouped));

        // A key that the comparer calls equal goes on to the next key: the sorting by n puts them in order inside the group.
        var sorted = DataKit.Read(data, DataKit.Keys(["k"], ["n"]), DataKit.Options(comparer: comparer));
        OrdinalAssert.Equal(["'A'", "'a'", "'a'", "'B'", "'b'"], DataKit.Column(sorted, "k"));
        Assert.Equal([1, 2, 3, 8, 9], Enumerable.Range(0, sorted.Count).Select(row => (int)sorted.Value(row, "n")!).ToArray());
        Assert.Equal([1, 0, 0, 1, 0], Changes(sorted));

        // The same rows with no comparer are told apart by their code units: "A" before "B" before "a" before "b".
        var apart = DataKit.Read(data, DataKit.Keys(["k"], []));
        OrdinalAssert.Equal(["'A'", "'B'", "'a'", "'a'", "'b'"], DataKit.Column(apart, "k"));
        Assert.Equal([1, 1, 1, 0, 1], Changes(apart));
    }

    [Fact]
    public void A_comparer_that_throws_comes_out_as_it_is_and_one_that_has_no_order_makes_no_trouble()
    {
        var data = DataKit.Table(KCol, ["a", 1], ["b", 2], ["c", 3]);
        var thrown = new InvalidOperationException("The comparer is wrong.");

        var caught = Assert.Throws<InvalidOperationException>(
            () => DataKit.Read(data, DataKit.Keys([], ["k"]), DataKit.Options(comparer: new Answers((_, _) => throw thrown))));
        Assert.Same(thrown, caught);

        // A comparer that answers as it likes: the rows come out in some order, every one once, and the reading ends.
        var random = new Random(7);
        var many = DataKit.Table(KCol, Enumerable.Range(0, 300).Select(i => new object?[] { "t" + (i % 17), i }).ToArray());
        var rows = DataKit.Read(
            many,
            DataKit.Keys(["k"], ["n"]),
            DataKit.Options(comparer: new Answers((_, _) => random.Next(-3, 4))));
        Assert.Equal(Enumerable.Range(0, 300).ToArray(), DataOrder(rows).OrderBy(place => place).ToArray());
    }

    private sealed class Answers(Func<string, string, int> answer) : IComparer<string>
    {
        public int Compare(string? x, string? y) => answer(x!, y!);
    }

    [Fact]
    public void The_comparer_is_called_by_the_thread_that_reads_and_one_call_at_a_time()
    {
        var thread = Environment.CurrentManagedThreadId;
        var inside = 0;
        var wrong = 0;
        var comparer = new Answers((left, right) =>
        {
            if (Interlocked.Increment(ref inside) != 1 || Environment.CurrentManagedThreadId != thread)
            {
                wrong++;
            }

            Interlocked.Decrement(ref inside);
            return string.CompareOrdinal(left, right);
        });

        var data = DataKit.Table(KCol, Enumerable.Range(0, 200).Select(i => new object?[] { "t" + (i * 7 % 13), i }).ToArray());
        DataKit.Read(data, DataKit.Keys(["k"], ["n"]), DataKit.Options(comparer: comparer));

        Assert.Equal(0, wrong);
    }

    [Fact]
    public void Sorting_is_stable_for_a_table_of_many_rows_and_many_equal_keys()
    {
        var random = new Random(31);
        var rows = Enumerable.Range(0, 2000).Select(i => new object?[] { random.Next(0, 9), i }).ToArray();

        var sorted = DataKit.Read(DataKit.Table(KCol, rows), DataKit.Keys([], ["k"]));

        var expected = rows.Select((row, place) => (Key: (int)row[0]!, Place: place)).OrderBy(row => row.Key).ThenBy(row => row.Place)
            .Select(row => row.Place).ToArray();
        Assert.Equal(expected, DataOrder(sorted));
    }

    // ---- the groups -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_group_starts_where_a_key_of_it_changes_and_the_first_row_starts_them_all()
    {
        var data = DataKit.Table(["a", "b", "c"], ["x", 1, 1], ["x", 1, 1], ["x", 1, 2], ["x", 2, 2], ["y", 2, 2], ["y", 2, 2]);

        var rows = DataKit.Read(data, DataKit.Keys(["a", "b", "c"], []));

        // Row 0 opens the groups of all three levels, row 2 the inner one, row 3 the middle one (so also the inner one), row 4 the outer one.
        Assert.Equal([1, 0, 3, 2, 1, 0], Changes(rows));
    }

    [Fact]
    public void An_outer_change_starts_the_inner_groups_again_even_when_their_key_is_the_same()
    {
        var data = DataKit.Table(["a", "b"], ["x", 1], ["x", 1], ["y", 1], ["y", 1]);

        var rows = DataKit.Read(data, DataKit.Keys(["a", "b"], []));

        Assert.Equal([1, 0, 1, 0], Changes(rows));
    }

    [Fact]
    public void An_empty_value_is_a_group_of_its_own_and_null_and_DBNull_are_the_one_group()
    {
        var data = DataKit.Table(["a"], ["x"], [null], [DBNull.Value], [null], ["x"], [string.Empty], [string.Empty]);

        var rows = DataKit.Read(data, DataKit.Keys(["a"], []));

        // The empty values come first, as one group (null and DBNull are not told apart); an empty text is a text and is a group of its own.
        OrdinalAssert.Equal(["null", "null", "null", "''", "''", "'x'", "'x'"], DataKit.Column(rows, "a"));
        Assert.Equal([1, 0, 0, 1, 0, 1, 0], Changes(rows));
    }

    [Fact]
    public void A_report_without_groups_has_no_group_to_start()
    {
        var rows = DataKit.Read(DataKit.Table(KCol, ["a", 1], ["b", 2]), DataKit.Keys([], ["k"]));

        Assert.Equal([0, 0], Changes(rows));
    }

    // ---- the cells ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_cell_is_the_value_of_the_row_that_is_put_in_order_and_an_empty_value_and_a_column_that_is_not_there_are_null()
    {
        var data = DataKit.Table(["a", "b"], [2, DBNull.Value], [1, "x"], [3, null]);

        var rows = DataKit.Read(data, DataKit.Keys([], ["a"]));

        Assert.Equal(3, rows.Count);
        Assert.Equal(1, (int)rows.Value(0, "a")!);
        OrdinalAssert.Equal(["x"], [(string)rows.Value(0, "b")!]);
        Assert.Null(rows.Value(1, "b"));
        Assert.Null(rows.Value(2, "b"));
        Assert.IsType<int>(rows.Value(1, "a"));
        Assert.Null(rows.Value(0, "c"));
        Assert.True(rows.HasColumn("a"));
        Assert.False(rows.HasColumn("c"));
        Assert.False(rows.HasColumn("A"));
    }

    [Fact]
    public void The_place_of_a_row_in_the_data_is_given_whatever_the_order_that_it_was_put_in()
    {
        var rows = DataKit.Read(DataKit.Table(KCol, ["c", 0], ["a", 1], ["b", 2], ["a", 3]), DataKit.Keys([], ["k"]));

        Assert.Equal([1, 3, 2, 0], DataOrder(rows));
    }

    [Fact]
    public void A_table_without_rows_has_no_row_and_still_has_its_columns()
    {
        var warnings = new WarningCollector();
        var rows = DataKit.Read(DataKit.Table(KCol), DataKit.Keys(["k"], ["n"]), warnings: warnings);

        Assert.Equal(0, rows.Count);
        Assert.True(rows.HasColumn("k"));
        Assert.Empty(warnings.ToList());
    }

    // ---- the keys that the data does not have ----------------------------------------------------------------------------------

    [Fact]
    public void A_column_of_a_key_that_the_data_does_not_have_is_empty_in_every_row_and_warns_once_for_each_place_before_any_row_is_read()
    {
        var warnings = new WarningCollector();
        var seenWhenRead = new List<string>();
        var source = new WatchedRows([["x", 1], ["y", 2], ["x", 3]], row => seenWhenRead.Add(string.Join(";", DataKit.Lines(warnings)) + "@" + row));
        var data = new ReportData(KCol, source);
        var template = DataKit.Keys(["missing", "k"], ["gone"]);

        var rows = DataKit.Read(data, template, warnings: warnings);

        // One warning for each key, with the path of the key, whatever the number of the rows; it is there before the first row is read.
        OrdinalAssert.Equal(["MissingColumn Groups[0] missing x1", "MissingColumn Sorting[0] gone x1"], DataKit.Lines(warnings));
        Assert.Equal(3, seenWhenRead.Count);
        Assert.All(
            seenWhenRead,
            seen => Assert.StartsWith("MissingColumn Groups[0] missing x1;MissingColumn Sorting[0] gone x1@", seen, StringComparison.Ordinal));

        // The missing column is empty everywhere: one group at that level, and the next level goes on in its own order.
        Assert.Equal([1, 0, 2], Changes(rows));
        OrdinalAssert.Equal(["'x'", "'x'", "'y'"], DataKit.Column(rows, "k"));
    }

    [Fact]
    public void A_report_without_rows_warns_of_a_missing_key_all_the_same_and_each_place_counts_once()
    {
        var warnings = new WarningCollector();

        DataKit.Read(DataKit.Table(KCol), DataKit.Keys(["g1", "g2"], ["s1", "g1x"]), warnings: warnings);

        OrdinalAssert.Equal(
            [
                "MissingColumn Groups[0] g1 x1",
                "MissingColumn Groups[1] g2 x1",
                "MissingColumn Sorting[0] s1 x1",
                "MissingColumn Sorting[1] g1x x1",
            ],
            DataKit.Lines(warnings));
    }

    [Fact]
    public void A_name_is_a_column_by_its_code_units_and_not_by_its_case()
    {
        var warnings = new WarningCollector();

        DataKit.Read(DataKit.Table(["Shelf"], ["a"]), DataKit.Keys(["shelf"], []), warnings: warnings);

        OrdinalAssert.Equal(["MissingColumn Groups[0] shelf x1"], DataKit.Lines(warnings));
    }

    // ---- reading --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_rows_are_read_once()
    {
        var source = new WatchedRows([["b", 1], ["a", 2]]);

        var rows = DataKit.Read(new ReportData(KCol, source), DataKit.Keys(["k"], []));

        Assert.Equal(1, source.Enumerations);
        Assert.Equal(2, source.Pulled);
        Assert.True(source.Disposed);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public void The_values_of_a_row_are_copied_when_it_is_read_so_that_a_row_that_is_used_again_does_not_change_them()
    {
        var shared = new object?[] { "x", 0 };
        var data = new ReportData(KCol, ReadWithOneList(shared, 4));

        var rows = DataKit.Read(data, DataKit.Keys([], ["n"]));

        Assert.Equal([0, 1, 2, 3], Enumerable.Range(0, 4).Select(row => (int)rows.Value(row, "n")!).ToArray());
        OrdinalAssert.Equal(["'x'", "'x'", "'x'", "'x'"], DataKit.Column(rows, "k"));

        static IEnumerable<IReadOnlyList<object?>> ReadWithOneList(object?[] list, int count)
        {
            for (var i = 0; i < count; i++)
            {
                list[1] = i;
                yield return list;
            }
        }
    }

    [Fact]
    public void A_row_of_the_wrong_length_names_its_position()
    {
        var shorter = Assert.Throws<ReportDataException>(
            () => DataKit.Read(DataKit.Table(["a", "b", "c"], ["x", "y", "z"], ["secret-1", "secret-2"]), DataKit.Keys([], [])));
        var longer = Assert.Throws<ReportDataException>(
            () => DataKit.Read(DataKit.Table(["a", "b"], ["x", "y"], ["x", "y"], ["secret-1", "secret-2", "secret-3"]), DataKit.Keys([], [])));
        var empty = Assert.Throws<ReportDataException>(
            () => DataKit.Read(DataKit.Table(["a", "b"], Array.Empty<object?>()), DataKit.Keys([], [])));

        // The position is that of the row in the data, from 0; for a row that is too short the column is the first that it does not have.
        Assert.Equal(1, shorter.RowIndex);
        OrdinalAssert.Equal(["c"], [shorter.Column ?? string.Empty]);
        Assert.Equal(2, longer.RowIndex);
        Assert.Null(longer.Column);
        Assert.Equal(0, empty.RowIndex);
        OrdinalAssert.Equal(["a"], [empty.Column ?? string.Empty]);

        // The message tells the row and the column, and no value of the row.
        Assert.Contains("Row 1 ", shorter.Message, StringComparison.Ordinal);
        Assert.Contains("'c'", shorter.Message, StringComparison.Ordinal);
        Assert.Contains("Row 2 ", longer.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", shorter.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", longer.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_that_is_null_names_its_position_and_no_column()
    {
        var data = new ReportData(KCol, new IReadOnlyList<object?>[] { new object?[] { "x", 1 }, null! });

        var exception = Assert.Throws<ReportDataException>(() => DataKit.Read(data, DataKit.Keys([], [])));

        Assert.Equal(1, exception.RowIndex);
        Assert.Null(exception.Column);
    }

    [Fact]
    public void An_exception_that_the_rows_throw_comes_out_as_it_is()
    {
        var thrown = new InvalidOperationException("The source is wrong.");
        var data = new ReportData(KCol, Throwing(thrown));

        var caught = Assert.Throws<InvalidOperationException>(() => DataKit.Read(data, DataKit.Keys([], [])));

        Assert.Same(thrown, caught);

        static IEnumerable<IReadOnlyList<object?>> Throwing(Exception exception)
        {
            yield return new object?[] { "x", 1 };
            throw exception;
        }
    }

    [Fact]
    public void Cancelling_stops_the_reading()
    {
        using var source = new CancellationTokenSource();
        var rows = new WatchedRows(Enumerable.Range(0, 50).Select(i => new object?[] { "x", i }).ToArray(), row =>
        {
            if (row == 2)
            {
                source.Cancel();
            }
        });

        Assert.Throws<OperationCanceledException>(
            () => DataKit.Read(new ReportData(KCol, rows), DataKit.Keys([], ["n"]), token: source.Token));

        // The row that was being read when the token was cancelled was the last that was asked for, and the reading was ended.
        Assert.Equal(3, rows.Pulled);
        Assert.True(rows.Disposed);
    }

    [Fact]
    public void Cancelling_while_the_rows_are_put_in_order_stops_the_sorting_and_not_after_the_whole_sorting()
    {
        var data = DataKit.Table(KCol, Enumerable.Range(0, 3000).Select(i => new object?[] { "t" + ((i * 7919) % 2999), i }).ToArray());
        var template = DataKit.Keys([], ["k"]);

        var whole = 0;
        DataKit.Read(data, template, DataKit.Options(comparer: new Answers((left, right) =>
        {
            whole++;
            return string.CompareOrdinal(left, right);
        })));

        // The token is cancelled by the comparer of the texts, inside the sorting, when it has made a thousand comparisons: all the rows were read
        // before, so only the sorting can notice.
        using var source = new CancellationTokenSource();
        var made = 0;
        var comparer = new Answers((left, right) =>
        {
            if (++made == 1000)
            {
                source.Cancel();
            }

            return string.CompareOrdinal(left, right);
        });

        Assert.Throws<OperationCanceledException>(() => DataKit.Read(data, template, DataKit.Options(comparer: comparer), token: source.Token));

        // It stopped at the next part that is merged, and did not go on to the end (a part is at most the size of the rows, so this is not a
        // measure of when it stops but of whether it does).
        Assert.True(made >= 1000 && made < whole, $"The sorting made {made} comparisons of the {whole} that it needs.");
    }

    [Fact]
    public void Putting_places_in_order_looks_at_the_token_for_each_part_that_is_merged()
    {
        using var source = new CancellationTokenSource();
        var made = 0;

        Assert.Throws<OperationCanceledException>(() => RowSorter.Order(
            1000,
            (left, right) =>
            {
                if (++made == 100)
                {
                    source.Cancel();
                }

                return left.CompareTo(right) * -1;
            },
            source.Token));

        Assert.True(made < 500, $"The sorting made {made} comparisons after it was cancelled at 100.");
    }

    [Fact]
    public void A_token_that_is_cancelled_before_the_reading_reads_no_row()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var rows = new WatchedRows([["x", 1]]);

        Assert.Throws<OperationCanceledException>(
            () => DataKit.Read(new ReportData(KCol, rows), DataKit.Keys([], []), token: source.Token));

        Assert.Equal(0, rows.Pulled);
    }

    [Fact]
    public void The_current_culture_changes_nothing_in_the_order_of_the_rows()
    {
        // tr-TR has a dotted and a dotless i, and ar-SA another calendar: neither is read.
        object?[][] values = [["I", 1], ["i", 2], ["\U00000131", 3], ["\U00000130", 4], [new DateTime(2026, 12, 3), 5], [1.5, 6], ["a", 7], ["B", 8]];
        var template = DataKit.Keys([], ["k"]);
        var before = CultureInfo.CurrentCulture;
        try
        {
            var orders = new List<IReadOnlyList<int>>();
            foreach (var culture in new[] { "tr-TR", "ar-SA", "de-DE", string.Empty })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                orders.Add(DataOrder(DataKit.Read(DataKit.Table(KCol, values), template)));
            }

            Assert.All(orders, order => Assert.Equal(orders[0], order));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
