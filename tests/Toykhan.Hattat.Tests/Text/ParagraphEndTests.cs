using System.Globalization;
using System.Text;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Where a paragraph of a text ends, as <c>TextLayout</c> finds it. A paragraph ends after the first character, from where it starts, that ends a
/// line, or at the end of the text; a carriage return that a line feed follows is one line end, and the paragraph has both. The layout used to find
/// the ends by breaking all of the text into lines with the line breaker of the library and taking the next mandatory break (UAX #14, rules LB4 and
/// LB5). It now looks for the seven characters that end a line, from where the paragraph starts to where it ends, so that a box that cuts a text
/// does not go through the text that it cuts off. What is held here is that the new way gives what the old one gave: for every UTF-16 code unit in
/// the places where a character can stand, for every sequence of line ends, for random texts of the characters that a line breaking rule treats in
/// its own way, and from every start, not only from 0 (a paragraph starts where the one before it ended, and a start may be inside a pair of line
/// ends, or past the end of the text). The old way is written again here, from the line breaker, so that the code under test is not the measure of
/// itself.
/// </summary>
public class ParagraphEndTests
{
    // The number of problems after which a sweep stops looking: a systematic fault would otherwise fill the report with a million lines.
    private const int MaxProblems = 40;

    // The characters that end a line: the line feed, the carriage return, the line tabulation, the form feed, next line, and the line and paragraph
    // separators (the classes LF, CR, BK and NL of UAX #14). A test below holds that there are no others in the whole code space.
    private static readonly char[] LineEnds = ['\n', '\r', '\U0000000B', '\U0000000C', '\U00000085', '\U00002028', '\U00002029'];

    // What stands before and after the character of a sweep. A character is alone, next to a letter, between two, before and after a combining mark
    // (which a base character takes in, and a line end does not: LB9 and LB10), next to a joiner, and next to a carriage return and a line feed, and
    // between them, and next to the pair.
    private static readonly (string Before, string After)[] Contexts =
    [
        (string.Empty, string.Empty),
        ("a", string.Empty),
        (string.Empty, "a"),
        ("a", "b"),
        (string.Empty, "\U00000301"),
        ("\U00000301", string.Empty),
        ("a", "\U00000301"),
        ("a\U00000301", "b"),
        ("a", "\U00000301b"),
        ("\U0000200D", string.Empty),
        (string.Empty, "\U0000200D"),
        (string.Empty, "\U0000200B"),
        ("\uD800", string.Empty),
        (string.Empty, "\uDC00"),
        ("\r", string.Empty),
        ("\n", string.Empty),
        (string.Empty, "\r"),
        (string.Empty, "\n"),
        ("\r", "\n"),
        ("\n", "\r"),
        ("\r\n", string.Empty),
        (string.Empty, "\r\n"),
    ];

    // The characters of the random texts, 30 of them, as strings because a surrogate pair is two code units: the seven that end a line; the
    // characters that the rules about combining marks and joiners are about (two combining marks, the zero width joiner, the zero width space, the
    // word joiner, NUL); an emoji and four surrogates, a high one and a low one of that emoji and of another pair, which are alone or make a pair
    // as they come; and the letters and the marks of a text (a letter, another, a space, a tab, a digit, a hyphen, a comma, an Arabic letter, an
    // ideograph, two brackets, a no-break space).
    private static readonly string[] Alphabet =
    [
        "\n", "\r", "\U0000000B", "\U0000000C", "\U00000085", "\U00002028", "\U00002029",
        "\U00000301", "\U00000300", "\U0000200D", "\U0000200B", "\U00002060", "\U00000000",
        "\U0001F600", "\uD83D", "\uDE00", "\uD800", "\uDC00",
        "a", "b", " ", "\t", "1", "-", ",", "\U00000628", "\U00004E2D", "(", ")", "\U000000A0",
    ];

    // ---- the old way, and what is compared with it -------------------------------------------------------------------

    // The end of the paragraph that starts at the index, as the layout found it before: the line breaker breaks the whole text, and the paragraph
    // ends at the first mandatory break after its first code unit, or at the end of the text (an empty text has an empty paragraph).
    private static int Reference(ReadOnlySpan<BreakOpportunity> breaks, int start)
    {
        var length = breaks.Length - 1;
        var end = start + 1;
        while (end < length && breaks[end] != BreakOpportunity.Mandatory)
        {
            end++;
        }

        return Math.Min(end, length);
    }

