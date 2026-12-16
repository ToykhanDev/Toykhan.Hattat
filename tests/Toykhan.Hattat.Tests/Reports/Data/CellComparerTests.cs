using System.Numerics;
using Toykhan.Hattat.Reports;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>The order of the values of a cell: the classes, the numbers of every type as one kind, the dates, and the texts.</summary>
public class CellComparerTests
{
    private static int Compare(object? left, object? right, IComparer<string>? text = null) =>
        new CellComparer(text).Compare(CellValue.Of(left), CellValue.Of(right));

    // The values of a pool, each of a type of its own as far as the types go: what one number is when it is of every type that can hold it.
    private static object?[] Numbers() =>
    [
        0, 0L, 0.0, -0.0, 0f, -0f, (Half)0, 0m, 0.00m, (byte)0, (nint)0, (nuint)0, (Int128)0, (UInt128)0, BigInteger.Zero, 1e-28, 1e-30, 1e-29,
        0.1, 0.1m, 0.1f, (Half)0.1, 0.30000000000000004, 0.3m, 0.3, 1, 1.0, 1m, 1.00m, 1f, (Half)1, (byte)1, 1UL, BigInteger.One, -1, -1.5, -1.5m,
        2, 2.5, 2.5m,
        9007199254740992L, 9007199254740992.0, 9007199254740992m, 9007199254740993L, 9007199254740993m, 1234567890123456.8, 1234567890123456.8m,
        1e20, 100000000000000000000m, 1e28, 1e29, 7.922816251426434E+28, (double)decimal.MaxValue, decimal.MaxValue, decimal.MinValue, -1e29,
        7.9228162514264337593543950335E+28, (Int128)decimal.MaxValue, (Int128)decimal.MaxValue + 1, Int128.MaxValue, Int128.MinValue,
        UInt128.MaxValue,
        BigInteger.Pow(10, 40), -BigInteger.Pow(10, 40), BigInteger.Pow(10, 400), 1e300, -1e300, double.MaxValue, double.MinValue, float.MaxValue,
        float.MinValue, (Half)65504, double.Epsilon, float.Epsilon, double.PositiveInfinity, double.NegativeInfinity, float.PositiveInfinity,
        Half.NegativeInfinity, double.NaN, float.NaN, Half.NaN,
    ];

    [Fact]
    public void Classes_sort_empty_boolean_number_date_text()
    {
        object?[] ascending =
        [
            null,
            false,
            true,
            double.NaN,
            double.NegativeInfinity,
            -3,
            0m,
            2.5,
            double.PositiveInfinity,
            new DateTime(2020, 1, 1),
            new DateOnly(2026, 12, 3),
            new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
            string.Empty,
            "A",
            "b",
        ];

        for (var left = 0; left < ascending.Length; left++)
        {
            for (var right = 0; right < ascending.Length; right++)
            {
                Assert.True(
                    Math.Sign(left.CompareTo(right)) == Compare(ascending[left], ascending[right]),
                    $"The values {left} and {right} of the list are not in the order of the list.");
            }
        }
    }

    [Fact]
    public void An_empty_value_is_null_and_DBNull_and_no_other_value_and_an_empty_text_is_a_text()
    {
        Assert.Equal(0, Compare(null, DBNull.Value));
        Assert.Equal(0, Compare(DBNull.Value, DBNull.Value));
        Assert.Equal(-1, Compare(null, string.Empty));
        Assert.Equal(-1, Compare(DBNull.Value, 0));
        Assert.Equal(-1, Compare(DBNull.Value, false));
        Assert.Equal(CellClass.Empty, CellValue.Of(null).Class);
        Assert.Equal(CellClass.Empty, CellValue.Of(DBNull.Value).Class);
        Assert.Equal(CellClass.Text, CellValue.Of(string.Empty).Class);
    }

