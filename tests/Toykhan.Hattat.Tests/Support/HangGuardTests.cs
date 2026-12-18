using System.Collections.Concurrent;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="HangGuard"/> turns a call that does not end into a failure that says how the call stood, takes a dump once, and
/// makes the calls after it fail at once. The tests run on a state of their own, so that the state of the process is not touched.
/// </summary>
public class HangGuardTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    // A scheduler that keeps what is queued and never runs it: a pool that has no thread to take the work up.
    private sealed class KeepingScheduler : TaskScheduler
    {
        public ConcurrentQueue<Task> Kept { get; } = new();

        protected override void QueueTask(Task task) => Kept.Enqueue(task);

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        protected override IEnumerable<Task> GetScheduledTasks() => Kept.ToArray();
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
        try
        {
            var failure = Assert.ThrowsAny<XunitException>(() => HangGuard.Run(
                "The Long Call",
                () =>
                {
                    thread = Environment.CurrentManagedThreadId;
                    release.Wait();
                    return 0;
                },
                Short,
                state,
                TaskScheduler.Default,
                Dump));

            Assert.Contains("The Long Call did not come to an end within", failure.Message);
            Assert.Contains("began", failure.Message);
            Assert.Contains($"managed thread {thread}", failure.Message);
            Assert.Contains("pool", failure.Message);
            Assert.Contains("DUMP-MARKER.", failure.Message);
            Assert.Equal(1, dumps);

            var ran = false;
            var second = Assert.ThrowsAny<XunitException>(() => HangGuard.Run("Second", () => ran = true, Short, state, TaskScheduler.Default, Dump));
            Assert.Contains("An earlier call", second.Message);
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
        var failure = Assert.ThrowsAny<XunitException>(() => HangGuard.Run("The Lost Call", () => 1, Short, new HangState(), scheduler, _ => "No dump."));

        Assert.Contains("The Lost Call did not come to an end within", failure.Message);
        Assert.Contains("never began", failure.Message);
        Assert.DoesNotContain("managed thread", failure.Message);
    }

    [Fact]
    public void A_call_that_ends_in_time_returns_its_value()
    {
        Assert.Equal(42, HangGuard.Run("Quick", () => 42, TimeSpan.FromSeconds(30), new HangState(), TaskScheduler.Default, _ => throw new InvalidOperationException("no dump")));
    }

    [Fact]
    public void A_call_that_throws_reaches_the_test_with_its_own_exception()
    {
        Assert.Throws<FormatException>(() => HangGuard.Run<int>("Throwing", () => throw new FormatException("own"), TimeSpan.FromSeconds(30), new HangState(), TaskScheduler.Default, _ => ""));
    }
}
