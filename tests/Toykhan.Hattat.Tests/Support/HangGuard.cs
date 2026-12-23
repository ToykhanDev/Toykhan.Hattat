namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Makes work that does not come to an end fail a test instead of holding up the whole run: the work is done on a thread of the
/// pool, and the test waits for it up to <see cref="Limit"/>. A thread that does not end cannot be stopped, so it goes on running
/// until the process ends, and the calls after it fail at once and do not start another.
/// </summary>
internal static class HangGuard
{
    /// <summary>Far more than any call of the tests needs (a few milliseconds), and less than a run of the tests is held up for.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static volatile bool _hung;

    /// <summary>
    /// Does the work and returns what it returns. An exception of the work reaches the test as it is. The test fails if the work is
    /// not finished within <see cref="Limit"/>.
    /// </summary>
    /// <param name="what">Names the work in the message.</param>
    /// <param name="work">The work.</param>
    public static T Run<T>(string what, Func<T> work)
    {
        Assert.False(_hung, $"An earlier call did not come to an end and is still running; {what} was not tried.");
        var task = Task.Run(work);

        // The wait handle, not Task.Wait: an exception of the work is not wrapped in an AggregateException.
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(Limit))
        {
            _hung = true;
            Assert.Fail($"{what} did not come to an end within {Limit.TotalSeconds:F0} s.");
        }

        return task.GetAwaiter().GetResult();
    }
}
