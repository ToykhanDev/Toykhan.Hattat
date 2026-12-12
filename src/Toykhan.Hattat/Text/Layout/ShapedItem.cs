using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// A <see cref="TextItem"/> as it is shaped: the glyphs of its run and, for each cluster (the characters that a group of glyphs
/// stands for), where it starts in the paragraph, how wide it is and whether a break before it needs the text shaped again. The
/// indices of clusters count UTF-16 code units from the start of the paragraph; the cluster values inside <see cref="Run"/> are
/// byte positions in its UTF-8 text, as they come from HarfBuzz.
/// </summary>
internal sealed class ShapedItem
{
    // Where the glyphs of the clusters start in the run, for GlyphRange (see there); null for a run whose glyphs are not in the order of
    // its clusters.
    private readonly int[]? _glyphBoundaries;

    private ShapedItem(TextItem item, GlyphRun run, int[] clusterStarts, int[] clusterAdvancesFixed, bool[] unsafeToBreak, int advanceFixed, int[]? glyphBoundaries)
    {
        Item = item;
        Run = run;
        ClusterStarts = clusterStarts;
        ClusterAdvancesFixed = clusterAdvancesFixed;
        UnsafeToBreak = unsafeToBreak;
        AdvanceFixed = advanceFixed;
        _glyphBoundaries = glyphBoundaries;
    }

    /// <summary>The item that was shaped. Its font is null for an item that no font has a glyph for; the font of the run is then the one that the style asks for.</summary>
    public TextItem Item { get; }

    /// <summary>The glyphs, in visual order. Its text is the one that the shaper was given: a tab is a space, a control character and a line or paragraph separator is the zero width space (which the shaper hides), and an unpaired surrogate is U+FFFD.</summary>
    public GlyphRun Run { get; }

    /// <summary>
    /// The start of each cluster in UTF-16 code units from the start of the paragraph, in the order of the text: the first is
    /// the start of the item, and a cluster goes on to the start of the next one (the last, to the end of the item). A cluster
    /// is never started inside a surrogate pair.
    /// </summary>
    public int[] ClusterStarts { get; }

    /// <summary>
    /// The advance of each cluster in 1/64 of a point: the sum of the advances of its glyphs. Same length as
    /// <see cref="ClusterStarts"/>. A cluster that is not drawn (a control character, a zero width space) has none.
    /// </summary>
    public int[] ClusterAdvancesFixed { get; }

    /// <summary>
    /// For each cluster, whether the text has to be shaped again on both sides if it is broken before the cluster (a glyph of the
    /// cluster is flagged by HarfBuzz as unsafe to break). Same length as <see cref="ClusterStarts"/>.
    /// </summary>
    public bool[] UnsafeToBreak { get; }

    /// <summary>The advance of the item in 1/64 of a point: the sum of <see cref="ClusterAdvancesFixed"/>, which is that of the advances of the glyphs of the run; at the largest number if that is more than an int holds (a text 33 million points wide).</summary>
    public int AdvanceFixed { get; }

    /// <summary>
    /// Shapes the text of an item, or a part of an item (a line that ends inside an item shapes its two parts again). The text
    /// the shaper is given is the one of the item with the replacements of <see cref="TextCharacters.ShapingCodePoint"/>, with the
    /// direction of its level, the script of the item and the language of the style. Nothing is reported: finding what is missing is the
    /// task of the paragraph, so that shaping a part again does not report it twice.
    /// </summary>
    /// <param name="item">The part to shape; its indices count from the start of <paramref name="paragraphText"/>.</param>
    /// <param name="paragraphText">The text of the paragraph.</param>
    /// <param name="face">The font to shape with: that of the item, or if it has none the one that the style asks for.</param>
    /// <param name="style">The size and the language.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The item is not in the text, or the size is not greater than 0 and at most 10,000.</exception>
    public static ShapedItem Create(TextItem item, ReadOnlySpan<char> paragraphText, FontFace face, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(style);
        if (item.Start < 0 || item.Length < 0 || item.Length > paragraphText.Length - item.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(item), item, "The item is not in the text.");
        }

        var size = SizeOf(style);
        var shaped = paragraphText.Slice(item.Start, item.Length).ToArray();
        for (var i = 0; i < shaped.Length; i++)
        {
            // Only a character of the plane 0 is ever replaced, so the indices of the text and of the shaped text are the same.
            var character = shaped[i];
            if (!char.IsSurrogate(character))
            {
                shaped[i] = (char)TextCharacters.ShapingCodePoint(character);
            }
        }

