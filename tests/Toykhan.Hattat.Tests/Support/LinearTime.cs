using System.Diagnostics;
using System.Globalization;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// One run of the work, as <see cref="LinearTime"/> measures it: how long the work took without the pauses of the garbage collector,
/// the pauses that were left out, how many collections there were during the run, and how many bytes the work allocated.
/// </summary>
internal readonly record struct LinearTimeRun(TimeSpan Time, TimeSpan Pause, int Collections, long Allocated);

/// <summary>
/// The outcome of <see cref="LinearTime.Measure"/>: what the work returned for the small and for the large input, and the best run of
/// each (the run that took the least time).
/// </summary>
internal sealed record LinearTimeResult<TResult>(TResult Small, TResult Large, LinearTimeRun SmallRun, LinearTimeRun LargeRun)
{
    /// <summary>The best time of the small input, not counting the pauses of the garbage collector.</summary>
    public TimeSpan SmallTime => SmallRun.Time;

    /// <summary>The best time of the large input, not counting the pauses of the garbage collector.</summary>
    public TimeSpan LargeTime => LargeRun.Time;

    /// <summary>The pauses of the garbage collector that were left out of the best run of the small input.</summary>
    public TimeSpan SmallPause => SmallRun.Pause;

    /// <summary>The pauses of the garbage collector that were left out of the best run of the large input.</summary>
    public TimeSpan LargePause => LargeRun.Pause;

    /// <summary>
    /// The ratios of all the measurements that were made, in their order: one where the first ratio was within the limit, and at most
    /// <see cref="LinearTime.MaxRounds"/> where it was not (fewer where <see cref="LinearTime.MaxRoundsTime"/> passed). The lowest of them is
    /// <see cref="Ratio"/>.
    /// </summary>
    public IReadOnlyList<double> RoundRatios { get; init; } = [];

    /// <summary>How many times longer the large input took, the small time held up to <see cref="LinearTime.NoiseFloor"/>.</summary>
    public double Ratio => LargeTime.TotalMilliseconds / Math.Max(SmallTime.TotalMilliseconds, LinearTime.NoiseFloor.TotalMilliseconds);
}

