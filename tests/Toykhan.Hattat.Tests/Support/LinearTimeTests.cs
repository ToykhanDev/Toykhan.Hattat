using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="LinearTime"/> tells linear work from quadratic work and from work that does not end, so that the
/// tests built on it can fail.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class LinearTimeTests
{
    // Work that touches every item once.
    private static long Linear(int[] items)
    {
        long sum = 0;
        foreach (var item in items)
        {
            sum += item;
        }

        return sum;
    }

    // Work that compares every item with every other.
    private static long Quadratic(int[] items)
    {
        long equal = 0;
        for (var i = 0; i < items.Length; i++)
        {
            for (var j = 0; j < items.Length; j++)
            {
                equal += items[i] == items[j] ? 1 : 0;
            }
        }

        return equal;
    }

    private static int[] Items(int size) => new int[size];

    // A pool that has no thread to spare would leave a run queued until its limit is over, and the test would say that it did not end.
    [Fact]
    public void The_runs_do_not_wait_for_a_thread_of_the_pool()
    {
        var onPool = false;

        LinearTime.Measure(1_000, Items, _ => onPool |= Thread.CurrentThread.IsThreadPoolThread);

        Assert.False(onPool);
    }

    [Fact]
    public void Linear_work_passes_and_its_results_are_returned()
    {
        var result = LinearTime.AssertLinear("test of the helper: linear", 40_000_000, Items, Linear);

        Assert.Equal(0, result.Small);
        Assert.Equal(0, result.Large);
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    // A test that passes says nothing about how near to the limit its ratio was. The variable that names a file makes the measurements
    // be written to it (the work, the size, the ratio, the two times, the runtime, and for the small and the large input the pauses of the
    // garbage collector that are not in the times, the collections and the megabytes allocated, and the ratios of all the measurements,
    // separated by tabs), and nothing is written when it is not set.
    [Fact]
    public void A_measurement_is_written_to_the_file_that_the_variable_names_and_to_none_when_it_is_not_set()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-linear-time-{Guid.NewGuid():N}.log");
        var before = Environment.GetEnvironmentVariable(LinearTime.LogVariable);
        try
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, null);
            LinearTime.AssertLinear("not written", 100_000, Items, Linear);
            Assert.False(File.Exists(path));

            Environment.SetEnvironmentVariable(LinearTime.LogVariable, path);
            var result = LinearTime.AssertLinear("written", 400_000, Items, Linear);
            LinearTime.AssertLinear("written again", 100_000, Items, Linear);

            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            var fields = lines[0].Split('\t');
            Assert.Equal(13, fields.Length);
            OrdinalAssert.Equal(["written", "400000"], fields[..2]);

            // Written to two decimal places: the number that is read is at most half of the last place away.
            static void AssertWritten(double expected, string written) =>
                Assert.InRange(double.Parse(written, CultureInfo.InvariantCulture), expected - 0.0051, expected + 0.0051);
            AssertWritten(result.Ratio, fields[2]);
            AssertWritten(result.SmallTime.TotalMilliseconds, fields[3]);
            AssertWritten(result.LargeTime.TotalMilliseconds, fields[4]);
            Assert.Equal(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, fields[5]);
            AssertWritten(result.SmallPause.TotalMilliseconds, fields[6]);
            AssertWritten(result.LargePause.TotalMilliseconds, fields[7]);
            Assert.Equal(result.SmallRun.Collections.ToString(CultureInfo.InvariantCulture), fields[8]);
            Assert.Equal(result.LargeRun.Collections.ToString(CultureInfo.InvariantCulture), fields[9]);
            Assert.InRange(double.Parse(fields[10], CultureInfo.InvariantCulture), (result.SmallRun.Allocated / 1048576.0) - 0.051, (result.SmallRun.Allocated / 1048576.0) + 0.051);
            Assert.InRange(double.Parse(fields[11], CultureInfo.InvariantCulture), (result.LargeRun.Allocated / 1048576.0) - 0.051, (result.LargeRun.Allocated / 1048576.0) + 0.051);
            // One measurement, one ratio: the same number as the third field, with no separator.
            Assert.Single(result.RoundRatios);
            AssertWritten(result.Ratio, fields[12]);
            Assert.StartsWith("written again\t100000\t", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, before);
            File.Delete(path);
        }
    }

    [Fact]
    public void Quadratic_work_fails_with_the_ratio_in_the_message()
    {
        // 3 000 items are 9 million comparisons in pairs (about 10 ms here), 30 000 take 100 times as long (about 1 s). The
        // large input alone decides the outcome: even on a core three times as fast as this one it takes some 300 ms, which
        // is 60 times the noise floor of 5 ms (the small time is held up to that floor) and more than twice the limit of
        // 25 times the floor, so the test does not depend on where the small time falls.
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("test of the helper: quadratic", 30_000, Items, Quadratic));

        Assert.Contains("test of the helper: quadratic: 30000 took", failure.Message, StringComparison.Ordinal);
        Assert.Contains("the ratio is", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Work_that_does_not_end_fails_after_the_hang_limit()
    {
        var failure = Assert.Throws<FailException>(() => LinearTime.AssertLinear(
            "endless",
            1_000,
            Items,
            items =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(5));
                return items.Length;
            },
            hangLimit: TimeSpan.FromMilliseconds(200),
            dumps: new HangDumps(null, DumpKind.Normal, TimeSpan.FromSeconds(1))));

        Assert.Contains("was not finished after 0.2 s", failure.Message, StringComparison.Ordinal);
        // A test that fails a call on purpose must not take the dump of the process, which is the one of a real hang.
        Assert.Contains("No dump was taken", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_exception_of_the_work_reaches_the_test_as_it_is()
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => LinearTime.AssertLinear<int[], int>(
            "throwing", 1_000, Items, _ => throw new InvalidOperationException("from the work")));

        Assert.Equal("from the work", thrown.Message);
    }

    // Work whose cost is its input divided by 100 in milliseconds, which is linear and does not depend on how fast the
    // machine is; the calls on the large input are counted, and the ones in <paramref name="disturbed"/> take 800 ms longer,
    // as if another thread of the process or a collection of the whole process had run in the middle of them.
    // The time is spent by spinning on the clock and not by Thread.Sleep: a sleep of 10 ms lasts much longer than that on
    // macOS and on Windows (a tick of 15.6 ms), which inflated the small runs and made the designed ratio fall below the limit.
    private static (Func<int, int> Work, Func<int> LargeCalls) Sleeper(int largeSize, Func<int, bool> disturbed) =>
        SlowedSleeper(largeSize, call => disturbed(call) ? 800 : 0);

    // Like Sleeper, for any time on top: the call on the large input of the number given (1 is the warm up) takes that many milliseconds longer.
    private static (Func<int, int> Work, Func<int> LargeCalls) SlowedSleeper(int largeSize, Func<int, int> extraMilliseconds)
    {
        var largeCalls = 0;
        return (
            size =>
            {
                var extra = 0;
                if (size == largeSize)
                {
                    extra = extraMilliseconds(Interlocked.Increment(ref largeCalls));
                }

                var target = TimeSpan.FromMilliseconds(size / 100 + extra);
                var start = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(start) < target)
                {
                    Thread.SpinWait(50);
                }

                return size;
            },
            () => Volatile.Read(ref largeCalls));
    }

    [Fact]
    public void A_disturbance_of_the_large_runs_that_does_not_come_back_is_not_a_failure()
    {
        // Calls 2 to 4 of the large input are the three that are measured first (the first call is the warm up): all three
        // are held up (900 ms against 10 ms for the small input), so the first ratio is about 90. The measurement is made once more, and that one is undisturbed.
        var (work, largeCalls) = Sleeper(10_000, call => call is >= 2 and <= 4);

        var result = LinearTime.AssertLinear("test of the helper: disturbed once", 10_000, size => size, work);

        Assert.Equal(7, largeCalls());
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    [Fact]
    public void A_ratio_that_is_too_high_in_both_measurements_is_a_failure()
    {
        // A ratio of about 90 is more than twice the limit, so that there is no third measurement.
        // The warm up call (the first) is left alone, so that the test does not wait for it.
        var (work, largeCalls) = Sleeper(10_000, call => call >= 2);

        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("test of the helper: disturbed always", 10_000, size => size, work));

        Assert.Equal(7, largeCalls());
        Assert.Contains("test of the helper: disturbed always: 10000 took", failure.Message, StringComparison.Ordinal);
    }

    // ---- a ratio that is a little too high ----------------------------------------------------------------------------------------------

    // A machine can hold up the large runs of several measurements in a row (see the remarks of LinearTime), with a ratio that is above the limit
    // but not far above it: 400 ms against 10 ms here, about 40, which is above the 25 that is allowed and below twice that. The small time may be
    // longer by half, and the large one by a fifth, and the ratio is still between the two. Each measurement has three runs of the large input
    // and the first call is the warm up, so the calls 2 to 10 are those of the first three measurements.
    [Fact]
    public void A_ratio_that_is_a_little_too_high_in_the_first_measurements_and_then_falls_is_not_a_failure()
    {
        var (work, largeCalls) = SlowedSleeper(10_000, call => call is >= 2 and <= 10 ? 300 : 0);

        var result = LinearTime.AssertLinear("test of the helper: a little too high, then not", 10_000, size => size, work);

        Assert.Equal(1 + 12, largeCalls());
        Assert.Equal(4, result.RoundRatios.Count);
        Assert.All(result.RoundRatios.Take(3), ratio => Assert.True(ratio > LinearTime.MaxRatio, $"The ratio was {ratio:F1}."));
        Assert.Equal(result.RoundRatios[3], result.Ratio);
        Assert.Equal(result.RoundRatios.Min(), result.Ratio);
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    [Fact]
    public void A_ratio_that_stays_a_little_too_high_is_a_failure_after_the_last_measurement()
    {
        var (work, largeCalls) = SlowedSleeper(10_000, call => call >= 2 ? 300 : 0);

        var failure = Assert.Throws<TrueException>(
            () => LinearTime.AssertLinear("test of the helper: always a little too high", 10_000, size => size, work));

        Assert.Equal(1 + 18, largeCalls());
        Assert.Contains("the ratio is", failure.Message, StringComparison.Ordinal);
        Assert.Matches(@"the lowest of 6 measurements \(\d+\.\d\d(, \d+\.\d\d){5}\)", failure.Message);
        Assert.Contains("at most 25 is allowed", failure.Message, StringComparison.Ordinal);
    }

    // The lowest ratio is the one that is looked at after the second measurement, and a later measurement that is far above the limit (about 70
    // here, in the second and the third) does not end the measuring.
    [Fact]
    public void A_measurement_far_above_the_limit_after_a_closer_one_does_not_end_the_measuring()
    {
        // About 40 in the first measurement (the calls 2 to 4), about 70 in the second and in the third (5 to 10), and 10 in the fourth.
        var (work, largeCalls) = SlowedSleeper(10_000, call => call switch
        {
            >= 2 and <= 4 => 300,
            >= 5 and <= 10 => 600,
            _ => 0,
        });

        var result = LinearTime.AssertLinear("test of the helper: far above later", 10_000, size => size, work);

        Assert.Equal(1 + 12, largeCalls());
        Assert.Equal(4, result.RoundRatios.Count);
        Assert.True(result.RoundRatios[1] > 2 * LinearTime.MaxRatio, $"The ratio was {result.RoundRatios[1]:F1}.");
        Assert.True(result.RoundRatios[2] > 2 * LinearTime.MaxRatio, $"The ratio was {result.RoundRatios[2]:F1}.");
        Assert.Equal(result.RoundRatios[3], result.Ratio);
    }

    // The rule by itself, on both sides of each of its edges. The measurements above cannot hold the edge of "far above" closely, as a ratio that is
    // near it would depend on how busy the machine is. The numbers are written out, so that a change of a constant is seen here.
    // The seconds are those since the first measurement began: after three minutes no further measurement is started, but for the second one.
    [Theory]
    [InlineData(25.0, 25, 1, 0, false)]
    [InlineData(25.01, 25, 1, 0, true)]
    [InlineData(1000.0, 25, 1, 0, true)]
    [InlineData(50.0, 25, 2, 0, true)]
    [InlineData(50.01, 25, 2, 0, false)]
    [InlineData(5.0, 5, 2, 0, false)]
    [InlineData(10.0, 5, 2, 0, true)]
    [InlineData(10.01, 5, 2, 0, false)]
    [InlineData(26.0, 25, 5, 0, true)]
    [InlineData(26.0, 25, 6, 0, false)]
    [InlineData(26.0, 25, 2, 179.99, true)]
    [InlineData(26.0, 25, 2, 180, true)]
    [InlineData(26.0, 25, 2, 180.01, false)]
    [InlineData(26.0, 25, 5, 180.01, false)]
    [InlineData(26.0, 25, 1, 3600, true)]
    [InlineData(1000.0, 25, 1, 3600, true)]
    [InlineData(25.0, 25, 1, 3600, false)]
    public void A_ratio_is_measured_again_up_to_twice_its_limit_and_six_measurements(
        double lowestRatio, double maxRatio, int measurements, double seconds, bool again)
    {
        Assert.Equal(again, LinearTime.MeasuresAgain(lowestRatio, maxRatio, measurements, TimeSpan.FromSeconds(seconds)));
    }

    // With no time for further measurements only the second one is made, which is made however long the first one took, and it is not cut
    // short: all its three runs of the large input are there.
    [Fact]
    public void A_ratio_that_stays_a_little_too_high_is_measured_only_twice_when_there_is_no_time_for_more()
    {
        var (work, largeCalls) = SlowedSleeper(10_000, call => call >= 2 ? 300 : 0);

        var result = LinearTime.Measure(1_000, 10_000, LinearTime.MaxRatio, size => size, work, roundsTime: TimeSpan.Zero);

        Assert.Equal(1 + 6, largeCalls());
        Assert.Equal(2, result.RoundRatios.Count);
        Assert.True(result.Ratio > LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    // The time is counted from the first measurement on, not from the start of the call and not for each measurement by itself. A measurement
    // takes at least 1.2 s here (three runs of 400 ms) and the time is 4.5 s, so that there are two to four of them: a machine that stalls makes
    // fewer of them, and then the checks on the times of the calls still hold. None of them needs a margin, as each pair of times lies outside or
    // inside the time that the rule looks at. Counted from the start of the call, whose warm up takes 5 s here, there would be two measurements
    // that end long before the 4.5 s are over; counted for each measurement by itself, there would be six.
    [Fact]
    public void The_time_for_further_measurements_is_counted_from_the_first_measurement_on()
    {
        var time = TimeSpan.FromSeconds(4.5);
        var (sleeper, _) = SlowedSleeper(10_000, call => call == 1 ? 5_000 : 300);
        var calls = new List<(int Size, long Began, long Ended)>();
        int Work(int size)
        {
            var began = Stopwatch.GetTimestamp();
            var result = sleeper(size);
            calls.Add((size, began, Stopwatch.GetTimestamp()));
            return result;
        }

        var result = LinearTime.Measure(1_000, 10_000, LinearTime.MaxRatio, size => size, Work, roundsTime: time);
        var returned = Stopwatch.GetTimestamp();

        var rounds = result.RoundRatios.Count;
        Assert.InRange(rounds, 2, 4);

        // The first call on the large input is the warm up, and the six calls of each measurement come after it.
        var warmUp = calls.FindIndex(call => call.Size == 10_000);
        Assert.Equal(warmUp + 1 + (6 * rounds), calls.Count);

        // The measuring ended because the time was over: more than that passed from the end of the warm up, which is before the first measurement began.
        var whole = Stopwatch.GetElapsedTime(calls[warmUp].Ended, returned);
        Assert.True(whole > time, $"The measuring ended after {whole.TotalSeconds:F1} s.");

        // The last measurement was started within the time: the one before it, seen from the first call of the first one, was over by then.
        var beforeLast = Stopwatch.GetElapsedTime(calls[warmUp + 1].Began, calls[^7].Ended);
        Assert.True(rounds == 2 || beforeLast <= time, $"A measurement was started after {beforeLast.TotalSeconds:F1} s.");
    }

    // ---- work that does not depend on the size of its input -----------------------------------------------------------------------------

    // Work that takes the time that the function gives for the size of its input, by spinning on the clock (see Sleeper for why not Thread.Sleep).
    private static Func<int, int> Spinning(Func<int, TimeSpan> cost) => size =>
    {
        SpinFor(cost(size));
        return size;
    };

    [Fact]
    public void Work_that_does_not_depend_on_the_size_of_its_input_passes_a_constant_measurement_and_its_results_are_returned()
    {
        var result = LinearTime.AssertConstant("test of the helper: constant", 1_000, 100_000, size => size, Spinning(_ => TimeSpan.FromMilliseconds(10)));

        Assert.Equal((1_000, 100_000), (result.Small, result.Large));
        Assert.True(result.Ratio <= LinearTime.MaxConstantRatio, $"The ratio was {result.Ratio:F1}.");
    }

    [Fact]
    public void Work_that_goes_through_its_input_fails_a_constant_measurement_with_the_ratio_in_the_message()
    {
        // The work takes a millisecond for each thousand items: 1 ms for the small input and 100 ms for the large one, which is 20 times the noise floor of 5 ms (the small time is held up to
        // that floor) and four times the limit of 5, so that the outcome does not depend on where the small time falls, nor on a core that is a few times faster than this one.
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertConstant(
            "test of the helper: through the input", 1_000, 100_000, size => size, Spinning(size => TimeSpan.FromMilliseconds(size / 1_000))));

        Assert.Contains("test of the helper: through the input: 100000 took", failure.Message, StringComparison.Ordinal);
        Assert.Contains("the ratio is", failure.Message, StringComparison.Ordinal);
        Assert.Contains("so the work depends on the size of its input", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_constant_measurement_is_made_again_if_the_ratio_is_above_its_limit_and_below_that_of_linear_work()
    {
        // The work takes 10 ms; the calls 2 to 4 on the large input (the three that are measured first: the first call is the warm up) take 100 ms longer. The ratio of the first measurement is
        // 11: above the 5 that a constant measurement allows and below the 25 that is allowed for linear work, so that it is the limit of the measurement that decides whether it is made again.
        var largeCalls = 0;
        int Work(int size)
        {
            var extra = TimeSpan.Zero;
            if (size == 100_000)
            {
                extra = Interlocked.Increment(ref largeCalls) is >= 2 and <= 4 ? TimeSpan.FromMilliseconds(100) : TimeSpan.Zero;
            }

            SpinFor(TimeSpan.FromMilliseconds(10) + extra);
            return size;
        }

        var result = LinearTime.AssertConstant("test of the helper: constant, disturbed once", 1_000, 100_000, size => size, Work);

        Assert.Equal(7, Volatile.Read(ref largeCalls));
        Assert.True(result.Ratio <= LinearTime.MaxConstantRatio, $"The ratio was {result.Ratio:F1}.");
    }

    // Constant work of 20 ms (1,000 and 100,000 items), for which the call on the large input of the number given (1 is the warm up) takes that
    // many milliseconds longer.
    private static (Func<int, int> Work, Func<int> LargeCalls) SlowedConstant(Func<int, int> extraMilliseconds)
    {
        var largeCalls = 0;
        return (
            size =>
            {
                var extra = size == 100_000 ? extraMilliseconds(Interlocked.Increment(ref largeCalls)) : 0;
                SpinFor(TimeSpan.FromMilliseconds(20 + extra));
                return size;
            },
            () => Volatile.Read(ref largeCalls));
    }

    [Fact]
    public void A_constant_ratio_that_stays_a_little_too_high_is_a_failure_after_the_last_measurement()
    {
        // 160 ms against 20 ms, about 8: above the 5 of a constant measurement and below twice that.
        var (work, largeCalls) = SlowedConstant(call => call >= 2 ? 140 : 0);

        var failure = Assert.Throws<TrueException>(
            () => LinearTime.AssertConstant("test of the helper: constant, always a little too high", 1_000, 100_000, size => size, work));

        Assert.Equal(1 + 18, largeCalls());
        Assert.Matches(@"the lowest of 6 measurements \(\d+\.\d\d(, \d+\.\d\d){5}\)", failure.Message);
        Assert.Contains("at most 5 is allowed", failure.Message, StringComparison.Ordinal);
        Assert.Contains("so the work depends on the size of its input", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_constant_ratio_that_is_a_little_too_high_twice_and_then_falls_is_not_a_failure()
    {
        var (work, largeCalls) = SlowedConstant(call => call is >= 2 and <= 7 ? 140 : 0);

        var result = LinearTime.AssertConstant("test of the helper: constant, a little too high twice", 1_000, 100_000, size => size, work);

        Assert.Equal(1 + 9, largeCalls());
        Assert.Equal(3, result.RoundRatios.Count);
        Assert.Equal(result.RoundRatios[2], result.Ratio);
        Assert.True(result.Ratio <= LinearTime.MaxConstantRatio, $"The ratio was {result.Ratio:F1}.");
    }

    // What is far above the limit is judged against the limit of the measurement: 300 ms against 20 ms, about 15, is more than twice the 5 of a
    // constant measurement and well below twice the 25 of linear work. The second measurement is slower still (500 ms, about 25), and the ratio
    // that is reported is the lower of the two, not the last. The message is written with a point whatever the culture of the thread is.
    [Fact]
    public void A_constant_ratio_that_is_far_above_its_limit_is_not_measured_a_third_time()
    {
        var (work, largeCalls) = SlowedConstant(call => call switch
        {
            1 => 0,
            <= 4 => 280,
            _ => 480,
        });

        var failure = WithDecimalComma(() => Assert.Throws<TrueException>(
            () => LinearTime.AssertConstant("test of the helper: constant, far above", 1_000, 100_000, size => size, work)));

        Assert.Equal(1 + 6, largeCalls());
        var written = Regex.Match(failure.Message, @"the ratio is (\d+\.\d), the lowest of 2 measurements \((\d+\.\d\d), (\d+\.\d\d)\)");
        Assert.True(written.Success, failure.Message);
        double Number(int group) => double.Parse(written.Groups[group].Value, CultureInfo.InvariantCulture);
        Assert.True(Number(3) > Number(2), failure.Message);
        Assert.InRange(Number(1), Number(2) - 0.051, Number(2) + 0.051);
    }

    [Fact]
    public void A_measurement_that_is_made_several_times_writes_all_its_ratios_to_the_log_in_their_order()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-linear-time-{Guid.NewGuid():N}.log");
        var before = Environment.GetEnvironmentVariable(LinearTime.LogVariable);
        try
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, path);
            var (work, _) = SlowedConstant(call => call is >= 2 and <= 7 ? 140 : 0);

            var result = WithDecimalComma(() => LinearTime.AssertConstant("several written", 1_000, 100_000, size => size, work));

            var fields = Assert.Single(File.ReadAllLines(path)).Split('\t');
            Assert.Equal(13, fields.Length);
            var written = fields[12].Split(';');
            Assert.Equal(3, written.Length);
            Assert.Equal(3, result.RoundRatios.Count);
            for (var i = 0; i < written.Length; i++)
            {
                Assert.Matches(@"^\d+\.\d\d$", written[i]);
                var ratio = result.RoundRatios[i];
                Assert.InRange(double.Parse(written[i], CultureInfo.InvariantCulture), ratio - 0.0051, ratio + 0.0051);
            }

            OrdinalAssert.Equal([written[2]], [fields[2]]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, before);
            File.Delete(path);
        }
    }

    // Runs the function in a culture that writes numbers with a decimal comma.
    private static T WithDecimalComma<T>(Func<T> function)
    {
        var before = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        try
        {
            CultureInfo.CurrentCulture = comma;
            return function();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-1, 100)]
    [InlineData(100, 100)]
    [InlineData(100, 50)]
    public void The_sizes_of_a_constant_measurement_are_above_zero_and_the_second_is_above_the_first(int small, int large)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LinearTime.AssertConstant("sizes", small, large, size => size, size => size));
    }

    [Fact]
    public void A_constant_measurement_is_written_to_the_log_with_the_size_of_the_large_input()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-linear-time-{Guid.NewGuid():N}.log");
        var before = Environment.GetEnvironmentVariable(LinearTime.LogVariable);
        try
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, path);
            LinearTime.AssertConstant("constant written", 1_000, 100_000, size => size, Spinning(_ => TimeSpan.FromMilliseconds(5)));

            var line = Assert.Single(File.ReadAllLines(path));
            var fields = line.Split('\t');
            Assert.Equal(13, fields.Length);
            OrdinalAssert.Equal(["constant written", "100000"], fields[..2]);
            OrdinalAssert.Equal([fields[2]], [fields[12]]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LinearTime.LogVariable, before);
            File.Delete(path);
        }
    }

    // ---- the pauses of the garbage collector --------------------------------------------------------------------------------------------

    // Spins on the clock for the time given, for the reason that Sleeper does.
    private static void SpinFor(TimeSpan time)
    {
        var start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start) < time)
        {
            Thread.SpinWait(50);
        }
    }

    // A collection is not made to last as long as a test needs, so the clock of the pauses is a test double here: work whose cost is its input
    // divided by 100 in milliseconds, which is linear, and which on the large input is also held up by 300 ms in every call, that the clock reports
    // as pauses of the collector. A collection of the garbage in the middle of work that keeps what it makes (a layout of text) does that, and the
    // small input, which is over before the next collection is due, does not meet one: without taking the pauses off, the ratio is 40.
    [Fact]
    public void The_pauses_of_the_collector_are_not_counted_in_the_time_of_the_work()
    {
        long pausedTicks = 0;
        TimeSpan TotalPause() => TimeSpan.FromTicks(Interlocked.Read(ref pausedTicks));

        int Work(int size)
        {
            var heldUp = size == 10_000 ? TimeSpan.FromMilliseconds(300) : TimeSpan.Zero;
            SpinFor(TimeSpan.FromMilliseconds(size / 100) + heldUp);
            Interlocked.Add(ref pausedTicks, heldUp.Ticks);
            return size;
        }

        var result = LinearTime.AssertLinear("test of the helper: held up by the collector", 10_000, size => size, Work, totalPause: TotalPause);

        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
        Assert.InRange(result.LargeTime.TotalMilliseconds, 100, 250);
        Assert.InRange(result.LargePause.TotalMilliseconds, 299.9, 300.1);
        Assert.Equal(TimeSpan.Zero, result.SmallPause);
    }

    // The clock reads the whole process, so a pause that began before the clock of a run started and ended in it is counted whole. Taken off
    // the time of the run it would leave less than nothing.
    [Fact]
    public void The_pauses_that_are_taken_off_are_never_more_than_the_run()
    {
        long pausedTicks = 0;

        // A clock that has gone on by 10 s every time that it is read: every run is shorter than the pauses that the clock reports for it.
        TimeSpan TotalPause() => TimeSpan.FromTicks(Interlocked.Add(ref pausedTicks, TimeSpan.FromSeconds(10).Ticks));

        var result = LinearTime.Measure(10_000, size => size, size => { SpinFor(TimeSpan.FromMilliseconds(size / 1_000)); return size; }, totalPause: TotalPause);

        Assert.Equal(TimeSpan.Zero, result.SmallTime);
        Assert.Equal(TimeSpan.Zero, result.LargeTime);
        Assert.True(result.SmallPause > TimeSpan.Zero);
        Assert.True(result.LargePause > TimeSpan.Zero);
        Assert.True(result.SmallPause < TimeSpan.FromSeconds(10), "The pauses of a run are more than the run.");
        Assert.True(result.LargePause < TimeSpan.FromSeconds(10), "The pauses of a run are more than the run.");
    }

    // The clock of the pauses is that of the runtime unless it is given, and a collection that the work forces is a pause that is left out.
    [Fact]
    public void The_pauses_that_the_runtime_reports_are_taken_off_the_time()
    {
        // Five collections of the whole heap on the large input and none on the small one.
        static int Work(int size)
        {
            for (var i = 0; i < size / 2_000; i++)
            {
                GC.Collect();
            }

            return size;
        }

        var before = GC.GetTotalPauseDuration();
        var result = LinearTime.Measure(10_000, size => size, Work);
        var after = GC.GetTotalPauseDuration();

        Assert.True(result.LargePause > TimeSpan.Zero, "No pause was taken off a run that forced five collections.");
        Assert.True(result.LargePause > result.SmallPause);
        Assert.True(result.LargePause <= after - before, "A pause that never happened was taken off.");
    }

    [Fact]
    public void Every_test_class_that_measures_time_runs_apart_from_all_other_tests()
    {
        // A measurement of how time grows is only as good as the quiet around it: the runs of the large input last long
        // enough to take in the threads and the collections of the other tests that run at the same time. So a class that
        // calls AssertLinear or Measure must be in the collection that is not run in parallel with any other.
        var definition = typeof(LinearTimeTests).Assembly.GetTypes()
            .SingleOrDefault(type => type.GetCustomAttributesData().Any(
                data => data.AttributeType == typeof(CollectionDefinitionAttribute) && Equals(data.ConstructorArguments[0].Value, LinearTime.CollectionName)));
        Assert.NotNull(definition);
        var definitionData = definition.GetCustomAttributesData().Single(data => data.AttributeType == typeof(CollectionDefinitionAttribute));
        Assert.Contains(definitionData.NamedArguments, argument => argument.MemberName == nameof(CollectionDefinitionAttribute.DisableParallelization) && Equals(argument.TypedValue.Value, true));

        var callers = typeof(LinearTimeTests).Assembly.GetTypes()
            .Where(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Any(CallsLinearTime))
            .Select(TopLevel)
            .Where(type => type != typeof(LinearTime))
            .Distinct()
            .ToList();

        // The five that there are now: if the search finds none, it is the search that is broken.
        Assert.Contains(typeof(LinearTimeTests), callers);
        Assert.True(callers.Count >= 5, $"Only {callers.Count} classes were found that measure time: {string.Join(", ", callers.Select(type => type.Name))}.");

        var outside = callers
            .Where(type => !type.GetCustomAttributesData().Any(
                data => data.AttributeType == typeof(CollectionAttribute) && Equals(data.ConstructorArguments[0].Value, LinearTime.CollectionName)))
            .Select(type => type.Name)
            .ToList();
        Assert.True(outside.Count == 0, $"These classes measure time and are not in the collection {LinearTime.CollectionName}: {string.Join(", ", outside)}.");
    }

    private static Type TopLevel(Type type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    // Whether the body of the method has a call (or a call of a virtual method) to a method of LinearTime. The tokens of the
    // calls are read from the IL; a byte that looks like a call and does not resolve to a method is skipped.
    private static bool CallsLinearTime(MethodInfo method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return false;
        }

        for (var i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != OpCodes.Call.Value && il[i] != OpCodes.Callvirt.Value)
            {
                continue;
            }

            try
            {
                var callee = method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1), method.DeclaringType?.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null);
                if (callee?.DeclaringType == typeof(LinearTime))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or BadImageFormatException)
            {
            }
        }

        return false;
    }
}