        var direction = (item.Level & 1) != 0 ? RunDirection.RightToLeft : RunDirection.LeftToRight;
        var run = HarfBuzzShaper.Shape(face, shaped, size, direction, UnicodeProperties.ToHarfBuzzScript(item.Script), style.Language);
        return FromRun(item, run, shaped);
    }

    /// <summary>The size of a style as the shaper takes it: above 0 and at most 10,000, a number of points.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is not greater than 0 and at most 10,000.</exception>
    internal static float SizeOf(TextStyle style)
    {
        var size = style.Size;
        if (!(size > 0 && size <= 10_000))
        {
            throw new ArgumentOutOfRangeException(nameof(style), size, "The font size must be greater than 0 and at most 10,000.");
        }

        return (float)size;
    }

    /// <summary>
    /// The item for a run that was shaped from the text of the item: the clusters of the glyphs of the run (positions in bytes in the
    /// UTF-8 of <paramref name="shaped"/>, in the order of the glyphs) become the clusters of the item, starts in UTF-16 code units
    /// with the advance and the flag of each. A run that HarfBuzz made has the clusters in the order of its direction and the first
    /// at the start of the text; one that does not (a glyph that was dropped has taken the start of the text with it, or no glyph is
    /// left) is put right: the first cluster starts at the start of the item, and clusters that are not in order are sorted.
    /// </summary>
    /// <param name="item">The item that was shaped.</param>
    /// <param name="run">The run, shaped from <paramref name="shaped"/>.</param>
    /// <param name="shaped">The text that the shaper was given, of as many code units as the item.</param>
    internal static ShapedItem FromRun(TextItem item, GlyphRun run, ReadOnlySpan<char> shaped)
    {
        var byteStarts = ClusterBytePositions(run);
        var starts = new int[byteStarts.Length];
        UnitIndices(shaped, byteStarts, starts);

        // The first cluster starts at the start of the item, whatever the glyphs say: a character that HarfBuzz did not keep a
        // glyph for (the text has nothing but characters that it drops) goes with the first cluster that there is.
        if (starts.Length == 0)
        {
            starts = [0];
            byteStarts = [0];
        }
        else
        {
            starts[0] = 0;
            byteStarts[0] = 0;
        }

        // Two clusters at the same place (it does not happen with the clusters that HarfBuzz makes) are one.
        var keep = 1;
        for (var i = 1; i < starts.Length; i++)
        {
            if (starts[i] > starts[keep - 1])
            {
                starts[keep] = starts[i];
                byteStarts[keep] = byteStarts[i];
                keep++;
            }
        }

        Array.Resize(ref starts, keep);
        Array.Resize(ref byteStarts, keep);

        var advances = new long[keep];
        var unsafeToBreak = new bool[keep];
        var glyphCounts = new int[keep];
        var goesDown = run.Direction == RunDirection.RightToLeft;
        var inOrder = true; // whether the clusters of the glyphs come in the order of the direction, as HarfBuzz gives them
        var previous = 0;
        for (var glyph = 0; glyph < run.GlyphIds.Length; glyph++)
        {
            var cluster = Array.BinarySearch(byteStarts, (int)run.Clusters[glyph]);
            if (cluster < 0)
            {
                cluster = Math.Max(~cluster - 1, 0); // between two starts: the one before it
            }

            advances[cluster] += run.AdvancesFixed[glyph];
            unsafeToBreak[cluster] |= run.UnsafeToBreak[glyph];
            glyphCounts[cluster]++;
            inOrder &= glyph == 0 || (goesDown ? cluster <= previous : cluster >= previous);
            previous = cluster;
        }

        var clusterStarts = new int[keep];
        var clusterAdvances = new int[keep];
        long total = 0;
        for (var i = 0; i < keep; i++)
        {
            clusterStarts[i] = item.Start + starts[i];
            clusterAdvances[i] = Saturate(advances[i]);
            total += advances[i];
        }

        return new ShapedItem(item, run, clusterStarts, clusterAdvances, unsafeToBreak, Saturate(total), inOrder ? GlyphBoundaries(glyphCounts, goesDown) : null);
    }

    /// <summary>
    /// The glyphs of a range of clusters: the index of the first of them in <see cref="GlyphRun.GlyphIds"/> of the run (which are
    /// in visual order) and their number, which is what <see cref="GlyphRun.Slice"/> takes. The glyphs of the clusters of a range
    /// follow each other in the run, from left to right in a run that goes that way, and from the last cluster to the first in
    /// one that goes from right to left. The cost does not depend on the size of the run.
    /// </summary>
    /// <param name="firstCluster">The index of the first cluster (not of its text) of the range, from 0 to the number of clusters.</param>
    /// <param name="clusterCount">The number of clusters of the range; 0 gives the place between two clusters, with no glyph.</param>
    /// <exception cref="ArgumentOutOfRangeException">The clusters are not all in the item.</exception>
    /// <exception cref="InvalidOperationException">The glyphs of the run are not in the order of its clusters, so that the glyphs of a range of clusters do not follow each other (HarfBuzz does not make such a run).</exception>
    public (int FirstGlyph, int GlyphCount) GlyphRange(int firstCluster, int clusterCount)
    {
        var clusters = ClusterStarts.Length;
        if ((uint)firstCluster > (uint)clusters)
        {
            throw new ArgumentOutOfRangeException(nameof(firstCluster), firstCluster, "The first cluster is not in the item.");
        }

        if (clusterCount < 0 || clusterCount > clusters - firstCluster)
        {
            throw new ArgumentOutOfRangeException(nameof(clusterCount), clusterCount, "The clusters are not all in the item.");
        }

        if (_glyphBoundaries is null)
        {
            throw new InvalidOperationException("The glyphs of the run are not in the order of its clusters.");
        }

        var end = firstCluster + clusterCount;
        return Run.Direction == RunDirection.RightToLeft
            ? (_glyphBoundaries[end], _glyphBoundaries[firstCluster] - _glyphBoundaries[end])
            : (_glyphBoundaries[firstCluster], _glyphBoundaries[end] - _glyphBoundaries[firstCluster]);
    }

    // For each boundary between clusters (and the two ends), the number of glyphs before it in the run: of the clusters before it in a
    // run that goes from left to right, of the clusters from it on in one that goes from right to left (whose glyphs of the first
    // cluster come last).
    private static int[] GlyphBoundaries(int[] glyphCounts, bool goesDown)
    {
        var boundaries = new int[glyphCounts.Length + 1];
        if (goesDown)
        {
            for (var cluster = glyphCounts.Length - 1; cluster >= 0; cluster--)
            {
                boundaries[cluster] = boundaries[cluster + 1] + glyphCounts[cluster];
            }
        }
        else
        {
            for (var cluster = 0; cluster < glyphCounts.Length; cluster++)
            {
                boundaries[cluster + 1] = boundaries[cluster] + glyphCounts[cluster];
            }
        }

        return boundaries;
    }

    private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    // The different clusters of the run in ascending order. HarfBuzz gives them in the order of the glyphs, going up for text that
    // runs from left to right and down for text that runs from right to left; a run that is not in the order that it should be in
    // (it should not happen) is sorted.
    private static int[] ClusterBytePositions(GlyphRun run)
    {
        var clusters = run.Clusters;
        var goesDown = run.Direction == RunDirection.RightToLeft;
        var inOrder = true;
        for (var i = 1; i < clusters.Length && inOrder; i++)
        {
            inOrder = goesDown ? clusters[i] <= clusters[i - 1] : clusters[i] >= clusters[i - 1];
        }

        var positions = new List<int>(clusters.Length);
        if (inOrder)
        {
            for (var i = 0; i < clusters.Length; i++)
            {
                var cluster = (int)clusters[goesDown ? clusters.Length - 1 - i : i];
                if (positions.Count == 0 || positions[^1] != cluster)
                {
                    positions.Add(cluster);
                }
            }
        }
        else
        {
            positions.AddRange(clusters.Select(cluster => (int)cluster).Distinct().Order());
        }

        return positions.ToArray();
    }

    // The index in UTF-16 code units of the character at each position in bytes (the positions are in ascending order) of the UTF-8
    // text of the characters. A position that is not at the start of a character (it does not happen) is that of the character that
    // it is in; one that is past the end of the text is that of the last character.
    private static void UnitIndices(ReadOnlySpan<char> text, int[] bytePositions, int[] indices)
    {
        var index = 0;
        var bytes = 0;
        var characterStart = 0;
        for (var i = 0; i < bytePositions.Length; i++)
        {
            while (index < text.Length)
            {
                var units = char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

                // 1, 2 or 3 bytes; 4 for a pair; a surrogate without a partner is written as U+FFFD, which is 3.
                var width = units == 2 ? 4 : text[index] < 0x80 ? 1 : text[index] < 0x800 ? 2 : 3;
                if (bytes + width > bytePositions[i])
                {
                    break;
                }

                characterStart = index;
                bytes += width;
                index += units;
            }

            // The position is at the start of the character that follows what has been counted, or past the end.
            indices[i] = index < text.Length ? index : characterStart;
        }
    }
}
