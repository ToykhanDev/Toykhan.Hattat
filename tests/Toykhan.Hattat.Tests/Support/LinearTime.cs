using System.Diagnostics;
using System.Globalization;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The outcome of <see cref="LinearTime.Measure"/>: what the work returned for the small and for the large input, and the
/// best time of each.
/// </summary>
internal sealed record LinearTimeResult<TResult>(TResult Small, TResult Large, TimeSpan SmallTime, TimeSpan LargeTime)
{
    /// <summary>How many times longer the large input took, the small time held up to <see cref="LinearTime.NoiseFloor"/>.</summary>
    public double Ratio => LargeTime.TotalMilliseconds / Math.Max(SmallTime.TotalMilliseconds, LinearTime.NoiseFloor.TotalMilliseconds);
}

/// <summary>
/// Shows that work grows in step with its input, which a wall clock limit on one input cannot: a shared build machine may
/// be five times slower than the one the limit was chosen on, and a limit loose enough for it would let a quadratic
/// algorithm through. What is measured here is how the time grows. The work is run on an input of size n and on one of
/// size 10n (the inputs are made before the clock starts, and the work has run once beforehand so that compilation is not
/// measured); the best of three runs of each is kept, the runs of the two sizes taking turns, and the time for 10n may be at
/// most <see cref="MaxRatio"/> times the time for n. If the ratio is higher than that, the three runs of each are made once
/// more and the lower of the two ratios counts: only work that is too slow in both fails. The tests that use it are in the
/// collection <see cref="LinearTimeCollection"/>, which runs apart from all other tests. Linear work gives a ratio near 10, quadratic
/// work one near 100. A limit of <see cref="HangLimit"/> on every single run remains, for work that does not end at all.
/// </summary>
/// <remarks>
/// <b>Choosing the size.</b> A small input that takes between the noise floor and some 40 ms leaves the ratio open to a machine that
/// is busy: the best of three runs of so short a time is often a run that was not held up at all, while every run of the large input
/// is. With two cores shared with two busy loops the ratios of work of that kind went from about 10 to between 17 and 24 (the limit
/// is 25), and stayed at 10 to 13 (once 19) where the small input took 50 ms or more. So the size of a test is such that the small input
/// takes less than the noise floor or at least some 40 ms on a development machine, and not in between. Setting the variable
/// <see cref="LogVariable"/> shows the ratios of a run that passes.
/// </remarks>
internal static class LinearTime
{
    /// <summary>
    /// The name of the xUnit collection (see <see cref="LinearTimeCollection"/>) that every test class that measures time
    /// belongs to with <c>[Collection(LinearTime.CollectionName)]</c>.
    /// </summary>
    public const string CollectionName = "Linear time";

    /// <summary>
    /// The name of an environment variable. When it names a file, <see cref="AssertLinear"/> appends one line to it for each
    /// measurement, whether the test passes or not: the work, the size, the ratio, the two times in milliseconds and the runtime,
    /// separated by tabs. A test that passes says nothing about how near to <see cref="MaxRatio"/> its ratio was; this does. It is
    /// not set by default, and nothing is written then.
    /// </summary>
    public const string LogVariable = "HATTAT_LINEAR_TIME_LOG";

    /// <summary>The most that 10 times the input may cost in time. Linear is about 10 (more where the larger input falls out of the caches), quadratic about 100.</summary>
    public const double MaxRatio = 25;

    /// <summary>
    /// A run of the small input that takes less than this counts as taking this long: the timer, the scheduler and the
    /// garbage collector are not exact at that scale, and a ratio of two very small times means nothing.
    /// </summary>
    public static readonly TimeSpan NoiseFloor = TimeSpan.FromMilliseconds(5);

    /// <summary>Ten times what the plan asked of the work on a million characters (2 s): only an endless loop or a very bad algorithm reaches it.</summary>
    public static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan WarmUpTime = TimeSpan.FromMilliseconds(300);

    private const int Runs = 3;
    private const int Factor = 10;

    /// <summary>
    /// Runs <paramref name="work"/> on inputs of the sizes <paramref name="size"/> / 10 and <paramref name="size"/>, both made
    /// by <paramref name="create"/>, and measures both (the measurement is repeated once if the ratio is above
    /// <see cref="MaxRatio"/>). Fails if a single run is not finished within <paramref name="hangLimit"/>
    /// (default <see cref="HangLimit"/>).
    /// </summary>
    public static LinearTimeResult<TResult> Measure<TInput, TResult>(
        int size, Func<int, TInput> create, Func<TInput, TResult> work, TimeSpan? hangLimit = null)
    {
        var limit = hangLimit ?? HangLimit;
        var smallSize = size / Factor;
        var small = create(smallSize);
        var large = create(size);

        // Before the clock starts: the small input is run for a while, so that the runtime has time to replace the code that
        // it compiled first, which is not optimized (it does so in the background, after some 100 ms and 30 calls), and then
        // the large input once, which fills the pools. Without this the first runs of the large input are those of code that
        // is several times slower than what the small input ran on, and the ratio says more about the compiler than about
        // the work.
        Run(input => WarmUp(work, input), small, smallSize, limit, out _);
        Run(work, large, size, limit, out _);

        var measurement = Round(work, small, smallSize, large, size, limit);
        if (measurement.Ratio > MaxRatio)
        {
            // Something other than the work may have held up the large runs: all three at once is what a collection of the
            // whole process or a burst of load on the machine does. Work that really grows too fast does so every time.
            var again = Round(work, small, smallSize, large, size, limit);
            measurement = again.Ratio < measurement.Ratio ? again : measurement;
        }

        return measurement;
    }

