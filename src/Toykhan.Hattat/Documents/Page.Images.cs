using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Svg;

namespace Toykhan.Hattat;

// The pictures of a page.
public sealed partial class Page
{
    // The longest side of a picture that covers its box, far above what a coordinate of 32 bits holds, and small enough that a place and a half of
    // what is over, which are worked out from it, do not go over a number of 64 bits.
    private const long LargestSide = 1L << 61;

    /// <summary>
    /// Puts an image on the page, in a box. How it fits the box is told by <see cref="ImageBox.Fit"/>, and how opaque it is by
    /// <see cref="ImageBox.Opacity"/>.
    /// </summary>
    /// <param name="box">The box.</param>
    /// <exception cref="ArgumentNullException"><paramref name="box"/> or its image is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width or the height of the box is not above 0; its alignment or its fit is not one of the defined values; or its opacity is not a number
    /// from 0 to 1.
    /// </exception>
    /// <exception cref="HattatImageException">
    /// The lines of an SVG drawing have too many dashes in this box, or the drawing is too much work to draw in it: too many shapes lie over each
    /// other, or too many of their edges cross the same rows.
    /// </exception>
    /// <remarks>
    /// <para>
    /// With <see cref="ImageFit.Contain"/> the image is printed at the largest size in the box that keeps its proportions (a small image is made
    /// larger, and it is never larger than the box), and the side that does not fit exactly is taken down. With <see cref="ImageFit.Cover"/> it is
    /// printed at the smallest size that keeps its proportions and fills the box, the side that does not fit exactly is taken up, and what reaches
    /// beyond the box is cut off. With <see cref="ImageFit.Stretch"/> it is the box. The size is worked out in whole 1/64 of a point; an image is
    /// never less than one unit wide or high, and a side that is too long for a coordinate stops at the largest number.
    /// </para>
    /// <para>
    /// <see cref="ImageBox.Align"/> says where the image stands in what the box has over, and with <see cref="ImageFit.Cover"/> which part of what
    /// reaches beyond the box is cut off. What is over is shared in the middle by taking half of it down.
    /// </para>
    /// <para>
    /// An image whose opacity comes to nothing (less than half of one of 255 parts) is not put on the page, though the warnings of an SVG drawing are
    /// still added to <see cref="Document.Warnings"/>. If an exception is thrown nothing is added
    /// to the page and no warning to the document. The box is read when this is called: a change of a copy of the box later does not change what is
    /// on the page.
    /// </para>
    /// <para>
    /// An SVG drawing is put on the page as paths: the fit applies to the size of the drawing, and its <c>preserveAspectRatio</c> places the view box
    /// in that size (with <see cref="ImageFit.Stretch"/> the view box is stretched to the box). What reaches beyond the size of the drawing is cut
    /// off. Its <see cref="DocumentImage.Warnings"/> are added to <see cref="Document.Warnings"/>.
    /// </para>
    /// </remarks>
    public void AddImage(ImageBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        if (box.Image is null)
        {
            throw new ArgumentNullException(nameof(box), "The image of the box is null.");
        }

        if (!(box.Width.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Width, "The width of the box must be greater than 0.");
        }

        if (!(box.Height.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Height, "The height of the box must be greater than 0.");
        }

        if (!Enum.IsDefined(box.Align))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Align, "The alignment is not one of the defined values.");
        }

        if (!Enum.IsDefined(box.Fit))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Fit, "The fit is not one of the defined values.");
        }

        if (!(box.Opacity is >= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Opacity, "The opacity must be a number from 0 to 1.");
        }

        var alpha = (byte)Math.Round(box.Opacity * 255, MidpointRounding.AwayFromZero);
        if (alpha == 0)
        {
            // What the drawing has that is not drawn is said also of a box that cannot be seen.
            _document.AddWarnings(box.Image.Warnings);
            return;
        }

        // A box that is smaller than a unit is a box of one unit, so that an image never has no size.
        var boxX = Fx(box.X);
        var boxY = Fx(box.Y);
        var boxWidth = Math.Max(Fx(box.Width), 1);
        var boxHeight = Math.Max(Fx(box.Height), 1);
        var (shareX, shareY) = box.Align switch
        {
            ImageAlign.TopLeft => (0, 0),
            ImageAlign.Top => (1, 0),
            ImageAlign.TopRight => (2, 0),
            ImageAlign.Left => (0, 1),
            ImageAlign.Center => (1, 1),
            ImageAlign.Right => (2, 1),
            ImageAlign.BottomLeft => (0, 2),
            ImageAlign.Bottom => (1, 2),
            _ => (2, 2),
        };
        if (box.Image.Drawing is { } drawing)
        {
            AddDrawing(drawing, new SvgPlacement(
                boxX + _leftFixed, boxY + _topFixed, boxWidth, boxHeight, box.Fit, shareX, shareY, box.Grayscale, alpha,
                _widthFixed, _heightFixed));
            return;
        }

        var (width, height) = box.Fit switch
        {
            ImageFit.Contain => ContainedSize(boxWidth, boxHeight, box.Image.PixelWidth, box.Image.PixelHeight),
            ImageFit.Cover => CoveringSize(boxWidth, boxHeight, box.Image.PixelWidth, box.Image.PixelHeight),
            _ => (boxWidth, boxHeight),
        };

        // What is over in the box is before the picture; what reaches beyond the box is before the box, so it is taken from its place.
        var x = width > boxWidth ? boxX - Before(width - boxWidth, shareX) : boxX + Before(boxWidth - width, shareX);
        var y = height > boxHeight ? boxY - Before(height - boxHeight, shareY) : boxY + Before(boxHeight - height, shareY);
        ImageClip? clip = width > boxWidth || height > boxHeight ? new ImageClip(boxX, boxY, boxWidth, boxHeight) : null;
        _entries.Add(new RasterEntry(x, y, width, height, box.Image, box.Grayscale, alpha, clip));
    }

    // The items of a drawing are made here, so that what is wrong with it in this box is known before anything is added, and its warnings go to the
    // document with it, also when it shows nothing.
    private void AddDrawing(SvgDrawing drawing, SvgPlacement placement)
    {
        var (items, unevenStroke, _) = SvgPlacer.Place(drawing, placement);
        _document.AddWarnings(drawing.Warnings);
        if (unevenStroke)
        {
            _document.AddWarnings([SvgReport.UnevenStrokeWarning]);
        }

        if (items.Count > 0)
        {
            _entries.Add(new DrawingEntry(items));
        }
    }

    // The items of an image: those of a drawing, which are made already, or that of a picture, in a group that cuts it off at the box when it reaches
    // beyond it.
    private void AddImageItems(List<DisplayItem> items, ImageEntry image)
    {
        if (image is DrawingEntry drawing)
        {
            items.AddRange(drawing.Items);
            return;
        }

        var entry = (RasterEntry)image;
        var picture = new ImageItem(
            entry.Image, X(entry.X), Y(entry.Y), Saturate(entry.Width), Saturate(entry.Height), entry.Grayscale, entry.Alpha);
        items.Add(entry.Clip is { } clip
            ? new GroupItem(X(clip.X), Y(clip.Y), Saturate(clip.Width), Saturate(clip.Height), byte.MaxValue, [picture])
            : picture);
    }

    // The largest size that keeps the proportions of the picture and is in the box: the side that the box limits is the side of the box, and the
    // other is taken down. The products are of 128 bits, because a box of up to 4 x 10^12 units times a side of up to 10^8 pixels is more than a
    // number of 64 bits holds.
    private static (long Width, long Height) ContainedSize(long boxWidth, long boxHeight, int pixelWidth, int pixelHeight)
    {
        long width;
        long height;
        if ((Int128)boxWidth * pixelHeight <= (Int128)boxHeight * pixelWidth)
        {
            width = boxWidth;
            height = (long)((Int128)boxWidth * pixelHeight / pixelWidth);
        }
        else
        {
            height = boxHeight;
            width = (long)((Int128)boxHeight * pixelWidth / pixelHeight);
        }

        return (Math.Max(width, 1), Math.Max(height, 1));
    }

    // The smallest size that keeps the proportions of the picture and fills the box: the side that needs more of the picture is the side of the box,
    // and the other is taken up, so that no line of the box is left empty.
    private static (long Width, long Height) CoveringSize(long boxWidth, long boxHeight, int pixelWidth, int pixelHeight)
    {
        if ((Int128)boxWidth * pixelHeight >= (Int128)boxHeight * pixelWidth)
        {
            return (boxWidth, TakenUp((Int128)boxWidth * pixelHeight, pixelWidth));
        }

        return (TakenUp((Int128)boxHeight * pixelWidth, pixelHeight), boxHeight);
    }

    private static long TakenUp(Int128 product, int by) => (long)Int128.Min((product + by - 1) / by, LargestSide);

    // What the box has over that is before the picture: none of it, half of it taken down, or all of it.
    private static long Before(long over, int share) => share switch
    {
        0 => 0,
        1 => over / 2,
        _ => over,
    };

    private readonly record struct ImageClip(long X, long Y, long Width, long Height);

    private abstract record ImageEntry : Entry;

    private sealed record RasterEntry(
        long X, long Y, long Width, long Height, DocumentImage Image, bool Grayscale, byte Alpha, ImageClip? Clip) : ImageEntry;

    private sealed record DrawingEntry(IReadOnlyList<DisplayItem> Items) : ImageEntry;
}
