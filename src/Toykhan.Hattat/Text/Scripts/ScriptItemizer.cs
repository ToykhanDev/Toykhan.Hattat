using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Scripts;

/// <summary>
/// A run of text in one script: <paramref name="Length"/> UTF-16 code units from <paramref name="Start"/>.
/// </summary>
/// <param name="Start">The index of the first code unit of the run.</param>
/// <param name="Length">The number of code units of the run; always positive.</param>
/// <param name="Script">The script of the run, the one a shaper is told to use.</param>
internal readonly record struct ScriptRun(int Start, int Length, UnicodeScript Script);

/// <summary>
/// Divides a text into runs of one script each (UAX #24, with the Script_Extensions property and the pairing of brackets
/// that the report recommends in section 5.1). The class has no state and can be used from several threads.
/// </summary>
internal static class ScriptItemizer
{
    // The number of opening brackets that are remembered at one time, as in rule BD16 of UAX #9.
    private const int BracketStackSize = 32;

    // The canonical equivalent of the opening bracket U+2329 (U+232A for the closing one is U+3009).
    private const int LeftAngleBracket = 0x2329;
    private const int CjkLeftAngleBracket = 0x3008;

    /// <summary>
    /// Divides the text into consecutive runs without a gap, and puts them in <paramref name="runs"/>, which is cleared
    /// first (an empty text gives no run). The script of no run is <see cref="UnicodeScript.Common"/> or
    /// <see cref="UnicodeScript.Inherited"/>, with one exception: a text that has no character of a script of its own is
    /// one run of <see cref="UnicodeScript.Common"/>.
    /// </summary>
    /// <remarks>
    /// The rules, in the order in which they are tried for each character (a surrogate pair is one character; an unpaired
    /// surrogate is Common):
    /// <list type="number">
    /// <item><description>A closing bracket whose opening bracket was seen takes the script of the run that the opening bracket was in
    /// (the bracket stack holds 32 opening brackets; when an opening bracket does not fit, brackets are no longer paired
    /// in the rest of the text). U+2329 and U+232A pair with U+3009 and U+3008, which are canonically equivalent.</description></item>
    /// <item><description>A character whose Script_Extensions include the script of the current run stays in that run.</description></item>
    /// <item><description>A Common or Inherited character joins the current run; those at the start of the text join the first run
    /// that has a script of its own.</description></item>
    /// <item><description>Any other character starts a new run of its script. Hiragana, Katakana and Han are scripts of their
    /// own, so Japanese text is made of several runs.</description></item>
    /// </list>
    /// A character whose script is <see cref="UnicodeScript.Unknown"/> (an unassigned or private use character) is of a script
    /// of its own, which is not weak.
    /// </remarks>
    /// <param name="text">The UTF-16 text.</param>
    /// <param name="runs">The list that receives the runs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> is <see langword="null"/>.</exception>
    public static void Itemize(ReadOnlySpan<char> text, List<ScriptRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        runs.Clear();

        Span<int> openId = stackalloc int[BracketStackSize];
        Span<int> openRun = stackalloc int[BracketStackSize];
        var depth = 0;
        var bracketsOff = false;

        // False until the first character that has a script of its own: the characters before it belong to the first run.
        var hasRun = false;

        var index = 0;
        while (index < text.Length)
        {
            var start = index;
            var codePoint = ReadCodePoint(text, ref index);
            var script = ScriptOf(codePoint);

            // The script that the character gets: that of the opening bracket it closes, or the current run's, or its own.
            // A weak character at the start of the text, before any run, waits for the first strong one.
            UnicodeScript? target = null;

            if (!bracketsOff && script == UnicodeScript.Common)
            {
                var id = BracketId(codePoint);
                if (id > 0)
                {
                    if (depth == BracketStackSize)
                    {
                        bracketsOff = true;
                    }
                    else
                    {
                        // The run that will hold the bracket: the current one, or the first one if there is none yet.
                        openId[depth] = id;
                        openRun[depth] = Math.Max(runs.Count - 1, 0);
                        depth++;
                    }
                }
                else if (id < 0)
                {
                    for (var i = depth - 1; i >= 0; i--)
                    {
                        if (openId[i] == -id)
                        {
                            // Before the first run nothing has a script yet; the closing bracket waits like the rest.
                            target = hasRun ? runs[openRun[i]].Script : null;
                            depth = i;
                            break;
                        }
                    }
                }
            }

            if (target is null)
            {
                if (hasRun)
                {
                    var current = runs[^1].Script;
                    target = IsWeak(script) || script == current || Extends(codePoint, current) ? current : script;
                }
                else if (IsWeak(script))
                {
                    continue;
                }
                else
                {
                    target = script;
                }
            }

            if (!hasRun)
            {
                runs.Add(new ScriptRun(0, index, target.Value));
                hasRun = true;
            }
            else
            {
                var last = runs[^1];
                if (last.Script == target.Value)
                {
                    runs[^1] = last with { Length = index - last.Start };
                }
                else
                {
                    runs.Add(new ScriptRun(start, index - start, target.Value));
                }
            }
        }

        if (!hasRun && text.Length > 0)
        {
            runs.Add(new ScriptRun(0, text.Length, UnicodeScript.Common));
        }
    }

    private static bool IsWeak(UnicodeScript script) => script is UnicodeScript.Common or UnicodeScript.Inherited;

    // The script of the character; an unpaired surrogate is Common (the property tables say Unknown for it).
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

    // +n for an opening bracket and -n for the closing one of the same pair, 0 for any other character; n is the opening
    // bracket after the canonical equivalence of U+2329 to U+3008 (the same identity as BidiParagraph uses).
    private static int BracketId(int codePoint)
    {
        var type = UnicodeProperties.GetBracketType(codePoint, out var paired);
        if (type == BracketType.None)
        {
            return 0;
        }

        var opening = type == BracketType.Open ? codePoint : paired;
        var id = opening == LeftAngleBracket ? CjkLeftAngleBracket : opening;
        return type == BracketType.Open ? id : -id;
    }

    // Reads the character at the index and moves the index past it: a surrogate pair is one character, an unpaired
    // surrogate is a character by itself (its code point is the value of the code unit).
    private static int ReadCodePoint(ReadOnlySpan<char> text, ref int index)
    {
        var first = text[index++];
        if (char.IsHighSurrogate(first) && index < text.Length && char.IsLowSurrogate(text[index]))
        {
            return char.ConvertToUtf32(first, text[index++]);
        }

        return first;
    }
}
