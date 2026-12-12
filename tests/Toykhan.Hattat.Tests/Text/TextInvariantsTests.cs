using System.Globalization;
using System.Text;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Text.Scripts;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// What holds for any text, whatever its characters. BidiParagraph.Analyze, LineBreaker.FindBreaks and
/// ScriptItemizer.Itemize are the first stop of all the text of a document, and it reaches them as it is: with control
/// characters, format characters, combining marks that have no base, unpaired surrogates and code points that are not
/// assigned. None of it may make them throw or give a result that does not fit the text. The fixed texts and the sweep of
/// the whole code space are checked by the same code, and what it checks is only what the documentation of the three
/// methods promises (the lengths, the ends, the surrogate pairs, the classes of the characters, the runs that cover the
/// text); the rules of the algorithms are worked out by hand in the test classes of each of them and in the conformance
/// files.
/// </summary>
public class TextInvariantsTests
{
    // The number of problems after which a sweep stops looking: a systematic fault would otherwise fill the report with
    // a million lines.
    private const int MaxProblems = 40;

    // What FindBreaks must overwrite in each element of the array it is given.
    private const BreakOpportunity Unwritten = (BreakOpportunity)byte.MaxValue;

    private const string AllTheOddCharacters = "a\u0000\t\u200B\u202E\u0301b\u2066\u2069\uDC00c\uD800";

    private static readonly TextDirection[] EveryDirection = [TextDirection.Auto, TextDirection.LeftToRight, TextDirection.RightToLeft];

    // The sweep: a character alone is analyzed as the paragraph of its own direction (Auto) and as a right to left one,
    // where the neutrals are at an odd level and the mirrored characters show; between two Latin letters, which decide
    // that the paragraph is left to right (Auto), the character is at the levels of a left to right paragraph.
    private static readonly TextDirection[] AutoAndRightToLeft = [TextDirection.Auto, TextDirection.RightToLeft];

    private static readonly TextDirection[] OnlyAuto = [TextDirection.Auto];

    // ---- fixed texts -------------------------------------------------------------------------------------------------

