using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Unicode;

/// <summary>
/// The Unicode character properties that the text layout needs, for any code point from 0 to 0x10FFFF (surrogate code
/// points included), as of Unicode 17.0.0. The values come from the tables that tools/unicode generates from the data
/// files of the Unicode Character Database; nothing is looked up at run time but a table, and nothing is allocated.
/// Every method throws <see cref="ArgumentOutOfRangeException"/> for a value that is not a code point.
/// </summary>
internal static class UnicodeProperties
{
    /// <summary>The version of the Unicode Character Database that the tables were generated from.</summary>
    public const string UnicodeVersion = UnicodeTables.UnicodeVersion;

    /// <summary>
    /// The Bidi_Class of the code point. A code point that is not assigned has the class the data files give it:
    /// R or AL in the blocks reserved for right-to-left scripts, ET in the Currency Symbols block, BN for a
    /// noncharacter or an unassigned default-ignorable code point, L otherwise.
    /// </summary>
    public static BidiClass GetBidiClass(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (BidiClass)Lookup(UnicodeTables.BidiClassIndex, UnicodeTables.BidiClassBlocks, codePoint);
    }

    /// <summary>
    /// The Bidi_Paired_Bracket_Type of the code point. For an opening or closing bracket <paramref name="pairedBracket"/>
    /// is the code point of the other bracket of the pair (the Bidi_Paired_Bracket property), exactly as
    /// BidiBrackets.txt gives it: U+2329 and U+3008, which are canonically equivalent, are two entries here. For any
    /// other code point it is -1, which is not a code point and so cannot be taken for one.
    /// </summary>
    public static BracketType GetBracketType(int codePoint, out int pairedBracket)
    {
        CheckCodePoint(codePoint);
        var type = (BracketType)Lookup(UnicodeTables.BracketTypeIndex, UnicodeTables.BracketTypeBlocks, codePoint);
        pairedBracket = type == BracketType.None ? -1 : FindPair(UnicodeTables.BracketPairs, codePoint, -1);
        return type;
    }

    /// <summary>
    /// The code point whose glyph is the mirror image of the glyph of this one (the Bidi_Mirroring_Glyph property,
    /// including the entries marked BEST FIT), or the code point itself if there is none.
    /// </summary>
    public static int GetMirror(int codePoint)
    {
        CheckCodePoint(codePoint);
        return FindPair(UnicodeTables.MirrorPairs, codePoint, codePoint);
    }

    /// <summary>
    /// The Line_Break class as LineBreak.txt gives it, unresolved: AI, SA, CJ, SG and XX come back as they are (UAX #14,
    /// rule LB1, resolves them, and is the line breaker's task).
    /// </summary>
    public static LineBreakClass GetLineBreakClass(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (LineBreakClass)Lookup(UnicodeTables.LineBreakIndex, UnicodeTables.LineBreakBlocks, codePoint);
    }

    /// <summary>The Script property: <see cref="UnicodeScript.Common"/>, <see cref="UnicodeScript.Inherited"/> or <see cref="UnicodeScript.Unknown"/> included.</summary>
    public static UnicodeScript GetScript(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (UnicodeScript)Lookup(UnicodeTables.ScriptIndex, UnicodeTables.ScriptBlocks, codePoint);
    }

    /// <summary>
    /// The Script_Extensions property: the scripts that use the character. A character that ScriptExtensions.txt does not
    /// list has just one, the result of <see cref="GetScript"/>. The set a file does list is returned as it is, even if
    /// it is a single script that is not the one of <see cref="GetScript"/> (U+0342 is Inherited, its set is Greek).
    /// The order is that of the file, which is the alphabetical order of the ISO 15924 codes.
    /// </summary>
    public static ReadOnlySpan<UnicodeScript> GetScriptExtensions(int codePoint)
    {
        CheckCodePoint(codePoint);
        var set = Lookup(UnicodeTables.ScriptExtensionIndex, UnicodeTables.ScriptExtensionBlocks, codePoint);
        if (set == 0)
        {
            var script = Lookup(UnicodeTables.ScriptIndex, UnicodeTables.ScriptBlocks, codePoint);
            return MemoryMarshal.Cast<byte, UnicodeScript>(UnicodeTables.ScriptIdentity.Slice(script, 1));
        }

        var starts = UnicodeTables.ScriptExtensionStarts;
        var start = BinaryPrimitives.ReadUInt16LittleEndian(starts.Slice(set * sizeof(ushort), sizeof(ushort)));
        var end = BinaryPrimitives.ReadUInt16LittleEndian(starts.Slice((set + 1) * sizeof(ushort), sizeof(ushort)));
        return MemoryMarshal.Cast<byte, UnicodeScript>(UnicodeTables.ScriptExtensionValues.Slice(start, end - start));
    }

