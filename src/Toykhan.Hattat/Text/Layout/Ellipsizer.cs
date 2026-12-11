using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// Cuts a line at the end of its text and puts the ellipsis there, so that the line, with the ellipsis, is as wide as a width allows
/// at most. The ellipsis is the character U+2026 if a font of the style has it, otherwise three full stops. It stands at the
/// <b>logical</b> end of the text, so in right-to-left text it is seen at the left of the line.
/// </summary>
/// <remarks>
/// <para>
/// The line is made again for each cut that is tried: the text that is kept and the mark are one text, which is analyzed for direction,
/// divided into items, shaped and made into a line like any text (see <see cref="ShapedParagraph"/> and <see cref="LineBuilder"/>).
/// What follows from it is right without a rule of its own: a kerned pair, or the form that an Arabic letter takes at the end of a word,
/// is that of the text that is kept, not of the line that it was cut from; the mark has the font of the text before it if that has the
/// character, else the first font of the chain that has it; the mark is at the end in the direction of the paragraph. The fragment of
/// the mark is made a fragment of its own (<see cref="Separate"/>): it has no text of the source, its <see cref="LineFragment.TextLength"/>
/// is 0 and its <see cref="LineFragment.TextStart"/> is the end of the text that is kept.
/// </para>
/// <para>
/// <b>What is kept.</b> The clusters of the line (see <see cref="ShapedItem.ClusterStarts"/>), a whole number of them: the line
/// never ends inside a ligature or a character with its marks. The spaces that end the line, and the character that ends its paragraph,
/// are not kept (a text such as "Hello " does not get "Hello …"), and neither are spaces before the cut: the text before the mark ends
/// in a character that is not a space. Of the ways to cut the line the longest is taken that fits the width with the mark; if no text fits,
/// the line is the mark alone; and if the mark does not fit either, it is put all the same (a line is never empty, and a mark of three full
/// stops is not broken into lines).
/// </para>
/// <para>
/// <b>How the cut is found.</b> The number of clusters that the advances of the line allow is an estimate; the line is made for it, and
/// the cut moves back one way of cutting at a time while the line is too wide, and forward while the next one fits (at most
/// <see cref="MaxProbes"/> of each, then the steps back double: a pathological font cannot make the work more than
/// logarithmic in the number of clusters that are dropped). So the work is that of the clusters of the line once, and of the text that is
/// kept a few times; a line of a million characters that is cut to a few words costs one pass over its clusters. The cut that is found
/// is the longest that fits when no text is narrower than a shorter one that it starts with. Where one is (the form that a letter takes
/// at the end of a word may be wider than the one that it has inside it), a longer cut that fits and lies beyond one that does not
/// fit may be missed; it is never a cut that does not fit.
/// </para>
/// <para>
/// Without a mark (<c>withMark</c> false) the line is cut where it fits, as a line that is wrapped ends: the spaces after the last letter
/// that fits hang and stay, and a line has one cluster at least.
/// </para>
/// <para>An instance has no state that changes but the choice of the mark, which is made once; make one for each layout, and use it from one thread.</para>
/// </remarks>
internal sealed class Ellipsizer
{
    /// <summary>How many ways of cutting the line are tried, one at a time, before the search for the first that fits goes faster, and how many more are tried after the first that fits.</summary>
    internal const int MaxProbes = 8;

    private const int EllipsisCodePoint = 0x2026;
    private const string EllipsisCharacter = "\U00002026";
    private const string ThreeFullStops = "...";

    private readonly TextStyle _style;
    private readonly FontMatcher _fonts;
    private readonly MissingGlyphBehavior _missing;
    private readonly List<HattatWarning> _warnings;
    private string? _mark;

    /// <summary>Makes an ellipsizer for the text of one style.</summary>
    /// <param name="style">The style of the text: the font, the size and the language.</param>
    /// <param name="fonts">The matcher of the font collection.</param>
    /// <param name="missing">What to do with a character that no font has (the mark may be one).</param>
    /// <param name="warnings">
    /// The list that the warnings are added to. The text that is kept is shaped again, so the warnings of its characters are made again,
    /// in the same words as the paragraph made them: the caller removes what is equal.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument that is a reference is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="missing"/> is not one of the defined values.</exception>
    public Ellipsizer(TextStyle style, FontMatcher fonts, MissingGlyphBehavior missing, List<HattatWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(warnings);
        if (missing is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(missing), missing, "The behavior is not one of the defined values.");
        }

