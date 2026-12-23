using System.Collections.Concurrent;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// A synchronization context with one thread of its own, as the thread of a user interface has: what is posted to it runs on that
/// thread, one piece after another. A test starts asynchronous work in it with <see cref="Run"/> to see where the work
/// continues after an await: in the context (the work of the caller is done in the place of the caller) or on the pool.
/// </summary>
internal sealed class SingleThreadContext : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
    private readonly Thread _thread;

    public SingleThreadContext()
    {
        _thread = new Thread(Pump) { IsBackground = true, Name = nameof(SingleThreadContext) };
        _thread.Start();
    }

    /// <summary>The managed thread id of the thread of the context.</summary>
    public int ThreadId => _thread.ManagedThreadId;

    private int _posts;

    /// <summary>How many pieces of work were posted to the context.</summary>
    public int Posts => Volatile.Read(ref _posts);

    public override void Post(SendOrPostCallback d, object? state)
    {
        Interlocked.Increment(ref _posts);
        _queue.Add((d, state));
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("The test context does not support Send.");

    /// <summary>
    /// Starts <paramref name="work"/> on the thread of the context, with the context as the current one, and waits for it (and for all that it
    /// awaits) to finish; what the work throws is thrown here.
    /// </summary>
    public void Run(Func<Task> work)
    {
        var done = new TaskCompletionSource();
        Post(
            _ =>
            {
                try
                {
                    work().ContinueWith(
                        t =>
                        {
                            if (t.IsFaulted)
                            {
                                done.SetException(t.Exception!.InnerExceptions);
                            }
                            else if (t.IsCanceled)
                            {
                                done.SetCanceled();
                            }
                            else
                            {
                                done.SetResult();
                            }
                        },
                        TaskScheduler.Default);
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            },
            null);
        if (!((IAsyncResult)done.Task).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(60)))
        {
            throw new TimeoutException("The work in the context did not finish within 60 seconds.");
        }

        done.Task.GetAwaiter().GetResult();
    }

    public void Dispose() => _queue.CompleteAdding();

    private void Pump()
    {
        SetSynchronizationContext(this);
        foreach (var (callback, state) in _queue.GetConsumingEnumerable())
        {
            callback(state);
        }
    }
}
