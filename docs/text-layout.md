# Text layout

The library lays text out itself. It does not hand text to a system text engine, so the same text gives the same lines, to the
same fraction of a point, on every supported system. This page says what is implemented, how that is checked, how lines are made, and
where the layout stops. How to use it is in [getting-started.md](getting-started.md).

## What is implemented, and how it is checked

| Part | Standard | How it is checked |
| --- | --- | --- |
| Bidirectional text (mixed left-to-right and right-to-left) | UAX #9 | The Unicode files `BidiTest.txt` and `BidiCharacterTest.txt`: every line passes; no line is on a list of exceptions. |
| Where a line may end | UAX #14 | The Unicode file `LineBreakTest.txt`: every line passes, none is skipped. |
| Which script each part of the text is in | UAX #24 | There is no official test file for this part. The expected values are written in the tests of the repository. |
| Shaping (joining letters, ligatures, marks) | HarfBuzz | Measured by HarfBuzz and not by the drawing library; the layout uses HarfBuzz's advances. |

- **The Unicode version is 17.0.0.** The data tables are generated from the official data files, which are pinned by SHA-256 digest, and
  are committed to the repository as source. The continuous integration build fetches the files again, generates the tables again and
  fails if the committed ones differ; so the tables are never edited by hand and the build needs no network.
- **The layout is the same on every system.** The units inside the layout are whole numbers of 1/64 of a point, and no decision is made
  with floating point numbers or with anything that depends on the culture of the machine. A sample document is laid out on every supported
  system and compared with a committed file of its lines and glyphs.

## Paragraphs and direction

- A text is cut into **paragraphs** at the characters that must end a line (line feed, carriage return, the two together, the line and
  paragraph separators, form feed, line tabulation, next line). A paragraph keeps its end character. A text that ends with a line end has
  no empty line after it, and two line ends in a row make an empty line. An empty text is one empty line.
- **Direction.** By default each paragraph takes its direction from its first strong character (`TextDirection.Auto`);
  `LeftToRight` and `RightToLeft` force it. Right-to-left text is put in the order in which it is seen.
- **Alignment.** `Start` (the default) is the left for left-to-right text and the right for the other; `End` is the opposite; `Left`,
  `Right` and `Center` do not depend on the direction.

## Lines

- **A line ends where UAX #14 allows it**, at the nearest opportunity before the first cluster that does not fit.
- **An emergency break.** A word that is wider than the box is broken between clusters; a line has at least one cluster, so every line
  makes progress (a width of zero gives lines of one cluster).
- **Spaces that end a line hang.** They stay on the line, outside its width: they are not counted in `TextLine.Width`, and a line never
  overflows because of them. In right-to-left text they hang over the left edge. The same holds for the characters that end a paragraph, for
  the characters that take no room and for the marks that are not drawn (see below): they hang, and a mark that is not drawn is never a
  line of its own, but goes with the letter that follows it.
- **A tab is one space wide.** It is shaped as a space, there are no tab stops, and it is drawn as a space. It is seen, so unlike a space
  it counts in the width, also at the end of a line. (The text that the PDF holds is still the tab; see
  [pdf-text-extraction.md](pdf-text-extraction.md).) A no-break space counts too.
- **Height of a line.** The ascent, the descent and the line gap that the font file gives, the largest of each of the fonts that the
  paragraph uses; or the font size times `TextStyle.LineHeight` if the style sets one. The baseline is at the distance of the ascent below
  the top of the line.
- **Ink of a line.** `TextLine.InkTop` and `InkBottom` are the top of the highest ink of the line and the bottom of the lowest, measured
  from the top of the layout. The ink of a glyph is the box that the font gives for it (the box that a TrueType font stores with the
  glyph; for a CFF font, the box of the points of its outline), at the size of the text and where the line puts it (a mark above a letter,
  every font of the line, the ellipsis of a cut line), taken outward to 1/64 of a point (less a thousandth of a step of noise). That box
  is mostly within a step of the outline, but it can be somewhat larger; and where the box that a font gives is smaller than its outline,
  the part of the outline that is out of the box is outside the bounds. They are not tied to the box of the line: a line height below what
  the font needs puts the ink out of it. A line with no ink has both at its baseline.