    // Puts a line in problems for each start, from 0 to one past the end of the text, that the old way and the new one do not end alike.
    private static void Check(string text, List<string> problems)
    {
        var breaks = new BreakOpportunity[text.Length + 1];
        LineBreaker.FindBreaks(text, breaks);

        for (var start = 0; start <= text.Length + 1 && problems.Count < MaxProblems; start++)
        {
            var expected = Reference(breaks, start);
            var actual = TextLayout.ParagraphEnd(text, start);
            if (actual != expected)
            {
                problems.Add($"{Escape(text)} from {start}: the paragraph ends at {actual}, and at {expected} by the line breaker");
            }
        }
    }

    // The problems are lines of text, each with the text it is about; a failed assertion shows its message whole, where a report of a collection
    // shortens every line.
    private static void AssertNone(List<string> problems) =>
        Assert.True(problems.Count == 0, "Problems found:" + Environment.NewLine + string.Join(Environment.NewLine, problems));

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

    // ---- fixed cases ---------------------------------------------------------------------------------------------------

    // Each end was worked out by hand: the paragraph that starts at the index ends after the first line end from it, and after the line feed that
    // follows it if that is a carriage return, or else at the end of the text.
    [Fact]
    public void The_ends_of_fixed_cases_are_where_the_rule_puts_them()
    {
        (string Text, int Start, int End)[] cases =
        [
            // No line end: the whole of the text, from any start, and from its end (nothing is left, and the end is where the start is) or past it
            // (the layout never starts there, and the end is the end of the text, as it was).
            (string.Empty, 0, 0),
            (string.Empty, 5, 0),
            ("a", 0, 1),
            ("abc", 0, 3),
            ("abc", 2, 3),
            ("abc", 3, 3),
            ("abc", 4, 3),

            // A line feed ends its paragraph and is in it; the next one starts after it, and a line feed that ends the text leaves no paragraph
            // after it.
            ("a\nb", 0, 2),
            ("a\nb", 2, 3),
            ("a\n", 0, 2),
            ("a\n", 2, 2),
            ("\n", 0, 1),
            ("\n\nb", 0, 1),
            ("\n\nb", 1, 2),
            ("\n\nb", 2, 3),

            // A carriage return alone is a line end (at the end of the text too); one that a line feed follows takes the line feed with it; from
            // the line feed of a pair, which is where a start can be, the paragraph is that line feed.
            ("a\rb", 0, 2),
            ("a\r", 0, 2),
            ("a\r\nb", 0, 3),
            ("a\r\nb", 2, 3),
            ("a\r\nb", 3, 4),
            ("a\r\n", 0, 3),
            ("\r\n\r\n", 0, 2),
            ("\r\n\r\n", 2, 4),
            ("\r\n\r\n", 1, 2),

            // A carriage return that another one or a line end of another kind follows is alone; a line feed that a carriage return follows is
            // alone too.
            ("\r\r\n", 0, 1),
            ("\r\r\n", 1, 3),
            ("\r\U00000085", 0, 1),
            ("\n\r", 0, 1),
            ("\n\r", 1, 2),

            // The line tabulation, the form feed, next line and the two separators.
            ("a\U0000000Bb", 0, 2),
            ("a\U0000000Cb", 0, 2),
            ("a\U00000085b", 0, 2),
            ("a\U00002028b", 0, 2),
            ("a\U00002029b", 0, 2),
            ("a\U0000000B\nb", 0, 2),
            ("a\U0000000B\nb", 2, 3),

            // What gives a line break opportunity and is not a line end: a zero width space, a space, a tab, a hyphen, a no-break space.
            ("a\U0000200Bb c\td-e\U000000A0f", 0, 11),

            // A combining mark or a joiner before a line end stays in its paragraph; one after it starts the next, which is a paragraph with a mark
            // that has no base.
            ("a\U00000301\nb", 0, 3),
            ("a\U0000200D\nb", 0, 3),
            ("a\n\U00000301b", 0, 2),
            ("a\n\U00000301b", 2, 4),

            // Surrogates: a pair is two code units and neither ends a paragraph, and nor does a surrogate that has no pair; NUL is a character like
            // the rest.
            ("\U0001F600\nb", 0, 3),
            ("\uD83D\nb", 0, 2),
            ("\uDE00\nb", 0, 2),
            ("a\U00000000b\nc", 0, 4),
        ];

        var problems = new List<string>();
        foreach (var (text, start, end) in cases)
        {
            var actual = TextLayout.ParagraphEnd(text, start);
            if (actual != end)
            {
                problems.Add($"{Escape(text)} from {start}: the paragraph ends at {actual}, not at {end}");
            }
        }

        AssertNone(problems);
    }