    // Three runs of each input, in turn (small, large, small, large, ...), so that a stretch of load on the machine falls on
    // both and not only on the one that lasts longer; the best time of each is kept.
    private static LinearTimeResult<TResult> Round<TInput, TResult>(
        Func<TInput, TResult> work, TInput small, int smallSize, TInput large, int largeSize, TimeSpan limit)
    {
        var smallTime = TimeSpan.MaxValue;
        var largeTime = TimeSpan.MaxValue;
        TResult smallResult = default!;
        TResult largeResult = default!;
        for (var run = 0; run < Runs; run++)
        {
            smallResult = Run(work, small, smallSize, limit, out var smallElapsed);
            smallTime = smallElapsed < smallTime ? smallElapsed : smallTime;
            largeResult = Run(work, large, largeSize, limit, out var largeElapsed);
            largeTime = largeElapsed < largeTime ? largeElapsed : largeTime;
        }

        return new LinearTimeResult<TResult>(smallResult, largeResult, smallTime, largeTime);
    }

    /// <summary>
    /// Like <see cref="Measure"/>, and fails if the time for the large input is more than <see cref="MaxRatio"/> times the
    /// time for the small one. <paramref name="what"/> names the work in the message.
    /// </summary>
    public static LinearTimeResult<TResult> AssertLinear<TInput, TResult>(
        string what, int size, Func<int, TInput> create, Func<TInput, TResult> work, TimeSpan? hangLimit = null)
    {
        var result = Measure(size, create, work, hangLimit);
        Log(what, size, result.Ratio, result.SmallTime, result.LargeTime);

        Assert.True(
            result.Ratio <= MaxRatio,
            $"{what}: {size} took {result.LargeTime.TotalMilliseconds:F1} ms and {size / Factor} took {result.SmallTime.TotalMilliseconds:F1} ms; " +
            $"the ratio is {result.Ratio:F1}, at most {MaxRatio} is allowed (linear work gives about {Factor}, quadratic work about {Factor * Factor}).");

        return result;
    }

    private static void Log(string what, int size, double ratio, TimeSpan smallTime, TimeSpan largeTime)
    {
        var path = Environment.GetEnvironmentVariable(LogVariable);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{what}\t{size}\t{ratio:F2}\t{smallTime.TotalMilliseconds:F2}\t{largeTime.TotalMilliseconds:F2}\t{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}\n");
        File.AppendAllText(path, line);
    }

    private static TResult WarmUp<TInput, TResult>(Func<TInput, TResult> work, TInput input)
    {
        var stopwatch = Stopwatch.StartNew();
        TResult result;
        do
        {
            result = work(input);
        }
        while (stopwatch.Elapsed < WarmUpTime);

        return result;
    }

    // Runs the work on a thread of the pool and waits for it up to the limit, so that work that does not end fails the test
    // instead of holding up the whole run. The clock runs on that thread, around the work only.
    private static TResult Run<TInput, TResult>(Func<TInput, TResult> work, TInput input, int size, TimeSpan limit, out TimeSpan elapsed)
    {
        // Garbage left by the runs before is collected before the clock starts, not in the middle of the measurement.
        GC.Collect();

        var task = Task.Run(() =>
        {
            var stopwatch = Stopwatch.StartNew();
            var result = work(input);
            stopwatch.Stop();
            return (result, stopwatch.Elapsed);
        });

        // The wait handle, not Task.Wait: an exception of the work reaches the test as it is, not inside an AggregateException.
        Assert.True(((IAsyncResult)task).AsyncWaitHandle.WaitOne(limit), $"The work on an input of size {size} was not finished after {limit.TotalSeconds:F1} s.");

        var outcome = task.GetAwaiter().GetResult();
        elapsed = outcome.Elapsed;
        return outcome.result;
    }
}

/// <summary>
/// The collection of the test classes that measure time with <see cref="LinearTime"/>. xUnit runs the classes of one collection
/// one after the other, and a collection with parallelization disabled is run after the parallel ones have finished and
/// with no other test beside it. A measurement of how time grows is made in a quiet process: the runs of the large input last
/// long enough to take in the threads, the allocations and the collections of whatever else runs at the same time, which
/// the runs of the small input, over in a few milliseconds, may miss.
/// </summary>
[CollectionDefinition(LinearTime.CollectionName, DisableParallelization = true)]
public sealed class LinearTimeCollection;
