namespace Toykhan.Hattat.UnicodeGen;

/// <summary>Reads and verifies the data files, builds the tables and writes the files, or checks them.</summary>
internal static class Generator
{
    private const string SolutionFile = "Toykhan.Hattat.slnx";

    public static int Run(Options options)
    {
        var root = options.Root is { } given ? Path.GetFullPath(given) : FindRepositoryRoot();
        var version = UnicodeDataBuilder.Version;
        var ucdDirectory = Path.GetFullPath(options.UcdDirectory ?? Path.Combine(root, "artifacts", "ucd", version));
        var pinFile = Path.GetFullPath(options.PinsFile ?? Path.Combine(root, "tools", "unicode", $"ucd-{version}.sha256"));
        var outputDirectory = Path.GetFullPath(options.OutputDirectory ?? Path.Combine(root, "src", "Toykhan.Hattat", "Unicode"));

        // The digests of the data files are checked before anything is read from them.
        var texts = PinnedFiles.ReadVerified(ucdDirectory, pinFile, UnicodeDataBuilder.InputFiles);
        var files = SourceWriter.Write(UnicodeDataBuilder.Build(texts));

        if (options.Check)
        {
            OutputSet.Check(outputDirectory, files);
            Console.WriteLine($"generate: the {files.Count} generated files are up to date");
            return 0;
        }

        OutputSet.Write(outputDirectory, files);
        return 0;
    }

    // The repository is found from where the program is, never from the working directory.
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
            {
                return directory.FullName;
            }
        }

        throw GenerationException.CannotRun($"the repository root ({SolutionFile}) is not above {AppContext.BaseDirectory}; pass --root <directory>");
    }
}
