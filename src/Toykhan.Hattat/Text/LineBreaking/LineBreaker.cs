using System.Buffers;
using System.Globalization;
using Toykhan.Hattat.Unicode;
using static Toykhan.Hattat.Unicode.LineBreakClass;

namespace Toykhan.Hattat.Text.LineBreaking;

/// <summary>
/// The default line breaking algorithm of Unicode (UAX #14, Unicode 17.0.0, rules LB1 to LB31): the positions of a text
/// at which a line may or must be broken. No tailoring is applied, and the dictionary-based breaking of Thai, Lao,
/// Khmer and Burmese is not done: a letter of those scripts is a plain letter (class AL, by rule LB1), so a word of
/// them is not broken. The work is done in one pass over the text and a little work for each position (the rules that
/// look back over spaces or a number, or count regional indicators, keep their state while the pass goes on), so a text
/// of any length is broken in linear time and nothing is recursive. The class has no state and can be used from several threads.
/// </summary>
internal static class LineBreaker
{
    // Texts with at most this many code units keep their units on the stack; the units of longer ones are in an array that
    // is rented from the shared pool.
    private const int StackUnits = 256;

    // The dotted circle, which stands for a base character in the rules of the Indic aksara (LB28a).
    private const int DottedCircle = 0x25CC;

    // LB10: a combining mark or joiner that is left over is treated as if it had the properties of U+0041 LATIN CAPITAL
    // LETTER A: the class AL, a letter (not a quotation mark), not East Asian (Na), not pictographic.
    private const int LatinCapitalA = 0x41;