/// <summary>
/// Shows that work grows in step with its input, which a wall clock limit on one input cannot: a shared build machine may be five times slower than
/// the one the limit was chosen on, and a limit loose enough for it would let a quadratic algorithm through. What is measured here is how the time
/// grows. The work is run on an input of size n and on one of size 10n (the inputs are made before the clock starts, and the work has run once
/// beforehand so that compilation is not measured); the best of three runs of each is kept, the runs of the two sizes taking turns, and the time for
/// 10n may be at most <see cref="MaxRatio"/> times the time for n. If the ratio is higher than that, the three runs of each are made a second time;
/// and as long as the lowest ratio is still above the limit, but not above <see cref="FarAbove"/> times the limit, they are made again,
/// <see cref="MaxRounds"/> measurements in all at the most, and none after the second once <see cref="MaxRoundsTime"/> has passed since the first
/// one began. The lowest ratio counts: only work that is too slow in every measurement fails (see below). The time of a run is that of the work
/// without the pauses of the garbage collector (see below). The tests that use it are in the collection
/// <see cref="LinearTimeCollection"/>, which runs apart from all other tests. Linear work gives a ratio near 10, quadratic work one near 100. A limit
/// of <see cref="HangLimit"/> on every single run remains, for work that does not end at all. <see cref="AssertConstant"/> is the same measurement
/// for work that is not to depend on the size of its input (a box of text that a height cuts does not go through the text that it cuts off): the
/// large input is 100 times the small one, as a text of a million characters is to one of 10,000, and the time of the large run may be at most
/// <see cref="MaxConstantRatio"/> times that of the small run (which is held up to the noise floor, as it is for <see cref="AssertLinear"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The garbage collector.</b> The pauses of the collector are taken off the time of each run (<see cref="GC.GetTotalPauseDuration"/>,
/// read before and after the work). They are not a property of the work: the collector pays for what survives each collection, and
/// where the work keeps what it makes, as a layout of text does, that is about 1 ms for each megabyte that is allocated. A collection
/// comes after each budget of allocation, and the runtime takes the size of that budget from the size of the cache of the processor, so
/// that it differs from machine to machine (about 12 MB on the development machine, more where the cache is larger). The small input of
/// such work allocates less than one budget on one machine and several on another: where it has no collection and the large input
/// has all of its own, the same work gives a higher ratio. Measured on the development machine with the budget set by hand
/// (DOTNET_GCgen0size; the layout of 50,000 short paragraphs, of which the small input allocates 25 MB): with the pauses counted the
/// ratio was 9 to 14 for budgets up to 16 MB and 18 to 25 for 32 MB and 64 MB; with the pauses left out it was 8 to 15 for every budget
/// from 4 MB to 256 MB. On a CI runner the same test, with the pauses counted, gave 29 to 31 (the small input took 12 to 14 ms and the large
/// one 360 to 400 ms). What is left is the time of the work itself, and work that grows too fast still does so in that time: a loop that
/// is quadratic, and work that copies what it has made again for every item, fail (see the tests of this class). The log
/// (<see cref="LogVariable"/>) has the pauses that were left out, the number of collections and the bytes allocated for each run that
/// counts.
/// </para>
/// <para>
/// <b>Measuring again.</b> Two measurements were not enough on the macOS arm64 runners of the CI. There the layout of 50,000 short
/// paragraphs, the same code on the same input, gave ratios from 7.0 to 25.2 in nine runs (16.3 on average, on .NET 8 always more
/// than on .NET 10 in the same run), and a run failed at 25.2; in the last three of those runs it was between 8 and about 12 on the
/// other systems. Only work that allocates much was that unsteady: the large input of the paragraphs allocates 255 MB, a report of
/// many rows (4,200 MB, a small input of more than 400 ms) reached 21.4, the classes of an SVG file (230 MB) 19.7 and the layout of
/// paragraphs (150 MB) 19.5, while work that allocates less than 100 MB stayed at 16 or below. So a larger input is no remedy. Work
/// that is quadratic gave more than 90 there in every run. The cause is not known. Hence a ratio that is above the limit and not far
/// above it is measured up to <see cref="MaxRounds"/> times, and one that is still more than <see cref="FarAbove"/> times the limit
/// after the second measurement is not measured again: the work clearly grows too fast. A later measurement that happens to be far
/// above the limit does not end the measuring, as the lowest ratio is the one that is looked at. The price is that growth a little
/// above the limit is not caught reliably. Work that grows as n^1.5 has a theoretical ratio of about 32; on a quiet development machine,
/// a real loop of that kind passed all 25 times it was tried, and 19 of them would also have passed with two measurements. Work that
/// grows as n^1.6 or faster failed every time it was tried.
/// </para>
/// <para>
/// The further measurements also take time, and a test of the CI has 10 minutes: a report of many rows takes some 35 s for one measurement
/// on macOS x64, and if it came to be a little too slow, six of them and the warm up would reach that limit, so that the run would end with
/// the dump of a test that hangs and not with the message of the ratio. So no further measurement is started once
/// <see cref="MaxRoundsTime"/> has passed since the first one began. A measurement that has begun is not cut, and the second one is made
/// however long the first one took.
/// </para>
/// <para>
/// <b>Choosing the size.</b> A small input that takes between the noise floor and some 40 ms leaves the ratio open to a machine that
/// is busy: the best of three runs of so short a time is often a run that was not held up at all, while every run of the large input
/// is. With two cores shared with two busy loops the ratios of work of that kind went from about 10 to between 17 and 24 (the limit
/// is 25), and stayed at 10 to 13 (once 19) where the small input took 50 ms or more. So the size of a test is such that the small input
/// takes less than the noise floor or at least some 40 ms on a development machine, and not in between. The size does not steady the
/// ratio of work that allocates much on macOS arm64 (see above), which is what the further measurements are for. Setting the variable
/// <see cref="LogVariable"/> shows the ratios of a run that passes.
/// </para>
/// </remarks>
internal static class LinearTime
{
    /// <summary>
    /// The name of the xUnit collection (see <see cref="LinearTimeCollection"/>) that every test class that measures time
    /// belongs to with <c>[Collection(LinearTime.CollectionName)]</c>.
    /// </summary>
    public const string CollectionName = "Linear time";

