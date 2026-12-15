using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Unicode;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Docs;

/// <summary>
/// Locks the code of the documents to code that compiles and runs. Each block of C# in the README, in the documents under docs/ and in the readme of the package is
/// announced by a line <c>&lt;!-- sample: NAME --&gt;</c> just before its fence, and must be, byte for byte, the region
/// <c>// &lt;sample NAME&gt;</c> ... <c>// &lt;/sample&gt;</c> of a method of this file. The region is taken without the indentation of its
/// first line (the body of a method is indented, a block of a document is not). The block is read from its document as it is: the
/// fences are left out, and the end of the last line; line ends are not changed (the repository keeps its files with LF). The methods
/// are run, and what each writes is checked: a PDF that a reader opens, and PNG files.
/// </summary>
public sealed class DocumentationSamplesTests
{
    private static readonly string[] DocumentPaths =
    [
        "README.md",
        "docs/getting-started.md",
        "docs/fonts.md",
        "docs/text-layout.md",
        "docs/output.md",
        "docs/pdf-text-extraction.md",
        "src/Toykhan.Hattat/PACKAGE-README.md",
    ];

    // The samples by name. A sample is a method of this file with a region of the same name; it is given the folder of the font files
    // and a folder to write to, which are what the examples of the documents say they are.
    private static readonly Dictionary<string, Func<string, string, Task>> Samples = new()
    {
        ["readme-example"] = ReadmeExample,
        ["first-document"] = FirstDocument,
        ["measure-and-place"] = MeasureAndPlace,
        ["warnings"] = Warnings,
        ["save-and-render"] = SaveAndRender,
        ["threads"] = Threads,
        ["register-fonts"] = RegisterFonts,
        ["package-readme"] = PackageReadme,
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
        var used = new HashSet<string>(StringComparer.Ordinal);
        var blocks = 0;

        foreach (var path in DocumentPaths)
        {
            var lines = File.ReadAllText(Path.Combine(RepositoryRoot, path)).Split('\n');
            Assert.DoesNotContain(lines, line => line.Contains('\r'));
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith("```csharp", StringComparison.Ordinal))
                {
                    continue;
                }

                var name = MarkerBefore(lines, i);
                Assert.True(name is not null, $"{path}:{i + 1}: a block of C# needs the line '<!-- sample: NAME -->' just before it.");
                var end = Array.IndexOf(lines, "```", i + 1);
                Assert.True(end > i, $"{path}:{i + 1}: the block is not closed.");
                var block = string.Join('\n', lines[(i + 1)..end]);

                Assert.True(regions.TryGetValue(name!, out var region), $"{path}:{i + 1}: no region '// <sample {name}>' in this file.");
                Assert.True(string.Equals(region, block, StringComparison.Ordinal), $"{path}:{i + 1}: the block '{name}' is not the region of the test.{Environment.NewLine}--- document{Environment.NewLine}{block}{Environment.NewLine}--- test{Environment.NewLine}{region}");
                Assert.True(Samples.ContainsKey(name!), $"{path}:{i + 1}: '{name}' has a region but no entry in Samples, so it is not run.");
                Assert.True(used.Add(name!), $"{path}:{i + 1}: the sample '{name}' is shown twice.");
                blocks++;
                i = end;
            }
        }

        Assert.True(blocks >= 2, "The README and the getting started page have code.");
        // A region that no document shows, or a sample that has no region, is a sample that is not in the documents any more.
        Assert.Equal(regions.Keys.OrderBy(n => n, StringComparer.Ordinal), used.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(Samples.Keys.OrderBy(n => n, StringComparer.Ordinal), used.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal);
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

    // K20: the rule for a face that has the family, weight and italic of one that is registered is said in the summary of each of the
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
        foreach (var path in DocumentPaths.Concat(["docs/design/overview.md", "CHANGELOG.md", "samples/HelloHattat/Program.cs"]))
        {
            var text = File.ReadAllText(Path.Combine(RepositoryRoot, path));
            Assert.DoesNotContain("/home/", text, StringComparison.Ordinal);
            Assert.DoesNotContain("C:\\Users", text, StringComparison.Ordinal);
        }
    }

    // The readme of the package is shown on the page of the package on nuget.org, far from the repository: a link that is relative would lead nowhere there.
    // Each link is absolute, and one into the repository names a file that is in it.
    [Fact]
    public void The_readme_of_the_package_links_only_by_absolute_addresses_and_to_files_that_exist()
    {
        const string Repository = "https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/";
        var text = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "Toykhan.Hattat", "PACKAGE-README.md"));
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

    // The name in the line just before the fence, or null.
    private static string? MarkerBefore(string[] lines, int fence)
    {
        if (fence == 0)
        {
            return null;
        }

        var line = lines[fence - 1];
        const string Start = "<!-- sample: ";
        const string End = " -->";
        return line.StartsWith(Start, StringComparison.Ordinal) && line.EndsWith(End, StringComparison.Ordinal)
            ? line[Start.Length..^End.Length]
            : null;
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
            Text = "Cargo manifest",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 20, Weight = 700 },
        });
        var ruleY = title.Height + Length.Mm(2);
        page.AddLine(Length.Zero, ruleY, page.ContentWidth, ruleY, Length.Mm(0.5), Color.FromHex("#1F3A5F"));
        page.AddText(new TextBox
        {
            Y = ruleY + Length.Mm(4),
            Width = page.ContentWidth,
            Text = "Container 481 left Mersin for Jeddah (جدة), consignee: شركة النور للتجارة.",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 12 },
        });

        using (var pdf = File.Create(Path.Combine(outputFolder, "manifest.pdf")))
        {
            document.SavePdf(pdf);
        }

        File.WriteAllBytes(Path.Combine(outputFolder, "manifest.png"), document.RenderPage(0, dpi: 144));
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
            Text = "Cargo manifest",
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
            Text = "Consignee: شركة النور للتجارة",
            Style = new TextStyle { FontFamily = "Noto Sans", Size = 12 },
        });

        // 5. What the library has to say about the fonts: a character that no font has, a weight that was not registered, and so on.
        foreach (var warning in document.Warnings)
        {
            Console.WriteLine($"{warning.Kind}: {warning.Message}");
        }

        // 6. The output: a PDF in a stream, and a page as a PNG image.
        using (var pdf = File.Create(Path.Combine(outputFolder, "manifest.pdf")))
        {
            document.SavePdf(pdf);
        }

        File.WriteAllBytes(Path.Combine(outputFolder, "manifest.png"), document.RenderPage(0, dpi: 144));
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
        const string text = "Latin and Arabic: شركة";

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
}
