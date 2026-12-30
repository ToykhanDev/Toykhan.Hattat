using System.Diagnostics;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="SharedLog"/> goes on trying while another handle holds the file, gives up with the error once the attempts are
/// used, does not try again after an error of another kind, and writes at once when nobody holds the file. Each test works on a temporary
/// file or directory of its own.
/// </summary>
public class SharedLogTests
{
    private static string NewPath() => Path.Combine(Path.GetTempPath(), "shared-log-" + Guid.NewGuid().ToString("N") + ".log");

    // The handle is let go after a number of waits and not after a length of time, so a test thread that stalls cannot change which attempt writes.
    [Fact]
    public void Retries_until_the_other_handle_lets_go()
    {
        var path = NewPath();
        try
        {
            File.WriteAllText(path, "before\n");
            var waits = 0;
            int attempt;
            using (var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                attempt = SharedLog.Append(path, "text\n", attempts: 20, wait: () =>
                {
                    if (++waits == 3)
                    {
                        holder.Dispose();
                    }
                });
            }

            Assert.Equal(4, attempt);
            Assert.Equal(3, waits);
            OrdinalAssert.Equal(["before\ntext\n"], [File.ReadAllText(path)]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Fails_with_the_error_when_the_file_is_held_throughout()
    {
        var path = NewPath();
        try
        {
            File.WriteAllText(path, "before\n");
            var waits = 0;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => SharedLog.Append(path, "text\n", attempts: 3, wait: () => waits++));
            }

            // Nothing is waited for after the last attempt.
            Assert.Equal(2, waits);
            OrdinalAssert.Equal(["before\n"], [File.ReadAllText(path)]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Only a lower bound: a machine that stalls takes longer, never shorter. The margin is for a timer that wakes a sleeper a tick early.
    [Fact]
    public void The_form_with_a_pause_sleeps_between_the_attempts()
    {
        var path = NewPath();
        try
        {
            var pause = TimeSpan.FromMilliseconds(100);
            var timerTick = TimeSpan.FromMilliseconds(16);
            using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                var watch = Stopwatch.StartNew();
                Assert.Throws<IOException>(() => SharedLog.Append(path, "text\n", attempts: 3, pause: pause));
                Assert.True(watch.Elapsed >= 2 * (pause - timerTick), $"three attempts took {watch.Elapsed.TotalMilliseconds} ms");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A directory cannot be opened as a file, and that is not an IOException: it does not pass by itself, so it is not waited out.
    [Fact]
    public void Fails_at_once_with_an_error_of_another_kind()
    {
        var path = NewPath();
        Directory.CreateDirectory(path);
        try
        {
            var waits = 0;
            Assert.Throws<UnauthorizedAccessException>(() => SharedLog.Append(path, "text\n", attempts: 3, wait: () => waits++));
            Assert.Equal(0, waits);
        }
        finally
        {
            Directory.Delete(path);
        }
    }

    // The form the tests log with: 60 attempts leave 59 pauses of 50 ms. Only a lower bound here too, with the same margin for each pause.
    [Fact]
    public void The_short_form_goes_on_for_59_pauses_while_the_file_is_held()
    {
        var path = NewPath();
        try
        {
            var pause = TimeSpan.FromMilliseconds(50);
            var timerTick = TimeSpan.FromMilliseconds(16);
            using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                var watch = Stopwatch.StartNew();
                Assert.Throws<IOException>(() => SharedLog.Append(path, "text\n"));
                Assert.True(watch.Elapsed >= 59 * (pause - timerTick), $"the attempts took {watch.Elapsed.TotalMilliseconds} ms");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Writes_on_the_first_attempt_when_nobody_holds_the_file_and_creates_it()
    {
        var path = NewPath();
        try
        {
            Assert.Equal(1, SharedLog.Append(path, "one\n", attempts: 20, pause: TimeSpan.FromMilliseconds(50)));
            Assert.Equal(1, SharedLog.Append(path, "two\n", attempts: 20, pause: TimeSpan.FromMilliseconds(50)));
            Assert.Equal("one\ntwo\n", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_short_form_writes_the_text()
    {
        var path = NewPath();
        try
        {
            SharedLog.Append(path, "short\n");
            Assert.Equal("short\n", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