    /// <summary>
    /// The name of an environment variable. When it names a file, <see cref="AssertLinear"/> and <see cref="AssertConstant"/> append one
    /// line to it for each call, whether the test passes or not. Its fields, separated by tabs, are the work, the size, the ratio, the two
    /// times in milliseconds, the runtime, then for the small input and for the large one the pauses of the garbage collector that are not in
    /// the times (milliseconds), the number of collections and the bytes allocated (megabytes), and last the ratios of all the measurements
    /// that were made, in their order and separated by semicolons (one ratio where there was one measurement). The ratio, the times and the
    /// rest are those of the measurement with the lowest ratio. A test that passes says nothing about how near to its limit the ratio was;
    /// this does. It is not set by default, and nothing is written then.
    /// </summary>
    public const string LogVariable = "HATTAT_LINEAR_TIME_LOG";

    /// <summary>The most that 10 times the input may cost in time. Linear is about 10 (more where the larger input falls out of the caches), quadratic about 100.</summary>
    public const double MaxRatio = 25;

    /// <summary>
    /// The most that an input of a size that is far larger (100 times) may cost in time, for work that does not depend on the size of its input: about 1 for such work, and 5 leaves room for the timer, the
    /// scheduler and the caches. Work that goes through its input, even with the little that a vectorized search costs, is where the time of the large run is five times the noise floor or more.
    /// </summary>
    public const double MaxConstantRatio = 5;

    /// <summary>The most measurements that are made of a ratio that stays a little above its limit.</summary>
    public const int MaxRounds = 6;

    /// <summary>
    /// A lowest ratio of two measurements that is more than this many times the limit is not measured again: the work clearly grows too fast.
    /// </summary>
    public const double FarAbove = 2;

    /// <summary>
    /// No further measurement is started once more than this has passed since the first one began (the second one is made in any case), so that
    /// a test that is to fail says so within the time that the CI gives a test.
    /// </summary>
    public static readonly TimeSpan MaxRoundsTime = TimeSpan.FromMinutes(3);

    /// <summary>
    /// A run of the small input that takes less than this counts as taking this long: the timer, the scheduler and the
    /// garbage collector are not exact at that scale, and a ratio of two very small times means nothing.
    /// </summary>
    public static readonly TimeSpan NoiseFloor = TimeSpan.FromMilliseconds(5);

    /// <summary>Ten times what is asked of the work on a million characters (2 s): only an endless loop or a very bad algorithm reaches it.</summary>
    public static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan WarmUpTime = TimeSpan.FromMilliseconds(300);

    private const int Runs = 3;
    private const int Factor = 10;

    /// <summary>
    /// Runs <paramref name="work"/> on inputs of the sizes <paramref name="size"/> / 10 and <paramref name="size"/>, both made
    /// by <paramref name="create"/>, and measures both (the measurement is repeated if the ratio is above
    /// <see cref="MaxRatio"/>; see the remarks of this class). Fails if a single run is not finished within <paramref name="hangLimit"/>
    /// (default <see cref="HangLimit"/>). <paramref name="totalPause"/> tells how long the garbage collector has paused the process so far
    /// (default <see cref="GC.GetTotalPauseDuration"/>); what it grows by during a run is taken off the time of that run.
    /// <paramref name="dumps"/> are the dumps that a run that does not end takes (default <see cref="HangDumps.OfProcess"/>);
    /// a test that makes a run fail on purpose passes its own.
    /// </summary>
    public static LinearTimeResult<TResult> Measure<TInput, TResult>(
        int size,
        Func<int, TInput> create,
        Func<TInput, TResult> work,
        TimeSpan? hangLimit = null,
        Func<TimeSpan>? totalPause = null,
        HangDumps? dumps = null) =>
        Measure(size / Factor, size, MaxRatio, create, work, hangLimit, totalPause, dumps);

