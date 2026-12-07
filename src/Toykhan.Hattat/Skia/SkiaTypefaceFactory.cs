using SkiaSharp;

namespace Toykhan.Hattat.Skia;

/// <summary>Creates Skia typefaces from font bytes. System fonts are never consulted.</summary>
internal static class SkiaTypefaceFactory
{
    /// <exception cref="HattatFontException">Skia cannot read the data as a font.</exception>
    public static SKTypeface Create(ReadOnlyMemory<byte> fontData, int faceIndex)
    {
        if (fontData.IsEmpty)
        {
            throw new HattatFontException("The font data is empty.");
        }

        if (faceIndex < 0)
        {
            throw new HattatFontException($"Face index {faceIndex} is outside the font file.");
        }

        using var data = SKData.CreateCopy(fontData.Span);
        var typeface = SKTypeface.FromData(data, faceIndex);
        if (typeface is null)
        {
            throw new HattatFontException("The drawing backend could not read the font.");
        }

        return typeface;
    }
}
