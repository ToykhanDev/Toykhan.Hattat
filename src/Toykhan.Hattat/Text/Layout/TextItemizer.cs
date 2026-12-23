using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.Scripts;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// A part of a paragraph that is shaped as one: <paramref name="Length"/> UTF-16 code units from <paramref name="Start"/>
/// (counted from the start of the paragraph) that have one direction level, one script and one font.
/// </summary>
/// <param name="Start">The index of the first code unit of the item.</param>
/// <param name="Length">The number of code units of the item; always positive.</param>
/// <param name="Level">The bidirectional level of every character of the item; odd is right to left.</param>
/// <param name="Script">
/// The script that the shaper is told to use. It is never Common or Inherited unless the text has no character of a script of its
/// own, and then it is Common.
/// </param>
/// <param name="Face">
/// The font of the item. <see langword="null"/> when no font has a glyph for it: it is made of characters that are missing, or of
/// invisible ones only. Such an item is shaped with the font that the style asks for (its glyph 0 stands for each missing character).
/// </param>
internal readonly record struct TextItem(int Start, int Length, sbyte Level, UnicodeScript Script, FontFace? Face);

/// <summary>
/// Divides a paragraph into items, the parts that are shaped one at a time: a new item starts where the direction level
/// changes, where the script changes, or where the font that a character needs is another than the one before it. The class
/// has no state and can be used from several threads.
/// </summary>
internal static class TextItemizer
{
    /// <summary>
    /// Divides the text of one paragraph (it has no mandatory break inside, but may end with one) into items, in the order of the
    /// text, with no gap between them and none of them empty, and reports what is wrong with the fonts of the style: that its family
    /// is not registered, and, for each font that is the font of an item, that it is not the weight and slant asked for and that it is
    /// a variable font (see <see cref="FaceChain"/>). An empty text has no items.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Boundaries.</b> A level change (<paramref name="bidi"/>), the end of a script run (<see cref="ScriptItemizer"/>), and a
    /// change of font. A part that has only characters of the scripts Common and Inherited (spaces, digits, marks that have
    /// lost their base) that a boundary of the level cuts off from the script run that it is in is not an item of its own: it joins
    /// the part that follows it if that has the same level, so a space at the end of an Arabic word that has the level of the Latin
    /// text after it is part of that Latin item. If nothing follows it, or what follows has another level, it is an item of its own,
    /// with the script of the run that it is in.
    /// </para>
    /// <para>
    /// <b>Fonts.</b> The font is chosen for a character with the marks that follow it (a cluster: General_Category Mn, Mc and Me,
    /// that need a glyph): the first font of the chain (the family that was asked for, then the fallback chain, see
    /// <see cref="FaceChain.ResolveCluster"/>) that has a glyph for all of it; a cluster moves on to the next font as a whole. A
    /// character that belongs to no script (a space, a digit, a punctuation mark) goes first to the font of the character before it,
    /// if that has a glyph for it, within one run of one level and script; one that starts such a run is looked up in the order of the
    /// chain (so the digits of a number inside Arabic text are drawn in the family that was asked for if it
    /// has digits, and not in the font of the Arabic words around them). A character that is invisible (see <see cref="TextCharacters"/>)
    /// goes with the character before it, or if it starts the run with the first character that is drawn, whatever the font; a
    /// character that no font has has no font: an item of its own whose font is <see langword="null"/>.
    /// </para>
    /// <para>
    /// The fonts are asked once for each different character of the text (see <see cref="FaceChain"/>).
    /// </para>
    /// </remarks>
    /// <param name="text">The text of the paragraph.</param>
    /// <param name="bidi">The bidirectional analysis of the same text.</param>
    /// <param name="style">The family, the weight and the slant that choose the fonts.</param>
    /// <param name="fonts">The matcher of the font collection.</param>
    /// <param name="warnings">The list that receives the warnings about the fonts.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="bidi"/> is not the analysis of a text of this length.</exception>
    /// <exception cref="HattatFontException">The family is not registered and there is no fallback chain.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The weight is outside 1..1000.</exception>
    public static List<TextItem> Itemize(ReadOnlySpan<char> text, BidiParagraph bidi, TextStyle style, FontMatcher fonts, List<HattatWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(bidi);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(warnings);
        return Itemize(text, bidi, FaceChain.Create(fonts, style, warnings));
    }

