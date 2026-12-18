using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Bidi;

/// <summary>
/// The result of the Unicode Bidirectional Algorithm (UAX #9) for the text of one paragraph: the paragraph level, and the
/// resolved level and the original Bidi_Class of every UTF-16 code unit. A supplementary character (a surrogate pair) is one
/// character, and both of its code units have the class and the level of the character; an unpaired surrogate is a
/// character of its own, of class L, as the Unicode data files say. The object does not change after it has been made, and
/// can be used from several threads.
/// </summary>
internal sealed class BidiParagraph
{
    private readonly char[] text;
    private readonly sbyte[] levels;
    private readonly BidiClass[] originalClasses;

    private BidiParagraph(int paragraphLevel, char[] text, sbyte[] levels, BidiClass[] originalClasses)
    {
        ParagraphLevel = paragraphLevel;
        this.text = text;
        this.levels = levels;
        this.originalClasses = originalClasses;
    }

    /// <summary>The paragraph embedding level: 0 for a left-to-right paragraph, 1 for a right-to-left one.</summary>
    public int ParagraphLevel { get; }

    /// <summary>
    /// The resolved level of each UTF-16 code unit of the text, before rule L1 (which depends on where the lines break; see
    /// <see cref="BidiResolver.ResetWhitespaceLevels"/>). A character that rule X9 removes (an embedding, override or
    /// PDF control, or a boundary neutral) takes the level of the character before it, and the paragraph level when it
    /// is the first.
    /// </summary>
    public ReadOnlySpan<sbyte> Levels => levels;

    /// <summary>The original Bidi_Class of each UTF-16 code unit of the text: that of the character it belongs to.</summary>
    public ReadOnlySpan<BidiClass> OriginalClasses => originalClasses;

    /// <summary>
    /// Analyzes the text of one paragraph (rules P2 to I2 of UAX #9). A paragraph separator inside the text ends all
    /// embeddings and isolates and the search for the first strong character, but does not start a new paragraph:
    /// layout code splits the text at the separators before it comes here.
    /// </summary>
    /// <param name="text">The UTF-16 text; it is copied.</param>
    /// <param name="direction">The direction of the paragraph, or <see cref="TextDirection.Auto"/> to take it from the text.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not one of the defined values.</exception>
    public static BidiParagraph Analyze(ReadOnlySpan<char> text, TextDirection direction)
    {
        var length = text.Length;

        // One element for each character, a surrogate pair counting once.
        var count = 0;
        for (var i = 0; i < length; i++)
        {
            i += CodeUnitsAt(text, i) - 1;
            count++;
        }

        var classes = new BidiClass[count];
        var brackets = new int[count];
        var characterLevels = new sbyte[count];
        for (int i = 0, character = 0; i < length; character++)
        {
            var codePoint = CodePointAt(text, i, out var units);
            classes[character] = UnicodeProperties.GetBidiClass(codePoint);
            brackets[character] = BracketId(codePoint);
            i += units;
        }

        var paragraphLevel = BidiResolver.ResolveLevels(classes, brackets, direction, characterLevels);

        // The levels and classes of the code units. Without a surrogate pair they are those of the characters; the
        // characters that rule X9 removes (level -1) get the level of the one before them.
        var unitClasses = classes;
        var unitLevels = characterLevels;
        if (count != length)
        {
            unitClasses = new BidiClass[length];
            unitLevels = new sbyte[length];
        }

        var previousLevel = (sbyte)paragraphLevel;
        for (int i = 0, character = 0; i < length; character++)
        {
            var units = CodeUnitsAt(text, i);
            var level = characterLevels[character] < 0 ? previousLevel : characterLevels[character];
            previousLevel = level;
            for (var unit = 0; unit < units; unit++)
            {
                unitLevels[i + unit] = level;
                unitClasses[i + unit] = classes[character];
            }

            i += units;
        }

        return new BidiParagraph(paragraphLevel, text.ToArray(), unitLevels, unitClasses);
    }

    /// <summary>
    /// Whether rule L4 shows the character at the UTF-16 code unit as its mirror image: its resolved level is odd (so its
    /// direction is right to left) and the Bidi_Mirroring_Glyph property gives it a mirror image. A character that has
    /// Bidi_Mirrored=Yes but no mirror image in the data (a few mathematical operators, for example) is not mirrored
    /// here, because there is no code point whose glyph could stand for it. Both code units of a surrogate pair give the
    /// same answer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="utf16Index"/> is not an index of the text.</exception>
    public bool IsMirrored(int utf16Index)
    {
        if ((uint)utf16Index >= (uint)levels.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(utf16Index), utf16Index, "The index is not in the text.");
        }

        if ((levels[utf16Index] & 1) == 0)
        {
            return false;
        }

        // The second code unit of a surrogate pair belongs to the character that starts one code unit before.
        var start = utf16Index > 0 && CodeUnitsAt(text, utf16Index - 1) == 2 ? utf16Index - 1 : utf16Index;
        var codePoint = CodePointAt(text, start, out _);
        return UnicodeProperties.GetMirror(codePoint) != codePoint;
    }

    // The identity of a paired bracket as BidiResolver.ResolveLevels takes it: +n for an opening bracket, -n for the closing
    // one of the same pair, 0 for any other character. n is the opening bracket; U+2329 and U+232A are canonically
    // equivalent to U+3008 and U+3009, so their pairs are the same pairs, and BD16 pairs a U+3009 with a U+2329.
    private static int BracketId(int codePoint)
    {
        var type = UnicodeProperties.GetBracketType(codePoint, out var paired);
        if (type == BracketType.None)
        {
            return 0;
        }

        var opening = type == BracketType.Open ? codePoint : paired;
        var id = opening == 0x2329 ? 0x3008 : opening;
        return type == BracketType.Open ? id : -id;
    }

    // The number of code units of the character that starts at the index: 2 for a high surrogate followed by a low one,
    // otherwise 1 (an unpaired surrogate is a character of its own).
    private static int CodeUnitsAt(ReadOnlySpan<char> text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

    private static int CodePointAt(ReadOnlySpan<char> text, int index, out int units)
    {
        units = CodeUnitsAt(text, index);
        return units == 2 ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
    }
}
