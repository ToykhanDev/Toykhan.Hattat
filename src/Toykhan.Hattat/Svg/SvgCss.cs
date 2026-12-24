using System.Text;

namespace Toykhan.Hattat.Svg;

/// <summary>A rule of a style sheet: an at-rule with its name, or the selectors and the declarations of a block.</summary>
internal readonly record struct SvgCssRule(string? AtName, string Prelude, string Body);

/// <summary>
/// The parts of CSS that a drawing needs: comments, rules with their blocks, at-rules, lists and declarations. Strings and brackets are kept whole,
/// and what is not closed ends at the end of the text, as CSS says. Every text is gone through a few times at most, so the time is in step with its
/// length.
/// </summary>
internal static class SvgCss
{
    private const string Spaces = " \t\n\f\r";

    private static readonly char[] Trimmed = Spaces.ToCharArray();

    public static IEnumerable<SvgCssRule> Rules(string sheet)
    {
        var text = WithoutComments(sheet);
        var at = 0;
        while (true)
        {
            at = SkipJunk(text, at);
            if (at >= text.Length)
            {
                yield break;
            }

            var isAtRule = text[at] == '@';
            var end = Next(text, at, isAtRule ? "{;" : "{");
            var prelude = text[at..end].Trim(Trimmed);
            var name = isAtRule ? AtName(prelude) : null;
            if (end == text.Length || text[end] == ';')
            {
                if (name is not null)
                {
                    yield return new SvgCssRule(name, prelude, string.Empty);
                }

                at = end + 1;
                continue;
            }

            var close = Next(text, end + 1, "}");
            yield return new SvgCssRule(name, prelude, text[(end + 1)..close]);
            at = close + 1;
        }
    }

    /// <summary>The parts of a list that is separated by <paramref name="separator"/>, without the white space around them.</summary>
    public static IEnumerable<string> Split(string text, char separator)
    {
        var at = 0;
        var stops = separator.ToString();
        while (at <= text.Length)
        {
            var end = Next(text, at, stops);
            yield return text[at..end].Trim(Trimmed);
            at = end + 1;
        }
    }

    // White space, the comment marks of HTML that old files put around a sheet, and a closing brace that closes nothing.
    private static int SkipJunk(string text, int at)
    {
        while (at < text.Length)
        {
            if (Spaces.Contains(text[at]) || text[at] == '}')
            {
                at++;
            }
            else if (string.CompareOrdinal(text, at, "<!--", 0, 4) == 0)
            {
                at += 4;
            }
            else if (string.CompareOrdinal(text, at, "-->", 0, 3) == 0)
            {
                at += 3;
            }
            else
            {
                break;
            }
        }

        return at;
    }

    private static string AtName(string prelude)
    {
        var length = 1;
        while (length < prelude.Length && (char.IsAsciiLetterOrDigit(prelude[length]) || prelude[length] is '-' or '_'))
        {
            length++;
        }

        return prelude[..length];
    }

    // The place of the next of the stops that is outside every string and bracket, from the given place; the length when there is none.
    private static int Next(string text, int from, string stops)
    {
        var depth = 0;
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '"' or '\'')
            {
                i = EndOfString(text, i);
                continue;
            }

            if (c == '\\')
            {
                i++;
                continue;
            }

            if (depth == 0 && stops.Contains(c))
            {
                return i;
            }

            if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth = Math.Max(depth - 1, 0);
            }
        }

        return text.Length;
    }

    // The place of the quote that ends the string that starts at the given place; the last place of the text when nothing ends it.
    private static int EndOfString(string text, int from)
    {
        var quote = text[from];
        var i = from + 1;
        while (i < text.Length && text[i] != quote)
        {
            i += text[i] == '\\' ? 2 : 1;
        }

        return Math.Min(i, text.Length - 1);
    }

    /// <summary>The text with each comment made a space; a quote or a comment mark in a string is part of the string.</summary>
    public static string WithoutComments(string text)
    {
        if (!text.Contains("/*", StringComparison.Ordinal))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '"' or '\'')
            {
                var end = EndOfString(text, i);
                result.Append(text, i, end - i + 1);
                i = end;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                result.Append(' ');
                i = close < 0 ? text.Length : close + 1;
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }
}
