using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Starts the test assembly as a process of its own, with <see cref="StartupHook"/> doing the work that the variables ask for.</summary>
internal static class ChildProcess
{
    /// <summary>The lines that the process writes; a process that fails or does not end fails the test.</summary>
    public static string[] Run(IReadOnlyDictionary<string, string> variables)
    {
        var assembly = typeof(ChildProcess).Assembly.Location;

        // The runtime folder is shared/Microsoft.NETCore.App/<version> under the folder of the dotnet that runs the tests.
        var host = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        var dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", host));
        var start = new ProcessStartInfo(dotnet) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(assembly);
        start.Environment["DOTNET_STARTUP_HOOKS"] = assembly;
        foreach (var (name, value) in variables)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The process with {string.Join(", ", variables)} did not end.");
        }

        Assert.True(
            process.ExitCode == 0,
            $"The process with {string.Join(", ", variables)} ended with {process.ExitCode}: {errors.GetAwaiter().GetResult()}");
        return output.GetAwaiter().GetResult().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
