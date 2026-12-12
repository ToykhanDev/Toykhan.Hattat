using System.Text;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Fixed cases of the Unicode Bidirectional Algorithm (UAX #9) as BidiResolver and BidiParagraph apply it. Every
/// expected level was worked out by hand from the rules of the report (the rule numbers are named where a case
/// depends on one), not taken from the output of the code. The conformance files are in BidiConformanceTests.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class BidiResolverTests
{
    // Formatting characters.
    private const string Lre = "\u202A";
    private const string Rle = "\u202B";
    private const string Pdf = "\u202C";
    private const string Lro = "\u202D";
    private const string Rlo = "\u202E";
    private const string Lri = "\u2066";
    private const string Rli = "\u2067";
    private const string Fsi = "\u2068";
    private const string Pdi = "\u2069";

    // Letters: Hebrew (Bidi_Class R).
    private const string Alef = "\u05D0";
    private const string Bet = "\u05D1";
    private const string Gimel = "\u05D2";

    private static BidiParagraph Analyze(string text, TextDirection direction) => BidiParagraph.Analyze(text, direction);

    private static string Show(ReadOnlySpan<sbyte> levels) => string.Join(' ', levels.ToArray().Select(level => (int)level));

    // The levels of runs written as (level, count) pairs, as the text "0 0 0 1 1 0".
    private static string Runs(params (int Level, int Count)[] runs) =>
        string.Join(' ', runs.SelectMany(run => Enumerable.Repeat(run.Level, run.Count)));

    // ---- the table of the plan ---------------------------------------------------------------------------------------

    [Fact]
    public void Latin_text_in_an_auto_paragraph_is_level_0()
    {
        var paragraph = Analyze("abc", TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0 0 0", Show(paragraph.Levels));
    }

    [Fact]
    public void Hebrew_text_in_an_auto_paragraph_is_level_1()
    {
        var paragraph = Analyze("אבג", TextDirection.Auto);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal("1 1 1", Show(paragraph.Levels));
    }

    // W7 does not turn the digits into L, because the strong character before them is R, not L. N1 makes the second
    // space R (it is between R and EN, which counts as R), and I1 raises the digits by two levels. The first space is
    // between L and R, so N2 gives it the embedding direction, L.
    [Fact]
    public void Hebrew_between_latin_and_digits_in_a_left_to_right_paragraph()
    {
        var paragraph = Analyze("abc אבג 123", TextDirection.LeftToRight);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal(Runs((0, 4), (1, 4), (2, 3)), Show(paragraph.Levels));
    }

    // The paragraph is right to left (P2, P3). The digits follow R, so they stay EN (W2, W7) and I2 raises them by one;
    // L characters in a right-to-left level go up by one as well; the space between the digits and the Latin word is
    // between EN (R) and L, so N2 gives it the embedding direction.
    [Fact]
    public void Digits_and_latin_after_hebrew_in_an_auto_paragraph()
    {
        var paragraph = Analyze("אבג 123 abc", TextDirection.Auto);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal(Runs((1, 4), (2, 3), (1, 1), (2, 3)), Show(paragraph.Levels));
    }

    // Consignee_ | Arabic 10 characters | _Trading_123. The space after the Arabic word is between R and L (N2: left to
    // right), and the digits follow L, so W7 makes them L.
    [Fact]
    public void Mixed_paragraph_levels()
    {
        var paragraph = Analyze(TestText.MixedParagraph, TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal(Runs((0, 10), (1, 10), (0, 12)), Show(paragraph.Levels));
    }

    // 4821 follows Arabic letters (AL), so W2 makes the digits Arabic numbers (AN), and I2 raises AN by one.
    [Fact]
    public void Rtl_paragraph_levels_with_a_number()
    {
        var paragraph = Analyze(TestText.RtlParagraph, TextDirection.Auto);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal(Runs((1, 12), (2, 4), (1, 13)), Show(paragraph.Levels));
        Assert.Equal("4821", TestText.RtlParagraph.Substring(12, 4));
    }

    // N0: the pair holds R, which is opposite to the embedding direction, but the strong character before the pair
    // is L, so the context is not R and the brackets take the embedding direction (N0 c.2).
    [Fact]
    public void Brackets_around_arabic_in_a_left_to_right_paragraph_take_the_embedding_direction()
    {
        var paragraph = Analyze("a (ب) c", TextDirection.LeftToRight);

        Assert.Equal("0 0 0 1 0 0 0", Show(paragraph.Levels));
    }

    // N0: the pair holds L, opposite to the embedding direction R, and the character before the pair is R, so the
    // brackets are R as well (N0 c.2): level 1, and L4 mirrors them.
    [Fact]
    public void Brackets_around_latin_in_a_right_to_left_paragraph_are_level_1_and_mirrored()
    {
        var paragraph = Analyze("ب (a) ج", TextDirection.RightToLeft);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal("1 1 1 2 1 1 1", Show(paragraph.Levels));
        Assert.True(paragraph.IsMirrored(2));
        Assert.True(paragraph.IsMirrored(4));
        foreach (var index in new[] { 0, 1, 3, 5, 6 })
        {
            Assert.False(paragraph.IsMirrored(index), $"index {index}");
        }
    }

    [Theory]
    [InlineData(TextDirection.Auto, 0)]
    [InlineData(TextDirection.LeftToRight, 0)]
    [InlineData(TextDirection.RightToLeft, 1)]
    public void Empty_text_has_no_characters_and_the_level_of_its_direction(TextDirection direction, int expectedParagraphLevel)
    {
        var paragraph = Analyze("", direction);

        Assert.Equal(expectedParagraphLevel, paragraph.ParagraphLevel);
        Assert.True(paragraph.Levels.IsEmpty);
        Assert.True(paragraph.OriginalClasses.IsEmpty);
    }

    // RLO makes the letters R (X4, X6): level 1. RLO and PDF are removed by X9 and take the level of the character
    // before them, RLO the paragraph level because nothing is before it.
    [Fact]
    public void Override_gives_the_letters_level_1_and_the_controls_the_level_of_their_neighbour()
    {
        var paragraph = Analyze(Rlo + "abc" + Pdf, TextDirection.LeftToRight);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0 1 1 1 1", Show(paragraph.Levels));
        Assert.Equal(BidiClass.RLO, paragraph.OriginalClasses[0]);
        Assert.Equal(BidiClass.L, paragraph.OriginalClasses[1]);
        Assert.Equal(BidiClass.PDF, paragraph.OriginalClasses[4]);
    }

    // X1-X8: the 63rd RLE reaches embedding level 125 (1, 3, ..., 125); the other 67 are overflow embeddings and change
    // nothing. The letter is L at the odd level 125, and I2 raises it to 126, which still fits in an sbyte. The RLEs
    // are removed and take the paragraph level, which is the level of the character before them (none).
    [Fact]
    public void Embedding_depth_is_limited_to_125()
    {
        var paragraph = Analyze(string.Concat(Enumerable.Repeat(Rle, 130)) + "a", TextDirection.LeftToRight);

        Assert.Equal(131, paragraph.Levels.Length);
        Assert.Equal(126, paragraph.Levels[130]);
        Assert.Equal(Runs((0, 130), (126, 1)), Show(paragraph.Levels));
    }

    // The same with LRE: the levels are 2, 4, ..., 124; the next one would be 126, which is past the maximum depth.
    [Fact]
    public void Left_to_right_embeddings_stop_at_level_124()
    {
        var paragraph = Analyze(string.Concat(Enumerable.Repeat(Lre, 70)) + "a", TextDirection.LeftToRight);

        Assert.Equal(124, paragraph.Levels[70]);
    }

    // X7: a PDF first ends an overflow embedding, and only then a valid one. After 130 RLE and 130 PDF the stack is empty
    // again, so the next letter is at level 0.
    [Fact]
    public void Pdf_ends_overflow_embeddings_before_valid_ones()
    {
        var text = string.Concat(Enumerable.Repeat(Rle, 130)) + "a" + string.Concat(Enumerable.Repeat(Pdf, 130)) + "b";
        var paragraph = Analyze(text, TextDirection.LeftToRight);

        Assert.Equal(126, paragraph.Levels[130]);
        Assert.Equal(0, paragraph.Levels[^1]);
    }

    // X5a: past depth 125 an RLI is an overflow isolate: it pushes nothing, and its PDI only ends it. The matching PDI of
    // each RLI (BD9) is the one that closes it from the inside out, so the last PDI ends the first RLI.
    [Fact]
    public void Isolate_depth_is_limited_to_125_and_every_pdi_closes_one_isolate()
    {
        var text = string.Concat(Enumerable.Repeat(Rli, 130)) + "a" + string.Concat(Enumerable.Repeat(Pdi, 130)) + "b";
        var paragraph = Analyze(text, TextDirection.LeftToRight);

        Assert.Equal(126, paragraph.Levels[130]);
        Assert.Equal(0, paragraph.Levels[^1]);
        Assert.Equal(0, paragraph.Levels[^2]);
    }

    [Fact]
    public void A_single_surrogate_is_one_character_of_class_L()
    {
        var paragraph = Analyze("\uD800", TextDirection.Auto);

        Assert.Equal(1, paragraph.Levels.Length);
        Assert.Equal(1, paragraph.OriginalClasses.Length);
        Assert.Equal(BidiClass.L, paragraph.OriginalClasses[0]);
        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0", Show(paragraph.Levels));
        Assert.False(paragraph.IsMirrored(0));
    }

    // A million characters took 172 ms on a development machine and 2.4 s (against a limit of 2 s) on the slowest shared
    // build machine, whose first, unoptimized runs are several times slower than later ones. What the test must lock is
    // that the work grows with the length, not how fast a machine is: 10 times the text may take at most 25 times as long.
    [Fact]
    public void The_time_to_resolve_mixed_text_grows_in_step_with_its_length()
    {
        var result = LinearTime.AssertLinear(
            "mixed text of 1000000 characters",
            1_000_000,
            MixedText,
            text => Analyze(text, TextDirection.Auto));

        foreach (var (paragraph, length) in new[] { (result.Small, 100_000), (result.Large, 1_000_000) })
        {
            Assert.Equal(length, paragraph.Levels.Length);
            Assert.Equal(length, paragraph.OriginalClasses.Length);
            Assert.Equal(0, paragraph.ParagraphLevel);
        }
    }

    // ---- supplementary characters and unpaired surrogates ------------------------------------------------------------

    // U+10800 (Cypriot syllable A) is R, and the pair is looked up as one code point; both code units get its class and
    // its level. Looked up as two surrogates, which are L, the paragraph would be level 0.
    [Fact]
    public void A_surrogate_pair_is_one_character_with_the_class_of_its_code_point()
    {
        var paragraph = Analyze("\uD802\uDC00a", TextDirection.Auto);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal("1 1 2", Show(paragraph.Levels));
        Assert.Equal(new[] { BidiClass.R, BidiClass.R, BidiClass.L }, paragraph.OriginalClasses.ToArray());
    }

    [Fact]
    public void A_low_surrogate_before_a_high_surrogate_is_two_unpaired_surrogates()
    {
        var paragraph = Analyze("\uDC00\uD800", TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0 0", Show(paragraph.Levels));
        Assert.Equal(new[] { BidiClass.L, BidiClass.L }, paragraph.OriginalClasses.ToArray());
    }

    // U+E0001 (language tag) is BN and is outside the BMP: both code units are removed by X9 and take the level of
    // the character before them.
    [Fact]
    public void A_supplementary_character_that_rule_X9_removes_takes_the_level_of_the_character_before_it()
    {
        var paragraph = Analyze(Alef + "\uDB40\uDC01" + Bet, TextDirection.Auto);

        Assert.Equal("1 1 1 1", Show(paragraph.Levels));
        Assert.Equal(new[] { BidiClass.R, BidiClass.BN, BidiClass.BN, BidiClass.R }, paragraph.OriginalClasses.ToArray());
    }

    // ---- explicit directions of the paragraph ----------------------------------------------------------------------

    [Fact]
    public void An_explicit_right_to_left_paragraph_raises_latin_to_level_2()
    {
        var paragraph = Analyze("abc", TextDirection.RightToLeft);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal("2 2 2", Show(paragraph.Levels));
    }

    [Fact]
    public void An_explicit_left_to_right_paragraph_raises_hebrew_to_level_1()
    {
        var paragraph = Analyze("אבג", TextDirection.LeftToRight);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("1 1 1", Show(paragraph.Levels));
    }

    [Fact]
    public void Auto_takes_the_direction_of_the_first_strong_character_and_left_to_right_if_there_is_none()
    {
        Assert.Equal(0, Analyze("123 ()", TextDirection.Auto).ParagraphLevel);
        Assert.Equal(1, Analyze("123 (" + Alef + ")", TextDirection.Auto).ParagraphLevel);
        Assert.Equal(1, Analyze("123 (\u0628)", TextDirection.Auto).ParagraphLevel);
    }

    // P2 skips what is between an isolate initiator and its matching PDI, and what follows an initiator that has no PDI.
    [Fact]
    public void Auto_skips_isolated_text_when_it_looks_for_the_first_strong_character()
    {
        Assert.Equal(1, Analyze(Lri + "abc" + Pdi + Alef, TextDirection.Auto).ParagraphLevel);
        Assert.Equal(0, Analyze(Lri + Alef, TextDirection.Auto).ParagraphLevel);
        Assert.Equal(1, Analyze(Pdi + Alef, TextDirection.Auto).ParagraphLevel);
    }

    // ---- embeddings, overrides and isolates ----------------------------------------------------------------------

    // RLE and PDF are removed (X9). The text inside is at level 1 and is a separate level run, so its spaces and
    // letters do not see the text outside: the isolating run sequences are the three level runs.
    [Fact]
    public void An_embedding_makes_its_own_run_and_the_controls_take_the_level_of_the_character_before_them()
    {
        var paragraph = Analyze("a " + Rle + Alef + Bet + Pdf + " c", TextDirection.LeftToRight);

        Assert.Equal("0 0 0 1 1 1 0 0", Show(paragraph.Levels));
    }

    // X5a, X6a, X10: the RLI and its PDI belong to one isolating run sequence with the text around, which is [a, space,
    // RLI, PDI, space, c]: the neutrals between the two L are L, whatever is inside the isolate.
    [Fact]
    public void An_isolate_does_not_influence_the_text_around_it()
    {
        var paragraph = Analyze("a " + Rli + Alef + Bet + Pdi + " c", TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0 0 0 1 1 0 0 0", Show(paragraph.Levels));
    }

    [Fact]
    public void An_isolate_inside_right_to_left_text_is_one_level_higher_and_leaves_the_neutrals_around_it_alone()
    {
        var paragraph = Analyze(Alef + " " + Lri + "abc" + Pdi + " " + Bet, TextDirection.Auto);

        Assert.Equal(1, paragraph.ParagraphLevel);
        Assert.Equal("1 1 1 2 2 2 1 1 1", Show(paragraph.Levels));
    }

    // X5c: the first strong character inside the isolate is Hebrew, so the FSI acts as an RLI: level 1. (As an LRI it would
    // be level 2, and the letter 3.)
    [Fact]
    public void A_first_strong_isolate_with_a_hebrew_letter_acts_as_a_right_to_left_isolate()
    {
        var paragraph = Analyze("a " + Fsi + Alef + Pdi, TextDirection.Auto);

        Assert.Equal("0 0 0 1 0", Show(paragraph.Levels));
    }

    // X5c: the Hebrew letter is inside a nested isolate, which is skipped; the first strong character left is the b, so
    // the FSI acts as an LRI (level 2). The nested LRI is at level 2 and pushes level 4, where the letter is R, so
    // I1 raises it to 5. FSI (outer) and its PDI are L neutrals at level 0 (N1 with sos and eos both L).
    [Fact]
    public void A_first_strong_isolate_skips_a_nested_isolate_when_it_looks_for_its_direction()
    {
        var paragraph = Analyze(Fsi + Lri + Alef + Pdi + "b" + Pdi, TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal("0 2 5 2 2 0", Show(paragraph.Levels));
    }

    // X6a: an unmatched PDI does nothing and is a neutral like the others.
    [Fact]
    public void A_pdi_without_an_isolate_changes_nothing()
    {
        var paragraph = Analyze("a" + Pdi + Alef, TextDirection.LeftToRight);

        Assert.Equal("0 0 1", Show(paragraph.Levels));
    }

    // X8: a paragraph separator ends every embedding and isolate. The text after the line feed is not inside the RLE, so
    // the letter is at level 0 and not at 2.
    [Fact]
    public void A_paragraph_separator_ends_the_embeddings_and_gets_the_paragraph_level()
    {
        var paragraph = Analyze(Rle + Alef + "\n" + "b", TextDirection.LeftToRight);

        Assert.Equal("0 1 0 0", Show(paragraph.Levels));
        Assert.Equal(BidiClass.B, paragraph.OriginalClasses[2]);
    }

    // BD9: an isolate initiator is not matched with a PDI after a paragraph separator. The RLI here has no PDI, so P2
    // skips the rest of its paragraph and finds no strong character: the paragraph is left to right, although the PDI
    // that follows the line feed has a Hebrew letter after it. (It would be right to left if the RLI and the PDI were
    // a pair, because the letter would then be outside the isolate.)
    [Fact]
    public void An_isolate_does_not_reach_across_a_paragraph_separator()
    {
        var paragraph = Analyze(Rli + "a\n" + Pdi + Alef, TextDirection.Auto);

        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal(2, paragraph.Levels[1]);
        Assert.Equal(1, paragraph.Levels[^1]);
    }

    // Paired brackets are those that BidiBrackets.txt lists, compared as their canonically equivalent forms (BD16):
    // U+2329 and U+3009 pair, U+3008 and U+232A pair. The pair holds R, the context is L, so the brackets are L (N0 c.2);
    // if they were not a pair the closing bracket would be between R and R and would be level 1.
    [Theory]
    [InlineData("a\u2329\u05D0\u232A\u05D2")]
    [InlineData("a\u2329\u05D0\u3009\u05D2")]
    [InlineData("a\u3008\u05D0\u232A\u05D2")]
    [InlineData("a\u3008\u05D0\u3009\u05D2")]
    [InlineData("a(\u05D0)\u05D2")]
    public void Canonically_equivalent_angle_brackets_pair(string text)
    {
        var paragraph = Analyze(text, TextDirection.LeftToRight);

        Assert.Equal("0 0 1 0 1", Show(paragraph.Levels));
    }

    // The closing bracket is between R and R when there is no pair: N1 makes it R, level 1.
    [Theory]
    [InlineData("a(\u05D0]\u05D2")]
    [InlineData("a[\u05D0)\u05D2")]
    [InlineData("a(\u05D0\u3009\u05D2")]
    [InlineData("a\u2329\u05D0)\u05D2")]
    public void Brackets_that_are_not_a_pair_stay_neutral(string text)
    {
        var paragraph = Analyze(text, TextDirection.LeftToRight);

        Assert.Equal("0 0 1 1 1", Show(paragraph.Levels));
    }

    // BD16: the stack holds 63 openers. With 63 nested pairs all of them are found (the closing brackets become L:
    // level 0); the 64th opening bracket has no room, BD16 stops, no pair is found at all, and the closing brackets
    // are between R and R (level 1).
    [Theory]
    [InlineData(62, 0)]
    [InlineData(63, 0)]
    [InlineData(64, 1)]
    [InlineData(65, 1)]
    public void The_bracket_stack_holds_63_openers(int depth, int expectedClosingLevel)
    {
        var text = "a" + new string('(', depth) + Alef + new string(')', depth) + Bet;
        var paragraph = Analyze(text, TextDirection.LeftToRight);

        Assert.Equal(0, paragraph.Levels[0]);
        Assert.Equal(0, paragraph.Levels[1]);                                    // the opening bracket is L either way
        Assert.Equal(1, paragraph.Levels[1 + depth]);                            // the Hebrew letter
        Assert.All(paragraph.Levels.Slice(2 + depth, depth).ToArray(), level => Assert.Equal(expectedClosingLevel, level));
        Assert.Equal(1, paragraph.Levels[^1]);
    }

    // ---- L4 --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Brackets_at_an_even_level_are_not_mirrored()
    {
        var paragraph = Analyze("(a)", TextDirection.LeftToRight);

        Assert.Equal("0 0 0", Show(paragraph.Levels));
        Assert.False(paragraph.IsMirrored(0));
        Assert.False(paragraph.IsMirrored(2));
    }

    [Fact]
    public void Brackets_at_an_odd_level_are_mirrored()
    {
        var paragraph = Analyze("(" + Alef + ")", TextDirection.Auto);

        Assert.Equal("1 1 1", Show(paragraph.Levels));
        Assert.True(paragraph.IsMirrored(0));
        Assert.False(paragraph.IsMirrored(1));
        Assert.True(paragraph.IsMirrored(2));
    }

    // L4 depends on the resolved level of the character, not on the paragraph: an odd level inside a left-to-right
    // paragraph mirrors as well.
    [Fact]
    public void A_character_inside_a_right_to_left_embedding_is_mirrored()
    {
        var paragraph = Analyze("a" + Rle + "<" + Pdf, TextDirection.LeftToRight);

        Assert.Equal("0 0 1 1", Show(paragraph.Levels));
        Assert.True(paragraph.IsMirrored(2));
        Assert.False(paragraph.IsMirrored(0));
    }

    // A character is mirrored if the Bidi_Mirroring_Glyph property gives it a mirror image, that is if GetMirror
    // finds one. U+2140 has Bidi_Mirrored=Yes but no mirror glyph, so it is not.
    [Fact]
    public void Only_characters_that_have_a_mirror_glyph_are_mirrored()
    {
        var paragraph = Analyze(Alef + "\u2140" + Bet, TextDirection.Auto);

        Assert.Equal("1 1 1", Show(paragraph.Levels));
        Assert.False(paragraph.IsMirrored(1));
        Assert.Equal(0x2140, UnicodeProperties.GetMirror(0x2140));
    }

    [Fact]
    public void IsMirrored_rejects_an_index_that_is_not_in_the_text()
    {
        var paragraph = Analyze("ab", TextDirection.Auto);

        Assert.Throws<ArgumentOutOfRangeException>(() => paragraph.IsMirrored(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => paragraph.IsMirrored(2));
    }

    // The paragraph keeps its own copy of the text, so what the caller does with its buffer afterwards is of no concern.
    [Fact]
    public void BidiParagraph_does_not_depend_on_the_buffer_it_was_given()
    {
        var text = (Alef + "(").ToCharArray();

        var paragraph = BidiParagraph.Analyze(text, TextDirection.Auto);
        text[1] = 'x';

        Assert.Equal("1 1", Show(paragraph.Levels));
        Assert.True(paragraph.IsMirrored(1));
    }

    // ---- hostile input: no recursion, no quadratic time -------------------------------------------------------------

    // Each of these would take minutes if the resolver looked for the end of an isolate or the first strong character
    // again for every character, or searched the whole text again for every bracket. Each is made at two sizes, 10 times
    // apart, and the time for the larger may be at most 25 times the time for the smaller (a linear pass gives about 10, a
    // quadratic one about 100); that holds on a slow machine as on a fast one. Whatever the sizes, a run that is not
    // finished after 20 s fails the test instead of holding up the whole run.
    [Theory]
    [InlineData("first strong isolates that never end")]
    [InlineData("isolates nested very deeply")]
    [InlineData("opening brackets that never close")]
    [InlineData("many small bracket pairs")]
    [InlineData("closing brackets that match nothing")]
    [InlineData("embeddings that never end")]
    [InlineData("many short level runs")]
    [InlineData("a long neutral run before bracket pairs")]
    public void Hostile_input_resolves_in_linear_time(string kind)
    {
        // The size is the number of characters of the largest kinds (a million for the large input).
        string Make(int size) => kind switch
        {
            "first strong isolates that never end" => new string(Fsi[0], size / 2),
            "isolates nested very deeply" => new string(Rli[0], size / 4) + "a" + new string(Pdi[0], size / 4),
            "opening brackets that never close" => new string('(', size),
            "many small bracket pairs" => string.Concat(Enumerable.Repeat("(" + Alef + ")", size / 4)),
            "closing brackets that match nothing" => new string('(', 62) + new string(']', size * 9 / 10),
            "embeddings that never end" => string.Concat(Enumerable.Repeat(Rle + "a", size * 2 / 5)),
            "many short level runs" => string.Concat(Enumerable.Repeat("a" + Rle + Alef + Pdf, size / 4)),
            "a long neutral run before bracket pairs" => "a" + new string(' ', size * 2 / 5) + string.Concat(Enumerable.Repeat("(" + Alef + ")", size / 10)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var result = LinearTime.AssertLinear(kind, 1_000_000, Make, text => Analyze(text, TextDirection.Auto));

        Assert.Equal(Make(100_000).Length, result.Small.Levels.Length);
        Assert.Equal(Make(1_000_000).Length, result.Large.Levels.Length);
    }

    // ---- BidiResolver.ResolveLevels ----------------------------------------------------------------------------------

    [Fact]
    public void ResolveLevels_gives_the_characters_that_rule_X9_removes_the_level_minus_one()
    {
        BidiClass[] classes = [BidiClass.BN, BidiClass.L, BidiClass.RLE, BidiClass.R, BidiClass.PDF, BidiClass.LRO, BidiClass.LRE];
        var levels = new sbyte[classes.Length];

        var paragraphLevel = BidiResolver.ResolveLevels(classes, new int[classes.Length], TextDirection.LeftToRight, levels);

        Assert.Equal(0, paragraphLevel);
        Assert.Equal("-1 0 -1 1 -1 -1 -1", Show(levels));
    }

    // brackets: +n opens and -n closes the pair n; the two ids are all that the resolver knows about brackets.
    [Fact]
    public void ResolveLevels_pairs_brackets_by_their_ids()
    {
        BidiClass[] classes = [BidiClass.L, BidiClass.ON, BidiClass.R, BidiClass.ON, BidiClass.R];
        var levels = new sbyte[classes.Length];

        BidiResolver.ResolveLevels(classes, new[] { 0, 7, 0, -7, 0 }, TextDirection.LeftToRight, levels);
        Assert.Equal("0 0 1 0 1", Show(levels));

        BidiResolver.ResolveLevels(classes, new[] { 0, 7, 0, -8, 0 }, TextDirection.LeftToRight, levels);
        Assert.Equal("0 0 1 1 1", Show(levels));

        BidiResolver.ResolveLevels(classes, new[] { 0, 0, 0, 0, 0 }, TextDirection.LeftToRight, levels);
        Assert.Equal("0 0 1 1 1", Show(levels));
    }

    // BD14: only a character whose type is still ON at the time of N0 is a bracket. Here the opening bracket is under
    // an LRO, which has made it L, and the closing bracket is not: they are in one isolating run sequence (level 2), but
    // they are not a pair. The closing bracket is between R and R (N1): level 3. Had they been paired, the pair would
    // hold R, the context would be L, and the closing bracket would have taken the embedding direction: level 2.
    [Fact]
    public void ResolveLevels_does_not_pair_a_bracket_that_an_override_has_changed()
    {
        BidiClass[] classes = [BidiClass.LRO, BidiClass.ON, BidiClass.PDF, BidiClass.LRE, BidiClass.R, BidiClass.ON, BidiClass.R, BidiClass.PDF];
        var levels = new sbyte[classes.Length];

        BidiResolver.ResolveLevels(classes, new[] { 0, 5, 0, 0, 0, -5, 0, 0 }, TextDirection.LeftToRight, levels);

        Assert.Equal("-1 2 -1 -1 3 3 3 -1", Show(levels));
    }

    [Fact]
    public void ResolveLevels_returns_the_paragraph_level_of_the_direction()
    {
        BidiClass[] classes = [BidiClass.AL];
        var levels = new sbyte[1];

        Assert.Equal(1, BidiResolver.ResolveLevels(classes, new[] { 0 }, TextDirection.Auto, levels));
        Assert.Equal(0, BidiResolver.ResolveLevels(classes, new[] { 0 }, TextDirection.LeftToRight, levels));
        Assert.Equal(1, BidiResolver.ResolveLevels(classes, new[] { 0 }, TextDirection.RightToLeft, levels));
        Assert.Equal(1, BidiResolver.ResolveLevels([], [], TextDirection.RightToLeft, Span<sbyte>.Empty));
        Assert.Equal(0, BidiResolver.ResolveLevels([], [], TextDirection.Auto, Span<sbyte>.Empty));
    }

    [Fact]
    public void ResolveLevels_rejects_arguments_that_do_not_fit()
    {
        var classes = new[] { BidiClass.L, BidiClass.R };

        Assert.Throws<ArgumentException>(() => BidiResolver.ResolveLevels(classes, new int[2], TextDirection.Auto, new sbyte[1]));
        Assert.Throws<ArgumentException>(() => BidiResolver.ResolveLevels(classes, new int[2], TextDirection.Auto, new sbyte[3]));
        Assert.Throws<ArgumentException>(() => BidiResolver.ResolveLevels(classes, new int[1], TextDirection.Auto, new sbyte[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => BidiResolver.ResolveLevels(classes, new int[2], (TextDirection)3, new sbyte[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => BidiParagraph.Analyze("ab", (TextDirection)(-1)));
    }

    // ---- L1: BidiResolver.ResetWhitespaceLevels ----------------------------------------------------------------------

    [Fact]
    public void L1_resets_whitespace_at_the_end_of_the_line()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.WS];
        sbyte[] levels = [1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 3, levels);

        Assert.Equal("1 0 0", Show(levels));
    }

    [Fact]
    public void L1_resets_a_segment_separator_and_the_whitespace_before_it()
    {
        BidiClass[] classes = [BidiClass.L, BidiClass.WS, BidiClass.S, BidiClass.WS, BidiClass.L];
        sbyte[] levels = [2, 2, 2, 2, 2];

        BidiResolver.ResetWhitespaceLevels(classes, 1, 0, 5, levels);

        Assert.Equal("2 1 1 2 2", Show(levels));
    }

    [Fact]
    public void L1_resets_a_paragraph_separator_and_the_whitespace_before_it()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.B];
        sbyte[] levels = [1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 3, levels);

        Assert.Equal("1 0 0", Show(levels));
    }

    [Fact]
    public void L1_counts_the_isolate_formatting_characters_as_whitespace()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.FSI, BidiClass.LRI, BidiClass.RLI, BidiClass.PDI];
        sbyte[] levels = [1, 1, 1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 5, levels);

        Assert.Equal("1 0 0 0 0", Show(levels));
    }

    // Characters that rule X9 removes do not break a run of whitespace, and they keep their -1.
    [Fact]
    public void L1_looks_through_the_characters_that_rule_X9_removes()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.BN, BidiClass.WS, BidiClass.PDF];
        sbyte[] levels = [1, 1, -1, 1, -1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 5, levels);

        Assert.Equal("1 0 -1 0 -1", Show(levels));
    }

    // The same when the levels are those of BidiParagraph, where such a character has the level of its neighbour.
    [Fact]
    public void L1_resets_removed_characters_that_have_a_level_when_they_are_part_of_the_whitespace()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.BN, BidiClass.WS];
        sbyte[] levels = [1, 1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 4, levels);

        Assert.Equal("1 0 0 0", Show(levels));
    }

    [Fact]
    public void L1_leaves_whitespace_that_is_followed_by_a_character_of_another_kind()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.R, BidiClass.ON];
        sbyte[] levels = [1, 1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 4, levels);

        Assert.Equal("1 1 1 1", Show(levels));
    }

    // The line is [start, start + length): what is before and after it is not looked at or changed.
    [Fact]
    public void L1_works_on_the_line_it_is_given()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.R, BidiClass.WS, BidiClass.R, BidiClass.WS];
        sbyte[] levels = [1, 1, 1, 1, 1, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 2, 2, levels);

        Assert.Equal("1 1 1 0 1 1", Show(levels));
    }

    [Fact]
    public void L1_takes_the_whole_whitespace_only_line()
    {
        BidiClass[] classes = [BidiClass.R, BidiClass.WS, BidiClass.WS, BidiClass.R];
        sbyte[] levels = [1, 2, 2, 1];

        BidiResolver.ResetWhitespaceLevels(classes, 0, 1, 2, levels);

        Assert.Equal("1 0 0 1", Show(levels));
    }

    [Fact]
    public void L1_rejects_a_line_that_is_not_in_the_text()
    {
        var classes = new BidiClass[3];
        var levels = new sbyte[3];

        Assert.Throws<ArgumentOutOfRangeException>(() => BidiResolver.ResetWhitespaceLevels(classes, 0, -1, 2, levels));
        Assert.Throws<ArgumentOutOfRangeException>(() => BidiResolver.ResetWhitespaceLevels(classes, 0, 2, 2, levels));
        Assert.Throws<ArgumentOutOfRangeException>(() => BidiResolver.ResetWhitespaceLevels(classes, 0, 0, -1, levels));
        Assert.Throws<ArgumentException>(() => BidiResolver.ResetWhitespaceLevels(classes, 0, 0, 3, new sbyte[2]));
    }

    // "abc def" in a right-to-left paragraph: every letter is level 2 and so is the space between the words (N1). A
    // line break after "abc " leaves the space at the end of the line, where L1 gives it the paragraph level 1, so
    // that it is shown at the line's edge and not inside the word.
    [Fact]
    public void A_space_at_a_line_break_takes_the_paragraph_level_and_is_shown_first_in_a_right_to_left_line()
    {
        var paragraph = Analyze("abc def", TextDirection.RightToLeft);
        Assert.Equal("2 2 2 2 2 2 2", Show(paragraph.Levels));

        var levels = paragraph.Levels.ToArray();
        BidiResolver.ResetWhitespaceLevels(paragraph.OriginalClasses, paragraph.ParagraphLevel, 0, 4, levels);
        Assert.Equal("2 2 2 1 2 2 2", Show(levels));

        var order = new int[4];
        BidiResolver.ReorderVisual(levels.AsSpan(0, 4), order);
        Assert.Equal(new[] { 3, 0, 1, 2 }, order);
    }

    // ---- L2: BidiResolver.ReorderVisual -------------------------------------------------------------------------------

    [Theory]
    [InlineData(new sbyte[] { }, new int[] { })]
    [InlineData(new sbyte[] { 0 }, new[] { 0 })]
    [InlineData(new sbyte[] { 0, 0, 0 }, new[] { 0, 1, 2 })]
    [InlineData(new sbyte[] { 1, 1, 1 }, new[] { 2, 1, 0 })]
    [InlineData(new sbyte[] { 0, 1, 1, 0 }, new[] { 0, 2, 1, 3 })]
    [InlineData(new sbyte[] { 1, 2, 2, 1 }, new[] { 3, 1, 2, 0 })]
    [InlineData(new sbyte[] { 0, 1, 1, 2, 2, 1, 0 }, new[] { 0, 5, 3, 4, 2, 1, 6 })]
    [InlineData(new sbyte[] { 1, 0, 1 }, new[] { 0, 1, 2 })]
    [InlineData(new sbyte[] { 2, 2, 0, 2 }, new[] { 0, 1, 2, 3 })]     // no odd level: nothing is reversed
    [InlineData(new sbyte[] { 3, 3, 2, 1 }, new[] { 3, 1, 0, 2 })]
    public void ReorderVisual_reverses_the_runs_from_the_highest_level_down_to_the_lowest_odd_level(sbyte[] levels, int[] expectedOrder)
    {
        var order = new int[levels.Length];

        BidiResolver.ReorderVisual(levels, order);

        Assert.Equal(expectedOrder, order);
    }

    // The elements that rule X9 removed (level -1) are not in the order, and they do not split a run: the visual
    // order of [1, -1, 1] is 2, 0 and not 0, 2.
    [Theory]
    [InlineData(new sbyte[] { 1, -1, 1 }, new[] { 2, 0 })]
    [InlineData(new sbyte[] { -1, 0, -1 }, new[] { 1 })]
    [InlineData(new sbyte[] { -1 }, new int[] { })]
    [InlineData(new sbyte[] { -1, -1 }, new int[] { })]
    [InlineData(new sbyte[] { 0, -1, 1, 1, -1, 0 }, new[] { 0, 3, 2, 5 })]
    [InlineData(new sbyte[] { 1, 2, -1, 2, 1 }, new[] { 4, 1, 3, 0 })]
    public void ReorderVisual_ignores_the_elements_that_have_the_level_minus_one(sbyte[] levels, int[] expectedOrder)
    {
        var order = new int[expectedOrder.Length];

        BidiResolver.ReorderVisual(levels, order);

        Assert.Equal(expectedOrder, order);
    }

    [Fact]
    public void ReorderVisual_needs_room_for_exactly_the_elements_that_are_kept()
    {
        Assert.Throws<ArgumentException>(() => BidiResolver.ReorderVisual(new sbyte[] { 0, 1 }, new int[3]));
        Assert.Throws<ArgumentException>(() => BidiResolver.ReorderVisual(new sbyte[] { 0, 1 }, new int[1]));
        Assert.Throws<ArgumentException>(() => BidiResolver.ReorderVisual(new sbyte[] { 0, -1 }, new int[2]));
    }

    [Fact]
    public void Reordering_the_mixed_paragraph_turns_only_the_arabic_part_around()
    {
        var order = VisualOrder(Analyze(TestText.MixedParagraph, TextDirection.Auto));

        var expected = Enumerable.Range(0, 10).Concat(Enumerable.Range(10, 10).Reverse()).Concat(Enumerable.Range(20, 12));
        Assert.Equal(expected.ToArray(), order);
    }

    // Levels 1 and 2: the whole line is turned around, and the digits, which were turned around first, read from left to
    // right at their place: the right-most characters of the logical text come first.
    [Fact]
    public void Reordering_the_right_to_left_paragraph_keeps_the_digits_in_reading_order()
    {
        var order = VisualOrder(Analyze(TestText.RtlParagraph, TextDirection.Auto));

        var expected = Enumerable.Range(16, 13).Reverse()
            .Concat(Enumerable.Range(12, 4))
            .Concat(Enumerable.Range(0, 12).Reverse());
        Assert.Equal(expected.ToArray(), order);
    }

    // ---- threads -----------------------------------------------------------------------------------------------------

    private const int Workers = 8;

    private static readonly TextDirection[] AllDirections = [TextDirection.Auto, TextDirection.LeftToRight, TextDirection.RightToLeft];

    // Texts that give the algorithm different amounts of work and different things to look at (isolates, embeddings,
    // brackets, a surrogate pair, a mirrored character), so that two threads that shared a buffer would be unlikely to
    // leave the same thing in it.
    private static readonly string[] ThreadTexts =
    [
        TestText.MixedParagraph,
        TestText.RtlParagraph,
        "\u0628 (a) \u062C",
        "a " + Rle + Alef + Bet + Pdf + " c",
        Fsi + Lri + Alef + Pdi + "b" + Pdi,
        "a\uD802\uDC00 \uD83D\uDE00 (" + Alef + ")",
        MixedText(300),
    ];

    // BidiParagraph does not change after it has been made, and says that it can be used from several threads. A paragraph that
    // no thread has read yet is read in full, again and again, by eight threads that begin together: whatever the object filled
    // in or kept for itself, on its first use or while it is asked again, would show as a difference from what a single thread
    // sees. The threads compare as they read and build no text, so as to read as often as they can.
    [Fact]
    public void One_paragraph_can_be_read_by_many_threads_at_once()
    {
        var expected = ThreadTexts
            .Select(text => Analyze(text, TextDirection.Auto))
            .Select(paragraph => (
                Level: paragraph.ParagraphLevel,
                Levels: paragraph.Levels.ToArray(),
                Classes: paragraph.OriginalClasses.ToArray(),
                Mirrored: Enumerable.Range(0, paragraph.Levels.Length).Select(paragraph.IsMirrored).ToArray(),
                Line: Describe(paragraph)))
            .ToArray();

        for (var round = 0; round < 100; round++)
        {
            var index = round % ThreadTexts.Length;
            var paragraph = Analyze(ThreadTexts[index], TextDirection.Auto);
            var (level, levels, classes, mirrored, line) = expected[index];

            ConcurrentWork.Run(Workers, _ =>
            {
                for (var pass = 0; pass < 20; pass++)
                {
                    if (!Says(paragraph, level, levels, classes, mirrored))
                    {
                        Assert.Fail($"Expected {line} but read {Describe(paragraph)}");
                    }
                }
            });
        }
    }

    // Analyze works on its own arrays: threads that analyze the same texts at the same time, each at another place of
    // the list, get what a single thread gets.
    [Fact]
    public void Many_threads_can_analyze_at_once()
    {
        var cases = ThreadTexts.Length * AllDirections.Length;
        var expected = new string[cases];
        for (var i = 0; i < cases; i++)
        {
            expected[i] = Describe(Analyze(ThreadTexts[i / AllDirections.Length], AllDirections[i % AllDirections.Length]));
        }

        ConcurrentWork.Run(Workers, worker =>
        {
            for (var round = 0; round < 40; round++)
            {
                for (var step = 0; step < cases; step++)
                {
                    var which = (worker + step) % cases;
                    var actual = Describe(Analyze(ThreadTexts[which / AllDirections.Length], AllDirections[which % AllDirections.Length]));
                    Assert.Equal(expected[which], actual);
                }
            }
        });
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------

    // Whether the paragraph says what the arrays say: its level, and the level, the original class and the mirror flag of every
    // code unit. It reads all of that and makes nothing.
    private static bool Says(BidiParagraph paragraph, int paragraphLevel, sbyte[] levels, BidiClass[] classes, bool[] mirrored)
    {
        if (paragraph.ParagraphLevel != paragraphLevel
            || paragraph.Levels.Length != levels.Length
            || paragraph.OriginalClasses.Length != classes.Length)
        {
            return false;
        }

        for (var i = 0; i < levels.Length; i++)
        {
            if (paragraph.Levels[i] != levels[i] || paragraph.OriginalClasses[i] != classes[i] || paragraph.IsMirrored(i) != mirrored[i])
            {
                return false;
            }
        }

        return true;
    }

    // All that a paragraph says, as one line: its level, then for each code unit its original class and its level, and an m
    // if it is mirrored.
    private static string Describe(BidiParagraph paragraph)
    {
        var builder = new StringBuilder();
        builder.Append(paragraph.ParagraphLevel).Append(':');
        for (var i = 0; i < paragraph.Levels.Length; i++)
        {
            builder.Append(' ').Append(paragraph.OriginalClasses[i]).Append('/').Append(paragraph.Levels[i]);
            if (paragraph.IsMirrored(i))
            {
                builder.Append('m');
            }
        }

        return builder.ToString();
    }

    private static int[] VisualOrder(BidiParagraph paragraph)
    {
        var levels = paragraph.Levels.ToArray();
        BidiResolver.ResetWhitespaceLevels(paragraph.OriginalClasses, paragraph.ParagraphLevel, 0, levels.Length, levels);
        var order = new int[levels.Length];
        BidiResolver.ReorderVisual(levels, order);
        return order;
    }

    // One paragraph with every kind of content that the algorithm looks at: Latin, Arabic and Hebrew, digits and numeric
    // punctuation, brackets, combining marks, embeddings, overrides and isolates (all of them closed).
    private static string MixedText(int length)
    {
        const string piece = TestText.MixedParagraph + " " + TestText.RtlParagraph + " (\u0628) [a] " + Rli + Alef + Bet + Gimel + Pdi + " "
            + Lri + "ab" + Pdi + " " + Rle + "cd" + Pdf + " " + Lro + "xy" + Pdf + " 1,234.56 US$ e\u0301 ";

        var builder = new StringBuilder(length + piece.Length);
        while (builder.Length < length)
        {
            builder.Append(piece);
        }

        builder.Length = length;
        return builder.ToString();
    }
}