        _style = style;
        _fonts = fonts;
        _missing = missing;
        _warnings = warnings;
    }

    /// <summary>
    /// The number of times the last call of <see cref="Cut"/> made the line again (shaped the text that is kept, with the mark, and made it
    /// into a line). It is for the tests, which show that it is a few and does not grow with the length of the line.
    /// </summary>
    internal int Attempts { get; private set; }

    /// <summary>
    /// What is put at the end of the text of a line that is cut: the character U+2026 when a font that the style can use (the family
    /// that is asked for, and the fallback chain) has a glyph for it, otherwise three full stops (U+002E).
    /// </summary>
    /// <exception cref="HattatFontException">The family of the style is not registered and there is no fallback chain.</exception>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public string Mark => _mark ??= FaceChain.Create(_fonts, _style, []).FirstWith(EllipsisCodePoint) != FaceChain.None ? EllipsisCharacter : ThreeFullStops;

    /// <summary>
    /// Makes the line that is the start of <paramref name="line"/> and the mark, as wide as <paramref name="maxWidthFixed"/> at most if
    /// that can be done, and aligns it in that width.
    /// </summary>
    /// <param name="paragraph">The paragraph that the line is of.</param>
    /// <param name="text">The whole text that the paragraph is a part of.</param>
    /// <param name="line">A line of the paragraph (its indices count from the start of the paragraph), made by <see cref="LineBuilder"/>.</param>
    /// <param name="maxWidthFixed">The width in 1/64 of a point; <see cref="int.MaxValue"/> is no limit: all the text of the line is kept.</param>
    /// <param name="align">The alignment of the line in the width.</param>
    /// <param name="withMark">
    /// Whether the mark is put after the text. If not, the line is cut where it fits and nothing is added; a line that has no cluster is
    /// then returned as it is.
    /// </param>
    /// <returns>
    /// A line with indices that count from the start of the paragraph, like <paramref name="line"/>: it starts where it started, its
    /// length is that of the text that is kept (what is dropped, with the spaces that end the line and the end of the paragraph, is
    /// not in it), and the fragments of the text that is kept cover that range; the mark is a fragment that has a length of 0 and
    /// starts where the kept text ends. The line is not a line that ends with a mandatory break.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument that is a reference is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="align"/> is not one of the defined values.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> ends before the paragraph does, or the line is not in the paragraph, or it does not start and end at
    /// the places where clusters start and end.
    /// </exception>
    /// <exception cref="HattatFontException">The mark has no glyph in any font and the behavior is <see cref="MissingGlyphBehavior.ThrowException"/>, or the family is not registered and there is no fallback chain.</exception>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public LayoutLine Cut(ShapedParagraph paragraph, string text, LayoutLine line, int maxWidthFixed, TextAlign align, bool withMark = true)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(line);
        if (align is not (TextAlign.Start or TextAlign.End or TextAlign.Left or TextAlign.Right or TextAlign.Center))
        {
            throw new ArgumentOutOfRangeException(nameof(align), align, "The alignment is not one of the defined values.");
        }

        if (paragraph.Start > text.Length || paragraph.Length > text.Length - paragraph.Start)
        {
            throw new ArgumentException("The text ends before the paragraph does: it is not the text that the paragraph was made from.", nameof(text));
        }

        if (line.TextStart < 0 || line.TextLength < 0 || line.TextStart > paragraph.Length || line.TextLength > paragraph.Length - line.TextStart)
        {
            throw new ArgumentException("The line is not a line of the paragraph.", nameof(line));
        }

        var clusters = ClustersOf(paragraph, line);
        Attempts = 0;
        if (clusters.Count == 0 && !withMark)
        {
            return line;
        }

        var search = new Search(this, paragraph, text, line, clusters, withMark ? Mark : string.Empty, maxWidthFixed, align);
        var result = search.Run();
        Attempts = search.Tries;
        return result;
    }

    /// <summary>
    /// Makes the fragment of the mark a fragment of its own. When the mark is shaped with the text before it and has the font, the
    /// script and the direction of that text, they are one run and one fragment; the glyphs of the mark are cut off as a fragment that
    /// has no text of the source. The indices are those of the text of the fragment as it was shaped: the mark starts at
    /// <paramref name="markStart"/>, and the text that is kept ends there.
    /// </summary>
    /// <remarks>
    /// The fragment is cut between two clusters of its run, where the mark starts: the glyphs of the mark come last in a run that goes
    /// from left to right and first in one that goes from right to left. If the font joined the mark with the letter before it (one
    /// glyph for both), there is no such place; the fragment is then kept whole: its length is that of the text of the source that is
    /// kept, and its run shows the mark with that text.
    /// </remarks>
    /// <param name="fragment">A fragment of the line that the text and the mark were made into.</param>
    /// <param name="markStart">The index in the text that was shaped of the first character of the mark, which is the number of code units of the text that is kept.</param>
    /// <param name="markBytes">The number of bytes of the mark in UTF-8.</param>
    /// <returns>
    /// The fragment itself if it has none of the mark; the fragment with a length of 0 and the index of the mark if it has only the mark;
    /// else the fragment of the text and the fragment of the mark, in the order in which they are seen (the mark first in a right-to-left
    /// run), the second with its own run and position; or, if they cannot be cut, one fragment whose text is the part that is kept.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="fragment"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="markBytes"/> is negative.</exception>
    internal static LineFragment[] Separate(LineFragment fragment, int markStart, int markBytes)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        ArgumentOutOfRangeException.ThrowIfNegative(markBytes);

        if (fragment.TextStart + fragment.TextLength <= markStart)
        {
            return [fragment];
        }

        if (fragment.TextStart >= markStart)
        {
            return [fragment with { TextStart = markStart, TextLength = 0 }];
        }

        var run = fragment.Run;
        var count = run.GlyphIds.Length;
        var boundary = run.Utf8Text.Length - markBytes;
        if (count >= 2 && boundary > 0)
        {
            // The glyphs of the mark: those whose cluster is in the last bytes of the text.
            var rightToLeft = run.Direction == RunDirection.RightToLeft;
            var split = 0;
            while (split < count && (rightToLeft ? run.Clusters[split] >= boundary : run.Clusters[split] < boundary))
            {
                split++;
            }

            if (split > 0 && split < count)
            {
                var textRun = run.Slice(rightToLeft ? split : 0, rightToLeft ? count - split : split);
                var markRun = run.Slice(rightToLeft ? 0 : split, rightToLeft ? split : count - split);
                var textAdvance = AdvanceOf(textRun);
                var markAdvance = AdvanceOf(markRun);
                var text = fragment with { Run = textRun, AdvanceFixed = textAdvance, TextLength = markStart - fragment.TextStart };
                var mark = fragment with { Run = markRun, AdvanceFixed = markAdvance, TextStart = markStart, TextLength = 0 };
                if (rightToLeft)
                {
                    return [mark, text with { XFixed = Saturate((long)fragment.XFixed + markAdvance) }];
                }

                return [text, mark with { XFixed = Saturate((long)fragment.XFixed + textAdvance) }];
            }
        }

        return [fragment with { TextLength = markStart - fragment.TextStart }];
    }

    private static int AdvanceOf(GlyphRun run)
    {
        long sum = 0;
        foreach (var advance in run.AdvancesFixed)
        {
            sum += advance;
        }

        return Saturate(sum);
    }

    private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    // The clusters of a line.
    private sealed class ClusterList(int[] start, int[] end, int[] advance)
    {
        public int Count => start.Length;

        public int[] Start => start;

        public int[] End => end;

        public int[] Advance => advance;
    }

    // The clusters of the line in the order of the text: where each starts and ends (counted from the start of the paragraph), and its
    // advance. They are found from the item that holds the first character of the line, so the cost does not depend on what is before the line.
    private static ClusterList ClustersOf(ShapedParagraph paragraph, LayoutLine line)
    {
        var items = paragraph.Items;
        var end = line.TextStart + line.TextLength;
        if (items.Count == 0 || line.TextLength == 0)
        {
            return new ClusterList([], [], []);
        }

        var low = 0;
        var high = items.Count - 1;
        while (low < high)
        {
            var middle = low + ((high - low + 1) / 2);
            if (items[middle].Item.Start <= line.TextStart)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        var starts = new List<int>();
        var ends = new List<int>();
        var advances = new List<int>();
        for (var k = low; k < items.Count; k++)
        {
            var item = items[k];
            var itemEnd = item.Item.Start + item.Item.Length;
            var first = 0;
            if (k == low)
            {
                first = Array.BinarySearch(item.ClusterStarts, line.TextStart);
                if (first < 0)
                {
                    throw new ArgumentException("The line does not start where a cluster starts.", nameof(line));
                }
            }

            for (var j = first; j < item.ClusterStarts.Length; j++)
            {
                var start = item.ClusterStarts[j];
                if (start >= end)
                {
                    return new ClusterList(starts.ToArray(), ends.ToArray(), advances.ToArray());
                }

                var clusterEnd = j + 1 < item.ClusterStarts.Length ? item.ClusterStarts[j + 1] : itemEnd;
                if (clusterEnd > end)
                {
                    throw new ArgumentException("The line does not end where a cluster ends.", nameof(line));
                }

                starts.Add(start);
                ends.Add(clusterEnd);
                advances.Add(item.ClusterAdvancesFixed[j]);
            }
        }

        return new ClusterList(starts.ToArray(), ends.ToArray(), advances.ToArray());
    }

    private static bool IsMandatoryBreak(int codePoint) =>
        UnicodeProperties.GetLineBreakClass(codePoint) is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL;

    // One search for the cut of one line: the clusters, the ways of cutting (a number of clusters that are kept), and the lines that
    // they make.
    private sealed class Search
    {
        private readonly Ellipsizer _owner;
        private readonly ShapedParagraph _paragraph;
        private readonly string _text;
        private readonly LayoutLine _line;
        private readonly ClusterList _clusters;
        private readonly string _mark;
        private readonly int _maxWidth;
        private readonly TextAlign _align;
        private readonly bool _rightToLeft;
        private int _minimum;

        // The number of lines that were made: the text that is kept, shaped with the mark.
        public int Tries { get; private set; }

        public Search(Ellipsizer owner, ShapedParagraph paragraph, string text, LayoutLine line, ClusterList clusters, string mark, int maxWidth, TextAlign align)
        {
            _owner = owner;
            _paragraph = paragraph;
            _text = text;
            _line = line;
            _clusters = clusters;
            _mark = mark;
            _maxWidth = maxWidth;
            _align = align;
            _rightToLeft = (paragraph.Bidi.ParagraphLevel & 1) != 0;
        }

        // A way of cutting the line: the number of clusters that are kept, the number of code units that they are, the line that the text
        // and the mark make (aligned, with indices that count from the start of the text that was shaped), and whether it fits.
        private readonly record struct Candidate(int Clusters, int KeptLength, LayoutLine Line, bool Fits);

        public LayoutLine Run()
        {
            var count = _clusters.Count;
            _minimum = _mark.Length > 0 ? 0 : 1;

            // The estimate: the clusters that the line has room for, by the advances that they had in it.
            long sum = 0;
            var estimate = 0;
            while (estimate < count && sum + _clusters.Advance[estimate] <= _maxWidth)
            {
                sum += _clusters.Advance[estimate];
                estimate++;
            }

            if (_mark.Length == 0)
            {
                // The spaces after the last letter that fits hang, and are not counted.
                while (estimate < count && AllUnits(estimate, mandatoryBreaks: false))
                {
                    estimate++;
                }
            }

            var kept = PreviousValid(estimate);
            var best = Try(kept);
            var firstFailure = best.Fits ? int.MaxValue : kept;

            // Too wide: fewer clusters, one way of cutting at a time, and then by halves.
            var attempts = 0;
            while (!best.Fits && kept > _minimum)
            {
                attempts++;
                var step = attempts <= MaxProbes ? 1 : Math.Max(1, kept / 2);
                kept = PreviousValid(Math.Max(kept - step, _minimum));
                best = Try(kept);
                if (!best.Fits)
                {
                    firstFailure = Math.Min(firstFailure, kept);
                }
            }

            // It fits: more clusters, while they fit, at most MaxProbes ways of cutting more than the first that fits.
            for (var probes = 0; best.Fits && probes < MaxProbes; probes++)
            {
                var next = NextValid(kept);
                if (next > count || next >= firstFailure)
                {
                    break;
                }

                var candidate = Try(next);
                if (!candidate.Fits)
                {
                    break;
                }

                kept = next;
                best = candidate;
            }

            return Finish(best);
        }

        // Whether the first <kept> clusters may be the text before the mark: with a mark, they do not end in the spaces that end a line, or in
        // what takes no room or ends a paragraph. So these are never kept, wherever the estimate falls.
        private bool Valid(int kept) => _mark.Length == 0 || kept == 0 || !IsDroppedAtTheEnd(kept - 1);

        private int PreviousValid(int kept)
        {
            kept = Math.Max(kept, _minimum);
            while (kept > _minimum && !Valid(kept))
            {
                kept--;
            }

            return kept;
        }

        private int NextValid(int kept)
        {
            kept++;
            while (kept <= _clusters.Count && !Valid(kept))
            {
                kept++;
            }

            return kept;
        }

        // The spaces that end a line, and the characters that take no room, and the character that ends the paragraph, are not kept
        // before a mark.
        private bool IsDroppedAtTheEnd(int cluster) => AllUnits(cluster, mandatoryBreaks: true);

        // Whether all the characters of the cluster are of a class that hangs at the end of a line, or (if asked) are characters that end a paragraph.
        private bool AllUnits(int cluster, bool mandatoryBreaks)
        {
            var classes = _paragraph.Bidi.OriginalClasses;
            var paragraphText = _text.AsSpan(_paragraph.Start, _paragraph.Length);
            var unit = _clusters.Start[cluster];
            var end = _clusters.End[cluster];
            while (unit < end)
            {
                var codePoint = TextCharacters.CodePointAt(paragraphText, unit, out var units);
                if (!LineBuilder.IsHangingClass(classes[unit]) && !(mandatoryBreaks && IsMandatoryBreak(codePoint)))
                {
                    return false;
                }

                unit += units;
            }

            return true;
        }

        // The line that the first <kept> clusters and the mark make: the text is shaped again (it is another text than the line was), made
        // into one line, and aligned in the width.
        private Candidate Try(int kept)
        {
            Tries++;
            var keptLength = kept == 0 ? 0 : _clusters.End[kept - 1] - _line.TextStart;
            var shaped = string.Concat(_text.AsSpan(_paragraph.Start + _line.TextStart, keptLength), _mark);
            var direction = _rightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight;
            var paragraph = ShapedParagraph.Shape(shaped, 0, shaped.Length, _owner._style, direction, _owner._fonts, _owner._missing, _owner._warnings);

            // No width: the line is not wrapped (a mark of three full stops is not broken), and is aligned afterwards.
            var lines = LineBuilder.Build(paragraph, shaped, _owner._style, int.MaxValue, _align, _owner._fonts, _owner._missing, _owner._warnings);
            if (lines.Count != 1)
            {
                throw new InvalidOperationException("The text that is kept with the mark is more than one line.");
            }

            var line = LineAlignment.Align(lines[0], _maxWidth, _align, _rightToLeft);
            return new Candidate(kept, keptLength, line, line.WidthFixed <= _maxWidth);
        }

        private LayoutLine Finish(Candidate cut)
        {
            var markBytes = _mark.Length == 0 ? 0 : Encoding.UTF8.GetByteCount(_mark);
            var fragments = new List<LineFragment>(cut.Line.Fragments.Count + 1);
            foreach (var fragment in cut.Line.Fragments)
            {
                if (markBytes == 0)
                {
                    fragments.Add(fragment);
                }
                else
                {
                    fragments.AddRange(Separate(fragment, cut.KeptLength, markBytes));
                }
            }

            // The indices counted from the start of the line that was cut, which is where the text that was shaped starts, are
            // counted from the start of the paragraph.
            for (var i = 0; i < fragments.Count; i++)
            {
                fragments[i] = fragments[i] with { TextStart = fragments[i].TextStart + _line.TextStart };
            }

            return new LayoutLine(
                Array.AsReadOnly(fragments.ToArray()),
                _line.TextStart,
                cut.KeptLength,
                cut.Line.WidthFixed,
                cut.Line.TrailingWhitespaceFixed,
                false);
        }
    }
}
