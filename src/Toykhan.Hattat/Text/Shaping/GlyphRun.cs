using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Text.Shaping;

/// <summary>
/// Shaped glyphs of one font in one direction. Glyphs are stored in visual order, left to right,
/// for both directions.
/// </summary>
/// <param name="Face">The face the glyph ids belong to.</param>
/// <param name="SizePt">Font size in points.</param>
/// <param name="Direction">Direction of the text the run was shaped from.</param>
/// <param name="GlyphIds">Glyph ids in visual order.</param>
/// <param name="X">Start x of each glyph in points, relative to the start of the run.</param>
/// <param name="Y">Vertical offset of each glyph from the baseline in points; up is positive.</param>
/// <param name="Clusters">For each glyph, the byte position in <paramref name="Utf8Text"/> of the text it stands for.</param>
/// <param name="Utf8Text">The source text as UTF-8.</param>
/// <param name="Advance">Total advance of the run in points.</param>
internal sealed record GlyphRun(
    FontFace Face,
    float SizePt,
    RunDirection Direction,
    ushort[] GlyphIds,
    float[] X,
    float[] Y,
    uint[] Clusters,
    byte[] Utf8Text,
    float Advance);