    /// <summary>
    /// Finds the line break opportunities of the text, with no tailoring of any kind.
    /// </summary>
    /// <param name="text">The UTF-16 text. A surrogate pair is one character; an unpaired surrogate is a character of its own and a letter (LB1).</param>
    /// <param name="breaks">
    /// Receives, for each code unit of the text, the break at the position before it, and, at the index
    /// <c>text.Length</c>, the break at the end of the text; its length must be <c>text.Length + 1</c>. Every element is written.
    /// <c>breaks[0]</c> is <see cref="BreakOpportunity.Prohibited"/> (LB2) and <c>breaks[text.Length]</c> is
    /// <see cref="BreakOpportunity.Mandatory"/> (LB3); in the empty text the two are the one element and LB3 wins, so
    /// it is <see cref="BreakOpportunity.Mandatory"/>. There is no break inside a surrogate pair, and none before a
    /// combining character (LB9). <see cref="BreakOpportunity.Mandatory"/> stands after a character that ends a line
    /// (BK, LF, NL, and CR unless an LF follows it: LB4 and LB5) and at the end of the text.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="breaks"/> does not have exactly one element more than <paramref name="text"/>.</exception>
    public static void FindBreaks(ReadOnlySpan<char> text, Span<BreakOpportunity> breaks)
    {
        if (breaks.Length != text.Length + 1)
        {
            throw new ArgumentException("There must be one break for each code unit of the text and one for its end.", nameof(breaks));
        }

        // LB2 (no break at the start), and the positions that no rule can make a break: inside a surrogate pair (the
        // two units are one character) and before a combining mark that belongs to its base (LB9).
        breaks.Fill(BreakOpportunity.Prohibited);

        // LB3: always a break at the end of the text. In the empty text it is the position of LB2 as well, and this one wins.
        breaks[text.Length] = BreakOpportunity.Mandatory;
        if (text.IsEmpty)
        {
            return;
        }

        Unit[]? rented = null;
        Span<Unit> units = text.Length <= StackUnits ? stackalloc Unit[StackUnits] : (rented = ArrayPool<Unit>.Shared.Rent(text.Length));
        try
        {
            var count = BuildUnits(text, units);
            MarkBreaks(units[..count], breaks);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Unit>.Shared.Return(rented);
            }
        }
    }

    // ---- the units: rules LB1, LB9 and LB10 --------------------------------------------------------------------------

    // A character with the combining marks and joiners that follow it (LB9), which the rules after LB9 treat as one character
    // of the class of its first one. A mark that follows no base is a unit of its own (LB10).
    private struct Unit
    {
        public Unit(int start, int codePoint, LineBreakClass lineBreakClass, bool endsWithJoiner)
        {
            Start = start;
            CodePoint = codePoint;
            Class = lineBreakClass;
            EndsWithJoiner = endsWithJoiner;
        }

        // The index in the text of the first code unit of the unit.
        public readonly int Start;

        // The first character: the properties that the rules use besides the class (East Asian width, the general category
        // of a quotation mark, the dotted circle) are those of this character, because LB9 treats the sequence as it and
        // ignores the marks. For a mark that stands alone it is U+0041, as LB10 says.
        public readonly int CodePoint;

        // The class that the rules use: after LB1, and for the sequence as a whole after LB9 and LB10.
        public readonly LineBreakClass Class;

        // Whether the last character of the unit is a zero width joiner (LB8a: no break after it).
        public bool EndsWithJoiner;
    }

    // Splits the text into units and returns their number.
    private static int BuildUnits(ReadOnlySpan<char> text, Span<Unit> units)
    {
        var count = 0;
        var index = 0;
        while (index < text.Length)
        {
            var codePoint = ReadCodePoint(text, index, out var length);
            var resolved = Resolve(UnicodeProperties.GetLineBreakClass(codePoint), codePoint);

            if (resolved is CM or ZWJ)
            {
                // LB9: X (CM | ZWJ)* is treated as X, where X is any class but BK, CR, LF, NL, SP and ZW.
                if (count > 0 && units[count - 1].Class is not (BK or CR or LF or NL or SP or ZW))
                {
                    units[count - 1].EndsWithJoiner = resolved == ZWJ;
                }
                else
                {
                    // LB10: any remaining combining mark or ZWJ is treated as if it were the letter A (class AL, and its
                    // other properties as well).
                    units[count++] = new Unit(index, LatinCapitalA, AL, resolved == ZWJ);
                }
            }
            else
            {
                units[count++] = new Unit(index, codePoint, resolved, endsWithJoiner: false);
            }

            index += length;
        }

        return count;
    }

    // LB1: resolves the classes that depend on the context of the text or on the data. Without such criteria: AI, SG and XX
    // are AL; SA is CM if the character is a nonspacing or spacing mark (Mn, Mc), otherwise AL; CJ is NS. CB stays as it
    // is (LB20 breaks around it).
    private static LineBreakClass Resolve(LineBreakClass lineBreakClass, int codePoint) => lineBreakClass switch
    {
        AI or SG or XX => AL,
        SA => (UnicodeProperties.GetGeneralCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) ? CM : AL,
        CJ => NS,
        _ => lineBreakClass,
    };

    // The code point at the index, and its length in code units: 2 for a high surrogate followed by a low one, otherwise
    // 1 (an unpaired surrogate is a character of its own, and its code point is its code unit).
    private static int ReadCodePoint(ReadOnlySpan<char> text, int index, out int length)
    {
        var first = text[index];
        if (char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            length = 2;
            return 0x10000 + ((first - 0xD800) << 10) + (text[index + 1] - 0xDC00);
        }

        length = 1;
        return first;
    }

    // ---- the boundaries: rules LB2 to LB31 ---------------------------------------------------------------------------

    // What the rules that look back over a number know about the units before the boundary.
    private enum NumberState : byte
    {
        // The text before the boundary does not end with a number.
        None,

        // It ends with NU (SY | IS)*.
        Digits,

        // It ends with NU (SY | IS)* (CL | CP).
        Closed,
    }

    // Decides the break at each boundary between two units; the boundary before the first unit is LB2 (set by the caller).
    // The state that the rules need about the text before the boundary is kept while the pass goes on, so that no rule has
    // to search back for it.
    private static void MarkBreaks(ReadOnlySpan<Unit> units, Span<BreakOpportunity> breaks)
    {
        // The last unit before the boundary whose class is not SP: the rules written with "SP*" (LB8, LB14, LB15a, LB16, LB17)
        // look at it. -1 while there is none.
        var lastNonSpace = -1;
        var number = NumberState.None;

        // Whether the regional indicators that end the text before the boundary (RI RI ...) are an odd number (LB30a).
        var oddRegionalIndicators = false;

        for (var k = 1; k < units.Length; k++)
        {
            // The state of the text up to and including the unit before the boundary.
            var before = units[k - 1].Class;
            if (before != SP)
            {
                lastNonSpace = k - 1;
            }

            number = before switch
            {
                NU => NumberState.Digits,
                SY or IS => number == NumberState.Digits ? NumberState.Digits : NumberState.None,
                CL or CP => number == NumberState.Digits ? NumberState.Closed : NumberState.None,
                _ => NumberState.None,
            };
            oddRegionalIndicators = before == RI && !oddRegionalIndicators;

            var decision = BreakBetween(units, k, lastNonSpace, number, oddRegionalIndicators);
            if (decision != BreakOpportunity.Prohibited)
            {
                breaks[units[k].Start] = decision;
            }
        }
    }

    // The break between units[k - 1] ("left") and units[k] ("right"): the first rule that applies decides, in the order of
    // the report. The rules are written in the comments as in the report: "x" is no break, "/" is a break, "SP*" is any
    // number of spaces; "sot" and "eot" are the start and the end of the text.
    private static BreakOpportunity BreakBetween(ReadOnlySpan<Unit> units, int k, int lastNonSpace, NumberState number, bool oddRegionalIndicators)
    {
        ref readonly var left = ref units[k - 1];
        ref readonly var right = ref units[k];
        var l = left.Class;
        var r = right.Class;

        // The class before the spaces that the boundary follows (the class of the left unit if it is not a space); SP when
        // only spaces precede it. No rule looks for SP behind spaces, so SP means "none".
        var beforeSpaces = lastNonSpace >= 0 ? units[lastNonSpace].Class : SP;

        // LB4, LB5: always a break after BK, LF and NL, and after CR unless an LF follows (CR x LF).
        if (l == BK)
        {
            return BreakOpportunity.Mandatory;
        }

        if (l == CR)
        {
            return r == LF ? BreakOpportunity.Prohibited : BreakOpportunity.Mandatory;
        }

        if (l is LF or NL)
        {
            return BreakOpportunity.Mandatory;
        }

        // LB6: no break before a hard line break.
        if (r is BK or CR or LF or NL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB7: no break before a space or a zero width space.
        if (r is SP or ZW)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB8: ZW SP* /
        if (beforeSpaces == ZW)
        {
            return BreakOpportunity.Allowed;
        }

        // LB8a: ZWJ x
        if (left.EndsWithJoiner)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB9 and LB10 are done in the units.

        // LB11: x WJ and WJ x
        if (l == WJ || r == WJ)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB12: GL x
        if (l == GL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB12a: [^SP BA HY HH] x GL
        if (r == GL && l is not (SP or BA or HY or HH))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB13: x CL, x CP, x EX, x SY. (IS is in LB15d.)
        if (r is CL or CP or EX or SY)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB14: OP SP* x
        if (beforeSpaces == OP)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB15a: (BK | CR | LF | NL | OP | QU | GL | SP | ZW | sot) QU_Pi SP* x
        if (beforeSpaces == QU && IsInitialQuotationMark(units[lastNonSpace])
            && (lastNonSpace == 0 || units[lastNonSpace - 1].Class is BK or CR or LF or NL or OP or QU or GL or SP or ZW))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB15b: x QU_Pf (SP | GL | WJ | CL | QU | CP | EX | IS | SY | BK | CR | LF | NL | ZW | eot)
        if (r == QU && IsFinalQuotationMark(right)
            && (k + 1 == units.Length || units[k + 1].Class is SP or GL or WJ or CL or QU or CP or EX or IS or SY or BK or CR or LF or NL or ZW))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB15c: SP / IS NU
        if (l == SP && r == IS && k + 1 < units.Length && units[k + 1].Class == NU)
        {
            return BreakOpportunity.Allowed;
        }

        // LB15d: x IS
        if (r == IS)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB16: (CL | CP) SP* x NS
        if (beforeSpaces is CL or CP && r == NS)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB17: B2 SP* x B2
        if (beforeSpaces == B2 && r == B2)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB18: SP /
        if (l == SP)
        {
            return BreakOpportunity.Allowed;
        }

        // LB19: x [QU - \p{Pi}] and [QU - \p{Pf}] x
        if (r == QU && !IsInitialQuotationMark(right))
        {
            return BreakOpportunity.Prohibited;
        }

        if (l == QU && !IsFinalQuotationMark(left))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB19a: unless a quotation mark is surrounded by East Asian characters, no break on either side of it:
        // [^EastAsian] x QU, x QU ([^EastAsian] | eot), QU x [^EastAsian], ([^EastAsian] | sot) QU x
        if (r == QU && (!IsEastAsian(left) || k + 1 == units.Length || !IsEastAsian(units[k + 1])))
        {
            return BreakOpportunity.Prohibited;
        }

        if (l == QU && (!IsEastAsian(right) || k == 1 || !IsEastAsian(units[k - 2])))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB20: / CB and CB /
        if (l == CB || r == CB)
        {
            return BreakOpportunity.Allowed;
        }

        // LB20a: (BK | CR | LF | NL | SP | ZW | CB | GL | sot) (HY | HH) x (AL | HL)
        if (l is HY or HH && r is AL or HL
            && (k == 1 || units[k - 2].Class is BK or CR or LF or NL or SP or ZW or CB or GL))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB21: x BA, x HH, x HY, x NS and BB x
        if (r is BA or HH or HY or NS || l == BB)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB21a: HL (HY | HH) x [^HL]
        if (l is HY or HH && r != HL && k >= 2 && units[k - 2].Class == HL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB21b: SY x HL
        if (l == SY && r == HL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB22: x IN
        if (r == IN)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB23: (AL | HL) x NU and NU x (AL | HL)
        if ((l is AL or HL && r == NU) || (l == NU && r is AL or HL))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB23a: PR x (ID | EB | EM) and (ID | EB | EM) x PO
        if ((l == PR && r is ID or EB or EM) || (l is ID or EB or EM && r == PO))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB24: (PR | PO) x (AL | HL) and (AL | HL) x (PR | PO)
        if ((l is PR or PO && r is AL or HL) || (l is AL or HL && r is PR or PO))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB25: numbers.
        //   NU (SY | IS)* [CL | CP]? x (PO | PR)
        if (number != NumberState.None && r is PO or PR)
        {
            return BreakOpportunity.Prohibited;
        }

        //   (PO | PR) x NU,  (PO | PR) x OP NU,  (PO | PR) x OP IS NU
        if (l is PO or PR && (r == NU || (r == OP && NumberStartsAt(units, k + 1))))
        {
            return BreakOpportunity.Prohibited;
        }

        //   HY x NU,  IS x NU,  NU (SY | IS)* x NU
        if (r == NU && (l is HY or IS || number == NumberState.Digits))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB26: JL x (JL | JV | H2 | H3), (JV | H2) x (JV | JT), (JT | H3) x JT
        if ((l == JL && r is JL or JV or H2 or H3) || (l is JV or H2 && r is JV or JT) || (l is JT or H3 && r == JT))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB27: (JL | JV | JT | H2 | H3) x PO and PR x (JL | JV | JT | H2 | H3)
        if ((l is JL or JV or JT or H2 or H3 && r == PO) || (l == PR && r is JL or JV or JT or H2 or H3))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB28: (AL | HL) x (AL | HL)
        if (l is AL or HL && r is AL or HL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB28a: the Indic aksara (AK, AS and the dotted circle are the base characters).
        //   AP x (AK | dotted circle | AS)
        //   (AK | dotted circle | AS) x (VF | VI)
        //   (AK | dotted circle | AS) VI x (AK | dotted circle)
        //   (AK | dotted circle | AS) x (AK | dotted circle | AS) VF
        if ((l == AP && IsAksaraBase(right))
            || (IsAksaraBase(left) && r is VF or VI)
            || (l == VI && k >= 2 && IsAksaraBase(units[k - 2]) && (r == AK || right.CodePoint == DottedCircle))
            || (IsAksaraBase(left) && IsAksaraBase(right) && k + 1 < units.Length && units[k + 1].Class == VF))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB29: IS x (AL | HL)
        if (l == IS && r is AL or HL)
        {
            return BreakOpportunity.Prohibited;
        }

        // LB30: (AL | HL | NU) x [OP - EastAsian] and [CP - EastAsian] x (AL | HL | NU). (No closing parenthesis of the
        // class CP is East Asian in Unicode 17.0.0; the exception is in the rule all the same.)
        if ((l is AL or HL or NU && r == OP && !IsEastAsian(right)) || (l == CP && r is AL or HL or NU && !IsEastAsian(left)))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB30a: sot (RI RI)* RI x RI and [^RI] (RI RI)* RI x RI: no break inside a pair; RI / RI: a break between pairs.
        if (l == RI && r == RI)
        {
            return oddRegionalIndicators ? BreakOpportunity.Prohibited : BreakOpportunity.Allowed;
        }

        // LB30b: EB x EM and [\p{Extended_Pictographic} & \p{Cn}] x EM
        if (r == EM && (l == EB || IsUnassignedPictographic(left)))
        {
            return BreakOpportunity.Prohibited;
        }

        // LB31: / everywhere else.
        return BreakOpportunity.Allowed;
    }

    // ---- what the rules ask about a unit -----------------------------------------------------------------------------

    // Whether the unit is NU, or IS NU, starting at the index (LB25: a number after an opening punctuation that follows a
    // prefix or a postfix, with or without a decimal mark in between).
    private static bool NumberStartsAt(ReadOnlySpan<Unit> units, int index)
    {
        if (index >= units.Length)
        {
            return false;
        }

        return units[index].Class == NU
            || (units[index].Class == IS && index + 1 < units.Length && units[index + 1].Class == NU);
    }

    // A base character of the Indic aksara (LB28a): AK, AS or the dotted circle.
    private static bool IsAksaraBase(in Unit unit) => unit.Class is AK or AS || unit.CodePoint == DottedCircle;

    // The East_Asian_Width property is F, W or H (the set EastAsian of the rules LB19a and LB30).
    private static bool IsEastAsian(in Unit unit) =>
        UnicodeProperties.GetEastAsianWidth(unit.CodePoint) is EastAsianWidth.F or EastAsianWidth.W or EastAsianWidth.H;

    // A quotation mark (class QU) that is an initial punctuation: the general category Pi.
    private static bool IsInitialQuotationMark(in Unit unit) =>
        unit.Class == QU && UnicodeProperties.GetGeneralCategory(unit.CodePoint) == UnicodeCategory.InitialQuotePunctuation;

    // A quotation mark (class QU) that is a final punctuation: the general category Pf.
    private static bool IsFinalQuotationMark(in Unit unit) =>
        unit.Class == QU && UnicodeProperties.GetGeneralCategory(unit.CodePoint) == UnicodeCategory.FinalQuotePunctuation;

    // An unassigned code point (Cn) that has the Extended_Pictographic property: a future emoji (LB30b).
    private static bool IsUnassignedPictographic(in Unit unit) =>
        UnicodeProperties.IsExtendedPictographic(unit.CodePoint)
        && UnicodeProperties.GetGeneralCategory(unit.CodePoint) == UnicodeCategory.OtherNotAssigned;
}