    [Fact]
    public void One_as_int_double_and_decimal_is_one_group()
    {
        object?[] ones =
        [
            1, 1L, 1.0, 1f, (Half)1, 1m, 1.00m, 1.0000000000m, (sbyte)1, (byte)1, (short)1, (ushort)1, 1u, 1UL, (nint)1, (nuint)1, (Int128)1,
            (UInt128)1, BigInteger.One,
        ];

        foreach (var one in ones)
        {
            foreach (var other in ones)
            {
                Assert.Equal(0, Compare(one, other));
            }

            Assert.Equal(CellClass.Number, CellValue.Of(one).Class);
        }

        // Zero is one number too, whatever its sign and its scale.
        foreach (var zero in new object?[] { 0, 0.0, -0.0, -0f, (Half)(-0.0), 0m, 0.00m, -0.00m, 1e-30, -1e-30 })
        {
            Assert.Equal(0, Compare(zero, 0));
        }
    }

    [Fact]
    public void NaN_is_one_group_before_every_number()
    {
        object[] nans = [double.NaN, float.NaN, Half.NaN, -double.NaN];
        foreach (var nan in nans)
        {
            foreach (var other in nans)
            {
                Assert.Equal(0, Compare(nan, other));
            }

            foreach (var number in Numbers().Where(number => !IsNaN(number)))
            {
                Assert.Equal(-1, Compare(nan, number));
                Assert.Equal(1, Compare(number, nan));
            }

            // It is a number, so it comes after a boolean and an empty value and before a date and a text.
            Assert.Equal(1, Compare(nan, null));
            Assert.Equal(1, Compare(nan, true));
            Assert.Equal(-1, Compare(nan, new DateTime(1, 1, 1)));
            Assert.Equal(-1, Compare(nan, string.Empty));
        }

        static bool IsNaN(object? value) => value is double.NaN or float.NaN || (value is Half half && Half.IsNaN(half));
    }

    [Fact]
    public void A_number_of_every_type_that_there_is_is_a_number_and_a_char_and_an_enum_are_texts()
    {
        foreach (var number in Numbers())
        {
            Assert.Equal(CellClass.Number, CellValue.Of(number).Class);
        }

        Assert.Equal(CellClass.Boolean, CellValue.Of(true).Class);
        Assert.Equal(CellClass.Date, CellValue.Of(new DateTime(2026, 12, 3)).Class);
        Assert.Equal(CellClass.Date, CellValue.Of(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero)).Class);
        Assert.Equal(CellClass.Date, CellValue.Of(new DateOnly(2026, 12, 3)).Class);

