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

    [Fact]
    public void Linear_work_passes_and_its_results_are_returned()
    {
        var result = LinearTime.AssertLinear("linear", 40_000_000, Items, Linear);

        Assert.Equal(0, result.Small);
        Assert.Equal(0, result.Large);
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    // A test that passes says nothing about how near to the limit its ratio was. The variable that names a file makes the measurements
    // be written to it (the work, the size, the ratio, the two times and the runtime, separated by tabs), and nothing is written when it is not set.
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
            Assert.Equal(6, fields.Length);
            Assert.Equal(["written", "400000"], fields[..2]);

            // Written to two decimal places: the number that is read is at most half of the last place away.
            static void AssertWritten(double expected, string written) =>
                Assert.InRange(double.Parse(written, CultureInfo.InvariantCulture), expected - 0.0051, expected + 0.0051);
            AssertWritten(result.Ratio, fields[2]);
            AssertWritten(result.SmallTime.TotalMilliseconds, fields[3]);
            AssertWritten(result.LargeTime.TotalMilliseconds, fields[4]);
            Assert.Equal(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, fields[5]);
            Assert.StartsWith("written again\t100000\t", lines[1]);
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
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("quadratic", 30_000, Items, Quadratic));

        Assert.Contains("quadratic: 30000 took", failure.Message);
        Assert.Contains("the ratio is", failure.Message);
    }

    [Fact]
    public void Work_that_does_not_end_fails_after_the_hang_limit()
    {
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear(
            "endless",
            1_000,
            Items,
            items =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(5));
                return items.Length;
            },
            hangLimit: TimeSpan.FromMilliseconds(200)));

        Assert.Contains("was not finished after 0.2 s", failure.Message);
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

        var result = LinearTime.AssertLinear("disturbed once", 10_000, size => size, work);

        Assert.Equal(7, largeCalls());
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    [Fact]
    public void A_ratio_that_is_too_high_in_both_measurements_is_a_failure()
    {
        // The warm up call (the first) is left alone, so that the test does not wait for it.
        var (work, largeCalls) = Sleeper(10_000, call => call >= 2);

        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("disturbed always", 10_000, size => size, work));

        Assert.Equal(7, largeCalls());
        Assert.Contains("disturbed always: 10000 took", failure.Message);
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
