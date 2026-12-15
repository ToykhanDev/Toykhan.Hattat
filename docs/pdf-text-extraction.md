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

## Missing characters and control characters

What the text of the file holds for a character that is not an ordinary letter is the character that was put in, with two exceptions: U+0000 is not written, and a surrogate that has no pair is read back as U+FFFD.

- **A character that no font has** is drawn as the placeholder glyph of its font (its glyph 0, often an empty box) and is not written as
  U+0000 or as any other stand-in: what is read back is the original character. The library reports it as well (`MissingGlyph`).
- **A tab** is drawn as one space wide (it has no tab stop) and is read back as a tab.
- **Zero width characters and the characters that control the direction of text** (the zero width space and joiners, the directional
  marks) and **control characters** such as U+0001 or U+007F are not drawn and take no room. They are read back as themselves.
- **The end of a paragraph** (a line feed, say) is read back at the end of its line.
- **U+0000 is not written.** Many readers take it for the end of a string and would cut the text there, so the text of the file is read
  back without it. A text that is nothing but U+0000 draws nothing and has no text.
- A surrogate that has no pair is not text and is read back as U+FFFD, the replacement character.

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

## Known limitations

- **Right-to-left text in other readers.** The text records of the file are in the order of the text (the order in which it is read),
  and the tests read them back from the file without a reader. A reader does not have to use them in that order. For an Arabic paragraph
  with a number in it, poppler (`pdftotext` 26.01) gives the parts in the order of the text or in the order of sight, whichever it ends
  with for the same file. The letters are all there and the number is in one piece in both. This is a known limit of what the library
  can promise: what a reader does with a correct file is the reader's own.

## Font outlines

- Fonts with **TrueType outlines** (`glyf` table; usually `.ttf`) are embedded as font programs, and only the
  glyphs that are used are embedded.
- Fonts with **CFF outlines** (usually `.otf`, including the common CJK `.otf` and `.ttc` files) are written by
  the current backend as Type 3 fonts: each glyph becomes a drawing procedure. The text is still read back
  correctly and the file stays small, but some viewers render Type 3 text with lower quality on screen.

Prefer fonts with TrueType outlines where you have the choice.
