# Reading text back from a PDF

A PDF page stores glyphs, not characters. Whether a reader can give the original text back (for copying,
searching or indexing) depends on what the file records next to the glyphs and on how the reader interprets it.
This page describes what Hattat writes, what is verified, and where readers are known to differ.

## What Hattat writes

Text is shaped before it is drawn, so a line reaches the PDF as glyph ids and positions. Hattat hands every
glyph run to the backend together with its source text and the map between glyphs and text (the clusters). The
source text is the text that was put in, not what the shaper is given for it: a tab is a tab (the shaper is given a
space), and a control character is itself (the shaper is given a zero width space). The one character that is left
out is U+0000, which many readers take for the end of a string. With that, the PDF records:

- **A Unicode value per glyph** (the font's `ToUnicode` map) where one glyph stands for exactly one character.
- **`ActualText` on a marked-content span** for every cluster where that simple relation does not hold: one
  glyph for several characters (a ligature such as lam-alef), several glyphs for one character (a letter drawn
  as a base glyph plus a separate dot glyph), or a shaped form whose glyph has no character of its own. The
  `ActualText` holds the source characters of the cluster in logical order.
- **`ReversedChars`** around right-to-left runs. Glyphs are written in visual order, left to right; the mark
  tells a reader that the units inside are in reverse reading order.

Without the source text, the same drawing gives Arabic back as presentation forms and some Chinese characters
as look-alike code points. This is why glyph runs always carry their text.

## What is verified

The tests rebuild the logical text from these records alone, without any reader heuristics: glyphs are taken
in content order; a span with `ActualText` counts as one unit with that text; every other glyph is a unit with
its Unicode value; inside `ReversedChars` the units are reversed as whole units. The result must equal the
source text exactly (without U+0000, which the file does not have).

This holds, on every supported system, for:

| Text | Font used in the test |
| --- | --- |
| Turkish, including dotted and dotless i | Noto Sans (TrueType outlines) |
| Arabic drawn with separate dot glyphs | Noto Sans Arabic (TrueType outlines) |
| Arabic with lam-alef ligatures | DejaVu Sans (TrueType outlines) |
| Chinese | A subset of Noto Sans CJK SC (CFF outlines) |
| A line that mixes Latin and Arabic runs | Noto Sans and Noto Sans Arabic |

The same holds when the fonts are embedded as subsets.

## Readers interpret the records differently

A correct record does not guarantee that every reader returns the same string. The behaviour of one widely
used reader is pinned by tests, so that a change in either direction is noticed.

### poppler (`pdftotext`)

Used by many Linux document viewers and indexing tools. Pinned against poppler 24.02 (the version the Linux
CI image installs); poppler 26.01 gave the same results. Builds differ: the `pdftotext` that ships with Git for
Windows reads the ligature line correctly and places the extra spaces differently.

| Case | Result |
| --- | --- |
| Latin (Turkish) | Exact |
| Chinese | Exact |
| Arabic, font where every letter is a single glyph | Exact |
| Arabic, lam-alef ligature (one glyph, two characters) | The two letters of each ligature come out swapped; all other letters are exact |
| Arabic, font that draws dots as separate glyphs (several glyphs, one character) | All letters are exact and in order, but a space appears next to each such letter |
| Arabic paragraph with a number in it | The parts (the Arabic before the number, the number, the Arabic after it) come out in the order of the text or in the order of sight, whichever the reader ends with for the same file; the letters are all there and the number is in one piece |

The first two deviations come from how this reader places the characters of an `ActualText` span that belongs to a
right-to-left run; the file content is the same in the exact and the deviating cases. Searching for a word that
contains such a letter can fail in tools built on this reader. The order of the parts of a paragraph with a number in it is
the reader's own: the records of the file are in the order of the text, and the tests read them back from the file, without a reader.

If text extraction in such tools matters for your documents, the choice of Arabic font makes a difference:
fonts that carry each dotted letter as a single glyph avoid the spacing deviation, and fonts without ligature
glyphs avoid the swap.

### Other readers

Browser PDF viewers (PDF.js, PDFium) and Adobe Acrobat are **not verified** yet.

## Font outlines

- Fonts with **TrueType outlines** (`glyf` table; usually `.ttf`) are embedded as font programs, and only the
  glyphs that are used are embedded.
- Fonts with **CFF outlines** (usually `.otf`, including the common CJK `.otf` and `.ttc` files) are written by
  the current backend as Type 3 fonts: each glyph becomes a drawing procedure. The text is still read back
  correctly and the file stays small, but some viewers render Type 3 text with lower quality on screen.

Prefer fonts with TrueType outlines where you have the choice.
