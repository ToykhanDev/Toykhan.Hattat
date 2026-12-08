using System.Globalization;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.LineBreaking;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The conformance file of the Unicode line breaking algorithm (UAX #14) in version 17.0.0. Every line of
/// LineBreakTest.txt is a string of code points with a mark in front of the first one, between any two and after the
/// last one: U+00F7 (the division sign) where the default rules give a break opportunity and U+00D7 (the
/// multiplication sign) where they give none. The expected number of failing lines is 0: there is no list of
/// exceptions, no skipped line and no tolerance. A test that cannot find its file fails (see UcdFiles).
/// </summary>
public class LineBreakConformanceTests
{
    // What the file holds, counted after it had been fetched, with a script that is not the parser below (awk, on the
    // lines that do not start with #). The file also says it itself, in its last comment ("# Lines: 19338"), and the
    // test checks the two against each other. A parser that drops lines cannot reach the number, so the test cannot
    // pass by checking less than the file contains.
    private const int LineBreakTestLines = 19_338;

    private const string Break = "\u00F7";      // U+00F7, a break opportunity
    private const string NoBreak = "\u00D7";     // U+00D7, no break opportunity

    [Fact]
    public void LineBreakTest_txt_passes_on_every_line()
    {
        var failures = new Failures();
        var lines = 0;
        var announcedLines = -1;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(UcdFiles.Path("LineBreakTest.txt")))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '#')
            {
                if (line.StartsWith("# Lines:", StringComparison.Ordinal))
                {
                    announcedLines = int.Parse(line["# Lines:".Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
                }

                continue;
            }

            var (codePoints, marks) = ParseLine(line, lineNumber);
            lines++;

            var problem = Check(codePoints, marks);
            if (problem is not null)
            {
                failures.Add($"line {lineNumber}: {line} -> {problem}");
            }
        }

        Assert.Equal(LineBreakTestLines, lines);
        Assert.Equal(announcedLines, lines);
        Assert.True(failures.Count == 0, failures.Describe("LineBreakTest.txt"));
    }

    // ---- one line --------------------------------------------------------------------------------------------------

    // Runs the line breaker on the code points as UTF-16 text and compares each boundary with its mark. Boundary j is the
    // one before code point j; boundary 0 is the start of the text and boundary codePoints.Length its end. Returns null if
    // every boundary is as the file lists it, otherwise a description of the first difference.
    //
    // Besides the mark the test checks two things that the file does not say, so that they cannot go wrong unseen:
    //  - a boundary that the file marks as a break is Mandatory after a character that is a hard line break (BK, LF, NL,
    //    and CR when no LF follows it: LB4 and LB5) and Allowed everywhere else; the end of the text is always Mandatory
    //    (LB3);
    //  - there is no break opportunity between the two code units of a surrogate pair.
    private static string? Check(int[] codePoints, bool[] marks)
    {
        var count = codePoints.Length;
        var offsets = new int[count + 1];
        var length = 0;
        for (var j = 0; j < count; j++)
        {
            offsets[j] = length;
            length += codePoints[j] > 0xFFFF ? 2 : 1;
        }

        offsets[count] = length;

        var text = new char[length];
        for (var j = 0; j < count; j++)
        {
            var codePoint = codePoints[j];
            if (codePoint > 0xFFFF)
            {
                var offset = codePoint - 0x10000;
                text[offsets[j]] = (char)(0xD800 + (offset >> 10));
                text[offsets[j] + 1] = (char)(0xDC00 + (offset & 0x3FF));
            }
            else
            {
                text[offsets[j]] = (char)codePoint;
            }
        }

        var breaks = new BreakOpportunity[length + 1];
        LineBreaker.FindBreaks(text, breaks);

        for (var j = 0; j < count; j++)
        {
            if (codePoints[j] > 0xFFFF && breaks[offsets[j] + 1] != BreakOpportunity.Prohibited)
            {
                return $"a break is allowed inside the surrogate pair of {codePoints[j]:X4} (code point {j}); {Render(codePoints, offsets, breaks)}";
            }
        }

        for (var j = 0; j <= count; j++)
        {
            var expected = j == 0 ? BreakOpportunity.Prohibited
                : j == count ? BreakOpportunity.Mandatory
                : !marks[j] ? BreakOpportunity.Prohibited
                : IsHardBreakBetween(codePoints[j - 1], codePoints[j]) ? BreakOpportunity.Mandatory
                : BreakOpportunity.Allowed;

            var actual = breaks[offsets[j]];
            if (actual != expected)
            {
                return $"boundary {j} is {actual}, expected {expected}; the line breaker gives: {Render(codePoints, offsets, breaks)}";
            }
        }

        return null;
    }

    // BK, LF and NL are hard line breaks (LB4, LB5); so is CR, unless an LF follows it (CR x LF).
    private static bool IsHardBreakBetween(int previous, int next)
    {
        var previousClass = UnicodeProperties.GetLineBreakClass(previous);
        return previousClass is LineBreakClass.BK or LineBreakClass.LF or LineBreakClass.NL
            || (previousClass == LineBreakClass.CR && UnicodeProperties.GetLineBreakClass(next) != LineBreakClass.LF);
    }

    // The result in the notation of the file, to be compared with the line by eye.
    private static string Render(int[] codePoints, int[] offsets, BreakOpportunity[] breaks)
    {
        var parts = new List<string>();
        for (var j = 0; j <= codePoints.Length; j++)
        {
            parts.Add(breaks[offsets[j]] == BreakOpportunity.Prohibited ? NoBreak : Break);
            if (j < codePoints.Length)
            {
                parts.Add(codePoints[j].ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return string.Join(' ', parts);
    }

    // ---- parsing ---------------------------------------------------------------------------------------------------

    // A line is a mark, then a code point and a mark for each code point, and a comment after a tab and a "#": for
    // example "(no break) 2757 (no break) 0020 (break) 2757 (break) # ...", with the marks written as in the file. The
    // first mark is always "no break" (LB2: no break at the start of the text) and the last one "break" (LB3: always a
    // break at its end); anything else in the file is a surprise and stops the test.
    private static (int[] CodePoints, bool[] Marks) ParseLine(string line, int lineNumber)
    {
        var comment = line.IndexOf('#');
        var data = comment < 0 ? line : line[..comment];
        var tokens = data.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 3 || tokens.Length % 2 == 0)
        {
            throw new InvalidDataException($"LineBreakTest.txt line {lineNumber} is not a mark, then a code point and a mark for each code point: {line}");
        }

        var count = tokens.Length / 2;
        var codePoints = new int[count];
        var marks = new bool[count + 1];
        for (var j = 0; j <= count; j++)
        {
            marks[j] = tokens[2 * j] switch
            {
                Break => true,
                NoBreak => false,
                var other => throw new InvalidDataException($"LineBreakTest.txt line {lineNumber}: '{other}' is not a break mark: {line}"),
            };

            if (j < count)
            {
                codePoints[j] = int.Parse(tokens[2 * j + 1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                if (codePoints[j] > 0x10FFFF)
                {
                    throw new InvalidDataException($"LineBreakTest.txt line {lineNumber}: {codePoints[j]:X} is not a code point: {line}");
                }
            }
        }

        if (marks[0] || !marks[count])
        {
            throw new InvalidDataException($"LineBreakTest.txt line {lineNumber} does not start with {NoBreak} and end with {Break}: {line}");
        }

        return (codePoints, marks);
    }

    // ---- report ----------------------------------------------------------------------------------------------------

    private sealed class Failures
    {
        private readonly List<string> first = [];

        public int Count { get; private set; }

        public void Add(string description)
        {
            Count++;
            if (first.Count < 10)
            {
                first.Add(description);
            }
        }

        public string Describe(string file) =>
            Count == 0
                ? string.Empty
                : $"{Count} lines of {file} fail. The first {first.Count}:{Environment.NewLine}{string.Join(Environment.NewLine, first)}";
    }
}
