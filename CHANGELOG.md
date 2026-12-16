# Changelog

All notable changes to this project are recorded in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Before 1.0 the API may change between minor versions.

## [Unreleased]

## [0.3.0-alpha.1]

### Added

- PNG and JPEG pictures on a page: `DocumentImage.Load` reads and checks a picture, `ImageBox` and `Page.AddImage` place it in a box
  at the largest size that keeps its proportions, and a grey tone is available. The PDF file and the page image draw it in the same place.
- `Toykhan.Hattat.Reports`, a banded report engine in a package of its own: the template of a report as C# objects (`ReportTemplate`,
  its sections and its elements), the data and the options of a report, and the check of a template, which finds every error
  before any row is read and reports each with its path (`Sections[2].Elements[5]`).
- The two packages, `Toykhan.Hattat` and `Toykhan.Hattat.Reports`, are made, checked and published together, and are of one version. The reports
  depend on the library by that exact version. The check of a package knows each of them by its id, and the GitHub release of a prerelease is
  marked as one.

## [0.1.0]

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