    // ---- what the line breaker says ----------------------------------------------------------------------------------

    // Every code unit of the first plane, in every one of the places that Contexts has, is a text, and each text is looked at from every start (about
    // 1.4 million texts). It is the sweep that finds a character that is a line end to the line breaker and is not one of the seven.
    [Fact]
    public void Every_code_unit_in_every_context_ends_a_paragraph_where_the_line_breaker_says()
    {
        var problems = new List<string>();

        for (var unit = 0; unit <= 0xFFFF && problems.Count < MaxProblems; unit++)
        {
            var character = ((char)unit).ToString();
            foreach (var (before, after) in Contexts)
            {
                Check(string.Concat(before, character, after), problems);
            }
        }

        AssertNone(problems);
    }

    // Every sequence of one to four line ends, alone, between letters and next to a combining mark, a joiner and a zero width space: the carriage
    // return and the line feed in either order and any number of times, and the other five with them.
    [Fact]
    public void Every_sequence_of_up_to_four_line_ends_ends_a_paragraph_where_the_line_breaker_says()
    {
        (string Before, string After)[] places =
        [
            (string.Empty, string.Empty),
            ("a", string.Empty),
            (string.Empty, "a"),
            ("a", "b"),
            ("\U00000301", string.Empty),
            (string.Empty, "\U00000301"),
            ("a", "\U00000301b"),
            ("\U0000200D", string.Empty),
            (string.Empty, "\U0000200B"),
        ];
        var problems = new List<string>();

        var sequences = new List<string> { string.Empty };
        var count = 0;
        for (var length = 1; length <= 4; length++)
        {
            sequences = sequences.SelectMany(sequence => LineEnds.Select(lineEnd => sequence + lineEnd)).ToList();
            count += sequences.Count;
            foreach (var sequence in sequences)
            {
                foreach (var (before, after) in places)
                {
                    Check(before + sequence + after, problems);
                }
            }
        }

        Assert.Equal(7 + 49 + 343 + 2401, count);
        AssertNone(problems);
    }

    // Texts of up to 24 characters out of the thirty of Alphabet, from a generator with a fixed seed so that a failure is the same every time
    // (300,000 texts, from every start). A little under a quarter of the characters end a line, and a fifth are marks, joiners and NUL, so that a
    // line end is often next to the characters that the rules about them concern, and a pair of line ends is a common thing.
    [Fact]
    public void Random_texts_end_their_paragraphs_where_the_line_breaker_says()
    {
        Assert.Equal(30, Alphabet.Length);
        var random = new Random(20261215);
        var problems = new List<string>();
        var builder = new StringBuilder();

        for (var number = 0; number < 300_000 && problems.Count < MaxProblems; number++)
        {
            builder.Clear();
            var length = random.Next(0, 25);
            for (var i = 0; i < length; i++)
            {
                builder.Append(Alphabet[random.Next(Alphabet.Length)]);
            }

            Check(builder.ToString(), problems);
        }

        AssertNone(problems);
    }

    // The new way looks at code units and knows seven of them. That is right only if no other code point is one that a mandatory break follows: a
    // character that a later version of Unicode puts in the class BK or NL, in the planes above the first or below it, would end a line for the
    // line breaker and not for the layout. This holds the assumption against the data (Unicode 17.0.0), the whole code space of it.
    [Fact]
    public void The_characters_that_a_mandatory_break_follows_are_the_seven_that_end_a_paragraph()
    {
        var found = new List<int>();
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (UnicodeProperties.GetLineBreakClass(codePoint) is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL)
            {
                found.Add(codePoint);
            }
        }

        Assert.Equal(LineEnds.Select(lineEnd => (int)lineEnd).Order().ToArray(), found.ToArray());
    }
}
