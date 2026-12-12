using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Fixed cases of the Unicode line breaking algorithm (UAX #14) as LineBreaker applies it. Every expected position
/// was worked out by hand from the rules of the report (Unicode 17.0.0; the rule numbers are named where a case depends
/// on one), not taken from the output of the code. The conformance file is in LineBreakConformanceTests.
/// </summary>
/// <remarks>
/// A position is the index of a code unit and means "break before this code unit"; the length of the text is the end.
/// The expected breaks are written as the list of the positions that are not prohibited, an allowed one as its number
/// and a mandatory one with an M: "6 11M" is an allowed break before the code unit 6 and a mandatory one at 11, the end of
/// an eleven-unit text. Where the text of a case is not plain ASCII the characters are chosen by their class: the ideograph
/// U+4E2D is ID, U+201C and U+201D are the quotation marks QU of the classes Pi and Pf, and so on; the cases that follow
/// the class of a character check that class at the end of the file (The_sample_characters_have_the_classes_the_cases_assume).
/// </remarks>
[Collection(LinearTime.CollectionName)]
public class LineBreakerTests
{
    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static BreakOpportunity[] Find(string text)
    {
        var breaks = new BreakOpportunity[text.Length + 1];
        LineBreaker.FindBreaks(text, breaks);
        return breaks;
    }

    private static string Breaks(string text) => Describe(Find(text));

    private static string Describe(BreakOpportunity[] breaks)
    {
        var parts = new List<string>();
        for (var i = 0; i < breaks.Length; i++)
        {
            if (breaks[i] != BreakOpportunity.Prohibited)
            {
                parts.Add(i.ToString(CultureInfo.InvariantCulture) + (breaks[i] == BreakOpportunity.Mandatory ? "M" : string.Empty));
            }
        }

        return string.Join(' ', parts);
    }

    // ---- the table of the plan -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("hello world", "6 11M")]
    [InlineData("a\nb", "2M 3M")]
    [InlineData("a\r\nb", "3M 4M")]
    [InlineData("a\u2028b", "2M 3M")]
    [InlineData("24.300 kg", "7 9M")]
    [InlineData("Mersin-İstanbul", "7 15M")]
    [InlineData("a\u00A0b", "3M")]
    [InlineData("中文货物", "1 2 3 4M")]
    [InlineData("上海港。", "1 2 4M")]
    [InlineData("شركة النور", "5 10M")]
    [InlineData("a\uD83D\uDE00b", "1 3 4M")]
    [InlineData("ภาษาไทย", "7M")]
    public void The_table_of_the_plan(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB13 (x SY) keeps the slashes together and LB15d (x IS) the colon and the dot with what comes before them; LB29
    // (IS x AL) holds "example.org" together. What is left is a break after "//" (before the host), after the "/" that follows
    // the host and after the "/" of the path: no tailoring for URLs is applied.
    [Fact]
    public void A_url_breaks_after_its_slashes_but_not_inside_the_host_name()
    {
        const string url = "https://example.org/a/b";

        Assert.Equal(23, url.Length);
        Assert.Equal("8 20 22 23M", Breaks(url));
    }

    [Fact]
    public void Empty_text_has_one_break_and_it_is_mandatory()
    {
        var breaks = new BreakOpportunity[1];
        LineBreaker.FindBreaks("", breaks);

        // LB2 would make the only boundary no break and LB3 makes it a mandatory one; the end of the text wins.
        Assert.Equal(BreakOpportunity.Mandatory, breaks[0]);
        Assert.Equal("0M", Breaks(""));
    }

    // ---- what the method promises ------------------------------------------------------------------------------------

    [Fact]
    public void The_span_must_have_one_element_more_than_the_text()
    {
        Assert.Throws<ArgumentException>(() => LineBreaker.FindBreaks("ab", new BreakOpportunity[2]));
        Assert.Throws<ArgumentException>(() => LineBreaker.FindBreaks("ab", new BreakOpportunity[4]));
        Assert.Throws<ArgumentException>(() => LineBreaker.FindBreaks("ab", new BreakOpportunity[0]));
        Assert.Throws<ArgumentException>(() => LineBreaker.FindBreaks("", new BreakOpportunity[0]));
        Assert.Throws<ArgumentException>(() => LineBreaker.FindBreaks("", new BreakOpportunity[2]));
    }

    // The method writes every element: what was in the span before does not matter.
    [Fact]
    public void Every_element_of_the_span_is_written()
    {
        var breaks = new BreakOpportunity[4];
        Array.Fill(breaks, BreakOpportunity.Mandatory);

        LineBreaker.FindBreaks("a b", breaks);

        // a|space: LB7. space|b: LB18. The start (LB2) and the position inside "a b" that is no break are written as well.
        Assert.Equal(
            [BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Allowed, BreakOpportunity.Mandatory],
            breaks);
    }

    [Fact]
    public void Every_element_of_the_span_is_written_for_a_long_text()
    {
        var text = new string('a', 5000);
        var breaks = new BreakOpportunity[text.Length + 1];
        Array.Fill(breaks, BreakOpportunity.Allowed);

        LineBreaker.FindBreaks(text, breaks);

        Assert.Equal("5000M", Describe(breaks));
    }

    [Fact]
    public void Positions_are_relative_to_the_start_of_the_span()
    {
        var breaks = new BreakOpportunity[4];

        LineBreaker.FindBreaks("xxa bxx".AsSpan(2, 3), breaks);

        Assert.Equal("2 3M", Describe(breaks));
    }

    // LB2: no break at the start of the text, whatever the first character is (a contingent break, a space, a zero width
    // space would give one after it).
    [Theory]
    [InlineData(" a", "1 2M")]
    [InlineData("\uFFFCa", "1 2M")]
    [InlineData("\u200Ba", "1 2M")]
    [InlineData("\u4E2D\u4E2D", "1 2M")]
    public void The_start_of_the_text_is_never_a_break(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
        Assert.Equal(BreakOpportunity.Prohibited, Find(text)[0]);
    }

    // LB3: the end of the text is always a mandatory break, after any character.
    [Theory]
    [InlineData("a")]
    [InlineData("a ")]
    [InlineData("(")]
    [InlineData("\u200D")]
    [InlineData("\u2060")]
    [InlineData("\u00A0")]
    [InlineData("\uD83C\uDDFA")]
    public void The_end_of_the_text_is_always_a_mandatory_break(string text)
    {
        var breaks = Find(text);

        Assert.Equal(BreakOpportunity.Mandatory, breaks[^1]);
    }

    // ---- LB4, LB5, LB6: hard line breaks ----------------------------------------------------------------------------

    [Theory]
    [InlineData("a\u000Bb", "2M 3M")]            // LB4: a vertical tab is BK
    [InlineData("a\u000Cb", "2M 3M")]            // LB4: so is a form feed
    [InlineData("a\u2029b", "2M 3M")]            // LB4: and a paragraph separator
    [InlineData("a\u0085b", "2M 3M")]            // LB5: NEL is NL
    [InlineData("a\rb", "2M 3M")]                // LB5: CR on its own
    [InlineData("a\r\n\r\nb", "3M 5M 6M")]       // LB5: CR x LF; the break comes after the LF
    [InlineData("\n\n", "1M 2M")]                // LB5: after each LF, whatever follows
    [InlineData("\r", "1M")]                     // the end of the text
    [InlineData("\r\r", "1M 2M")]                // CR is not followed by LF here
    [InlineData("\n\r", "1M 2M")]                // LF CR is two line ends, not one
    [InlineData("\u2028\u2028", "1M 2M")]       // LB4: BK ! even before BK
    [InlineData("a\u2028 b", "2M 3 4M")]         // LB4 comes before LB7: the break is there although a space follows
    [InlineData("a \nb", "3M 4M")]               // LB6: no break before LF, the one after it is mandatory
    [InlineData("a\u200D\nb", "3M 4M")]          // LB6 holds although a zero width joiner is in front of the LF
    public void Hard_line_breaks_are_mandatory_and_never_come_before_the_character_that_ends_the_line(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB7, LB8, LB8a: spaces, zero width space and zero width joiner --------------------------------------------

    [Theory]
    [InlineData("a  b", "3 4M")]                 // LB7: no break before a space; LB18: one after the last of them
    [InlineData("a\u200Bb", "2 3M")]             // LB7: no break before ZW; LB8: one after it
    [InlineData("a\u200B b", "3 4M")]            // LB8: after ZW and the spaces that follow it
    [InlineData("a\u200B!", "2 3M")]             // LB8 comes before LB13: the exclamation mark does not hold the break back
    [InlineData("a\u200B !", "3 4M")]            // ... and neither does it after a space
    [InlineData("a\u200B\u200Bb", "3 4M")]       // LB7: no break between two ZW
    [InlineData("\u200B", "1M")]
    [InlineData("\u200B\n", "2M")]               // LB6 comes before LB8
    public void Spaces_and_zero_width_spaces(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB8a: no break after a zero width joiner, whatever follows (except what the rules above it decide).
    [Theory]
    [InlineData("\u4E2D\u200D\u4E2D", "3M")]      // the ZWJ belongs to the ideograph (LB9), nothing follows it that a break could use
    [InlineData("a \u200Db", "2 4M")]             // after a space the ZWJ is a letter of its own (LB10); no break after it
    [InlineData("\u200D\u4E2D", "2M")]            // at the start of the text it is no combining mark's base either
    [InlineData("\u4E2D\u200D", "2M")]
    [InlineData("a\u200D b", "3 4M")]             // LB7: no break before the space, one after it
    public void A_zero_width_joiner_holds_back_the_break_after_it(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB9, LB10: combining marks ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\u4E2D\u0301\u4E2D", "2 3M")]      // LB9: the mark belongs to the ideograph, the break comes after it
    [InlineData("a\u0301 b", "3 4M")]             // LB9: it is part of the "a", the space follows (LB7)
    [InlineData("(\u0301 a", "4M")]               // LB9: "(" and its mark are one OP; LB14 holds the break back after the space
    [InlineData("\u4E2D\u0301\u0301\u4E2D", "3 4M")]   // two marks
    [InlineData("\u4E2D\u200D\u0301\u4E2D", "3 4M")]   // a ZWJ is a mark (LB9) and a mark after it is one as well; the last one is a mark, not a ZWJ
    [InlineData("\u4E2D\u200D\u4E2D", "3M")]        // ... but a ZWJ that is the last character of the sequence holds the break back (LB8a)
    [InlineData(" \u0301a", "1 3M")]              // LB10: after a space a mark is a letter; LB18 breaks before it, LB28 holds the "a" to it
    [InlineData("\u0301a", "2M")]                 // LB10: at the start of the text it is a letter
    [InlineData("\n\u0301", "1M 2M")]             // LB10: after a hard line break as well
    [InlineData("a\u200B\u0301b", "2 4M")]        // LB10: after ZW (LB8 breaks there) it is a letter; LB28
    [InlineData("\uFFFC\u0301b", "2 3M")]         // LB9: a mark belongs to a contingent break (CB) as to any base but the six; LB20 breaks after the sequence
    [InlineData("\u4E2D\u0001\u4E2D", "2 3M")]    // LB9: most control characters are CM, so they belong to the character before them
    public void Combining_marks_follow_their_base_and_stand_alone_as_letters_otherwise(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // The properties other than the class that the rules use (here: whether a character is East Asian, LB19a) are those
    // of the base character, and a mark that is left over has those of the letter A (LB10), which is not East Asian. The
    // mark U+3099 is wide (East_Asian_Width W), U+0301 is not; the ideograph U+4E2D is wide, "a" is not.
    [Theory]
    [InlineData("\u3099\u201C\u4E2D", "3M")]          // a mark on its own is "A", not wide: no break before the quotation mark
    [InlineData(" \u3099\u201C\u4E2D", "1 4M")]        // ... also after a space, which gives a break before the mark
    [InlineData("\u4E2D\u0301\u201C\u4E2D", "2 4M")]   // a mark on an ideograph does not change that the sequence is wide: a break before the quotation mark
    [InlineData("a\u3099\u201C\u4E2D", "4M")]          // a wide mark on a narrow base does not make the sequence wide
    public void Combining_marks_take_the_properties_of_their_base_or_of_the_letter_A(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB11, LB12, LB12a: word joiner and no-break characters --------------------------------------------------------

    [Theory]
    [InlineData("a\u2060b", "3M")]                // LB11: no break before or after a word joiner
    [InlineData("\u4E2D\u2060\u4E2D", "3M")]
    [InlineData("\u4E2D \u2060", "3M")]            // LB11 comes before LB18: none before a word joiner even after a space
    [InlineData("\u2060 \u4E2D", "2 3M")]          // ... but one after a space that follows it
    [InlineData("\u4E2D\u00A0\u4E2D", "3M")]      // LB12 and LB12a: none on either side of a no-break space
    [InlineData("a\u00A0 b", "3 4M")]
    [InlineData("a \u00A0b", "2 4M")]             // LB12a: but the one after a space stays
    [InlineData("a\t\u00A0b", "2 4M")]            // ... and after a break-after character (BA)
    [InlineData("a-\u00A0b", "2 4M")]             // ... and after a hyphen (HY)
    [InlineData("a\u2010\u00A0b", "2 4M")]        // ... and after a hyphen of the class HH
    public void No_break_characters(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB13, LB14: closing and opening punctuation ---------------------------------------------------------------

    [Theory]
    [InlineData("\u4E2D!\u4E2D", "2 3M")]          // LB13: none before an exclamation mark (EX) ...
    [InlineData("\u4E2D)\u4E2D", "2 3M")]          // ... a closing parenthesis (CP) ...
    [InlineData("\u4E2D\u3002\u4E2D", "2 3M")]    // ... a closing punctuation (CL) ...
    [InlineData("\u4E2D/\u4E2D", "2 3M")]          // ... or a solidus (SY)
    [InlineData("\u4E2D \u3002", "3M")]           // ... even after a space
    [InlineData("a !", "3M")]
    public void No_break_before_closing_punctuation(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("( a", "3M")]                      // LB14: none after "(", even if a space follows
    [InlineData("((  a", "5M")]
    [InlineData("\u4E2D( \u4E2D", "1 4M")]         // the one before the "(" stays
    public void No_break_after_opening_punctuation(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB15a to LB15d: quotation marks, and the separators ---------------------------------------------------------

    // LB15a: after an initial quotation mark (QU of the class Pi) that follows the start of the text, a space, an opening
    // punctuation, another quotation mark, a no-break character, a zero width space or a line end, no break, even after spaces.
    [Theory]
    [InlineData("\u201C a", "3M")]                // at the start of the text
    [InlineData("a \u201Cb", "2 4M")]             // after a space
    [InlineData("\u201C\u201C a", "4M")]          // after another quotation mark
    [InlineData("\u00A0\u201C a", "4M")]          // after a no-break space
    [InlineData("\u200B\u201C a", "1 4M")]        // after a zero width space (LB8 puts a break before the mark)
    [InlineData("\n\u201C a", "1M 4M")]           // after a line end
    [InlineData("\r\u201C a", "1M 4M")]           // ... CR
    [InlineData("\u0085\u201C a", "1M 4M")]        // ... NL
    [InlineData("\u000B\u201C a", "1M 4M")]        // ... BK
    [InlineData("(\u201C a", "4M")]               // after an opening punctuation
    [InlineData("a\u201C b", "3 4M")]             // not after a letter: the space after the mark gives a break
    [InlineData(")\u201C a", "3 4M")]             // not after a closing parenthesis
    [InlineData("\u00AB a \u00BB", "5M")]         // guillemet a guillemet with the spaces inside: the whole is held together (LB15a and LB15b)
    public void No_break_after_an_initial_quotation_mark_that_starts_a_quotation(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB15b: no break before a final quotation mark (QU of the class Pf) that is followed by a space, a closing character, a
    // quotation mark, a line end or the end of the text, even after spaces.
    [Theory]
    [InlineData("a \u201D", "3M")]                // at the end of the text
    [InlineData("a \u201Db", "2 4M")]             // followed by a letter, the break before the mark stays (the one after it does not: LB19a)
    [InlineData("a \u201D b", "4 5M")]            // followed by a space
    [InlineData("a \u201D\u00A0b", "5M")]         // followed by a no-break character
    [InlineData("a \u201D\u2060b", "5M")]         // followed by a word joiner
    [InlineData("a \u201D)", "4M")]               // followed by a closing parenthesis
    public void No_break_before_a_final_quotation_mark_that_ends_a_quotation(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB15b in full: one case for each class that may follow the final quotation mark. The text is a letter, a space, the
    // quotation mark and the character: LB15b holds the break back before the mark although a space is in front of it, and
    // the rules for the character that follows hold back the break after the mark, so nothing is left but the end.
    [Theory]
    [InlineData(" ")]             // SP
    [InlineData("\u00A0")]        // GL
    [InlineData("\u2060")]        // WJ
    [InlineData("\u3002")]        // CL
    [InlineData("\u201D")]        // QU
    [InlineData(")")]             // CP
    [InlineData("!")]             // EX
    [InlineData(",")]             // IS
    [InlineData("/")]             // SY
    [InlineData("\u000B")]        // BK
    [InlineData("\r")]           // CR
    [InlineData("\n")]           // LF
    [InlineData("\u0085")]        // NL
    [InlineData("\u200B")]        // ZW
    public void A_final_quotation_mark_before_these_characters_holds_the_break_back_even_after_a_space(string follower)
    {
        Assert.Equal("4M", Breaks("a \u201D" + follower));
    }

    // ... and before any other class the break before the mark is there (LB18), and the one after it is held back by LB19a.
    [Theory]
    [InlineData("b")]             // AL
    [InlineData("1")]             // NU
    [InlineData("(")]             // OP
    public void A_final_quotation_mark_before_other_characters_leaves_the_break_after_the_space(string follower)
    {
        Assert.Equal("2 4M", Breaks("a \u201D" + follower));
    }

    // LB15c: a break before a decimal mark that follows a space ("subtract .5"); LB15d: otherwise none before IS, even after spaces.
    [Theory]
    [InlineData("a .5", "2 4M")]
    [InlineData("a ,b", "4M")]
    [InlineData("\u4E2D ,\u4E2D", "3 4M")]
    [InlineData("1 ,2", "2 4M")]
    [InlineData("\u4E2D,\u4E2D", "2 3M")]
    public void Separators_hold_back_the_break_before_them_unless_a_number_follows_after_a_space(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB16, LB17: closing punctuation and dashes before what must not start a line ---------------------------------

    [Theory]
    [InlineData("a)  \u203C", "5M")]               // LB16: CP, spaces, NS: none before the NS, even after the spaces
    [InlineData("\u3002 \u203C", "3M")]             // ... for a CL
    [InlineData("a  \u203C", "3 4M")]             // after letters the space gives a break before it (LB18 before LB21)
    public void No_break_before_a_nonstarter_after_closing_punctuation(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("a\u2014 \u2014b", "1 4 5M")]       // LB17: B2, space, B2: none between them ...
    [InlineData("\u2014\u2014", "2M")]            // ... and none between two directly
    [InlineData("a\u2014\u2014b", "1 3 4M")]
    public void No_break_between_two_em_dashes_even_across_spaces(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB19, LB19a: quotation marks -----------------------------------------------------------------------------------

    // A quotation mark that is neither initial nor final (the plain quotation mark) holds back the break on both sides;
    // so do the initial ones after, and the final ones before, and between non-East-Asian characters all of them do.
    [Theory]
    [InlineData("a\"b", "3M")]                     // LB19: QU that is neither Pi nor Pf, both sides
    [InlineData("\u4E2D\"\u4E2D", "3M")]           // ... and the East Asian context does not matter for it
    [InlineData("a\u201Cb\u201Dc", "5M")]         // LB19a: Pi and Pf between non-East-Asian characters
    [InlineData("\u4E2D\u201C\u4E2D\u201D\u4E2D", "1 4 5M")]   // East Asian on both sides: a break before the Pi and after the Pf
    [InlineData("\u201C\u4E2D", "2M")]            // none after a Pi, East Asian context or not (LB19)
    [InlineData("\u4E2D\u201Ca", "3M")]           // none before a Pi when a non-East-Asian character follows it (LB19a)
    [InlineData("\u4E2D\u201C", "2M")]            // ... or the end of the text
    [InlineData("\u201D\u4E2D", "2M")]            // none after a Pf at the start of the text (LB19a)
    [InlineData("\u4E2D\u201D\u4E2D", "2 3M")]    // none before a Pf (LB19), one after it between East Asian characters
    [InlineData("\u4E2D\u201Da", "3M")]           // none after a Pf when a non-East-Asian character follows it, whatever is before (LB19a)
    [InlineData("\uFF71\u201C\u4E2D", "1 3M")]    // a halfwidth character (H) is East Asian
    [InlineData("\u00A7\u201C\u4E2D", "3M")]      // an ambiguous one (A) is not
    public void Quotation_marks(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB20, LB20a, LB21, LB21a, LB21b, LB22: breaks and no-breaks around hyphens and others ------------------------------

    [Theory]
    [InlineData("a\uFFFCb", "1 2 3M")]            // LB20: a break before and after a contingent break (CB)
    [InlineData("\uFFFC", "1M")]
    public void Contingent_breaks(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB20a: no break after a hyphen at the start of a word (after the start of the text, a space, a line end, a zero width
    // space, a contingent break or a no-break character) when a letter follows.
    [Theory]
    [InlineData("a -b", "2 4M")]
    [InlineData("-b", "2M")]
    [InlineData("a \u2010b", "2 4M")]
    [InlineData("\n-b", "1M 3M")]
    [InlineData("\r-b", "1M 3M")]
    [InlineData("\u000B-b", "1M 3M")]
    [InlineData("\u0085-b", "1M 3M")]
    [InlineData("\u200B-b", "1 3M")]
    [InlineData("\u00A0-b", "3M")]
    [InlineData("\uFFFC-b", "1 3M")]
    [InlineData("\u05D0 -\u05D1", "2 4M")]
    [InlineData("a\u2010b", "2 3M")]              // not at the start of a word: a break after the hyphen
    public void No_break_after_a_hyphen_at_the_start_of_a_word(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("a\tb", "2 3M")]                   // LB21: none before BA ...
    [InlineData("a|b", "2 3M")]
    [InlineData("a-b", "2 3M")]                    // ... HY ...
    [InlineData("a\u2010b", "2 3M")]               // ... HH ...
    [InlineData("a\u203C", "2M")]                  // ... NS
    [InlineData("a\u00B4b", "1 3M")]               // LB21: none after BB
    public void No_break_before_a_break_after_character_and_after_a_break_before_character(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("\u05D0-a", "3M")]                // LB21a: HL HY, then not an HL: none
    [InlineData("\u05D0\u2010a", "3M")]
    [InlineData("\u05D0-\u05D1", "2 3M")]          // ... but a break when an HL follows
    [InlineData("a-b", "2 3M")]                    // ... and nothing like it for other letters
    public void No_break_after_a_hebrew_letter_and_a_hyphen(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("a/\u05D0", "3M")]                // LB21b: SY x HL
    [InlineData("a/b", "2 3M")]
    [InlineData("a\u2026b", "2 3M")]               // LB22: none before an ellipsis (IN)
    [InlineData("\u4E2D\u2026", "2M")]
    public void Solidus_before_hebrew_and_leaders(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB23, LB23a, LB24: letters, numbers, prefixes and postfixes -----------------------------------------------------

    [Theory]
    [InlineData("a1", "2M")]                       // LB23
    [InlineData("1a", "2M")]
    [InlineData("\u05D01", "2M")]
    [InlineData("1\u05D0", "2M")]
    [InlineData("$\u4E2D", "2M")]                  // LB23a: PR x ID
    [InlineData("\u4E2D%", "2M")]                  // ID x PO
    [InlineData("$\u261D", "2M")]                  // PR x EB
    [InlineData("\u261D%", "2M")]                  // EB x PO
    [InlineData("$\uD83C\uDFFB", "3M")]            // PR x EM
    [InlineData("$a", "2M")]                       // LB24
    [InlineData("%a", "2M")]
    [InlineData("a$", "2M")]
    [InlineData("a%", "2M")]
    [InlineData("$\u05D0", "2M")]
    [InlineData("\u05D0%", "2M")]
    public void Letters_numbers_prefixes_and_postfixes(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB25: numbers -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1,000.00%", "9M")]                // NU (SY|IS)* x PO
    [InlineData("1,/.2", "5M")]                    // NU (SY|IS)* x NU
    [InlineData("1,%", "3M")]                      // NU IS x PO (LB25 and LB15d)
    [InlineData("1/$", "3M")]                      // NU SY x PR
    [InlineData("(1,000)%", "8M")]                 // NU (SY|IS)* CP x PO
    [InlineData("1)%", "3M")]
    [InlineData("1\u3002%", "3M")]                 // NU CL x PO
    [InlineData("1)$", "3M")]                      // NU CP x PR
    [InlineData("1\u3002$", "3M")]                 // NU CL x PR
    [InlineData("a)%", "2 3M")]                    // without a number before the closing punctuation there is a break
    [InlineData("a\u3002%", "2 3M")]
    [InlineData("1 %", "2 3M")]                    // a space ends the number
    [InlineData("$ 1", "2 3M")]
    [InlineData("1 ,2", "2 4M")]                   // LB15c: a decimal mark after a space may start a line
    [InlineData("1)/%", "3 4M")]                   // NU CP SY is no longer a number that ends in NU (SY | IS)* CP: a break before the postfix
    [InlineData("1),%", "3 4M")]                   // ... with IS as well
    [InlineData("1\u30022", "2 3M")]               // CL, unlike CP (LB30), does not hold a digit after it: a break
    public void Numbers_with_separators_prefixes_and_postfixes(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    [Theory]
    [InlineData("$(1)", "4M")]                     // PR x OP NU
    [InlineData("$(a)", "1 4M")]                   // an opening parenthesis that is not followed by a number
    [InlineData("$(.5)", "5M")]                    // PR x OP IS NU
    [InlineData("$(.a)", "1 5M")]
    [InlineData("%(1", "3M")]                      // PO x OP NU
    [InlineData("%(.5", "4M")]                     // PO x OP IS NU
    [InlineData("a-1", "3M")]                      // HY x NU
    [InlineData("a-b", "2 3M")]
    [InlineData(".5", "2M")]                       // IS x NU
    [InlineData("a,1", "3M")]
    [InlineData("1/2", "3M")]                      // inside a number: NU SY x NU
    [InlineData("a/2", "2 3M")]                    // a solidus that no number comes before does not hold back the break after it
    public void Numbers_that_start_after_prefixes_and_signs(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB26, LB27: Hangul -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\u1100\u1100")]       // JL x JL
    [InlineData("\u1100\u1161")]       // JL x JV
    [InlineData("\u1100\uAC00")]       // JL x H2
    [InlineData("\u1100\uAC01")]       // JL x H3
    [InlineData("\u1161\u1161")]       // JV x JV
    [InlineData("\u1161\u11A8")]       // JV x JT
    [InlineData("\uAC00\u1161")]       // H2 x JV
    [InlineData("\uAC00\u11A8")]       // H2 x JT
    [InlineData("\uAC01\u11A8")]       // H3 x JT
    [InlineData("\u11A8\u11A8")]       // JT x JT
    [InlineData("\u1100%")]             // LB27: JL x PO
    [InlineData("\uAC00%")]             // H2 x PO
    [InlineData("\u11A8%")]             // JT x PO
    [InlineData("$\u1100")]             // PR x JL
    [InlineData("$\uAC00")]             // PR x H2
    public void Hangul_jamo_and_syllables_that_belong_together(string text)
    {
        Assert.Equal("2M", Breaks(text));
    }

    [Theory]
    [InlineData("\u11A8\u1100")]       // JT JL
    [InlineData("\u1161\u1100")]       // JV JL
    [InlineData("\uAC00\uAC00")]       // H2 H2
    [InlineData("\u1100\u11A8")]       // JL JT
    [InlineData("%\u1100")]             // PO JL
    public void Hangul_jamo_and_syllables_that_do_not_belong_together(string text)
    {
        Assert.Equal("1 2M", Breaks(text));
    }

    // ---- LB28, LB28a, LB29, LB30: letters, Indic aksara, separators and parentheses -----------------------------------------

    [Theory]
    [InlineData("ab", "2M")]                       // LB28
    [InlineData("a\u05D0", "2M")]
    [InlineData("a.b", "3M")]                      // LB29: IS x AL
    [InlineData("a.\u05D0", "3M")]
    [InlineData("a(", "2M")]                       // LB30: AL x OP
    [InlineData("1(", "2M")]
    [InlineData("\u05D0(", "2M")]
    [InlineData("a\u3008", "1 2M")]                // ... unless the opening punctuation is East Asian
    [InlineData("a\uFF08", "1 2M")]
    [InlineData(")a", "2M")]                       // LB30: CP x AL
    [InlineData(")1", "2M")]
    [InlineData(")\u05D0", "2M")]
    public void Letters_and_parentheses(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // LB28a: the Indic aksara. AP is U+11003 (a surrogate pair), AK U+1B05, AS U+1B50, VI U+1B44 and VF U+1BF2.
    [Theory]
    [InlineData("\uD804\uDC03\u1B05", "3M")]          // AP x AK
    [InlineData("\uD804\uDC03\u1B50", "3M")]          // AP x AS
    [InlineData("\uD804\uDC03a", "2 3M")]            // AP before a letter: a break
    [InlineData("\u1B05\u1B05", "1 2M")]            // AK AK has no rule on its own
    [InlineData("\u1B05\u1B44", "2M")]              // AK x VI
    [InlineData("\u1B05\u1BF2", "2M")]              // AK x VF
    [InlineData("\u1B50\u1B44", "2M")]              // AS x VI
    [InlineData("\u25CC\u1B44", "2M")]              // a dotted circle counts as an AK
    [InlineData("a\u1B44", "1 2M")]                  // ... a letter does not
    [InlineData("\u1B05\u1B44\u1B05", "3M")]        // AK VI x AK
    [InlineData("\u25CC\u1B44\u25CC", "3M")]
    [InlineData("\u1B05\u1B44\u1B50", "2 3M")]      // ... but not x AS
    [InlineData("\u1B05\u1B05\u1BF2", "3M")]        // AK x AK VF
    [InlineData("\u1B05\u1B50\u1BF2", "3M")]
    [InlineData("\u1B05\u25CC", "1 2M")]            // AK dotted circle without a VF after: a break
    [InlineData("a\u1B44\u1B05", "1 2 3M")]          // VI after a letter is no (AK | dotted circle | AS) VI: breaks on both sides
    [InlineData("\u1B44\u1B05", "1 2M")]            // ... nor is a VI at the start of the text
    public void Indic_aksara(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB30a: regional indicators ----------------------------------------------------------------------------------

    private const string FlagA = "\uD83C\uDDFA\uD83C\uDDF8";   // U+1F1FA U+1F1F8
    private const string FlagB = "\uD83C\uDDEC\uD83C\uDDE7";   // U+1F1EC U+1F1E7
    private const string FlagC = "\uD83C\uDDEB\uD83C\uDDF7";   // U+1F1EB U+1F1F7
    private const string LoneIndicator = "\uD83C\uDDEC";

    [Theory]
    [InlineData(FlagA + FlagB + FlagC, "4 8 12M")]        // pairs of regional indicators: a break between pairs only
    [InlineData("a" + FlagA, "1 5M")]                      // a break between the letter and the first indicator
    [InlineData(FlagA + LoneIndicator, "4 6M")]            // an odd one at the end belongs to no pair
    [InlineData("\uD83C\uDDFA\u0301\uD83C\uDDF8", "5M")]   // a combining mark does not interrupt a pair
    [InlineData(FlagA + "a" + FlagB, "4 5 9M")]          // a letter between flags starts the counting again
    [InlineData(LoneIndicator + "a" + FlagA, "2 3 7M")]   // ... also after an odd run: the letter ends it
    public void Regional_indicators_form_pairs(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB30b: emoji modifiers --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\u261D\uD83C\uDFFB", "3M")]            // EB x EM
    [InlineData("a\uD83C\uDFFB", "1 3M")]               // a letter is not a base for a modifier
    [InlineData("\uD83D\uDE00\uD83C\uDFFB", "2 4M")]  // nor is an emoji that is not an EB (U+1F600 is ID)
    [InlineData("\uD83F\uDC00\uD83C\uDFFB", "4M")]    // an unassigned code point of the pictographic ranges (U+1FC00) may become one
    public void Emoji_modifiers_follow_emoji_bases(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- LB1: the classes that depend on the data ---------------------------------------------------------------------

    [Theory]
    [InlineData("a\u00A7b", "3M")]                  // AI is AL
    [InlineData("1\u00A7", "2M")]                   // ... also for the rules about numbers (LB23)
    [InlineData("a\u0378b", "3M")]                  // XX (an unassigned code point) is AL
    [InlineData("\u4E2D\u0378", "1 2M")]
    [InlineData("\u4E2D\u0E34\u4E2D", "2 3M")]      // SA that is a nonspacing mark (Mn) is a combining mark (CM): LB9
    [InlineData("\u4E2D\u102B\u4E2D", "2 3M")]      // ... so is one that is a spacing mark (Mc)
    [InlineData("\u4E2D\u0E01\u4E2D", "1 2 3M")]    // SA that is a letter (Lo) is AL
    [InlineData("\u4E2D\u3041", "2M")]              // CJ is NS: LB21 holds the break back before it
    [InlineData("\u4E2D\u3042", "1 2M")]            // ... where an ideograph-like letter has one
    public void Classes_that_the_algorithm_resolves(string text, string expected)
    {
        Assert.Equal(expected, Breaks(text));
    }

    // ---- surrogates ----------------------------------------------------------------------------------------------------

    // A surrogate pair is one character and there is no break inside it; a surrogate that is not part of a pair is a
    // character of the class SG, which LB1 resolves to AL.
    [Fact]
    public void A_surrogate_pair_is_never_split()
    {
        // U+20000 twice (ID): a break between them, none inside either of them.
        Assert.Equal("2 4M", Breaks("\uD840\uDC00\uD840\uDC00"));
        Assert.Equal("1 3 4M", Breaks("a\uD83D\uDE00b"));
    }

    [Fact]
    public void An_unpaired_surrogate_is_a_letter()
    {
        Assert.Equal("3M", Breaks("a\uD800b"));            // AL AL AL
        Assert.Equal("2M", Breaks("\uDC00a"));
        Assert.Equal("2M", Breaks("a\uD83D"));             // a high surrogate at the end
        Assert.Equal("2M", Breaks("\uDE00\uD83D"));        // a low one in front of a high one: two characters
        Assert.Equal("1 3M", Breaks("\uD83D\uD83D\uDE00")); // an unpaired high surrogate, then a pair (ID)
        Assert.Equal("1 2M", Breaks("\u4E2D\uD800"));       // an ideograph, then a letter
    }

    // ---- the shared sample texts ---------------------------------------------------------------------------------------

    // The breaks of the texts of the tests, worked out from the words and the spaces: a break after each space.
    [Fact]
    public void The_shared_sample_texts_break_after_their_spaces()
    {
        Assert.Equal(39, TestText.Turkish.Length);
        Assert.Equal("7 16 23 30 37 39M", Breaks(TestText.Turkish));

        Assert.Equal(32, TestText.MixedParagraph.Length);
        Assert.Equal("10 15 21 29 32M", Breaks(TestText.MixedParagraph));

        Assert.Equal(29, TestText.RtlParagraph.Length);
        Assert.Equal("4 12 17 20 26 29M", Breaks(TestText.RtlParagraph));

        Assert.Equal(18, TestText.ArabicNoLigature.Length);
        Assert.Equal("5 11 18M", Breaks(TestText.ArabicNoLigature));

        // Nine ideographs: a break between any two.
        Assert.Equal(9, TestText.Chinese.Length);
        Assert.Equal("1 2 3 4 5 6 7 8 9M", Breaks(TestText.Chinese));
    }

    // ---- the characters of the cases ------------------------------------------------------------------------------------

    // The cases above name rules and use characters by their class. This is the list of the characters and the classes
    // they are of in the data of Unicode 17.0.0 (LineBreak.txt), so that a case cannot stay green because a character
    // that stood for a class is of another one.
    [Theory]
    [InlineData(0x4E2D, "ID")]
    [InlineData(0x0028, "OP")]
    [InlineData(0x0029, "CP")]
    [InlineData(0x3002, "CL")]
    [InlineData(0x0021, "EX")]
    [InlineData(0x002F, "SY")]
    [InlineData(0x002E, "IS")]
    [InlineData(0x0022, "QU")]
    [InlineData(0x201C, "QU")]
    [InlineData(0x201D, "QU")]
    [InlineData(0x00AB, "QU")]
    [InlineData(0x00BB, "QU")]
    [InlineData(0x00A0, "GL")]
    [InlineData(0x0009, "BA")]
    [InlineData(0x007C, "BA")]
    [InlineData(0x002D, "HY")]
    [InlineData(0x2010, "HH")]
    [InlineData(0x00B4, "BB")]
    [InlineData(0x2014, "B2")]
    [InlineData(0xFFFC, "CB")]
    [InlineData(0x200B, "ZW")]
    [InlineData(0x200D, "ZWJ")]
    [InlineData(0x2060, "WJ")]
    [InlineData(0x3041, "CJ")]
    [InlineData(0x3042, "ID")]
    [InlineData(0x203C, "NS")]
    [InlineData(0x2026, "IN")]
    [InlineData(0x0031, "NU")]
    [InlineData(0x0024, "PR")]
    [InlineData(0x0025, "PO")]
    [InlineData(0x1100, "JL")]
    [InlineData(0x1161, "JV")]
    [InlineData(0x11A8, "JT")]
    [InlineData(0xAC00, "H2")]
    [InlineData(0xAC01, "H3")]
    [InlineData(0x1F1E6, "RI")]
    [InlineData(0x261D, "EB")]
    [InlineData(0x1F3FB, "EM")]
    [InlineData(0x1F600, "ID")]
    [InlineData(0x20000, "ID")]
    [InlineData(0x05D0, "HL")]
    [InlineData(0x1B05, "AK")]
    [InlineData(0x1B50, "AS")]
    [InlineData(0x11003, "AP")]
    [InlineData(0x1B44, "VI")]
    [InlineData(0x1BF2, "VF")]
    [InlineData(0x25CC, "AL")]
    [InlineData(0x0E01, "SA")]
    [InlineData(0x0E34, "SA")]
    [InlineData(0x102B, "SA")]
    [InlineData(0x00A7, "AI")]
    [InlineData(0x0378, "XX")]
    [InlineData(0xD800, "SG")]
    [InlineData(0x0301, "CM")]
    [InlineData(0x0001, "CM")]
    [InlineData(0x3099, "CM")]
    [InlineData(0xFF71, "ID")]
    [InlineData(0x0085, "NL")]
    [InlineData(0x000B, "BK")]
    [InlineData(0x2028, "BK")]
    [InlineData(0x000D, "CR")]
    [InlineData(0x000A, "LF")]
    [InlineData(0x0020, "SP")]
    [InlineData(0x1FC00, "ID")]
    public void The_sample_characters_have_the_classes_the_cases_assume(int codePoint, string expected)
    {
        Assert.Equal(expected, UnicodeProperties.GetLineBreakClass(codePoint).ToString());
    }

    // The other properties that the cases lean on: quotation marks are initial (Pi) or final (Pf); the ideograph and the
    // angle brackets are East Asian (W, F), the quotation marks and the Latin letters are not; the Thai and Myanmar signs
    // that LB1 turns into combining marks are Mn and Mc; the code point in the pictographic range is unassigned, and
    // the emoji of the other case (U+1F600) is assigned.
    [Fact]
    public void The_sample_characters_have_the_properties_the_cases_assume()
    {
        Assert.Equal(UnicodeCategory.InitialQuotePunctuation, UnicodeProperties.GetGeneralCategory(0x201C));
        Assert.Equal(UnicodeCategory.FinalQuotePunctuation, UnicodeProperties.GetGeneralCategory(0x201D));
        Assert.Equal(UnicodeCategory.InitialQuotePunctuation, UnicodeProperties.GetGeneralCategory(0x00AB));
        Assert.Equal(UnicodeCategory.FinalQuotePunctuation, UnicodeProperties.GetGeneralCategory(0x00BB));
        Assert.Equal(UnicodeCategory.OtherPunctuation, UnicodeProperties.GetGeneralCategory(0x0022));
        Assert.Equal(UnicodeCategory.NonSpacingMark, UnicodeProperties.GetGeneralCategory(0x0E34));
        Assert.Equal(UnicodeCategory.SpacingCombiningMark, UnicodeProperties.GetGeneralCategory(0x102B));
        Assert.Equal(UnicodeCategory.OtherLetter, UnicodeProperties.GetGeneralCategory(0x0E01));
        Assert.Equal(UnicodeCategory.OtherNotAssigned, UnicodeProperties.GetGeneralCategory(0x1FC00));
        Assert.True(UnicodeProperties.IsExtendedPictographic(0x1FC00));
        Assert.True(UnicodeProperties.IsExtendedPictographic(0x1F600));
        Assert.Equal(UnicodeCategory.OtherSymbol, UnicodeProperties.GetGeneralCategory(0x1F600));

        Assert.Equal(EastAsianWidth.W, UnicodeProperties.GetEastAsianWidth(0x4E2D));
        Assert.Equal(EastAsianWidth.W, UnicodeProperties.GetEastAsianWidth(0x3008));
        Assert.Equal(EastAsianWidth.F, UnicodeProperties.GetEastAsianWidth(0xFF08));
        Assert.Equal(EastAsianWidth.A, UnicodeProperties.GetEastAsianWidth(0x201C));
        Assert.Equal(EastAsianWidth.Na, UnicodeProperties.GetEastAsianWidth(0x0028));
        Assert.Equal(EastAsianWidth.Na, UnicodeProperties.GetEastAsianWidth(0x0061));
        Assert.Equal(EastAsianWidth.W, UnicodeProperties.GetEastAsianWidth(0x3099));
        Assert.Equal(EastAsianWidth.A, UnicodeProperties.GetEastAsianWidth(0x0301));
        Assert.Equal(EastAsianWidth.H, UnicodeProperties.GetEastAsianWidth(0xFF71));
        Assert.Equal(EastAsianWidth.A, UnicodeProperties.GetEastAsianWidth(0x00A7));
    }

    // LB30 does not hold a break after a closing parenthesis (CP) that is East Asian. There is none in Unicode 17.0.0, so no
    // case of the conformance file or of this file can show that the exception is in the code. This test says that none
    // can: it looks at every code point. If a later version of the data has one, the test fails, and a case for LB30 is
    // due.
    [Fact]
    public void No_closing_parenthesis_is_East_Asian_so_the_exception_of_LB30_cannot_be_seen_in_the_data()
    {
        var eastAsianClosingParentheses = new List<string>();
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (UnicodeProperties.GetLineBreakClass(codePoint) == LineBreakClass.CP
                && UnicodeProperties.GetEastAsianWidth(codePoint) is EastAsianWidth.F or EastAsianWidth.W or EastAsianWidth.H)
            {
                eastAsianClosingParentheses.Add(codePoint.ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        Assert.Empty(eastAsianClosingParentheses);
    }

    // ---- the size of the text and threads --------------------------------------------------------------------------------

    // Short texts and long ones take different ways through the method (a short one needs no array from the pool); the
    // result must not depend on the way. "a a a ...": a break before each letter but the first, the end last.
    [Fact]
    public void The_result_does_not_depend_on_the_length_of_the_text()
    {
        for (var length = 1; length <= 700; length++)
        {
            var text = string.Concat(Enumerable.Repeat("a ", (length + 1) / 2))[..length];
            var expected = new StringBuilder();
            for (var position = 2; position < length; position += 2)
            {
                expected.Append(position.ToString(CultureInfo.InvariantCulture)).Append(' ');
            }

            expected.Append(length.ToString(CultureInfo.InvariantCulture)).Append('M');

            Assert.True(expected.ToString() == Breaks(text), $"length {length}: expected {expected}, got {Breaks(text)}");
        }
    }

    [Fact]
    public void Concurrent_calls_give_the_same_result()
    {
        string[] texts =
        [
            TestText.MixedParagraph,
            TestText.RtlParagraph,
            TestText.Turkish,
            TestText.Chinese,
            "a\r\nb 24.300 kg (\u201Cx\u201D) \uD83C\uDDFA\uD83C\uDDF8\uD83C\uDDEC",
            new string('a', 3000) + " " + new string('b', 3000),
        ];
        var expected = texts.Select(Breaks).ToArray();
        var failures = new ConcurrentBag<string>();

        Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var index = i % texts.Length;
            var actual = Breaks(texts[index]);
            if (actual != expected[index])
            {
                failures.Add($"text {index}: {actual}");
            }
        });

        Assert.Empty(failures);
    }

    // ---- hostile input: no recursion, no quadratic time ---------------------------------------------------------------------

    // Each of these would take minutes if a rule that looks back over spaces, over a number or over a run of regional
    // indicators did the looking again for every character. Each is made at two sizes, 10 times apart, and the time for the
    // larger may be at most 25 times the time for the smaller (a linear pass gives about 10, a quadratic one about 100); that
    // holds on a slow machine as on a fast one. Whatever the sizes, a run that is not finished after 20 s fails the test
    // instead of holding up the whole run. The numbers are the breaks that the rules leave, counted by hand for a text of
    // `size` characters (a million for the large input): (allowed, mandatory).
    [Theory]
    [InlineData("an opening parenthesis and a million spaces")]
    [InlineData("initial quotation marks and spaces")]
    [InlineData("a million regional indicators")]
    [InlineData("a number with separators")]
    [InlineData("a million combining marks")]
    [InlineData("a zero width space and a million spaces")]
    [InlineData("carriage return and line feed pairs")]
    [InlineData("a million unpaired surrogates")]
    [InlineData("surrogate pairs of ideographs")]
    [InlineData("a million ideographs")]
    [InlineData("words and spaces")]
    public void Hostile_input_is_broken_in_linear_time(string kind)
    {
        (string Text, int Allowed, int Mandatory) Make(int size) => kind switch
        {
            // LB14: nothing after "(" and the spaces that follow it; LB7 before each space. Only the end.
            "an opening parenthesis and a million spaces" => ("(" + new string(' ', size) + "a", 0, 1),

            // LB15a: nothing after an initial quotation mark that follows the start or a space, even across spaces.
            "initial quotation marks and spaces" => (string.Concat(Enumerable.Repeat("\u201C ", size * 2 / 5)) + "a", 0, 1),

            // LB30a: a break after each pair of indicators but the last, which is the end.
            "a million regional indicators" => (string.Concat(Enumerable.Repeat("\uD83C\uDDE6", size / 2)), size / 4 - 1, 1),

            // LB25: "1,1,1,...", one number.
            "a number with separators" => ("1" + string.Concat(Enumerable.Repeat(",1", size / 2)), 0, 1),

            // LB9: one sequence.
            "a million combining marks" => ("a" + new string('\u0301', size), 0, 1),

            // LB8: a break after the zero width space and the spaces, before the exclamation mark.
            "a zero width space and a million spaces" => ("\u200B" + new string(' ', size) + "!", 1, 1),

            // LB5: a mandatory break after each LF, the last one the end.
            "carriage return and line feed pairs" => (string.Concat(Enumerable.Repeat("\r\n", size / 2)), 0, size / 2),

            // LB1: an unpaired surrogate is a letter (SG is AL), and letters are not broken (LB28).
            "a million unpaired surrogates" => (new string('\uD800', size), 0, 1),

            // LB31: a break between any two ideographs, none inside a pair.
            "surrogate pairs of ideographs" => (string.Concat(Enumerable.Repeat("\uD840\uDC00", size / 2)), size / 2 - 1, 1),

            "a million ideographs" => (new string('\u4E2D', size), size - 1, 1),

            // LB18: a break after each space but the last, which is the end.
            "words and spaces" => (string.Concat(Enumerable.Repeat("ab ", size / 4)), size / 4 - 1, 1),

            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var result = LinearTime.AssertLinear(kind, 1_000_000, size => Make(size).Text, Find);

        foreach (var (breaks, size) in new[] { (result.Small, 100_000), (result.Large, 1_000_000) })
        {
            var (text, allowed, mandatory) = Make(size);
            Assert.Equal(text.Length + 1, breaks.Length);
            Assert.Equal(allowed, breaks.Count(b => b == BreakOpportunity.Allowed));
            Assert.Equal(mandatory, breaks.Count(b => b == BreakOpportunity.Mandatory));
        }
    }
}
