# PDF files and page images

A `Document` is written as a PDF with `SavePdf` and `SavePdfAsync`, and one of its pages is drawn as a PNG image with `RenderPage`.
Both come from the same drawing code, so the image shows what the file shows.

## Saving a PDF

`document.SavePdf(stream)` and `await document.SavePdfAsync(stream, cancellationToken, progress)` take any stream that can be written to. A
complete example is in [getting-started.md](getting-started.md).

- **The stream** is written from the position it is at. It is neither flushed nor closed, and it does not have to support seeking or have a
  length. `SavePdf` writes to it with synchronous writes, which the body of a web response in ASP.NET Core does not allow (it throws an
  `InvalidOperationException` unless the server is told to allow synchronous input and output): **for a web response use `SavePdfAsync`.** A document
  with no page cannot be saved (`InvalidOperationException`); the same exception is thrown if the drawing library fails to start the file or a page.
- **What is in the file.** One page for each page of the document. The text is real text (it can be selected, searched and copied), in the order in
  which it is read. Each font that is used is embedded once, as a subset that has the glyphs of all the pages; a font with CFF outlines
  (usually an `.otf` file) is written as a Type 3 font (see [pdf-text-extraction.md](pdf-text-extraction.md)).
- **The text of the file is the text that was put in.** What is read back from the file is the source text, character for character: a tab is a tab
  (it is drawn as a space), a control character such as U+0001 or U+007F is itself (it is drawn as nothing), the end of a paragraph (a line feed, say)
  is at the end of its line, and a character that no font has is drawn as the placeholder glyph of its font and is read back as itself. There are two
  exceptions. First, **U+0000 is not in the file.** Many readers take it for the end of a string and would cut the text there, so the text of a line
  is read back without it (a text that is nothing but U+0000 draws nothing and has no text). Second, a surrogate that has no pair is not text, and is
  read back as U+FFFD, the replacement character.
