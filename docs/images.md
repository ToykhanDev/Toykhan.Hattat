# Images

A picture is loaded once with `DocumentImage.Load` and put on as many pages as wanted with `Page.AddImage`, which takes an `ImageBox`. An SVG drawing
is loaded with `DocumentImage.LoadSvg` and put on a page in the same way (see [SVG drawings](#svg-drawings)).

## Formats

- PNG, JPEG and WebP. The format is told by the content of the file and not by its name. Of an animated WebP the first frame is drawn, and its size is
  the size of the canvas; the part of the canvas that the first frame does not cover is transparent.
- Another format (GIF, BMP or TIFF, for example) is refused with a `HattatImageException` that gives its name. So is an SVG, with a message that
  names `DocumentImage.LoadSvg`.
- A file that is cut, or has a damaged header, is refused; no picture is ever drawn in part. So is a PNG with a block that fails its check sum. A JPEG
  and a WebP have no check sum, so damage to the coded data that leaves the file whole and readable is not found.
- A picture of more than 100 million pixels is refused from its header, before it is decoded.
- A JPEG or a WebP whose EXIF block asks for a turn is turned in both outputs (and `PixelWidth` and `PixelHeight` are those of the turned picture).
  An EXIF block of a WebP that starts with the `Exif` and two zero bytes of a JPEG block is not read, so that such a picture is not turned. The
  orientation that a PNG may hold is not applied.

## The box

The box is given by `X`, `Y`, `Width` and `Height` in the content area of the page. `Height` is required; to keep the proportions of a picture work it
out from `PixelWidth` and `PixelHeight`.

- `Fit` says how the picture fits the box:
  - `ImageFit.Contain` (the default) keeps the proportions and shows the whole picture, as large as the box allows. A small picture is enlarged.
  - `ImageFit.Cover` keeps the proportions and fills the box. What reaches beyond the box is cut off.
  - `ImageFit.Stretch` makes the picture as wide and as high as the box.
- `Align` (nine places, the middle by default) says where the picture stands when the box has room over, and with `Cover` which part of the picture
  stays. It has no effect with `Stretch`.
- `Opacity` is from 0 to 1 (the default). A picture that cannot be seen is not put on the page.
- `Grayscale` draws the picture in grey tones. Its transparency is kept.

## SVG drawings

`DocumentImage.LoadSvg` reads an SVG file (not a compressed svgz). Its drawing is put on the page as vector paths, so it stays sharp at every size.

- Drawn: `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon` and groups (`g`), with `viewBox`, `preserveAspectRatio` and
  `transform`; fill and stroke colours, `currentColor`, the fill rule, the width, caps, joins, miter limit, dashes and dash offset of a stroke, the
  opacities, `display` and `visibility`. They may be given as attributes, in `style` attributes or in `<style>` elements with element, class and id
  selectors.
- Not drawn: text, gradients, patterns, pictures, `use`, clipping paths, masks, filters and markers, among others. Each is named in a warning (in
  `DocumentImage.Warnings`, and in `Document.Warnings` once the drawing is on a page); with `SvgOptions.ThrowOnUnsupported` the loading fails.
- A style sheet that is named by `<?xml-stylesheet?>` is not read, and no warning says so: a drawing that needs one is drawn without it.
- The geometry of a shape is read from its attributes. A width, a radius, a `d` or another part of it that CSS gives with another value is named in a
  warning, and so are CSS properties such as `rotate`, `scale` and `translate`. A condition (`requiredExtensions`, `systemLanguage` or
  `requiredFeatures`) is not looked at: the element is drawn, and a warning names the condition.
- The size of the drawing is its `width` and `height` in CSS pixels (96 to an inch); `PixelWidth` and `PixelHeight` are that size taken up to whole
  numbers. `Fit`, `Align`, `Opacity` and `Grayscale` mean what they mean for a picture. With `ImageFit.Stretch` the view box is stretched to the box,
  whatever `preserveAspectRatio` says.
- What reaches beyond the size of the drawing is cut off.
- A stroke has one width along its whole length. In a shape that is stretched more along one direction than along the other (by its transforms or by
  the box) it is drawn with a width between the two, and a warning says so.
- Nothing outside the file is opened and no script is run. A file of more than `SvgOptions.MaxBytes` bytes (10 million by default), with elements
  more than 64 deep, more than 50,000 elements, more than 1,000,000 path commands or with far too many dashes for the length of its lines is refused
  with a `HattatImageException`. So is one with wide lines whose dash patterns are far shorter than their width, so that thousands of dashes lie over
  each other, one whose wide dashed lines are together too much work to draw (round caps count for more than flat ones), and, by `Page.AddImage`, a
  box in which the dashes of the lines become far too many.
- `Page.AddImage` also refuses a drawing that is too much work to draw in its box, one that would keep a page image of an A4 page busy for about
  a minute or more: hundreds of shapes that are seen through lying over each other across a whole page, or thousands of edges that cross the same
  rows of one path. A smaller box, or a drawing with fewer of them, is accepted. On a larger page the drawings that are accepted may take longer,
  about in proportion to its area.
- Unlike a picture, a drawing is written into the PDF file every time it is put on a page. A logo of some twenty shapes adds a few
  kilobytes to each page; a large drawing on many pages makes a large file.

## In the PDF file

- A picture is in the file once, however many times it is used; so are two pictures that were loaded from the same bytes. A picture that is drawn
  in colour and one of the same bytes drawn in grey are two.
- A JPEG that is drawn in colour and is not marked as turned is written into the file byte for byte, so the EXIF information that it holds (such as
  the camera, the date or the place) is in the PDF file too. An opacity below 1 does not change this.
- A JPEG that is marked as turned, a JPEG in grey tones, a PNG and a WebP are written as pixels, compressed without loss; a WebP can so take more
  room in the file than the WebP file itself does.
- A CMYK JPEG is accepted, converted to RGB and written without loss; the file has no CMYK colours.
- An EXIF block can say where a photograph was taken. To keep that out of a PDF that others will read, remove the EXIF block from the file before it
  is loaded.

More about how the outputs draw pictures, their colour profiles and their memory is in [output.md](output.md#pictures).
