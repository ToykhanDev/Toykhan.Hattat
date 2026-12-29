# Underlines, line patterns and links

Text that is underlined or struck through, lines and outlines that are dashed or dotted, and links in a PDF. Each example is complete and is compiled
and run by the tests of the repository. Everything is in the `Toykhan.Hattat` namespace (`using Toykhan.Hattat;`), `fontFolder` and `outputFolder`
are the folder of your font files and the folder to write to, and the shop, the names and the figures in the examples are invented.

## Underlined and struck through text

`TextStyle.Underline` draws a line under the text and `TextStyle.Strikethrough` a line through it.

<!-- sample: underline -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A5, Length.Mm(15));
var title = page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Invoice 481",
    Style = new TextStyle { FontFamily = "Noto Sans", Size = 18, Underline = true },
});
page.AddText(new TextBox
{
    Y = title.Height + Length.Mm(3),
    Width = page.ContentWidth,
    Text = "Price before the discount: 24.00",
    Style = new TextStyle { FontFamily = "Noto Sans", Strikethrough = true },
});

using var pdf = File.Create(Path.Combine(outputFolder, "underline.pdf"));
document.SavePdf(pdf);
```

- Each printed line has one straight line along it, from its first letter to its last. The spaces that start a line are under it, the spaces that
  hang at the end of it are not, the ellipsis of a line that is cut is, and a line that is empty or has only spaces has none. A tab and a no-break
  space do not hang, so the line runs under them.
- The line has the colour of the text and is drawn before the letters, so a letter that hangs crosses it; it does not step around the tails of the
  letters. It changes nothing in the layout: the lines, their measures and the warnings are those of the same style without it. Right-to-left text
  is the same.
- The place and the thickness are those that the font file gives for the face of the style (of the first family of the fallback chain if the family
  is not registered), whichever fonts draw the letters. A font that gives no usable value gets a default for each line: a thickness of 5 % of the size
  of the text, an underline with its top 7.5 % of the size under the baseline, and a strikeout with its top 30 % of the size above it. A thickness
  above a fifth (20 %) of the size, or a place more than the size away from the baseline, is taken to be damaged and is not used.

## Dashed and dotted lines

`Page.AddLine` has an overload with a `LinePattern`, and `Rectangle.StrokePattern` gives the pattern of an outline.

<!-- sample: line-patterns -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A5, Length.Mm(15));
var ink = Color.FromHex("#1F3A5F");

page.AddLine(Length.Zero, Length.Zero, page.ContentWidth, Length.Zero, Length.Mm(0.5), ink, LinePattern.Dashed);
page.AddLine(Length.Zero, Length.Mm(4), page.ContentWidth, Length.Mm(4), Length.Mm(0.5), ink, LinePattern.Dotted);
page.AddLine(Length.Zero, Length.Mm(8), page.ContentWidth, Length.Mm(8), Length.Mm(0.5), ink, LinePattern.Custom(Length.Mm(6), Length.Mm(1)));
page.AddRectangle(new Rectangle
{
    Y = Length.Mm(12),
    Width = page.ContentWidth,
    Height = Length.Mm(30),
    Stroke = ink,
    StrokeWidth = Length.Mm(0.5),
    StrokePattern = LinePattern.Dashed,
});
page.AddText(new TextBox
{
    X = Length.Mm(3),
    Y = Length.Mm(15),
    Width = page.ContentWidth - Length.Mm(6),
    Text = "Cut here and send the slip back with the books.",
    Style = new TextStyle { FontFamily = "Noto Sans" },
});

using var pdf = File.Create(Path.Combine(outputFolder, "patterns.pdf"));
document.SavePdf(pdf);
```

- `LinePattern.Solid` (the default) has no gaps. `LinePattern.Dashed` has dashes of 3 widths of the line with gaps of 2 widths, and
  `LinePattern.Dotted` has dashes of 1 width with gaps of 1 width, so its dashes are small squares. `LinePattern.Custom(dash, gap)` has lengths of
  its own, whatever the width of the line is.
- The dashes have flat ends. On a line the pattern starts at the first end, and the last dash ends at the second one, where it may be cut.
- In a dashed outline the four corners are filled squares of the width of the outline, and each side between them starts and ends with a gap; the
  dashes keep their length and the gaps are made equal so that whole dashes fit. The outline stays inside the rectangle. A rectangle that is not wider
  and higher than twice the width of its outline is all outline and is drawn solid.
- A line, or a side of an outline, that would have more than 100,000 dashes is refused with an `ArgumentException`.

## Links

`Page.AddLink` takes a `LinkArea`: a rectangle of the page that leads to an address when it is chosen in the PDF. Nothing is drawn for it, so put the
text or the picture that says where it leads at the same place. A page image (`RenderPage`) has no link.

<!-- sample: links -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A5, Length.Mm(15));
var text = page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Track your order",
    Style = new TextStyle { FontFamily = "Noto Sans", Color = Color.FromHex("#1F3A5F"), Underline = true },
});

// The link draws nothing: it is put over the text that says where it leads.
page.AddLink(new LinkArea { Width = text.Width, Height = text.Height, Uri = "https://bookshop.example/orders/481" });

using var pdf = File.Create(Path.Combine(outputFolder, "links.pdf"));
document.SavePdf(pdf);
```

### Which addresses are taken

- The scheme is `http`, `https`, `mailto` or `tel`, in any case (it is kept as written). Another scheme (`javascript`, `file`) and an address
  without one are refused with an `ArgumentException`. An `http` or `https` address has `//` and a server name after the scheme, and after the
  colon that follows the server name come only the digits `0` to `9`, or nothing.
- An address has no space, no control character, no surrogate without its pair and none of `\ < > "`. It has at most 8,000 characters in its ASCII
  form. A part of a server name has at most 63 characters and the whole name at most 253, in their ASCII form.
- The file has the address in ASCII. A `%` is not encoded again. A character outside ASCII is written as its UTF-8 bytes, each as `%XX`, except in
  the server name of an `http` or `https` address, which is written in its punycode form (`xn--`). The domain of a `mailto` address is percent
  encoded like the rest of it, not written as punycode. Whether a server name can be registered is not checked.
- The library makes the punycode form itself, so that the same address gives the same file on every system. It does not map letters (no lower
  casing of letters outside ASCII and no normalization), so it takes only server names whose letters outside ASCII are lower case (or have no case)
  and composed, from a fixed list: small Latin letters of the western, central and northern European languages, of Turkish, Romanian and Vietnamese;
  small Greek, Cyrillic and Armenian letters; Hebrew letters; the letters and digits of Arabic, Persian and Urdu; Japanese kana; Chinese characters
  and Korean syllables. A name with a capital letter outside ASCII (a capital `İ`, say), or with a letter of a script or an alphabet that is not in
  the list, is refused. In a part of a name that has a letter outside ASCII, the letters `A` to `Z` are written in lower case.
- For a name that is refused for a capital letter, write the name in lower case, or in its ASCII form. Write any other refused server name in its
  ASCII form, which begins with `xn--` in each part that has a letter outside ASCII. An address that mixes `xn--`
  and a letter outside ASCII in one part is refused.

The information of a document (its title, author and creation date, for example) is described in
[output.md](output.md#document-information), and pictures and SVG drawings in [images.md](images.md).
