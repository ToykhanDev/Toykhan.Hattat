#!/bin/sh
# The smoke test of the package: what a person who installs it does. A console project, in a temporary folder away from this
# repository, takes the package from a local source (the folder that holds it) with a PackageReference, restores its dependencies
# from nuget.org into a folder of its own, builds, makes a one-page document, writes it as a PDF and as a PNG image, and checks
# both. It shows that the package installs, that the native libraries that come with it load, and that a document comes out, on the
# system that this runs on (Linux, glibc or musl; Windows; macOS).
#
# Usage: smoke-test-package.sh <folder of the package> [<target framework>...]
#   The folder has Toykhan.Hattat.<version>.nupkg (one; the symbols package beside it is not read). The version is taken from the name of
#   the file. The target frameworks are those that the project builds and runs; net10.0 if none is given. Each needs its runtime on the machine.
# Exit: 0 if the document came out right on each framework, 1 if not, 2 for a usage error.
#
# POSIX sh, not bash, so that it runs where bash is not (the Alpine image of the SDK).
set -u

if [ $# -lt 1 ]; then
    echo "usage: smoke-test-package.sh <folder of the package> [<target framework>...]" >&2
    exit 2
fi
packages=$1
shift
frameworks=${*:-net10.0}

root=$(cd "$(dirname "$0")/.." && pwd)
font=${SMOKE_FONT:-$root/tests/Toykhan.Hattat.Tests/assets/fonts/NotoSans-Regular.ttf}

set -- "$packages"/Toykhan.Hattat.[0-9]*.nupkg
if [ $# -ne 1 ] || [ ! -f "$1" ]; then
    echo "smoke-test-package: there must be one Toykhan.Hattat.<version>.nupkg in $packages" >&2
    exit 2
fi
package=$1
if [ ! -r "$font" ]; then
    echo "smoke-test-package: cannot read the font $font" >&2
    exit 2
fi

version=$(basename "$package")
version=${version#Toykhan.Hattat.}
version=${version%.nupkg}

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
cp "$font" "$work/app/font.ttf"
cd "$work/app" || exit 1

# The package comes from the local source and nothing else does: with a source for each name, a copy of Toykhan.Hattat on nuget.org (a
# later one, say) cannot take the place of the one that is tested. The dependencies come from nuget.org, as they do for a person who installs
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
      <package pattern="Toykhan.Hattat" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF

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
    <None Include="font.ttf" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
EOF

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

echo "smoke-test-package: Toykhan.Hattat $version on: $frameworks"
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
