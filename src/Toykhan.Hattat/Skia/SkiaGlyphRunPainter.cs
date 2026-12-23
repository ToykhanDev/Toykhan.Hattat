using SkiaSharp;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Skia;

/// <summary>The glyphs of a run as they are given to Skia: the glyph ids, the positions (x to the right, y upward, from the start of the run) and the clusters.</summary>
internal readonly record struct PaintedGlyphs(ushort[] GlyphIds, float[] X, float[] Y, uint[] Clusters);

/// <summary>Draws shaped glyph runs on a Skia canvas.</summary>
/// <remarks>
/// <para>
/// <b>The blank glyph.</b> The PDF writer of Skia records which characters a glyph stands for only where it does not know that from the font already,
/// and for glyph 0, the glyph that a font draws for a character that it has no glyph for, it never knows it: it takes the first text that is drawn with
/// that glyph for the text of the glyph, writes nothing for it, and writes the text (as <c>ActualText</c>) only for a later cluster of another text. Glyph
/// 0 has no entry in the map from glyphs to characters that goes into the file, so the first missing character of a font is read back from the PDF as U+0000, whatever
/// it was. Skia does write the text of a cluster of more than one glyph, so a glyph 0 that is alone in its cluster is drawn with the glyph of the
/// space of the font before it, at the same place: the space draws no ink, the cluster has two glyphs, and the text of the cluster is in the file whatever
/// it is, the first time and every time. A font that has no space gets the glyph 0 again for the first of the two; that draws the same shape twice in one place.
/// The space comes first and glyph 0 last because readers that find the spaces between words from the gaps between glyphs (poppler's pdftotext does) look at the
/// end of the last glyph of the cluster: that of glyph 0 is where the next glyph begins, while that of a space after it would leave a gap, and a space would be read.
/// </para>
/// </remarks>
internal static class SkiaGlyphRunPainter
{
    /// <summary>No blank glyph: a glyph 0 is drawn as it is.</summary>
    public const int NoBlankGlyph = -1;

    // The blank glyph is to be looked up in the face of the run (when the run has a glyph 0 that needs one).
    private const int LookUpBlankGlyph = -2;

    /// <summary>
    /// Draws the run together with its source text and cluster map. The PDF backend uses these to record
    /// which characters each glyph stands for, so that readers recover the original text. The blank glyph of a glyph 0 that is
    /// alone in its cluster is that of the face of the run, which is looked up if the run has such a glyph.
    /// <paramref name="baselineY"/> grows downwards, as Skia's axes do.
    /// </summary>
    public static void Draw(SKCanvas canvas, GlyphRun run, SKTypeface typeface, float x, float baselineY, SKColor color) =>
        Draw(canvas, run, typeface, x, baselineY, color, LookUpBlankGlyph);

    /// <summary>
    /// Draws the run with the glyph <paramref name="blankGlyph"/> put before each glyph 0 that is alone in its cluster (see the remarks of the class),
    /// or with none if it is <see cref="NoBlankGlyph"/>. The typeface has to have the blank glyph (a subset of the font that is made for the run has
    /// it if the glyph id was given to the subsetter: see <see cref="SkiaTypefaceCache"/>).
    /// </summary>
    public static void Draw(SKCanvas canvas, GlyphRun run, SKTypeface typeface, float x, float baselineY, SKColor color, int blankGlyph)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(typeface);

        var count = run.GlyphIds.Length;
        if (run.X.Length != count || run.Y.Length != count || run.Clusters.Length != count)
        {
            throw new ArgumentException("The glyph, position and cluster arrays of the run differ in length.", nameof(run));
        }

        // The native text blob trusts these values; a cluster outside the text would be read out of bounds.
        foreach (var cluster in run.Clusters)
        {
            if (cluster >= (uint)run.Utf8Text.Length)
            {
                throw new ArgumentException("A cluster of the run points outside its text.", nameof(run));
            }
        }

        if (count == 0)
        {
            return;
        }