        // A char is its letter, an enum is its name; a time of the day, a span of time and a guid are their texts that no culture changes.
        Assert.Equal(0, Compare('a', "a"));
        Assert.Equal(0, Compare(DayOfWeek.Monday, "Monday"));
        Assert.Equal(0, Compare(new TimeOnly(10, 30), "10:30"));
        Assert.Equal(0, Compare(TimeSpan.FromMinutes(90), "01:30:00"));
        Assert.Equal(0, Compare(Guid.Empty, "00000000-0000-0000-0000-000000000000"));
        object[] texts = ['a', DayOfWeek.Monday, new TimeOnly(10, 30), TimeSpan.FromMinutes(90), Guid.Empty, new Uri("http://localhost/")];
        foreach (var value in texts)
        {
            Assert.Equal(CellClass.Text, CellValue.Of(value).Class);
        }
    }

    [Fact]
    public void A_date_is_its_clock_and_its_calendar_whatever_its_kind_and_its_offset()
    {
        var clock = new DateTime(2026, 12, 3, 1, 30, 0);
        DateTime[] kinds =
        [
            DateTime.SpecifyKind(clock, DateTimeKind.Unspecified),
            DateTime.SpecifyKind(clock, DateTimeKind.Utc),
            DateTime.SpecifyKind(clock, DateTimeKind.Local),
        ];

        foreach (var kind in kinds)
        {
            Assert.Equal(0, Compare(kind, clock));
        }

        // The offset is not applied: 01:30 at +3 is the clock 01:30, and 23:30 at -8 is the clock 23:30 of the same day, in that order.
        var early = new DateTimeOffset(2026, 12, 3, 1, 30, 0, TimeSpan.FromHours(3));
        var late = new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8));
        Assert.Equal(0, Compare(early, clock));
        Assert.Equal(-1, Compare(early, late));
        Assert.Equal(0, Compare(early, new DateTimeOffset(2026, 12, 3, 1, 30, 0, TimeSpan.FromHours(-8))));
        Assert.Equal(0, Compare(new DateOnly(2026, 12, 3), new DateTime(2026, 12, 3)));
        Assert.Equal(1, Compare(clock, new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public void A_number_that_does_not_fit_a_decimal_is_beyond_all_the_decimals_and_in_its_own_order()
    {
        object[] ascending =
        [
            double.NegativeInfinity,
            -1e300,
            -BigInteger.Pow(10, 40),
            Int128.MinValue,
            -1e29,
            decimal.MinValue,
            -1m,
            0,
            1e-28m,
            1,
            decimal.MaxValue,
            (Int128)decimal.MaxValue + 1,
            1e29,
            Int128.MaxValue,
            BigInteger.Pow(10, 40),
            1e300,
            double.PositiveInfinity,
        ];

        for (var left = 0; left < ascending.Length; left++)
        {
            for (var right = 0; right < ascending.Length; right++)
            {
                Assert.True(
                    Math.Sign(left.CompareTo(right)) == Compare(ascending[left], ascending[right]),
                    $"The numbers {left} and {right} of the list are not in the order of the list.");
            }
        }

        // A whole number that is larger than any double is not told from the infinity that it is read as.
        Assert.Equal(0, Compare(BigInteger.Pow(10, 400), double.PositiveInfinity));
        Assert.Equal(0, Compare(-BigInteger.Pow(10, 400), double.NegativeInfinity));
    }

    [Fact]
    public void A_floating_point_number_is_compared_by_its_shortest_digits_and_not_by_the_digits_that_it_holds()
    {
        // 0.1 as a double holds 0.1000000000000000055...; by its shortest digits it is 0.1 as a decimal, a float and a half are.
        foreach (var tenth in new object[] { 0.1, 0.1f, (Half)0.1, 0.1m, 0.10m })
        {
            Assert.Equal(0, Compare(tenth, 0.1m));
        }

        Assert.Equal(1, Compare(0.1 + 0.2, 0.3m));
        Assert.Equal(0, Compare(0.1 + 0.2, 0.30000000000000004m));
        Assert.Equal(0, Compare(9007199254740992.0, 9007199254740992L));
        Assert.Equal(-1, Compare(9007199254740992.0, 9007199254740993L));
        Assert.Equal(0, Compare(1234567890123456.8, 1234567890123456.8m));
        Assert.Equal(0, Compare(1e20, 100000000000000000000m));

        // A number that is smaller than the smallest decimal is 0, and the largest decimal is itself.
        Assert.Equal(0, Compare(1e-30, 0m));
        Assert.Equal(0, Compare(double.Epsilon, 0));
        Assert.Equal(0, Compare(7.9228162514264337593543950335E+28m, decimal.MaxValue));
    }

    [Fact]
    public void The_comparison_of_numbers_of_every_type_has_no_triple_that_disagrees()
    {
        var pool = Numbers();
        for (var a = 0; a < pool.Length; a++)
        {
            var cells = pool.Select(CellValue.Of).ToArray();
            var comparer = new CellComparer(null);
            for (var b = 0; b < pool.Length; b++)
            {
                var ab = comparer.Compare(cells[a], cells[b]);
                Assert.Equal(-ab, comparer.Compare(cells[b], cells[a]));
                for (var c = 0; c < pool.Length; c++)
                {
                    var bc = comparer.Compare(cells[b], cells[c]);
                    var ac = comparer.Compare(cells[a], cells[c]);
                    if (ab <= 0 && bc <= 0 && ac > 0 || ab >= 0 && bc >= 0 && ac < 0 || ab == 0 && bc == 0 && ac != 0)
                    {
                        Assert.Fail($"The numbers {a}, {b} and {c} of the pool are not in an order: {ab}, {bc}, {ac}.");
                    }
                }
            }
        }
    }

    private sealed class BigAnswers(Func<string, string, int> answer) : IComparer<string>
    {
        public int Compare(string? x, string? y) => answer(x!, y!);
    }

    [Fact]
    public void Texts_are_put_in_order_by_the_comparer_of_the_application_or_else_by_their_code_units()
    {
        // By code units: capitals before small letters, and a letter with an accent after the letters without.
        Assert.Equal(-1, Compare("B", "a"));
        Assert.Equal(-1, Compare("z", "\U000000e1"));
        Assert.Equal(-1, Compare("a", "a "));
        Assert.Equal(0, Compare("a", "a"));
        Assert.Equal(1, Compare("a", "A"));

        // By the comparer: it may call "a" and "A" equal; what it gives is its sign only, however large its number.
        Assert.Equal(0, Compare("a", "A", StringComparer.OrdinalIgnoreCase));
        Assert.Equal(-1, Compare("a", "B", StringComparer.OrdinalIgnoreCase));
        Assert.Equal(-1, Compare("B", "a", new BigAnswers((_, _) => int.MinValue)));
        Assert.Equal(1, Compare("a", "B", new BigAnswers((_, _) => int.MaxValue)));
        Assert.Equal(0, Compare("a", "a", new BigAnswers((_, _) => 0)));

        // The comparer is asked of two texts only: a number, a date and an empty value are not given to it.
        var asked = 0;
        var counting = new BigAnswers((left, right) =>
        {
            asked++;
            return string.CompareOrdinal(left, right);
        });
        Compare("a", 1, counting);
        Compare(null, "a", counting);
        Compare(new DateTime(2026, 12, 3), "a", counting);
        Assert.Equal(0, asked);
        Compare("a", "b", counting);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void Sorting_is_a_total_order()
    {
        // 2,000 tables of 10 mixed values, from a seed that is fixed: what is told for the left and the right is told the other way round for the
        // right and the left; the order is that of a line (a < b and b < c make a < c, and the equal are equal to each other); and the rows put in
        // order are in the order, whatever the order that they came in.
        var random = new Random(20261216);
        var comparer = new CellComparer(null);
        for (var table = 0; table < 2000; table++)
        {
            var values = Enumerable.Range(0, 10).Select(_ => DataKit.Mixed(random)).ToArray();
            var cells = values.Select(CellValue.Of).ToArray();
            for (var a = 0; a < cells.Length; a++)
            {
                for (var b = 0; b < cells.Length; b++)
                {
                    var ab = comparer.Compare(cells[a], cells[b]);
                    Assert.True(ab == -comparer.Compare(cells[b], cells[a]), $"Table {table}: the values {a} and {b} do not compare as opposites.");
                    for (var c = 0; c < cells.Length; c++)
                    {
                        var bc = comparer.Compare(cells[b], cells[c]);
                        var ac = comparer.Compare(cells[a], cells[c]);
                        Assert.True(
                            !(ab <= 0 && bc <= 0 && ac > 0) && !(ab >= 0 && bc >= 0 && ac < 0) && !(ab == 0 && bc == 0 && ac != 0),
                            $"Table {table}: the values {a}, {b} and {c} are not in an order ({ab}, {bc}, {ac}).");
                    }
                }
            }

            var template = DataKit.Keys([], ["v"]);
            var rows = values.Select(value => new object?[] { value }).ToArray();
            var sorted = DataKit.Read(DataKit.Table(["v"], rows), template);
            var reversed = DataKit.Read(DataKit.Table(["v"], Enumerable.Reverse(rows).ToArray()), template);
            for (var row = 0; row < sorted.Count; row++)
            {
                if (row > 0)
                {
                    Assert.True(
                        comparer.Compare(CellValue.Of(sorted.Value(row - 1, "v")), CellValue.Of(sorted.Value(row, "v"))) <= 0,
                        $"Table {table}: the rows {row - 1} and {row} are not in order.");
                }

                // The same rows in the other order are in the same order, as far as the order can tell: row for row they are equal.
                Assert.True(
                    comparer.Compare(CellValue.Of(sorted.Value(row, "v")), CellValue.Of(reversed.Value(row, "v"))) == 0,
                    $"Table {table}: the row {row} is not the same value when the table is read in the other order.");
            }
        }
    }
}
