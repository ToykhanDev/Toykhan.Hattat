using System.Globalization;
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

    // The least and the greatest value of every type of whole numbers, each with the number that it is.
    private static (object Value, BigInteger Number)[] Limits() =>
    [
        (sbyte.MinValue, sbyte.MinValue), (sbyte.MaxValue, sbyte.MaxValue), (byte.MinValue, byte.MinValue), (byte.MaxValue, byte.MaxValue),
        (short.MinValue, short.MinValue), (short.MaxValue, short.MaxValue), (ushort.MinValue, ushort.MinValue), (ushort.MaxValue, ushort.MaxValue),
        (int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), (uint.MinValue, uint.MinValue), (uint.MaxValue, uint.MaxValue),
        (long.MinValue, long.MinValue), (long.MaxValue, long.MaxValue), (ulong.MinValue, ulong.MinValue), (ulong.MaxValue, ulong.MaxValue),
        (nint.MinValue, (BigInteger)(long)nint.MinValue), (nint.MaxValue, (BigInteger)(long)nint.MaxValue),
        (nuint.MinValue, (BigInteger)(ulong)nuint.MinValue), (nuint.MaxValue, (BigInteger)(ulong)nuint.MaxValue),
        (Int128.MinValue, (BigInteger)Int128.MinValue), (Int128.MaxValue, (BigInteger)Int128.MaxValue),
        (UInt128.MinValue, (BigInteger)UInt128.MinValue), (UInt128.MaxValue, (BigInteger)UInt128.MaxValue),
        (decimal.MinValue, new BigInteger(decimal.MinValue)), (decimal.MaxValue, new BigInteger(decimal.MaxValue)),
        ((Int128)decimal.MinValue, new BigInteger(decimal.MinValue)), ((Int128)decimal.MaxValue, new BigInteger(decimal.MaxValue)),
        ((UInt128)decimal.MaxValue, new BigInteger(decimal.MaxValue)),
    ];

    private static bool FitsDecimal(BigInteger number) => number >= new BigInteger(decimal.MinValue) && number <= new BigInteger(decimal.MaxValue);

    [Fact]
    public void The_least_and_the_greatest_value_of_every_type_of_whole_numbers_is_the_same_number_in_every_other_type_that_holds_it()
    {
        foreach (var (value, number) in Limits())
        {
            var name = value.GetType().Name + " " + number;

            // The number as a BigInteger, and as a decimal where a decimal holds it, is the same number.
            Assert.True(Compare(value, number) == 0 && Compare(number, value) == 0, $"{name} is not the BigInteger that it is.");
            if (FitsDecimal(number))
            {
                Assert.True(Compare(value, (decimal)number) == 0, $"{name} is not the decimal that it is.");

                // One more and one less are other numbers (a decimal holds them, or is the end of the decimals: one more than the greatest decimal
                // is beyond all the decimals, and so more).
                Assert.True(Compare(value, number + 1) < 0, $"{name} is not less than the number one more.");
                Assert.True(Compare(value, number - 1) > 0, $"{name} is not more than the number one less.");
                Assert.True(Compare(number + 1, value) > 0 && Compare(number - 1, value) < 0, $"{name}: the order is not the same the other way.");
            }
        }
    }

    [Fact]
    public void Whole_numbers_of_different_types_are_put_in_the_order_of_the_numbers_that_they_are()
    {
        var limits = Limits();
        foreach (var (left, a) in limits)
        {
            foreach (var (right, b) in limits)
            {
                // Two numbers that are both beyond the decimals are told apart by their doubles only, so a pair of them can be equal.
                var expected = FitsDecimal(a) || FitsDecimal(b) || a == b ? a.CompareTo(b) : (int?)null;
                if (expected is { } sign)
                {
                    Assert.True(
                        Compare(left, right) == Math.Sign(sign),
                        $"{left.GetType().Name} {a} and {right.GetType().Name} {b} are not in the order of their numbers.");
                }
            }
        }
    }

    [Fact]
    public void The_edge_of_the_decimals_is_in_the_decimals_and_one_more_is_not()
    {
        BigInteger greatest = new(decimal.MaxValue);
        BigInteger least = new(decimal.MinValue);

        // A number of an integer type that is the greatest decimal is a decimal (the rank says it, and so the number is compared by its digits);
        // the number one more is beyond the decimals, in every type that is wide enough to have it.
        foreach (var edge in new object[] { (Int128)decimal.MaxValue, (UInt128)decimal.MaxValue, greatest, decimal.MaxValue })
        {
            Assert.Equal(NumberRank.Decimal, CellValue.Of(edge).Rank);
        }

        foreach (var edge in new object[] { (Int128)decimal.MinValue, least, decimal.MinValue })
        {
            Assert.Equal(NumberRank.Decimal, CellValue.Of(edge).Rank);
        }

        foreach (var beyond in new object[] { (Int128)decimal.MaxValue + 1, (UInt128)decimal.MaxValue + 1, greatest + 1 })
        {
            Assert.Equal(NumberRank.AboveDecimals, CellValue.Of(beyond).Rank);
            Assert.Equal(-1, Compare(decimal.MaxValue, beyond));
            Assert.Equal(1, Compare(beyond, decimal.MaxValue));
        }

        foreach (var beyond in new object[] { (Int128)decimal.MinValue - 1, least - 1 })
        {
            Assert.Equal(NumberRank.BelowDecimals, CellValue.Of(beyond).Rank);
            Assert.Equal(1, Compare(decimal.MinValue, beyond));
            Assert.Equal(-1, Compare(beyond, decimal.MinValue));
        }
    }

    [Fact]
    public void Numbers_beyond_the_decimals_that_are_of_the_type_that_has_no_decimal_are_in_their_own_order()
    {
        // Two different numbers of an unsigned type that no decimal holds, far enough from each other to be two doubles.
        Assert.Equal(-1, Compare((UInt128)1 << 100, (UInt128)1 << 120));
        Assert.Equal(1, Compare((UInt128)1 << 120, (UInt128)1 << 100));
        Assert.Equal(-1, Compare((UInt128)1 << 100, UInt128.MaxValue));
        Assert.Equal(-1, Compare((UInt128)decimal.MaxValue + 1, (UInt128)1 << 100));
        Assert.Equal(-1, Compare((Int128)(-1) << 120, (Int128)(-1) << 100));
        Assert.Equal(-1, Compare(Int128.MinValue, (Int128)(-1) << 120));
        Assert.Equal(-1, Compare((UInt128)1 << 100, BigInteger.One << 101));
        Assert.Equal(0, Compare((UInt128)1 << 100, BigInteger.One << 100));
    }

    [Fact]
    public void A_value_whose_text_is_null_is_the_empty_text()
    {
        Assert.Equal(CellClass.Text, CellValue.Of(new NullText()).Class);
        Assert.Equal(0, Compare(new NullText(), string.Empty));
        Assert.Equal(1, Compare(new NullText(), null));
        Assert.Equal(-1, Compare(new NullText(), "a"));
        DataKit.Is(string.Empty, CellValue.Of(new NullText()).Text);
    }

    private sealed class NullText
    {
        public override string? ToString() => null;
    }

    [Fact]
    public void A_whole_number_that_no_decimal_holds_is_the_same_number_in_every_type_that_can_hold_it()
    {
        // The double that a number is read as is the nearest to it, whatever the type: a BigInteger is not cut at the digits of the double, and an
        // Int128 and a UInt128 are not rounded another way.
        foreach (var exponent in new[] { 29, 30, 31, 32, 33, 34, 35, 36, 37, 38 })
        {
            var number = BigInteger.Pow(10, exponent);
            object[] same = [number, (Int128)number, (UInt128)number, double.Parse("1E" + exponent, CultureInfo.InvariantCulture)];
            foreach (var one in same)
            {
                foreach (var other in same)
                {
                    Assert.True(Compare(one, other) == 0, $"10^{exponent} as {one.GetType().Name} is not 10^{exponent} as {other.GetType().Name}.");
                }
            }

            Assert.Equal(-1, Compare(-number, number));
            Assert.Equal(0, Compare(-number, -(Int128)number));
        }

        Assert.Equal(0, Compare(BigInteger.Pow(10, 30), 1e30));
        Assert.Equal(0, Compare(BigInteger.Pow(10, 30), (Int128)BigInteger.Pow(10, 30)));
        Assert.Equal(0, Compare(BigInteger.Pow(10, 32), 1e32));
        Assert.Equal(0, Compare(BigInteger.Pow(10, 36), (Int128)BigInteger.Pow(10, 36)));
        Assert.Equal(0, Compare(-BigInteger.Pow(10, 30), -1e30));
        Assert.Equal(0, Compare(-BigInteger.Pow(10, 36), (Int128)(-BigInteger.Pow(10, 36))));
    }

    [Fact]
    public void A_float_that_no_decimal_holds_is_the_number_of_its_shortest_digits_as_a_double_and_a_whole_number_are()
    {
        // 1E+30 is what a float of that value is written as, so it is the number that a double and a whole number of 10^30 are: the float does not
        // hold the digits of its own bits (1.0000000150474662E+30) here, as it does not hold them in the decimals (0.1f is 0.1).
        Assert.Equal(0, Compare(1e30f, 1e30));
        Assert.Equal(0, Compare(1e30f, BigInteger.Pow(10, 30)));
        Assert.Equal(0, Compare(1e30f, (Int128)BigInteger.Pow(10, 30)));
        Assert.Equal(0, Compare(-1e30f, -1e30));
        Assert.Equal(0, Compare(float.MaxValue, 3.4028235E+38));
        Assert.Equal(0, Compare(float.MaxValue, BigInteger.Parse("340282350000000000000000000000000000000", CultureInfo.InvariantCulture)));
        Assert.Equal(-1, Compare(1e30f, 1.0000001e30));
        Assert.Equal(1, Compare(float.PositiveInfinity, float.MaxValue));
        Assert.Equal(-1, Compare(float.NegativeInfinity, -float.MaxValue));
    }

    [Fact]
    public void A_whole_number_that_no_decimal_holds_is_never_more_than_the_next_number_in_another_type_for_any_number()
    {
        // 20,000 numbers of 29 to 127 bits from a seed that is fixed: a number is the same in a BigInteger, an Int128 and a UInt128 where there
        // is one, and the number one more (or one less, if it is below 0) is not on the other side of it.
        var random = new Random(20261218);
        var bytes = new byte[16];
        for (var round = 0; round < 20000; round++)
        {
            random.NextBytes(bytes);
            var bits = random.Next(97, 128);
            var wide = new UInt128(BitConverter.ToUInt64(bytes, 8), BitConverter.ToUInt64(bytes, 0)) >> (128 - bits);
            var up = (BigInteger)wide;
            var down = (Int128)wide;
            Assert.True(Compare(down, up) == 0, $"{wide} is not one number as an Int128 and as a BigInteger.");
            Assert.True(Compare(wide, up) == 0, $"{wide} is not one number as a UInt128 and as a BigInteger.");
            Assert.True(Compare(down, up + 1) <= 0, $"{wide} as an Int128 is more than the number one more as a BigInteger.");
            Assert.True(Compare(up, down + 1) <= 0, $"{wide} as a BigInteger is more than the number one more as an Int128.");
            Assert.True(Compare(-down, -up - 1) >= 0, $"-{wide} as an Int128 is less than the number one less as a BigInteger.");
            Assert.True(Compare(-up, -down - 1) >= 0, $"-{wide} as a BigInteger is less than the number one less as an Int128.");
        }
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