        if (blankGlyph == LookUpBlankGlyph)
        {
            blankGlyph = HasLoneGlyphZero(run) ? BlankGlyphOf(run.Face) : NoBlankGlyph;
        }

        var glyphs = Expand(run, blankGlyph);

        // No hinting and subpixel positioning: glyphs sit where shaping put them, on every system.
        using var font = new SKFont(typeface, run.SizePt)
        {
            Edging = SKFontEdging.Antialias,
            Hinting = SKFontHinting.None,
            Subpixel = true,
            LinearMetrics = true,
            BaselineSnap = false,
        };

        var positions = new SKPoint[glyphs.GlyphIds.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = new SKPoint(glyphs.X[i], -glyphs.Y[i]);
        }

        using var builder = new SKTextBlobBuilder();
        var buffer = builder.AllocatePositionedTextRun(font, glyphs.GlyphIds.Length, run.Utf8Text.Length);
        buffer.SetGlyphs(glyphs.GlyphIds);
        buffer.SetPositions(positions);
        buffer.SetText(run.Utf8Text);
        buffer.SetClusters(glyphs.Clusters);

        using var blob = builder.Build();
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(blob, x, baselineY, paint);
    }

    /// <summary>
    /// The glyph that is drawn with a glyph 0 that is alone in its cluster: the glyph of the space of the face, which has no ink, or glyph 0 itself if the
    /// face has no space (then glyph 0 is drawn twice).
    /// </summary>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    public static int BlankGlyphOf(FontFace face) =>
        face.TryGetGlyph(0x20, out var glyph) && glyph is > 0 and <= ushort.MaxValue ? (int)glyph : 0;

    /// <summary>Whether the run has a glyph 0 that is alone in its cluster, which is the glyph that needs a blank glyph with it.</summary>
    public static bool HasLoneGlyphZero(GlyphRun run)
    {
        for (var i = 0; i < run.GlyphIds.Length; i++)
        {
            if (IsLoneGlyphZero(run, i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The glyphs of the run as they are drawn: those of the run, with the blank glyph before each glyph 0 that is alone in its cluster, in the same
    /// place and of the same cluster. The arrays of the run are given as they are if there is nothing to add.
    /// </summary>
    /// <param name="run">The run; its arrays are as long as one another.</param>
    /// <param name="blankGlyph">The blank glyph, or <see cref="NoBlankGlyph"/>.</param>
    public static PaintedGlyphs Expand(GlyphRun run, int blankGlyph)
    {
        var count = run.GlyphIds.Length;
        var extra = 0;
        if (blankGlyph >= 0)
        {
            for (var i = 0; i < count; i++)
            {
                if (IsLoneGlyphZero(run, i))
                {
                    extra++;
                }
            }
        }

        if (extra == 0)
        {
            return new PaintedGlyphs(run.GlyphIds, run.X, run.Y, run.Clusters);
        }

        var ids = new ushort[count + extra];
        var x = new float[count + extra];
        var y = new float[count + extra];
        var clusters = new uint[count + extra];
        var at = 0;
        for (var i = 0; i < count; i++)
        {
            if (IsLoneGlyphZero(run, i))
            {
                (ids[at], x[at], y[at], clusters[at]) = ((ushort)blankGlyph, run.X[i], run.Y[i], run.Clusters[i]);
                at++;
            }

            (ids[at], x[at], y[at], clusters[at]) = (run.GlyphIds[i], run.X[i], run.Y[i], run.Clusters[i]);
            at++;
        }

        return new PaintedGlyphs(ids, x, y, clusters);
    }

    // A glyph 0 whose cluster has no other glyph: the glyph before it and the glyph after it are of other clusters (or there are none).
    private static bool IsLoneGlyphZero(GlyphRun run, int index) =>
        run.GlyphIds[index] == 0
        && (index == 0 || run.Clusters[index - 1] != run.Clusters[index])
        && (index == run.GlyphIds.Length - 1 || run.Clusters[index + 1] != run.Clusters[index]);
}
