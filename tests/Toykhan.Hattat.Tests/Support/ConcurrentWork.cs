using System.Collections.Concurrent;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Runs the same piece of work on several threads that start at the same moment, so that the calls really overlap.
/// </summary>
internal static class ConcurrentWork
{
    /// <summary>
    /// Starts <paramref name="workers"/> plain threads, lets them all begin together once the last of them is
    /// there, and waits for them to finish. Plain threads and a barrier, not the thread pool: a barrier opens only when
    /// all the workers run at the same moment, and the pool may start fewer threads than that. The test fails if a worker
    /// throws (every exception is in the message), does not start or does not finish.
    /// </summary>
    /// <param name="workers">The number of threads.</param>
    /// <param name="work">The work of one thread; its argument is the number of the worker, from 0.</param>
    public static void Run(int workers, Action<int> work) => Run(workers, work, HangDumps.OfProcess);

    /// <summary>The form that the tests drive: the dumps that a worker that does not start or finish takes are given.</summary>
    internal static void Run(int workers, Action<int> work, HangDumps dumps)
    {
        using var barrier = new Barrier(workers);
        var failures = new ConcurrentQueue<Exception>();
        var threads = new Thread[workers];
        var started = new bool[workers];
        for (var w = 0; w < workers; w++)
        {
            var worker = w;
            threads[w] = new Thread(() =>
            {
                try
                {
                    Volatile.Write(ref started[worker], true);
                    if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
                    {
                        var missing = Enumerable.Range(0, workers).Where(n => !Volatile.Read(ref started[n]));
                        Assert.Fail(
                            $"The other workers did not start (workers that did not reach the barrier: {string.Join(", ", missing)}). " +
                            $"{HangDumps.PoolAndCollector()} {dumps.Take("ConcurrentWork")}");
                    }

                    work(worker);
                }
                catch (Exception ex)
                {
                    failures.Enqueue(ex);
                }
            })
            {
                IsBackground = true,
            };
            threads[w].Start();
        }

        for (var w = 0; w < workers; w++)
        {
            if (!threads[w].Join(TimeSpan.FromSeconds(60)))
            {
                var unfinished = Enumerable.Range(w, workers - w).Where(n => threads[n].IsAlive).ToArray();
                Assert.Fail(
                    string.Join(
                        " ",
                        [
                            .. failures.Select(failure => failure.Message),
                            $"A worker did not finish (workers that did not: {string.Join(", ", unfinished)}). " +
                            $"{HangDumps.PoolAndCollector()} {dumps.Take("ConcurrentWork")}",
                        ]));
            }
        }

        Assert.Empty(failures);
    }
}
