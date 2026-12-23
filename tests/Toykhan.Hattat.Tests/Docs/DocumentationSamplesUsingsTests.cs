using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Toykhan.Hattat.Reports;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Docs;

// What a page says its examples need. The samples are compiled in this project, which has more `using` lines than a reader's project has, so a page
// that names too few of them is a page whose code does not compile for whoever follows it. The lock reads the page and the samples of it: the
// namespaces that a page names must exist, and no sample may use a type of a namespace that the page does not name (a project that has the implicit
// usings of the SDK is taken as the reader's, so the namespaces of those need no line).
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

    private static readonly Regex Fence = new(
        "^(?<fence>`{3,}|~{3,}).*?^\\k<fence>[ \\t]*$",
        RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Singleline);

    private static readonly Regex Word = new("[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant);

    // Strings and comments are not code that names a type; they are taken out before the words of a sample are read (a line comment, a string with
    // escapes, and a verbatim string).
    private static readonly Regex NotCode = new("//[^\\n]*|@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\\\n]|\\\\.)*\"", RegexOptions.CultureInvariant);

    // The types of the assemblies that the samples use, by namespace: the names of the public types without the arity of a generic one. A namespace
    // that has only types that a reader cannot see (the namespaces of the drawing and of the Unicode data are such) is there with no name, so that
    // "not in the table" means that no assembly of the table has the namespace. The assemblies are those of the types that the lines of using of the
    // samples name; a namespace of another assembly is reported by NamespacesWithoutTypes, never skipped.
    private static Dictionary<string, HashSet<string>> TypesByNamespace()
    {
        var assemblies = new[]
        {
            typeof(object).Assembly,
            typeof(Color).Assembly,
            typeof(Report).Assembly,
            typeof(System.Linq.Enumerable).Assembly,
            typeof(Regex).Assembly,
            typeof(BinaryPrimitives).Assembly,
            typeof(PdfDocument).Assembly,
        };
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var type in assembly.GetTypes())
            {
                if (type.Namespace is not { } name)
                {
                    continue;
                }

                if (!found.TryGetValue(name, out var names))
                {
                    found[name] = names = new HashSet<string>(StringComparer.Ordinal);
                }

                if (type.IsVisible)
                {
                    var tick = type.Name.IndexOf('`', StringComparison.Ordinal);
                    names.Add(tick < 0 ? type.Name : type.Name[..tick]);
                }
            }
        }

        return found;
    }

    // The namespaces of the samples that the table of types does not know: the lock cannot see what a sample takes from them, so it says so and does
    // not skip them (a namespace of an assembly that the table does not load is the case).
    private static List<string> NamespacesWithoutTypes(
        IReadOnlyList<string> compiledWith,
        IReadOnlyDictionary<string, HashSet<string>> types) => compiledWith
        .Except(ImplicitNamespaces, StringComparer.Ordinal)
        .Where(name => !types.ContainsKey(name))
        .Select(name => $"The samples are compiled with the namespace '{name}', which no assembly of the table of types has: "
            + "a page that leaves it out cannot be seen.")
        .ToList();

    // The problems of a page: a namespace that it names and that has no public type, and a sample of the page that uses a type of a namespace that
    // the samples are compiled with (the lines of this file and the namespaces that enclose it) and that the page does not name. A page that has a
    // sample must name a namespace: it is the reader's only way to know what the code needs.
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
        var samples = NamedSample.Matches(text).Select(match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal).ToList();
        if (named.Count == 0)
        {
            if (samples.Count > 0)
            {
                problems.Add($"{page}: it has {samples.Count} sample(s) and names no `using` that they need.");
            }

            return problems;
        }

        foreach (var name in named.Where(name => !types.TryGetValue(name, out var names) || names.Count == 0))
        {
            problems.Add($"{page}: it names the namespace '{name}', which has no public type.");
        }

        var candidates = compiledWith.Except(ImplicitNamespaces, StringComparer.Ordinal).Except(named, StringComparer.Ordinal).ToList();
        foreach (var sample in samples)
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

    // The namespaces that the samples see: the lines of using, and the namespace of the file with the namespaces that enclose it (a file-scoped
    // namespace brings in the types of each of them, which is why the main namespace has no line of its own). The namespaces of the tests are no
    // namespace of a reader, and a name of one segment has no type.
    private static List<string> NamespacesTheSamplesAreCompiledWith(string source)
    {
        var found = Regex
            .Matches(source, "^using (?<namespace>[A-Za-z_][A-Za-z0-9_.]*);\\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)
            .Select(match => match.Groups["namespace"].Value)
            .ToList();

        var own = Regex.Match(
            source,
            "^namespace (?<namespace>[A-Za-z_][A-Za-z0-9_.]*);\\r?$",
            RegexOptions.CultureInvariant | RegexOptions.Multiline);
        if (own.Success)
        {
            var parts = own.Groups["namespace"].Value.Split('.');
            for (var length = parts.Length; length >= 2; length--)
            {
                found.Add(string.Join('.', parts.Take(length)));
            }
        }

        return found
            .Where(name => !name.StartsWith("Toykhan.Hattat.Tests", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void The_usings_that_a_page_names_are_those_that_its_samples_need()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "Docs", "DocumentationSamplesTests.cs"));
        var regions = RegionsOf(source);
        var compiledWith = NamespacesTheSamplesAreCompiledWith(source);
        var types = TypesByNamespace();
        var problems = NamespacesWithoutTypes(compiledWith, types);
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
    public void The_namespaces_that_the_samples_are_compiled_with_are_the_using_lines_and_the_namespaces_that_enclose_the_tests()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "Docs", "DocumentationSamplesTests.cs"));

        var compiledWith = NamespacesTheSamplesAreCompiledWith(source);

        // The main namespace is no using line of that file, for the namespace of the file encloses it.
        Assert.Contains("Toykhan.Hattat", compiledWith);
        Assert.Contains("Toykhan.Hattat.Reports", compiledWith);
        Assert.Contains("System.Text.RegularExpressions", compiledWith);
        Assert.DoesNotContain(compiledWith, name => name.StartsWith("Toykhan.Hattat.Tests", StringComparison.Ordinal));
        Assert.Empty(NamespacesWithoutTypes(compiledWith, TypesByNamespace()));
    }

    [Fact]
    public void A_namespace_that_the_samples_are_compiled_with_and_that_the_table_of_types_does_not_know_is_reported()
    {
        var problems = NamespacesWithoutTypes(["System", "Toykhan.Hattat", "System.Nonsense.Here"], TypesByNamespace());

        var problem = Assert.Single(problems);
        Assert.Contains("System.Nonsense.Here", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_that_leaves_out_the_main_namespace_or_a_namespace_of_another_assembly_is_reported()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "Docs", "DocumentationSamplesTests.cs"));
        var compiledWith = NamespacesTheSamplesAreCompiledWith(source);
        var types = TypesByNamespace();
        var regions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["main"] = "var color = Color.Black;",
            ["expression"] = "Console.WriteLine(Regex.IsMatch(\"a\", \"a\"));",
        };

        var withoutMain = UsingProblems(
            "main.md",
            "The examples need `using Toykhan.Hattat.Reports;`.\n\n<!-- sample: main -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var withoutExpression = UsingProblems(
            "expression.md",
            "The examples need `using Toykhan.Hattat;`.\n\n<!-- sample: expression -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        Assert.Contains("'Toykhan.Hattat'", Assert.Single(withoutMain), StringComparison.Ordinal);
        Assert.Contains("'System.Text.RegularExpressions'", Assert.Single(withoutExpression), StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_that_has_a_sample_and_names_no_using_is_reported_and_one_without_a_sample_is_not()
    {
        var compiledWith = new[] { "Toykhan.Hattat" };
        var types = TypesByNamespace();
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["plain"] = "var x = 1;" };

        var withSample = UsingProblems("a.md", "No using here.\n\n<!-- sample: plain -->\n```csharp\nx\n```\n", regions, compiledWith, types);
        var withoutSample = UsingProblems("b.md", "No using and no sample here.\n", regions, compiledWith, types);

        Assert.Contains("a.md", Assert.Single(withSample), StringComparison.Ordinal);
        Assert.Empty(withoutSample);
    }

    [Fact]
    public void A_page_that_names_too_few_namespaces_and_one_that_names_a_namespace_that_is_not_there_are_reported()
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["formats"] = "var culture = CultureInfo.GetCultureInfo(\"de-DE\");\n// Stopwatch is not code here\nvar text = \"Encoding\";",
            ["plain"] = "var report = Report.Render(template, data, options);",
        };
        var compiledWith = new[]
        {
            "System", "System.Globalization", "System.Diagnostics", "System.Text", "Toykhan.Hattat", "Toykhan.Hattat.Reports",
        };
        var types = TypesByNamespace();

        var few = UsingProblems(
            "page.md",
            "The examples need `using Toykhan.Hattat;` and `using Toykhan.Hattat.Reports;`.\n\n"
            + "<!-- sample: formats -->\n```csharp\nx\n```\n\n<!-- sample: plain -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var nonsense = UsingProblems(
            "other.md",
            "The examples need `using Toykhan.Nonsense;`.\n\n<!-- sample: plain -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        // The table has the namespaces of internal types too, with no name: only the count of names tells that such a namespace has no public type.
        var internalOnly = UsingProblems(
            "internal.md",
            "The examples need `using Toykhan.Hattat.Skia;`.\n\n<!-- sample: plain -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var allNamed = UsingProblems(
            "third.md",
            "The examples need `using Toykhan.Hattat;`, `using Toykhan.Hattat.Reports;` and `using System.Globalization;`.\n\n"
            + "<!-- sample: formats -->\n```csharp\nx\n```\n",
            regions,
            compiledWith,
            types);

        var problem = Assert.Single(few);
        Assert.Contains("'formats'", problem, StringComparison.Ordinal);
        Assert.Contains("CultureInfo", problem, StringComparison.Ordinal);
        Assert.Contains("System.Globalization", problem, StringComparison.Ordinal);
        Assert.Contains(nonsense, text => text.Contains("Toykhan.Nonsense", StringComparison.Ordinal));
        Assert.Contains(internalOnly, text => text.Contains("'Toykhan.Hattat.Skia', which has no public type", StringComparison.Ordinal));
        Assert.Empty(allNamed);
    }
}