    // The kinds are names, not the texts themselves: several of the texts have characters that a test report cannot show,
    // a control character or an unpaired surrogate.
    [Theory]
    [InlineData("no text")]
    [InlineData("NUL")]
    [InlineData("tab")]
    [InlineData("zero width space")]
    [InlineData("embeddings and overrides that are never ended")]
    [InlineData("isolates that are never ended")]
    [InlineData("ends that end nothing")]
    [InlineData("all the bidirectional controls")]
    [InlineData("combining marks that have no base")]
    [InlineData("a high surrogate alone")]
    [InlineData("a low surrogate alone")]
    [InlineData("a low surrogate before a high one")]
    [InlineData("a high surrogate before a pair")]
    [InlineData("a high surrogate at the end")]
    [InlineData("all the odd characters")]
    public void Odd_characters_get_through_all_three_algorithms(string kind)
    {
        var text = kind switch
        {
            "no text" => string.Empty,
            "NUL" => "\u0000a\u0000b\u0000",
            "tab" => "\ta\tb\t",
            "zero width space" => "\u200Ba\u200Bb\u200B",
            "embeddings and overrides that are never ended" => "a\u202Ab\u202Bc\u202Dd\u202Ee",
            "isolates that are never ended" => "a\u2066b\u2067c\u2068d",
            "ends that end nothing" => "a\u202Cb\u2069c\u202C\u2069",
            "all the bidirectional controls" => "\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069\u200E\u200F\u061C",
            "combining marks that have no base" => "\u0301\u200D \u0301\n\u0301a",
            "a high surrogate alone" => "\uD800",
            "a low surrogate alone" => "\uDC00",
            "a low surrogate before a high one" => "a\uDC00\uD800b",
            "a high surrogate before a pair" => "\uD800\uD83D\uDE00",
            "a high surrogate at the end" => "a\uD800",
            "all the odd characters" => AllTheOddCharacters,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var problems = new List<string>();

        Check(text, EveryDirection, null, problems, new List<ScriptRun>());

        AssertNone(problems);
    }

    // The text of the case above that has them all: a, NUL, a tab, a zero width space, the right to left override, a combining
    // acute, b, LRI, PDI, an unpaired low surrogate, c and an unpaired high surrogate (12 code units). What each algorithm
    // must make of it was worked out by hand from the rules, which are named.
    //
    // UAX #24: every character between the letters is Common or Inherited, and an unpaired surrogate is Common, so all of
    // them follow the letter before them: one run of Latin.
    //
    // UAX #14: NUL, the override, the combining mark, LRI and PDI are CM. A CM joins the character before it (LB9), unless
    // that is a space, a zero width space or a line end: then it is a letter of its own (LB10). So NUL joins the a, the
    // override is a letter (it follows the zero width space) that the combining mark joins, and LRI and PDI join the b.
    // The tab is BA (no break before it, LB21), the zero width space is ZW (no break before it, LB7, and one after it, LB8),
    // the unpaired surrogates are letters (LB1) and letters are not broken (LB28). The only break in the text is before
    // unit 4, and the one at the end is mandatory (LB3).
    //
    // UAX #9: the first strong character is the a, so the paragraph is left to right (P2, P3). NUL, the zero width space
    // and the override are removed (X9) and take the level of the character before them. The override makes every
    // character after it R (X4, X6), the isolate controls included (X5a, X6a), and R stays at level 1 (I1). The tab, the
    // last character of the level 0 run, is between the a (L) and what follows, which is R: it takes the direction of the
    // paragraph (N2), level 0.
    [Fact]
    public void The_text_with_all_the_odd_characters_has_the_results_worked_out_by_hand()
    {
        var text = AllTheOddCharacters;
        Assert.Equal(12, text.Length);

        var runs = new List<ScriptRun>();
        ScriptItemizer.Itemize(text, runs);
        Assert.Equal(new[] { new ScriptRun(0, 12, UnicodeScript.Latin) }, runs);

        var breaks = new BreakOpportunity[text.Length + 1];
        LineBreaker.FindBreaks(text, breaks);
        Assert.Equal(
            [
                BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited,
                BreakOpportunity.Allowed, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited,
                BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited, BreakOpportunity.Prohibited,
                BreakOpportunity.Mandatory,
            ],
            breaks);

        var paragraph = BidiParagraph.Analyze(text, TextDirection.Auto);
        Assert.Equal(0, paragraph.ParagraphLevel);
        Assert.Equal(
            [
                BidiClass.L, BidiClass.BN, BidiClass.S, BidiClass.BN, BidiClass.RLO, BidiClass.NSM,
                BidiClass.L, BidiClass.LRI, BidiClass.PDI, BidiClass.L, BidiClass.L, BidiClass.L,
            ],
            paragraph.OriginalClasses.ToArray());
        Assert.Equal(new sbyte[] { 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1 }, paragraph.Levels.ToArray());
    }

    // ---- the odd characters in every order ---------------------------------------------------------------------------

    // Every text of up to four characters out of these seventeen (about 89,000 texts) goes through the three algorithms, so
    // that the neighbours that the single characters do not have are all there: a surrogate after another one of its kind,
    // a mark after a line end or after a zero width space, an isolate that is closed before it is opened or never closed,
    // an embedding that a paragraph separator ends, brackets around letters of another script, a carriage return and a
    // line feed in either order. The characters, with the classes that they are here for:
    // letters of three scripts (L, R, AL), a space, LF, CR, NUL (BN, CM), a zero width space (ZW), a combining mark
    // (NSM, CM, Inherited), RLE and PDF, RLI and PDI, two brackets and the two unpaired surrogates, which make a pair
    // when the high one comes first and the low one follows.
    [Fact]
    public void Every_short_text_of_odd_characters_gets_through_all_three_algorithms()
    {
        const string alphabet = "a\u05D0\u0628 \n\r\u0000\u200B\u0301\u202B\u202C\u2067\u2069()\uD800\uDC00";
        Assert.Equal(17, alphabet.Length);

        var problems = new List<string>();
        var runs = new List<ScriptRun>();
        var characters = new char[4];

        var count = 1;
        for (var length = 1; length <= characters.Length; length++)
        {
            count *= alphabet.Length;
            for (var number = 0; number < count && problems.Count < MaxProblems; number++)
            {
                var rest = number;
                for (var position = 0; position < length; position++)
                {
                    characters[position] = alphabet[rest % alphabet.Length];
                    rest /= alphabet.Length;
                }

                Check(new string(characters, 0, length), EveryDirection, null, problems, runs);
            }
        }

        AssertNone(problems);
    }

    // ---- every code point --------------------------------------------------------------------------------------------

    // Every code point of the code space goes through the three algorithms twice: as the whole text, and between two Latin
    // letters, so that it has a neighbour on each side that is neither a mark nor a space, whatever it is itself. A surrogate
    // code point is the text of one code unit, an unpaired surrogate. This takes the paths that the tables do not reach by
    // themselves: the classes that rule LB1 resolves, the supplementary planes, the noncharacters, the surrogates, the
    // code points that are not assigned.
    //
    // Besides the promises of the other checks, the runs of the one-character texts are known without any rule of the
    // algorithm but the two that decide whether a character joins the run before it (rules 2 and 4 of ScriptItemizer):
    // alone, one run of the script of the character, or of Common if it has none of its own; between the letters, one Latin
    // run if the character is weak, is Latin or is also used by Latin (Script_Extensions), otherwise a Latin, a run of the
    // character and a Latin again.
    [Fact]
    public void Every_code_point_alone_and_between_letters_gets_through_all_three_algorithms()
    {
        var problems = new List<string>();
        var runs = new List<ScriptRun>();

        for (var codePoint = 0; codePoint <= 0x10FFFF && problems.Count < MaxProblems; codePoint++)
        {
            var alone = codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint);
            var between = "a" + alone + "a";
            var script = ScriptOf(codePoint);

            ScriptRun[] expectedAlone = [new ScriptRun(0, alone.Length, IsWeak(script) ? UnicodeScript.Common : script)];
            Check(alone, AutoAndRightToLeft, expectedAlone, problems, runs);

            ScriptRun[] expectedBetween;
            if (IsWeak(script) || script == UnicodeScript.Latin || Extends(codePoint, UnicodeScript.Latin))
            {
                expectedBetween = [new ScriptRun(0, between.Length, UnicodeScript.Latin)];
            }
            else
            {
                expectedBetween =
                [
                    new ScriptRun(0, 1, UnicodeScript.Latin),
                    new ScriptRun(1, alone.Length, script),
                    new ScriptRun(1 + alone.Length, 1, UnicodeScript.Latin),
                ];
            }

            Check(between, OnlyAuto, expectedBetween, problems, runs);
        }

        AssertNone(problems);
    }

