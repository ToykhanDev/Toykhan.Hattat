#!/bin/sh
# The smoke test of the packages: what a person who installs them does. A console project, in a temporary folder away from this
# repository, takes the packages from a local source (the folder that holds them) with a PackageReference, restores its dependencies
# from nuget.org into a folder of its own, builds, makes a one-page document, writes it as a PDF and as a PNG image, and checks
# both. It shows that the packages install, that the native libraries that come with them load, and that a document comes out, on the
# system that this runs on (Linux, glibc or musl; Windows; macOS). When the folder has the package of the reports too, the project takes it
# as well, and the program loads one of its types (typeof(ReportTemplate)), makes a small report of two pages with it, and reads the text of the
# PDF file back with a reader that is not of the packages (PdfPig, of the version that the tests of this repository use, from nuget.org): the
# number of the pages and the texts that the report has to have are checked.
#
# Usage: smoke-test-package.sh <folder of the packages> [<target framework>...]
#   The folder has Toykhan.Hattat.<version>.nupkg (one) and may have Toykhan.Hattat.Reports.<version>.nupkg (one, of the same version); the symbols
#   packages beside them are not read. The version is taken from the name of the files. The target frameworks are those that the project builds and
#   runs; net10.0 if none is given. Each needs its runtime on the machine.
#   Both packages come from the folder and nothing of the name Toykhan.Hattat* comes from anywhere else; the rest comes from nuget.org.
# Exit: 0 if the document came out right on each framework, 1 if not, 2 for a usage error.
#
# POSIX sh, not bash, so that it runs where bash is not (the Alpine image of the SDK).
set -u

if [ $# -lt 1 ]; then
    echo "usage: smoke-test-package.sh <folder of the packages> [<target framework>...]" >&2
    exit 2
fi
packages=$1
shift
frameworks=${*:-net10.0}

root=$(cd "$(dirname "$0")/.." && pwd)
font=${SMOKE_FONT:-$root/tests/Toykhan.Hattat.Tests/assets/fonts/NotoSans-Regular.ttf}
packages_props=$root/Directory.Packages.props

set -- "$packages"/Toykhan.Hattat.[0-9]*.nupkg
if [ $# -ne 1 ] || [ ! -f "$1" ]; then
    echo "smoke-test-package: there must be one Toykhan.Hattat.<version>.nupkg in $packages" >&2
    exit 2
fi
package=$1
reports=""
set -- "$packages"/Toykhan.Hattat.Reports.[0-9]*.nupkg
if [ -f "$1" ]; then
    if [ $# -ne 1 ]; then
        echo "smoke-test-package: there must be one Toykhan.Hattat.Reports.<version>.nupkg, or none, in $packages" >&2
        exit 2
    fi
    reports=$1
fi
if [ ! -r "$font" ]; then
    echo "smoke-test-package: cannot read the font $font" >&2
    exit 2
fi

version=$(basename "$package")
version=${version#Toykhan.Hattat.}
version=${version%.nupkg}
if [ -n "$reports" ]; then
    reports_version=$(basename "$reports")
    reports_version=${reports_version#Toykhan.Hattat.Reports.}
    reports_version=${reports_version%.nupkg}
    if [ "$reports_version" != "$version" ]; then
        echo "smoke-test-package: the packages are not of one version: $version and $reports_version" >&2
        exit 2
    fi
fi

work=$(mktemp -d)
# The folder is left before it is removed: a system that does not remove the folder that a process is in (Windows) would keep it.
cleanup() {
    cd "$root" > /dev/null 2>&1
    rm -rf "$work"
}
# The folder is removed when the script ends, however it ends (the trap of EXIT). A signal must end the script: a shell that has run the trap for a
# signal goes on with the script unless the trap ends it, and the loop below would run the next framework in the folder of the repository, which the
# cleanup leaves for (the trap of the signal ends the script with 128 plus the number of the signal, and so brings about the trap of EXIT).
trap cleanup EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir -p "$work/feed" "$work/app"
cp "$package" "$work/feed/"
if [ -n "$reports" ]; then cp "$reports" "$work/feed/"; fi
cp "$font" "$work/app/font.ttf"
cd "$work/app" || exit 1

# The packages come from the local source and nothing else does: with a source for each name, a copy of Toykhan.Hattat or of Toykhan.Hattat.Reports
# on nuget.org (a later one, say) cannot take the place of the one that is tested. The pattern Toykhan.Hattat* is both names. The dependencies come from nuget.org, as they do for a person who installs
# the package. The paths are relative to this folder, so that no path of the system (Windows has others) is written to a file.
cat > NuGet.Config <<'EOF'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="../feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local">
      <package pattern="Toykhan.Hattat*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF

reports_reference=""
if [ -n "$reports" ]; then
    # The reader of PDF files is the one of the tests of this repository, by the version that its file of versions gives.
    reader_version=$(sed -n 's/.*<PackageVersion Include="PdfPig" Version="\([^"]*\)".*/\1/p' "$packages_props" 2> /dev/null | head -n 1)
    if [ -z "$reader_version" ]; then
        echo "smoke-test-package: cannot find the version of PdfPig in $packages_props" >&2
        exit 2
    fi
    reports_reference="    <PackageReference Include=\"Toykhan.Hattat.Reports\" Version=\"[$version]\" />
    <PackageReference Include=\"PdfPig\" Version=\"[$reader_version]\" />"
fi

cat > smoke.csproj <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFrameworks>$(echo "$frameworks" | tr ' ' ';')</TargetFrameworks>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseAppHost>false</UseAppHost>
    <RestorePackagesPath>pkgs</RestorePackagesPath>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Toykhan.Hattat" Version="[$version]" />
$reports_reference
    <None Include="font.ttf" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
EOF

# What the program checks of the reports, when their package is there: the type is loaded, and it is the type of the package of the reports; a report
# of twelve rows on pages that hold eight is made with the fonts of the program, and it has two pages, the first and the last row, and the
# numbers of its pages, as a reader of PDF files finds them; and it has no warning.
if [ -n "$reports" ]; then
    cat > ReportsCheck.cs <<'EOF'
using Toykhan.Hattat;
using Toykhan.Hattat.Reports;
using UglyToad.PdfPig;

internal static class ReportsCheck
{
    public static IEnumerable<string> Problems(FontCollection fonts)
    {
        var type = typeof(ReportTemplate);
        Console.WriteLine($"{type.Assembly.GetName().Name} {type.Assembly.GetName().Version}: {type.FullName}");
        if (type.Assembly.GetName().Name != "Toykhan.Hattat.Reports")
        {
            yield return $"the type of the reports is in {type.Assembly.GetName().Name}";
        }

        // A page of A5 with margins of 15 mm has a body of 180 mm, less the footer of 8 mm: eight rows of 21 mm. Twelve rows are two pages.
        var style = new TextStyle { FontFamily = "Noto Sans", Size = 12 };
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
                    Height = Length.Mm(21),
                    Elements = [new ColumnElement { Column = "title", Width = Length.Mm(100), Height = Length.Mm(8), Style = style }],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.PageFooter,
                    Height = Length.Mm(8),
                    Elements =
                    [
                        new PageNumberElement { Pattern = "Page {page} of {pages}", Width = Length.Mm(100), Height = Length.Mm(6), Style = style },
                    ],
                },
            ],
        };
        var rows = new List<IReadOnlyList<object?>>();
        for (var number = 1; number <= 12; number++)
        {
            rows.Add([$"Title {number:00}"]);
        }

        var result = Report.Render(template, new ReportData(["title"], rows), new ReportOptions { Fonts = fonts });
        if (result.Warnings.Count != 0 || result.Document.Warnings.Count != 0)
        {
            yield return "the report has warnings, and a report of Latin text in a font that has it has none";
        }

        using var stream = new MemoryStream();
        result.Document.SavePdf(stream);
        using var read = PdfDocument.Open(stream.ToArray());
        var pages = read.GetPages().Select(page => string.Join(' ', page.GetWords().Select(word => word.Text))).ToList();
        Console.WriteLine($"a report of {pages.Count} pages, read back from its PDF file");
        if (pages.Count != 2)
        {
            yield return $"the report has {pages.Count} pages, and two were expected";
            yield break;
        }

        (int Page, string Text)[] wanted =
            [(0, "Title 01"), (0, "Title 08"), (0, "Page 1 of 2"), (1, "Title 09"), (1, "Title 12"), (1, "Page 2 of 2")];
        foreach (var (page, expected) in wanted)
        {
            if (!pages[page].Contains(expected, StringComparison.Ordinal))
            {
                yield return $"page {page + 1} of the report does not read '{expected}'";
            }
        }

        if (pages[0].Contains("Title 09", StringComparison.Ordinal) || pages[1].Contains("Title 08", StringComparison.Ordinal))
        {
            yield return "the rows are not divided between the two pages as eight and four";
        }
    }
}
EOF
else
    cat > ReportsCheck.cs <<'EOF'
using Toykhan.Hattat;

internal static class ReportsCheck
{
    public static IEnumerable<string> Problems(FontCollection fonts) => Array.Empty<string>();
}
EOF
fi

cat > Program.cs <<'EOF'
using System.Runtime.InteropServices;
using Toykhan.Hattat;

using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(AppContext.BaseDirectory, "font.ttf"));

var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A4, Length.Mm(20));
page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Hello, package",
    Style = new TextStyle { FontFamily = "Noto Sans", Size = 18 },
});