    /// <summary>
    /// Like
    /// <see cref="Measure{TInput, TResult}(int, Func{int, TInput}, Func{TInput, TResult}, TimeSpan?, Func{TimeSpan}?, HangDumps?)"/>
    /// for two sizes that are given: the work is run on inputs of the sizes
    /// <paramref name="smallSize"/> and <paramref name="largeSize"/>, and the measurement is repeated if the ratio is above
    /// <paramref name="maxRatio"/>. <paramref name="roundsTime"/> is the time after which no further measurement is started
    /// (default <see cref="MaxRoundsTime"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="smallSize"/> is not above 0 or <paramref name="largeSize"/> is not above it.</exception>
    public static LinearTimeResult<TResult> Measure<TInput, TResult>(
        int smallSize,
        int largeSize,
        double maxRatio,
        Func<int, TInput> create,
        Func<TInput, TResult> work,
        TimeSpan? hangLimit = null,
        Func<TimeSpan>? totalPause = null,
        HangDumps? dumps = null,
        TimeSpan? roundsTime = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(smallSize);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(largeSize, smallSize);
        var limit = hangLimit ?? HangLimit;
        var pauses = totalPause ?? GC.GetTotalPauseDuration;
        var taker = dumps ?? HangDumps.OfProcess;
        var size = largeSize;
        var small = create(smallSize);
        var large = create(size);

        // Before the clock starts: the small input is run for a while, so that the runtime has time to replace the code that
        // it compiled first, which is not optimized (it does so in the background, after some 100 ms and 30 calls), and then
        // the large input once, which fills the pools. Without this the first runs of the large input are those of code that
        // is several times slower than what the small input ran on, and the ratio says more about the compiler than about
        // the work.
        Run(input => WarmUp(work, input), small, smallSize, limit, pauses, taker, out _);
        Run(work, large, size, limit, pauses, taker, out _);

        var firstRound = Stopwatch.GetTimestamp();
        var best = Round(work, small, smallSize, large, size, limit, pauses, taker);
        List<double> ratios = [best.Ratio];

        // Something other than the work may have held up the large runs: all three at once is what a burst of load on the machine
        // does, and on some machines it stays for several measurements. So a ratio above the limit is measured a second time in any
        // case, and more often only while the lowest is not far above the limit and there is time. Quadratic work is far above the limit in every
        // measurement; work whose ratio is only a little above the limit may pass with its lowest one (see the remarks of the class).
        while (MeasuresAgain(best.Ratio, maxRatio, ratios.Count, Stopwatch.GetElapsedTime(firstRound), roundsTime))
        {
            var next = Round(work, small, smallSize, large, size, limit, pauses, taker);
            ratios.Add(next.Ratio);
            best = next.Ratio < best.Ratio ? next : best;
        }

        return best with { RoundRatios = ratios };
    }

    /// <summary>
    /// Whether one more measurement is made after <paramref name="measurements"/> of them, the lowest ratio of which is
    /// <paramref name="lowestRatio"/>: it is above <paramref name="maxRatio"/>, there are less than <see cref="MaxRounds"/>, and either only one
    /// was made, or the ratio is not more than <see cref="FarAbove"/> times the limit and <paramref name="elapsed"/>, the time since the first
    /// measurement began, is not more than <paramref name="roundsTime"/> (default <see cref="MaxRoundsTime"/>).
    /// </summary>
    internal static bool MeasuresAgain(double lowestRatio, double maxRatio, int measurements, TimeSpan elapsed, TimeSpan? roundsTime = null) =>
        lowestRatio > maxRatio && measurements < MaxRounds
        && (measurements == 1 || (lowestRatio <= FarAbove * maxRatio && elapsed <= (roundsTime ?? MaxRoundsTime)));

