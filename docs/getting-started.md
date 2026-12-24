# Getting started

This page builds a document step by step. Every block of code on it is compiled and run by the tests of the repository, so it is
code that works. The examples are complete: each can be run on its own. Everything is in the `Toykhan.Hattat` namespace
(`using Toykhan.Hattat;`), and the examples read `fontFolder` and `outputFolder` as the folder of your font files and the folder to
write to. The shop, the names and the figures in the examples are invented.

## Install

```
dotnet add package Toykhan.Hattat --prerelease
```

(`--prerelease` is needed while the version is a preview.)

The package targets .NET 8 and .NET 10 and brings its native libraries with it. It has no fonts: you give the library the font files
that you want to use (they may be of the Noto family, which has an open license, or any font that you may embed in a PDF).

## The first document

<!-- sample: first-document -->
```csharp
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
```

1. **Fonts.** A `FontCollection` holds the fonts that the library may use. It never looks at the fonts of the system, so the same
   document looks the same on every machine. `SetFallback` names the families that are tried, in order, for a character that the font
   of the text has no glyph for (here, Arabic letters in a Latin text). See [fonts.md](fonts.md).
2. **Document and page.** A `Document` is a list of pages. `AddPage` takes a size and a margin (one for all edges, or one for each).
3. **Text.** `AddText` lays the text out at once and gives the layout back; see "Measuring and placing text" below. A box has one
   style: the whole text is of one family, size, weight and colour.
4. **Lines and rectangles.** What is added to a page is drawn in the order of adding; the later is over the earlier. The outline of a
   rectangle is drawn inside it.
5. **Warnings.** See "Reading the warnings" below.
6. **Output.** `SavePdf` writes a PDF, and `RenderPage` gives a page as a PNG image. See "PDF and PNG" below.

## Units and coordinates

- A length is a `Length`, made with `Length.Mm(10)` or `Length.Pt(12)`; `Millimetres` and `Points` read it back, and lengths can be
  added, subtracted and multiplied by a number. A point is 1/72 of an inch. Font sizes are in points (`TextStyle.Size`, 10 by
  default).
- A page size is a `PageSize`: `PageSize.A3`, `A4`, `A5`, `Letter`, `Legal`, or `new PageSize(width, height)`. `Landscape()` and
  `Portrait()` turn it. A4 is 210 x 297 mm, which is 595.28 x 841.89 pt; the PDF file records the size in whole points.
- **The origin of the coordinates is the top left corner of the content area** (the page without its margins), and **y grows
  downward**. `Page.ContentWidth` and `Page.ContentHeight` are the size of that area. A box at X = 0, Y = 0 is at the corner of the
  margin, not of the paper.
- What is put outside the content area, or outside the page, is not cut and is not an error: it is where it was put (outside the
  page it is not seen).
- Colours are sRGB: `Color.FromHex("#1F3A5F")`, `Color.FromRgb(31, 58, 95)`, `Color.Black`, `Color.White`. A colour has an alpha value;
  a fully transparent colour draws nothing.

## Measuring and placing text

<!-- sample: measure-and-place -->
```csharp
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
```

A `TextLayout` says how many lines the text took (`LineCount`), how high it is (`Height`), how wide its widest line is (`Width`, without
the spaces that end a line) and whether something was cut off (`IsTruncated`). Use the height to put the next box under this one. A box
with a `Height` prints only the lines that fit in it, and a box with `MaxLines` only that many; either ends the last line with an
ellipsis (`Ellipsis` is on by default). The rules are in [text-layout.md](text-layout.md).

## Reading the warnings

<!-- sample: warnings -->
```csharp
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
```

The library does not hide a wrong print. `Document.Warnings` lists what it had to say about the fonts of all the pages, and about the parts of the
SVG drawings on them that are not drawn (`SvgFeatureNotSupported`, see [images.md](images.md#svg-drawings)), each warning once, however many boxes
have it (`TextLayout.Warnings` has those of one layout). The warnings about fonts are these:

- `MissingGlyph`: no font of the collection has a character. It is drawn as the placeholder glyph of the font, and the file still
  reads back as the character that was put in.
- `FontWeightSubstituted`: the family has no face of the weight (or the style) that was asked for, so the nearest was used. Bold and
  italic are never made up by drawing the text again.
- `VariableFontDefaultInstance`: a variable font is drawn at its default instance.
- `FontFamilyNotFound`: the family is not registered, and the first family of the fallback chain was used.

A warning of the weight or the variable font is made for a face that draws some of the text, and once for each such face, not for
each style. What is done about a missing character is chosen with `DocumentOptions.MissingGlyphs`: report it and draw the placeholder
(the default), throw a `HattatFontException` from `AddText`, or draw the placeholder and say nothing.

## PDF and PNG

<!-- sample: save-and-render -->
```csharp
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
```

- `SavePdf(stream)` makes the whole file in memory and then writes it to the stream, so a document that cannot be made leaves the
  stream as it was. While it is saved the file is held whole: a file of 100 MB needs more than 100 MB of memory.
- `SavePdfAsync(stream, cancellationToken, progress)` writes page by page and lets the bytes of a page go once they are in the stream,
  so what it holds is the bytes of one page (and, at the end, the fonts and the table of the file), not the whole file. The price is
  that a cancelled or failed save leaves a part of a PDF in the stream, which cannot be opened. It does not start another thread: await
  the task, and do not wait for it with `.Wait()` or `.Result` in a context that does one thing at a time.
- A stream does not have to support seeking or have a length. Neither method flushes or closes it. The body of a response in ASP.NET
  Core does not allow synchronous writes, so a response takes `SavePdfAsync`.
- `RenderPage(pageIndex, dpi)` gives a PNG file of 8 bits for each of red, green, blue and alpha on a white page. Pages count from 0.
- The same document gives the same PDF bytes every time. A title, an author, a creation date and the like are written only when
  `DocumentOptions` gives them; the clock is not read.

More about both outputs, and about reading the text back from a PDF, is in [output.md](output.md) and
[pdf-text-extraction.md](pdf-text-extraction.md).

## Threads

<!-- sample: threads -->
```csharp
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
```

- **A `Document` is set up on one thread.** Adding pages, text, lines and rectangles on two threads at once is not supported, and
  neither is adding while the document is saved or drawn.
- **A document that is set up may be saved and drawn from many threads at the same time** (`SavePdf`, `SavePdfAsync` and
  `RenderPage`), and every call gives the same bytes as a call that is alone.
- **A `FontCollection` is filled on one thread, before it is used.** The first text that is laid out freezes it (`Add` and
  `SetFallback` then throw `InvalidOperationException`); after that any number of threads read it at once. Several documents may
  share one collection, if it is not disposed while they are used.
- Different documents are independent of each other: they may be built and saved at the same time.

## Where next

- [fonts.md](fonts.md): registering fonts, matching, the fallback chain, what a missing character does.
- [text-layout.md](text-layout.md): what the layout implements, how it is checked and where it stops.
- [output.md](output.md) and [pdf-text-extraction.md](pdf-text-extraction.md): PDF and PNG, and how readers read the text back.
- [images.md](images.md): pictures and SVG drawings.
- [lines-and-links.md](lines-and-links.md): underlines, dashed and dotted lines, and links.
- [reports.md](reports.md): the `Toykhan.Hattat.Reports` package, which makes a paginated document from a template and rows of data.
