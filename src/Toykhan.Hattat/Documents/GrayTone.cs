namespace Toykhan.Hattat.Documents;

/// <summary>The grey tone of a colour of the sRGB space, by the weights of its luminance. Everything that is drawn in grey uses it.</summary>
internal static class GrayTone
{
    // The weights of red, green and blue in the grey tone, as parts of 10,000 (0.2126, 0.7152, 0.0722: those of a colour in the sRGB space). Whole
    // numbers are used so that the tone of a colour is the same on every system.
    private const int WeightRed = 2126;
    private const int WeightGreen = 7152;
    private const int WeightBlue = 722;
    private const int WeightTotal = 10_000;

    /// <summary>The tone of a colour, rounded to the nearest (a half goes up).</summary>
    public static byte Of(byte red, byte green, byte blue) =>
        (byte)(((WeightRed * red) + (WeightGreen * green) + (WeightBlue * blue) + (WeightTotal / 2)) / WeightTotal);
}
