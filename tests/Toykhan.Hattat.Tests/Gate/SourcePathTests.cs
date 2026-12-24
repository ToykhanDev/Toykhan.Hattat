using System.Diagnostics;
using System.Runtime.CompilerServices;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// Locks the setting in Directory.Build.props that records source paths as /_/... instead of the paths of the machine
/// that built the binaries. Without it a local build embeds the folder names of the developer in the assemblies and
/// their symbols. A build on the runner in GitHub Actions maps the paths anyway (ContinuousIntegrationBuild is on
/// there), so these tests matter most on a developer machine, where removing or overriding the setting would
/// otherwise change nothing that fails.
/// </summary>
public class SourcePathTests
{
    private const string MappedRoot = "/_/";

    [Fact]
    public void The_test_assembly_records_mapped_source_paths()
    {
        // The compiler applies its path map to the value it fills in for CallerFilePath.
        AssertMapped(ThisFile());
    }

    [Fact]
    public void The_library_records_mapped_source_paths_in_its_symbols()
    {
        // A stack trace takes the file names of its frames from the symbols (the .pdb) beside the assembly. The
        // library is a project of its own, so its setting could be overridden without the test project noticing.
        var exception = Assert.Throws<HattatFontException>(() => FontFace.Load(ReadOnlyMemory<byte>.Empty));
        var files = new StackTrace(exception, fNeedFileInfo: true).GetFrames()
            .Where(frame => frame.GetMethod()?.DeclaringType?.Assembly == typeof(FontFace).Assembly)
            .Select(frame => frame.GetFileName())
            .ToList();

        Assert.NotEmpty(files);
        Assert.All(files, AssertMapped);
    }

    // The message leaves the path out: it is the very thing that must not be passed around. Assert.All, which the test of the library uses, prints
    // the item that fails (shortened) all the same, so the output of a red run of it can show a path of the machine.
    private static void AssertMapped(string? path) =>
        Assert.True(
            path is not null && path.StartsWith(MappedRoot, StringComparison.Ordinal),
            path is null
                ? "No source file is recorded; is the .pdb beside the assembly?"
                : $"A source path is recorded as it is on this machine, not as {MappedRoot}...: DeterministicSourcePaths in "
                    + "Directory.Build.props is off or overridden, or the SDK found no git repository to take the repository "
                    + "folder from (a source archive has none).");

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
