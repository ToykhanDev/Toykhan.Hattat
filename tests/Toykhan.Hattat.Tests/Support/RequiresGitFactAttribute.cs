using System.ComponentModel;
using System.Diagnostics;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Marks a test that runs git on a folder that it makes. The test is skipped where git cannot be run: it is not installed, as in the image of the Alpine jobs of CI. (What the tests
/// that do not need it do without git is tested everywhere.)
/// </summary>
public sealed class RequiresGitFactAttribute : FactAttribute
{
    /// <summary>Runs "git --version" when the test is discovered.</summary>
    public RequiresGitFactAttribute()
    {
        if (!GitRuns())
        {
            Skip = "requires git on the path";
        }
    }

    private static bool GitRuns()
    {
        try
        {
            var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--version");
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                return false;
            }

            Task.WaitAll(output, errors);
            return process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
