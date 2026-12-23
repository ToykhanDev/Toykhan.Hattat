namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The collection of the tests that take a dump of the test process: a dump suspends the whole process for a moment, so that nothing timed may
/// run beside it. xUnit runs it after the parallel collections have finished and with no other test beside it.
/// </summary>
[CollectionDefinition(ProcessDumpTests.CollectionName, DisableParallelization = true)]
public sealed class ProcessDumpCollection;

/// <summary>Shows that the dump of the process is asked of the runtime the way its protocol says, on every system that the tests run on.</summary>
[Collection(CollectionName)]
public class ProcessDumpTests
{
    /// <summary>The name of the collection.</summary>
    public const string CollectionName = "Process dump";

    [Fact]
    public void Without_a_folder_no_dump_is_taken_and_nothing_is_written()
    {
        var dumps = new HangDumps(null, DumpKind.Normal, TimeSpan.FromMinutes(3));

        var sentence = dumps.Take("Some call");

        Assert.Equal("No dump was taken: HATTAT_HANG_DUMPS is not set.", sentence);
        Assert.Equal(
            "No dump was taken: HATTAT_HANG_DUMPS is not set.",
            new HangDumps("", DumpKind.Normal, TimeSpan.FromMinutes(3)).Take("Some call"));
    }

    [Fact]
    public void The_first_call_writes_one_dump_and_later_calls_name_it()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hattat-hang-dumps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dumps = new HangDumps(folder, DumpKind.Normal, TimeSpan.FromMinutes(3));

            var first = dumps.Take("A call");
            Assert.StartsWith("A dump of the process is at ", first, StringComparison.Ordinal);
            var files = Directory.GetFiles(folder);
            var file = Assert.Single(files);
            Assert.True(new FileInfo(file).Length > 0, "The dump is empty.");
            Assert.Contains(file, first, StringComparison.Ordinal);

            var second = dumps.Take("Another call");
            Assert.Contains(file, second, StringComparison.Ordinal);
            Assert.StartsWith("A dump was taken at the first call that did not end", second, StringComparison.Ordinal);
            Assert.Single(Directory.GetFiles(folder));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Work_that_ends_in_time_takes_no_dump()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hattat-hang-dumps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dumps = new HangDumps(folder, DumpKind.Normal, TimeSpan.FromMinutes(3));

            ConcurrentWork.Run(3, _ => { }, dumps);

            Assert.True(!Directory.Exists(folder) || Directory.GetFiles(folder).Length == 0, "A dump was taken by work that ended in time.");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void A_folder_that_cannot_be_made_is_a_failure_that_says_why_and_throws_nothing()
    {
        var file = Path.GetTempFileName();
        try
        {
            var written = ProcessDump.TryWrite(Path.Combine(file, "sub", "x.dmp"), DumpKind.Normal, TimeSpan.FromSeconds(30), out var failure);

            Assert.False(written);
            Assert.False(string.IsNullOrWhiteSpace(failure));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
