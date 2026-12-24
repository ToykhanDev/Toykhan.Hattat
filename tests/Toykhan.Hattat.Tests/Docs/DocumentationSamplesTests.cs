using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Unicode;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Docs;

/// <summary>
/// Locks the code of the documents to code that compiles and runs. Each block of C# in a markdown file of the repository (the README, the pages under docs/, the readme of
/// the package, and any file that is added later: all the files are looked for, none is named here) is
/// announced by a line <c>&lt;!-- sample: NAME --&gt;</c> just before its fence, and must be, byte for byte, the region
/// <c>// &lt;sample NAME&gt;</c> ... <c>// &lt;/sample&gt;</c> of a method of this file. A fence that names C# by one of the names in NamesOfCSharp (csharp, cs, c# and the others, in any case,
/// with backticks or tildes, indented or not) is a block of C#. A block of C# stands at the top level of a page, and a list item may indent its fence with spaces: a block in a quote,
/// or with a list marker or a tab before its fence, is reported, because the lock does not read it. The region is taken without the indentation of its
/// first line (the body of a method is indented, a block of a document is not). The block is read from its document as it is: the
/// fences are left out, and the end of the last line; line ends are not changed (the repository keeps its files with LF). The methods
/// are run, and what each writes is checked: a PDF that a reader opens, and PNG files, and what the sample says of its result.
/// </summary>
public sealed partial class DocumentationSamplesTests
{
    // The folders that hold what a build or a run makes, or what a tool keeps, and no document of the repository (a build copies the README of the test fonts next to
    // the test assembly, and that copy is no document).
    private static readonly string[] FoldersWithoutDocuments = [".git", "bin", "obj", "node_modules", "artifacts", "out", "TestResults", ".vs", ".idea", ".vscode"];

    // The names that a fence may give to C#, in lower case. They are what the data of Linguist (languages.yml, version 9.8.2) has for C#: the name of the language (c#), its aliases (csharp, cake, cakescript) and the
    // extensions of its files without the dot (.cs, .cake, .cs.pp, .csx, .linq). GitHub, which shows the README and the pages, finds the language of a fenced block with that data. The file says that the aliases are
    // used in fenced blocks, and does not say it of the extensions; they are here as well, for a fence is often written with one (cs), and a name too many costs a block only the line that names its sample,
    // where a name too few leaves a block that nobody has compiled. The reading of a fence stops at a dot, so cs.pp is read as cs.
    private static readonly string[] NamesOfCSharp = ["csharp", "c#", "cs", "csx", "cake", "cakescript", "linq"];

    // What may come before an opening fence: spaces, and what a quote or a list puts at the start of its lines (a quote mark, a list marker, a tab).
    private static readonly Regex OpeningFence = new("^(?<prefix>(?:[ \\t]|>|(?:[-+*]|[0-9]{1,9}[.)])[ \\t])*)(?<fence>`{3,}|~{3,})(?<info>.*)$", RegexOptions.CultureInvariant);

    // The samples by name. A sample is a method of this file with a region of the same name; it is given the folder of the font files
    // and a folder to write to, which are what the examples of the documents say they are.
    private static readonly Dictionary<string, Func<string, string, Task>> Samples = new()
    {
        ["readme-example"] = ReadmeExample,
        ["first-document"] = FirstDocument,
        ["measure-and-place"] = MeasureAndPlace,
        ["warnings"] = Warnings,
        ["save-and-render"] = SaveAndRender,
        ["document-information"] = DocumentInformation,
        ["underline"] = Underline,
        ["line-patterns"] = LinePatterns,
        ["links"] = Links,
        ["threads"] = Threads,
        ["register-fonts"] = RegisterFonts,
        ["package-readme"] = PackageReadme,
        ["report-list"] = ReportList,
        ["report-orders"] = ReportOrders,
        ["report-pictures"] = ReportPictures,
        ["report-formats"] = ReportFormats,
        ["report-warnings"] = ReportWarnings,
        ["report-information"] = ReportInformation,
        ["report-template-errors"] = ReportTemplateErrors,
        ["reports-package-readme"] = ReportsPackageReadme,
    };

