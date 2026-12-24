# Fonts

**The application supplies the fonts.** The library has no font of its own and never reads the fonts of the operating system (there
is no option to turn that on). The same document therefore looks the same on every machine that gets the same font
files. The code of this page is compiled and run by the tests. It needs `using Toykhan.Hattat;`, and it reads `fontFolder` and `outputFolder`
as the folder of your font files and the folder to write to.

## Registering fonts

<!-- sample: register-fonts -->
```csharp
using var fonts = new FontCollection();

// A font is added from a file, from bytes or from a stream. The result is the list of the families that the call registered.
var regular = fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));                  // ["Noto Sans"]
fonts.Add(File.ReadAllBytes(Path.Combine(fontFolder, "NotoSans-Bold.ttf")));
using (var arabic = File.OpenRead(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf")))
{
    fonts.Add(arabic);
}

// A face with the family, weight and style of one that is registered already is ignored; the first stays. Nothing is thrown, and
// the list of families is empty.
var again = fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));                    // []
Console.WriteLine($"{regular.Count} family at first, {again.Count} the second time");

// Characters that the requested family has no glyph for are looked up in the fallback chain, in this order.
fonts.SetFallback("Noto Sans", "Noto Sans Arabic");
Console.WriteLine(string.Join(", ", fonts.Families));                                           // Noto Sans, Noto Sans Arabic

// Bold is its own face (weight 700); italic would be another. A style that has no face is reported and never made up.
var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A5, Length.Mm(15));
page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Bold, from its own face",
    Style = new TextStyle { FontFamily = "noto sans", Weight = 700 },                           // family names ignore case
});

using (var pdf = File.Create(Path.Combine(outputFolder, "fonts.pdf")))
{
    document.SavePdf(pdf);
}
```

- A font is added from a file (`AddFile`), from bytes (`Add(ReadOnlyMemory<byte>)`) or from a stream (`Add(Stream)`, read from its
  position to its end and left open). Each call returns the names of the families that it registered.
- The bytes are copied: the caller may reuse its buffer at once. Add a font once and keep the collection for the life of the
  application; a collection can be shared by several documents (see the rules for threads in [getting-started.md](getting-started.md)).
- A file may hold several faces (a font collection, usually `.ttc`). Every face of it is registered. A file may list at most 256 faces;
  a file that lists more is refused with a `HattatFontException`, and nothing of it is registered. The faces of a file share one copy of it, so a file
  of 20 MB with five faces takes about 20 MB of memory; a face that is skipped as a duplicate keeps no copy.
- A file that is not a font, or is damaged, is refused with a `HattatFontException` and nothing of it is registered.
- `Dispose` releases the native font objects. A layout or a document that is using a face at that moment finishes the step it is in. After it,
  adding a font, `SetFallback`, laying out text with the collection, putting a finished layout of it on a page, and drawing or saving a page or a
  document that has text throw `ObjectDisposedException`; `Families` and `Fallback` can still be read. Dispose the collection after the documents
  that use it are done.
- Check the license of a font before you embed it. A PDF holds the glyphs of the text that was printed, as a subset of the font.

## How a font is found

Every face is told apart by its **family**, its **weight** and whether it is **italic**, which the library reads from the font file (the
family from the `name` table, the weight and the style from the `OS/2` and `head` tables).

- **The family name** is compared as ordinal text without regard to case (`"noto sans"` finds `Noto Sans`), the same in every culture.
  `FontCollection.Families` lists the families in the order that they were first registered, spelled as they were first registered.
- **The weight** is a number from 1 to 1000 (`TextStyle.Weight`, 400 regular, 700 bold). If the family has no face of that weight, the
  **nearest** weight is used (the heavier of two that are equally near) and the layout reports `FontWeightSubstituted`.
- **Italic.** If the family has no italic face, the upright one is used (and the other way round) and the layout reports it.
- **Nothing is made up.** The library does not make a font bolder by drawing it twice and does not slant it. If you want bold, register
  a bold face.

### The first face stays

When a second face has the same family, weight and italic as one that is registered already, **the first one registered is kept and
the later one is ignored.** Nothing is thrown, and the list that `Add` or `AddFile` returns has no name for the ignored face. For
example, if two different files both hold "Noto Sans Bold" (say, a file of one release and a file of another), the text is set in the
one that was added first, whichever order they are listed in the folder; add the one that you want first. The same file added twice
registers once (the second call returns an empty list). The rule is simple on purpose: which face is used depends on nothing but the order of the calls.

## The fallback chain

`SetFallback("Noto Sans", "Noto Sans Arabic")` sets the families that are tried, in this order, for a character that the family of the
text has no glyph for. The chain is set once, before the collection is used. Each family of the chain is matched for the same weight
and style as the text.

- **Each character** is drawn with the first font that has a glyph for it: the face of the requested family, then the face of each
  family of the chain.
- **A combining mark** stays with the character before it, in a font that has both; if the first font has the character but not the
  mark, the two move on to the next font together.
- **A space, a digit or a punctuation mark** belongs to no script and keeps the font of the character before it, as long as that font
  has a glyph for it and the run has one direction and one script.
- **A family that is not registered** is reported (`FontFamilyNotFound`) and the first family of the chain is used instead. With no
  chain at all, `AddText` throws a `HattatFontException`.

## Variable fonts

A variable font is registered as one face, at its **default instance**; no other instance is chosen, whatever weight the text asks
for. The layout reports `VariableFontDefaultInstance` once for each such font that draws some of the text. Use static font files where
you need more than one weight.

## Characters that no font has

The default is to draw the **placeholder glyph** of the font (its glyph 0, often an empty box) and to report `MissingGlyph`, once for
each different character. The other choices (`DocumentOptions.MissingGlyphs`) are an exception that names the character, and the
placeholder without a report. Nothing is dropped without a trace. The PDF reads back as the character that was put in, not as the
placeholder (see [pdf-text-extraction.md](pdf-text-extraction.md)).

## Font outlines and readers

- Prefer fonts with **TrueType outlines** (`glyf` table, usually `.ttf`). They are embedded as font programs and only the glyphs that
  are used are kept. Fonts with CFF outlines (usually `.otf`) are written as Type 3 fonts, which some viewers draw with lower quality on
  screen. The measurements that led to this advice are in [design/first-gate.md](design/first-gate.md), and the details are in
  [pdf-text-extraction.md](pdf-text-extraction.md#font-outlines).
- **Arabic.** Choose the font with the readers of the PDF in mind. Fonts that carry each dotted letter as a single glyph, and fonts
  without ligature glyphs, are read back more exactly by some external readers (copying and searching text in the file). The page
  [pdf-text-extraction.md](pdf-text-extraction.md) lists what is known about the readers that were tried.