    /// <summary>The same with a chain of fonts that is made already: the one that the caller goes on to use for the text.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="bidi"/> is not the analysis of a text of this length.</exception>
    public static List<TextItem> Itemize(ReadOnlySpan<char> text, BidiParagraph bidi, FaceChain chain)
    {
        ArgumentNullException.ThrowIfNull(bidi);
        ArgumentNullException.ThrowIfNull(chain);
        if (bidi.Levels.Length != text.Length)
        {
            throw new ArgumentException($"The bidirectional analysis is of a text of {bidi.Levels.Length} code units and the text has {text.Length}.", nameof(bidi));
        }

        var items = new List<TextItem>();
        if (text.Length == 0)
        {
            return items;
        }

        var runs = new List<ScriptRun>();
        ScriptItemizer.Itemize(text, runs);
        foreach (var segment in Segments(text, bidi.Levels, runs))
        {
            ItemizeSegment(text, segment, chain, items);
        }

        return items;
    }

    // A stretch of the text of one level and one script run, which is not divided further by anything but the font.
    private readonly record struct Segment(int Start, int End, sbyte Level, UnicodeScript Script, bool OnlyWeak);

    // The segments: the script runs, cut where the level changes; then each one that has only weak characters is joined to the one
    // after it if the level is the same. The merge goes from the end of the text so that a chain of such parts is one.
    private static List<Segment> Segments(ReadOnlySpan<char> text, ReadOnlySpan<sbyte> levels, List<ScriptRun> runs)
    {
        var raw = new List<Segment>(runs.Count + 2);
        foreach (var run in runs)
        {
            var end = run.Start + run.Length;
            var start = run.Start;
            for (var index = run.Start + 1; index < end; index++)
            {
                if (levels[index] != levels[index - 1])
                {
                    raw.Add(MakeSegment(text, start, index, levels[start], run.Script));
                    start = index;
                }
            }

            raw.Add(MakeSegment(text, start, end, levels[start], run.Script));
        }

        var backwards = new List<Segment>(raw.Count);
        for (var i = raw.Count - 1; i >= 0; i--)
        {
            var segment = raw[i];
            if (segment.OnlyWeak && backwards.Count > 0 && backwards[^1].Level == segment.Level)
            {
                backwards[^1] = backwards[^1] with { Start = segment.Start };
            }
            else
            {
                backwards.Add(segment);
            }
        }

        backwards.Reverse();
        return backwards;
    }

    private static Segment MakeSegment(ReadOnlySpan<char> text, int start, int end, sbyte level, UnicodeScript script)
    {
        var onlyWeak = true;
        var index = start;
        while (index < end && onlyWeak)
        {
            onlyWeak = IsWeak(TextCharacters.CodePointAt(text, index, out var units));
            index += units;
        }

        return new Segment(start, end, level, script, onlyWeak);
    }

    // The script of a character is Common or Inherited: it takes the script of what is around it. An unpaired surrogate has none
    // either (as in ScriptItemizer).
    private static bool IsWeak(int codePoint) =>
        codePoint is >= 0xD800 and <= 0xDFFF || UnicodeProperties.GetScript(codePoint) is UnicodeScript.Common or UnicodeScript.Inherited;

    private static void ItemizeSegment(ReadOnlySpan<char> text, Segment segment, FaceChain chain, List<TextItem> items)
    {
        var itemStart = segment.Start;
        var itemFace = FaceChain.None;
        var itemHasFace = false; // false until a character that is drawn has been met: the invisible ones before it wait for its font
        var previous = FaceChain.None; // the font of the character before, in this segment; None for none or for a missing one
        var index = segment.Start;
        while (index < segment.End)
        {
            var clusterStart = index;
            var codePoint = TextCharacters.CodePointAt(text, index, out var units);
            index += units;
            if (TextCharacters.IsInvisible(codePoint))
            {
                continue;
            }

            // The marks that follow it go with it.
            while (index < segment.End)
            {
                var mark = TextCharacters.CodePointAt(text, index, out var markUnits);
                if (!TextCharacters.IsMark(mark))
                {
                    break;
                }

                index += markUnits;
            }

            var face = chain.ResolveCluster(text[clusterStart..index], previous, IsWeak(codePoint));
            if (!itemHasFace)
            {
                itemFace = face;
                itemHasFace = true;
            }
            else if (face != itemFace)
            {
                items.Add(MakeItem(itemStart, clusterStart, segment, itemFace, chain));
                itemStart = clusterStart;
                itemFace = face;
            }

            previous = face;
        }

        items.Add(MakeItem(itemStart, segment.End, segment, itemHasFace ? itemFace : FaceChain.None, chain));
    }

    private static TextItem MakeItem(int start, int end, Segment segment, int face, FaceChain chain)
    {
        // The font of an item draws its text: this is where a font is used, and reported if it is a substitute or a variable font. An
        // item that has no font (no font has its characters, or they are not drawn) uses none.
        if (face != FaceChain.None)
        {
            chain.ReportUse(face);
        }

        return new TextItem(start, end - start, segment.Level, segment.Script, face == FaceChain.None ? null : chain[face]);
    }
}