    // ---- the checks --------------------------------------------------------------------------------------------------

    // The problems are lines of text, each with the text it is about; a failed assertion shows its message whole, where a
    // report of a collection shortens every line.
    private static void AssertNone(List<string> problems) =>
        Assert.True(problems.Count == 0, "Problems found:" + Environment.NewLine + string.Join(Environment.NewLine, problems));

    // Puts what is wrong with the results of the three algorithms for the text in problems, one line each, and nothing if
    // all is well. An exception is a problem as well. expectedRuns is what Itemize must give, or null if only the promises
    // are checked; runs is the list that Itemize is given.
    private static void Check(string text, TextDirection[] directions, ScriptRun[]? expectedRuns, List<string> problems, List<ScriptRun> runs)
    {
        foreach (var direction in directions)
        {
            try
            {
                CheckBidi(text, direction, problems);
            }
            catch (Exception ex)
            {
                problems.Add($"{Escape(text)}: Analyze({direction}) threw {ex.GetType().Name}: {ex.Message}");
            }
        }

        try
        {
            CheckBreaks(text, problems);
        }
        catch (Exception ex)
        {
            problems.Add($"{Escape(text)}: FindBreaks threw {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            CheckRuns(text, expectedRuns, problems, runs);
        }
        catch (Exception ex)
        {
            problems.Add($"{Escape(text)}: Itemize threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    // BidiParagraph.Analyze: one class and one level for each code unit, the two units of a surrogate pair alike, the class
    // that the data gives to the character (an unpaired surrogate is a character of its own), the levels of 0 to 126, the
    // level of a character that X9 removes the one of the character before it, and the mirror flag that the property and
    // the level give.
    private static void CheckBidi(string text, TextDirection direction, List<string> problems)
    {
        var paragraph = BidiParagraph.Analyze(text, direction);
        var levels = paragraph.Levels;
        var classes = paragraph.OriginalClasses;

        void Report(string what) => problems.Add($"{Escape(text)}: Analyze({direction}): {what}");

        if (levels.Length != text.Length || classes.Length != text.Length)
        {
            Report($"{levels.Length} levels and {classes.Length} classes for {text.Length} code units");
            return;
        }

        var expectedParagraphLevel = direction switch
        {
            TextDirection.LeftToRight => 0,
            TextDirection.RightToLeft => 1,
            _ => paragraph.ParagraphLevel,
        };
        if (paragraph.ParagraphLevel != expectedParagraphLevel || paragraph.ParagraphLevel is not (0 or 1))
        {
            Report($"the paragraph level is {paragraph.ParagraphLevel}");
        }

        var previousLevel = paragraph.ParagraphLevel;
        for (var index = 0; index < text.Length;)
        {
            var codePoint = CodePointAt(text, index, out var units);
            var expectedClass = UnicodeProperties.GetBidiClass(codePoint);
            var level = levels[index];

            if (level is < 0 or > 126)
            {
                Report($"the level of unit {index} is {level}");
            }

            var removed = expectedClass is BidiClass.BN or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO or BidiClass.PDF;
            if (removed && level != previousLevel)
            {
                Report($"unit {index} is removed by X9 and has the level {level}, not that of the character before it, {previousLevel}");
            }

            for (var unit = index; unit < index + units; unit++)
            {
                if (classes[unit] != expectedClass)
                {
                    Report($"the class of unit {unit} is {classes[unit]}, not {expectedClass}");
                }

                if (levels[unit] != level)
                {
                    Report($"the units {index} and {unit} are one character and have the levels {level} and {levels[unit]}");
                }

                var expectedMirrored = (level & 1) == 1 && UnicodeProperties.GetMirror(codePoint) != codePoint;
                if (paragraph.IsMirrored(unit) != expectedMirrored)
                {
                    Report($"IsMirrored({unit}) is not {expectedMirrored}");
                }
            }

            previousLevel = level;
            index += units;
        }
    }

    // LineBreaker.FindBreaks: every element of the array written with one of the three values, a prohibited break at the
    // start (a mandatory one in the empty text) and a mandatory one at the end, no break inside a surrogate pair, and a
    // mandatory break in the text only after a character that ends a line (BK, LF, NL, and CR unless an LF follows), and
    // always there.
    private static void CheckBreaks(string text, List<string> problems)
    {
        var breaks = new BreakOpportunity[text.Length + 1];
        Array.Fill(breaks, Unwritten);

        LineBreaker.FindBreaks(text, breaks);

        void Report(string what) => problems.Add($"{Escape(text)}: FindBreaks: {what}");

        for (var i = 0; i < breaks.Length; i++)
        {
            if (breaks[i] is not (BreakOpportunity.Prohibited or BreakOpportunity.Allowed or BreakOpportunity.Mandatory))
            {
                Report($"the element {i} was not written, or has the value {(int)breaks[i]}");
                return;
            }
        }

        var expectedStart = text.Length == 0 ? BreakOpportunity.Mandatory : BreakOpportunity.Prohibited;
        if (breaks[0] != expectedStart)
        {
            Report($"the break at the start is {breaks[0]}");
        }

        if (breaks[^1] != BreakOpportunity.Mandatory)
        {
            Report($"the break at the end is {breaks[^1]}");
        }

        for (var i = 1; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i - 1]) && char.IsLowSurrogate(text[i]))
            {
                if (breaks[i] != BreakOpportunity.Prohibited)
                {
                    Report($"the break at {i} is {breaks[i]}, inside a surrogate pair");
                }

                continue;
            }

            var before = UnicodeProperties.GetLineBreakClass(CodePointBefore(text, i));
            var endsLine = before is LineBreakClass.BK or LineBreakClass.LF or LineBreakClass.NL
                || (before == LineBreakClass.CR && text[i] != '\n');
            if ((breaks[i] == BreakOpportunity.Mandatory) != endsLine)
            {
                Report($"the break at {i} is {breaks[i]}, after a character of the class {before}");
            }
        }
    }

    // ScriptItemizer.Itemize: runs that follow each other from 0 to the end of the text without a gap, none empty, none
    // that starts inside a surrogate pair, two neighbours of different scripts; no run of Common or Inherited unless no
    // character of the text has a script of its own, and then one run of Common. And, if the caller knows them, the runs
    // themselves.
    private static void CheckRuns(string text, ScriptRun[]? expectedRuns, List<string> problems, List<ScriptRun> runs)
    {
        ScriptItemizer.Itemize(text, runs);

        void Report(string what) => problems.Add($"{Escape(text)}: Itemize gave {Describe(runs)}: {what}");

        var position = 0;
        UnicodeScript? previous = null;
        foreach (var run in runs)
        {
            if (run.Start != position || run.Length <= 0 || run.Script == previous)
            {
                Report($"the run {run} does not follow the one before it");
                return;
            }

            if (run.Start > 0 && char.IsHighSurrogate(text[run.Start - 1]) && char.IsLowSurrogate(text[run.Start]))
            {
                Report($"the run {run} starts inside a surrogate pair");
            }

            position += run.Length;
            previous = run.Script;
        }

        if (position != text.Length)
        {
            Report($"the runs end at {position}, the text at {text.Length}");
            return;
        }

        var hasScriptOfItsOwn = false;
        for (var index = 0; index < text.Length;)
        {
            hasScriptOfItsOwn |= !IsWeak(ScriptOf(CodePointAt(text, index, out var units)));
            index += units;
        }

        if (!hasScriptOfItsOwn)
        {
            if (runs.Count != (text.Length == 0 ? 0 : 1) || (runs.Count == 1 && runs[0].Script != UnicodeScript.Common))
            {
                Report("a text without a script of its own is one run of Common");
            }
        }
        else if (runs.Any(run => IsWeak(run.Script)))
        {
            Report("a run is of Common or Inherited");
        }

        if (expectedRuns is not null && !runs.SequenceEqual(expectedRuns))
        {
            Report($"the runs must be {Describe(expectedRuns)}");
        }
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    private static string Describe(IEnumerable<ScriptRun> runs) =>
        string.Join(" ", runs.Select(run => $"({run.Start},{run.Length},{run.Script})"));

    // The text with every code unit that is not a printable ASCII character written as \uXXXX, so that a report shows it.
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var unit in text)
        {
            if (unit is >= ' ' and <= '~')
            {
                builder.Append(unit);
            }
            else
            {
                builder.Append("\\u").Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    // The character that starts at the index: a high surrogate followed by a low one is one character, any other
    // surrogate is a character of its own and its code point is its value.
    private static int CodePointAt(string text, int index, out int units)
    {
        if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            units = 2;
            return char.ConvertToUtf32(text[index], text[index + 1]);
        }

        units = 1;
        return text[index];
    }

    // The character that ends at the index (the index is more than 0 and is not inside a surrogate pair).
    private static int CodePointBefore(string text, int index) =>
        index >= 2 && char.IsHighSurrogate(text[index - 2]) && char.IsLowSurrogate(text[index - 1])
            ? char.ConvertToUtf32(text[index - 2], text[index - 1])
            : text[index - 1];

    private static bool IsWeak(UnicodeScript script) => script is UnicodeScript.Common or UnicodeScript.Inherited;

    // ScriptItemizer takes an unpaired surrogate for Common; the property tables say Unknown for it.
    private static UnicodeScript ScriptOf(int codePoint) =>
        codePoint is >= 0xD800 and <= 0xDFFF ? UnicodeScript.Common : UnicodeProperties.GetScript(codePoint);

    private static bool Extends(int codePoint, UnicodeScript script)
    {
        foreach (var candidate in UnicodeProperties.GetScriptExtensions(codePoint))
        {
            if (candidate == script)
            {
                return true;
            }
        }

        return false;
    }
}
