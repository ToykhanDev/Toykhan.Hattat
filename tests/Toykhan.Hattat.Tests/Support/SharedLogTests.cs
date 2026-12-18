namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="SharedLog"/> goes on trying while another handle holds the file, gives up with the error once the attempts are
/// used, and writes at once when nobody holds the file. Each test works on a temporary file of its own.
/// </summary>
public class SharedLogTests
{
    private static string NewPath() => Path.Combine(Path.GetTempPath(), "shared-log-" + Guid.NewGuid().ToString("N") + ".log");

    [Fact]
    public void Retries_until_the_other_handle_lets_go()
    {
        var path = NewPath();
        try
        {
            File.WriteAllText(path, "before\n");
            var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var release = new Thread(() =>
            {
                Thread.Sleep(200);
                holder.Dispose();
            });
            release.Start();

            var attempt = SharedLog.Append(path, "text\n", attempts: 200, pause: TimeSpan.FromMilliseconds(50));
            release.Join();

            Assert.True(attempt > 1, $"the first attempt wrote ({attempt}), so the file was not held");
            Assert.Equal("before\ntext\n", File.ReadAllText(path));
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
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => SharedLog.Append(path, "text\n", attempts: 3, pause: TimeSpan.FromMilliseconds(10)));
            }

            Assert.Equal("before\n", File.ReadAllText(path));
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
