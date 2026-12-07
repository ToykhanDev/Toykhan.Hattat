# First gate

Before any feature work, four technical criteria had to hold on every supported system. This page records
what was proved, by which tests, and what was learned. All numbers are taken from the CI logs of the pull
request that introduced this page; nothing here is an estimate.

## Result

All four criteria hold on all eight supported systems.

| Criterion | Linux glibc x64 | Linux glibc arm64 | Linux musl x64 | Linux musl arm64 | Windows x64 | Windows arm64 | macOS arm64 | macOS x64 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1. Text read back from the PDF equals the source text | pass | pass | pass | pass | pass | pass | pass | pass |
| 2. TrueType fonts are embedded as subsets | pass | pass | pass | pass | pass | pass | pass | pass |
| 3. Native libraries load and expose the subsetting functions | pass | pass | pass | pass | pass | pass | pass | pass |
| 4. Works without system font infrastructure | pass | pass | pass | pass | pass | pass | pass | pass |

The suite has 68 tests. The glibc, Windows and macOS jobs run it on `net8.0` and `net10.0`; the musl jobs run
it on `net10.0` in an Alpine container.

## Criteria and the tests that prove them

### 1. Text read back from the PDF equals the source text

Turkish, Arabic (with lam-alef ligatures, and with letters drawn as base and dot glyphs), Chinese, and a line
that mixes Latin and Arabic runs. The logical text is rebuilt from the records in the PDF alone and must equal
the source exactly.

- `PdfTextRoundTripTests` (10 tests)
- `RasterTests.Glyphs_are_drawn_where_shaping_put_them` checks, from the positions recorded in the PDF, that
  every glyph is drawn at the place shaping gave it
- `SubsetEmbeddingTests.Text_reads_back_exactly_from_the_subset_pdf`,
  `Arabic_with_separate_mark_glyphs_reads_back_exactly_from_the_subset_pdf`,
  `Cff_font_is_written_as_type3_and_text_still_reads_back`, `Gate_page_text_reads_back_line_by_line`

How readers other than the test's own interpret the same records is described in
[../pdf-text-extraction.md](../pdf-text-extraction.md).

### 2. TrueType fonts are embedded as subsets

The backend embeds the font program it is given in full, so Hattat subsets the font first, through the
subsetting functions of the HarfBuzz native library, keeping glyph ids unchanged so that shaped runs stay
valid.

- `FontSubsetterTests` (7 tests)
- `SubsetEmbeddingTests.Truetype_font_is_embedded_as_the_subset_we_supplied`,
  `Subset_pdf_is_at_most_a_quarter_of_the_full_font_pdf`
- `RasterTests.Subset_and_full_font_render_identical_pixels`,
  `Missing_character_placeholder_survives_subsetting`

Measured with one line of Turkish text in Noto Sans Regular at 14 pt:

| | Bytes |
| --- | --- |
| Font file | 621,572 |
| Subset font | 25,404 |
| PDF with the full font | 318,441 |
| PDF with the subset font | 9,891 |

The sizes are the same on every system to within one byte. The page drawn with the subset font is
pixel-identical to the page drawn with the full font. The subset keeps the outline of glyph 0, so a character
that the font lacks stays visible as a placeholder box.

### 3. Native libraries load and expose the subsetting functions

The managed HarfBuzz wrapper does not surface the subsetting API, so Hattat calls seven native functions
directly. A test checks on each system that the native library loads and exports every one of them, and fails
with the name of the system and the function otherwise.

- `NativeLibrariesTests` (9 tests)

### 4. Works without system font infrastructure

Every font in the tests is loaded from bytes; no system font is consulted. On Linux the Skia native package
without system dependencies is used, and the musl jobs run in a plain SDK container with no font packages
installed.

- The whole suite on the `musl` jobs.

## Same layout on every system

Shaping results (glyph ids, clusters and positions rounded to 1/64 pt) are compared with one golden file,
`shaping-v1.json`, and are identical on all eight systems
(`HarfBuzzShaperTests.Shaping_matches_the_golden_file_on_every_platform`).

Pixels are compared with a golden image made on Linux x64
(`RasterTests.Gate_page_matches_the_golden_image_within_tolerance`). Each of the four lines is compared on its
own. Two numbers are measured per line: the ink ratio (the smaller ink pixel count divided by the larger; 1 means
the same amount of ink) and the mean absolute grey difference on ink pixels (0 to 255).

| System | Turkish | Arabic, dot glyphs | Arabic, ligatures | Chinese (CFF) |
| --- | --- | --- | --- | --- |
| Linux glibc x64, musl x64 | 1.0000 / 0.00 | 1.0000 / 0.00 | 1.0000 / 0.00 | 1.0000 / 0.00 |
| Linux glibc arm64, musl arm64 | 1.0000 / 0.00 | 1.0000 / 0.01 | 1.0000 / 0.00 | 1.0000 / 0.00 |
| macOS arm64, macOS x64 | 0.9976 / 4.96 | 0.9866 / 5.14 | 0.9962 / 4.72 | 0.9901 / 1.39 |
| Windows x64, Windows arm64 | 0.9878 / 8.18 | 0.9831 / 6.50 | 0.9752 / 8.41 | 0.9580 / 20.13 |

The four Linux systems reproduce the golden image almost exactly, so their limits are tight: an ink ratio of at
least 0.995 and a mean difference of at most 1. Those limits catch faults as small as a dropped accent. Windows
and macOS rasterize glyphs with their own font engines; their limits (0.93 and 25) catch gross faults such as a
missing or unjoined line, and the layout itself is covered on every system by the shaping golden file and the
position test. Golden images per system would allow tight limits everywhere; that is left for later.

## Pinned versions

| Package | Version |
| --- | --- |
| SkiaSharp, SkiaSharp.NativeAssets.Linux.NoDependencies | 4.153.1 |
| HarfBuzzSharp, HarfBuzzSharp.NativeAssets.Linux | 14.2.1.301 |

## What was learned

- **Arabic fonts differ in how they build letters, and both ways matter.** Current Noto Arabic fonts draw
  dotted letters as a base glyph plus a dot glyph and shape lam-alef as two glyphs. Other fonts, DejaVu Sans
  among them, have a single lam-alef ligature glyph. The tests keep one font of each kind.
- **The shaping language is fixed.** HarfBuzz would otherwise take the language from the locale of the
  process, and the same text could shape differently on two machines. A way to choose the language belongs to
  the public API that comes next.
- **`pdftotext` builds disagree with each other.** See the known limits below.

## Known limits

- **poppler.** With poppler 24.02 and 26.01, `pdftotext` returns the letters of a right-to-left lam-alef
  ligature swapped, and adds a space next to each Arabic letter that a font draws as base and dot glyphs. The
  records in the PDF are correct in both cases. The behaviour is pinned by `PopplerReaderTests`, which run on
  the Linux x64 job only, so a change in either direction is noticed. Details and advice on font choice are in
  [../pdf-text-extraction.md](../pdf-text-extraction.md).
- **Other readers.** Browser PDF viewers and Adobe Acrobat are not verified.
- **CFF outlines.** Fonts with CFF outlines are written as Type 3 fonts. Text is read back correctly and files
  stay small; on-screen quality in some viewers is lower.
- **Pixel differences between systems.** Windows and macOS differ from Linux in antialiasing, most on text with
  CFF outlines. Layout is identical; the image comparison is tight on Linux only.
- **Font lifetime.** A font face may be disposed while other threads use it; its native objects are released
  when the last use ends.
