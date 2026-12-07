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
    public static (double InkRatio, double MeanAbs) Compare(byte[] pngA, byte[] pngB)
    {
        using var a = SKBitmap.Decode(pngA) ?? throw new ArgumentException("The first image could not be decoded.", nameof(pngA));
        using var b = SKBitmap.Decode(pngB) ?? throw new ArgumentException("The second image could not be decoded.", nameof(pngB));
        if (a.Width != b.Width || a.Height != b.Height)
        {
            throw new ArgumentException($"Image sizes differ: {a.Width}x{a.Height} and {b.Width}x{b.Height}.");
        }

        long inkA = 0, inkB = 0, inkEither = 0, difference = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                var ga = Grey(a.GetPixel(x, y));
                var gb = Grey(b.GetPixel(x, y));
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

        if (inkEither == 0)
        {
            return (1, 0);
        }

        var ratio = (double)Math.Min(inkA, inkB) / Math.Max(inkA, inkB);
        return (ratio, (double)difference / inkEither);
    }

    private static int Grey(SKColor color) => (color.Red + color.Green + color.Blue) / 3;
}
