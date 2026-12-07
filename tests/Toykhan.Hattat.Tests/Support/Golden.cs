namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Golden files live in the test project's golden folder and are copied next to the test assembly.
/// Setting HATTAT_UPDATE_GOLDEN=1 rewrites the file in the source tree and fails the test,
/// so an update can never pass unnoticed in CI.
/// </summary>
internal static class Golden
{
    public static bool UpdateRequested => Environment.GetEnvironmentVariable("HATTAT_UPDATE_GOLDEN") == "1";

    public static string OutputPath(string fileName) => Path.Combine(AppContext.BaseDirectory, "golden", fileName);

    public static string SourcePath(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.Tests.csproj")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("The test project folder was not found above the test assembly.");
        }

        return Path.Combine(directory.FullName, "golden", fileName);
    }

    public static void FailAfterUpdate(string fileName) =>
        Assert.Fail($"{fileName} was rewritten because HATTAT_UPDATE_GOLDEN=1. Review the change, unset the variable and run again.");
}