- **Shaping and cuts.** A line is cut only at a cluster boundary, and where HarfBuzz says that a cut changes the glyphs (a kerned pair, the
  form of an Arabic letter at the end of a word) the part of the line is shaped again, so the letters are right on both sides of the cut.

## Characters that are not drawn

- **Control characters** (the tab apart), line and paragraph separators, and the **format characters that HarfBuzz hides** (the zero width
  space and joiners, the directional marks and controls, the soft hyphen, the byte order mark, the variation selectors, the tag
  characters) are not drawn and take no room.
- **Format characters that HarfBuzz does not hide are drawn.** A sign before a number (U+0600 to U+0605, U+06DD) or the end-of-verse mark
  of Arabic is drawn when the font has it, and is reported as a missing character when it does not. They are letters for the layout, not
  invisible marks.

## The ellipsis, `MaxLines` and `Height`

- **The mark** is the character U+2026 if a font of the style has it, otherwise three full stops. It stands at the **logical** end of the
  text, so in right-to-left text it is seen at the left of the line. The kept text and the mark are shaped together, like any text.
- **What hangs is not kept before the mark.** The spaces and the invisible characters at the end of a line are left out, by the same
  rule that makes them hang, so "Hello " is not cut to "Hello …".
- **Where the cut falls.** The longest text that fits with the mark is kept; if no text fits, the line is the mark alone. The cut is found
  with a search near where the advances say it should be, a bounded number of steps at a time, so the work is that of the line once. A cut
  that does not fit is never chosen; with widths that are very irregular (a letter at the end of a word wider than the same letter inside
  it) the cut may be one cluster shorter than the longest that would fit.
- **`MaxLines`** prints at most that many lines. **`Wrap` off** makes a paragraph one line and cuts it where it is wider than the box.
- **A box with a `Height` is a box with `MaxLines`.** It prints as many lines as fit in the height (the height divided by the height of the
  first line, without the remainder, and at least one line), or `MaxLines` if that is smaller, and ends the last line with the ellipsis if
  there is more text. The warnings, and the exception of `MissingGlyphBehavior.ThrowException`, come from every paragraph that has a
  printed line, also from the part of it that is cut off. A character that no font has in a paragraph that starts after the last printed
  line is neither reported nor an error. The height of a line is found with a layout of one line, so the paragraphs that are cut off are
  not laid out at all.
- **`TextLayout.Text`** is the text that was given; `TextLine.TextStart` and `TextLength` show the part that a line keeps, and the
  ellipsis is only in the glyphs of the line. `IsTruncated` tells that something was cut.

## What is reported about fonts

A weight or style that the family does not have (`FontWeightSubstituted`) and a variable font (`VariableFontDefaultInstance`) are reported
**once for each face that draws some of the text**, naming the face, and not for each style or each character. A face that draws none of
the text is not reported; a font of the fallback chain that is itself a substitute has a warning of its own. A character that no font has
is reported once for each different character. See [fonts.md](fonts.md).

## Known limits

The library does not do the following, and does not pretend to:

- **One style for each text box.** The whole text has one family, size, weight and colour; there is no bold word inside a paragraph.
- **No line breaking that needs a dictionary.** Thai, Lao, Khmer and Burmese have no spaces between words. Without a dictionary UAX #14 gives no break opportunity inside such a run
  of letters, so it is cut only where there is a space or other punctuation, or, when a word does not fit, between clusters.
- **No hyphenation and no justified text.**
- **No vertical text.**
- **No coloured emoji.** An emoji is drawn with a font that has monochrome outlines for it, or is reported as a missing character.
- **HarfBuzz clusters, not Unicode grapheme clusters.** Where the layout has to cut inside a word (an emergency break, the end of a text
  that is cut) it cuts between the clusters that HarfBuzz reports for the shaped text. For most text they are the same as grapheme
  clusters, but not for all of it.
- **No tab stops.** A tab is one space (see above).
- **A cut line is read without what is before it.** The direction of the text of a line that is cut is worked out from that line and the
  direction of the paragraph, not from the letters of the lines before it, so it can be seen in another order than the whole line. In a
  right-to-left paragraph that has Arabic letters on an earlier line, `1+2` is seen as `2+1` on a whole line and as `1+2` on a cut one.
