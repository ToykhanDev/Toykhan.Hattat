using System.Text;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shapes text with HarfBuzzSharp directly, without the library's shaper: an independent source for what the shaper must
/// give. It makes no decision of its own (the script and the language are as the caller says, nothing is replaced in the
/// text) and rounds nothing: positions are in font units, as HarfBuzz gives them.
/// </summary>
internal static class RawShaping
{
    /// <summary>One glyph as HarfBuzz returns it, in visual order. The cluster is a byte position in the UTF-8 text.</summary>
    public sealed record Glyph(uint Id, uint Cluster, int XAdvance, int XOffset, int YOffset, bool UnsafeToBreak);

    /// <summary>
    /// Shapes the text. <paramref name="script"/> is an hb_script_t (four ASCII letters as one number); without it HarfBuzz
    /// guesses the script from the text. <paramref name="language"/> is a BCP 47 tag.
    /// </summary>
    public static Glyph[] Shape(FontFace face, string text, bool rightToLeft, string language = "und", uint? script = null)
    {
        using var lease = face.Acquire();
        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf8(Encoding.UTF8.GetBytes(text));
        buffer.Direction = rightToLeft ? HarfBuzzSharp.Direction.RightToLeft : HarfBuzzSharp.Direction.LeftToRight;
        buffer.Language = new HarfBuzzSharp.Language(language);
        if (script is { } tag)
        {
            buffer.Script = tag;
        }
        else
        {
            buffer.GuessSegmentProperties();
        }

        lease.HbFont.Shape(buffer);

        var infos = buffer.GlyphInfos;
        var positions = buffer.GlyphPositions;
        var glyphs = new Glyph[infos.Length];
        for (var i = 0; i < glyphs.Length; i++)
        {
            glyphs[i] = new Glyph(
                infos[i].Codepoint,
                infos[i].Cluster,
                positions[i].XAdvance,
                positions[i].XOffset,
                positions[i].YOffset,
                (infos[i].GlyphFlags & HarfBuzzSharp.GlyphFlags.UnsafeToBreak) != 0);
        }

        return glyphs;
    }

    /// <summary>The glyph id the font's character map gives for a code point (0 if it has none), looked up without shaping.</summary>
    public static uint Nominal(FontFace face, int codePoint) => face.TryGetGlyph(codePoint, out var glyph) ? glyph : 0;

    /// <summary>An advance in font units as 1/64 of a point at a size: to the nearest, a half away from zero (written out, not taken from Fixed).</summary>
    public static int ToFixed(int fontUnits, double sizePt, int unitsPerEm) =>
        (int)Math.Round(fontUnits * sizePt * 64.0 / unitsPerEm, MidpointRounding.AwayFromZero);
}
