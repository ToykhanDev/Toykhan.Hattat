# Changelog

All notable changes to this project are recorded in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Before 1.0 the API may change between minor versions.

## [Unreleased]

## [0.3.0-alpha.2] - 2026-12-29

### Added

- Dashed and dotted lines and outlines: `LinePattern.Dashed`, `LinePattern.Dotted` and `LinePattern.Custom` for a new overload of
  `Page.AddLine` and for `Rectangle.StrokePattern`. The corners of a dashed outline are always filled.
- Underlined and struck through text: `TextStyle.Underline` and `TextStyle.Strikethrough`, placed as the font of the style says, in the
  color of the text and without any change to the layout.
- Links: `Page.AddLink` with a `LinkArea` makes an area of the PDF lead to an `http`, `https`, `mailto` or `tel` address. Characters outside
  ASCII are percent encoded, and a server name is written in punycode.
- Document information in the PDF: `DocumentOptions.Title`, `Author`, `Subject`, `Keywords`, `Creator` and `Created`. A field that is not given is
  not written, and the date is written in UTC, so that the file does not depend on the time zone of the machine.
- WebP pictures (of an animated one the first frame).
- `ImageBox.Fit`: a picture can cover its box, with what reaches beyond it cut off, or be stretched to it. `ImageBox.Opacity` fades a picture.
- SVG drawings: `DocumentImage.LoadSvg` reads the shapes, groups and styles of a drawing, and `Page.AddImage` puts it on a page as vector paths.
  What is not supported is named in a warning (`HattatWarningKind.SvgFeatureNotSupported`, `DocumentImage.Warnings`), or fails the reading with
  `SvgOptions.ThrowOnUnsupported`. A drawing that is too much work to draw in its box (about a minute or more for a page image of an A4 page,
  longer on a larger page) is refused with a `HattatImageException`.
- The sample program (`samples/HelloHattat`) makes the invoice of an invented bookshop, with an SVG logo, underlined and dashed lines, a link and
  document information.
- In a report template, `LineElement.Pattern`, `RectangleElement.StrokePattern`, `ImageElement.Fit` and `ImageElement.Opacity`. An SVG drawing with
  parts that are not drawn, or not as the file says, is a `ReportWarningKind.ImagePartNotDrawn` warning of the report.
- The information of the PDF of a report: `ReportOptions.Title`, `Author`, `Subject`, `Keywords`, `Creator` and `Created`.

### Changed

- Two pictures that were loaded from the same bytes are written into a PDF file once.

### Fixed

- A `TextStyle.Language` that has not the form of a language tag that the library takes is treated as no language, instead of being handed to
  the shaping engine, which keeps every different value until the process ends. Among such values are those with a locale suffix (`tr.UTF-8`,
  `ro_RO@euro`) or a space at the end, tags that begin with `x-` or `i-`, and values longer than 35 characters.
- Control and format characters, line separators and lone surrogates in a font family name are shown as U+FFFD in warnings and error
  messages; the name itself is kept and matched as it is.

## [0.3.0-alpha.1] - 2026-12-23

### Added

- PNG and JPEG pictures on a page: `DocumentImage.Load` reads and checks a picture, `ImageBox` and `Page.AddImage` place it in a box
  at the largest size that keeps its proportions, and a grey tone is available. The PDF file and the page image draw it in the same place.
- `Page.AddText(TextLayout, ...)` puts a text on a page that is already laid out, as it is: the layout is made once and may be put on any number of
  pages and in any number of documents that have its collection of fonts.
- `TextLine.InkTop` and `TextLine.InkBottom` give the highest and the lowest ink of a printed line, measured from the top of its layout, so that
  what lies over or under a line of text can be told from the room that its font keeps around it.
