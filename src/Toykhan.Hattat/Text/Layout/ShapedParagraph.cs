using System.Collections.ObjectModel;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// A paragraph of text after the first half of layout: analyzed for direction, divided into items by level, script and font, and
/// each item shaped, with the vertical metrics of the fonts it uses. Breaking it into lines comes after this step.
/// Indices count UTF-16 code units from the start of the paragraph, which is <see cref="Start"/> in the text it
/// was made from. The object does not change after it has been made and can be used from several threads.
/// </summary>
internal sealed class ShapedParagraph
{
    // A font without usable vertical metrics (none in the tables, or all zero) gets these, in thousandths of the size: the
    // ascent and descent that most Latin fonts have within a few percent, and no line gap.
    private const int DefaultAscentPerMille = 800;
    private const int DefaultDescentPerMille = 200;

    private ShapedParagraph(int start, int length, BidiParagraph bidi, ReadOnlyCollection<ShapedItem> items, int ascent, int descent, int lineGap)
    {
        Start = start;
        Length = length;
        Bidi = bidi;
        Items = items;
        AscentFixed = ascent;
        DescentFixed = descent;
        LineGapFixed = lineGap;
    }

    /// <summary>The index in the text of the first character of the paragraph.</summary>
    public int Start { get; }

    /// <summary>The number of code units of the paragraph.</summary>
    public int Length { get; }

    /// <summary>The bidirectional analysis of the paragraph: the paragraph level and the level of each code unit.</summary>
    public BidiParagraph Bidi { get; }

    /// <summary>The items in the order of the text (the logical order); each is shaped. An empty paragraph has none.</summary>
    public IReadOnlyList<ShapedItem> Items { get; }

    /// <summary>The distance in 1/64 of a point from the baseline to the top of the line: the largest of the ascents of the fonts that the paragraph uses.</summary>
    public int AscentFixed { get; }

    /// <summary>The distance in 1/64 of a point from the baseline to the bottom of the line (positive downwards): the largest of the descents of the fonts that the paragraph uses.</summary>
    public int DescentFixed { get; }

    /// <summary>The extra space that the fonts ask for between lines in 1/64 of a point: the largest of the line gaps of the fonts that the paragraph uses.</summary>
    public int LineGapFixed { get; }