    // Three runs of each input, in turn (small, large, small, large, ...), so that a stretch of load on the machine falls on
    // both and not only on the one that lasts longer; the best run of each is kept.
    private static LinearTimeResult<TResult> Round<TInput, TResult>(
        Func<TInput, TResult> work, TInput small, int smallSize, TInput large, int largeSize, TimeSpan limit, Func<TimeSpan> pauses, HangDumps dumps)
    {
        var bestSmall = new LinearTimeRun(TimeSpan.MaxValue, TimeSpan.Zero, 0, 0);
        var bestLarge = bestSmall;
        TResult smallResult = default!;
        TResult largeResult = default!;
        for (var run = 0; run < Runs; run++)
        {
            smallResult = Run(work, small, smallSize, limit, pauses, dumps, out var smallRun);
            bestSmall = smallRun.Time < bestSmall.Time ? smallRun : bestSmall;
            largeResult = Run(work, large, largeSize, limit, pauses, dumps, out var largeRun);
            bestLarge = largeRun.Time < bestLarge.Time ? largeRun : bestLarge;
        }

        return new LinearTimeResult<TResult>(smallResult, largeResult, bestSmall, bestLarge);
    }

    /// <summary>
    /// Like <see cref="Measure"/>, and fails if the time for the large input is more than <see cref="MaxRatio"/> times the
    /// time for the small one. <paramref name="what"/> names the work in the message.
    /// </summary>
    public static LinearTimeResult<TResult> AssertLinear<TInput, TResult>(
        string what,
        int size,
        Func<int, TInput> create,
        Func<TInput, TResult> work,
        TimeSpan? hangLimit = null,
        Func<TimeSpan>? totalPause = null,
        HangDumps? dumps = null)
    {
        var result = Measure(size, create, work, hangLimit, totalPause, dumps);
        Log(what, size, result);

        Assert.True(
            result.Ratio <= MaxRatio,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{what}: {size} took {result.LargeTime.TotalMilliseconds:F1} ms and {size / Factor} took " +
                $"{result.SmallTime.TotalMilliseconds:F1} ms, not counting the pauses of the garbage collector " +
                $"({result.LargePause.TotalMilliseconds:F1} ms and {result.SmallPause.TotalMilliseconds:F1} ms); " +
                $"the ratio is {result.Ratio:F1}, the lowest of {result.RoundRatios.Count} measurements ({Written(result.RoundRatios, ", ")}), " +
                $"at most {MaxRatio} is allowed (linear work gives about {Factor}, quadratic work about {Factor * Factor})."));

