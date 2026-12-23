using System.Globalization;
using System.Numerics;
using Toykhan.Hattat.Reports;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>How a value is written as a text: numbers, dates and the other values, with a format and a culture, never the machine's own.</summary>
public class ValueFormatterTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo Indian = CultureInfo.GetCultureInfo("hi-IN");
    private static readonly CultureInfo American = CultureInfo.GetCultureInfo("en-US");
    private static readonly ReportFormat Plain = new();
    private static readonly ReportFormat Grouped = new() { UseGrouping = true };

    private static string Write(object? value, ReportFormat? format = null, CultureInfo? culture = null) =>
        ValueFormatter.Write(value, format ?? Plain, culture ?? Invariant);

    // ---- numbers: the digits of the value ---------------------------------------------------------------------------------------

    [Fact]
    public void A_number_is_written_with_the_digits_of_its_value_and_never_with_an_exponent()
    {
        DataKit.Is("1.5", Write(1.50m));
        DataKit.Is("1", Write(1.00m));
        DataKit.Is("100", Write(100m));
        DataKit.Is("1000000", Write(1000000));
        DataKit.Is("0.00001", Write(0.00001m));
        DataKit.Is("0.00001", Write(1e-5));
        DataKit.Is("100000000000000000000", Write(1e20));
        DataKit.Is("0.0000000000000000000000000001", Write(0.0000000000000000000000000001m));
        DataKit.Is("-12.25", Write(-12.25m));
        DataKit.Is("79228162514264337593543950335", Write(decimal.MaxValue));
        DataKit.Is("-79228162514264337593543950335", Write(decimal.MinValue));
        DataKit.Is("12", Write((byte)12));
        DataKit.Is("-3", Write((short)-3));
        DataKit.Is("18446744073709551615", Write(ulong.MaxValue));
        DataKit.Is("7", Write((nint)7));
        DataKit.Is("7", Write((nuint)7));
        DataKit.Is("18446744073709551615", Write(nuint.MaxValue));
        DataKit.Is("0", Write(nuint.MinValue));
        DataKit.Is("9223372036854775807", Write(nint.MaxValue));
        DataKit.Is("-9223372036854775808", Write(nint.MinValue));
        DataKit.Is("4294967295", Write(uint.MaxValue));
        DataKit.Is("-128", Write(sbyte.MinValue));
    }

    [Fact]
    public void The_greatest_and_the_least_decimal_are_written_in_full_in_every_type_that_can_have_them_and_the_numbers_next_to_them_are_too()
    {
        object[] greatest = [decimal.MaxValue, (Int128)decimal.MaxValue, (UInt128)decimal.MaxValue, new BigInteger(decimal.MaxValue)];
        foreach (var value in greatest)
        {
            DataKit.Is("79228162514264337593543950335", Write(value));
            DataKit.Is("79228162514264337593543950335.00", Write(value, new ReportFormat { Decimals = 2 }));
        }

        object[] least = [decimal.MinValue, (Int128)decimal.MinValue, new BigInteger(decimal.MinValue)];
        foreach (var value in least)
        {
            DataKit.Is("-79228162514264337593543950335", Write(value));
        }

        // One more than the greatest and one less than the least are beyond the decimals, and are written with all their digits all the same.
        DataKit.Is("79228162514264337593543950336", Write((Int128)decimal.MaxValue + 1));
        DataKit.Is("79228162514264337593543950336", Write((UInt128)decimal.MaxValue + 1));
        DataKit.Is("79228162514264337593543950336", Write(new BigInteger(decimal.MaxValue) + 1));
        DataKit.Is("-79228162514264337593543950336", Write((Int128)decimal.MinValue - 1));
        DataKit.Is("-79228162514264337593543950336", Write(new BigInteger(decimal.MinValue) - 1));
        var grouped = new ReportFormat { Decimals = 1, UseGrouping = true };
        DataKit.Is("79,228,162,514,264,337,593,543,950,336.0", Write(new BigInteger(decimal.MaxValue) + 1, grouped, American));
    }

    [Fact]
    public void A_floating_point_number_is_written_by_its_shortest_digits()
    {
        DataKit.Is("0.30000000000000004", Write(0.1 + 0.2));
        DataKit.Is("9007199254740992", Write(9007199254740992.0));
        DataKit.Is("0.1", Write(0.1f));
        DataKit.Is("1.5", Write((Half)1.5));
        DataKit.Is("1234567.5", Write(1234567.5));
        DataKit.Is("0", Write(1e-30));

        // A number with more than 28 digits after the point is rounded to 28, and so one that is half of the last digit or more is not 0.
        DataKit.Is("0.0000000000000000000000000001", Write(6e-29));
        DataKit.Is("0", Write(5e-29));
        DataKit.Is("-2.5", Write(-2.5f));
    }

    [Fact]
    public void A_number_that_no_decimal_holds_is_written_with_its_shortest_digits_and_with_none_of_its_digits_missing_when_it_is_whole()
    {
        DataKit.Is("1E+300", Write(1e300));
        DataKit.Is("-1E+29", Write(-1e29));
        DataKit.Is("3.4028235E+38", Write(float.MaxValue));
        DataKit.Is("1.7976931348623157E+308", Write(double.MaxValue));
        DataKit.Is("1000000000000000000000000000000", Write(BigInteger.Pow(10, 30)));
        DataKit.Is("-1000000000000000000000000000000", Write(-BigInteger.Pow(10, 30)));
        DataKit.Is("170141183460469231731687303715884105727", Write(Int128.MaxValue));
        DataKit.Is("-170141183460469231731687303715884105728", Write(Int128.MinValue));
        DataKit.Is("340282366920938463463374607431768211455", Write(UInt128.MaxValue));
        DataKit.Is("1E+29", Write(1e29));

        // With digits after the separator asked for the exponent is not written: the shortest digits are, in full, and then the zeros.
        var two = new ReportFormat { Decimals = 2 };
        DataKit.Is("1" + new string('0', 300) + ".00", Write(1e300, two));
        DataKit.Is("340282350000000000000000000000000000000.00", Write(float.MaxValue, two));
        DataKit.Is("-100000000000000000000000000000.00", Write(-1e29, two));
        DataKit.Is("1000000000000000000000000000000", Write(BigInteger.Pow(10, 30), new ReportFormat { Decimals = 0 }));
        var grouped = new ReportFormat { Decimals = 1, UseGrouping = true };
        DataKit.Is("1,000,000,000,000,000,000,000,000,000,000.0", Write(BigInteger.Pow(10, 30), grouped, American));
    }

    [Fact]
    public void A_large_floating_point_number_has_the_separator_of_the_culture_in_its_digits()
    {
        DataKit.Is("1,5E+300", Write(1.5e300, culture: German));
        DataKit.Is("1.5E+300", Write(1.5e300, culture: Invariant));
        DataKit.Is("3,4028235E+38", Write(float.MaxValue, culture: German));
        DataKit.Is("3.4028235E+38", Write(float.MaxValue, culture: Invariant));
        DataKit.Is("-1,5E+30", Write(-1.5e30f, culture: German));
    }

    [Fact]
    public void NaN_and_the_infinities_are_written_as_the_culture_writes_them()
    {
        DataKit.Is("NaN", Write(double.NaN));
        DataKit.Is("NaN", Write(float.NaN));
        DataKit.Is("NaN", Write(Half.NaN));
        DataKit.Is("Infinity", Write(double.PositiveInfinity));
        DataKit.Is("-Infinity", Write(float.NegativeInfinity));
        DataKit.Is("Infinity", Write(Half.PositiveInfinity));

        foreach (var name in new[] { "tr-TR", "ar-SA", "de-DE", "hi-IN" })
        {
            var culture = CultureInfo.GetCultureInfo(name);
            DataKit.Is(culture.NumberFormat.NaNSymbol, Write(double.NaN, culture: culture));
            DataKit.Is(culture.NumberFormat.PositiveInfinitySymbol, Write(double.PositiveInfinity, culture: culture));
            DataKit.Is(culture.NumberFormat.NegativeInfinitySymbol, Write(double.NegativeInfinity, culture: culture));
        }
    }

    // ---- numbers: the format -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Decimals_gives_the_digits_after_the_separator_and_rounds_away_from_zero_at_the_middle()
    {
        var none = new ReportFormat { Decimals = 0 };
        var two = new ReportFormat { Decimals = 2 };
        DataKit.Is("3", Write(2.5m, none));
        DataKit.Is("-3", Write(-2.5m, none));
        DataKit.Is("1", Write(0.5m, none));
        DataKit.Is("2", Write(1.5m, none));
        DataKit.Is("1.01", Write(1.005m, two));
        DataKit.Is("0.13", Write(0.125m, two));
        DataKit.Is("-0.13", Write(-0.125m, two));
        DataKit.Is("1.50", Write(1.5m, two));
        DataKit.Is("12.00", Write(12, two));
        DataKit.Is("0.10", Write(0.1f, two));
        DataKit.Is("1.01", Write(1.005, two));
        DataKit.Is("0.3000000000", Write(0.1 + 0.2, new ReportFormat { Decimals = 10 }));
        DataKit.Is("0.30000", Write(0.1 + 0.2, new ReportFormat { Decimals = 5 }));
    }

    [Fact]
    public void Zero_has_no_sign_whatever_way_it_comes()
    {
        var two = new ReportFormat { Decimals = 2 };
        DataKit.Is("0", Write(-0.0));
        DataKit.Is("0", Write(-0.0f));
        DataKit.Is("0", Write((Half)(-0.0)));
        DataKit.Is("0", Write(-0.00m));
        DataKit.Is("0", Write(-1e-30));
        DataKit.Is("0.00", Write(-0.0, two));
        DataKit.Is("0.00", Write(-0.001m, two));
        DataKit.Is("0.00", Write(-0.004, two));
        DataKit.Is("0.00", Write(0, two));
        DataKit.Is("0", Write(-0.4m, new ReportFormat { Decimals = 0 }));
        DataKit.Is("0.00", Write(-0.001m, new ReportFormat { Decimals = 2, UseGrouping = true }, American));
    }

    [Fact]
    public void Grouping_uses_the_groups_of_digits_of_the_culture_and_its_separators()
    {
        DataKit.Is("1234567.5", Write(1234567.5));
        DataKit.Is("1,234,567.5", Write(1234567.5, Grouped));
        DataKit.Is("-1,234,567.5", Write(-1234567.5, Grouped));
        DataKit.Is("1,234,567.5", Write(1234567.5, Grouped, American));
        DataKit.Is("1.234.567,5", Write(1234567.5, Grouped, German));
        DataKit.Is("1234567,5", Write(1234567.5, Plain, German));
        DataKit.Is("12,34,567.5", Write(1234567.5, Grouped, Indian));
        DataKit.Is("1,00,00,000", Write(10000000, Grouped, Indian));
        DataKit.Is("999", Write(999, Grouped));
        DataKit.Is("1,000", Write(1000, Grouped));
        DataKit.Is("1,234,567.50", Write(1234567.5, new ReportFormat { Decimals = 2, UseGrouping = true }));
        DataKit.Is("1234567.50", Write(1234567.5, new ReportFormat { Decimals = 2, UseGrouping = false }));
        DataKit.Is("1234567.5", Write(1234567.5, new ReportFormat { UseGrouping = false }));
    }

    [Fact]
    public void The_culture_that_is_given_is_the_only_one_read_and_the_one_of_the_machine_and_of_the_thread_is_not()
    {
        var before = CultureInfo.CurrentCulture;
        var beforeUi = CultureInfo.CurrentUICulture;
        try
        {
            var texts = new List<string>();
            foreach (var name in new[] { "tr-TR", "ar-SA", "de-DE", "hi-IN", string.Empty })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
                texts.Add(
                    string.Join(
                        "|",
                        Write(1234567.5, Grouped, American),
                        Write(1234567.5, new ReportFormat { Decimals = 3 }, German),
                        Write(new DateTime(2026, 12, 3, 10, 30, 0), Plain, Invariant),
                        Write(new DateTime(2026, 12, 3, 10, 30, 0), new ReportFormat { DatePattern = "dddd d MMMM yyyy" }, German),
                        Write(double.NaN),
                        Write(1e300),
                        Write(true),
                        Write(Guid.Empty),
                        Write(new TimeOnly(10, 30)),
                        Write(Int128.MaxValue, Grouped, Indian)));
            }

            Assert.All(texts, text => DataKit.Is(texts[0], text));
            DataKit.Is(
                "1,234,567.5|1234567,500|12/03/2026|Donnerstag 3 Dezember 2026|NaN|1E+300|True|00000000-0000-0000-0000-000000000000|10:30|"
                + "17,01,41,18,34,60,46,92,31,73,16,87,30,37,15,88,41,05,727",
                texts[0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            CultureInfo.CurrentUICulture = beforeUi;
        }
    }

    // ---- dates -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_date_is_written_as_its_clock_and_its_calendar_with_the_short_pattern_of_the_culture_or_with_the_pattern_that_is_given()
    {
        var date = new DateTime(2026, 12, 3, 10, 30, 0);
        DataKit.Is("12/03/2026", Write(date));
        DataKit.Is("12/3/2026", Write(date, culture: American));
        DataKit.Is("03.12.2026", Write(date, culture: German));
        DataKit.Is("2026-12-03 10:30", Write(date, new ReportFormat { DatePattern = "yyyy-MM-dd HH:mm" }));
        DataKit.Is("03 Dezember 2026", Write(date, new ReportFormat { DatePattern = "dd MMMM yyyy" }, German));
        DataKit.Is("12/03/2026", Write(date, new ReportFormat { Decimals = 2, UseGrouping = true }));
    }

    [Fact]
    public void The_kind_of_a_date_and_the_offset_of_a_point_in_time_change_nothing()
    {
        var pattern = new ReportFormat { DatePattern = "yyyy-MM-dd HH:mm" };
        foreach (var kind in new[] { DateTimeKind.Unspecified, DateTimeKind.Local, DateTimeKind.Utc })
        {
            DataKit.Is("2026-12-03 10:30", Write(new DateTime(2026, 12, 3, 10, 30, 0, kind), pattern));
        }

        DataKit.Is("2026-12-03 01:30", Write(new DateTimeOffset(2026, 12, 3, 1, 30, 0, TimeSpan.FromHours(3)), pattern));
        DataKit.Is("2026-12-03 23:30", Write(new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8)), pattern));
        DataKit.Is("12/03/2026", Write(new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8))));
        DataKit.Is("2026-12-03 00:00", Write(new DateOnly(2026, 12, 3), pattern));
        DataKit.Is("12/03/2026", Write(new DateOnly(2026, 12, 3)));
    }

    private static CultureInfo WithCalendar(string name, Calendar calendar)
    {
        // A culture of its own (the ones that GetCultureInfo gives cannot be changed) that writes its dates in the calendar that is given.
        var culture = new CultureInfo(name);
        culture.DateTimeFormat.Calendar = calendar;
        return culture;
    }

    [Fact]
    public void A_date_that_the_calendar_of_the_culture_does_not_have_is_written_in_the_gregorian_calendar_with_the_same_pattern()
    {
        var iso = new ReportFormat { DatePattern = "yyyy-MM-dd" };
        var persian = new CultureInfo("fa-IR");
        var hijri = WithCalendar("ar-SA", new UmAlQuraCalendar());
        var japanese = WithCalendar("ja-JP", new JapaneseCalendar());

        // The Persian calendar begins in the year 622: the first day of the year 1 of the Gregorian calendar is not in it, and is not an error.
        Assert.IsType<PersianCalendar>(persian.DateTimeFormat.Calendar);
        DataKit.Is("01/01/0001", Write(new DateTime(1, 1, 1), culture: persian));
        DataKit.Is("0001-01-01", Write(new DateTime(1, 1, 1), iso, persian));
        DataKit.Is("0001-01-01", Write(new DateTimeOffset(1, 1, 1, 0, 0, 0, TimeSpan.Zero), iso, persian));
        DataKit.Is("0001-01-01", Write(new DateOnly(1, 1, 1), iso, persian));
        DataKit.Is("0621-12-31", Write(new DateTime(621, 12, 31), iso, persian));

        // The calendar of the Umm al-Qura ends in 2077 and begins in 1900.
        DataKit.Is("12/31/2099", Write(new DateTime(2099, 12, 31), culture: hijri));
        DataKit.Is("2099-12-31", Write(new DateTime(2099, 12, 31), iso, hijri));
        DataKit.Is("9999-12-31", Write(new DateTime(9999, 12, 31), iso, hijri));
        DataKit.Is("1850-01-01", Write(new DateTime(1850, 1, 1), iso, hijri));

        // The Japanese calendar begins in 1868.
        DataKit.Is("1850-01-01", Write(new DateTime(1850, 1, 1), iso, japanese));
        DataKit.Is("0001-01-01 00:00", Write(new DateTime(1, 1, 1), new ReportFormat { DatePattern = "yyyy-MM-dd HH:mm" }, japanese));
    }

    // The Japanese calendar of .NET begins on 1868-09-08 and its first era on 1868-10-23. Whether the 45 days between throw when they are written
    // depends on the ICU of the system (ICU 78 has no era for them, ICU 77 and the ones before it have), so a test that uses the calendar of the
    // system passes or fails with the machine. This calendar has the gap on every system.
    private sealed class JapaneseCalendarWithAGap : JapaneseCalendar
    {
        private static readonly DateTime FirstEra = new(1868, 10, 23);

        public override int GetEra(DateTime time) => time < FirstEra ? throw NoEra() : base.GetEra(time);

        public override int GetYear(DateTime time) => time < FirstEra ? throw NoEra() : base.GetYear(time);

        private static ArgumentException NoEra() => new("No Era was supplied.");
    }

    [Fact]
    public void A_date_between_the_first_day_of_the_japanese_calendar_and_its_first_era_is_written_in_the_gregorian_calendar()
    {
        // The calendar says that it begins on 1868-09-08, but its first era begins on 1868-10-23: the 45 days between have no era, and .NET
        // throws for them in the formatting that follows the range check.
        var iso = new ReportFormat { DatePattern = "yyyy-MM-dd" };
        var japanese = WithCalendar("ja-JP", new JapaneseCalendarWithAGap());

        // The culture does throw for the gap, to the last tick of it, and does not for the first day of the era: the test is about a real gap.
        Assert.Equal(new DateTime(1868, 9, 8), japanese.DateTimeFormat.Calendar.MinSupportedDateTime);
        Assert.Throws<ArgumentException>(() => new DateTime(1868, 9, 8).ToString("yyyy-MM-dd", japanese));
        Assert.Throws<ArgumentException>(() => new DateTime(1868, 10, 23).AddTicks(-1).ToString("yyyy-MM-dd", japanese));
        Assert.Throws<ArgumentException>(() => new DateTime(1868, 10, 22).ToString("d", japanese));
        _ = new DateTime(1868, 10, 23).ToString("yyyy-MM-dd", japanese);

        DataKit.Is("1868-09-08", Write(new DateTime(1868, 9, 8), iso, japanese));
        DataKit.Is("1868-10-22", Write(new DateTime(1868, 10, 22), iso, japanese));
        DataKit.Is("1868-10-22", Write(new DateOnly(1868, 10, 22), iso, japanese));
        DataKit.Is("1868-10-22", Write(new DateTimeOffset(1868, 10, 22, 23, 59, 59, TimeSpan.FromHours(9)), iso, japanese));
        DataKit.Is("1868-10-22 23:59", Write(new DateTime(1868, 10, 22, 23, 59, 0), new ReportFormat { DatePattern = "yyyy-MM-dd HH:mm" }, japanese));

        // The short pattern of the culture and a pattern of words are written as the invariant culture writes them.
        DataKit.Is("10/22/1868", Write(new DateTime(1868, 10, 22), culture: japanese));
        DataKit.Is("22 October 1868", Write(new DateTime(1868, 10, 22), new ReportFormat { DatePattern = "dd MMMM yyyy" }, japanese));

        // Every day of the gap, to the last tick of it, is a text and not an error.
        for (var day = new DateTime(1868, 9, 8); day < new DateTime(1868, 10, 23); day = day.AddDays(1))
        {
            DataKit.Is(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Write(day, iso, japanese));
        }

        DataKit.Is("1868-10-22", Write(new DateTime(1868, 10, 23).AddTicks(-1), iso, japanese));

        // The first day of the era is written in the calendar.
        DataKit.Is("01-10-23", Write(new DateTime(1868, 10, 23), iso, japanese));
    }

    [Fact]
    public void The_first_day_of_the_era_of_the_japanese_calendar_is_written_in_that_calendar_with_every_icu()
    {
        // The first day of the first era is the same on every system, so it is the one day that the real calendar can be asked for.
        var iso = new ReportFormat { DatePattern = "yyyy-MM-dd" };
        var japanese = WithCalendar("ja-JP", new JapaneseCalendar());

        DataKit.Is("01-10-23", Write(new DateTime(1868, 10, 23), iso, japanese));
        DataKit.Is(new DateTime(1868, 10, 23).ToString("yyyy-MM-dd", japanese), Write(new DateTime(1868, 10, 23), iso, japanese));
    }

    [Fact]
    public void A_date_that_the_calendar_of_the_culture_has_is_written_in_that_calendar_to_the_first_and_the_last_tick_of_it()
    {
        var iso = new ReportFormat { DatePattern = "yyyy-MM-dd" };
        var persian = new CultureInfo("fa-IR");
        var hijri = WithCalendar("ar-SA", new UmAlQuraCalendar());
        var calendar = hijri.DateTimeFormat.Calendar;

        DataKit.Is("1405-09-12", Write(new DateTime(2026, 12, 3), iso, persian));
        DataKit.Is("1448-06-23", Write(new DateTime(2026, 12, 3), iso, hijri));
        DataKit.Is("1448-06-23", Write(new DateOnly(2026, 12, 3), iso, hijri));
        DataKit.Is("1448-06-23", Write(new DateTimeOffset(2026, 12, 3, 1, 0, 0, TimeSpan.FromHours(3)), iso, hijri));
        DataKit.Is(new DateTime(2026, 12, 3).ToString("d", hijri), Write(new DateTime(2026, 12, 3), culture: hijri));

        // The first moment that the calendar has and the last: both are in the calendar; the moment after the last, and the day before the first
        // are not.
        var first = calendar.MinSupportedDateTime;
        var last = calendar.MaxSupportedDateTime;
        DataKit.Is(first.ToString("yyyy-MM-dd", hijri), Write(first, iso, hijri));
        DataKit.Is(last.ToString("yyyy-MM-dd", hijri), Write(last, iso, hijri));
        DataKit.Is("2077-11-17", Write(last.AddTicks(1), iso, hijri));
        DataKit.Is("1900-04-29", Write(first.AddTicks(-1), iso, hijri));
        Assert.NotEqual("1900-04-30", Write(first, iso, hijri));
        Assert.NotEqual("2077-11-16", Write(last, iso, hijri));
    }

    // ---- what is not a number or a date ------------------------------------------------------------------------------------------

    [Fact]
    public void Text_and_boolean_values_are_not_given_a_format_of_a_number_or_of_a_date()
    {
        var everything = new ReportFormat { Decimals = 2, UseGrouping = true, DatePattern = "yyyy" };
        DataKit.Is("1234567", Write("1234567", everything));
        DataKit.Is("2026-12-03", Write("2026-12-03", everything));
        DataKit.Is(" two  spaces ", Write(" two  spaces ", everything));
        DataKit.Is(string.Empty, Write(string.Empty, everything));
        DataKit.Is("True", Write(true, everything));
        DataKit.Is("False", Write(false, everything, German));
    }

    [Fact]
    public void An_empty_value_is_the_empty_text()
    {
        DataKit.Is(string.Empty, Write(null, new ReportFormat { Decimals = 2 }));
        DataKit.Is(string.Empty, Write(DBNull.Value, new ReportFormat { Decimals = 2 }));
    }

    [Fact]
    public void Any_other_value_is_its_text_in_the_invariant_culture_whatever_the_culture_of_the_report_and_the_format()
    {
        var everything = new ReportFormat { Decimals = 2, UseGrouping = true, DatePattern = "yyyy" };
        DataKit.Is("a", Write('a', everything, German));
        DataKit.Is("Monday", Write(DayOfWeek.Monday, everything, German));
        DataKit.Is("00000000-0000-0000-0000-000000000000", Write(Guid.Empty, everything, German));
        DataKit.Is("10:30", Write(new TimeOnly(10, 30), everything, German));
        DataKit.Is("10:30:45", Write(new TimeOnly(10, 30, 45), everything, German));
        DataKit.Is("00:00:01", Write(new TimeOnly(0, 0, 1), everything, German));
        DataKit.Is("10:30:45.5", Write(new TimeOnly(10, 30, 45, 500), everything, German));
        DataKit.Is("10:30:00.001", Write(new TimeOnly(10, 30, 0, 1), everything, German));
        DataKit.Is("10:30:45.0000001", Write(new TimeOnly(new TimeOnly(10, 30, 45).Ticks + 1), everything, German));
        DataKit.Is("01:30:00", Write(TimeSpan.FromMinutes(90), everything, German));
        DataKit.Is("http://localhost/", Write(new Uri("http://localhost/"), everything, German));
    }

    [Fact]
    public void The_date_pattern_is_applied_to_a_date_and_never_to_a_time_of_the_day()
    {
        var pattern = new ReportFormat { DatePattern = "HH:mm:ss" };
        DataKit.Is("10:30:00", Write(new DateTime(2026, 12, 3, 10, 30, 0), pattern, German));
        DataKit.Is("10:30:00", Write(new DateTimeOffset(2026, 12, 3, 10, 30, 0, TimeSpan.FromHours(3)), pattern, German));
        DataKit.Is("00:00:00", Write(new DateOnly(2026, 12, 3), pattern, German));
        DataKit.Is("10:30", Write(new TimeOnly(10, 30), pattern, German));
        DataKit.Is("10:30:45", Write(new TimeOnly(10, 30, 45), pattern, German));
    }

    [Fact]
    public void A_value_whose_own_text_is_null_is_written_as_the_empty_text()
    {
        DataKit.Is(string.Empty, Write(new NullText()));
        DataKit.Is(string.Empty, Write(new NullText(), new ReportFormat { Decimals = 2 }, German));
        DataKit.Is(string.Empty, ValueFormatter.Key(new NullText()));
        DataKit.Is(string.Empty, DataText.Of(new NullText()));

        // The same for a value that the invariant culture formats, and whose formatting gives null.
        DataKit.Is(string.Empty, Write(new NullFormat()));
        DataKit.Is(string.Empty, Write(new NullFormat(), new ReportFormat { Decimals = 2 }, German));
        DataKit.Is(string.Empty, ValueFormatter.Key(new NullFormat()));
        DataKit.Is(string.Empty, DataText.Of(new NullFormat()));
        DataKit.Is(string.Empty, CellValue.Of(new NullFormat()).Text);
    }

    private sealed class NullFormat : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) => null!;
    }

    private sealed class NullText
    {
        public override string? ToString() => null;
    }

    // ---- the key of an image -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_key_of_an_image_is_the_value_written_with_no_format_and_in_the_invariant_culture()
    {
        DataKit.Is("12", ValueFormatter.Key(12));
        DataKit.Is("1234567.5", ValueFormatter.Key(1234567.5));
        DataKit.Is("100000000000000000000", ValueFormatter.Key(1e20));
        DataKit.Is("0", ValueFormatter.Key(-0.0));
        DataKit.Is("1.5", ValueFormatter.Key(1.50m));
        DataKit.Is(" a b ", ValueFormatter.Key(" a b "));
        DataKit.Is("True", ValueFormatter.Key(true));
        DataKit.Is("12/03/2026", ValueFormatter.Key(new DateTime(2026, 12, 3, 23, 59, 0)));
        DataKit.Is("12/03/2026", ValueFormatter.Key(new DateTimeOffset(2026, 12, 3, 1, 30, 0, TimeSpan.FromHours(3))));
        DataKit.Is("12/03/2026", ValueFormatter.Key(new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-8))));
        DataKit.Is("12/03/2026", ValueFormatter.Key(new DateOnly(2026, 12, 3)));
        DataKit.Is("1E+300", ValueFormatter.Key(1e300));
        DataKit.Is("NaN", ValueFormatter.Key(double.NaN));
    }
}