    /// <summary>
    /// Shapes the paragraph <paramref name="length"/> code units long that starts at <paramref name="start"/> in
    /// <paramref name="text"/>: its direction is analyzed, it is divided into items (see <see cref="TextItemizer"/>), and each is
    /// shaped (see <see cref="ShapedItem"/>). The paragraph may end with the character that ends it (a line feed, say), which has
    /// no width, and has no break inside.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Characters that are not drawn:</b> control characters and the format characters that the shaper hides take no room and
    /// draw nothing, and are never reported; the tab is shaped as a space (the text itself is not changed). An unpaired surrogate is
    /// shaped as the replacement character and reported as a character that is missing.
    /// </para>
    /// <para>
    /// <b>Characters that are missing</b> (no font of the family and of the fallback chain has a glyph for them, or the font that has
    /// the character lacks a mark that goes with it): <see cref="MissingGlyphBehavior.ThrowException"/> throws a
    /// <see cref="HattatFontException"/> that names the first of them as U+XXXX; the other two draw the glyph 0 of the font that was
    /// asked for (a mark that the fallback font of its letter lacks has that of the fallback font), and
    /// <see cref="MissingGlyphBehavior.WarnAndUsePlaceholder"/> adds one <see cref="HattatWarningKind.MissingGlyph"/>
    /// warning for each different code point of the paragraph. A paragraph that is a part of a longer text makes its own warnings:
    /// the caller removes the repeated ones (they are equal records).
    /// </para>
    /// <para>
    /// <b>Fonts:</b> a family that is not registered is reported and the first of the fallback chain is used
    /// (<see cref="HattatWarningKind.FontFamilyNotFound"/>). A weight or slant that a font has no face of
    /// (<see cref="HattatWarningKind.FontWeightSubstituted"/>) and a variable font
    /// (<see cref="HattatWarningKind.VariableFontDefaultInstance"/>) are reported once for each font that draws some of the text, and
    /// each message names the font: a font of the fallback chain that is a substitute too is reported on its own. A font that draws
    /// none of the text is not reported, which is the font that the style asks for when a font after it has every character; nor is
    /// any font when nothing is drawn, or when the only characters are ones that no font has (their placeholder is reported as
    /// missing). The paragraph has the vertical metrics of the fonts that it uses, the largest of each; a paragraph that uses none (an
    /// empty one, or one of invisible characters) has those of the font that the style asks for.
    /// </para>
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first code unit of the paragraph.</param>
    /// <param name="length">The number of code units of the paragraph.</param>
    /// <param name="style">The font and the language; only the family, the weight, the slant, the size and the language count here.</param>
    /// <param name="direction">The direction of the paragraph, or <see cref="TextDirection.Auto"/> to take it from the text.</param>
    /// <param name="fonts">The matcher of the font collection.</param>
    /// <param name="missing">What to do with a character that no font has.</param>
    /// <param name="warnings">The list that receives the warnings.</param>
    /// <exception cref="ArgumentNullException">An argument that is a reference is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The range is not in the text, the direction or the behavior is not one of the defined values, the size is not greater than 0
    /// and at most 10,000 or the weight is outside 1..1000.
    /// </exception>
    /// <exception cref="HattatFontException">
    /// A character is missing and the behavior is <see cref="MissingGlyphBehavior.ThrowException"/>, or the family is not registered
    /// and there is no fallback chain.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public static ShapedParagraph Shape(
        string text,
        int start,
        int length,
        TextStyle style,
        TextDirection direction,
        FontMatcher fonts,
        MissingGlyphBehavior missing,
        List<HattatWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(warnings);
        if ((uint)start > (uint)text.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), start, "The paragraph does not start in the text.");
        }

        if (length < 0 || length > text.Length - start)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "The paragraph does not end in the text.");
        }

        if (direction is not (TextDirection.Auto or TextDirection.LeftToRight or TextDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "The direction is not one of the defined values.");
        }

        if (missing is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(missing), missing, "The behavior is not one of the defined values.");
        }

        var size = ShapedItem.SizeOf(style);
        var paragraph = text.AsSpan(start, length);
        var bidi = BidiParagraph.Analyze(paragraph, direction);
        var chain = FaceChain.Create(fonts, style, warnings);
        var textItems = TextItemizer.Itemize(paragraph, bidi, chain);
        ReportMissingCharacters(paragraph, textItems, chain, missing, warnings);

        var shapedItems = new List<ShapedItem>(textItems.Count);
        var used = new HashSet<int>();
        foreach (var item in textItems)
        {
            used.Add(item.Face is null ? 0 : chain.IndexOf(item.Face));
            shapedItems.Add(ShapedItem.Create(item, paragraph, item.Face ?? chain.Primary, style));
        }

        if (used.Count == 0)
        {
            used.Add(0); // nothing is drawn: the line is as high as the font that the style asks for
        }

        int ascent = 0, descent = 0, lineGap = 0;
        foreach (var faceIndex in used)
        {
            var (faceAscent, faceDescent, faceLineGap) = VerticalMetrics(chain[faceIndex], size);
            ascent = Math.Max(ascent, faceAscent);
            descent = Math.Max(descent, faceDescent);
            lineGap = Math.Max(lineGap, faceLineGap);
        }

        return new ShapedParagraph(start, length, bidi, new ReadOnlyCollection<ShapedItem>(shapedItems), ascent, descent, lineGap);
    }

    // The characters that are drawn and that the font of their item has no glyph for, in the order of the text. For each the
    // behavior is carried out: the first throws, or each different one is reported once.
    private static void ReportMissingCharacters(ReadOnlySpan<char> text, List<TextItem> items, FaceChain chain, MissingGlyphBehavior behavior, List<HattatWarning> warnings)
    {
        if (behavior == MissingGlyphBehavior.UsePlaceholderSilently)
        {
            return;
        }

        HashSet<int>? reported = null;
        foreach (var item in items)
        {
            var faceIndex = item.Face is null ? 0 : chain.IndexOf(item.Face);
            var end = item.Start + item.Length;
            var index = item.Start;
            while (index < end)
            {
                var codePoint = TextCharacters.CodePointAt(text, index, out var units);
                index += units;
                if (TextCharacters.IsInvisible(codePoint))
                {
                    continue;
                }

                // The character that is shaped: a tab is a space, and it is the space that the font may not have.
                var shaped = TextCharacters.ShapingCodePoint(codePoint);
                if (chain.Has(faceIndex, shaped))
                {
                    continue;
                }

                var family = MessageText.Name(FontMetadataReader.Read(chain[faceIndex]).Family);
                if (behavior == MissingGlyphBehavior.ThrowException)
                {
                    throw new HattatFontException($"No glyph for U+{shaped:X4} is available: the font '{family}' has none, and no font of the fallback chain could be used for it.");
                }

                reported ??= [];
                if (reported.Add(shaped))
                {
                    warnings.Add(new HattatWarning(
                        HattatWarningKind.MissingGlyph,
                        $"The font '{family}' has no glyph for U+{shaped:X4}, and no font of the fallback chain could be used for it; the placeholder glyph of '{family}' is used."));
                }
            }
        }
    }

    // The ascent, the descent (a positive number of the distance below the baseline) and the line gap of a font at a size, in 1/64 of a
    // point: what HarfBuzz gives for the font (the typographic metrics of the OS/2 table if the font asks for them, otherwise those of
    // the hhea table), each to the nearest 1/64 point. A font that gives none (the numbers are all 0) has the defaults.
    private static (int Ascent, int Descent, int LineGap) VerticalMetrics(FontFace face, float size)
    {
        using var lease = face.Acquire();
        var found = lease.HbFont.TryGetHorizontalFontExtents(out var extents);
        var ascent = found ? Fixed.FromFontUnits(extents.Ascender, size, face.UnitsPerEm) : 0;
        var descent = found ? Fixed.FromFontUnits(-(long)extents.Descender, size, face.UnitsPerEm) : 0;
        if (ascent + (long)descent <= 0)
        {
            return (Fixed.FromFontUnits(DefaultAscentPerMille, size, 1000), Fixed.FromFontUnits(DefaultDescentPerMille, size, 1000), 0);
        }

        return (ascent, descent, found ? Math.Max(Fixed.FromFontUnits(extents.LineGap, size, face.UnitsPerEm), 0) : 0);
    }
}
