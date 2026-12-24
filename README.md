# Hattat

Hattat is an MIT-licensed .NET library that produces PDF documents and page images. It lays out multilingual
text itself (Latin, Arabic, Hebrew, Chinese and others in the same line). A banded report engine, which turns a
template and rows of data into a paginated document, is in the package `Toykhan.Hattat.Reports` (version 0.3); see
[docs/reports.md](docs/reports.md).

*Hattat* is the Turkish word for a calligrapher.

## Status

**Version 0.3, a first preview. The API may still change before 1.0.**

This version lays out multilingual text itself, builds documents in code (pages with text boxes, lines, rectangles,
PNG, JPEG or WebP pictures, SVG drawings and links) and writes them as PDF files and PNG page images. The text layout is measured against the Unicode
conformance files, and the same input gives the same lines on every supported system. What is in this version and what
is not is listed below.

The first gate, which came before the feature work, is described in [docs/design/first-gate.md](docs/design/first-gate.md).

## Why it exists

- **A license without conditions.** Hattat and the NuGet packages it depends on directly are MIT licensed. There
  is no revenue threshold, no developer count and no separate commercial edition.
- **Text that is right in every script.** A field may receive data in any language. Bidirectional text, line
  breaking, script itemization and font fallback are implemented in this library and measured against the
  conformance files that Unicode publishes. A missing glyph is reported; it is never silently dropped.
- **The same layout on every system.** The application supplies the fonts; the library never reads the fonts of the system.
  The same input gives the same pages on Linux, Windows and macOS.
- **Banded reports (version 0.3).** Report header, page header, group headers and footers, detail and footers; grouping,
  sorting, aggregates, rows that grow with their content, and pagination.

## Install

```
dotnet add package Toykhan.Hattat --prerelease
```

The banded report engine is a separate package of the same version:

```
dotnet add package Toykhan.Hattat.Reports --prerelease
```

(`--prerelease` is needed while the version is a preview. The package of the reports brings `Toykhan.Hattat` with it.)

The package targets .NET 8 and .NET 10. It brings its native libraries (SkiaSharp and HarfBuzz) with it; nothing else is
installed on the machine. It carries no fonts: the application gives the fonts it wants to use.

## Example

A page with a title, a line, and text in two scripts, saved as a PDF and as a PNG image. Everything is in the
`Toykhan.Hattat` namespace (`using Toykhan.Hattat;`). The code below is compiled and run by the tests of this
repository. The shop, the names and the figures in the examples are invented.

<!-- sample: readme-example -->
```csharp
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
```

The fonts are the application's choice. The step by step guide is [docs/getting-started.md](docs/getting-started.md), and
a runnable program is in [samples/HelloHattat](samples/HelloHattat) (`dotnet run --project samples/HelloHattat -c Release`
from a checkout of this repository; it writes `out/hello.pdf` and `out/hello.png`).

## What is in this version, and what is not

In this version:

- Text layout written for this library: the Unicode bidirectional algorithm (UAX #9), line breaking (UAX #14), script
  itemization (UAX #24), per-character font fallback, shaping through HarfBuzz, wrapping, alignment, a maximum number
  of lines or a height with an ellipsis, and measurement. Unicode 17.0.0. See [docs/text-layout.md](docs/text-layout.md).
- A document model in code: pages of any size with margins, text boxes, lines, rectangles and pictures. Lengths in millimetres
  or points.
- Underlined and struck through text, dashed and dotted lines and outlines, and links in a PDF (`http`, `https`, `mailto` and `tel`). See
  [docs/lines-and-links.md](docs/lines-and-links.md).
- PNG, JPEG and WebP pictures, fitted into a box (contained, covering it or stretched), and faded or drawn in grey tones if asked.
  See [docs/images.md](docs/images.md).
- SVG drawings, such as logos, put on a page as vector paths: shapes, groups, colours, strokes and `<style>` rules. What is not supported is
  named in a warning. See [docs/images.md](docs/images.md#svg-drawings).
- The title, author, subject, keywords, creator and creation date of the document, written in the PDF when the options give them. See
  [docs/output.md](docs/output.md#document-information).
- The banded report engine, in the package `Toykhan.Hattat.Reports`: a template of sections and elements, and rows of data,
  become a paginated document. See [docs/reports.md](docs/reports.md).
- PDF output with real text (it can be selected, searched and copied; fonts are embedded as subsets), and PNG output of any page at 1
  to 2400 dpi. See [docs/output.md](docs/output.md).
- Fonts supplied by the application, matched by family, weight and style, with a fallback chain. Nothing is
  drawn from the fonts of the system. See [docs/fonts.md](docs/fonts.md).
- Reports instead of silent errors: a character that no font has, a weight that is not registered and a variable font
  are reported, and the application chooses what happens.

Not in this version:

- Rotation and clipping of one's own, and QR codes and bar codes.
- The parts of SVG that are not drawn, such as text, gradients, patterns and clipping paths.
- More than one style in a text box, text that goes top to bottom, hyphenation and justified text, line breaking that needs a
  dictionary (Thai and similar scripts), and coloured emoji. The details are under "Known limits" in
  [docs/text-layout.md](docs/text-layout.md).
- Fonts of the operating system, and variable fonts at any other instance than the default.

## Supported systems

Linux (x64 and arm64, glibc and musl), Windows (x64 and arm64) and macOS (arm64 and x64), on .NET 8 and .NET 10. Every
change is tested on all of them.

## Roadmap

| Version | Contents |
| --- | --- |
| First gate (done) | Proof of the four technical criteria on every supported platform. No release. |
| 0.1 | Text layout that passes the Unicode conformance tests, documents built in code, PDF and image output |
| 0.2 | An SVG subset, links, document metadata (part of the next preview) |
| 0.3 (first preview) | Banded report engine with templates built in C#, PNG and JPEG pictures |
| Later | Reading a template from a JSON file |
| 1.0 | Stable API |

There are no target dates. Each step is released when it is done.

The design is described in [docs/design/overview.md](docs/design/overview.md). How text is recorded in the PDF,
and how readers differ, is in [docs/pdf-text-extraction.md](docs/pdf-text-extraction.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Security problems are reported privately, see [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