- `Toykhan.Hattat.Reports`, a banded report engine in a package of its own. `Report.Render` makes a paginated `Document` from a template and rows of
  data. The template is written as C# objects (`ReportTemplate`, its sections and its elements); reading one from a file is not in this version.
  - The rows are grouped by up to three columns and put in order. A report has a report header and footer, a page header and footer, a header and a
    footer for each group, and a detail for each row.
  - The elements print texts, the values of columns and parameters, sums and counts, page numbers, lines, rectangles and pictures. Numbers and dates
    are written with the culture and the formats that the report is given, and never with those of the machine.
  - A text box can grow with its lines and push down what is under it. A section grows with its elements.
  - The pages are filled one by one. The headers of groups that are inside each other are kept with the first row after them, and the last row
    is kept with the footers that follow it; when the rows are not printed, a header is kept with the footers that follow it, up to the report
    footer. A section can start a page, and the headers that are marked to repeat are printed again at the top of every page that
    their group goes on to. `{page}` and `{pages}` give the number of the page and of the pages of the report.
  - The template is checked before any row is read, and every error is reported at once with its path (`Sections[2].Elements[5]`). What the data or
    the options lack (a column, a parameter, a picture) and what is cut is reported as a warning, without a value of a row in it.
  - The same template can make any number of reports at the same time, and a report can be cancelled.
- The two packages, `Toykhan.Hattat` and `Toykhan.Hattat.Reports`, are of one version, and the package of the reports depends on the library of
  exactly that version.

## [0.1.0] - 2026-12-23

### Added

- Repository skeleton, commit hooks and CI on eight systems (Linux glibc and musl, Windows, macOS; x64 and arm64).
- Internal building blocks for the first gate: font loading from application-supplied bytes, font subsetting
  that keeps glyph ids, single-direction shaping, and drawing of glyph runs with their source text.
- First-gate report (`docs/design/first-gate.md`) and notes on PDF text extraction
  (`docs/pdf-text-extraction.md`).
- Text layout written for the library, on Unicode 17.0.0: the bidirectional algorithm (UAX #9), line breaking
  (UAX #14) and script itemization (UAX #24), checked against the conformance files that Unicode publishes; shaping
  through HarfBuzz; wrapping with hanging spaces; left, right, centre and start/end alignment; a maximum number of
  lines or a height, with an ellipsis; measurement (`TextLayout`).
- Fonts supplied by the application (`FontCollection`): registration from bytes, streams and files (including font
  collection files), matching by family, weight and style with a reported nearest weight, a fallback chain, variable
  fonts at their default instance. The first face registered for a family, weight and style is kept; a later one is
  ignored.
- Document model built in code (`Document`, `Page`, `TextBox`, `TextStyle`, `Rectangle`, `Length`, `PageSize`, `Color`):
  pages with margins, text boxes, lines and rectangles.
- PDF output (`SavePdf`, `SavePdfAsync` with progress and cancellation): real text that reads back as the source text,
  fonts embedded as subsets, the same bytes every time (no date, no metadata).
- PNG output of a page (`RenderPage`) at 1 to 2400 dpi.
- Reports of what the fonts could not do (`HattatWarning`): a character that no font has, a weight that is not registered,
  a variable font, a family that is not registered; the choice of an exception or of silence for missing characters.
- Documentation (`README.md`, `docs/getting-started.md`, `docs/text-layout.md`, `docs/fonts.md`, `docs/output.md`) and a
  runnable sample (`samples/HelloHattat`). The code in the README and in the guides is compiled and run by the tests.
- The NuGet package `Toykhan.Hattat` for .NET 8 and .NET 10, with a symbols package and Source Link. It carries the license
  and the notices of the components that it redistributes, and depends on SkiaSharp and HarfBuzzSharp (MIT) only.

### Not in this version

- Images, SVG, links, rotation and clipping; PDF metadata and creation date.
- The banded report engine and the template format.
- More than one style in a text box, vertical text, hyphenation, justified text, line breaking that needs a dictionary,
  coloured emoji, and fonts of the operating system.
