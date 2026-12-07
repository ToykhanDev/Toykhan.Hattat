using System.Text;
using HarfBuzzSharp;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Text.Shaping;

/// <summary>Shapes text of a single font and direction with HarfBuzz.</summary>
internal static class HarfBuzzShaper
{
    // The language is fixed instead of taken from the process locale, which HarfBuzz would otherwise
    // use: the same input must shape the same way on every machine.
    private static readonly Language UndeterminedLanguage = new("und");

    /// <summary>
    /// Shapes the text. The script is detected from the text; the direction is the one given.
    /// An unpaired surrogate is shaped as U+FFFD. Safe to call from several threads with the same face.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a positive, finite number.</exception>
    public static GlyphRun Shape(FontFace face, string text, float sizePt, RunDirection direction)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(text);
        if (!(sizePt > 0) || float.IsInfinity(sizePt))
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be a positive, finite number.");
        }

        using var lease = face.Acquire();
        var font = lease.HbFont;
        var utf8 = Encoding.UTF8.GetBytes(text);
        if (utf8.Length == 0)
        {
            return new GlyphRun(face, sizePt, direction, [], [], [], [], utf8, 0);
        }

        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf8(utf8);
        buffer.Direction = direction == RunDirection.RightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        buffer.Language = UndeterminedLanguage;
        buffer.GuessSegmentProperties();
        font.Shape(buffer);

        var infos = buffer.GlyphInfos;
        var positions = buffer.GlyphPositions;
        var count = infos.Length;
        var glyphIds = new ushort[count];
        var x = new float[count];
        var y = new float[count];
        var clusters = new uint[count];

        // Positions arrive in font units because the HarfBuzz font is scaled to units-per-em.
        var scale = (double)sizePt / face.UnitsPerEm;
        long pen = 0;
        for (var i = 0; i < count; i++)
        {
            glyphIds[i] = checked((ushort)infos[i].Codepoint);
            clusters[i] = infos[i].Cluster;
            x[i] = (float)((pen + positions[i].XOffset) * scale);
            y[i] = (float)(positions[i].YOffset * scale);
            pen += positions[i].XAdvance;
        }

        return new GlyphRun(face, sizePt, direction, glyphIds, x, y, clusters, utf8, (float)(pen * scale));
    }
}