    public static TheoryData<string> SampleNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Samples.Keys)
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void Code_blocks_in_the_docs_compile_and_run()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "Docs", "DocumentationSamplesTests.cs"));
        var regions = RegionsOf(source);

        var found = CheckBlocksOfDocuments(RepositoryRoot, regions, Samples.Keys);

        Assert.True(found.Problems.Count == 0, string.Join(Environment.NewLine, found.Problems));
        Assert.True(found.Blocks >= 2, "The README and the getting started page have code.");
        // A region that no document shows, or a sample that has no region, is a sample that is not in the documents any more.
        Assert.Equal(regions.Keys.OrderBy(n => n, StringComparer.Ordinal), found.Shown.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(Samples.Keys.OrderBy(n => n, StringComparer.Ordinal), found.Shown.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    // A block of C# that is not locked to a sample is one that nobody has compiled, in a page that says that its code runs. The lock reads every markdown file and every
    // way to name C# in a fence; these are the cases that a list of files, or of names, let through.
    [Fact]
    public void A_block_of_C_sharp_in_a_page_that_no_list_names_is_found()
    {
        var root = Directory.CreateTempSubdirectory("hattat-docs-").FullName;
        try
        {
            // A page in a folder that nothing names, a block with a short name for the language and no line that says which sample it is...
            Directory.CreateDirectory(Path.Combine(root, "docs", "design", "later"));
            File.WriteAllText(Path.Combine(root, "docs", "design", "later", "page.md"), "# A page\n\n```cs\nvar a = 1;\n```\n");
            // ...and a block of C# in a file of the root, with its name in capitals and in a block of tildes, with a sample that no test has.
            File.WriteAllText(Path.Combine(root, "NOTES.md"), "<!-- sample: nobody-wrote-me -->\n~~~C#\nvar b = 2;\n~~~\n");
            // What is not C#, and what a build copied, is left alone.
            File.WriteAllText(Path.Combine(root, "OTHER.md"), "```bash\ndotnet build\n```\n\n```\nplain text\n```\n");
            Directory.CreateDirectory(Path.Combine(root, "tests", "bin", "Release"));
            File.WriteAllText(Path.Combine(root, "tests", "bin", "Release", "copy.md"), "```csharp\nvar c = 3;\n```\n");

            var found = CheckBlocksOfDocuments(root, new Dictionary<string, string>(StringComparer.Ordinal), []);

            Assert.Equal(2, found.Blocks);
            Assert.Equal(2, found.Problems.Count);
            Assert.StartsWith("NOTES.md:2: ", found.Problems[0], StringComparison.Ordinal);
            Assert.Contains("no region '// <sample nobody-wrote-me>'", found.Problems[0], StringComparison.Ordinal);
            Assert.StartsWith("docs/design/later/page.md:3: ", found.Problems[1], StringComparison.Ordinal);
            Assert.Contains("needs the line '<!-- sample: NAME -->' just before it", found.Problems[1], StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // A fence after a quote mark or after a list marker is a fence for a renderer of markdown too, and the block that it opens is shown as code of
    // the language that it names: for C#, a block that nobody has compiled. A fence after a tab is one in a list item; at the top level of the page
    // the tab makes a line of an indented block of code, which is no fence. The lock does not know what a container takes off each line of such a
    // block, nor whether a tab is in one, so it does not read the block: it reports it, and asks for the fence at the top level of the page. The
    // blocks that come after it are read as before.
    [Theory]
    [InlineData("> ```csharp", "> var a = 1;", "> ```")]
    [InlineData(">```csharp", ">var a = 1;", ">```")]
    [InlineData("> > ```cs", "> > var a = 1;", "> > ```")]
    [InlineData("\t```csharp", "\tvar a = 1;", "\t```")]
    [InlineData(" \t```csharp", " \tvar a = 1;", " \t```")]
    [InlineData("- ```csharp", "  var a = 1;", "  ```")]
    [InlineData("* ~~~csharp", "  var a = 1;", "  ~~~")]
    [InlineData("1. ```csharp", "   var a = 1;", "   ```")]
    [InlineData("2) ~~~c#", "   var a = 1;", "   ~~~")]
    [InlineData("> - ```csharp", ">   var a = 1;", ">   ```")]
    [InlineData("-\t```csharp", "\tvar a = 1;", "\t```")]
    public void A_block_of_C_sharp_in_a_quote_or_after_a_list_marker_or_a_tab_is_reported(string opening, string code, string closing)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["second"] = "var b = 2;" };

        var found = CheckPage($"A page.\n\n{opening}\n{code}\n{closing}\n\n<!-- sample: second -->\n```csharp\nvar b = 2;\n```\n", regions, "second");

        // The two blocks are found. What is wrong is the first one; the second is a sample as it should be, and it is still read.
        Assert.Equal(2, found.Blocks);
        var problem = Assert.Single(found.Problems);
        Assert.StartsWith("page.md:3: ", problem, StringComparison.Ordinal);
        Assert.Contains("top level of the page", problem, StringComparison.Ordinal);
        OrdinalAssert.Equal(["second"], found.Shown);
    }

    // What the lock leaves alone in a container: a block that is not C#. It is no reason to lose the block that comes after it: the closing fence of a block in a list item is a line like the opening fence of a
    // block at the top level, and taken for one it would carry the next block off.
    [Theory]
    [InlineData("> ```bash", "> echo one", "> ```")]
    [InlineData("> ```", "> text", "> ```")]
    [InlineData("\t```text", "\ttext", "\t```")]
    [InlineData("- ```json", "  {}", "  ```")]
    [InlineData("1. ~~~", "   text", "   ~~~")]
    public void A_block_in_a_quote_or_a_list_that_is_not_C_sharp_is_left_alone_and_does_not_hide_the_block_after_it(string opening, string code, string closing)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["second"] = "var b = 2;" };

        var found = CheckPage($"A page.\n\n{opening}\n{code}\n{closing}\n\n<!-- sample: second -->\n```csharp\nvar b = 2;\n```\n", regions, "second");

        Assert.Equal(1, found.Blocks);
        Assert.Empty(found.Problems);
        OrdinalAssert.Equal(["second"], found.Shown);
    }

    // A fence in a container that nothing closes does not go on to the end of the page, as a fence at the top level does: it is reported, and the block that comes after it is read.
    [Theory]
    [InlineData("- ```csharp", "  var a = 1;")]
    [InlineData("> ```csharp", "> var a = 1;")]
    public void A_block_in_a_container_that_nothing_closes_does_not_hide_the_block_after_it(string opening, string code)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["second"] = "var b = 2;" };

        var found = CheckPage($"A page.\n\n{opening}\n{code}\n\n<!-- sample: second -->\n```csharp\nvar b = 2;\n```\n", regions, "second");

        Assert.Equal(2, found.Blocks);
        var problem = Assert.Single(found.Problems);
        Assert.StartsWith("page.md:3: ", problem, StringComparison.Ordinal);
        OrdinalAssert.Equal(["second"], found.Shown);
    }

    // The quote marks of a line are counted. A block in a quote ends at its closing fence, which has as many quote marks as its opening fence, or before the first line that has fewer (its quote ends there). So the fence of
    // an outer quote does not close the block of an inner quote, and a block of C# in the outer quote, after the inner block, is a block of its own: it is found and reported. (Counted as a line of the inner block, it was
    // neither found nor reported.)
    [Theory]
    [InlineData("> > ```text\n> > x\n> ```csharp\n> var a = 1;\n> ```", 5)]
    [InlineData(">>```text\n>>x\n>```csharp\n>var a = 1;\n>```", 5)]
    [InlineData("> > ```text\n> > x\n> > ```\n> ```csharp\n> var a = 1;\n> ```", 6)]
    [InlineData("> - > ```text\n>   > x\n> - ```csharp\n>   var a = 1;\n>   ```", 5)]
    [InlineData("- > ```text\n  > x\n  ```csharp\n  var a = 1;\n  ```", 5)]
    public void A_block_of_C_sharp_that_follows_a_block_in_a_deeper_quote_is_found_and_reported(string quote, int line)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["second"] = "var b = 2;" };

        var found = CheckPage($"A page.\n\n{quote}\n\n<!-- sample: second -->\n```csharp\nvar b = 2;\n```\n", regions, "second");

        // The block of C# of the quote is the first one, and it is what is wrong; the second is a sample as it should be, and it is still read.
        Assert.Equal(2, found.Blocks);
        var problem = Assert.Single(found.Problems);
        Assert.StartsWith($"page.md:{line}: ", problem, StringComparison.Ordinal);
        OrdinalAssert.Equal(["second"], found.Shown);
    }

    // A fence of a list item that only spaces come before is read as it was: this is the way to give a sample in a list item.
    [Fact]
    public void A_block_of_C_sharp_in_a_list_item_that_spaces_indent_is_a_sample_like_any_other()
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal) { ["step"] = "var a = 1;\n\nvar b = 2;" };

        var found = CheckPage("1. The first step:\n\n   <!-- sample: step -->\n   ```csharp\n   var a = 1;\n\n   var b = 2;\n   ```\n", regions, "step");

        Assert.Equal(1, found.Blocks);
        Assert.Empty(found.Problems);
        OrdinalAssert.Equal(["step"], found.Shown);
    }

    [Fact]
    public void The_documents_that_are_looked_at_are_the_markdown_files_of_the_repository_and_no_copy_that_a_build_made()
    {
        var documents = MarkdownDocumentsUnder(RepositoryRoot);

        foreach (var expected in new[] { "README.md", "CHANGELOG.md", "CONTRIBUTING.md", "docs/getting-started.md", "docs/design/overview.md", "src/Toykhan.Hattat/PACKAGE-README.md", "tests/Toykhan.Hattat.Tests/assets/fonts/README.md" })
        {
            Assert.Contains(expected, documents);
        }

        // The README of the test fonts is also next to the test assembly, where the build copies it; that copy is not a document (the folders are named here, and not read from the
        // list that the search uses, so that taking one off that list is seen).
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "README.md")), "The build does not copy the README of the test fonts any more: this test no longer shows that a copy is left out.");
        Assert.DoesNotContain(documents, document => document.Split('/').Any(part => part is "bin" or "obj" or ".git" or "artifacts" or "node_modules"));
    }

    // Each name that the data of Linguist (languages.yml, version 9.8.2) has for C#: the name of the language and its aliases, and the extensions of its files (see NamesOfCSharp); the names in any
    // case, with backticks or tildes, indented or not, and with words after the name; and names that are near these and are not C#.
    [Theory]
    [InlineData("```c#", true)]
    [InlineData("```csharp", true)]
    [InlineData("```cake", true)]
    [InlineData("```cakescript", true)]
    [InlineData("```cs", true)]
    [InlineData("```csx", true)]
    [InlineData("```linq", true)]
    [InlineData("```cs.pp", true)]
    [InlineData("```C#", true)]
    [InlineData("```CSharp", true)]
    [InlineData("```CakeScript", true)]
    [InlineData("``` csharp", true)]
    [InlineData("```csharp title=\"Program.cs\"", true)]
    [InlineData("```{.cs}", true)]
    [InlineData("````csharp", true)]
    [InlineData("~~~csharp", true)]
    [InlineData("  ```csharp", true)]
    [InlineData("```bash", false)]
    [InlineData("```text", false)]
    [InlineData("```csv", false)]
    [InlineData("```csharpx", false)]
    [InlineData("```cshtml", false)]
    [InlineData("```csproj", false)]
    [InlineData("```fsharp", false)]
    [InlineData("```", false)]
    public void A_fence_names_C_sharp_by_each_of_the_names_that_the_data_of_Linguist_has_for_it(string fence, bool isCSharp)
    {
        var opening = fence.TrimStart();
        var mark = opening[0];
        var closing = new string(mark, opening.TakeWhile(character => character == mark).Count());

        var block = Assert.Single(BlocksOf([fence, "code", closing]));

        Assert.Equal(isCSharp, IsCSharp(block));
        Assert.Equal("code", block.Code);
        Assert.True(block.IsClosed);
    }

    // The line before a fence names a sample as <!-- sample: NAME -->, with one word for the name; any other line before the fence, or no line, names none. (A name that
    // is missing used to be an error of the search itself, and not a block that needs its line.)
    [Theory]
    [InlineData("<!-- sample: readme-example -->", "readme-example")]
    [InlineData("  <!-- sample: first-document -->  ", "first-document")]
    [InlineData("<!-- sample: -->", null)]
    [InlineData("<!-- sample:  -->", null)]
    [InlineData("<!-- sample: two names -->", null)]
    [InlineData("<!-- a sample: name -->", null)]
    [InlineData("sample: name", null)]
    [InlineData("", null)]
    public void The_line_before_a_fence_names_a_sample_or_names_none(string line, string? sample)
    {
        Assert.Equal(sample, MarkerBefore([line, "```csharp"], 1));
        Assert.Null(MarkerBefore(["```csharp"], 0));
    }

    [Fact]
    public void The_blocks_at_the_top_level_are_found_as_a_renderer_of_markdown_finds_them()
    {
        var lines = string.Join(
            '\n',
            "Text with a piece of ```code``` in it.",
            "```a``` is not a fence, and so is not the start of a block.",
            "````markdown",
            "```csharp",
            "var inner = 1;",
            "```",
            "````",
            "  ```cs",
            "  var indented = 2;",
            "    two more spaces",
            "  ```",
            "<!-- sample: tilde -->",
            "~~~csharp",
            "var tilde = 3;",
            "~~~",
            "```csharp",
            "var open = 4;").Split('\n');

        var blocks = BlocksOf(lines);

        // The fence inside a longer fence is code and no block; the indentation of the fence is not part of the code; a fence that is not closed goes on to the end.
        OrdinalAssert.Equal(["markdown", "cs", "csharp", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal("```csharp\nvar inner = 1;\n```", blocks[0].Code);
        Assert.Equal("var indented = 2;\n  two more spaces", blocks[1].Code);
        Assert.Equal("tilde", blocks[2].Sample);
        Assert.Equal("var tilde = 3;", blocks[2].Code);
        Assert.Equal(new[] { 3, 8, 13, 16 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { true, true, true, false }, blocks.Select(block => block.IsClosed).ToArray());
        Assert.Null(blocks[0].Sample);
        Assert.DoesNotContain(blocks, block => block.InContainer);
    }

    // A fence that a quote mark, a list marker or a tab comes before opens a block in a container: it is found, with the language that it names, and there is no code and no sample to read. A fence that only
    // spaces come before is read (a list item may indent its fence with them, and four or more are taken for a fence as well).
    [Theory]
    [InlineData("> ```csharp", "> code", "> ```", "csharp", true)]
    [InlineData(">~~~cs", ">code", ">~~~", "cs", true)]
    [InlineData("> > ```C#", "> > code", "> > ```", "c#", true)]
    [InlineData(">\t>\t```cs", ">\t>\tcode", ">\t>\t```", "cs", true)]
    [InlineData("\t```csharp", "\tcode", "\t```", "csharp", true)]
    [InlineData("  \t```bash", "  \tcode", "  \t```", "bash", true)]
    [InlineData("- ```csharp", "  code", "  ```", "csharp", true)]
    [InlineData("+ ~~~text", "  code", "  ~~~", "text", true)]
    [InlineData("12. ```", "    code", "    ```", "", true)]
    [InlineData("3) ```csharp", "   code", "   ```", "csharp", true)]
    [InlineData("> * ```csharp", ">   code", ">   ```", "csharp", true)]
    [InlineData("-\t```csharp", "\tcode", "\t```", "csharp", true)]
    [InlineData("```csharp", "code", "```", "csharp", false)]
    [InlineData("  ```csharp", "  code", "  ```", "csharp", false)]
    [InlineData("   ~~~cs", "   code", "   ~~~", "cs", false)]
    [InlineData("    ```csharp", "    code", "    ```", "csharp", false)]
    public void A_fence_is_a_block_in_a_container_if_a_quote_mark_or_a_list_marker_or_a_tab_comes_before_it_and_is_read_if_only_spaces_do(string opening, string code, string closing, string language, bool inContainer)
    {
        var block = Assert.Single(BlocksOf(["<!-- sample: some -->", opening, code, closing]));

        Assert.Equal(inContainer, block.InContainer);
        Assert.Equal(language, block.Language);
        Assert.Equal(2, block.Line);
        Assert.True(block.IsClosed);
        Assert.Equal(inContainer ? null : "some", block.Sample);
        Assert.Equal(inContainer ? string.Empty : "code", block.Code);
    }

    // The block of a container ends at its closing fence, which is a line of the container: the lines that come after it are read as any other (the closing fence of a block in a list item is not taken for the opening
    // fence of a block at the top level), and so is the block that comes after one that nothing closes, which covers its opening line only.
    [Fact]
    public void A_block_in_a_container_ends_at_its_closing_fence_and_one_that_nothing_closes_covers_its_opening_line_only()
    {
        var lines = string.Join(
            '\n',
            "- ```bash",
            "  echo one",
            "  ```",
            "```csharp",
            "var a = 1;",
            "```",
            "> ```text",
            "> inside",
            "> ```",
            "- ```cs",
            "  var b = 2;",
            "",
            "```csharp",
            "var c = 3;",
            "```",
            "> ~~~csharp",
            "> var d = 4;",
            "",
            "```csharp",
            "var e = 5;",
            "```").Split('\n');

        var blocks = BlocksOf(lines);

        Assert.Equal(new[] { 1, 4, 7, 10, 13, 16, 19 }, blocks.Select(block => block.Line).ToArray());
        OrdinalAssert.Equal(["bash", "csharp", "text", "cs", "csharp", "csharp", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { true, false, true, true, false, true, false }, blocks.Select(block => block.InContainer).ToArray());
        Assert.Equal(new[] { true, true, true, false, true, false, true }, blocks.Select(block => block.IsClosed).ToArray());
        OrdinalAssert.Equal(["var a = 1;", "var c = 3;", "var e = 5;"], blocks.Where(block => !block.InContainer).Select(block => block.Code));
    }

    // A line of a quote inside the block of a list item is code, and a fence in it does not close the block.
    [Fact]
    public void A_block_in_a_list_item_is_not_closed_by_a_fence_that_has_a_quote_mark()
    {
        var blocks = BlocksOf(["- ```bash", "  > ```", "  echo", "  ```", "```csharp", "var a = 1;", "```"]);

        Assert.Equal(new[] { 1, 5 }, blocks.Select(block => block.Line).ToArray());
        OrdinalAssert.Equal(["bash", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { true, false }, blocks.Select(block => block.InContainer).ToArray());
        Assert.Equal("var a = 1;", blocks[1].Code);
    }

    // The quote marks of a line are counted: a line that has more of them than the opening fence is code in the block, and only a fence that has as many closes it.
    [Fact]
    public void A_fence_in_a_deeper_quote_is_code_in_the_block_of_a_quote_and_does_not_close_it()
    {
        var blocks = BlocksOf(["> ```text", "> > ```", "> x", "> ```", "> ```csharp", "> var a = 1;", "> ```"]);

        OrdinalAssert.Equal(["text", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 5 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { true, true }, blocks.Select(block => block.IsClosed).ToArray());
        Assert.All(blocks, block => Assert.True(block.InContainer));
    }

    // A line that has fewer quote marks than the opening fence is out of the quote of the block, which ends before it with no closing fence; a fence that has as many marks as the block, after that line, is a line of the
    // block that follows (a renderer of markdown reads it so: it is code in the block of C#).
    [Theory]
    [InlineData("> > ```text\n> > x\n> ```csharp\n> var a = 1;\n> ```")]
    [InlineData("> > ```text\n> > x\n> ```csharp\n> var a = 1;\n> > ```\n> ```")]
    public void A_block_in_a_quote_ends_before_a_line_that_has_fewer_quote_marks_than_its_opening_fence(string page)
    {
        var blocks = BlocksOf(page.Split('\n'));

        OrdinalAssert.Equal(["text", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 3 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { false, true }, blocks.Select(block => block.IsClosed).ToArray());
        Assert.All(blocks, block => Assert.True(block.InContainer));
    }

    // A fence that has fewer quote marks than the opening fence closes nothing: it opens a block of its own, in which the lines after it are code (a renderer of markdown reads it so: the block of text ends with its quote,
    // and the fence at the third line opens a block with no language, which goes on to the last line, and in which the line of C# is code).
    [Fact]
    public void A_fence_that_has_fewer_quote_marks_than_the_opening_fence_closes_nothing_and_opens_a_block_of_its_own()
    {
        var blocks = BlocksOf(["> > ```text", "> > x", "> ```", "> ```csharp", "> var a = 1;", "> ```"]);

        OrdinalAssert.Equal(["text", string.Empty], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 3 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { false, true }, blocks.Select(block => block.IsClosed).ToArray());
    }

    // The quote marks of a line are those at its start: a line of text that has a > in it and none at its start is not in a quote, and it ends the block of one.
    [Fact]
    public void A_quote_mark_in_the_text_of_a_line_is_not_a_quote_mark_of_the_line()
    {
        var blocks = BlocksOf(["> ```text", "> x", "a > b", "> ```csharp", "> var a = 1;", "> ```"]);

        OrdinalAssert.Equal(["text", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 4 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { false, true }, blocks.Select(block => block.IsClosed).ToArray());
    }

    // A quote in a list item: a line of the item that has no quote mark is out of the quote, so it ends the block, and its fence, which spaces come before, is read as the fence of a page is.
    [Fact]
    public void A_block_in_a_quote_in_a_list_item_ends_before_a_line_that_has_no_quote_mark()
    {
        var blocks = BlocksOf(["- > ```text", "  > x", "  ```csharp", "  var a = 1;", "  ```"]);

        OrdinalAssert.Equal(["text", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 3 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { true, false }, blocks.Select(block => block.InContainer).ToArray());
        Assert.Equal(new[] { false, true }, blocks.Select(block => block.IsClosed).ToArray());
        Assert.Equal("var a = 1;", blocks[1].Code);
    }

    // Nothing closes the block of the list item (a fence of tildes does not close a fence of backticks): its lines are read as those of a page, so that the fence with a language in it opens a block that its own
    // closing fence closes.
    [Fact]
    public void The_lines_after_a_block_in_a_container_that_nothing_closes_are_read_as_the_lines_of_a_page()
    {
        var blocks = BlocksOf(["- ```text", "  one", "  ~~~csharp", "  var a = 1;", "  ~~~", "", "Text."]);

        OrdinalAssert.Equal(["text", "csharp"], blocks.Select(block => block.Language));
        Assert.Equal(new[] { 1, 3 }, blocks.Select(block => block.Line).ToArray());
        Assert.Equal(new[] { true, false }, blocks.Select(block => block.InContainer).ToArray());
        Assert.Equal(new[] { false, true }, blocks.Select(block => block.IsClosed).ToArray());
        Assert.Equal("var a = 1;", blocks[1].Code);
    }

    [Theory]
    [MemberData(nameof(SampleNames))]
    public async Task Each_sample_runs_and_writes_a_PDF_that_a_reader_opens(string name)
    {
        var output = Path.Combine(Path.GetTempPath(), "hattat-sample-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        try
        {
            await Samples[name](Path.Combine(RepositoryRoot, "tests", "Toykhan.Hattat.Tests", "assets", "fonts"), output);

            var pdfs = Directory.GetFiles(output, "*.pdf");
            Assert.NotEmpty(pdfs);
            foreach (var pdf in pdfs)
            {
                var bytes = File.ReadAllBytes(pdf);
                Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8), $"{Path.GetFileName(pdf)} does not start as a PDF does.");
                using var read = PdfDocument.Open(bytes);
                Assert.True(read.NumberOfPages >= 1);
                Assert.Contains(read.GetPages(), page => page.Text.Length > 0);
            }

            foreach (var png in Directory.GetFiles(output, "*.png"))
            {
                Assert.True(File.ReadAllBytes(png).AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }), $"{Path.GetFileName(png)} is not a PNG file.");
            }
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    // Each number that a page of the documents gives as a limit, a default or a version is compared with the code. Where the library keeps a number
    // to itself (a private constant, or one that is only the way a method behaves), it is found from what the library does, and so what is locked is the
    // behavior that the page describes. A sentence that a line break cuts in two is still the sentence (see Words).
    [Fact]
    public void The_limits_that_the_docs_name_are_those_of_the_code()
    {
        var count = FontCollection.MaxFacesPerFile.ToString(CultureInfo.InvariantCulture);
        var dpi = $"{SkiaImageRenderer.MinDpi.ToString(CultureInfo.InvariantCulture)} to {SkiaImageRenderer.MaxDpi.ToString(CultureInfo.InvariantCulture)}";

        Assert.Equal("256", count);
        AssertSays("docs/fonts.md", $"at most {count} faces");
        AssertSays("docs/output.md", $"from {dpi}");
        AssertSays("docs/output.md", $"at most {(SkiaImageRenderer.MaxPixels / 1_000_000).ToString(CultureInfo.InvariantCulture)} megapixels");
        AssertSays("docs/output.md", $"at most {SkiaDisplayListRenderer.MaxGlyphsPerDraw.ToString(CultureInfo.InvariantCulture)} glyphs");

        // The range of the resolution of an image is said again where the pages name what the version has.
        foreach (var path in new[] { "README.md", "src/Toykhan.Hattat/PACKAGE-README.md", "CHANGELOG.md" })
        {
            AssertSays(path, $"at {dpi} dpi");
        }

        // So is the version of Unicode, which the tables of the library were generated from: each page that names it names that one, wherever it does.
        var unicode = UnicodeProperties.UnicodeVersion;
        foreach (var path in new[] { "README.md", "src/Toykhan.Hattat/PACKAGE-README.md", "CHANGELOG.md", "docs/text-layout.md", "THIRD-PARTY-NOTICES.md" })
        {
            var named = Regex.Matches(Words(path), @"Unicode (?:Character Database |version is )?(\d+\.\d+\.\d+)", RegexOptions.CultureInvariant)
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            Assert.True(named.Count == 1 && string.Equals(named[0], unicode, StringComparison.Ordinal), $"{path} names the Unicode version(s) [{string.Join(", ", named)}], and the tables are those of {unicode}.");
        }

        Assert.True(File.Exists(Path.Combine(RepositoryRoot, "tools", "unicode", $"ucd-{unicode}.sha256")), $"The file of the digests of the data files of Unicode {unicode} (tools/unicode/ucd-{unicode}.sha256, which THIRD-PARTY-NOTICES.md names) is not there.");
    }

    [Fact]
    public void The_weights_and_the_defaults_of_size_and_resolution_that_the_docs_name_are_those_of_the_code()
    {
        var (lowest, highest) = WeightsThatAStyleMayHave();
        var size = new TextStyle { FontFamily = TestCollections.LatinFamily }.Size.ToString(CultureInfo.InvariantCulture);
        var dpi = ResolutionOfAnImageWithoutOne().ToString(CultureInfo.InvariantCulture);
        var range = $"{SkiaImageRenderer.MinDpi.ToString(CultureInfo.InvariantCulture)} to {SkiaImageRenderer.MaxDpi.ToString(CultureInfo.InvariantCulture)}";

        AssertSays("docs/fonts.md", $"is a number from {lowest} to {highest} (`TextStyle.Weight`");
        AssertSays("docs/getting-started.md", $"(`TextStyle.Size`, {size} by default)");
        AssertSays("docs/getting-started.md", $"{dpi} dpi if no dpi is given");
        AssertSays("docs/output.md", $"is from {range} and is {dpi} when it is not given");
    }

    // The rule for a face that has the family, weight and italic of one that is registered is said in the summary of each of the
    // three ways to add a font, in one sentence, and in the page about fonts.
    [Fact]
    public void The_summaries_of_Add_and_AddFile_and_the_fonts_page_state_the_rule_of_duplicate_faces()
    {
        const string Rule = "The first face registered for a family, weight and italic is kept; a later one is ignored.";
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "Toykhan.Hattat", "Fonts", "FontCollection.cs"));
        foreach (var signature in new[] { "public IReadOnlyList<string> Add(Stream stream)", "public IReadOnlyList<string> Add(ReadOnlyMemory<byte> data)", "public IReadOnlyList<string> AddFile(string path)" })
        {
            var at = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(at > 0, signature);
            var summaryStart = source.LastIndexOf("/// <summary>", at, StringComparison.Ordinal);
            var summaryEnd = source.IndexOf("</summary>", summaryStart, StringComparison.Ordinal);
            var summary = source[summaryStart..summaryEnd];
            Assert.True(summaryEnd < at && summary.Contains(Rule, StringComparison.Ordinal), $"The summary of '{signature}' lacks the rule: {Rule}");
        }

        var page = File.ReadAllText(Path.Combine(RepositoryRoot, "docs", "fonts.md"));
        Assert.Contains("the first one registered is kept", page, StringComparison.Ordinal);
        Assert.Contains("\"Noto Sans Bold\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public void The_docs_and_the_samples_hold_nothing_of_this_machine()
    {
        // The folders of a person on Linux, on macOS and on Windows (tools/check-package.sh looks for the same in the libraries of a package).
        var places = new[] { "/home/", "/Users/", "C:\\Users" };
        string[] sample = ["samples/HelloHattat/Program.cs", "samples/HelloHattat/Invoice.cs", "samples/HelloHattat/logo.svg"];
        foreach (var path in MarkdownDocumentsUnder(RepositoryRoot).Concat(sample))
        {
            var text = File.ReadAllText(Path.Combine(RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
            foreach (var place in places)
            {
                Assert.True(!text.Contains(place, StringComparison.Ordinal), $"{path} has '{place}', a folder of a machine.");
            }
        }
    }

    // The sample documents of a public repository are invented, and the pages that show them say so (CONTRIBUTING.md asks the same of sample documents and
    // test data): without the sentence, an order and a shop read as the papers of a real business.
    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/getting-started.md")]
    [InlineData("src/Toykhan.Hattat/PACKAGE-README.md")]
    [InlineData("src/Toykhan.Hattat.Reports/PACKAGE-README.md")]
    [InlineData("docs/reports.md")]
    public void The_pages_that_show_an_example_say_that_the_shop_the_names_and_the_figures_in_it_are_invented(string path)
    {
        const string Sentence = "The shop, the names and the figures in the examples are invented.";

        Assert.True(Words(path).Contains(Sentence, StringComparison.Ordinal), $"{path} shows examples and does not say '{Sentence}'.");
    }

    // The sample program says that its texts are invented, as the pages do.
    [Fact]
    public void The_sample_program_says_that_its_texts_are_invented()
    {
        var says = Words("samples/HelloHattat/Invoice.cs").Contains("The texts are invented.", StringComparison.Ordinal);
        Assert.True(says, "The sample program does not say that its texts are invented.");
    }

    // The Turkish words of the sample program are those of no place (it says that its texts are invented, and the name of a city is not), and they show the letters that only
    // Turkish has: the dotted capital I (U+0130), the dotless i (U+0131), the g with a breve (U+011F) and the s with a cedilla (U+015F).
    [Fact]
    public void The_Turkish_words_of_the_sample_program_have_the_letters_that_only_Turkish_has()
    {
        var match = Regex.Match(Words("samples/HelloHattat/Invoice.cs"), @"Turkish \(([^)]*)\)", RegexOptions.CultureInvariant);

        Assert.True(match.Success, "The sample program has no Turkish words in parentheses after 'Turkish'.");
        var words = match.Groups[1].Value;
        foreach (var letter in new[] { 'İ', 'ı', 'ğ', 'ş' })
        {
            Assert.True(words.Contains(letter), $"The Turkish words of the sample program, '{words}', do not have U+{(int)letter:X4}.");
        }
    }

    // Sentences that the code has left behind are not in the pages: the library never reads the fonts of the system (there is no switch for them), the faces of a font file share
    // one copy of it, and U+0000 is not the only character that is not read back as it was put in.
    [Theory]
    [InlineData("README.md", "system fonts are off by default")]
    [InlineData("docs/fonts.md", "Each face keeps a copy of")]
    [InlineData("docs/fonts.md", "about 100 MB of memory")]
    [InlineData("docs/output.md", "There is one exception")]
    [InlineData("docs/pdf-text-extraction.md", "with one exception")]
    [InlineData("README.md", "SVG, links, rotation and clipping")]
    [InlineData("README.md", "PDF metadata (title, author) and a creation date")]
    [InlineData("src/Toykhan.Hattat/PACKAGE-README.md", "Not in this version: SVG, links, PDF metadata")]
    [InlineData("docs/design/overview.md", "are not built yet")]
    [InlineData("docs/design/overview.md", "are planned")]
    [InlineData("docs/design/overview.md", "Metadata, links and a creation time are not written yet")]
    [InlineData("docs/output.md", "Another format (GIF, SVG,")]
    [InlineData("docs/reports.md", "Dashed lines and underlined text")]
    [InlineData("docs/reports.md", "SVG, QR codes and bar codes. Only PNG, JPEG and WebP pictures are available")]
    public void The_pages_do_not_say_what_the_code_no_longer_does(string path, string sentence)
    {
        Assert.False(Words(path).Contains(sentence, StringComparison.Ordinal), $"{path} still says '{sentence}'.");
    }

    [Theory]
    [InlineData("README.md", "the library never reads the fonts of the system.")]
    [InlineData("docs/fonts.md", "The faces of a file share one copy of it, so a file of 20 MB with five faces takes about 20 MB of memory; a face that is skipped as a duplicate keeps no copy.")]
    [InlineData("docs/output.md", "There are two exceptions")]
    [InlineData("docs/pdf-text-extraction.md", "with two exceptions")]
    [InlineData("README.md", "[docs/lines-and-links.md](docs/lines-and-links.md)")]
    [InlineData("src/Toykhan.Hattat/PACKAGE-README.md", "SVG drawings")]
    [InlineData("docs/images.md", "An EXIF block can say where a photograph was taken")]
    [InlineData("docs/images.md", "A style sheet that is named by `<?xml-stylesheet?>` is not read")]
    [InlineData("docs/output.md", "A link that is put on a page with `Page.AddLink`")]
    [InlineData("docs/getting-started.md", "[lines-and-links.md](lines-and-links.md)")]
    [InlineData("docs/reports.md", "`Underline` and `Strikethrough` of a `Style` draw a line under the text or through it")]
    [InlineData("docs/reports.md", "has parts that are not drawn, or not as the file says")]
    [InlineData("docs/reports.md", "is told only by `Document.Warnings`")]
    [InlineData("docs/lines-and-links.md", "write the name in lower case, or in its ASCII form")]
    [InlineData("docs/reports.md", "A link element in a template. A link is added after `Report.Render`, with `Page.AddLink`")]
    [InlineData("docs/reports.md", "What the fonts need, and which features of the SVG drawings are not drawn, is said by `Document.Warnings`")]
    [InlineData("docs/reports.md", "A dotted or finely dashed outline around every row has a price")]
    [InlineData("src/Toykhan.Hattat.Reports/ReportResult.cs", "about fonts and about the parts of SVG drawings")]
    [InlineData("src/Toykhan.Hattat/Documents/Document.cs", "and about the parts of the SVG drawings on them that are not drawn, is in")]
    [InlineData("samples/HelloHattat/Program.cs", "text in three languages")]
    public void The_pages_say_what_the_code_does(string path, string sentence) => AssertSays(path, sentence);

    // What the page on images says about a style sheet is about the drawings, not about the pictures in the PDF file.
    [Fact]
    public void The_style_sheet_of_a_drawing_is_told_with_the_drawings()
    {
        var page = Words("docs/images.md");
        var from = page.IndexOf("## SVG drawings", StringComparison.Ordinal);
        var to = page.IndexOf("## In the PDF file", StringComparison.Ordinal);
        var told = page.IndexOf("<?xml-stylesheet?>", StringComparison.Ordinal);

        Assert.InRange(told, from, to);
    }

    // What is read back from the file is the source text with two exceptions (U+0000 is not written, and a surrogate that has no pair is read back as U+FFFD), as docs/output.md
    // says (The_pages_say_what_the_code_does locks that page). The comment of SavePdf, which is what a program shows of the method, said that U+0000 was the one exception and
    // told of the surrogate in the next sentence.
    [Fact]
    public void The_comment_of_SavePdf_names_the_two_exceptions_to_the_text_that_is_read_back()
    {
        var comment = CommentOf("src/Toykhan.Hattat/Documents/Document.cs", "public void SavePdf(Stream stream)");

        Assert.False(comment.Contains("one exception", StringComparison.OrdinalIgnoreCase), "The comment of SavePdf still says that there is one exception to the text that is read back.");
        foreach (var part in new[] { "two exceptions", "U+0000", "U+FFFD" })
        {
            Assert.True(comment.Contains(part, StringComparison.Ordinal), $"The comment of SavePdf does not say '{part}'.");
        }
    }

    // The readme of the package is shown on the page of the package on nuget.org, far from the repository: a link that is relative would lead nowhere there.
    // Each link is absolute, and one into the repository names a file that is in it.
    [Theory]
    [InlineData("src/Toykhan.Hattat/PACKAGE-README.md")]
    [InlineData("src/Toykhan.Hattat.Reports/PACKAGE-README.md")]
    public void The_readme_of_a_package_links_only_by_absolute_addresses_and_to_files_that_exist(string path)
    {
        const string Repository = "https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/";
        var text = File.ReadAllText(Path.Combine(RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        var targets = Regex.Matches(text, @"\]\(([^)\s]+)\)").Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(targets);
        foreach (var target in targets)
        {
            Assert.True(target.StartsWith("https://", StringComparison.Ordinal), $"The link '{target}' is not absolute: on nuget.org it leads nowhere.");
            if (target.StartsWith(Repository, StringComparison.Ordinal))
            {
                var file = target[Repository.Length..].Split('#')[0];
                Assert.True(File.Exists(Path.Combine(RepositoryRoot, file.Replace('/', Path.DirectorySeparatorChar))), $"The link '{target}' names a file that the repository does not have.");
            }
        }
    }

    private static string RepositoryRoot { get; } = FindRepositoryRoot();

    // The folder of Toykhan.Hattat.slnx, above the test assembly.
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The folder of Toykhan.Hattat.slnx was not found above the test assembly.");
    }

    // The text of a document (a path from the root of the repository, with /) with each run of white space taken for one space: a sentence that a line break and the
    // indentation of a list cut in two is still the sentence.
    private static string Words(string path) =>
        Regex.Replace(File.ReadAllText(Path.Combine(RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar))), @"\s+", " ", RegexOptions.CultureInvariant);

    // That a document says a sentence (see Words); the message names the document and the sentence.
    private static void AssertSays(string path, string sentence) =>
        Assert.True(Words(path).Contains(sentence, StringComparison.Ordinal), $"{path} does not say '{sentence}': the page and the code differ.");

    // The comment of a member of the library, as the source has it: the lines of /// that stand just above its signature, with the marks of the comment taken off and each
    // run of white space taken for one space, so that a sentence that a line break cuts in two is still the sentence (see Words). The file of XML that the build makes from the
    // comments has the same text.
    private static string CommentOf(string path, string signature)
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        var at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at > 0, $"{path} has no member '{signature}'.");

        // The piece after the last line break is the indentation of the signature; the lines before it are those of the comment while they begin with ///.
        var lines = source[..at].Split('\n');
        var comment = new List<string>();
        for (var i = lines.Length - 2; i >= 0 && lines[i].TrimStart().StartsWith("///", StringComparison.Ordinal); i--)
        {
            comment.Insert(0, lines[i].TrimStart()[3..]);
        }

        Assert.True(comment.Count > 0, $"The member '{signature}' of {path} has no comment above it.");
        return Regex.Replace(string.Join(' ', comment), @"\s+", " ", RegexOptions.CultureInvariant).Trim();
    }

    // The lowest and the highest weight that a style may have, found from what the library does: a weight outside them is refused when a text is laid out. The limits are the
    // library's own (it does not give them to a caller), so the edge of the weights that are accepted is looked for by halving the distance to a weight that is refused.
    private static (int Lowest, int Highest) WeightsThatAStyleMayHave()
    {
        using var fonts = TestCollections.LatinArabic();

        bool Accepted(int weight)
        {
            try
            {
                TextLayout.Create("a", new TextStyle { FontFamily = TestCollections.LatinFamily, Weight = weight }, fonts);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        // The weights that are accepted are one run of whole numbers, and 400 (the default) is in it; the ends of the range of an int are not.
        Assert.True(Accepted(400), "The weight 400, which is the default, is refused.");
        Assert.False(Accepted(int.MinValue), "The weight int.MinValue is accepted.");
        Assert.False(Accepted(int.MaxValue), "The weight int.MaxValue is accepted.");

        int refused = int.MinValue, accepted = 400;
        while ((long)accepted - refused > 1)
        {
            var middle = (int)(((long)refused + accepted) / 2);
            if (Accepted(middle))
            {
                accepted = middle;
            }
            else
            {
                refused = middle;
            }
        }

        var lowest = accepted;
        refused = int.MaxValue;
        accepted = 400;
        while ((long)refused - accepted > 1)
        {
            var middle = (int)(((long)refused + accepted) / 2);
            if (Accepted(middle))
            {
                accepted = middle;
            }
            else
            {
                refused = middle;
            }
        }

        return (lowest, accepted);
    }

    // The resolution that RenderPage takes when it is given none, found from the image that it makes: a page that is one inch (72 points) wide is as many pixels wide as the
    // resolution is dots to the inch. The image of the overload with a stream is the same, and so is the image of the resolution that was found.
    private static int ResolutionOfAnImageWithoutOne()
    {
        using var fonts = TestCollections.LatinArabic();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        document.AddPage(new PageSize(Length.Pt(72), Length.Pt(72)), Length.Zero);

        var image = document.RenderPage(0);
        using var stream = new MemoryStream();
        document.RenderPage(0, stream);
        Assert.Equal(image, stream.ToArray());

        // The width of a PNG file is at byte 16: after the 8 bytes of the signature and the 8 of the header of the first chunk (its length and the name IHDR).
        var width = BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16, 4));
        Assert.Equal(image, document.RenderPage(0, width));
        return width;
    }

    // A block of code in a document: the line of its opening fence (counted from 1), the language that the fence names in lower case ("" if it names none), the sample that the
    // line before the fence names (<!-- sample: NAME -->) or null, the code between the fences without the indentation of the opening one, and whether a closing fence was found.
    // A block in a quote or a list item (a quote mark, a list marker or a tab comes before its fence) is only found, and not read: InContainer is true, there is no sample and no code.
    private sealed record Block(int Line, string Language, string? Sample, string Code, bool IsClosed, bool InContainer = false);

    // What CheckBlocksOfDocuments found: what is wrong (a sentence for each), the samples that the documents show, and how many blocks of C# there are.
    private sealed record Findings(List<string> Problems, HashSet<string> Shown, int Blocks);

    private static bool IsCSharp(Block block) => NamesOfCSharp.Contains(block.Language, StringComparer.Ordinal);

    // What is wrong with the blocks of C# in the markdown files under a folder. A block of C# needs its line, its region, an entry in the samples that are run, and the same
    // text as its region, and may be shown once; it stands at the top level of the page (a list item may indent its fence with spaces, but a quote mark, a list marker or a tab
    // before the fence makes a block that is not read); a file that has a block of C# has to be one with LF, because the blocks are compared as they are. The regions are those of
    // the samples (by name), and run is the names of the samples that are run.
    private static Findings CheckBlocksOfDocuments(string root, IReadOnlyDictionary<string, string> regions, IEnumerable<string> run)
    {
        var problems = new List<string>();
        var shown = new HashSet<string>(StringComparer.Ordinal);
        var runnable = new HashSet<string>(run, StringComparer.Ordinal);
        var blocks = 0;
        foreach (var path in MarkdownDocumentsUnder(root))
        {
            var lines = File.ReadAllText(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar))).Split('\n');
            var blocksOfCSharp = BlocksOf(lines).Where(IsCSharp).ToList();
            if (blocksOfCSharp.Count > 0 && lines.Any(line => line.Contains('\r')))
            {
                problems.Add($"{path}: the page has a carriage return, and the blocks of C# are compared as they are; the repository keeps its files with LF.");
            }

            foreach (var block in blocksOfCSharp)
            {
                blocks++;
                var where = $"{path}:{block.Line}";
                if (block.InContainer)
                {
                    problems.Add($"{where}: a block of C# with a quote mark, a list marker or a tab before its fence is not read; put the fence on a line of its own at the top level of the page (in a list item, spaces may indent it).");
                }
                else if (block.Sample is not { } name)
                {
                    problems.Add($"{where}: a block of C# needs the line '<!-- sample: NAME -->' just before it.");
                }
                else if (!block.IsClosed)
                {
                    problems.Add($"{where}: the block is not closed.");
                }
                else if (!regions.TryGetValue(name, out var region))
                {
                    problems.Add($"{where}: no region '// <sample {name}>' in this file.");
                }
                else
                {
                    if (!string.Equals(region, block.Code, StringComparison.Ordinal))
                    {
                        problems.Add($"{where}: the block '{name}' is not the region of the test.{Environment.NewLine}--- document{Environment.NewLine}{block.Code}{Environment.NewLine}--- test{Environment.NewLine}{region}");
                    }

                    if (!runnable.Contains(name))
                    {
                        problems.Add($"{where}: '{name}' has a region but no entry in Samples, so it is not run.");
                    }

                    if (!shown.Add(name))
                    {
                        problems.Add($"{where}: the sample '{name}' is shown twice.");
                    }
                }
            }
        }

        return new Findings(problems, shown, blocks);
    }

    // What the lock finds in a page that is the only document of a folder made for it (page.md). The regions are those of the samples that the page may name, and run is the names of the samples that are run.
    private static Findings CheckPage(string page, IReadOnlyDictionary<string, string>? regions = null, params string[] run)
    {
        var root = Directory.CreateTempSubdirectory("hattat-docs-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "page.md"), page);
            return CheckBlocksOfDocuments(root, regions ?? new Dictionary<string, string>(StringComparer.Ordinal), run);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // The markdown files under a folder, as paths from it with / (the way a message names a document), in order. A folder that holds what a build makes is not looked into.
    private static List<string> MarkdownDocumentsUnder(string root)
    {
        var found = new List<string>();

        void Visit(string directory)
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetExtension(file), ".md", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
                }
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                if (!FoldersWithoutDocuments.Contains(Path.GetFileName(child), StringComparer.Ordinal))
                {
                    Visit(child);
                }
            }
        }

        Visit(root);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    // The blocks of code of a document, as CommonMark has them: a fence is three or more backticks or tildes, which spaces may come before; the block goes on to a line of the same mark, as many times or more,
    // and nothing else, or to the end of the document if there is none; what is between is code, whatever it looks like, so a fence inside another is no block. The information after the fence of backticks has
    // no backtick (```like``` this is a piece of code in a line of text). Where the lock is not a renderer of markdown:
    // - It takes any number of spaces before a fence. A renderer takes four at the top level for an indented block of code, and in a list item for a fence; the lines of a page do not say which of the two it is.
    // - A fence that only spaces come before ends where a fence at the top level does, at the end of the document if nothing closes it; a renderer ends the block of a list item with the item, so a block of C# after
    //   a block that a list item leaves open is one that the lock does not find.
    // - A fence that a quote mark, a list marker or a tab comes before opens a block in a quote or a list item. It is found and not read: what the
    //   container takes off each line of the code is not known here, so there is no code and no sample (InContainer). A tab at the top level of the
    //   page makes an indented block of code and no fence for a renderer; the lock takes it for one all the same, and so reports more than it has to,
    //   not less. A line of the container that has the same fence closes it (see EndOfBlockInContainer); if the container ends before there is one,
    //   the block covers its opening line only.
    // - A container is read roughly, so a block in one may end early or late. The quote marks of a line are counted, so the depth of a quote is known; the width of the indentation of a list item is not, and the items of a
    //   list in a quote are not told apart. A block of C# that lies between the end that the lock finds for such a block and the end that a renderer finds for it is not found.
    // - A block that a page writes in HTML (<pre>) is not read.
    private static List<Block> BlocksOf(string[] lines)
    {
        var blocks = new List<Block>();
        for (var i = 0; i < lines.Length; i++)
        {
            var opening = OpeningFence.Match(lines[i]);
            if (!opening.Success)
            {
                continue;
            }

            var fence = opening.Groups["fence"].Value;
            var info = opening.Groups["info"].Value;
            if (fence[0] == '`' && info.Contains('`'))
            {
                continue;
            }

            var prefix = opening.Groups["prefix"].Value;
            if (prefix.Any(character => character != ' '))
            {
                // The quote marks before the fence are the depth of the block. Its closing fence has as many of them (a list item has none: a line of a quote in the block of a list item is code).
                var depth = prefix.Count(character => character == '>');
                var containerClosing = new Regex($"^[ \\t>]*{Regex.Escape(fence[..1])}{{{fence.Length},}}[ \\t]*$", RegexOptions.CultureInvariant);
                var (last, isClosed) = EndOfBlockInContainer(lines, i, depth, containerClosing);
                blocks.Add(new Block(i + 1, LanguageOf(info), null, string.Empty, isClosed, InContainer: true));
                i = last;
                continue;
            }

            var closing = new Regex($"^ *{Regex.Escape(fence[..1])}{{{fence.Length},}} *$", RegexOptions.CultureInvariant);
            var end = i + 1;
            while (end < lines.Length && !closing.IsMatch(lines[end]))
            {
                end++;
            }

            var code = string.Join('\n', lines[(i + 1)..end].Select(line => WithoutIndent(line, prefix.Length)));
            blocks.Add(new Block(i + 1, LanguageOf(info), MarkerBefore(lines, i), code, end < lines.Length));
            i = end;
        }

        return blocks;
    }

    // The closing fence of a block that a quote or a list item holds. Given are the line of the opening fence and the number of quote marks before it (depth). The closing fence is the first line of the container that has exactly
    // depth quote marks and then the mark of the fence as many times or more, and nothing else (a line that has more quote marks is code in the block, and what it holds closes nothing). A line of a quote has depth quote marks or more,
    // and the first line that has fewer ends the search, for the quote of the block ends there; a line of a list item is blank or starts with a space or a tab, whatever the width of its indentation (a blank line ends a quote, and does
    // not end a list item), and the first line that is none of this ends the search. Gives the line of the closing fence, or the line of the opening fence if nothing closes the block: a renderer ends such a block where its
    // container ends, and what the lock takes for that place may be a line too far, so what comes after the opening fence is looked at as the lines of a page are.
    private static (int Last, bool IsClosed) EndOfBlockInContainer(string[] lines, int opening, int depth, Regex closing)
    {
        for (var end = opening + 1; end < lines.Length && IsLineOfContainer(lines[end], depth); end++)
        {
            if (QuoteMarksAtStartOf(lines[end]) == depth && closing.IsMatch(lines[end]))
            {
                return (end, true);
            }
        }

        return (opening, false);
    }

    private static bool IsLineOfContainer(string line, int depth) =>
        depth > 0 ? QuoteMarksAtStartOf(line) >= depth : line.Length == 0 || line[0] is ' ' or '\t';

    // The quote marks of a line: the > characters among the spaces and tabs at its start, before its first other character. A > further on in the text of the line is no quote mark.
    private static int QuoteMarksAtStartOf(string line)
    {
        var marks = 0;
        foreach (var character in line)
        {
            if (character == '>')
            {
                marks++;
            }
            else if (character is not (' ' or '\t'))
            {
                break;
            }
        }

        return marks;
    }

    // The language that the information of a fence names: its first word, in lower case, without the braces and the dot of the form {.cs}.
    private static string LanguageOf(string information)
    {
        var word = information.TrimStart(' ', '\t', '{', '.');
        var length = 0;
        while (length < word.Length && (char.IsAsciiLetterOrDigit(word[length]) || word[length] is '#' or '+' or '-' or '_'))
        {
            length++;
        }

        return word[..length].ToLowerInvariant();
    }

    // The line without the spaces that the opening fence is indented by (at most that many).
    private static string WithoutIndent(string line, int indent)
    {
        var spaces = 0;
        while (spaces < indent && spaces < line.Length && line[spaces] == ' ')
        {
            spaces++;
        }

        return line[spaces..];
    }

    // The name in the line just before the fence, or null.
    private static string? MarkerBefore(string[] lines, int fence)
    {
        if (fence == 0)
        {
            return null;
        }

        var marker = Regex.Match(lines[fence - 1].Trim(), @"^<!-- sample: (\S+) -->$", RegexOptions.CultureInvariant);
        return marker.Success ? marker.Groups[1].Value : null;
    }

    // The regions of this file: the lines between the marker lines, without the indentation of the first marker line.
    private static Dictionary<string, string> RegionsOf(string source)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart(' ');
            if (!trimmed.StartsWith("// <sample ", StringComparison.Ordinal) || !trimmed.EndsWith('>'))
            {
                continue;
            }

            var indent = lines[i].Length - trimmed.Length;
            var name = trimmed["// <sample ".Length..^1];
            var body = new List<string>();
            i++;
            while (i < lines.Length && lines[i].Trim() != "// </sample>")
            {
                var line = lines[i];
                if (line.Length == 0)
                {
                    body.Add(string.Empty);
                }
                else
                {
                    Assert.True(line.Length >= indent && line[..indent].All(c => c == ' '), $"The region '{name}' has a line that is indented less than its first marker.");
                    body.Add(line[indent..]);
                }

                i++;
            }

            Assert.True(i < lines.Length, $"The region '{name}' is not closed.");
            Assert.True(regions.TryAdd(name, string.Join('\n', body)), $"The region '{name}' is in the file twice.");
        }

        return regions;
    }

    // ---- the samples. What is between the marker lines is what the documents show; the lines around it are the frame of a method. ----

    private static Task ReadmeExample(string fontFolder, string outputFolder)
    {
        // <sample readme-example>
        // fontFolder is the folder that holds the font files, and outputFolder is where the files are written.
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf"));
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4, Length.Mm(20));

        var title = page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Order summary",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 20, Weight = 700 },
        });
        var ruleY = title.Height + Length.Mm(2);
        page.AddLine(Length.Zero, ruleY, page.ContentWidth, ruleY, Length.Mm(0.5), Color.FromHex("#1F3A5F"));
        page.AddText(new TextBox
        {
            Y = ruleY + Length.Mm(4),
            Width = page.ContentWidth,
            Text = "Order 481 for Hattat Books (مكتبة الخطاط): two books, 45.50 in total.",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 12 },
        });

        using (var pdf = File.Create(Path.Combine(outputFolder, "order.pdf")))
        {
            document.SavePdf(pdf);
        }

        File.WriteAllBytes(Path.Combine(outputFolder, "order.png"), document.RenderPage(0, dpi: 144));
        // </sample>

        // The example is what a reader copies: the fonts have what it prints, and nothing is reported about it.
        Assert.Empty(document.Warnings);
        return Task.CompletedTask;
    }

    private static Task PackageReadme(string fontFolder, string outputFolder)
    {
        // <sample package-readme>
        // fontFolder is the folder that holds the font files, and outputFolder is where the file is written.
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf"));
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4, Length.Mm(20));
        page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Hello, Hattat (مرحبا)",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 20 },
        });

        using var pdf = File.Create(Path.Combine(outputFolder, "hello.pdf"));
        document.SavePdf(pdf);
        // </sample>

        // The example is what a reader copies: the fonts have what it prints, and nothing is reported about it.
        Assert.Empty(document.Warnings);
        return Task.CompletedTask;
    }

    private static Task FirstDocument(string fontFolder, string outputFolder)
    {
        // <sample first-document>
        // 1. The fonts. The application supplies them; the library does not look at the fonts of the system.
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf"));
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");

        // 2. A document, and a page of it: A4 with a margin of 20 mm on every side.
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A4, Length.Mm(20));

        // 3. A box of text. X and Y are measured from the top left corner of the content area, and y grows downward.
        var title = page.AddText(new TextBox
        {
            X = Length.Zero,
            Y = Length.Zero,
            Width = page.ContentWidth,
            Text = "Order summary",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 20, Weight = 700 },
        });

        // 4. A line and a rectangle. What is added later is drawn over what was added before.
        var ruleY = title.Height + Length.Mm(2);
        page.AddLine(Length.Zero, ruleY, page.ContentWidth, ruleY, Length.Mm(0.5), Color.FromHex("#1F3A5F"));
        page.AddRectangle(new Rectangle
        {
            X = Length.Zero,
            Y = ruleY + Length.Mm(4),
            Width = page.ContentWidth,
            Height = Length.Mm(14),
            Fill = Color.FromHex("#F2F2F2"),
            Stroke = Color.FromHex("#B8B8B8"),
            StrokeWidth = Length.Mm(0.3),
        });
        page.AddText(new TextBox
        {
            X = Length.Mm(3),
            Y = ruleY + Length.Mm(7),
            Width = page.ContentWidth - Length.Mm(6),
            Text = "Shop: مكتبة الخطاط",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 12 },
        });

        // 5. What the library has to say about the fonts: a character that no font has, a weight that was not registered, and so on.
        foreach (var warning in document.Warnings)
        {
            Console.WriteLine($"{warning.Kind}: {warning.Message}");
        }

        // 6. The output: a PDF in a stream, and a page as a PNG image.
        using (var pdf = File.Create(Path.Combine(outputFolder, "order.pdf")))
        {
            document.SavePdf(pdf);
        }

        File.WriteAllBytes(Path.Combine(outputFolder, "order.png"), document.RenderPage(0, dpi: 144));
        // </sample>

        // Step 5 loops over the warnings of the document; with the three fonts of the example there are none.
        Assert.Empty(document.Warnings);
        return Task.CompletedTask;
    }

    private static Task MeasureAndPlace(string fontFolder, string outputFolder)
    {
        // <sample measure-and-place>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

        // AddText lays the text out at once and gives the layout back, so that the next box can be put under this one.
        var y = Length.Zero;
        foreach (var text in new[] { "The first paragraph is a few words long.", "The second one is long enough to need more than one line of this narrow box, so it wraps." })
        {
            var layout = page.AddText(new TextBox { Y = y, Width = Length.Mm(60), Text = text, Style = style });
            Console.WriteLine($"{layout.LineCount} line(s), {layout.Height.Millimetres:0.0} mm high");
            y += layout.Height + Length.Mm(3);
        }

        // A box with a height prints the lines that fit in it and ends the last with an ellipsis; the layout says that it cut the text.
        var cut = page.AddText(new TextBox
        {
            Y = y,
            Width = Length.Mm(60),
            Height = Length.Mm(10),
            Text = "A box that is lower than its text is cut where the next line would not fit.",
            Style = style,
        });
        Console.WriteLine($"cut: {cut.IsTruncated}");

        using (var pdf = File.Create(Path.Combine(outputFolder, "layout.pdf")))
        {
            document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says of the box with a height: the layout says that it cut the text, and what it keeps is no higher than the box.
        Assert.True(cut.IsTruncated);
        Assert.True(cut.LineCount >= 1 && cut.Height.Points <= Length.Mm(10).Points, $"The box of 10 mm keeps {cut.LineCount} line(s) that are {cut.Height.Millimetres} mm high.");
        return Task.CompletedTask;
    }

    private static Task Warnings(string fontFolder, string outputFolder)
    {
        // <sample warnings>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");
        var style = new TextStyle { FontFamily = "Noto Sans", Weight = 700 };
        const string text = "Latin and Arabic: مكتبة";

        // By default a character that no font has is drawn as the placeholder glyph of its font, and reported. Here the Arabic letters
        // are missing, and the bold weight was not registered, so the regular face stands in for it.
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        page.AddText(new TextBox { Width = page.ContentWidth, Text = text, Style = style });
        foreach (var warning in document.Warnings)
        {
            Console.WriteLine($"{warning.Kind}: {warning.Message}");
        }

        // The other choices: an exception, or the placeholder without a word.
        var strict = new Document(new DocumentOptions { Fonts = fonts, MissingGlyphs = MissingGlyphBehavior.ThrowException });
        try
        {
            strict.AddPage(PageSize.A5, Length.Mm(15)).AddText(new TextBox { Width = Length.Mm(100), Text = text, Style = style });
        }
        catch (HattatFontException error)
        {
            Console.WriteLine(error.Message);
        }

        using (var pdf = File.Create(Path.Combine(outputFolder, "warnings.pdf")))
        {
            document.SavePdf(pdf);
        }
        // </sample>

        // What the comments of the sample say. The Arabic letters are missing and the bold weight was not registered, and those two are what is reported (a report
        // for each different letter that is missing, and one for the face that stands in for the weight).
        Assert.Equal(
            new[] { HattatWarningKind.MissingGlyph, HattatWarningKind.FontWeightSubstituted },
            document.Warnings.Select(warning => warning.Kind).Distinct().Order().ToArray());
        Assert.Equal(1, document.Warnings.Count(warning => warning.Kind == HattatWarningKind.FontWeightSubstituted));

        // The other choice, the exception, is what the try block caught: the text was not put on the page, and nothing was reported for it. The same call throws again.
        Assert.Single(strict.Pages);
        Assert.Empty(strict.Pages[0].BuildDisplayList().Items);
        Assert.Empty(strict.Warnings);
        Assert.Throws<HattatFontException>(() => strict.Pages[0].AddText(new TextBox { Width = Length.Mm(100), Text = text, Style = style }));
        return Task.CompletedTask;
    }

    private static Task DocumentInformation(string fontFolder, string outputFolder)
    {
        // <sample document-information>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions
        {
            Fonts = fonts,
            Title = "Order 481",
            Author = "Book Corner",
            // 09:30 at three hours ahead of UTC: the file has 06:30 UTC.
            Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
        });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Order 481",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 18 },
        });

        using var pdf = File.Create(Path.Combine(outputFolder, "order-481.pdf"));
        document.SavePdf(pdf);
        // </sample>

        return Task.CompletedTask;
    }

    private static Task Underline(string fontFolder, string outputFolder)
    {
        // <sample underline>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        var title = page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Invoice 481",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 18, Underline = true },
        });
        page.AddText(new TextBox
        {
            Y = title.Height + Length.Mm(3),
            Width = page.ContentWidth,
            Text = "Price before the discount: 24.00",
            Style = new TextStyle { FontFamily = "Noto Sans", Strikethrough = true },
        });

        using var pdf = File.Create(Path.Combine(outputFolder, "underline.pdf"));
        document.SavePdf(pdf);
        // </sample>

        return Task.CompletedTask;
    }

    private static Task LinePatterns(string fontFolder, string outputFolder)
    {
        // <sample line-patterns>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        var ink = Color.FromHex("#1F3A5F");

        page.AddLine(Length.Zero, Length.Zero, page.ContentWidth, Length.Zero, Length.Mm(0.5), ink, LinePattern.Dashed);
        page.AddLine(Length.Zero, Length.Mm(4), page.ContentWidth, Length.Mm(4), Length.Mm(0.5), ink, LinePattern.Dotted);
        page.AddLine(Length.Zero, Length.Mm(8), page.ContentWidth, Length.Mm(8), Length.Mm(0.5), ink, LinePattern.Custom(Length.Mm(6), Length.Mm(1)));
        page.AddRectangle(new Rectangle
        {
            Y = Length.Mm(12),
            Width = page.ContentWidth,
            Height = Length.Mm(30),
            Stroke = ink,
            StrokeWidth = Length.Mm(0.5),
            StrokePattern = LinePattern.Dashed,
        });
        page.AddText(new TextBox
        {
            X = Length.Mm(3),
            Y = Length.Mm(15),
            Width = page.ContentWidth - Length.Mm(6),
            Text = "Cut here and send the slip back with the books.",
            Style = new TextStyle { FontFamily = "Noto Sans" },
        });

        using var pdf = File.Create(Path.Combine(outputFolder, "patterns.pdf"));
        document.SavePdf(pdf);
        // </sample>

        return Task.CompletedTask;
    }

    private static Task Links(string fontFolder, string outputFolder)
    {
        // <sample links>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        var text = page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Track your order",
            Style = new TextStyle { FontFamily = "Noto Sans", Color = Color.FromHex("#1F3A5F"), Underline = true },
        });

        // The link draws nothing: it is put over the text that says where it leads.
        page.AddLink(new LinkArea { Width = text.Width, Height = text.Height, Uri = "https://bookshop.example/orders/481" });

        using var pdf = File.Create(Path.Combine(outputFolder, "links.pdf"));
        document.SavePdf(pdf);
        // </sample>

        return Task.CompletedTask;
    }

    private static async Task SaveAndRender(string fontFolder, string outputFolder)
    {
        // <sample save-and-render>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var document = new Document(new DocumentOptions { Fonts = fonts });
        for (var number = 1; number <= 3; number++)
        {
            var page = document.AddPage(PageSize.A5, Length.Mm(15));
            page.AddText(new TextBox
            {
                Width = page.ContentWidth,
                Text = $"Page {number}",
                Style = new TextStyle { FontFamily = "Noto Sans", Size = 18 },
            });
        }

        // SavePdf makes the whole file in memory and then writes it to the stream: nothing is written if the file cannot be made.
        using (var pdf = File.Create(Path.Combine(outputFolder, "whole.pdf")))
        {
            document.SavePdf(pdf);
        }

        // SavePdfAsync writes page by page and lets the bytes of a page go once they are written. The progress is told how many pages
        // are done. For a web response, whose body does not allow synchronous writes, use this one.
        var progress = new Progress<int>(done => Console.WriteLine($"{done} page(s) written"));
        await using (var pdf = File.Create(Path.Combine(outputFolder, "paged.pdf")))
        {
            await document.SavePdfAsync(pdf, progress: progress);
        }

        // A page as a PNG image (pages count from 0): 96 dpi if no dpi is given.
        File.WriteAllBytes(Path.Combine(outputFolder, "page-1.png"), document.RenderPage(0, 144));
        // </sample>

        // Both ways of saving give a file of the three pages.
        foreach (var name in new[] { "whole.pdf", "paged.pdf" })
        {
            using var read = PdfDocument.Open(File.ReadAllBytes(Path.Combine(outputFolder, name)));
            Assert.Equal(3, read.NumberOfPages);
        }
    }

    private static Task Threads(string fontFolder, string outputFolder)
    {
        // <sample threads>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        // A document is set up on one thread...
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        page.AddText(new TextBox { Width = page.ContentWidth, Text = "Written from four threads", Style = new TextStyle { FontFamily = "Noto Sans" } });

        // ...and when it is complete it may be saved and drawn from many threads at once. Every call gives the same bytes.
        var files = new byte[4][];
        Parallel.For(0, files.Length, index =>
        {
            using var stream = new MemoryStream();
            document.SavePdf(stream);
            files[index] = stream.ToArray();
        });

        File.WriteAllBytes(Path.Combine(outputFolder, "threads.pdf"), files[0]);
        // </sample>

        // Every call gave the same bytes, and the bytes that a call gives when it is alone. (That the calls really overlap in time, and that none of them
        // changes what another gives, is what PdfOutputTests.Output_of_one_finished_document_from_many_threads_gives_what_a_call_of_its_own_gives shows, with
        // a barrier; this sample says what its readers do, and what it says of the result is checked here.)
        using var alone = new MemoryStream();
        document.SavePdf(alone);
        var expected = alone.ToArray();
        Assert.NotEmpty(expected);
        Assert.All(files, file => Assert.Equal(expected, file));
        return Task.CompletedTask;
    }

    private static Task RegisterFonts(string fontFolder, string outputFolder)
    {
        // <sample register-fonts>
        using var fonts = new FontCollection();

        // A font is added from a file, from bytes or from a stream. The result is the list of the families that the call registered.
        var regular = fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));                  // ["Noto Sans"]
        fonts.Add(File.ReadAllBytes(Path.Combine(fontFolder, "NotoSans-Bold.ttf")));
        using (var arabic = File.OpenRead(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf")))
        {
            fonts.Add(arabic);
        }

        // A face with the family, weight and style of one that is registered already is ignored; the first stays. Nothing is thrown, and
        // the list of families is empty.
        var again = fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));                    // []
        Console.WriteLine($"{regular.Count} family at first, {again.Count} the second time");

        // Characters that the requested family has no glyph for are looked up in the fallback chain, in this order.
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");
        Console.WriteLine(string.Join(", ", fonts.Families));                                           // Noto Sans, Noto Sans Arabic

        // Bold is its own face (weight 700); italic would be another. A style that has no face is reported and never made up.
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(15));
        page.AddText(new TextBox
        {
            Width = page.ContentWidth,
            Text = "Bold, from its own face",
            Style = new TextStyle { FontFamily = "noto sans", Weight = 700 },                           // family names ignore case
        });

        using (var pdf = File.Create(Path.Combine(outputFolder, "fonts.pdf")))
        {
            document.SavePdf(pdf);
        }
        // </sample>

        // What the comments of the sample say: the families that the first call registered, none for the face that was there already, and the families in the order of
        // their first registration. "noto sans" found the family, and weight 700 its own face (nothing is reported about the family or the weight).
        OrdinalAssert.Equal(["Noto Sans"], regular);
        Assert.Empty(again);
        OrdinalAssert.Equal(["Noto Sans", "Noto Sans Arabic"], fonts.Families);
        Assert.Empty(document.Warnings);
        return Task.CompletedTask;
    }

    // ---- the samples of the reports (docs/reports.md and the readme of the package of the reports) --------------------------------

    private static Task ReportList(string fontFolder, string outputFolder)
    {
        // <sample report-list>
        // The fonts are those of the application, as for a document: a report is laid out with them.
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

        // The template: an A5 page with margins of 15 mm, and one section, the detail, which is printed once for each row.
        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        new ColumnElement { Column = "title", Width = Length.Mm(80), Height = Length.Mm(6), Style = style },
                        new ColumnElement
                        {
                            Column = "copies",
                            X = Length.Mm(85),
                            Width = Length.Mm(20),
                            Height = Length.Mm(6),
                            Style = style,
                            Align = TextAlign.Right,
                        },
                    ],
                },
            ],
        };

        // The data: the names of the columns, and a row for each book with a value for each column, in the order of the columns.
        var data = new ReportData(
            ["title", "copies"],
            [
                ["Atlas of Quiet Harbours", 2],
                ["Bread and Binding", 1],
                ["Clockwork Orchard", 3],
            ]);

        // Render checks the template, reads the rows once and gives a document, which is saved as any other.
        var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
        using (var pdf = File.Create(Path.Combine(outputFolder, "books.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says: one page, the three rows in the order in which the data gives them, and nothing to report.
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
        Assert.Single(result.Document.Pages);
        var text = Assert.Single(TextOfPages(Path.Combine(outputFolder, "books.pdf")));
        var at = new[] { "Atlas of Quiet Harbours", "Bread and Binding", "Clockwork Orchard" }
            .Select(title => text.IndexOf(title, StringComparison.Ordinal)).ToArray();
        Assert.True(at[0] >= 0 && at[0] < at[1] && at[1] < at[2], text);
        return Task.CompletedTask;
    }

    private static Task ReportOrders(string fontFolder, string outputFolder)
    {
        // <sample report-orders>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
        fonts.SetFallback("Noto Sans");
        var text = new TextStyle { FontFamily = "Noto Sans", Size = 10 };
        var bold = text with { Weight = 700 };

        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(12),
            MarginTop = Length.Mm(12),
            MarginRight = Length.Mm(12),
            MarginBottom = Length.Mm(12),

            // The rows are grouped by order. Inside an order they are put in order by title.
            Groups = [new ReportSortKey("order")],
            Sorting = [new ReportSortKey("title")],
            Sections =
            [
                // At the top of every page.
                new ReportSection
                {
                    Kind = ReportSectionKind.PageHeader,
                    Height = Length.Mm(8),
                    Elements = [new StaticTextElement { Text = "Harbourside Books", Width = Length.Mm(124), Height = Length.Mm(6), Style = text }],
                },

                // The head of each order (group level 1). It starts a page, and it is printed again on every page that its order goes on to.
                // The address is a box that grows with its lines, and pushes down what is under it.
                new ReportSection
                {
                    Kind = ReportSectionKind.GroupHeader,
                    GroupLevel = 1,
                    Height = Length.Mm(26),
                    StartOnNewPage = true,
                    RepeatOnEveryPage = true,
                    Elements =
                    [
                        // A grey band behind the head, and a vertical line between its labels and its values; both stretch when the address grows.
                        new RectangleElement
                        {
                            Width = Length.Mm(124),
                            Height = Length.Mm(23),
                            Fill = Color.FromHex("#F0F0F0"),
                            StretchToSection = true,
                        },
                        new LineElement
                        {
                            X = Length.Mm(20),
                            Orientation = LineOrientation.Vertical,
                            Length = Length.Mm(20),
                            Thickness = Length.Pt(0.5),
                            Color = Color.FromHex("#808080"),
                            StretchToSection = true,
                        },
                        new StaticTextElement { Text = "Order", Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                        new ColumnElement { Column = "order", X = Length.Mm(22), Width = Length.Mm(60), Height = Length.Mm(6), Style = bold },
                        new StaticTextElement { Text = "Customer", Y = Length.Mm(7), Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                        new ColumnElement
                        {
                            Column = "customer",
                            X = Length.Mm(22),
                            Y = Length.Mm(7),
                            Width = Length.Mm(100),
                            Height = Length.Mm(6),
                            Style = text,
                        },
                        new StaticTextElement { Text = "Ship to", Y = Length.Mm(14), Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                        new ColumnElement
                        {
                            Column = "address",
                            X = Length.Mm(22),
                            Y = Length.Mm(14),
                            Width = Length.Mm(100),
                            Height = Length.Mm(6),
                            Style = text,
                            CanGrow = true,
                        },
                        new LineElement { Y = Length.Mm(24), Length = Length.Mm(124), Thickness = Length.Pt(0.5) },
                    ],
                },

                // A line of the list: a book.
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        new ColumnElement { Column = "title", Width = Length.Mm(80), Height = Length.Mm(6), Style = text },
                        new ColumnElement
                        {
                            Column = "quantity",
                            X = Length.Mm(82),
                            Width = Length.Mm(14),
                            Height = Length.Mm(6),
                            Style = text,
                            Align = TextAlign.Right,
                        },
                        new ColumnElement
                        {
                            Column = "amount",
                            Format = new ReportFormat { Decimals = 2 },
                            X = Length.Mm(98),
                            Width = Length.Mm(26),
                            Height = Length.Mm(6),
                            Style = text,
                            Align = TextAlign.Right,
                        },
                    ],
                },

                // The foot of each order: how many books, and the total.
                new ReportSection
                {
                    Kind = ReportSectionKind.GroupFooter,
                    GroupLevel = 1,
                    Height = Length.Mm(8),
                    Elements =
                    [
                        new StaticTextElement { Text = "Books", Width = Length.Mm(20), Height = Length.Mm(6), Style = bold },
                        new AggregateElement
                        {
                            Function = AggregateFunction.Count,
                            X = Length.Mm(22),
                            Width = Length.Mm(20),
                            Height = Length.Mm(6),
                            Style = bold,
                        },
                        new AggregateElement
                        {
                            Function = AggregateFunction.Sum,
                            Column = "amount",
                            Format = new ReportFormat { Decimals = 2 },
                            X = Length.Mm(98),
                            Width = Length.Mm(26),
                            Height = Length.Mm(6),
                            Style = bold,
                            Align = TextAlign.Right,
                        },
                    ],
                },

                // At the bottom of every page: its number, and the number of pages of the report.
                new ReportSection
                {
                    Kind = ReportSectionKind.PageFooter,
                    Height = Length.Mm(8),
                    Elements =
                    [
                        new PageNumberElement
                        {
                            Pattern = "Page {page} of {pages}",
                            Width = Length.Mm(124),
                            Height = Length.Mm(6),
                            Style = text,
                            Align = TextAlign.Right,
                        },
                    ],
                },
            ],
        };

        // Two orders: a long one, whose list goes over two pages, and a short one. The rows may come in any order.
        var rows = new List<IReadOnlyList<object?>>();
        for (var book = 30; book >= 1; book--)
        {
            rows.Add([
                "ORD-1001", "Willow Lane Reading Club",
                "14 Quill Street\nInkwell Cross\nNorthfold", $"Book {book:00}", 1 + (book % 3), 9.5m + book]);
        }

        rows.Add(["ORD-1002", "Tern Island Library", "2 Gull Walk\nTern Island", "Salt and Cedar", 2, 14.20m]);
        rows.Add(["ORD-1002", "Tern Island Library", "2 Gull Walk\nTern Island", "Lanterns of the Lower Town", 5, 10.00m]);
        var data = new ReportData(["order", "customer", "address", "title", "quantity", "amount"], rows);

        var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
        using (var pdf = File.Create(Path.Combine(outputFolder, "orders.pdf")))
        {
            result.Document.SavePdf(pdf);
        }

        Console.WriteLine($"{result.Document.Pages.Count} pages");
        // </sample>

        // What the sample says: the long order goes over two pages and the short one has a page of its own, so three pages;
        // the head of the first order is on both of its pages, with its address in full; the foot of an order comes after its last book only; the
        // number of pages is that of the report.
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
        Assert.Equal(3, result.Document.Pages.Count);
        var pages = TextOfPages(Path.Combine(outputFolder, "orders.pdf"));
        Assert.Equal(3, pages.Count);
        foreach (var page in new[] { pages[0], pages[1] })
        {
            Assert.Contains("ORD-1001", page, StringComparison.Ordinal);
            Assert.Contains("Willow Lane Reading Club", page, StringComparison.Ordinal);
            Assert.Contains("Northfold", page, StringComparison.Ordinal);
        }

        Assert.Contains("ORD-1002", pages[2], StringComparison.Ordinal);
        Assert.DoesNotContain("ORD-1001", pages[2], StringComparison.Ordinal);
        Assert.DoesNotContain("Books 30", pages[0], StringComparison.Ordinal);
        Assert.Contains("Books 30", pages[1], StringComparison.Ordinal);
        Assert.Contains("Books 2", pages[2], StringComparison.Ordinal);
        Assert.Contains("Book 01", pages[0], StringComparison.Ordinal);
        Assert.Contains("Book 30", pages[1], StringComparison.Ordinal);
        for (var number = 1; number <= 3; number++)
        {
            Assert.Contains($"Page {number} of 3", pages[number - 1], StringComparison.Ordinal);
        }

        return Task.CompletedTask;
    }

    private static Task ReportPictures(string fontFolder, string outputFolder)
    {
        // <sample report-pictures>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

        // A picture is a PNG or a JPEG file that DocumentImage.Load reads and checks. An application loads its own files; here the library makes
        // two small ones, so that the example needs no file.
        DocumentImage Cover(string colour)
        {
            var cover = new Document(new DocumentOptions { Fonts = fonts });
            var page = cover.AddPage(new PageSize(Length.Mm(20), Length.Mm(30)), Length.Zero);
            page.AddRectangle(new Rectangle { Width = Length.Mm(20), Height = Length.Mm(30), Fill = Color.FromHex(colour) });
            using var png = new MemoryStream(cover.RenderPage(0, 96));
            return DocumentImage.Load(png);
        }

        // The pictures by key. The report asks for a key once, however many rows have it, and writes its picture to the file once.
        var pictures = new Dictionary<string, DocumentImage>(StringComparer.Ordinal)
        {
            ["logo"] = Cover("#B03A2E"),
            ["cover-1"] = Cover("#2E6DB0"),
            ["cover-2"] = Cover("#3AB02E"),
        };

        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                // A picture with a key of its own is the same in every report (a logo). Grayscale draws it in grey tones.
                new ReportSection
                {
                    Kind = ReportSectionKind.ReportHeader,
                    Height = Length.Mm(22),
                    Elements = [new ImageElement
                    {
                        Key = "logo",
                        Width = Length.Mm(20),
                        Height = Length.Mm(20),
                        Align = ImageAlign.Left,
                        Grayscale = true,
                    }],
                },

                // A picture whose key is the value of a column changes from row to row. It is drawn as large as its box allows, and
                // Align says where it stands when the box has room over.
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(28),
                    Elements =
                    [
                        new ImageElement
                        {
                            Column = "cover",
                            Y = Length.Mm(1),
                            Width = Length.Mm(20),
                            Height = Length.Mm(26),
                            Align = ImageAlign.Left,
                        },
                        new ColumnElement
                        {
                            Column = "title",
                            X = Length.Mm(24),
                            Y = Length.Mm(2),
                            Width = Length.Mm(81),
                            Height = Length.Mm(6),
                            Style = style,
                        },
                    ],
                },
            ],
        };

        var data = new ReportData(
            ["title", "cover"],
            [
                ["Atlas of Quiet Harbours", "cover-1"],
                ["Bread and Binding", "cover-2"],
                ["Clockwork Orchard", "cover-1"],
                ["Dune Light", "cover-9"],
                ["Ember Letters", null],
            ]);

        // An empty value draws nothing and says nothing. A key that the function has no picture for draws nothing, and is a warning.
        var result = Report.Render(template, data, new ReportOptions { Fonts = fonts, Images = key => pictures.GetValueOrDefault(key) });
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"{warning.Kind} at {warning.Path}: {warning.Message}");
        }

        using (var pdf = File.Create(Path.Combine(outputFolder, "covers.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says: the one key that has no picture is the one warning, and what is drawn is the logo and the three covers
        // that there are, two of them the same picture, which is in the file once (three pictures in all).
        var warned = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.MissingImage, warned.Kind);
        Assert.Equal(1, warned.Count);
        Assert.Empty(result.Document.Warnings);
        using var read = PdfDocument.Open(File.ReadAllBytes(Path.Combine(outputFolder, "covers.pdf")));
        var page = Assert.Single(read.GetPages());
        Assert.Equal(4, page.GetImages().Count());
        Assert.Equal(3, Drawn.ImageObjects(File.ReadAllBytes(Path.Combine(outputFolder, "covers.pdf"))));
        return Task.CompletedTask;
    }

    private static Task ReportFormats(string fontFolder, string outputFolder)
    {
        // <sample report-formats>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 10 };

        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                // A parameter is a value of the report that is not in the rows.
                new ReportSection
                {
                    Kind = ReportSectionKind.ReportHeader,
                    Height = Length.Mm(9),
                    Elements = [new ParameterElement { Name = "shop", Width = Length.Mm(105), Height = Length.Mm(6), Style = style }],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        new ColumnElement { Column = "title", Width = Length.Mm(40), Height = Length.Mm(6), Style = style },
                        new ColumnElement { Column = "placed", X = Length.Mm(42), Width = Length.Mm(22), Height = Length.Mm(6), Style = style },

                        // The element says that the price has two decimals; the thousands are grouped because the default format says so.
                        new ColumnElement
                        {
                            Column = "price",
                            Format = new ReportFormat { Decimals = 2 },
                            X = Length.Mm(66),
                            Width = Length.Mm(18),
                            Height = Length.Mm(6),
                            Style = style,
                            Align = TextAlign.Right,
                        },
                        new ColumnElement { Column = "available", X = Length.Mm(86), Width = Length.Mm(19), Height = Length.Mm(6), Style = style },
                    ],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.ReportFooter,
                    Height = Length.Mm(8),
                    Elements =
                    [
                        new StaticTextElement { Text = "Total", Y = Length.Mm(2), Width = Length.Mm(45), Height = Length.Mm(6), Style = style },
                        new AggregateElement
                        {
                            Function = AggregateFunction.Sum,
                            Column = "price",
                            Format = new ReportFormat { Decimals = 2 },
                            X = Length.Mm(66),
                            Y = Length.Mm(2),
                            Width = Length.Mm(18),
                            Height = Length.Mm(6),
                            Style = style,
                            Align = TextAlign.Right,
                        },
                    ],
                },
            ],
        };

        var data = new ReportData(
            ["title", "placed", "price", "available"],
            [
                ["Atlas of Quiet Harbours", new DateOnly(2026, 3, 12), 12.5m, true],
                ["Island of Small Bells", new DateOnly(2026, 3, 14), 1234.5m, false],
            ]);

        var result = Report.Render(
            template,
            data,
            new ReportOptions
            {
                Fonts = fonts,
                Parameters = new Dictionary<string, object?> { ["shop"] = "Harbourside Books" },

                // The separators come from the culture, never from the machine: the point groups the thousands and the comma starts the decimals.
                Culture = CultureInfo.GetCultureInfo("de-DE"),

                // What an element does not say is taken from the default format. A date is written with the pattern, and "/" is the date separator
                // of the culture.
                DefaultFormat = new ReportFormat { UseGrouping = true, DatePattern = "dd/MM/yyyy" },

                // The application may write a value itself. A text that it gives is printed as it is; null leaves the value to the engine.
                Formatter = value => value is { Source: ReportValueSource.Column, Name: "available" }
                    ? ((bool?)value.Value == true ? "in stock" : "sold out")
                    : null,
            });
        using (var pdf = File.Create(Path.Combine(outputFolder, "prices.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says: the number with its grouping and its two decimals as the culture writes them, the date with the separator of the
        // culture, the two texts of the formatter, the parameter, and the total in the same way as the prices.
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
        var page = Assert.Single(TextOfPages(Path.Combine(outputFolder, "prices.pdf")));
        foreach (var part in new[] { "Harbourside Books", "12,50", "1.234,50", "12.03.2026", "14.03.2026", "in stock", "sold out", "Total 1.247,00" })
        {
            Assert.Contains(part, page, StringComparison.Ordinal);
        }

        return Task.CompletedTask;
    }

    private static Task ReportInformation(string fontFolder, string outputFolder)
    {
        // <sample report-information>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        new ColumnElement
                        {
                            Column = "title",
                            Width = Length.Mm(80),
                            Height = Length.Mm(6),
                            Style = new TextStyle { FontFamily = "Noto Sans" },
                        },
                    ],
                },
            ],
        };
        var data = new ReportData(["title"], [["Atlas of Quiet Harbours"]]);

        // What a PDF viewer shows about the file. A field that is not given is not written, and the clock is never read.
        var options = new ReportOptions
        {
            Fonts = fonts,
            Title = "Order 481",
            Author = "The Quiet Shelf Bookshop",
            Subject = "Books ordered by A. Reader",
            Keywords = "books, order 481",
            Creator = "Order desk",
            Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
        };

        var result = Report.Render(template, data, options);
        using (var pdf = File.Create(Path.Combine(outputFolder, "information.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        using var read = PdfDocument.Open(Path.Combine(outputFolder, "information.pdf"));
        Assert.Equal("Order 481", read.Information.Title, StringComparer.Ordinal);
        Assert.Equal("D:20260304063000+00'00'", read.Information.CreationDate, StringComparer.Ordinal);
        return Task.CompletedTask;
    }

    private static Task ReportWarnings(string fontFolder, string outputFolder)
    {
        // <sample report-warnings>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        // A box that does not grow, and a title that is wider than it is.
                        new ColumnElement { Column = "title", Width = Length.Mm(30), Height = Length.Mm(6), Style = style },

                        // A column that the data does not have, and a parameter that nobody gave.
                        new ColumnElement { Column = "rating", X = Length.Mm(35), Width = Length.Mm(20), Height = Length.Mm(6), Style = style },
                        new ParameterElement { Name = "shelf", X = Length.Mm(60), Width = Length.Mm(20), Height = Length.Mm(6), Style = style },
                    ],
                },
            ],
        };

        var data = new ReportData(["title"], [["Atlas of Quiet Harbours"], ["Bread and Binding"]]);

        // A warning does not stop the report: the engine prints what it can, and says what it could not do.
        // A warning never has a value of a row in it.
        var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"{warning.Kind} at {warning.Path} ({warning.Count}): {warning.Message}");
        }

        // What the fonts and the drawings have to say (a character that no font has, for example) is in the warnings of the document.
        foreach (var warning in result.Document.Warnings)
        {
            Console.WriteLine($"{warning.Kind}: {warning.Message}");
        }

        using (var pdf = File.Create(Path.Combine(outputFolder, "warnings.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says: the cut of the title (once for the element, with the number of times), the column and the parameter that are
        // missing (once for each
        // name), nothing of the fonts, and no title in a message.
        OrdinalAssert.Equal(
            ["MissingColumn", "MissingParameter", "TextCut"],
            result.Warnings.Select(warning => warning.Kind.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal(2, result.Warnings.Single(warning => warning.Kind == ReportWarningKind.TextCut).Count);
        OrdinalAssert.Equal(
            ["rating"],
            result.Warnings.Where(warning => warning.Kind == ReportWarningKind.MissingColumn).Select(warning => warning.Name!));
        Assert.Empty(result.Document.Warnings);
        Assert.DoesNotContain(
            result.Warnings,
            warning => warning.Message.Contains("Atlas", StringComparison.Ordinal) || warning.Message.Contains("Bread", StringComparison.Ordinal));
        return Task.CompletedTask;
    }

    private static Task ReportTemplateErrors(string fontFolder, string outputFolder)
    {
        // <sample report-template-errors>
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        ReportTemplate Make(string family, Length y) => new()
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements =
                    [
                        new ColumnElement
                        {
                            Column = "title",
                            Y = y,
                            Width = Length.Mm(80),
                            Height = Length.Mm(6),
                            Style = new TextStyle { FontFamily = family },
                        },
                    ],
                },
            ],
        };

        var data = new ReportData(["title"], [["Atlas of Quiet Harbours"]]);
        var options = new ReportOptions { Fonts = fonts };

        // A template that is not right is refused before a row is read, and the exception has every error at once, each with its path.
        try
        {
            Report.Render(Make("Garamond", Length.Mm(10)), data, options);
        }
        catch (ReportTemplateException error)
        {
            foreach (var problem in error.Errors)
            {
                Console.WriteLine($"{problem.Path}: {problem.Message}");
            }
        }

        // With the errors put right, the same call makes the report.
        var result = Report.Render(Make("Noto Sans", Length.Zero), data, options);
        using (var pdf = File.Create(Path.Combine(outputFolder, "fixed.pdf")))
        {
            result.Document.SavePdf(pdf);
        }
        // </sample>

        // What the sample says: the two errors are in one exception, in the order of the template, with the path of the element, and the corrected
        // template
        // makes a report.
        var caught = Assert.Throws<ReportTemplateException>(() => Report.Render(Make("Garamond", Length.Mm(10)), data, options));
        Assert.Equal(2, caught.Errors.Count);
        Assert.All(caught.Errors, problem => Assert.Equal("Sections[0].Elements[0]", problem.Path));
        Assert.Single(TextOfPages(Path.Combine(outputFolder, "fixed.pdf")));
        return Task.CompletedTask;
    }

    private static Task ReportsPackageReadme(string fontFolder, string outputFolder)
    {
        // <sample reports-package-readme>
        // fontFolder is the folder that holds the font files, and outputFolder is where the file is written.
        using var fonts = new FontCollection();
        fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
        fonts.SetFallback("Noto Sans");

        // A template with one section, the detail, which is printed once for each row of the data.
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };
        var template = new ReportTemplate
        {
            PageSize = PageSize.A5,
            MarginLeft = Length.Mm(15),
            MarginTop = Length.Mm(15),
            MarginRight = Length.Mm(15),
            MarginBottom = Length.Mm(15),
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Mm(7),
                    Elements = [new ColumnElement { Column = "title", Width = Length.Mm(105), Height = Length.Mm(6), Style = style }],
                },
            ],
        };
        var data = new ReportData(["title"], [["Atlas of Quiet Harbours"], ["Bread and Binding"]]);

        var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
        using var pdf = File.Create(Path.Combine(outputFolder, "books.pdf"));
        result.Document.SavePdf(pdf);
        // </sample>

        // The example is what a reader copies: nothing is reported about it.
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
        return Task.CompletedTask;
    }

    // The text of each page of a PDF file, read back with a reader that is not the library's: the words of a page, separated by one space.
    private static List<string> TextOfPages(string path)
    {
        using var read = PdfDocument.Open(File.ReadAllBytes(path));
        return read.GetPages().Select(page => string.Join(' ', page.GetWords().Select(word => word.Text))).ToList();
    }
}