        return result;
    }

    /// <summary>
    /// Runs <paramref name="work"/> on inputs of the sizes <paramref name="smallSize"/> and <paramref name="largeSize"/> as
    /// <see cref="Measure{TInput, TResult}(int, int, double, Func{int, TInput}, Func{TInput, TResult}, TimeSpan?, Func{TimeSpan}?, HangDumps?, TimeSpan?)"/>
    /// does, and fails if the time for the large input is more than <see cref="MaxConstantRatio"/> times the time for the small one: work that does not depend on the size of its input (the large size is for
    /// the log, and for the message). <paramref name="what"/> names the work in the message.
    /// </summary>
    public static LinearTimeResult<TResult> AssertConstant<TInput, TResult>(
        string what,
        int smallSize,
        int largeSize,
        Func<int, TInput> create,
        Func<TInput, TResult> work,
        TimeSpan? hangLimit = null,
        Func<TimeSpan>? totalPause = null,
        HangDumps? dumps = null)
    {
        var result = Measure(smallSize, largeSize, MaxConstantRatio, create, work, hangLimit, totalPause, dumps);
        Log(what, largeSize, result);

        Assert.True(
            result.Ratio <= MaxConstantRatio,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{what}: {largeSize} took {result.LargeTime.TotalMilliseconds:F1} ms and {smallSize} took " +
                $"{result.SmallTime.TotalMilliseconds:F1} ms, not counting the pauses of the garbage collector " +
                $"({result.LargePause.TotalMilliseconds:F1} ms and {result.SmallPause.TotalMilliseconds:F1} ms); " +
                $"the ratio is {result.Ratio:F1}, the lowest of {result.RoundRatios.Count} measurements ({Written(result.RoundRatios, ", ")}), " +
                $"at most {MaxConstantRatio} is allowed (work that does not depend on the size of its input gives about 1, " +
                $"work that goes through all of it about {largeSize / smallSize}), " +
                $"so the work depends on the size of its input."));

        return result;
    }

    private static void Log<TResult>(string what, int size, LinearTimeResult<TResult> result)
    {
        var path = Environment.GetEnvironmentVariable(LogVariable);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var (small, large) = (result.SmallRun, result.LargeRun);
        const double Megabyte = 1024 * 1024;
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{what}\t{size}\t{result.Ratio:F2}\t{small.Time.TotalMilliseconds:F2}\t{large.Time.TotalMilliseconds:F2}\t" +
            $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}\t" +
            $"{small.Pause.TotalMilliseconds:F2}\t{large.Pause.TotalMilliseconds:F2}\t{small.Collections}\t{large.Collections}\t" +
            $"{small.Allocated / Megabyte:F1}\t{large.Allocated / Megabyte:F1}\t{Written(result.RoundRatios, ";")}\n");
        SharedLog.Append(path, line);
    }

    // The ratios to two places with a point, whatever the culture of the thread is.
    private static string Written(IReadOnlyList<double> ratios, string separator) =>
        string.Join(separator, ratios.Select(ratio => ratio.ToString("F2", CultureInfo.InvariantCulture)));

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

    // Runs the work on a thread of its own and waits for it up to the limit, so that work that does not end fails the test
    // instead of holding up the whole run. The clock runs on that thread, around the work only. The time of the run is that of the
    // work without the pauses of the garbage collector.
    private static TResult Run<TInput, TResult>(
        Func<TInput, TResult> work, TInput input, int size, TimeSpan limit, Func<TimeSpan> pauses, HangDumps dumps, out LinearTimeRun run)
    {
        // Garbage left by the runs before is collected before the clock starts, not in the middle of the measurement.
        GC.Collect();

        // Long running: a thread of its own, not one of the pool (see HangGuard).
        var options = TaskCreationOptions.DenyChildAttach | TaskCreationOptions.LongRunning;
        var task = Task.Factory.StartNew(() =>
        {
            var pausedBefore = pauses();
            var collectionsBefore = GC.CollectionCount(0);
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var stopwatch = Stopwatch.StartNew();
            var result = work(input);
            stopwatch.Stop();
            var paused = pauses() - pausedBefore;
            var collections = GC.CollectionCount(0) - collectionsBefore;
            var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

            // The pauses are those of the whole process, so that a pause that began before the clock started and ended in the run is
            // counted whole: what is taken off is never more than the run itself.
            paused = TimeSpan.FromTicks(Math.Clamp(paused.Ticks, 0, stopwatch.Elapsed.Ticks));
            return (Result: result, Outcome: new LinearTimeRun(stopwatch.Elapsed - paused, paused, collections, allocated));
        }, CancellationToken.None, options, TaskScheduler.Default);

        // The wait handle, not Task.Wait: an exception of the work reaches the test as it is, not inside an AggregateException.
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(limit))
        {
            Assert.Fail(
                $"The work on an input of size {size} was not finished after {limit.TotalSeconds:F1} s. " +
                $"{HangDumps.PoolAndCollector()} {dumps.Take("LinearTime")}");
        }

        var finished = task.GetAwaiter().GetResult();
        run = finished.Outcome;
        return finished.Result;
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
