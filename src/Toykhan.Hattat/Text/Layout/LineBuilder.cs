using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Text.Shaping;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// Breaks a shaped paragraph into lines, puts the parts of each line in the order in which they are seen, and aligns them. The
/// class has no state and can be used from several threads: a call works on its own data and does not change the paragraph.
/// </summary>
internal static class LineBuilder
{
    /// <summary>
    /// Rule 4: how many times a line that does not fit is given up and made again with an earlier end. A line that was cut at a
    /// place that is unsafe to break is shaped again, and may then be wider than it was measured. After this many failures the end of
    /// the line is taken from any cluster boundary (rule 3), counting back, with this many attempts again; after that the line is one
    /// cluster.
    /// </summary>
    internal const int MaxReshapeAttempts = 8;

    /// <summary>
    /// Breaks the paragraph into lines that are at most as wide as <paramref name="maxWidthFixed"/>, puts the parts of each line in
    /// the order in which they are seen, and aligns them.
    /// </summary>
    /// <remarks>
    /// <list type="number">
    /// <item><description>
    /// <b>The unit is the cluster</b> (the characters that a group of glyphs stand for). A line is made one cluster at a time, and a
    /// cluster is as wide as <see cref="ShapedItem.ClusterAdvancesFixed"/> says.
    /// </description></item>
    /// <item><description>
    /// <b>A line ends at a break opportunity</b> (UAX #14, see <see cref="LineBreaker"/>): the nearest one, counting back from the
    /// first cluster that does not fit. An opportunity that is not at the start of a cluster (inside a ligature, or between a space
    /// and the mark that goes with it) is not used. <b>Spaces that end a line hang:</b> the clusters of the bidirectional class WS
    /// at the end of a line, with the characters that take no room among them (the line separators, the zero width and
    /// the joining characters of class BN, the directional controls) and those that are not drawn whatever their class (a directional
    /// mark, the Arabic letter mark, a control character: <see cref="TextCharacters.IsInvisible"/>), are not counted in its width and
    /// stay on the line, so a line never overflows because of them (<see cref="IsHangingCluster"/> is the one rule for what hangs, and
    /// the ellipsizer uses it too). A mark that is not drawn does not make the spaces before it letters:
    /// they hang when it follows them, and it stays on their line, not on a line of its own. A tab (class S) and a no-break space are
    /// seen, and count. A cluster that takes no room never ends a line, and a mark that is not drawn is never a line of its own: it goes
    /// with the letter that follows it, even when that letter is wider than the width.
    /// </description></item>
    /// <item><description>
    /// <b>An emergency break:</b> a line with no break opportunity (or none that fits) ends at any cluster boundary, before the first
    /// cluster that does not fit. A line has at least one cluster, wider than the width or not, so every line makes progress and
    /// the work comes to an end. A width of zero, or a negative one, gives lines of one cluster.
    /// </description></item>
    /// <item><description>
    /// <b>A cut inside an item at a cluster that HarfBuzz flags as unsafe to break</b> changes the glyphs: a kerned pair, the form
    /// of an Arabic letter at the end or at the start of a word. So the part of the line that is in that item is shaped again on its
    /// own, at its end where the line ends there and at its start where the line starts there (<see cref="ShapedItem.Create"/>).
    /// What a line holds is what is shaped, so the cost of a line is that of its own length. The width is measured again; if the
    /// line is then too wide it is given up, and the line ends at the opportunity before (at most <see cref="MaxReshapeAttempts"/>
    /// attempts; then at any cluster boundary, counting back, with as many attempts; then after one cluster). Nothing is reported
    /// while this is done: the paragraph reported what is wrong with its characters.
    /// </description></item>
    /// <item><description>
    /// <b>Rules L1 and L2:</b> the levels of the spaces that end the line (and of the tabs and the spaces before them) become the
    /// level of the paragraph (<see cref="BidiResolver.ResetWhitespaceLevels"/>); so do those of what hangs, from its first space to
    /// the end of the line, also where it has a mark that is not drawn in it or at its end, which that rule takes for a letter and stops
    /// at (the spaces would then be seen beside the letters, not at the end of the line). Then the parts of the line, each of one item and
    /// one level, are put in the order in which they are seen (<see cref="BidiResolver.ReorderVisual"/>). An item that a line starts
    /// or ends inside is cut at the line (<see cref="GlyphRun.Slice"/>), and so is an item whose trailing spaces change level.
    /// </description></item>
    /// <item><description>
    /// <b>Alignment:</b> <see cref="TextAlign.Start"/> is the left edge of a left-to-right paragraph and the right edge of a
    /// right-to-left one; <see cref="TextAlign.End"/> is the other. A line is moved by what is left of the width, or by half of it,
    /// rounded down (also when it is negative: the line is wider than the width). The width <see cref="int.MaxValue"/> is no width:
    /// alignment is then made inside the line itself and nothing moves. The spaces that hang are outside the letters at the end of
    /// the line: at its right in a left-to-right paragraph, and at its left, with a position that can be negative, in a
    /// right-to-left one.
    /// </description></item>
    /// <item><description>
    /// <b>An empty paragraph</b> is one line without fragments.
    /// </description></item>
    /// </list>
    /// A mandatory break inside the paragraph ends a line, and so does the one at its end (the caller cuts the text into
    /// paragraphs at the mandatory breaks, so there is none inside). All indices count from the start of the paragraph.
    /// </remarks>
    /// <param name="paragraph">The paragraph, shaped.</param>
    /// <param name="text">The whole text that the paragraph is a part of (the paragraph is <see cref="ShapedParagraph.Length"/> code units from <see cref="ShapedParagraph.Start"/>).</param>
    /// <param name="style">The style that the paragraph was shaped with: the size and the language, for a part that is shaped again.</param>
    /// <param name="maxWidthFixed">
    /// The width in 1/64 of a point; <see cref="int.MaxValue"/> is no limit (the paragraph is not wrapped). Zero and negative numbers
    /// are allowed, and give lines of one cluster.
    /// </param>
    /// <param name="align">The alignment of the lines.</param>
    /// <param name="fonts">The matcher of the font collection. Not used: a part that is shaped again has the font of its item.</param>
    /// <param name="missing">What to do with a character that no font has. Not used: the paragraph carried it out.</param>
    /// <param name="warnings">The list of the warnings. Not written to: the paragraph wrote what there is to write.</param>
    /// <returns>The lines in the order of the text, at least one.</returns>
    /// <exception cref="ArgumentNullException">An argument that is a reference is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alignment or the behavior is not one of the defined values.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> ends before the paragraph does.</exception>
    public static List<LayoutLine> Build(
        ShapedParagraph paragraph,
        string text,
        TextStyle style,
        int maxWidthFixed,
        TextAlign align,
        FontMatcher fonts,
        MissingGlyphBehavior missing,
        List<HattatWarning> warnings) =>
        Build(paragraph, text, style, maxWidthFixed, align, fonts, missing, warnings, MaxReshapeAttempts);

