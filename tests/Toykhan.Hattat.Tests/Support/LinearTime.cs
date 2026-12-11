using System.Diagnostics;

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
/// measured); the best of three runs of each is kept, and the time for 10n may be at most <see cref="MaxRatio"/> times
/// the time for n. Linear work gives a ratio near 10, quadratic work one near 100. A limit of
/// <see cref="HangLimit"/> on every single run remains, for work that does not end at all.
/// </summary>
internal static class LinearTime
{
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
    /// by <paramref name="create"/>, and measures both. Fails if a single run is not finished within <paramref name="hangLimit"/>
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
        var smallResult = Run(input => WarmUp(work, input), small, smallSize, limit, out _);
        Run(work, large, size, limit, out _);

        var smallTime = TimeSpan.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            smallResult = Run(work, small, smallSize, limit, out var elapsed);
            smallTime = elapsed < smallTime ? elapsed : smallTime;
        }

        var largeTime = TimeSpan.MaxValue;
        TResult largeResult = default!;
        for (var run = 0; run < Runs; run++)
        {
            largeResult = Run(work, large, size, limit, out var elapsed);
            largeTime = elapsed < largeTime ? elapsed : largeTime;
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

        Assert.True(
            result.Ratio <= MaxRatio,
            $"{what}: {size} took {result.LargeTime.TotalMilliseconds:F1} ms and {size / Factor} took {result.SmallTime.TotalMilliseconds:F1} ms; " +
            $"the ratio is {result.Ratio:F1}, at most {MaxRatio} is allowed (linear work gives about {Factor}, quadratic work about {Factor * Factor}).");

        return result;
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
