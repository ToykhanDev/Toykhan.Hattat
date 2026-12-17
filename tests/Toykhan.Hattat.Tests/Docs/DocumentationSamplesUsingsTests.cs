using System.Text.RegularExpressions;
using Toykhan.Hattat.Reports;

namespace Toykhan.Hattat.Tests.Docs;

// What a page says its examples need. The samples are compiled in this project, which has more `using` lines than a reader's project has, so a page that
// names too few of them is a page whose code does not compile for whoever follows it. The lock reads the page and the samples of it: the namespaces that a
// page names must exist, and no sample may use a type of a namespace that the page does not name (a project that has the implicit usings of the SDK is
// taken as the reader's, so the namespaces of those need no line).
public sealed partial class DocumentationSamplesTests
{
    // The namespaces that the implicit usings of a console project of the SDK bring in.
    private static readonly string[] ImplicitNamespaces =
    [
        "System",
        "System.Collections.Generic",
        "System.IO",
        "System.Linq",
        "System.Net.Http",
        "System.Threading",
        "System.Threading.Tasks",
    ];

    private static readonly Regex NamedUsing = new("`using (?<namespace>[A-Za-z_][A-Za-z0-9_.]*);`", RegexOptions.CultureInvariant);

    private static readonly Regex NamedSample = new("<!-- sample: (?<name>[A-Za-z0-9_-]+) -->", RegexOptions.CultureInvariant);

    private static readonly Regex Fence = new("^(?<fence>`{3,}|~{3,}).*?^\\k<fence>[ \\t]*$", RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Singleline);

    private static readonly Regex Word = new("[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant);

    // Strings and comments are not code that names a type; they are taken out before the words of a sample are read (a line comment, a string with
    // escapes, and a verbatim string).
    private static readonly Regex NotCode = new("//[^\\n]*|@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\\\n]|\\\\.)*\"", RegexOptions.CultureInvariant);

    // The public types of the assemblies of the project, by namespace: the names of the types without the arity of a generic one.
    private static Dictionary<string, HashSet<string>> TypesByNamespace()
    {
        var assemblies = new[] { typeof(object).Assembly, typeof(Color).Assembly, typeof(Report).Assembly, typeof(System.Linq.Enumerable).Assembly };
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var type in assembly.GetExportedTypes())
            {
                if (type.Namespace is not { } name)
                {
                    continue;
                }

                if (!found.TryGetValue(name, out var names))
                {
                    found[name] = names = new HashSet<string>(StringComparer.Ordinal);
                }

                var tick = type.Name.IndexOf('`', StringComparison.Ordinal);
                names.Add(tick < 0 ? type.Name : type.Name[..tick]);
            }
        }

        return found;
    }

    // The problems of a page: a namespace that it names and that has no public type, and a sample of the page that uses a type of a namespace that the
    // samples are compiled with (the lines of this file) and that the page does not name. A page that names no namespace says nothing about them.
    private static List<string> UsingProblems(
        string page,
        string text,
        IReadOnlyDictionary<string, string> regions,
        IReadOnlyList<string> compiledWith,
        IReadOnlyDictionary<string, HashSet<string>> types)
    {
        var problems = new List<string>();
        var prose = Fence.Replace(text, string.Empty);
        var named = NamedUsing.Matches(prose).Select(match => match.Groups["namespace"].Value).Distinct(StringComparer.Ordinal).ToList();
        if (named.Count == 0)
        {
            return problems;
        }

        foreach (var name in named.Where(name => !types.ContainsKey(name)))
        {
            problems.Add($"{page}: it names the namespace '{name}', which has no public type.");
        }

        var candidates = compiledWith.Except(ImplicitNamespaces, StringComparer.Ordinal).Except(named, StringComparer.Ordinal).ToList();
        foreach (var sample in NamedSample.Matches(text).Select(match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal))
        {
            if (!regions.TryGetValue(sample, out var code))
            {
                continue;
            }

            var words = Word.Matches(NotCode.Replace(code, " ")).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
            foreach (var candidate in candidates)
            {
                if (types.TryGetValue(candidate, out var names) && words.Intersect(names, StringComparer.Ordinal).FirstOrDefault() is { } used)
                {
                    problems.Add($"{page}: the sample '{sample}' uses {used}, of '{candidate}', and the page does not name `using {candidate};`.");
                }
            }
        }

        return problems;
    }

    private static List<string> NamespacesTheSamplesAreCompiledWith(string source) => Regex
        .Matches(source, "^using (?<namespace>[A-Za-z_][A-Za-z0-9_.]*);\\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)
        .Select(match => match.Groups["namespace"].Value)
        .Where(name => !name.StartsWith("Toykhan.Hattat.Tests", StringComparison.Ordinal))
        .ToList();

    [Fact]
    public void The_usings_that_a_page_names_are_those_that_its_samples_need()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "Docs", "DocumentationSamplesTests.cs"));
        var regions = RegionsOf(source);
        var compiledWith = NamespacesTheSamplesAreCompiledWith(source);
        var types = TypesByNamespace();
        var problems = new List<string>();
        var pagesWithNames = 0;

        foreach (var document in MarkdownDocumentsUnder(RepositoryRoot))
        {
            var text = File.ReadAllText(Path.Combine(RepositoryRoot, document));
            if (NamedUsing.IsMatch(Fence.Replace(text, string.Empty)))
            {
                pagesWithNames++;
            }

            problems.AddRange(UsingProblems(document, text, regions, compiledWith, types));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.True(pagesWithNames >= 3, "The pages that name a namespace for their examples were not found.");
    }

    [Fact]
    public void A_page_that_names_too_few_namespaces_and_one_that_names_a_namespace_that_is_not_there_are_reported()
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["formats"] = "var culture = CultureInfo.GetCultureInfo(\"de-DE\");\n// Stopwatch is not code here\nvar text = \"Encoding\";",
            ["plain"] = "var report = Report.Render(template, data, options);",
        };
        var compiledWith = new[] { "System", "System.Globalization", "System.Diagnostics", "System.Text", "Toykhan.Hattat", "Toykhan.Hattat.Reports" };
        var types = TypesByNamespace();

        var few = UsingProblems(
            "page.md",
            "The examples need `using Toykhan.Hattat;` and `using Toykhan.Hattat.Reports;`.\n\n<!-- sample: formats -->\n```csharp\nx\n```\n\n<!-- sample: plain -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var nonsense = UsingProblems(
            "other.md",
            "The examples need `using Toykhan.Nonsense;`.\n\n<!-- sample: plain -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var allNamed = UsingProblems(
            "third.md",
            "The examples need `using Toykhan.Hattat;`, `using Toykhan.Hattat.Reports;` and `using System.Globalization;`.\n\n<!-- sample: formats -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var problem = Assert.Single(few);
        Assert.Contains("'formats'", problem, StringComparison.Ordinal);
        Assert.Contains("CultureInfo", problem, StringComparison.Ordinal);
        Assert.Contains("System.Globalization", problem, StringComparison.Ordinal);
        Assert.Contains(nonsense, text => text.Contains("Toykhan.Nonsense", StringComparison.Ordinal));
        Assert.Empty(allNamed);
    }
}
