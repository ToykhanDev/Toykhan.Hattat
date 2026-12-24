# Toykhan.Hattat

Hattat is an MIT-licensed .NET library that lays out multilingual text itself and writes documents as PDF files and as PNG page
images. Latin, Arabic, Hebrew, Chinese and other scripts can share a line, and the same input gives the same lines on every
supported system. A banded report engine is in the package [Toykhan.Hattat.Reports](https://www.nuget.org/packages/Toykhan.Hattat.Reports),
of the same version.

**Version 0.3, a first preview. The API may still change before 1.0.**

## Install

```
dotnet add package Toykhan.Hattat --prerelease
```

(`--prerelease` is needed while the version is a preview. For the banded report engine, add `Toykhan.Hattat.Reports` the same way.)

The package targets .NET 8 and .NET 10 and brings its native libraries (SkiaSharp and HarfBuzz) with it; nothing else is installed
on the machine. It carries no fonts: the application gives the fonts that it wants to use.

## Example

A page with a line of text in two scripts, saved as a PDF file. Everything is in the `Toykhan.Hattat` namespace
(`using Toykhan.Hattat;`). The shop, the names and the figures in the examples are invented.

<!-- sample: package-readme -->
```csharp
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
```

## What is in this version

- Text layout written for this library: the Unicode bidirectional algorithm (UAX #9), line breaking (UAX #14), script itemization
  (UAX #24), per-character font fallback, shaping through HarfBuzz, wrapping, alignment, a maximum number of lines or a height
  with an ellipsis, and measurement. Unicode 17.0.0.
- Documents built in code: pages of any size with margins, text boxes, lines, rectangles and pictures.
- Underlined and struck through text, dashed and dotted lines and outlines, and links in a PDF.
- SVG drawings, put on a page as vector paths; what is not supported in them is named in a warning.
- The title, author, subject, keywords, creator and creation date of the document, written in the PDF when they are given.
- PNG, JPEG and WebP pictures, fitted into a box (contained, covering it or stretched), and faded or drawn in grey tones if asked.
- PDF output with real text that can be selected and searched (fonts are embedded as subsets), and PNG output of a page at 1 to
  2400 dpi.
- Fonts supplied by the application. Nothing is drawn from the fonts of the system, and a character that no font has is reported,
  never silently dropped.

Not in this version: rotation and clipping of one's own, QR codes and bar codes, and more than one style in a text box.

## Supported systems

Linux (x64 and arm64, glibc and musl), Windows (x64 and arm64) and macOS (arm64 and x64), on .NET 8 and .NET 10.

## Documentation

- [Getting started](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/getting-started.md)
- [Text layout](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/text-layout.md)
- [Fonts](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/fonts.md)
- [Output: PDF and images](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/output.md)
- [Images and SVG drawings](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/images.md)
- [Underlines, line patterns and links](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/lines-and-links.md)
- [Reports: the banded report engine](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/reports.md)
- [Changelog](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/CHANGELOG.md)
- [License (MIT)](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/LICENSE) and [third-party notices](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/THIRD-PARTY-NOTICES.md)