    /// <summary>
    /// The General_Category of the code point as a <see cref="UnicodeCategory"/>, from this library's own table, not
    /// from the .NET runtime, which may know another Unicode version. Cn is <see cref="UnicodeCategory.OtherNotAssigned"/>,
    /// Cs <see cref="UnicodeCategory.Surrogate"/>, Co <see cref="UnicodeCategory.PrivateUse"/>.
    /// </summary>
    public static UnicodeCategory GetGeneralCategory(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (UnicodeCategory)Lookup(UnicodeTables.GeneralCategoryIndex, UnicodeTables.GeneralCategoryBlocks, codePoint);
    }

    /// <summary>The East_Asian_Width property (UAX #11).</summary>
    public static EastAsianWidth GetEastAsianWidth(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (EastAsianWidth)Lookup(UnicodeTables.EastAsianWidthIndex, UnicodeTables.EastAsianWidthBlocks, codePoint);
    }

    /// <summary>Whether the code point has the Extended_Pictographic property, as unassigned code points of the emoji ranges do.</summary>
    public static bool IsExtendedPictographic(int codePoint)
    {
        CheckCodePoint(codePoint);
        return Lookup(UnicodeTables.ExtendedPictographicIndex, UnicodeTables.ExtendedPictographicBlocks, codePoint) != 0;
    }

    /// <summary>
    /// The Indic_Conjunct_Break property, which UAX #29 uses for grapheme clusters of Indic scripts. (It is not
    /// what UAX #14 rule LB28a uses: that rule is written with the Line_Break classes AK, AS, AP, VF and VI.)
    /// </summary>
    public static IndicConjunctBreak GetIndicConjunctBreak(int codePoint)
    {
        CheckCodePoint(codePoint);
        return (IndicConjunctBreak)Lookup(UnicodeTables.IndicConjunctBreakIndex, UnicodeTables.IndicConjunctBreakBlocks, codePoint);
    }

    /// <summary>
    /// The script as HarfBuzz holds it (an hb_script_t, which is the ISO 15924 code of the script): four ASCII letters, the
    /// first one a capital, as one number with the first letter in the highest byte. Latin is "Latn" (0x4C61746E), Arabic
    /// "Arab", Hebrew "Hebr", Han "Hani", Devanagari "Deva", Common "Zyyy", Inherited "Zinh" and Unknown "Zzzz". It can be
    /// given to HarfBuzz as it is (<c>buffer.Script</c>). It is not an OpenType script tag: those are in lower case and
    /// differ for some scripts, and HarfBuzz does the conversion from this value itself.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the members of <see cref="UnicodeScript"/>.</exception>
    public static uint ToHarfBuzzScript(UnicodeScript script)
    {
        var tags = UnicodeTables.ScriptTags;
        var index = (int)script;
        if (index >= tags.Length / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(script), script, "The value is not a script of UnicodeScript.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(tags.Slice(index * 4, 4));
    }

    // ---- helpers -------------------------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CheckCodePoint(int codePoint)
    {
        if ((uint)codePoint > UnicodeTables.MaxCodePoint)
        {
            ThrowCodePointOutOfRange(codePoint);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowCodePointOutOfRange(int codePoint) =>
        throw new ArgumentOutOfRangeException(nameof(codePoint), codePoint, "The value is not a Unicode code point (0 to 0x10FFFF).");

    // All the tables are spans of bytes. A ReadOnlySpan of any other element type over an array literal is made with
    // RuntimeHelpers.CreateSpan, which on .NET 8 allocates an object each time it runs in code that the JIT has not
    // optimized yet, and every method starts out like that. A number of two or four bytes is little-endian in a table
    // and is read with BinaryPrimitives: a few instructions more than an array element in optimized code, and no
    // allocation in any tier.

    // The value of a two-stage table: the index gives the block of the range of 256 code points, the block the value.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Lookup(ReadOnlySpan<byte> index, ReadOnlySpan<byte> blocks, int codePoint)
    {
        var block = BinaryPrimitives.ReadUInt16LittleEndian(index.Slice((codePoint >> UnicodeTables.BlockShift) * sizeof(ushort), sizeof(ushort)));
        return blocks[(block << UnicodeTables.BlockShift) | (codePoint & UnicodeTables.BlockMask)];
    }

    // pairs holds (key, value) pairs one after the other, sorted by key; each number is four bytes.
    private static int FindPair(ReadOnlySpan<byte> pairs, int key, int notFound)
    {
        const int PairSize = 2 * sizeof(int);
        var low = 0;
        var high = pairs.Length / PairSize - 1;
        while (low <= high)
        {
            var middle = (int)(((uint)low + (uint)high) >> 1);
            var offset = middle * PairSize;
            var candidate = BinaryPrimitives.ReadInt32LittleEndian(pairs.Slice(offset, sizeof(int)));
            if (candidate == key)
            {
                return BinaryPrimitives.ReadInt32LittleEndian(pairs.Slice(offset + sizeof(int), sizeof(int)));
            }

            if (candidate < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return notFound;
    }
}
