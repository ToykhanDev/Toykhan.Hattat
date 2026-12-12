using System.Globalization;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The conformance files of the Unicode Bidirectional Algorithm (UAX #9) in version 17.0.0. Every line of BidiTest.txt
/// (sequences of Bidi_Class values) and of BidiCharacterTest.txt (code points, brackets included) must give the
/// resolved levels and the visual order that the file lists. The expected number of failing lines is 0: there is no
/// list of exceptions, no skipped line and no tolerance. A test that cannot find its file fails (see UcdFiles).
/// </summary>
public class BidiConformanceTests
{
    // What the two files hold, counted after they had been fetched and read with a separate script. A parser that drops
    // lines cannot reach these numbers, so the tests below cannot pass by checking less than the files contain.
    private const int BidiTestDataLines = 490_846;
    private const int BidiTestCases = 770_241;            // a data line counts once for each paragraph direction in its bit set
    private const int BidiTestLevelGroups = 1_328;        // @Levels lines (every one is followed by an @Reorder line)
    private const int BidiCharacterTestLines = 91_707;

    private static readonly Dictionary<string, BidiClass> ClassByName = Enum.GetValues<BidiClass>().ToDictionary(value => value.ToString());

    // The bits of the bit set of BidiTest.txt: 1 = auto (left to right if there is no strong character), 2 = left to
    // right, 4 = right to left.
    private static readonly (int Bit, TextDirection Direction)[] BitSetDirections =
    [
        (1, TextDirection.Auto),
        (2, TextDirection.LeftToRight),
        (4, TextDirection.RightToLeft),
    ];

    [Fact]
    public void BidiTest_txt_passes_on_every_line()
    {
        var failures = new Failures();
        int[]? expectedLevels = null;
        int[]? expectedOrder = null;
        var levelGroups = 0;
        var dataLines = 0;
        var cases = 0;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(UcdFiles.Path("BidiTest.txt")))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '@')
            {
                // "Any other line starting with @ is to be ignored" (BidiTest.txt); there is none in 17.0.0.
                if (line.StartsWith("@Levels:", StringComparison.Ordinal))
                {
                    expectedLevels = ParseLevels(line["@Levels:".Length..]);
                    levelGroups++;
                }
                else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
                {
                    expectedOrder = ParseIndexes(line["@Reorder:".Length..]);
                }

                continue;
            }

            if (expectedLevels is null || expectedOrder is null)
            {
                throw new InvalidDataException($"BidiTest.txt line {lineNumber} is a data line before @Levels and @Reorder.");
            }

            var separator = line.IndexOf(';');
            if (separator < 0)
            {
                throw new InvalidDataException($"BidiTest.txt line {lineNumber} has no ';': {line}");
            }

            var names = line[..separator].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            var classes = new BidiClass[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                classes[i] = ClassByName.TryGetValue(names[i], out var parsed)
                    ? parsed
                    : throw new InvalidDataException($"BidiTest.txt line {lineNumber}: '{names[i]}' is not a Bidi_Class value.");
            }

            var bitset = int.Parse(line[(separator + 1)..].Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            if (bitset == 0 || (bitset & ~7) != 0)
            {
                throw new InvalidDataException($"BidiTest.txt line {lineNumber}: the bit set {bitset:X} is not a combination of 1, 2 and 4.");
            }

            dataLines++;

            // "it is assumed that no bidi paired brackets exist in the input that would affect the resolved levels"
            var brackets = new int[classes.Length];
            string? problem = null;

            foreach (var (bit, direction) in BitSetDirections)
            {
                if ((bitset & bit) == 0)
                {
                    continue;
                }

                cases++;
                problem ??= Check(classes, brackets, direction, -1, expectedLevels, expectedOrder);
            }

            if (problem is not null)
            {
                failures.Add($"line {lineNumber}: {line} -> {problem}");
            }
        }

        Assert.Equal(BidiTestLevelGroups, levelGroups);
        Assert.Equal(BidiTestDataLines, dataLines);
        Assert.Equal(BidiTestCases, cases);
        Assert.True(failures.Count == 0, failures.Describe("BidiTest.txt"));
    }

    [Fact]
    public void BidiCharacterTest_txt_passes_on_every_line()
    {
        var failures = new Failures();
        var lines = 0;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(UcdFiles.Path("BidiCharacterTest.txt")))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var fields = ParseCharacterTestLine(line, lineNumber);
            lines++;

            var classes = new BidiClass[fields.CodePoints.Length];
            var brackets = new int[fields.CodePoints.Length];
            for (var i = 0; i < classes.Length; i++)
            {
                classes[i] = UnicodeProperties.GetBidiClass(fields.CodePoints[i]);
                brackets[i] = BracketId(fields.CodePoints[i]);
            }

            var problem = Check(classes, brackets, fields.Direction, fields.ParagraphLevel, fields.Levels, fields.Order);
            if (problem is not null)
            {
                failures.Add($"line {lineNumber}: {line} -> {problem}");
            }
        }

        Assert.Equal(BidiCharacterTestLines, lines);
        Assert.True(failures.Count == 0, failures.Describe("BidiCharacterTest.txt"));
    }

    // The same lines through BidiParagraph, which is what the layout uses: UTF-16 text in, one level per code unit
    // out. BidiParagraph gives the characters that rule X9 removes the level of the character before them (the
    // resolver gives them none), so those characters are left out of the comparison, and out of the visual order,
    // which is not changed by an element that has the level of its neighbour.
    [Fact]
    public void BidiCharacterTest_txt_passes_on_every_line_through_BidiParagraph()
    {
        var failures = new Failures();
        var lines = 0;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(UcdFiles.Path("BidiCharacterTest.txt")))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var fields = ParseCharacterTestLine(line, lineNumber);
            lines++;

            // The file has no code point above U+FFFF, so a code point is one code unit and the indices are the same.
            var text = string.Create(fields.CodePoints.Length, fields.CodePoints, static (span, codePoints) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = codePoints[i] <= 0xFFFF ? (char)codePoints[i] : throw new InvalidDataException("A code point above U+FFFF.");
                }
            });

            var paragraph = BidiParagraph.Analyze(text, fields.Direction);
            var levels = paragraph.Levels.ToArray();
            BidiResolver.ResetWhitespaceLevels(paragraph.OriginalClasses, paragraph.ParagraphLevel, 0, levels.Length, levels);
            var order = new int[levels.Length];
            BidiResolver.ReorderVisual(levels, order);
            var keptOrder = order.Where(index => fields.Levels[index] >= 0).ToArray();

            var problem = Compare(paragraph.ParagraphLevel, levels, keptOrder, fields.ParagraphLevel, fields.Levels, fields.Order, skipRemoved: true);
            if (problem is not null)
            {
                failures.Add($"line {lineNumber}: {line} -> {problem}");
            }
        }

        Assert.Equal(BidiCharacterTestLines, lines);
        Assert.True(failures.Count == 0, failures.Describe("BidiCharacterTest.txt through BidiParagraph"));
    }

    // ---- one case --------------------------------------------------------------------------------------------------

    // Runs the resolver, rule L1 for the whole input as one line, and rule L2; returns null if the result is what the
    // file lists, otherwise a description of the difference. expectedParagraphLevel is -1 where the file gives none.
    private static string? Check(
        BidiClass[] classes, int[] brackets, TextDirection direction, int expectedParagraphLevel, int[] expectedLevels, int[] expectedOrder)
    {
        var length = classes.Length;
        if (expectedLevels.Length != length)
        {
            throw new InvalidDataException($"The file lists {expectedLevels.Length} levels for {length} characters.");
        }

        var levels = new sbyte[length];
        var paragraphLevel = BidiResolver.ResolveLevels(classes, brackets, direction, levels);
        BidiResolver.ResetWhitespaceLevels(classes, paragraphLevel, 0, length, levels);

        var kept = 0;
        foreach (var level in levels)
        {
            if (level >= 0)
            {
                kept++;
            }
        }

        var order = new int[kept];
        BidiResolver.ReorderVisual(levels, order);
        return Compare(paragraphLevel, levels, order, expectedParagraphLevel, expectedLevels, expectedOrder, skipRemoved: false);
    }

    private static string? Compare(
        int paragraphLevel, ReadOnlySpan<sbyte> levels, int[] order, int expectedParagraphLevel, int[] expectedLevels, int[] expectedOrder, bool skipRemoved)
    {
        if (expectedParagraphLevel >= 0 && paragraphLevel != expectedParagraphLevel)
        {
            return $"paragraph level {paragraphLevel}, expected {expectedParagraphLevel}";
        }

        for (var i = 0; i < expectedLevels.Length; i++)
        {
            if (skipRemoved && expectedLevels[i] < 0)
            {
                continue;
            }

            if (levels[i] != expectedLevels[i])
            {
                return $"levels [{ShowLevels(levels)}], expected [{ShowLevels(expectedLevels)}]";
            }
        }

        if (!order.AsSpan().SequenceEqual(expectedOrder))
        {
            return $"order [{string.Join(' ', order)}], expected [{string.Join(' ', expectedOrder)}]";
        }

        return null;
    }

    private static string ShowLevels(ReadOnlySpan<sbyte> levels)
    {
        var parts = new string[levels.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = levels[i] < 0 ? "x" : levels[i].ToString(CultureInfo.InvariantCulture);
        }

        return string.Join(' ', parts);
    }

    private static string ShowLevels(int[] levels) => string.Join(' ', levels.Select(level => level < 0 ? "x" : level.ToString(CultureInfo.InvariantCulture)));

    // ---- parsing ---------------------------------------------------------------------------------------------------

    // "x" (a character that rule X9 removes) is -1.
    private static int[] ParseLevels(string text) =>
        text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => token == "x" ? -1 : int.Parse(token, NumberStyles.None, CultureInfo.InvariantCulture))
            .ToArray();

    private static int[] ParseIndexes(string text) =>
        text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => int.Parse(token, NumberStyles.None, CultureInfo.InvariantCulture))
            .ToArray();

    private sealed record CharacterTestLine(int[] CodePoints, TextDirection Direction, int ParagraphLevel, int[] Levels, int[] Order);

    // code points; paragraph direction (0 left to right, 1 right to left, 2 auto); paragraph level; levels; order
    private static CharacterTestLine ParseCharacterTestLine(string line, int lineNumber)
    {
        var fields = line.Split(';');
        if (fields.Length != 5)
        {
            throw new InvalidDataException($"BidiCharacterTest.txt line {lineNumber} has {fields.Length} fields, not 5: {line}");
        }

        var codePoints = fields[0].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => int.Parse(token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))
            .ToArray();
        var direction = fields[1].Trim() switch
        {
            "0" => TextDirection.LeftToRight,
            "1" => TextDirection.RightToLeft,
            "2" => TextDirection.Auto,
            var other => throw new InvalidDataException($"BidiCharacterTest.txt line {lineNumber}: '{other}' is not a paragraph direction."),
        };
        var paragraphLevel = int.Parse(fields[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
        return new CharacterTestLine(codePoints, direction, paragraphLevel, ParseLevels(fields[3]), ParseIndexes(fields[4]));
    }

    // The identity of a paired bracket, as the resolver takes it: +n for an opening bracket and -n for the closing one
    // of the same pair. U+2329 and U+232A are canonically equivalent to U+3008 and U+3009 (UAX #9, BD16), so they are
    // one pair with those.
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
