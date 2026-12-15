using System.Buffers;
using System.Globalization;
using System.Text;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Assertions on text that compare it by the UTF-16 code units of the strings, as a test of what a library writes has to: a character that is not
/// drawn (a control character, the zero width space, the soft hyphen, a mark of direction) is a difference like any other.
/// </summary>
/// <remarks>
/// xUnit (2.9.3) has assertions that do not. Which overload of <c>Assert.Equal</c> a call gets depends on the static types of its arguments, and some
/// compare strings through <see cref="IComparable"/>, that is, by the current culture, which counts U+0000, a control character, a character of the
/// format category and the combining accent of a decomposed letter for nothing: two collections that differ in them are equal (an <c>IEnumerable</c> of
/// strings against another collection, a collection expression against an array, and an <c>object</c> are such calls). <c>Contains</c>,
/// <c>StartsWith</c> and <c>EndsWith</c> on two strings (or two spans, or two blocks of memory, of characters) do the same unless they are given a
/// <see cref="StringComparison"/>, and <c>DoesNotContain</c> takes a text for one that does not have the string where a combining accent follows it. A test of what a library
/// writes does not depend on that choice: it uses this class for every comparison of collections of strings, and <see cref="StringComparison.Ordinal"/>
/// for the others. <c>AssertOverloadsTests</c> fails for a test that does not.
/// </remarks>
internal static class OrdinalAssert
{
    // How much of a collection and of a string a message shows.
    private const int MaxStringsShown = 32;
    private const int MaxCharactersShown = 400;

    /// <summary>
    /// Verifies that two collections of strings are equal: the same number of strings, and each string equal to the one at its place, by its UTF-16 code
    /// units. Two null collections are equal; a null and an empty collection are not, and nor are a null and an empty string.
    /// </summary>
    /// <param name="expected">The collection that is expected.</param>
    /// <param name="actual">The collection that a test got.</param>
    public static void Equal(IEnumerable<string?>? expected, IEnumerable<string?>? actual)
    {
        if (expected is null || actual is null)
        {
            if (expected is not null || actual is not null)
            {
                throw new XunitException($"OrdinalAssert.Equal() Failure: {(expected is null ? "the expected collection is null" : "the collection is null")}.{Environment.NewLine}Expected: {Show(expected)}{Environment.NewLine}Actual:   {Show(actual)}");
            }

            return;
        }

        var expectedStrings = expected.ToList();
        var actualStrings = actual.ToList();
        var common = Math.Min(expectedStrings.Count, actualStrings.Count);
        var firstDifference = -1;
        for (var i = 0; i < common; i++)
        {
            if (!string.Equals(expectedStrings[i], actualStrings[i], StringComparison.Ordinal))
            {
                firstDifference = i;
                break;
            }
        }

        if (firstDifference < 0 && expectedStrings.Count == actualStrings.Count)
        {
            return;
        }

        var reason = new StringBuilder("OrdinalAssert.Equal() Failure:");
        if (expectedStrings.Count != actualStrings.Count)
        {
            reason.Append($" the collections have different numbers of strings: expected {expectedStrings.Count}, actual {actualStrings.Count}.");
        }

        if (firstDifference >= 0)
        {
            reason.Append($" The strings at index {firstDifference} differ: {Difference(expectedStrings[firstDifference], actualStrings[firstDifference])}.");
        }

        reason.AppendLine().AppendLine($"Expected: {Show(expectedStrings)}").Append($"Actual:   {Show(actualStrings)}");
        throw new XunitException(reason.ToString());
    }

    // Where two strings first differ, as code points: "expected U+0062 'b', actual U+0001 (at UTF-16 index 1 of the strings)".
    private static string Difference(string? expected, string? actual)
    {
        if (expected is null || actual is null)
        {
            return $"expected {(expected is null ? "null" : "a string")}, actual {(actual is null ? "null" : "a string")}";
        }

        var index = 0;
        while (index < expected.Length && index < actual.Length && expected[index] == actual[index])
        {
            index++;
        }

        // A difference in the second half of a pair of surrogates is a difference of the character, which starts at the first half.
        if (index > 0 && (IsSecondHalf(expected, index) || IsSecondHalf(actual, index)))
        {
            index--;
        }

        return $"expected {CodePointAt(expected, index)}, actual {CodePointAt(actual, index)} (at UTF-16 index {index} of the strings)";
    }

    private static bool IsSecondHalf(string text, int index) => index < text.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]);

    private static string CodePointAt(string text, int index)
    {
        if (index >= text.Length)
        {
            return "the end of the string";
        }

        var codePoint = Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out _) == OperationStatus.Done ? rune.Value : text[index];
        var shown = codePoint is >= 0x20 and <= 0x7E ? $" '{(char)codePoint}'" : string.Empty;
        return $"U+{codePoint:X4}{shown}";
    }

    private static string Show(IEnumerable<string?>? strings)
    {
        if (strings is null)
        {
            return "null";
        }

        var list = strings.ToList();
        var shown = string.Join(", ", list.Take(MaxStringsShown).Select(Show));
        return list.Count > MaxStringsShown ? $"[{shown}, ... ({list.Count - MaxStringsShown} more)]" : $"[{shown}]";
    }

    // A string between quotes, with the quote, the backslash and every character that the eye cannot tell written out: the letters, digits,
    // punctuation and symbols of every script stay as they are, so that a difference in text is easy to read; the rest (controls, format characters,
    // marks that combine, separators other than the space, surrogates that have no pair) are written as code points.
    private static string Show(string? text)
    {
        if (text is null)
        {
            return "null";
        }

        var shown = new StringBuilder("\"");
        var length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (length >= MaxCharactersShown)
            {
                shown.Append("...");
                break;
            }

            length += rune.Utf16SequenceLength;
            switch (rune.Value)
            {
                case '"':
                    shown.Append("\\\"");
                    break;
                case '\\':
                    shown.Append("\\\\");
                    break;
                case '\n':
                    shown.Append("\\n");
                    break;
                case '\r':
                    shown.Append("\\r");
                    break;
                case '\t':
                    shown.Append("\\t");
                    break;
                default:
                    if (IsShownAsItIs(rune))
                    {
                        shown.Append(rune.ToString());
                    }
                    else if (rune.Value <= 0xFFFF)
                    {
                        shown.Append($"\\u{rune.Value:X4}");
                    }
                    else
                    {
                        shown.Append($"\\U{rune.Value:X8}");
                    }

                    break;
            }
        }

        return shown.Append('"').ToString();
    }

    private static bool IsShownAsItIs(Rune rune) =>
        rune.Value == ' ' || Rune.GetUnicodeCategory(rune) is
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
            or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation
            or UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol;
}
