using System.Text;

namespace Toykhan.Hattat.UnicodeGen;

/// <summary>Writes the generated files, or checks that the files on disk are exactly what would be written.</summary>
internal static class OutputSet
{
    private const string GeneratedPattern = "*.g.cs";

    /// <summary>
    /// Compares the files in the directory with the generated ones byte by byte and writes nothing. A file that is
    /// missing, a file that differs, and a *.g.cs file that the generator does not write any more are all differences.
    /// </summary>
    public static void Check(string directory, IReadOnlyDictionary<string, string> files)
    {
        var problems = new List<string>();
        foreach (var (name, text) in files.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path))
            {
                problems.Add("missing: " + name);
            }
            else if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(text)))
            {
                problems.Add("differs: " + name);
            }
        }

        problems.AddRange(LeftOver(directory, files).Select(name => "left over from an older run: " + name));

        if (problems.Count > 0)
        {
            throw GenerationException.CheckFailed(
                "the generated files are not what the generator writes from the pinned data:\n" +
                string.Concat(problems.Select(problem => "  " + problem + "\n")) +
                "run: bash tools/unicode/generate.sh   (and commit the result)");
        }
    }

    /// <summary>
    /// Writes the files that are missing or different, and removes the *.g.cs files the generator does not write any
    /// more. Files that are not *.g.cs are never touched. Files that already have the right bytes are left alone, so
    /// that their time stamps do not change and a build does not start over.
    /// </summary>
    public static void Write(string directory, IReadOnlyDictionary<string, string> files)
    {
        Directory.CreateDirectory(directory);

        var written = 0;
        foreach (var (name, text) in files)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var path = Path.Combine(directory, name);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            File.WriteAllBytes(path, bytes);
            written++;
        }

        var removed = 0;
        foreach (var name in LeftOver(directory, files))
        {
            File.Delete(Path.Combine(directory, name));
            removed++;
        }

        Console.WriteLine($"generate: {files.Count} files, {written} written, {removed} removed ({directory})");
    }

    private static IEnumerable<string> LeftOver(string directory, IReadOnlyDictionary<string, string> files)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(directory, GeneratedPattern, SearchOption.TopDirectoryOnly)
            .Select(path => Path.GetFileName(path))
            .Where(name => !files.ContainsKey(name))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
