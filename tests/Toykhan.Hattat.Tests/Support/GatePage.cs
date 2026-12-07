using SkiaSharp;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The gate page: the four sample lines at 14 pt, 24 pt apart, on a 420 x 130 pt page,
/// each drawn with a subset of its font.
/// </summary>
internal static class GatePage
{
    private const float Width = 420;
    private const float Height = 130;
    private const float SizePt = 14;
    private const float LineStep = 24;
    private const float Scale = 2;

    public const int LineCount = 4;

    /// <summary>The pixel rows of the PNG that hold line <paramref name="index"/> (0-based): from 18 pt above its baseline to 6 pt below.</summary>
    public static (int RowFrom, int RowTo) LineRows(int index)
    {
        var baseline = LineStep * (index + 1);
        return ((int)((baseline - 18) * Scale), (int)((baseline + 6) * Scale));
    }

    public static byte[] RenderPdf() => Render(draw => GatePdf.RenderPdf(Width, Height, draw));

    public static byte[] RenderPng() => Render(draw => GatePdf.RenderPng(Width, Height, Scale, draw));

    private static byte[] Render(Func<Action<SKCanvas>, byte[]> render)
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        using var ligature = TestFonts.ArabicLigature();
        using var cjk = TestFonts.Cjk();

        var lines = new (FontFace Face, GlyphRun Run)[]
        {
            (latin, HarfBuzzShaper.Shape(latin, TestText.Turkish, SizePt, RunDirection.LeftToRight)),
            (arabic, HarfBuzzShaper.Shape(arabic, TestText.ArabicNoLigature, SizePt, RunDirection.RightToLeft)),
            (ligature, HarfBuzzShaper.Shape(ligature, TestText.ArabicLamAlef, SizePt, RunDirection.RightToLeft)),
            (cjk, HarfBuzzShaper.Shape(cjk, TestText.Chinese, SizePt, RunDirection.LeftToRight)),
        };

        var typefaces = new List<SKTypeface>();
        try
        {
            foreach (var (face, run) in lines)
            {
                var subset = FontSubsetter.Subset(face, run.GlyphIds.Distinct().ToArray());
                typefaces.Add(SkiaTypefaceFactory.Create(subset, 0));
            }

            return render(canvas =>
            {
                for (var i = 0; i < lines.Length; i++)
                {
                    var typeface = typefaces[i];
                    GatePdf.DrawLine(canvas, new[] { lines[i].Run }, _ => typeface, LineStep * (i + 1));
                }
            });
        }
        finally
        {
            foreach (var typeface in typefaces)
            {
                typeface.Dispose();
            }
        }
    }
}
