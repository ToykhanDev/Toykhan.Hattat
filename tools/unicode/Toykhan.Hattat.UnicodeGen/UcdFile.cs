using System.Globalization;

namespace Toykhan.Hattat.UnicodeGen;

/// <summary>One line of a Unicode data file: a code point or a range of code points and the fields after it.</summary>
internal readonly record struct UcdLine(int Number, int First, int Last, string[] Fields);

/// <summary>
/// A Unicode data file in the common format of the Unicode Character Database: "range ; field ; field # comment",
/// where the range is "XXXX" or "XXXX..YYYY" in four to six hex digits, plus "# @missing: range; value" lines that
/// give the value of the code points the file does not list.
/// </summary>
internal sealed class UcdFile
{
    private const string MissingMarker = "# @missing:";

    private UcdFile(string name, string[] lines, List<UcdLine> missing, List<UcdLine> entries)
    {
        Name = name;
        Lines = lines;
        Missing = missing;
        Entries = entries;
    }

    public string Name { get; }

    /// <summary>All lines of the file, without line terminators.</summary>
    public string[] Lines { get; }

    /// <summary>The "@missing" lines in file order. A later line overrides an earlier one where they overlap.</summary>
    public List<UcdLine> Missing { get; }

    /// <summary>The data lines in file order.</summary>
    public List<UcdLine> Entries { get; }

    public static UcdFile Parse(string name, string text)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].TrimEnd('\r');
        }

        var missing = new List<UcdLine>();
        var entries = new List<UcdLine>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith(MissingMarker, StringComparison.Ordinal))
            {
                missing.Add(ParseLine(name, i + 1, line[MissingMarker.Length..], line));
                continue;
            }

            var comment = line.IndexOf('#');
            var data = (comment >= 0 ? line[..comment] : line).Trim();
            if (data.Length > 0)
            {
                entries.Add(ParseLine(name, i + 1, data, line));
            }
        }

        return new UcdFile(name, lines, missing, entries);
    }

    private static UcdLine ParseLine(string name, int number, string body, string original)
    {
        var parts = body.Split(';');
        var range = parts[0].Trim();
        var separator = range.IndexOf("..", StringComparison.Ordinal);
        var first = ParseCodePoint(separator < 0 ? range : range[..separator]);
        var last = separator < 0 ? first : ParseCodePoint(range[(separator + 2)..]);
        if (first < 0 || last < first || parts.Length < 2)
        {
            throw GenerationException.CannotRun($"{name} line {number}: cannot read '{original.Trim()}'");
        }

        var fields = new string[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            fields[i - 1] = parts[i].Trim();
        }

        return new UcdLine(number, first, last, fields);
    }

    /// <summary>The value of four to six hex digits that is at most 0x10FFFF; -1 for anything else.</summary>
    public static int ParseCodePoint(string text)
    {
        if (text.Length is < 4 or > 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return -1;
        }

        return value <= 0x10FFFF ? value : -1;
    }
}