foreach (var warning in document.Warnings)
{
    Console.WriteLine($"warning: {warning.Kind}: {warning.Message}");
}

using var stream = new MemoryStream();
document.SavePdf(stream);
var pdf = stream.ToArray();
var png = document.RenderPage(0, 96);

var problems = new List<string>();
problems.AddRange(ReportsCheck.Problems(fonts));
if (pdf.Length < 1000 || !pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
{
    problems.Add($"the PDF is not a PDF ({pdf.Length} bytes)");
}

if (!System.Text.Encoding.ASCII.GetString(pdf, Math.Max(0, pdf.Length - 32), Math.Min(32, pdf.Length)).Contains("%%EOF", StringComparison.Ordinal))
{
    problems.Add("the PDF does not end as a PDF does");
}

if (png.Length < 100 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
{
    problems.Add($"the image is not a PNG ({png.Length} bytes)");
}

if (document.Warnings.Count != 0)
{
    problems.Add("the document has warnings, and a document of one line of Latin text in a font that has it has none");
}

Console.WriteLine($"{RuntimeInformation.FrameworkDescription} on {RuntimeInformation.RuntimeIdentifier}: a PDF of {pdf.Length} bytes and a PNG of {png.Length} bytes");
foreach (var problem in problems)
{
    Console.WriteLine($"PROBLEM: {problem}");
}

return problems.Count == 0 ? 0 : 1;
EOF

echo "smoke-test-package: Toykhan.Hattat ${reports:+and Toykhan.Hattat.Reports }$version on: $frameworks"
status=0
for framework in $frameworks; do
    if ! dotnet run -c Release -f "$framework"; then
        echo "smoke-test-package: FAILED on $framework"
        status=1
    fi
done

if [ "$status" -eq 0 ]; then
    echo "smoke-test-package: ok"
fi
exit "$status"
