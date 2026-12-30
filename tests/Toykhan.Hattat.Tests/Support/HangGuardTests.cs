using System.Collections.Concurrent;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="HangGuard"/> turns a call that does not end into a failure that says how the call stood, takes a dump once, and
/// makes the calls after it fail at once. The tests run on a state of their own, so that the state of the process is not touched (that the
/// usual forms use the state and the dump of the process is shown by <see cref="HangGuardProcessTests"/>).
/// </summary>
public class HangGuardTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    // A scheduler that keeps what is queued and never runs it: work that no thread takes up.
    private sealed class KeepingScheduler : TaskScheduler
    {
        public ConcurrentQueue<Task> Kept { get; } = new();

        protected override void QueueTask(Task task) => Kept.Enqueue(task);

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        protected override IEnumerable<Task> GetScheduledTasks() => Kept.ToArray();
    }

    // A scheduler that keeps the options that a task was made with, and runs the task at once on the thread that queues it.
    private sealed class OptionsScheduler : TaskScheduler
    {
        public ConcurrentQueue<TaskCreationOptions> Options { get; } = new();

        protected override void QueueTask(Task task)
        {
            Options.Enqueue(task.CreationOptions);
            TryExecuteTask(task);
        }

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        protected override IEnumerable<Task> GetScheduledTasks() => [];
    }

    // A scheduler that runs each task at once on a thread of its own: the start does not depend on the pool, which is busy in a full run.
    // QueueTask returns once the work has begun (it sets started), so that the limit of the call only counts from then on.
    private sealed class ThreadPerTaskScheduler(ManualResetEventSlim started) : TaskScheduler
    {
        protected override void QueueTask(Task task)
        {
            new Thread(() => TryExecuteTask(task)) { IsBackground = true }.Start();
            if (!started.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new InvalidOperationException("The thread of the work did not start within 30 s.");
            }
        }

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        protected override IEnumerable<Task> GetScheduledTasks() => [];
    }

    [Fact]
    public void A_call_that_does_not_end_fails_with_how_it_stood_and_the_next_call_fails_at_once()
    {
        var state = new HangState();
        var dumps = 0;
        string Dump(string what)
        {
            Interlocked.Increment(ref dumps);
            return "DUMP-MARKER.";
        }

        using var release = new ManualResetEventSlim();
        var thread = -1;
        using var started = new ManualResetEventSlim();
        var scheduler = new ThreadPerTaskScheduler(started);
        try
        {
            var failure = Assert.ThrowsAny<XunitException>(() => HangGuard.Run(
                "The Long Call",
                () =>
                {
                    Volatile.Write(ref thread, Environment.CurrentManagedThreadId);
                    started.Set();
                    release.Wait();
                    return 0;
                },
                Short,
                state,
                scheduler,
                Dump));
            Assert.True(started.Wait(TimeSpan.FromSeconds(30)), "The work did not begin.");

            Assert.Contains("The Long Call did not come to an end within", failure.Message, StringComparison.Ordinal);
            Assert.Contains("It began ", failure.Message, StringComparison.Ordinal);
            Assert.Contains($"managed thread {Volatile.Read(ref thread)}", failure.Message, StringComparison.Ordinal);
            Assert.Contains("pool", failure.Message, StringComparison.Ordinal);
            Assert.Contains("DUMP-MARKER.", failure.Message, StringComparison.Ordinal);
            Assert.Equal(1, dumps);

            var ran = false;
            var second = Assert.ThrowsAny<XunitException>(() => HangGuard.Run("Second", () => ran = true, Short, state, scheduler, Dump));
            Assert.Contains("An earlier call", second.Message, StringComparison.Ordinal);
            Assert.False(ran);
            Assert.Equal(1, dumps);
        }
        finally
        {
            release.Set();
        }

        // The state of the process was not touched.
        Assert.Equal(7, HangGuard.Run("Later", () => 7));
    }

    [Fact]
    public void A_call_that_no_thread_takes_up_fails_with_never_began()
    {
        var scheduler = new KeepingScheduler();
        var failure = Assert.ThrowsAny<XunitException>(
            () => HangGuard.Run("The Lost Call", () => 1, Short, new HangState(), scheduler, _ => "No dump."));

        Assert.Contains("The Lost Call did not come to an end within", failure.Message, StringComparison.Ordinal);
        Assert.Contains("never began", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("managed thread", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_call_runs_on_a_thread_that_is_not_one_of_the_pool()
    {
        Assert.False(HangGuard.Run("Where", () => Thread.CurrentThread.IsThreadPoolThread));
    }

    // A full pool would starve the other tests, so that it is not filled here. The default scheduler gives a task that is made as long
    // running a thread of its own and never puts it in the queue of the pool: such a call begins however busy the pool is.
    [Fact]
    public void A_call_is_queued_as_long_running_so_that_it_does_not_wait_for_the_pool()
    {
        var scheduler = new OptionsScheduler();

        Assert.Equal(
            1,
            HangGuard.Run("Options", () => 1, TimeSpan.FromSeconds(30), new HangState(), scheduler, _ => "No dump."));

        var options = Assert.Single(scheduler.Options);
        Assert.True(options.HasFlag(TaskCreationOptions.LongRunning), $"The work was queued as {options}.");
    }

    // The form with a limit of its own waits with that limit and not with the usual one. A limit that a wait does not take shows which one is
    // waited with, and without a hang, which would be held against every later call of the process.
    [Fact]
    public void The_form_with_a_limit_of_its_own_waits_with_that_limit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HangGuard.Run("Refused limit", () => 1, TimeSpan.FromMilliseconds(-2)));

        Assert.Equal(7, HangGuard.Run("Later", () => 7, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void A_call_that_ends_in_time_returns_its_value()
    {
        Assert.Equal(
            42,
            HangGuard.Run(
                "Quick",
                () => 42,
                TimeSpan.FromSeconds(30),
                new HangState(),
                TaskScheduler.Default,
                _ => throw new InvalidOperationException("no dump")));
    }

    [Fact]
    public void A_call_that_throws_reaches_the_test_with_its_own_exception()
    {
        Assert.Throws<FormatException>(() => HangGuard.Run<int>(
            "Throwing",
            () => throw new FormatException("own"),
            TimeSpan.FromSeconds(30),
            new HangState(),
            TaskScheduler.Default,
            _ => ""));
    }
}

/// <summary>
/// Shows that the forms of <see cref="HangGuard"/> that the tests call use the state and the dump of the process. It changes both, so that it
/// is in the collection that runs with no other test beside it, and puts them back.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class HangGuardProcessTests
{
    [Fact]
    public void A_hang_of_a_call_with_a_limit_of_its_own_takes_the_dump_of_the_process_and_is_held_against_the_calls_after_it()
    {
        var hung = HangGuard.ProcessState.Hung;
        var dump = HangGuard.ProcessDump;
        Assert.Equal((Func<string, string>)HangDumps.OfProcess.Take, dump);
        using var release = new ManualResetEventSlim();
        try
        {
            HangGuard.ProcessDump = _ => "DUMP-OF-THE-PROCESS.";

            var first = Assert.ThrowsAny<XunitException>(() => HangGuard.Run(
                "Held",
                () =>
                {
                    release.Wait(TimeSpan.FromSeconds(30));
                    return 0;
                },
                TimeSpan.FromMilliseconds(200)));
            Assert.Contains("DUMP-OF-THE-PROCESS.", first.Message, StringComparison.Ordinal);

            var usual = Assert.ThrowsAny<XunitException>(() => HangGuard.Run("Usual", () => 1));
            Assert.Contains("An earlier call", usual.Message, StringComparison.Ordinal);
            var own = Assert.ThrowsAny<XunitException>(() => HangGuard.Run("Own limit", () => 1, TimeSpan.FromMinutes(1)));
            Assert.Contains("An earlier call", own.Message, StringComparison.Ordinal);
        }
        finally
        {
            release.Set();
            HangGuard.ProcessState.Hung = hung;
            HangGuard.ProcessDump = dump;
        }
    }
}