    /// <summary>
    /// The same with the number of attempts that rule 4 allows (<see cref="MaxReshapeAttempts"/> for the lines of a text; fewer
    /// are for the tests, which show what a line does when it has no more).
    /// </summary>
    /// <param name="paragraph">The paragraph, shaped.</param>
    /// <param name="text">The whole text that the paragraph is a part of.</param>
    /// <param name="style">The style that the paragraph was shaped with.</param>
    /// <param name="maxWidthFixed">The width in 1/64 of a point; <see cref="int.MaxValue"/> is no limit.</param>
    /// <param name="align">The alignment of the lines.</param>
    /// <param name="fonts">The matcher of the font collection. Not used.</param>
    /// <param name="missing">What to do with a character that no font has. Not used.</param>
    /// <param name="warnings">The list of the warnings. Not written to.</param>
    /// <param name="maxReshapeAttempts">How many times a line that does not fit when it is shaped again is made again with an earlier end, before the end is taken from any cluster boundary and then after one cluster; not negative.</param>
    internal static List<LayoutLine> Build(
        ShapedParagraph paragraph,
        string text,
        TextStyle style,
        int maxWidthFixed,
        TextAlign align,
        FontMatcher fonts,
        MissingGlyphBehavior missing,
        List<HattatWarning> warnings,
        int maxReshapeAttempts)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(warnings);
        ArgumentOutOfRangeException.ThrowIfNegative(maxReshapeAttempts);
        if (align is not (TextAlign.Start or TextAlign.End or TextAlign.Left or TextAlign.Right or TextAlign.Center))
        {
            throw new ArgumentOutOfRangeException(nameof(align), align, "The alignment is not one of the defined values.");
        }

