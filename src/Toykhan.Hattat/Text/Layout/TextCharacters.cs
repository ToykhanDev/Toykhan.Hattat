using System.Globalization;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// What text layout does with the characters that are not letters: which are not drawn at all, which go with the character
/// before them, and what the shaper is given for them. The class has no state and can be used from several threads.
/// </summary>
internal static class TextCharacters
{
    private const int Tab = 0x09;
    private const int Space = 0x20;
    private const int ZeroWidthSpace = 0x200B;

    /// <summary>
    /// Whether HarfBuzz hides the character: it replaces it with the glyph of the space and gives it no advance. These are
    /// the characters that hb_unicode_funcs_t::is_default_ignorable lists (the soft hyphen, the combining grapheme joiner, the
    /// Arabic letter mark, the Khmer inherent vowels, the Mongolian free variation selectors and vowel separator, the zero width
    /// characters, the joiners and the directional marks and controls, the word joiner and the invisible operators, the
    /// variation selectors, the byte order mark, the reserved characters before the specials, the musical beam and tie
    /// controls and the tag characters). It is the list of the version of HarfBuzz in the package, and a test compares it with
    /// what HarfBuzz does with every code point.
    /// </summary>
    public static bool IsHiddenByShaper(int codePoint) => codePoint switch
    {
        0x00AD or 0x034F or 0x061C or 0xFEFF => true,
        >= 0x17B4 and <= 0x17B5 => true,
        >= 0x180B and <= 0x180E => true,
        >= 0x200B and <= 0x200F => true,
        >= 0x202A and <= 0x202E => true,
        >= 0x2060 and <= 0x206F => true,
        >= 0xFE00 and <= 0xFE0F => true,
        >= 0xFFF0 and <= 0xFFF8 => true,
        >= 0x1D173 and <= 0x1D17A => true,
        >= 0xE0000 and <= 0xE0FFF => true,
        _ => false,
    };

    /// <summary>
    /// Whether the character is not drawn and takes no room: a control character (the tab apart, which is a space), a line or
    /// paragraph separator, or a character that HarfBuzz hides (a format character such as the zero width space, the joiners,
    /// the directional marks and controls and the byte order mark; the variation selectors; the tag characters). The format
    /// characters that HarfBuzz does not hide are letters for this purpose: a sign before a number, the end of a verse, the
    /// controls of hieroglyph writing are drawn when the font has them, and are reported when it does not.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a code point.</exception>
    public static bool IsInvisible(int codePoint)
    {
        if ((uint)codePoint < 0x80)
        {
            return (codePoint < Space && codePoint != Tab) || codePoint == 0x7F;
        }

        if (IsHiddenByShaper(codePoint))
        {
            return true;
        }

        return UnicodeProperties.GetGeneralCategory(codePoint) is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
    }

    /// <summary>
    /// Whether the character is a combining mark that is drawn (General_Category Mn, Mc or Me, not one that HarfBuzz hides): it goes
    /// with the character before it and needs a glyph in the same font.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a code point.</exception>
    public static bool IsMark(int codePoint) =>
        (uint)codePoint >= 0x80
        && !IsHiddenByShaper(codePoint)
        && UnicodeProperties.GetGeneralCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// The character that the shaper is given in place of the one in the text. The tab is a space. A character that is invisible
    /// and that HarfBuzz does not hide itself (a control character, a line or paragraph separator) is the zero width space, which
    /// it does hide: so no glyph that draws something, and no NUL in the text of a glyph run. Any other character is given as it is,
    /// the joiners included, which decide how the letters around them join. The result is in the plane 0 whenever the argument is, so
    /// that a text and the text that the shaper is given have the same UTF-16 indices.
    /// </summary>
    public static int ShapingCodePoint(int codePoint)
    {
        if (codePoint == Tab)
        {
            return Space;
        }

        return IsInvisible(codePoint) && !IsHiddenByShaper(codePoint) ? ZeroWidthSpace : codePoint;
    }

    /// <summary>
    /// The code point at the index and the number of code units it takes: a surrogate pair is one code point of two units; a
    /// surrogate that has no partner is a code point of its own (its value), of one.
    /// </summary>
    public static int CodePointAt(ReadOnlySpan<char> text, int index, out int units)
    {
        var first = text[index];
        if (char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            units = 2;
            return char.ConvertToUtf32(first, text[index + 1]);
        }

        units = 1;
        return first;
    }
}
