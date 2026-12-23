using System.Text;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Documents;

/// <summary>
/// The text that the file carries for a glyph run, which is the text of the source and not what the shaper was given. The shaper is given a space for a
/// tab and the zero width space for a control character (see <see cref="TextCharacters.ShapingCodePoint"/>), because the font draws neither, but a
/// reader that copies text out of the file has to get back the characters that were put in: a tab is a tab, and a control character is itself. The one
/// character that the file does not have is U+0000, which most readers take for the end of a string.
/// </summary>
/// <remarks>
/// <para>
/// The glyphs of the run, their positions and their order are not changed. What changes is the text of the run and, for each glyph, the place in that
/// text of the text that the glyph stands for (its cluster, in bytes of UTF-8): a character may have more or fewer bytes in the source than the one that
/// the shaper was given for it (U+0001 is one byte, the zero width space three), and what follows it moves, so the clusters are made again. U+0000 has
/// no bytes in the file, so its glyph (the one that the shaper hides, which draws nothing) goes with the cluster that comes after it, or with the one before
/// it at the end of the text.
/// </para>
/// <para>
/// Text that the run has after the source, which is the mark of an ellipsis that was shaped together with the text before it, is in the file as it is: it
/// is drawn, though the source does not have it.
/// </para>
/// </remarks>
internal static class RunText
{
    // What a surrogate without its pair is written as in UTF-8: the replacement character, which is U+FFFD.
    private const char Replacement = (char)0xFFFD;

    /// <summary>The run, made to stand for the text of the source.</summary>
    /// <param name="run">
    /// The run of a fragment of a line. Its text is what the shaper was given for the source: the same number of UTF-16 code units, with the characters
    /// replaced that <see cref="TextCharacters.ShapingCodePoint"/> replaces, and a surrogate without its pair written as U+FFFD; and after it,
    /// perhaps, the mark of an ellipsis.
    /// </param>
    /// <param name="source">
    /// The text of the source that the fragment stands for. It is empty for the ellipsis, whose run has the mark and no text of the source.
    /// </param>
    /// <returns>
    /// The run itself if the text that the file has for it is the text that it has already; else a run with the same glyphs and the text of the
    /// source (without U+0000), and the clusters that go with it. <see langword="null"/> if the file has no text for the run: it is made of U+0000 only,
    /// which the file does not have, and draws nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is null.</exception>
    /// <exception cref="ArgumentException">The text of the run is not what the shaper is given for the source.</exception>
    public static GlyphRun? OfSource(GlyphRun run, ReadOnlySpan<char> source)
    {
        ArgumentNullException.ThrowIfNull(run);
        var count = run.GlyphIds.Length;
        if (count == 0)
        {
            return run;
        }

        var shaped = Encoding.UTF8.GetString(run.Utf8Text);
        if (shaped.AsSpan().SequenceEqual(source))
        {
            return run;
        }

        CheckSource(shaped, source);

        // The text of the file, and for each character of the text of the run (an index in UTF-16) where it is in the UTF-8 of the file and where it is in the
        // UTF-8 that the shaper was given, which is what the clusters of the run count in. The second half of a pair of surrogates has the place of the first.
        var file = new StringBuilder(shaped.Length);
        var fileAt = new int[shaped.Length + 1];
        var shapedAt = new int[shaped.Length + 1];
        var fileBytes = 0;
        var shapedBytes = 0;
        for (var k = 0; k < shaped.Length;)
        {
            var pair = char.IsHighSurrogate(shaped[k]) && k + 1 < shaped.Length && char.IsLowSurrogate(shaped[k + 1]);
            fileAt[k] = fileBytes;
            shapedAt[k] = shapedBytes;
            if (pair)
            {
                fileAt[k + 1] = fileBytes;
                shapedAt[k + 1] = shapedBytes;
            }

            // The character of the file is that of the source (so a tab is a tab), except U+0000, which is left out, and a surrogate, which is as the
            // shaper was given it; and after the source it is what the shaper was given.
            var ofSource = k < source.Length;
            if (!(ofSource && source[k] == '\0'))
            {
                var character = ofSource && !char.IsSurrogate(source[k]) ? source[k] : shaped[k];
                file.Append(character);
                if (pair)
                {
                    file.Append(shaped[k + 1]);
                }

                fileBytes += pair ? 4 : Width(character);
            }

            shapedBytes += pair ? 4 : Width(shaped[k]);
            k += pair ? 2 : 1;
        }

        fileAt[shaped.Length] = fileBytes;
        shapedAt[shaped.Length] = shapedBytes;

        var text = Encoding.UTF8.GetBytes(file.ToString());
        if (text.Length == 0)
        {
            return null;
        }

        if (text.AsSpan().SequenceEqual(run.Utf8Text))
        {
            return run;
        }

        var clusters = new uint[count];
        for (var i = 0; i < count; i++)
        {
            clusters[i] = (uint)fileAt[LastNotAfter(shapedAt, shaped.Length, run.Clusters[i])];
        }

        // The glyph of a U+0000 that has nothing after it in the text stands where the text ends, which is not a place of the text: it goes with the
        // glyph before it in the text (the one before it in the run, for text that goes from left to right, the one after it for the other direction).
        var rightToLeft = run.Direction == RunDirection.RightToLeft;
        uint? before = null;
        for (var step = 0; step < count; step++)
        {
            var glyph = rightToLeft ? count - 1 - step : step;
            if (clusters[glyph] >= (uint)text.Length)
            {
                clusters[glyph] = before ?? 0;
            }
            else
            {
                before = clusters[glyph];
            }
        }

        return run with { Utf8Text = text, Clusters = clusters };
    }

    // The text of the run is what the shaper was given for the source, character by character, and may go on after it (the mark of an ellipsis).
    private static void CheckSource(string shaped, ReadOnlySpan<char> source)
    {
        if (source.Length > shaped.Length)
        {
            throw new ArgumentException("The text of the run is shorter than the source that it stands for.", nameof(source));
        }

        for (var i = 0; i < source.Length; i++)
        {
            var character = source[i];
            if (char.IsHighSurrogate(character) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
            {
                // A pair is given as it is.
                if (shaped[i] != character || shaped[i + 1] != source[i + 1])
                {
                    throw NotTheSource(i);
                }

                i++;
                continue;
            }

            var given = char.IsSurrogate(character) ? Replacement : (char)TextCharacters.ShapingCodePoint(character);
            if (shaped[i] != given)
            {
                throw NotTheSource(i);
            }
        }
    }

    private static ArgumentException NotTheSource(int index) =>
        new($"The text of the run is not what the shaper is given for the source: they differ at the character {index}.", "source");

    // The number of bytes of UTF-8 of a character that is not a surrogate.
    private static int Width(char character) => character < 0x80 ? 1 : character < 0x800 ? 2 : 3;

    // The last index below the length whose place is not after the value: the place of a character is where it starts, so this is the character that has the
    // byte at the value (a cluster is where a character starts). The places do not decrease, and the first is 0.
    private static int LastNotAfter(int[] places, int length, uint value)
    {
        var low = 0;
        var high = Math.Max(length - 1, 0);
        while (low < high)
        {
            var middle = low + ((high - low + 1) / 2);
            if (places[middle] <= value)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}