        if (missing is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(missing), missing, "The behavior is not one of the defined values.");
        }

        if (paragraph.Start > text.Length || paragraph.Length > text.Length - paragraph.Start)
        {
            throw new ArgumentException("The text ends before the paragraph does: it is not the text that the paragraph was made from.", nameof(text));
        }

        return new Worker(paragraph, text, style, maxWidthFixed, align, maxReshapeAttempts).BuildAll();
    }

    /// <summary>
    /// Whether the characters from <paramref name="start"/> to <paramref name="end"/> of a paragraph (a cluster) hang when they end a
    /// line. A cluster hangs when each of its characters is of a bidirectional class that hangs (white space WS, and the characters that
    /// take no room: the line and paragraph separators B, the zero width characters of the class BN, the embeddings, overrides and
    /// isolates and what ends them), or is not drawn whatever its class (a directional mark, the Arabic letter mark, a control character:
    /// <see cref="TextCharacters.IsInvisible"/>).
    /// </summary>
    /// <remarks>
    /// This is the one rule for what hangs. The line builder asks it for what is not counted in the width of a line and stays on it, and
    /// the ellipsizer for what it does not keep before the ellipsis: the characters that a wrapped line lets hang at its end.
    /// </remarks>
    /// <param name="paragraphText">The text of the paragraph.</param>
    /// <param name="classes">The original bidirectional class of each code unit of the paragraph (<see cref="BidiParagraph.OriginalClasses"/>).</param>
    /// <param name="start">The index of the first code unit of the cluster, counted from the start of the paragraph.</param>
    /// <param name="end">The index after the last code unit of the cluster.</param>
    internal static bool IsHangingCluster(ReadOnlySpan<char> paragraphText, ReadOnlySpan<BidiClass> classes, int start, int end)
    {
        var unit = start;
        while (unit < end)
        {
            var codePoint = TextCharacters.CodePointAt(paragraphText, unit, out var units);
            if (!IsHangingClass(classes[unit]) && !TextCharacters.IsInvisible(codePoint))
            {
                return false;
            }

            unit += units;
        }

        return true;
    }

    // Whether a character of this bidirectional class hangs when it ends a line: white space (WS), and the characters that take no room.
    private static bool IsHangingClass(BidiClass bidiClass) =>
        bidiClass is BidiClass.WS or BidiClass.B or BidiClass.BN or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO
            or BidiClass.RLO or BidiClass.PDF or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI;

    // A cluster of the line that is being made: the item (its number in the paragraph) and the cluster in it.
    private readonly record struct Entry(int Item, int Cluster);

    // The part of a line that is in one item: the clusters [First, End) of the item, and the entries [EntryStart, EntryEnd) of the
    // line that they are. A part that was shaped again (Reshaped) has an item of its own, made for the line, that holds only that
    // part (First is then 0 and End the number of its clusters); the entries are then not used.
    private readonly record struct Seg(int ItemIndex, ShapedItem Item, int First, int End, int EntryStart, int EntryEnd, bool Reshaped);

    // A line as it can end at one place: its parts and its measures (the width is that of the letters, without the spaces that hang;
    // Trailing is the width of those). ResetFrom is where the levels of what hangs are reset, counted from the start of the paragraph: the
    // start of its first space, or the end of the line when it has none. Fits is whether the width allows the line.
    private sealed record Fit(List<Seg> Segs, int Count, long Width, long Trailing, int ResetFrom, bool Fits);

    // The clusters [First, End) of the part number Seg of a line, which have one direction level.
    private readonly record struct LevelRun(int Seg, int First, int End, sbyte Level);

    private sealed class Worker
    {
        private readonly ShapedParagraph _paragraph;
        private readonly string _text;
        private readonly TextStyle _style;
        private readonly ShapedItem[] _items;
        private readonly BidiParagraph _bidi;
        private readonly BreakOpportunity[] _breaks;
        private readonly bool _rightToLeft;
        private readonly bool _unlimited;
        private readonly int _widthFixed;
        private readonly long _max;
        private readonly TextAlign _edge; // Left, Right or Center
        private readonly int _maxReshapeAttempts;

        // The clusters of the line that is being made (the first _count entries), and for each of them, and for the end, the sum of the
        // advances of the clusters before it. The same arrays are used for one line after another.
        private Entry[] _entries = new Entry[64];
        private long[] _before = new long[65];
        private int _count;

        public Worker(ShapedParagraph paragraph, string text, TextStyle style, int maxWidthFixed, TextAlign align, int maxReshapeAttempts)
        {
            _maxReshapeAttempts = maxReshapeAttempts;
            _paragraph = paragraph;
            _text = text;
            _style = style;
            _items = paragraph.Items.ToArray();
            _bidi = paragraph.Bidi;
            _rightToLeft = (_bidi.ParagraphLevel & 1) != 0;
            _unlimited = maxWidthFixed == int.MaxValue;
            _widthFixed = maxWidthFixed;
            _max = _unlimited ? long.MaxValue : maxWidthFixed;
            _edge = align switch
            {
                TextAlign.Start => _rightToLeft ? TextAlign.Right : TextAlign.Left,
                TextAlign.End => _rightToLeft ? TextAlign.Left : TextAlign.Right,
                _ => align,
            };

            _breaks = new BreakOpportunity[paragraph.Length + 1];
            LineBreaker.FindBreaks(text.AsSpan(paragraph.Start, paragraph.Length), _breaks);
        }

        public List<LayoutLine> BuildAll()
        {
            var lines = new List<LayoutLine>();
            if (_items.Length == 0)
            {
                // An empty paragraph (or one with nothing that is shaped): a line that has nothing in it. Its height is that of
                // the font, which is in the paragraph.
                lines.Add(new LayoutLine(Array.AsReadOnly(Array.Empty<LineFragment>()), 0, _paragraph.Length, 0, 0, true));
                return lines;
            }

            var item = 0;
            var cluster = 0;
            while (item < _items.Length)
            {
                lines.Add(NextLine(ref item, ref cluster));
            }

            return lines;
        }

        // ---- the clusters of a line ------------------------------------------------------------------------------

        // Makes the line that starts at the cluster (nextItem, nextCluster), and sets the cluster that the next line starts at.
        private LayoutLine NextLine(ref int nextItem, ref int nextCluster)
        {
            var k = nextItem;
            var j = nextCluster;
            _count = 0;
            _before[0] = 0;
            var forced = false; // the line ends here because it has to (the end of the paragraph, a mandatory break)
            var firstDrawn = 0; // the number of clusters up to and with the first that takes room or is drawn (0 while there is none)
            while (true)
            {
                if (k >= _items.Length)
                {
                    forced = true;
                    break;
                }

                var item = _items[k];
                if (_count > 0 && _breaks[item.ClusterStarts[j]] == BreakOpportunity.Mandatory)
                {
                    forced = true;
                    break;
                }

                // The first cluster of a line is in it, whatever its width; and so is the first that takes room or is drawn, if the clusters
                // before it take none and are not drawn (a mark that is not drawn would otherwise be a line of its own, and the letter
                // after it, which does not fit, the next). After that, a cluster that takes room and does not fit ends the line, unless
                // it is one of the spaces that hang at the end of a line, which never make a line too wide.
                var advance = item.ClusterAdvancesFixed[j];
                if (firstDrawn > 0 && advance > 0 && _before[_count] + advance > _max && !IsHangable(item, j))
                {
                    break;
                }

                Push(k, j, advance);
                if (firstDrawn == 0 && (advance > 0 || !IsHangable(item, j)))
                {
                    firstDrawn = _count;
                }

                if (++j == item.ClusterStarts.Length)
                {
                    k++;
                    j = 0;
                }
            }

            var fit = Choose(k, j, forced, firstDrawn > 0 ? firstDrawn : _count);
            if (fit.Count < _count)
            {
                nextItem = _entries[fit.Count].Item;
                nextCluster = _entries[fit.Count].Cluster;
            }
            else
            {
                nextItem = k;
                nextCluster = j;
            }

            return MakeLine(fit, forced && fit.Count == _count);
        }

        private void Push(int item, int cluster, int advance)
        {
            if (_count == _entries.Length)
            {
                Array.Resize(ref _entries, _count * 2);
                Array.Resize(ref _before, (_count * 2) + 1);
            }

            _entries[_count] = new Entry(item, cluster);
            _before[_count + 1] = _before[_count] + advance;
            _count++;
        }

        // Where the line ends, from the clusters that were tried (the first _count entries). The cluster after them is (afterItem,
        // afterCluster): the one that did not fit, or the one after a mandatory break; there is none at the end of the paragraph.
        // forced is true when the line has to end after the clusters that were tried. The line has at least minEnd clusters: those up to
        // and with the first that takes room or is drawn, or all of them when there is none. What comes before that cluster takes no room
        // and draws nothing, so a break after it cannot make what follows fit: it would only leave a line that has nothing in it.
        private Fit Choose(int afterItem, int afterCluster, bool forced, int minEnd)
        {
            var count = _count;

            // Rule 2: the nearest break opportunity, counting back.
            var attempts = 0;
            List<int>? tried = null;
            for (var end = count; end >= minEnd && attempts < _maxReshapeAttempts; end--)
            {
                if (!IsOpportunity(end, afterItem, afterCluster, forced))
                {
                    continue;
                }

                var fit = Evaluate(end, afterItem, afterCluster, force: false);
                if (fit.Fits)
                {
                    return fit;
                }

                (tried ??= []).Add(end);
                attempts++;
            }

            // Rule 3: any cluster boundary, counting back.
            attempts = 0;
            for (var end = count; end >= minEnd && attempts < _maxReshapeAttempts; end--)
            {
                if (tried is not null && tried.Contains(end))
                {
                    continue;
                }

                var fit = Evaluate(end, afterItem, afterCluster, force: false);
                if (fit.Fits)
                {
                    return fit;
                }

                attempts++;
            }

            // The line that has the one cluster that takes room or is drawn (and the clusters before it), which is there whatever its width.
            return Evaluate(minEnd, afterItem, afterCluster, force: true);
        }

        private bool IsOpportunity(int end, int afterItem, int afterCluster, bool forced)
        {
            if (end == _count)
            {
                return forced || _breaks[_items[afterItem].ClusterStarts[afterCluster]] == BreakOpportunity.Allowed;
            }

            var entry = _entries[end];
            return _breaks[_items[entry.Item].ClusterStarts[entry.Cluster]] == BreakOpportunity.Allowed;
        }

        // The line made of the first count entries: its parts (shaped again where that is needed), its width, the width of the spaces
        // that hang at its end, and whether it fits. A line that is forced fits whatever its width.
        private Fit Evaluate(int count, int afterItem, int afterCluster, bool force)
        {
            var segs = Compose(count);
            var first = segs[0];
            var last = segs[^1];

            // Where the line starts or ends inside an item at a cluster that HarfBuzz flags as unsafe to break.
            var startsUnsafe = first.First > 0 && first.Item.UnsafeToBreak[first.First];
            int nextItem;
            int nextCluster;
            if (count < _count)
            {
                nextItem = _entries[count].Item;
                nextCluster = _entries[count].Cluster;
            }
            else
            {
                nextItem = afterItem;
                nextCluster = afterCluster;
            }

            var endsUnsafe = nextItem == last.ItemIndex && _items[nextItem].UnsafeToBreak[nextCluster];
            if (segs.Count == 1)
            {
                if (startsUnsafe || endsUnsafe)
                {
                    segs[0] = Reshape(first);
                }
            }
            else
            {
                if (startsUnsafe)
                {
                    segs[0] = Reshape(first);
                }

                if (endsUnsafe)
                {
                    segs[^1] = Reshape(last);
                }
            }

            long total = 0;
            foreach (var seg in segs)
            {
                total += seg.Reshaped ? Advance(seg) : _before[seg.EntryEnd] - _before[seg.EntryStart];
            }

            var (trailing, resetFrom) = Hang(segs);
            var width = total - trailing;
            var fits = force || width <= _max || InkClusters(segs) <= 1;
            return new Fit(segs, count, width, trailing, resetFrom, fits);
        }

        // The parts of the first count entries, one for each item that they are of.
        private List<Seg> Compose(int count)
        {
            var segs = new List<Seg>(4);
            var x = 0;
            while (x < count)
            {
                var item = _entries[x].Item;
                var y = x + 1;
                while (y < count && _entries[y].Item == item)
                {
                    y++;
                }

                segs.Add(new Seg(item, _items[item], _entries[x].Cluster, _entries[y - 1].Cluster + 1, x, y, false));
                x = y;
            }

            return segs;
        }

        // The part of a line that is in an item, shaped on its own: it becomes an item that holds the text of the part and no more.
        private Seg Reshape(Seg seg)
        {
            var original = seg.Item;
            var from = original.ClusterStarts[seg.First];
            var to = EndOf(original, seg.End - 1);
            var part = new TextItem(from, to - from, original.Item.Level, original.Item.Script, original.Item.Face);
            var shaped = ShapedItem.Create(part, _text.AsSpan(_paragraph.Start, _paragraph.Length), original.Run.Face, _style);
            return new Seg(seg.ItemIndex, shaped, 0, shaped.ClusterStarts.Length, seg.EntryStart, seg.EntryEnd, true);
        }

        private static long Advance(Seg seg)
        {
            long sum = 0;
            for (var cluster = seg.First; cluster < seg.End; cluster++)
            {
                sum += seg.Item.ClusterAdvancesFixed[cluster];
            }

            return sum;
        }

        // What hangs at the end of the line: the clusters from its end back to the first that is not one that hangs. The width is the sum of
        // their advances (a mark that is not drawn has none, and does not end the run of spaces: it is no letter of the line), and ResetFrom is
        // the start of the first of them that takes room, a space, or the end of the line if none does.
        private (long Width, int ResetFrom) Hang(List<Seg> segs)
        {
            long sum = 0;
            var last = segs[^1];
            var resetFrom = EndOf(last.Item, last.End - 1);
            for (var s = segs.Count - 1; s >= 0; s--)
            {
                var seg = segs[s];
                for (var cluster = seg.End - 1; cluster >= seg.First; cluster--)
                {
                    if (!IsHangable(seg.Item, cluster))
                    {
                        return (sum, resetFrom);
                    }

                    var advance = seg.Item.ClusterAdvancesFixed[cluster];
                    if (advance > 0)
                    {
                        resetFrom = seg.Item.ClusterStarts[cluster];
                    }

                    sum += advance;
                }
            }

            return (sum, resetFrom);
        }

        // The number of clusters of the line that take room and are not spaces that hang (a cluster that takes no room is never one),
        // but at most two: all that is asked is whether there is more than one. A line of one such cluster, and what takes no room, is
        // as wide as the cluster is: it could not be made narrower.
        private int InkClusters(List<Seg> segs)
        {
            var count = 0;
            foreach (var seg in segs)
            {
                for (var cluster = seg.First; cluster < seg.End; cluster++)
                {
                    if (seg.Item.ClusterAdvancesFixed[cluster] > 0 && !IsHangable(seg.Item, cluster) && ++count == 2)
                    {
                        return count;
                    }
                }
            }

            return count;
        }

        // A cluster that hangs when it is at the end of a line: all its characters are of the class WS, or take no room (the line and
        // paragraph separators, the zero width characters of the class BN, the directional controls), or are not drawn whatever their class
        // (a directional mark, the Arabic letter mark, a control character: their class is L, R, AL or S, and they take no room all the same).
        private bool IsHangable(ShapedItem item, int cluster) =>
            IsHangingCluster(_text.AsSpan(_paragraph.Start, _paragraph.Length), _bidi.OriginalClasses, item.ClusterStarts[cluster], EndOf(item, cluster));

        // The end of a cluster of an item: the start of the next cluster, or the end of the item.
        private static int EndOf(ShapedItem item, int cluster) =>
            cluster + 1 < item.ClusterStarts.Length ? item.ClusterStarts[cluster + 1] : item.Item.Start + item.Item.Length;

        // ---- the parts of a line in the order in which they are seen --------------------------------------------------

        // The line that has the parts of the fit: rules L1 and L2, the alignment, and a fragment for each part.
        private LayoutLine MakeLine(Fit fit, bool endsWithMandatoryBreak)
        {
            var segs = fit.Segs;
            var firstSeg = segs[0];
            var lastSeg = segs[^1];
            var lineStart = firstSeg.Item.ClusterStarts[firstSeg.First];
            var length = EndOf(lastSeg.Item, lastSeg.End - 1) - lineStart;

            // Rule L1: the levels of the spaces at the end of the line (and of the tabs, and the spaces before them) are the level of the
            // paragraph. A cluster has the level of its first code unit.
            var levels = _bidi.Levels.Slice(lineStart, length).ToArray();
            BidiResolver.ResetWhitespaceLevels(_bidi.OriginalClasses.Slice(lineStart, length), _bidi.ParagraphLevel, 0, length, levels);

            // What hangs is at the end of the line in the direction of the paragraph. A mark that is not drawn, in it or after it, is a letter
            // for that rule (its class is L, R or AL): it stops there, and the spaces before it keep the level that they have between two
            // letters of one direction, which may not be the direction of the paragraph, and would put them beside the letters. So the
            // levels from the first of the spaces that hang to the end of the line are those of the paragraph.
            for (var unit = fit.ResetFrom - lineStart; unit < length; unit++)
            {
                levels[unit] = (sbyte)_bidi.ParagraphLevel;
            }

            // The parts of a line that are of one item and have one level: a part of an item is split where the level changes.
            var runs = new List<LevelRun>(segs.Count + 2);
            for (var s = 0; s < segs.Count; s++)
            {
                var seg = segs[s];
                var runStart = seg.First;
                var runLevel = levels[seg.Item.ClusterStarts[seg.First] - lineStart];
                for (var cluster = seg.First + 1; cluster < seg.End; cluster++)
                {
                    var level = levels[seg.Item.ClusterStarts[cluster] - lineStart];
                    if (level != runLevel)
                    {
                        runs.Add(new LevelRun(s, runStart, cluster, runLevel));
                        runStart = cluster;
                        runLevel = level;
                    }
                }

                runs.Add(new LevelRun(s, runStart, seg.End, runLevel));
            }

            // Rule L2 for the parts: each is a run of one level, so the order of the parts is the order that the characters get from the
            // rule, and the glyphs of a part are already in the order of its direction.
            var runLevels = new sbyte[runs.Count];
            for (var i = 0; i < runLevels.Length; i++)
            {
                runLevels[i] = runs[i].Level;
            }

            var order = new int[runs.Count];
            BidiResolver.ReorderVisual(runLevels, order);

            // The letters of the line are aligned. The spaces that hang are outside them, at the end of the line: so the first fragment
            // starts before the letters in a right-to-left paragraph, and may start before the left edge.
            long inkLeft = 0;
            if (!_unlimited)
            {
                var free = _widthFixed - fit.Width;
                inkLeft = _edge switch
                {
                    TextAlign.Right => free,
                    TextAlign.Center => free >> 1,
                    _ => 0,
                };
            }

            var x = inkLeft - (_rightToLeft ? fit.Trailing : 0);
            var fragments = new LineFragment[runs.Count];
            for (var v = 0; v < order.Length; v++)
            {
                var run = runs[order[v]];
                var fragment = MakeFragment(segs[run.Seg].Item, run, Saturate(x));
                fragments[v] = fragment;
                x += fragment.AdvanceFixed;
            }

            return new LayoutLine(Array.AsReadOnly(fragments), lineStart, length, Saturate(fit.Width), Saturate(fit.Trailing), endsWithMandatoryBreak);
        }

        private static LineFragment MakeFragment(ShapedItem item, LevelRun run, int x)
        {
            var (firstGlyph, glyphCount) = item.GlyphRange(run.First, run.End - run.First);
            var glyphs = firstGlyph == 0 && glyphCount == item.Run.GlyphIds.Length ? item.Run : item.Run.Slice(firstGlyph, glyphCount);
            long advance = 0;
            for (var cluster = run.First; cluster < run.End; cluster++)
            {
                advance += item.ClusterAdvancesFixed[cluster];
            }

            var start = item.ClusterStarts[run.First];
            return new LineFragment(glyphs, x, Saturate(advance), start, EndOf(item, run.End - 1) - start, run.Level);
        }

        private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }
}
