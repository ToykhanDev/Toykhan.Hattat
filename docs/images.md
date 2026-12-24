# Images

A picture is loaded once with `DocumentImage.Load` and put on as many pages as wanted with `Page.AddImage`, which takes an `ImageBox`.

## Formats

- PNG, JPEG and WebP. The format is told by the content of the file and not by its name. Of an animated WebP the first frame is drawn, and its size is
  the size of the canvas; the part of the canvas that the first frame does not cover is transparent.
- Another format (GIF, SVG, BMP or TIFF, for example) is refused with a `HattatImageException` that gives its name.
- A file that is cut, or has a damaged header, is refused; no picture is ever drawn in part. So is a PNG with a block that fails its check sum. A JPEG
  and a WebP have no check sum, so damage to the coded data that leaves the file whole and readable is not found.
- A picture of more than 100 million pixels is refused from its header, before it is decoded.
- A JPEG or a WebP whose EXIF block asks for a turn is turned in both outputs (and `PixelWidth` and `PixelHeight` are those of the turned picture). The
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

## In the PDF file

- A picture is in the file once, however many times it is used; so are two pictures that were loaded from the same bytes. A picture that is drawn
  in colour and one of the same bytes drawn in grey are two.
- A JPEG that is drawn in colour and is not marked as turned is written into the file byte for byte, so the EXIF information that it holds (such as
  the camera, the date or the place) is in the PDF file too. An opacity below 1 does not change this.
- A JPEG that is marked as turned, a JPEG in grey tones, a PNG and a WebP are written as pixels, compressed without loss; a WebP can so take more
  room in the file than the WebP file itself does.
- A CMYK JPEG is accepted, converted to RGB and written without loss; the file has no CMYK colours.

More about how the outputs draw pictures, their colour profiles and their memory is in [output.md](output.md#pictures).
