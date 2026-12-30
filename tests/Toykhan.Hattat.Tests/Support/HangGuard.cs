using System.Diagnostics;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Whether a call did not come to an end: what the calls that follow it look at. The process has one (see <see cref="HangGuard"/>).
/// </summary>
internal sealed class HangState
{
    /// <summary>True once a call has not come to an end within its limit.</summary>
    public volatile bool Hung;
}

/// <summary>
/// Makes work that does not come to an end fail a test instead of holding up the whole run: the work is done on a background thread
/// of its own, and the test waits for it up to <see cref="Limit"/>. The thread is not one of the pool: in a full run the pool may have
/// no thread to spare for a long time, and a call that only waits for one would count as hung, which the state of the process then
/// holds against every call after it. A thread that does not end cannot be stopped, so it goes on running until the process ends, and
/// the calls after it fail at once and do not start another. The failure says how the call stood (whether it began, and on which
/// thread), how the pool and the garbage collector stood, and where a dump of the process is (see <see cref="HangDumps"/>).
/// </summary>
internal static class HangGuard
{
    /// <summary>Far more than any call of the tests needs (a few milliseconds), and less than a run of the tests is held up for.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>The state of the process. Only a test that runs with no other test beside it may change it, and puts it back.</summary>
    internal static readonly HangState ProcessState = new();

    /// <summary>The dump of the process. Only a test that runs with no other test beside it may replace it, and puts it back.</summary>
    internal static Func<string, string> ProcessDump { get; set; } = what => HangDumps.OfProcess.Take(what);

    /// <summary>
    /// Does the work and returns what it returns. An exception of the work reaches the test as it is. The test fails if the work is
    /// not finished within <see cref="Limit"/>.
    /// </summary>
    /// <param name="what">Names the work in the message.</param>
    /// <param name="work">The work.</param>
    public static T Run<T>(string what, Func<T> work) => Run(what, work, Limit);

    /// <summary>
    /// Like <see cref="Run{T}(string, Func{T})"/>, with a limit of its own: for work that takes so long on a slow machine under load that
    /// <see cref="Limit"/> leaves it too little room. The state of the process and the dump are the same.
    /// </summary>
    /// <param name="what">Names the work in the message.</param>
    /// <param name="work">The work.</param>
    /// <param name="limit">How long the work may take.</param>
    public static T Run<T>(string what, Func<T> work, TimeSpan limit) =>
        Run(what, work, limit, ProcessState, TaskScheduler.Default, ProcessDump);

    /// <summary>
    /// The form that the tests of this class drive: the limit, the state, the scheduler that the work is queued on, and the dump are given.
    /// The work is queued as long running, which makes the default scheduler start a thread for it instead of queuing it on the pool.
    /// </summary>
    internal static T Run<T>(
        string what,
        Func<T> work,
        TimeSpan limit,
        HangState state,
        TaskScheduler scheduler,
        Func<string, string> dump)
    {
        Assert.False(state.Hung, $"An earlier call did not come to an end and is still running; {what} was not tried.");
        var queued = Stopwatch.GetTimestamp();
        var begun = 0L;
        var thread = 0;
        var task = Task.Factory.StartNew(
            () =>
            {
                thread = Environment.CurrentManagedThreadId;
                Volatile.Write(ref begun, Stopwatch.GetTimestamp());
                return work();
            },
            CancellationToken.None,
            TaskCreationOptions.DenyChildAttach | TaskCreationOptions.LongRunning,
            scheduler);

        // The wait handle, not Task.Wait: an exception of the work is not wrapped in an AggregateException.
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(limit))
        {
            state.Hung = true;
            var start = Volatile.Read(ref begun);
            var began = start == 0
                ? "It never began: no thread took it up."
                : $"It began {Stopwatch.GetElapsedTime(queued, start).TotalSeconds:F1} s after it was queued, " +
                  $"on managed thread {Volatile.Read(ref thread)}, and was still running.";
            Assert.Fail(
                $"{what} did not come to an end within {limit.TotalSeconds:F0} s. {began} {HangDumps.PoolAndCollector()} {dump(what)}");
        }

        return task.GetAwaiter().GetResult();
    }
}
