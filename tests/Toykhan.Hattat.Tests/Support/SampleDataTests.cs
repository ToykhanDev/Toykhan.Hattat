using System.Text.RegularExpressions;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The texts of the repository are invented, because it is public. A container number begins with the code of its owner: three letters and
/// a U, a J or a Z (a code from a register), and a code that is on the register names a real company. No such code is used; a code in
/// a sample text is one that cannot be on the register (its fourth letter is not U, J or Z).
/// </summary>
public class SampleDataTests
{
    // The form of a container number: three letters, U, J or Z, and the serial number (with or without a space).
    private static readonly Regex ContainerNumber = new(@"\b[A-Z]{3}[UJZ] ?[0-9]{3,7}\b", RegexOptions.CultureInvariant);

    private static readonly string[] TextExtensions = [".cs", ".md", ".txt", ".json", ".yml", ".props", ".csproj", ".sh", ".slnx"];

    [Fact]
    public void The_pattern_sees_the_form_of_a_container_number()
    {
        // Built from parts, so that this file does not hold a number of that form itself.
        var number = "ABC" + "U" + " 123456";

        Assert.Matches(ContainerNumber, $"Container {number} loaded at a port");
        Assert.Matches(ContainerNumber, "ABC" + "J" + "1234567");
        Assert.Matches(ContainerNumber, "ABC" + "Z" + " 481");
        Assert.DoesNotMatch(ContainerNumber, "Container TEST 481 loaded at a port"); // the fourth letter is not U, J or Z
        Assert.DoesNotMatch(ContainerNumber, "Gate 12 is open"); // no letters
    }

    [Fact]
    public void No_file_of_the_repository_has_a_container_owner_code()
    {
        var root = RepositoryRoot();
        var found = new List<string>();
        var files = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (!IsText(relative))
            {
                continue;
            }

            files++;
            var number = ContainerNumber.Match(File.ReadAllText(path));
            if (number.Success)
            {
                found.Add($"{relative}: {number.Value}");
            }
        }

        Assert.True(files > 100, $"Only {files} files were looked at: is {root} the folder of the repository?");
        Assert.True(found.Count == 0, "A container owner code is in: " + string.Join("; ", found));
    }

    // A text file of the repository that is written by hand: not a build output, not a table that is generated, and not a folder that git ignores
    // (the data of unicode.org that the tests fetch is in artifacts, the results of a test run in TestResults).
    private static bool IsText(string relative)
    {
        var segments = relative.Split('/');
        if (segments.Any(segment => segment is "bin" or "obj" or ".git" or ".vs" or ".idea" or ".vscode" or "node_modules" or "artifacts" or "TestResults"))
        {
            return false;
        }

        return TextExtensions.Contains(Path.GetExtension(relative), StringComparer.OrdinalIgnoreCase)
            && !relative.EndsWith(".g.cs", StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The folder of the repository was not found above the test assembly.");
    }
}
