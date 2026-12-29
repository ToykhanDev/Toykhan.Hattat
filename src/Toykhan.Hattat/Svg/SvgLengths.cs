namespace Toykhan.Hattat.Svg;

/// <summary>The lengths of SVG in the units of a drawing, which are CSS pixels: a number, alone or with a unit.</summary>
internal static class SvgLengths
{
    /// <summary>
    /// Reads a length: a number, alone or followed at once by <c>px</c>, <c>pt</c>, <c>pc</c>, <c>mm</c>, <c>cm</c>, <c>in</c> or <c>%</c> (a part of
    /// <paramref name="percentOf"/>), with white space around it. False when it is not one; <paramref name="unit"/> is then the unit if the only
    /// trouble is that it is one that is not known, and null otherwise. A result that is not finite is not a length. No culture has a say in it.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> text, double percentOf, out double value, out string? unit)
    {
        unit = null;
        var scanner = new SvgScanner(text);
        scanner.SkipSpace();
        if (!scanner.TryNumber(out value))
        {
            return false;
        }

        var rest = scanner.Rest.TrimEnd(" \t\n\f\r");
        double factor;
        if (rest.IsEmpty || rest.Equals("px", StringComparison.OrdinalIgnoreCase))
        {
            factor = 1;
        }
        else if (rest is "%")
        {
            factor = percentOf / 100;
        }
        else if (rest.Equals("pt", StringComparison.OrdinalIgnoreCase))
        {
            factor = 96.0 / 72;
        }
        else if (rest.Equals("pc", StringComparison.OrdinalIgnoreCase))
        {
            factor = 16;
        }
        else if (rest.Equals("mm", StringComparison.OrdinalIgnoreCase))
        {
            factor = 96 / 25.4;
        }
        else if (rest.Equals("cm", StringComparison.OrdinalIgnoreCase))
        {
            factor = 96 / 2.54;
        }
        else if (rest.Equals("in", StringComparison.OrdinalIgnoreCase))
        {
            factor = 96;
        }
        else
        {
            unit = IsWord(rest) ? rest.ToString() : null;
            return false;
        }

        value *= factor;
        return double.IsFinite(value);
    }

    private static bool IsWord(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }
}
