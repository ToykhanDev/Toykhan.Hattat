# Design overview

This document describes what Hattat is made of and the rules that shape it. It is a summary; details are added
as each part is built.

## Status

The four layers below are built: text layout, the document model (text, lines, rectangles and PNG and JPEG pictures), the Skia backend with its PDF
and PNG output, and the report engine, which is a package of its own (`Toykhan.Hattat.Reports`). An SVG subset, links and document metadata are not
built yet, and the parts of this page that tell of them (and of WebP images) say what is planned. What a version contains is described in the
[README](../../README.md) and in the [changelog](../../CHANGELOG.md).

## Goals

1. Multilingual text is printed correctly and identically on every supported platform.
2. The same input produces the same page layout on every supported system.
3. A banded report engine produces a paginated document from a template and data.
4. Installation is adding one package. Nobody installs a native library or a system package separately.
5. The library and the packages it depends on directly are MIT licensed.

What counts as failure:

- Silently wrong output in any script: reversed digits, unjoined letters, empty boxes. A missing font is never
  passed over in silence; it produces a warning or an error.
- The same template giving a different page count on two systems.
- Installation that needs an extra step on some operating system.

## Four layers

Each layer knows only the one below it.

| Layer | Takes | Gives |
| --- | --- | --- |
| 1. Text layout | Text and a style | Lines of positioned glyph runs, and measurements |
| 2. Document model | Pages with positioned elements | A display list per page, independent of any backend |
| 3. Backend | A display list | A PDF or a page image |
| 4. Report engine | A template and data | A document model: bands, grouping, aggregates, growth, pagination |

The layers are tested separately: text layout and pagination are verified without drawing anything, and the
backend can be replaced.

### Text layout

Written in this project. It covers the Unicode bidirectional algorithm (UAX #9), line breaking opportunities
(UAX #14), script itemization (UAX #24), per-character font fallback, shaping through HarfBuzz, wrapping,
horizontal alignment, a maximum line count with an ellipsis, and measurement (width, height, line count,
baseline).

The first version handles horizontal text: left-to-right and right-to-left paragraphs and their mixtures,
joining scripts as far as HarfBuzz supports them, and line breaking for scripts written without spaces that do
not need a dictionary. The Unicode data tables are generated from the official data files by a tool in the
repository (`tools/unicode`) and committed as source, so that building the library needs neither the network nor
the data files. The Unicode version and the SHA-256 digest of every data file are pinned in the repository, and CI
generates the tables again on every change and fails if the committed ones differ.

### Document model

A document is a list of pages; a page holds positioned elements: text box, line, rectangle and image (PNG or JPEG; SVG and
link areas are planned). Lengths are carried by a length type with millimetre and point helpers; the internal unit is the point
(1/72 inch). Page size, orientation and margins are per page. Colours are sRGB. Elements overlap in drawing
order.

### Display list and backend

The document model produces a display list for every page: positioned glyph runs (font, size, glyph ids,
positions and the text they stand for), lines, rectangles and images (paths and links are planned). A backend consumes only this
list, so every layout decision is made before drawing and the PDF and the image show the same result.

The first backend is SkiaSharp. Glyph runs are handed over together with their source text and the mapping
between glyphs and text, which is what lets a PDF reader recover the original characters. Fonts with TrueType
outlines are embedded as subsets.

### Report engine

Bands: report header, page header, a group header and footer for each grouping level (up to three), detail,
report footer, page footer. Elements are placed freely inside a band. The engine groups, sorts, computes
aggregates (sum and count), grows rows with their content and paginates. The template is a C# object
(`ReportTemplate`); reading one from a file is planned. Data arrives as column names and rows; the library does not
connect to a database.

## Dependency rule

NuGet packages that the published packages depend on directly must be MIT licensed. Tools used only for testing
and building may carry another permissive license. The native libraries inside those packages keep their own
permissive licenses; they are inventoried in `THIRD-PARTY-NOTICES.md` and `LICENSES/`. Tables generated from
Unicode data files fall under the Unicode license. Every new dependency passes a license check in CI.

This rule is why text layout and the SVG reader are written here instead of taken from existing packages.

## Fonts come from the application

Fonts are registered with the library as files or streams, and the application defines the fallback chain.
The library never reads the fonts installed on the operating system. System fonts differ from machine to
machine; the same layout everywhere is possible only when the fonts travel with the input.

- If the requested family and weight are registered, that file is used. If the weight is not registered, the
  nearest one is used and a warning is recorded.
- Bold and italic are never synthesized.
- Each character is drawn with the first font that has a glyph for it: the family that was asked for, then the
  families of the fallback chain in order. A combining mark stays with the character before it, in a font that has
  both; if the first font with the character lacks the mark, the two move on to the next font together.
- A space, a digit or a punctuation mark (a character that belongs to no script) keeps the font of the character
  before it if that font has a glyph for it, within one run of one direction and one script. A character that starts
  such a run is looked up in the order of the chain. So the European digits in a sentence of Arabic, which are a
  left-to-right run of their own, are drawn in the family that was asked for when it has digits, and in the first
  font of the chain that has them otherwise.
- Control characters, the zero width space and joiners, directional marks and the other characters that a shaper
  hides take no room and are never reported; a tab is shaped as a space.
- When no registered font has a character, the application chooses the behaviour: an error, a warning with a
  placeholder glyph, or a silent placeholder. The default is the warning.
- The core package carries no font files.

## Output

A document is written as a PDF to a stream, and one of its pages is drawn as a PNG image at a chosen resolution, as bytes or to a stream. Text in the
PDF is real text and can be selected and searched. Metadata, links and a creation time are not written yet, so the same document gives the same
bytes every time it is saved.

## Images and SVG

PNG, JPEG and WebP images. For SVG the library has its own reader that draws a subset: paths, basic shapes,
flat fill and stroke, groups, transforms and `viewBox`. An unsupported SVG feature is reported by name when the
file is loaded and the application chooses between an error and a warning. Scripts inside SVG files are never
executed.

## Supported systems

| System | Architectures |
| --- | --- |
| Linux (glibc) | x64, arm64 |
| Linux (musl) | x64, arm64 |
| Windows | x64, arm64 |
| macOS | arm64, x64 |

The native libraries arrive with the package. On Linux the variant without system dependencies is used. The
whole test suite runs on each of these systems for every change; a system that cannot be covered is removed
from the list and the removal is documented.

Target frameworks are `net8.0` and `net10.0`.

Culture data differs between systems, so identical layout is promised under these conditions: sorting and
grouping compare by code point by default, and number and date separators and patterns can be given
explicitly. When culture-based formatting or sorting is chosen, the result depends on that system's culture
data.

## Verification

- The conformance files published by Unicode for bidirectional text and line breaking; every line must pass.
- Display list comparisons for layout and pagination; the display list must be identical on every system.
- Golden image comparisons for drawing, with a small tolerance between systems.
- Reading the produced PDF back: text, page count and page size.

## Not in the first version

Flow layout and tables, charts, barcodes, encryption, form fields, attachments, digital signatures,
accessibility tags and PDF/A validation, bundled font packages, variable fonts, hyphenation and justification,
dictionary-based line breaking (Thai and similar), vertical text, colour emoji, CMYK and spot colours,
conditional formatting and formulas, subreports, the rest of SVG, WebAssembly and mobile, and a visual designer.

Reading, editing, merging or signing existing PDF files and converting HTML or Word documents are not goals of
this library.
