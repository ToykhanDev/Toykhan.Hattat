using Toykhan.Hattat.Reports;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class ReportUnitsTests
{
    private const long Limit = 4_000_000_000_000_000;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(1_000)]
    [InlineData(-123_457)]
    [InlineData(18_000_000)]
    public void Units_round_trip_sixty_fourths_of_a_point(int sixtyFourths)
    {
        var length = Length.Pt(sixtyFourths / 64.0);

        var units = ReportUnits.Of(length);

        Assert.Equal(sixtyFourths * 1_024L, units);
        Assert.Equal(length, ReportUnits.ToLength(units));
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(-1L)]
    [InlineData(18_577L)]
    [InlineData(3_999_999_999_999_999L)]
    [InlineData(-3_999_999_999_999_999L)]
    public void A_number_of_units_is_a_length_that_gives_the_same_number_back(long units)
    {
        Assert.Equal(units, ReportUnits.Of(ReportUnits.ToLength(units)));
    }

    [Fact]
    public void A_number_of_units_that_a_double_holds_is_the_exact_length_of_it()
    {
        Assert.Equal(9_007_199_254_740_991.0 / 65_536, ReportUnits.ToLength(9_007_199_254_740_991).Points);
        Assert.Equal(9_007_199_254_740_991.0, ReportUnits.ToLength(9_007_199_254_740_991).Points * 65_536);
    }

    [Fact]
    public void A_unit_is_one_sixty_five_thousandth_and_five_hundred_thirty_sixth_of_a_point()
    {
        Assert.Equal(65_536L, ReportUnits.PerPoint);
        Assert.Equal(65_536L, ReportUnits.Of(Length.Pt(1)));
        Assert.Equal(Length.Pt(0.5), ReportUnits.ToLength(32_768));
    }

    [Theory]
    [InlineData(1.5, 1)]
    [InlineData(1.999999, 1)]
    [InlineData(2.0, 2)]
    [InlineData(0.9, 0)]
    [InlineData(-0.5, -1)]
    [InlineData(-1.0, -1)]
    [InlineData(-1.0000001, -2)]
    public void A_length_is_rounded_down_to_whole_units(double unitsAsDouble, long expected)
    {
        Assert.Equal(expected, ReportUnits.Of(Length.Pt(unitsAsDouble / 65_536)));
    }

    [Fact]
    public void A_length_that_is_not_a_whole_number_of_units_is_rounded_down_and_not_to_the_nearest()
    {
        // 0.1 pt is 6,553.6 units.
        Assert.Equal(6_553L, ReportUnits.Of(Length.Pt(0.1)));
        Assert.Equal(-6_554L, ReportUnits.Of(Length.Pt(-0.1)));
    }

    [Fact]
    public void The_margins_are_a_tenth_and_a_twentieth_of_a_millimetre_in_whole_units()
    {
        Assert.Equal(18_577L, ReportUnits.FitTolerance);
        Assert.Equal(9_289L, ReportUnits.OrderTolerance);

        // 0.1 mm is 18,577.13 units, and 0.05 mm is 9,288.57 units.
        Assert.Equal(ReportUnits.FitTolerance, ReportUnits.Of(Length.Mm(0.1)));
        Assert.Equal(ReportUnits.OrderTolerance, (long)Math.Round(Length.Mm(0.05).Points * ReportUnits.PerPoint));
        Assert.InRange(Length.Mm(0.1).Points * ReportUnits.PerPoint, 18_577.0, 18_578.0);
        Assert.InRange(Length.Mm(0.05).Points * ReportUnits.PerPoint, 9_288.0, 9_289.0);
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(double.MaxValue)]
    [InlineData(1e14)]
    public void A_length_beyond_the_limit_is_the_limit(double points)
    {
        Assert.Equal(Limit, ReportUnits.Of(Length.Pt(points)));
        Assert.Equal(-Limit, ReportUnits.Of(Length.Pt(-points)));
    }

    [Fact]
    public void The_limit_is_a_number_of_units_that_a_length_holds_without_a_loss()
    {
        Assert.Equal(Limit, ReportUnits.Of(ReportUnits.ToLength(Limit)));
        Assert.Equal(-Limit, ReportUnits.Of(ReportUnits.ToLength(-Limit)));
        Assert.Equal(Limit - 1, ReportUnits.Of(ReportUnits.ToLength(Limit - 1)));
    }

    [Fact]
    public void Thousands_of_lengths_at_the_limit_do_not_overflow_when_they_are_added()
    {
        long sum = 0;
        for (var i = 0; i < 2_000; i++)
        {
            sum += ReportUnits.Of(Length.Pt(1e300));
        }

        Assert.True(sum > 0);
        Assert.True(ReportUnits.Fits(sum, sum));
    }

    [Theory]
    [InlineData(0L, 0L, true)]
    [InlineData(1_000L, 1_000L, true)]
    [InlineData(1_000L, 2_000L, true)]
    [InlineData(1_000L + 18_577L, 1_000L, true)]
    [InlineData(1_000L + 18_578L, 1_000L, false)]
    [InlineData(18_577L, 0L, true)]
    [InlineData(18_578L, 0L, false)]
    [InlineData(0L, -18_577L, true)]
    [InlineData(0L, -18_578L, false)]
    [InlineData(-5L, -5L, true)]
    public void A_part_fits_when_it_passes_the_place_by_a_tenth_of_a_millimetre_or_less(long needed, long available, bool expected)
    {
        Assert.Equal(expected, ReportUnits.Fits(needed, available));
    }

    [Theory]
    [InlineData(0L, 0L, true)]
    [InlineData(500L, 1_000L, true)]
    [InlineData(1_000L, 1_000L, true)]
    [InlineData(1_000L + 9_289L, 1_000L, true)]
    [InlineData(1_000L + 9_290L, 1_000L, false)]
    [InlineData(-1_000L, -1_000L - 9_289L, true)]
    [InlineData(-1_000L, -1_000L - 9_290L, false)]
    public void An_element_is_above_another_when_it_passes_its_top_edge_by_a_twentieth_of_a_millimetre_or_less(long bottom, long top, bool expected)
    {
        Assert.Equal(expected, ReportUnits.IsAbove(bottom, top));
    }

    [Fact]
    public void Sections_that_add_up_to_the_body_of_a_page_fit_in_it_whatever_the_rounding_has_done()
    {
        // A body of 257 mm is the content of A4 less two bands of 10 mm. It is made in three roundings, and the whole form of 257 mm is made in one.
        var available = ReportUnits.Of(Length.Mm(297)) - ReportUnits.Of(Length.Mm(10)) - ReportUnits.Of(Length.Mm(10))
            - ReportUnits.Of(Length.Mm(10)) - ReportUnits.Of(Length.Mm(10));
        var needed = ReportUnits.Of(Length.Mm(257));

        Assert.True(Math.Abs(needed - available) <= 5);
        Assert.True(ReportUnits.Fits(needed, available));
        Assert.True(ReportUnits.Fits(available, needed));
    }

    [Fact]
    public void Parts_that_add_up_to_a_length_fit_in_it_and_are_at_most_a_unit_for_each_part_short_of_it()
    {
        foreach (var tenths in new[] { 1, 2, 5, 10, 277, 554, 1_385, 2_770 })
        {
            var count = 2_770 / tenths;
            var part = ReportUnits.Of(Length.Mm(tenths / 10.0));
            var sum = part * count;
            var whole = ReportUnits.Of(Length.Mm(277));

            Assert.True(ReportUnits.Fits(sum, whole));
            Assert.True(Math.Abs(sum - whole) <= count + 1, $"{count} parts of {tenths} tenths");
        }
    }
}
