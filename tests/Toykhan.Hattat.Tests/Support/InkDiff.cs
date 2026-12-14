using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Compares two renderings while tolerating the small antialiasing differences between systems.</summary>
internal static class InkDiff
{
    private const int InkThreshold = 250;

    /// <summary>
    /// Both images must have the same size. An ink pixel is one whose grey value is below 250.
    /// InkRatio is the smaller ink pixel count divided by the larger one. MeanAbs is the mean absolute
    /// grey difference over the pixels that are ink in either image.
    /// </summary>
    public static (double InkRatio, double MeanAbs) Compare(byte[] pngA, byte[] pngB) => Compare(pngA, pngB, 0, int.MaxValue);

    /// <summary>The same comparison limited to the pixel rows from <paramref name="rowFrom"/> up to, not including, <paramref name="rowTo"/>.</summary>
    public static (double InkRatio, double MeanAbs) Compare(byte[] pngA, byte[] pngB, int rowFrom, int rowTo)
    {
        var from = Math.Max(0, rowFrom);
        return Compare(pngA, pngB, 0, from, int.MaxValue, Math.Max(0, rowTo - from));
    }

    /// <summary>
    /// The same comparison limited to a rectangle of pixels: <paramref name="width"/> columns from column <paramref name="x"/> and
    /// <paramref name="height"/> rows from row <paramref name="y"/>. The part of the rectangle that lies outside the images is left out.
    /// </summary>
    public static (double InkRatio, double MeanAbs) Compare(byte[] pngA, byte[] pngB, int x, int y, int width, int height)
    {
        var (inkA, inkB, inkEither, difference) = Measure(pngA, pngB, x, y, width, height);
        if (inkEither == 0)
        {
            return (1, 0);
        }

        if (inkA == 0 || inkB == 0)
        {
            return (0, (double)difference / inkEither);
        }

        var ratio = (double)Math.Min(inkA, inkB) / Math.Max(inkA, inkB);
        return (ratio, (double)difference / inkEither);
    }

    /// <summary>
    /// The total of the absolute grey differences over the pixels of a rectangle that are ink in either image: what <c>MeanAbs</c> of
    /// <see cref="Compare(byte[], byte[], int, int, int, int)"/> is the mean of. The rectangle is the same. Unlike the mean, the total does not get
    /// smaller when there is more ink around, so a small change in a long line of text (a lost dot) is as large as it is in a short one.
    /// </summary>
    public static long Difference(byte[] pngA, byte[] pngB, int x, int y, int width, int height) => Measure(pngA, pngB, x, y, width, height).Difference;

    // The ink pixels of each image, the pixels that are ink in either, and the total of the grey differences of those.
    private static (long InkA, long InkB, long InkEither, long Difference) Measure(byte[] pngA, byte[] pngB, int x, int y, int width, int height)
    {
        using var a = SKBitmap.Decode(pngA) ?? throw new ArgumentException("The first image could not be decoded.", nameof(pngA));
        using var b = SKBitmap.Decode(pngB) ?? throw new ArgumentException("The second image could not be decoded.", nameof(pngB));
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException($"Image sizes differ: {a.Width}x{a.Height} and {b.Width}x{b.Height}.");
        }

        var (columns, rows) = Clip(x, y, width, height, a.Width, a.Height);
        long inkA = 0, inkB = 0, inkEither = 0, difference = 0;
        for (var row = rows.From; row < rows.To; row++)
        {
            for (var column = columns.From; column < columns.To; column++)
            {
                var ga = Grey(a.GetPixel(column, row));
                var gb = Grey(b.GetPixel(column, row));
                var isInkA = ga < InkThreshold;
                var isInkB = gb < InkThreshold;
                if (isInkA)
                {
                    inkA++;
                }

                if (isInkB)
                {
                    inkB++;
                }

                if (isInkA || isInkB)
                {
                    inkEither++;
                    difference += Math.Abs(ga - gb);
                }
            }
        }

        return (inkA, inkB, inkEither, difference);
    }

    /// <summary>The number of ink pixels (grey value below 250) of the image in a rectangle: the same rectangle as in <see cref="Compare(byte[], byte[], int, int, int, int)"/>.</summary>
    public static int InkPixels(byte[] png, int x, int y, int width, int height)
    {
        using var image = SKBitmap.Decode(png) ?? throw new ArgumentException("The image could not be decoded.", nameof(png));
        var (columns, rows) = Clip(x, y, width, height, image.Width, image.Height);
        var ink = 0;
        for (var row = rows.From; row < rows.To; row++)
        {
            for (var column = columns.From; column < columns.To; column++)
            {
                if (Grey(image.GetPixel(column, row)) < InkThreshold)
                {
                    ink++;
                }
            }
        }

        return ink;
    }

    // The columns and the rows of a rectangle that are inside an image of the given size, as from (included) and to (not included).
    private static ((int From, int To) Columns, (int From, int To) Rows) Clip(int x, int y, int width, int height, int imageWidth, int imageHeight)
    {
        var columnFrom = Math.Max(0, x);
        var columnTo = (int)Math.Min(imageWidth, (long)x + Math.Max(0, width));
        var rowFrom = Math.Max(0, y);
        var rowTo = (int)Math.Min(imageHeight, (long)y + Math.Max(0, height));
        return ((columnFrom, Math.Max(columnFrom, columnTo)), (rowFrom, Math.Max(rowFrom, rowTo)));
    }

    private static int Grey(SKColor color) => (color.Red + color.Green + color.Blue) / 3;
}
