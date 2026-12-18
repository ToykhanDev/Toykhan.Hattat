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
/// <param name="Utf8Text">
/// The text of the run as UTF-8. A run that the shaper makes has the text that the shaper was given for it (the layout gives it a space for a tab and the
/// zero width space for a control character: see <see cref="Layout.ShapedItem"/>); the run of an item of a display list has the text of the source that it stands
/// for, which is what the file carries (see <see cref="Documents.RunText"/>), and its clusters are places in that text.
/// </param>
/// <param name="Advance">Total advance of the run in points.</param>
/// <param name="AdvancesFixed">
/// For each glyph, its advance in 1/64 of a point: the advance in font units that HarfBuzz gives, converted by
/// <see cref="Layout.Fixed.FromFontUnits"/>. Layout adds these up; the positions in <paramref name="X"/> are not made from them.
/// </param>
/// <param name="UnsafeToBreak">
/// For each glyph, whether HarfBuzz flags it as unsafe to break: if the text is broken at the start of the cluster that the glyph
/// is part of, both parts have to be shaped again, as the result may differ from the shaping of the whole.
/// </param>
/// <param name="PenX">
/// For each glyph, where its advance starts in points, relative to the start of the run: the sum of the advances before it, without
/// the offset that the font gives the glyph itself (<paramref name="X"/> is this plus that offset).
/// </param>
internal sealed record GlyphRun(
    FontFace Face,
    float SizePt,
    RunDirection Direction,
    ushort[] GlyphIds,
    float[] X,
    float[] Y,
    uint[] Clusters,
    byte[] Utf8Text,
    float Advance,
    int[] AdvancesFixed,
    bool[] UnsafeToBreak,
    float[] PenX)
{
    /// <summary>
    /// A part of the run that is a run in its own right: <paramref name="glyphCount"/> glyphs from <paramref name="firstGlyph"/>,
    /// in the visual order of the run. The positions start at 0 where the part starts (the pen before its first glyph), its
    /// text is the text of the characters that its glyphs stand for, cut out of the text of the run, and its clusters count from
    /// the start of that text. The part has the face, the size and the direction of the run. The cost is in step with the size of the
    /// part, not with the size of the run.
    /// </summary>
    /// <remarks>
    /// The text of the part starts at the first of its clusters and ends where the cluster after the last one of them starts,
    /// or at the end of the text; the part that holds the first character of the text starts at the start of the text, and the
    /// part that holds the last one ends at its end. So the parts of a run, from the first glyph to the last, have between
    /// them all the text of the run, once.
    /// </remarks>
    /// <param name="firstGlyph">The index of the first glyph of the part.</param>
    /// <param name="glyphCount">The number of glyphs; 0 gives an empty run.</param>
    /// <param name="keepPositions">
    /// Whether the positions (<see cref="X"/> and <see cref="PenX"/>) stay as the run has them, counted from the start of the run and not from where the part
    /// starts. A part that is drawn where the run is drawn is then where the run puts it, to the bit: a position that is counted from the start of the part
    /// and added to where the part starts can differ from that of the run in the last bit of a float, which moves a glyph that is at the edge of a quarter of
    /// a pixel to the next one.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The glyphs are not all in the run.</exception>
    /// <exception cref="ArgumentException">
    /// The part starts or ends inside a cluster (the neighbouring glyph is of the same cluster), or the clusters of the run are not
    /// in the order of the direction of the run: a part has to be cut between two clusters.
    /// </exception>
    public GlyphRun Slice(int firstGlyph, int glyphCount, bool keepPositions = false)
    {
        var total = GlyphIds.Length;
        if ((uint)firstGlyph > (uint)total)
        {
            throw new ArgumentOutOfRangeException(nameof(firstGlyph), firstGlyph, "The first glyph is not in the run.");
        }

        if (glyphCount < 0 || glyphCount > total - firstGlyph)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphCount), glyphCount, "The glyphs are not all in the run.");
        }

        if (glyphCount == 0)
        {
            return this with { GlyphIds = [], X = [], Y = [], Clusters = [], Utf8Text = [], Advance = 0, AdvancesFixed = [], UnsafeToBreak = [], PenX = [] };
        }

        var last = firstGlyph + glyphCount - 1;
        var clustersGoDown = Direction == RunDirection.RightToLeft;
        if ((firstGlyph > 0 && !StartsACluster(firstGlyph, clustersGoDown)) || (last < total - 1 && !StartsACluster(last + 1, clustersGoDown)))
        {
            throw new ArgumentException("The part of the run would start or end inside a cluster, or the clusters are not in order.", nameof(firstGlyph));
        }

        // The text: for a run whose clusters go up, from the cluster of the first glyph to the cluster after the last glyph; for
        // one whose clusters go down, from the cluster of the last glyph to the cluster before the first one.
        int byteStart;
        int byteEnd;
        if (clustersGoDown)
        {
            byteStart = last == total - 1 ? 0 : (int)Clusters[last];
            byteEnd = firstGlyph == 0 ? Utf8Text.Length : (int)Clusters[firstGlyph - 1];
        }
        else
        {
            byteStart = firstGlyph == 0 ? 0 : (int)Clusters[firstGlyph];
            byteEnd = last == total - 1 ? Utf8Text.Length : (int)Clusters[last + 1];
        }

        if (byteStart < 0 || byteEnd < byteStart || byteEnd > Utf8Text.Length)
        {
            throw new ArgumentException("The clusters of the run are not positions in its text.", nameof(firstGlyph));
        }

        var origin = PenX[firstGlyph];
        var x = new float[glyphCount];
        var pen = new float[glyphCount];
        var clusters = new uint[glyphCount];
        for (var i = 0; i < glyphCount; i++)
        {
            var cluster = Clusters[firstGlyph + i];
            if (cluster < (uint)byteStart || cluster >= (uint)byteEnd)
            {
                throw new ArgumentException("A cluster of the part is outside the text that it would have.", nameof(firstGlyph));
            }

            x[i] = keepPositions ? X[firstGlyph + i] : X[firstGlyph + i] - origin;
            pen[i] = keepPositions ? PenX[firstGlyph + i] : PenX[firstGlyph + i] - origin;
            clusters[i] = cluster - (uint)byteStart;
        }

        var end = last == total - 1 ? Advance : PenX[last + 1];
        return this with
        {
            GlyphIds = GlyphIds.AsSpan(firstGlyph, glyphCount).ToArray(),
            X = x,
            Y = Y.AsSpan(firstGlyph, glyphCount).ToArray(),
            Clusters = clusters,
            Utf8Text = Utf8Text.AsSpan(byteStart, byteEnd - byteStart).ToArray(),
            Advance = end - origin,
            AdvancesFixed = AdvancesFixed.AsSpan(firstGlyph, glyphCount).ToArray(),
            UnsafeToBreak = UnsafeToBreak.AsSpan(firstGlyph, glyphCount).ToArray(),
            PenX = pen,
        };
    }

    // Whether the glyph at the index is of another cluster than the one before it, in the order that the clusters of the run have.
    private bool StartsACluster(int index, bool clustersGoDown) =>
        clustersGoDown ? Clusters[index] < Clusters[index - 1] : Clusters[index] > Clusters[index - 1];
}
