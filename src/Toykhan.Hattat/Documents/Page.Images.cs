namespace Toykhan.Hattat;

// The pictures of a page.
public sealed partial class Page
{
    /// <summary>
    /// Puts an image on the page, in a box. The image is printed at the largest size in the box that keeps its proportions (a small image is
    /// made larger, and it is never larger than the box), and what the box has over stands where <see cref="ImageBox.Align"/> says. The size is
    /// worked out in whole 1/64 of a point; the side that does not fit exactly is taken down, but an image is never less than one unit wide or high.
    /// </summary>
    /// <param name="box">The box.</param>
    /// <exception cref="ArgumentNullException"><paramref name="box"/> or its image is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width or the height of the box is not above 0, or its alignment is not one of the defined values.
    /// </exception>
    /// <remarks>
    /// If an exception is thrown nothing is added to the page. The box is read when this is called: a change of a copy of the box later does not
    /// change what is on the page. What is over in the box is shared in the middle by taking half of it down, so a unit that is left over goes to
    /// the side that is further from the top left corner.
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

        // A box that is smaller than a unit is a box of one unit, so that an image never has no size.
        var boxWidth = Math.Max(Fx(box.Width), 1);
        var boxHeight = Math.Max(Fx(box.Height), 1);
        var (width, height) = ImageSize(boxWidth, boxHeight, box.Image.PixelWidth, box.Image.PixelHeight);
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

        _entries.Add(new ImageEntry(
            Fx(box.X) + Before(boxWidth - width, shareX),
            Fx(box.Y) + Before(boxHeight - height, shareY),
            width,
            height,
            box.Image,
            box.Grayscale));
    }

    // The largest size that keeps the proportions of the picture and is in the box: the side that the box limits is the side of the box, and the
    // other is taken down. The products are of 128 bits, because a box of up to 4 x 10^12 units times a side of up to 10^8 pixels is more than a
    // number of 64 bits holds.
    private static (long Width, long Height) ImageSize(long boxWidth, long boxHeight, int pixelWidth, int pixelHeight)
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

    // What the box has over that is before the picture: none of it, half of it taken down, or all of it.
    private static long Before(long over, int share) => share switch
    {
        0 => 0,
        1 => over / 2,
        _ => over,
    };
}
