using System.Text;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Scripts;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Fixed cases of the script itemization of ScriptItemizer (UAX #24 and the Script_Extensions of UAX #24 section 5.1).
/// Unicode publishes no conformance file for it, so every expected run was worked out by hand from the rules of the standard
/// (the rule numbers are named where a case depends on one), not taken from the output of the code. A run is written as
/// "(start,length,Script)" in UTF-16 code units.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class ScriptItemizerTests
{
    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static string Itemize(string text)
    {
        var runs = new List<ScriptRun>();
        ScriptItemizer.Itemize(text, runs);
        AssertCovers(text, runs);
        return Describe(runs);
    }

    private static string Describe(List<ScriptRun> runs) =>
        string.Join(" ", runs.Select(r => $"({r.Start},{r.Length},{r.Script})"));

    // The runs follow each other without a gap or an overlap and cover the whole text, none is empty, and the scripts of two
    // neighbours differ.
    private static void AssertCovers(string text, List<ScriptRun> runs)
    {
        var position = 0;
        UnicodeScript? previous = null;
        foreach (var run in runs)
        {
            Assert.Equal(position, run.Start);
            Assert.True(run.Length > 0, "A run is not empty.");
            Assert.NotEqual(previous, run.Script);
            position += run.Length;
            previous = run.Script;
        }

        Assert.Equal(text.Length, position);
    }

    // ---- fixed cases -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("abc", "(0,3,Latin)")]
    [InlineData("abc \u05E9\u05DC\u05D5\u05DD", "(0,4,Latin) (4,4,Hebrew)")]
    [InlineData("123 abc", "(0,7,Latin)")]
    [InlineData("123", "(0,3,Common)")]
    [InlineData("", "")]
    [InlineData("a (\u0628) c", "(0,3,Latin) (3,1,Arabic) (4,3,Latin)")]
    [InlineData("e\u0301", "(0,2,Latin)")]
    [InlineData("\u0301a", "(0,2,Latin)")]
    [InlineData("\u4E2D\u6587\u3001\u65E5\u672C\u8A9E", "(0,6,Han)")]
    [InlineData("\u304B\u306A\u6F22\u5B57", "(0,2,Hiragana) (2,2,Han)")]
    [InlineData("\u0633\u0640\u0644\u0627\u0645", "(0,5,Arabic)")]
    [InlineData("a\uD83D\uDE00b", "(0,4,Latin)")]
    public void The_cases_of_the_brief(string text, string expected) => Assert.Equal(expected, Itemize(text));

    [Fact]
    public void The_mixed_paragraph_has_a_Latin_an_Arabic_and_a_Latin_run()
    {
        // The space after the Arabic words stays in the Arabic run (rule 2).
        Assert.Equal("(0,10,Latin) (10,11,Arabic) (21,11,Latin)", Itemize(TestText.MixedParagraph));
    }

    [Fact]
    public void The_right_to_left_paragraph_is_Arabic_with_its_digits_and_spaces()
    {
        // Arabic words, the digits and the spaces between them: one run.
        Assert.Equal("(0,29,Arabic)", Itemize(TestText.RtlParagraph));
    }

    // ---- rules 1 and 2: Inherited and Common --------------------------------------------------------------------------

    [Fact]
    public void A_text_without_a_strong_character_is_one_Common_run()
    {
        Assert.Equal("(0,1,Common)", Itemize("\u0301"));
        Assert.Equal("(0,6,Common)", Itemize("12 (3)"));
        Assert.Equal("(0,2,Common)", Itemize("\uD83D\uDE00"));
    }

    [Fact]
    public void Characters_at_the_start_join_the_first_strong_run_not_the_one_before_it()
    {
        // The digits, the space and the mark at the start belong to the Arabic run, not to a Latin one.
        Assert.Equal("(0,6,Arabic) (6,1,Latin)", Itemize("1 \u0301\u0628\u062C\u062Da"));
    }

    [Fact]
    public void Common_and_Inherited_characters_follow_the_run_before_them()
    {
        // a, space, the digit 1 and a combining mark after Hebrew letters: all of it is in the run before.
        Assert.Equal("(0,2,Hebrew) (2,3,Latin)", Itemize("\u05D0\u05D1a 1"));
        Assert.Equal("(0,1,Latin) (1,3,Hebrew)", Itemize("a\u05D0 \u0301"));
    }

    [Fact]
    public void A_variation_selector_and_a_joiner_stay_with_their_base()
    {
        Assert.Equal("(0,3,Latin)", Itemize("a\uFE0F\u200D"));
        Assert.Equal("(0,4,Hebrew)", Itemize("\u05D0\uFE0E\u05D1\u200D"));
    }

    // ---- rule 3: paired brackets --------------------------------------------------------------------------------------

    [Fact]
    public void A_closing_bracket_takes_the_script_of_the_opening_bracket()
    {
        // The "(" joins the Latin run before it, so the ")" is Latin: a new run after the Arabic letter.
        Assert.Equal("(0,2,Latin) (2,1,Arabic) (3,2,Latin)", Itemize("a(\u0628)c"));
        // No bracket: the same text without them has no Latin run in the middle.
        Assert.Equal("(0,1,Latin) (1,3,Arabic)", Itemize("a\u0628 \u062C"));
    }

    [Fact]
    public void A_closing_bracket_after_text_of_its_own_script_does_not_start_a_run()
    {
        Assert.Equal("(0,5,Latin)", Itemize("(abc)"));
        Assert.Equal("(0,5,Arabic)", Itemize("(\u0628\u062C\u062D)"));
    }

    [Fact]
    public void An_opening_bracket_at_the_start_belongs_to_the_first_strong_run()
    {
        // The "(" joins the Arabic run (rule 2), so the ")" is Arabic and not Latin.
        Assert.Equal("(0,3,Arabic) (3,1,Latin) (4,1,Arabic)", Itemize("(\u0628 a)"));
    }

    [Fact]
    public void A_closing_bracket_without_an_opening_one_follows_the_run_before_it()
    {
        Assert.Equal("(0,2,Arabic) (2,1,Latin)", Itemize("\u0628)a"));
    }

    [Fact]
    public void Brackets_of_different_kinds_do_not_pair()
    {
        // The ")" does not close the "[": rule 2 gives it the Arabic run before it.
        Assert.Equal("(0,2,Latin) (2,2,Arabic) (4,1,Latin)", Itemize("a[\u0628)c"));
    }

    [Fact]
    public void Brackets_nest()
    {
        // a ( ARABIC [ ARABIC ] ARABIC ) e: the "[" and "]" are Arabic, the ")" closes the "(" that is Latin.
        Assert.Equal("(0,2,Latin) (2,5,Arabic) (7,2,Latin)", Itemize("a(\u0628[\u062C]\u062F)e"));
    }

    [Fact]
    public void A_closing_bracket_that_matches_an_outer_one_discards_the_inner_ones()
    {
        // The "[" is never closed. The ")" closes the "(" under it and removes the "[" from the stack, so a later "]"
        // has no opening bracket and follows the run before it (Latin).
        Assert.Equal("(0,2,Latin) (2,3,Arabic) (5,3,Latin)", Itemize("a(\u0628[\u062C)]b"));
    }

    [Fact]
    public void U2329_and_U3008_are_the_same_bracket()
    {
        // Canonically equivalent brackets pair with each other, in both directions.
        Assert.Equal("(0,2,Latin) (2,1,Arabic) (3,2,Latin)", Itemize("a\u2329\u0628\u3009c"));
        Assert.Equal("(0,2,Latin) (2,1,Arabic) (3,2,Latin)", Itemize("a\u3008\u0628\u232Ac"));
        Assert.Equal("(0,2,Latin) (2,1,Arabic) (3,2,Latin)", Itemize("a\u2329\u0628\u232Ac"));
    }

    [Fact]
    public void The_stack_holds_32_opening_brackets()
    {
        // 32 openings fit: the first ")" closes the last "(" and is Latin.
        var text = "a" + new string('(', 32) + "\u0628)";
        Assert.Equal("(0,33,Latin) (33,1,Arabic) (34,1,Latin)", Itemize(text));
    }

    [Fact]
    public void An_opening_bracket_beyond_the_stack_turns_the_pairing_off()
    {
        // The 33rd "(" does not fit; from there on brackets are plain Common characters (rule 2).
        var text = "a" + new string('(', 33) + "\u0628)";
        Assert.Equal("(0,34,Latin) (34,2,Arabic)", Itemize(text));
    }

    // ---- rule 4: Script_Extensions ------------------------------------------------------------------------------------

    [Fact]
    public void A_character_whose_extensions_include_the_script_of_the_run_stays_in_the_run()
    {
        // U+0660 is Arabic with the extensions Arab, Thaa and Yezi: it stays in a Thaana run, but not in a Latin one.
        Assert.Equal("(0,2,Thaana)", Itemize("\u0780\u0660"));
        Assert.Equal("(0,1,Latin) (1,1,Arabic)", Itemize("a\u0660"));
        Assert.Equal("(0,1,Thaana) (1,1,Arabic)", Itemize("\u0780\u0628"));
    }

    [Fact]
    public void The_ideographic_comma_follows_a_Hiragana_run_as_well_as_a_Han_one()
    {
        Assert.Equal("(0,3,Hiragana)", Itemize("\u304B\u306A\u3001"));
        Assert.Equal("(0,3,Katakana)", Itemize("\u30AB\u30CA\u3001"));
    }

    [Fact]
    public void The_prolonged_sound_mark_follows_Hiragana_and_Katakana_runs()
    {
        Assert.Equal("(0,3,Hiragana)", Itemize("\u3072\u3089\u30FC"));
        Assert.Equal("(0,3,Katakana)", Itemize("\u30AB\u30CA\u30FC"));
    }

    [Fact]
    public void Tatweel_stays_in_the_Arabic_run()
    {
        Assert.Equal("(0,3,Latin) (3,3,Arabic)", Itemize("abc\u0628\u0640\u062C"));
    }

    // ---- rule 5: Japanese ---------------------------------------------------------------------------------------------

    [Fact]
    public void Japanese_text_is_split_between_Han_Hiragana_and_Katakana()
    {
        // Kanji, hiragana, kanji, katakana: four runs.
        Assert.Equal("(0,1,Han) (1,1,Hiragana) (2,1,Han) (3,2,Katakana)", Itemize("\u65E5\u306E\u672C\u30AB\u30CA"));
    }

    [Fact]
    public void A_Han_run_does_not_take_Hiragana_in_through_the_extensions()
    {
        // U+3001 lists Hani, Hira and Kana: in a Han run it is Han, after Hiragana it is Hiragana.
        Assert.Equal("(0,2,Han) (2,2,Hiragana)", Itemize("\u4E2D\u3001\u3042\u3001"));
    }

    // ---- supplementary characters and surrogates ----------------------------------------------------------------------

    [Fact]
    public void A_supplementary_character_is_one_character()
    {
        // U+10000 LINEAR B SYLLABLE B008 A is Linear_B: both its code units are in the one run.
        Assert.Equal("(0,1,Latin) (1,2,LinearB) (3,1,Latin)", Itemize("a\uD800\uDC00b"));
        Assert.Equal("(0,2,LinearB)", Itemize("\uD800\uDC00"));
    }

    [Fact]
    public void An_unpaired_surrogate_is_Common()
    {
        Assert.Equal("(0,3,Latin)", Itemize("a\uD800b"));
        Assert.Equal("(0,3,Latin)", Itemize("a\uDC00b"));
        Assert.Equal("(0,3,Latin)", Itemize("a\uD800\uD800"));
        Assert.Equal("(0,1,Common)", Itemize("\uDC00"));
        Assert.Equal("(0,2,Latin)", Itemize("\uD800a"));
    }

    [Fact]
    public void A_character_without_a_script_is_a_run_of_its_own()
    {
        // U+E000 is a private use character: Script Unknown, which is not Common.
        Assert.Equal("(0,1,Latin) (1,1,Unknown) (2,1,Latin)", Itemize("a\uE000b"));
    }

    // ---- the list, long texts -----------------------------------------------------------------------------------------

    [Fact]
    public void The_list_is_cleared_first()
    {
        var runs = new List<ScriptRun> { new(0, 5, UnicodeScript.Han), new(5, 5, UnicodeScript.Latin) };
        ScriptItemizer.Itemize("ab", runs);
        Assert.Equal(new[] { new ScriptRun(0, 2, UnicodeScript.Latin) }, runs);

        ScriptItemizer.Itemize("", runs);
        Assert.Empty(runs);
    }

    [Fact]
    public void A_null_list_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => ScriptItemizer.Itemize("a", null!));
    }

    [Fact]
    public void A_long_text_is_itemized_in_one_pass_and_the_runs_cover_it()
    {
        var builder = new StringBuilder();
        for (var i = 0; i < 20000; i++)
        {
            builder.Append("ab \u0628\u062C ");
        }

        var text = builder.ToString();
        var runs = new List<ScriptRun>();
        ScriptItemizer.Itemize(text, runs);
        AssertCovers(text, runs);
        Assert.Equal(40000, runs.Count);
        Assert.Equal(new ScriptRun(0, 3, UnicodeScript.Latin), runs[0]);
        Assert.Equal(new ScriptRun(3, 3, UnicodeScript.Arabic), runs[1]);
    }

    // The same text at two sizes, 10 times apart: the time for the larger may be at most 25 times the time for the smaller
    // (a linear pass gives about 10, a quadratic one about 100; see LinearTime). A run that is not finished after 20 s fails.
    [Theory]
    [InlineData("opening brackets that never close")]
    [InlineData("closing brackets that match nothing")]
    [InlineData("bracket pairs across scripts")]
    [InlineData("a new script at every character")]
    [InlineData("a million characters of one script")]
    public void Hostile_input_is_itemized_in_linear_time(string kind)
    {
        // The size is the number of characters (a million for the large input); the numbers are the runs, counted by hand.
        (string Text, int Runs) Make(int size) => kind switch
        {
            // The stack holds 32; after that nothing is paired, and the text is one run.
            "opening brackets that never close" => ("a" + new string('(', size), 1),
            "closing brackets that match nothing" => ("a" + new string(')', size), 1),

            // "a(\u0628)" repeated: the closing bracket goes back to the Latin run of its opening bracket, and the next "a(" joins it; so each unit adds an Arabic run and a Latin run, and the last closing bracket is a Latin run of its own.
            "bracket pairs across scripts" => (string.Concat(Enumerable.Repeat("a(\u0628)", size / 4)), size / 4 * 2 + 1),

            // Latin and Arabic letters in turn.
            "a new script at every character" => (string.Concat(Enumerable.Repeat("a\u0628", size / 2)), size),

            "a million characters of one script" => (new string('a', size), 1),

            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var result = LinearTime.AssertLinear(
            kind,
            1_000_000,
            size => Make(size).Text,
            text =>
            {
                var runs = new List<ScriptRun>();
                ScriptItemizer.Itemize(text, runs);
                return runs;
            });

        foreach (var (runs, size) in new[] { (result.Small, 100_000), (result.Large, 1_000_000) })
        {
            var (text, count) = Make(size);
            AssertCovers(text, runs);
            Assert.Equal(count, runs.Count);
        }
    }

    // ---- threads ------------------------------------------------------------------------------------------------------

    private const int Workers = 8;

    // ScriptItemizer has no state and says that it can be used from several threads, each with a list of its own. The texts
    // use the stack of the brackets in different ways (nested pairs, pairs across scripts, an overflow) and have surrogate
    // pairs, Japanese text and a private use character, so that a buffer that two calls shared would be left in another
    // state by each of them.
    [Fact]
    public void Many_threads_can_itemize_at_once()
    {
        string[] texts =
        [
            TestText.MixedParagraph,
            TestText.RtlParagraph,
            "a(\u0628[\u062C]\u062F)e",
            "a(\u0628[\u062C)]b",
            "a\u2329\u0628\u3009c",
            "a" + new string('(', 33) + "\u0628)",
            "\u65E5\u306E\u672C\u30AB\u30CA",
            "a\uD800\uDC00b\uE000\uD83D\uDE00",
            string.Concat(Enumerable.Repeat("ab (\u0628\u062C) ", 200)),
        ];
        var expected = texts.Select(Itemize).ToArray();

        ConcurrentWork.Run(Workers, worker =>
        {
            var runs = new List<ScriptRun>();
            for (var round = 0; round < 200; round++)
            {
                for (var step = 0; step < texts.Length; step++)
                {
                    // Each worker starts at another text, so that at any moment the threads are busy with different ones.
                    var which = (worker + step) % texts.Length;
                    ScriptItemizer.Itemize(texts[which], runs);
                    Assert.Equal(expected[which], Describe(runs));
                }
            }
        });
    }

    [Fact]
    public void The_sample_characters_have_the_scripts_the_cases_assume()
    {
        Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x3001));
        Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x0640));
        Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x30FC));
        Assert.Equal(UnicodeScript.Inherited, UnicodeProperties.GetScript(0x0301));
        Assert.Equal(UnicodeScript.Arabic, UnicodeProperties.GetScript(0x0660));
        Assert.Equal(UnicodeScript.Unknown, UnicodeProperties.GetScript(0xE000));
        Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x1F600));
        Assert.Equal(UnicodeScript.LinearB, UnicodeProperties.GetScript(0x10000));
    }
}