- **Links.** A link that is put on a page with `Page.AddLink` is an annotation of the PDF, with its address in ASCII; a page image has none. See
  [lines-and-links.md](lines-and-links.md#links).
- **The size of a page** is written in whole points, to the nearest: A4 is 595 x 842 pt in the file, though it is 595.28 x 841.89 pt as a `PageSize`.
  What is drawn on a page hangs from its top edge, so the distances from the top are exact and the bottom edge may be up to half a point from where it
  would be.
- **Information and time.** Only what the options of the document give is written (see [Document information](#document-information)): no producer,
  no date of a change, and the clock is not read, so the same document gives the same bytes every time it is saved (also in another process and in
  another time zone).
- **Threads.** A document that is finished (no more pages, and no more text, lines or rectangles are added to it) can be saved with `SavePdf` and
  `SavePdfAsync`, and drawn with `RenderPage`, from many threads at the same time, and every call gives the same bytes as a call that is alone.
  Adding pages or items while the document is saved or drawn is not supported. Different documents can also be built and saved at the same time on
  different threads, with one `FontCollection` that is not disposed meanwhile.

### Document information

`DocumentOptions` has the fields of the information dictionary of a PDF: `Title`, `Author`, `Subject`, `Keywords`, `Creator` (the application that
made the document) and `Created` (a `DateTimeOffset`). They are read when the document is made. The example needs `using Toykhan.Hattat;`, takes the
font file from `fontFolder` and writes the PDF to `outputFolder`; the shop and the order in it are invented.

<!-- sample: document-information -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

var document = new Document(new DocumentOptions
{
    Fonts = fonts,
    Title = "Order 481",
    Author = "Book Corner",
    // 09:30 at three hours ahead of UTC: the file has 06:30 UTC.
    Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
});
var page = document.AddPage(PageSize.A5, Length.Mm(15));
page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Order 481",
    Style = new TextStyle { FontFamily = "Noto Sans", Size = 18 },
});

using var pdf = File.Create(Path.Combine(outputFolder, "order-481.pdf"));
document.SavePdf(pdf);
```

- **A field that is not given is not written.** A text that is null or empty is not given; a text of spaces is. A document with none of them has no
  information in its file. No `Producer` and no date of a change are ever written.
- **Texts** may be in any script, and may hold control characters. A surrogate that has no pair is not text: the constructor of `Document` throws an
  `ArgumentException`.
- **The date** is written in UTC, to the whole second (`D:20260304063000+00'00'` in the example above): the part of a second is left out, and the
  offset that was given is not kept. The file does not depend on the time zone of the machine. Without `Created` there is no date: the library
  does not take the time of the clock by itself.
- A page image (`RenderPage`) has none of this information, and the file has no XMP metadata.

### Memory

`SavePdf` makes the file in memory and then copies it to the stream, so while a document is saved the whole file is held in memory. A file of 100 MB
needs more than 100 MB until the save is done. This is the price of never giving the stream of the application to the drawing library: that library
calls the stream from native code, where the exception of a stream that fails, or that cannot seek, would end the process. With the file in memory, a
failing stream is an ordinary `IOException` that reaches the caller, and the application can go on. It also means that a document that cannot be made
leaves nothing in the stream.

`SavePdfAsync` makes the file in memory too, but it copies the bytes of each page to the stream as soon as the page is made and then lets them go.
What it holds is the bytes of one page, not the file, so a file of 100 MB of pages does not need 100 MB. At the end the fonts and the table of the
file are written, and those are held until they are copied (the fonts are most of a file of a few pages). The stream is not given to the drawing
library by this method either.

### Saving page by page

`SavePdfAsync(stream, cancellationToken, progress)` writes the pages to the stream as they are made.

- The pages are drawn where the method is called, not on another thread. After a write that does not finish at once the work goes on in the
  synchronization context of the caller, as after any `await`. So **do not wait for the task with `.Wait()` or `.Result`** where that context does
  one thing at a time (the thread of a user interface, or ASP.NET before Core): the work cannot go on while the context waits for it, and the two
  wait for each other for good. `await` the task, or call `SavePdf` in code that is not asynchronous.
- `progress` is told the number of pages that are done (1, 2, and on to the number of pages) after each page has been written to the stream. It is
  called synchronously, in that context; `Progress<T>` passes the value on to the context that it was made in.
- The token is looked at before each page. After a cancellation, or after a write that failed, **the stream holds the part of the file that was
  written: a PDF that is not complete and cannot be opened.** The library does not clean the stream up; that is for the caller (a temporary file, for
  one). `SavePdf` writes nothing unless the whole file is made.
- The pages that are saved are those that the document had when the method was called.
- The memory is that of one page and of what is written at the end of the file (see above), not that of the file.

### Readers that show right-to-left text in the order of sight (a known limit)

The text records of the file are in the order of the text (the order in which it is read), also for text that goes from right to left, and the tests
read them back from the file itself, without a reader, to be sure of it. A reader does not have to use them as they are, and some put a run that goes
from right to left, with a number in it, in the order of sight: an Arabic paragraph with "4821" in the middle may be copied with the parts in the
other order. The reference reader of the tests, poppler (`pdftotext` 26.01), gives either order for the same file; its letters are all there and the
number is in one piece in both. What a reader does with the file is its own: see [pdf-text-extraction.md](pdf-text-extraction.md) for what is known of
it.

## Page images

`byte[] png = document.RenderPage(pageIndex: 0, dpi: 144)` gives the file as bytes, and `document.RenderPage(0, stream, 144)` writes it to a
stream.

- The image is a PNG with 8 bits for each of red, green, blue and alpha, on a white page.
- `pageIndex` counts from 0. `dpi` is from 1 to 2400 and is 96 when it is not given.
- The image is `ceil(width in points x dpi / 72)` pixels wide and as high by the same rule: A4 portrait is 596 x 842 pixels at 72 dpi. The size of the
  page is the one that was given (210 x 297 mm for A4), and a page that is a whole number of pixels is not given one more: A4 is 2100 x 2970 pixels at
  254 dpi, which is 10 pixels to the millimetre.
- An image has at most 100 megapixels (400 MB of memory for the pixels, and the encoded file besides). A page and a dpi that would give more is an
  `ArgumentOutOfRangeException`, and its message says the highest dpi that the page can have.
- `RenderPage(pageIndex, stream, dpi)` writes to the stream with synchronous writes, as `SavePdf` does. For a web response take the bytes
  (`RenderPage(pageIndex, dpi)`) and write them with `await stream.WriteAsync(png)`.
- Fonts are drawn whole in an image, not as subsets.
- On every supported system the image is the same to within the small differences that the font engine of the system makes in the edges of letters;
  the tests compare the pages of a sample document with golden images made on Linux x64. The limits are tight on Linux x64 (a lost dot of an i is
  seen); each other kind of system (Linux arm64, Windows, macOS) has limits of its own for each part of the pages, set from what that part gives on
  it. The loss of a mark of a letter is seen on Linux arm64 as well, and on Windows and macOS only a gross fault is; the code that draws is the same
  on every system, so a drawing fault that loses a mark is seen on Linux x64.

## Pictures

- A picture is a PNG, a JPEG or a WebP file, read with `DocumentImage.Load` (the box, the formats and what the PDF file holds are in
  [images.md](images.md)). Another format (GIF, BMP or TIFF, for example)
  is refused, and the message gives its name; an SVG drawing is read with `DocumentImage.LoadSvg` and is written into the PDF as vector paths (see
  [images.md](images.md#svg-drawings)). A file that is cut, or has a damaged header, is refused, and so is a PNG with a block that fails its
  check sum, and a picture of more than 100 million pixels (which is refused from its header before it is decoded). A JPEG has no check sum, so damage
  to its coded data that leaves the file whole is not found: the picture is then wrong where the damage is.
- `Page.AddImage` puts a picture in an `ImageBox`. By default the picture keeps its proportions and is made as large as the box allows,
  so a small picture is enlarged; `ImageBox.Fit` can make it cover or fill the box instead. Where it stands when the box has room over is given by
  `ImageAlign`; the middle is the default. `ImageBox.Opacity` fades it.
- `ImageBox.Grayscale` draws the picture in grey tones. The transparency of the picture is kept, so what is under it shows.
- The colours of a picture are those that its colour profile (or the gamma of a PNG) gives, in the page image as in the PDF file, and so is the grey
  of `Grayscale`. A picture that is thinner than a pixel of the page image is still seen, in a lighter tone. One kind of picture is not shown alike: a
  JPEG of one channel of grey that is not marked as turned (its EXIF block has no orientation, or the orientation says that it is upright) and whose
  colour profile is one of RGB (and not one of grey). The PDF file has the bytes of the file, but it writes the picture as a device grey and leaves
  the profile out, so its tone is the tone of the file, and the page image applies the profile. The two are the same for the profiles of sRGB and
  Display P3, and differ for the profiles that are far from sRGB (Adobe RGB in dark tones, and ProPhoto, gamma 1.8, Rec. 2020 or linear profiles, for
  example).
- The PDF file and the page image draw a picture in the same place. A JPEG that is drawn in colour and is not marked as turned is written into the
  file byte for byte (so is a JPEG of one channel of grey that is not marked as turned, but the profile that it holds is not applied by the PDF, as
  said above), and a picture that is used on many pages is in the file once.
- The pictures that are drawn in grey (`Grayscale`) are made into pixels when the output starts, one for each different picture, and they are held
  until the output ends: also with `SavePdfAsync`, whose memory is otherwise that of one page. A document with many different large pictures in
  grey needs memory in proportion to their number and size.

## Long lines

A line of text can be as long as the box is wide, which is not limited by the page. The drawing library takes time in proportion to the square of the
number of glyphs that it is given at once for a PDF, so a long run of glyphs is given to it in parts of at most 256 glyphs. The image is the same as
with one part, to the pixel: the parts of an image are drawn in the order of the glyphs, as a run that is drawn whole is, also for text that goes from
right to left (where the edges of two glyphs overlap, one glyph over the other is not the other over the one to the last grey level, so the order is
part of the picture). The text that is read back from the file is the same too: the drawing library leaves out the glyphs that are not on the page one
by one, whether it is given a run whole or in parts, so what lies past the edge of the page is in the file in neither way; the parts of a run that
goes from right to left are drawn from the last to the first for a file, so that its glyphs read in the order of the text. The bytes of the file are
not the same, though (each part is a piece of text of its own), and neither is the time.
