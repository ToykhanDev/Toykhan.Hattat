using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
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
    // garbage collector that are not in the times, the collections and the megabytes allocated, separated by tabs), and nothing is
    // written when it is not set.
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
            Assert.Equal(12, fields.Length);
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
    private static (Func<int, int> Work, Func<int> LargeCalls) Sleeper(int largeSize, Func<int, bool> disturbed)
    {
        var largeCalls = 0;
        return (
            size =>
            {
                var extra = 0;
                if (size == largeSize)
                {
                    extra = disturbed(Interlocked.Increment(ref largeCalls)) ? 800 : 0;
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
        // The warm up call (the first) is left alone, so that the test does not wait for it.
        var (work, largeCalls) = Sleeper(10_000, call => call >= 2);

        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("test of the helper: disturbed always", 10_000, size => size, work));

        Assert.Equal(7, largeCalls());
        Assert.Contains("test of the helper: disturbed always: 10000 took", failure.Message, StringComparison.Ordinal);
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
            Assert.Equal(12, fields.Length);
            OrdinalAssert.Equal(["constant written", "100000"], fields[..2]);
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
