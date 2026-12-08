using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locates the Unicode data files that tools/unicode/fetch.sh downloads into artifacts/ucd/&lt;version&gt;/ in the
/// repository. The conformance tests read their input from there; a test never skips because a file is missing.
/// </summary>
internal static class UcdFiles
{
    /// <summary>
    /// The path of artifacts/ucd/17.0.0/&lt;name&gt;. The repository is found by walking up from the test assembly to the
    /// folder that holds Toykhan.Hattat.slnx, so the path is right wherever the build output is (a container that
    /// mounts the repository at /work included).
    /// </summary>
    /// <exception cref="InvalidOperationException">The repository or the file is not there; the message says how to fetch it.</exception>
    public static string Path(string name)
    {
        var path = System.IO.Path.Combine(FindRepositoryRoot(), "artifacts", "ucd", UnicodeProperties.UnicodeVersion, name);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Unicode test file {name} is missing. Run: bash tools/unicode/fetch.sh --tests");
        }

        return path;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("The repository folder (the one with Toykhan.Hattat.slnx) was not found above the test assembly.");
        }

        return directory.FullName;
    }
}
