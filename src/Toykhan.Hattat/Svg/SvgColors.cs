using System.Collections.Frozen;

namespace Toykhan.Hattat.Svg;

/// <summary>The colours of SVG, as CSS writes them.</summary>
internal static class SvgColors
{
    private const string Transparent = "transparent";

    // The named colours of CSS Color Module Level 4, as 0xRRGGBB. "transparent" is not one of them: it has an alpha of its own.
    private static readonly FrozenDictionary<string, int> Named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["aliceblue"] = 0xF0F8FF, ["antiquewhite"] = 0xFAEBD7, ["aqua"] = 0x00FFFF, ["aquamarine"] = 0x7FFFD4, ["azure"] = 0xF0FFFF,
        ["beige"] = 0xF5F5DC, ["bisque"] = 0xFFE4C4, ["black"] = 0x000000, ["blanchedalmond"] = 0xFFEBCD, ["blue"] = 0x0000FF,
        ["blueviolet"] = 0x8A2BE2, ["brown"] = 0xA52A2A, ["burlywood"] = 0xDEB887, ["cadetblue"] = 0x5F9EA0, ["chartreuse"] = 0x7FFF00,
        ["chocolate"] = 0xD2691E, ["coral"] = 0xFF7F50, ["cornflowerblue"] = 0x6495ED, ["cornsilk"] = 0xFFF8DC, ["crimson"] = 0xDC143C,
        ["cyan"] = 0x00FFFF, ["darkblue"] = 0x00008B, ["darkcyan"] = 0x008B8B, ["darkgoldenrod"] = 0xB8860B, ["darkgray"] = 0xA9A9A9,
        ["darkgreen"] = 0x006400, ["darkgrey"] = 0xA9A9A9, ["darkkhaki"] = 0xBDB76B, ["darkmagenta"] = 0x8B008B, ["darkolivegreen"] = 0x556B2F,
        ["darkorange"] = 0xFF8C00, ["darkorchid"] = 0x9932CC, ["darkred"] = 0x8B0000, ["darksalmon"] = 0xE9967A, ["darkseagreen"] = 0x8FBC8F,
        ["darkslateblue"] = 0x483D8B, ["darkslategray"] = 0x2F4F4F, ["darkslategrey"] = 0x2F4F4F, ["darkturquoise"] = 0x00CED1,
        ["darkviolet"] = 0x9400D3, ["deeppink"] = 0xFF1493, ["deepskyblue"] = 0x00BFFF, ["dimgray"] = 0x696969, ["dimgrey"] = 0x696969,
        ["dodgerblue"] = 0x1E90FF, ["firebrick"] = 0xB22222, ["floralwhite"] = 0xFFFAF0, ["forestgreen"] = 0x228B22, ["fuchsia"] = 0xFF00FF,
        ["gainsboro"] = 0xDCDCDC, ["ghostwhite"] = 0xF8F8FF, ["gold"] = 0xFFD700, ["goldenrod"] = 0xDAA520, ["gray"] = 0x808080, ["green"] = 0x008000,
        ["greenyellow"] = 0xADFF2F, ["grey"] = 0x808080, ["honeydew"] = 0xF0FFF0, ["hotpink"] = 0xFF69B4, ["indianred"] = 0xCD5C5C,
        ["indigo"] = 0x4B0082, ["ivory"] = 0xFFFFF0, ["khaki"] = 0xF0E68C, ["lavender"] = 0xE6E6FA, ["lavenderblush"] = 0xFFF0F5,
        ["lawngreen"] = 0x7CFC00, ["lemonchiffon"] = 0xFFFACD, ["lightblue"] = 0xADD8E6, ["lightcoral"] = 0xF08080, ["lightcyan"] = 0xE0FFFF,
        ["lightgoldenrodyellow"] = 0xFAFAD2, ["lightgray"] = 0xD3D3D3, ["lightgreen"] = 0x90EE90, ["lightgrey"] = 0xD3D3D3, ["lightpink"] = 0xFFB6C1,
        ["lightsalmon"] = 0xFFA07A, ["lightseagreen"] = 0x20B2AA, ["lightskyblue"] = 0x87CEFA, ["lightslategray"] = 0x778899,
        ["lightslategrey"] = 0x778899, ["lightsteelblue"] = 0xB0C4DE, ["lightyellow"] = 0xFFFFE0, ["lime"] = 0x00FF00, ["limegreen"] = 0x32CD32,
        ["linen"] = 0xFAF0E6, ["magenta"] = 0xFF00FF, ["maroon"] = 0x800000, ["mediumaquamarine"] = 0x66CDAA, ["mediumblue"] = 0x0000CD,
        ["mediumorchid"] = 0xBA55D3, ["mediumpurple"] = 0x9370DB, ["mediumseagreen"] = 0x3CB371, ["mediumslateblue"] = 0x7B68EE,
        ["mediumspringgreen"] = 0x00FA9A, ["mediumturquoise"] = 0x48D1CC, ["mediumvioletred"] = 0xC71585, ["midnightblue"] = 0x191970,
        ["mintcream"] = 0xF5FFFA, ["mistyrose"] = 0xFFE4E1, ["moccasin"] = 0xFFE4B5, ["navajowhite"] = 0xFFDEAD, ["navy"] = 0x000080,
        ["oldlace"] = 0xFDF5E6, ["olive"] = 0x808000, ["olivedrab"] = 0x6B8E23, ["orange"] = 0xFFA500, ["orangered"] = 0xFF4500,
        ["orchid"] = 0xDA70D6, ["palegoldenrod"] = 0xEEE8AA, ["palegreen"] = 0x98FB98, ["paleturquoise"] = 0xAFEEEE, ["palevioletred"] = 0xDB7093,
        ["papayawhip"] = 0xFFEFD5, ["peachpuff"] = 0xFFDAB9, ["peru"] = 0xCD853F, ["pink"] = 0xFFC0CB, ["plum"] = 0xDDA0DD, ["powderblue"] = 0xB0E0E6,
        ["purple"] = 0x800080, ["rebeccapurple"] = 0x663399, ["red"] = 0xFF0000, ["rosybrown"] = 0xBC8F8F, ["royalblue"] = 0x4169E1,
        ["saddlebrown"] = 0x8B4513, ["salmon"] = 0xFA8072, ["sandybrown"] = 0xF4A460, ["seagreen"] = 0x2E8B57, ["seashell"] = 0xFFF5EE,
        ["sienna"] = 0xA0522D, ["silver"] = 0xC0C0C0, ["skyblue"] = 0x87CEEB, ["slateblue"] = 0x6A5ACD, ["slategray"] = 0x708090,
        ["slategrey"] = 0x708090, ["snow"] = 0xFFFAFA, ["springgreen"] = 0x00FF7F, ["steelblue"] = 0x4682B4, ["tan"] = 0xD2B48C, ["teal"] = 0x008080,
        ["thistle"] = 0xD8BFD8, ["tomato"] = 0xFF6347, ["turquoise"] = 0x40E0D0, ["violet"] = 0xEE82EE, ["wheat"] = 0xF5DEB3, ["white"] = 0xFFFFFF,
        ["whitesmoke"] = 0xF5F5F5, ["yellow"] = 0xFFFF00, ["yellowgreen"] = 0x9ACD32,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every word that <see cref="TryParse"/> takes for a colour of its own.</summary>
    public static IEnumerable<string> Names => Named.Keys.Append(Transparent);

    /// <summary>Whether the text is <c>none</c>, the paint that draws nothing. It is not a colour, and <see cref="TryParse"/> refuses it.</summary>
    public static bool IsNone(string text) => Trimmed(text).Equals("none", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a colour: a name, <c>transparent</c>, <c>currentColor</c> (black: a drawing has no text whose colour it could take), <c>#rgb</c>,
    /// <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, or <c>rgb()</c> and <c>rgba()</c> with numbers or percentages, separated by commas or by
    /// white space (then with the alpha after a slash). Case does not count, and white space around the colour is passed over. A channel outside of
    /// its range is held to it.
    /// </summary>
    public static bool TryParse(string text, out Color color)
    {
        color = default;
        var value = Trimmed(text);
        if (value.Length == 0)
        {
            return false;
        }

        if (value[0] == '#')
        {
            return TryHexadecimal(value[1..], out color);
        }

        if (value.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase))
        {
            return TryFunction(value[4..], out color);
        }

        if (value.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase))
        {
            return TryFunction(value[5..], out color);
        }

        var name = value.ToString();
        if (Named.TryGetValue(name, out var rgb))
        {
            color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        if (name.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.Black;
            return true;
        }

        return name.Equals(Transparent, StringComparison.OrdinalIgnoreCase);
    }

    private static ReadOnlySpan<char> Trimmed(string text) => text.AsSpan().Trim(" \t\n\f\r");

    private static bool TryHexadecimal(ReadOnlySpan<char> digits, out Color color)
    {
        color = default;
        if (digits.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        // In the short forms each digit stands for two.
        var width = digits.Length <= 4 ? 1 : 2;
        Span<int> channels = [0, 0, 0, 255];
        for (var i = 0; i < digits.Length; i++)
        {
            var digit = digits[i];
            if (!char.IsAsciiHexDigit(digit))
            {
                return false;
            }

            var number = char.IsAsciiDigit(digit) ? digit - '0' : (digit | 0x20) - 'a' + 10;
            var channel = i / width;
            channels[channel] = width == 1 ? number * 17 : i % 2 == 0 ? number * 16 : channels[channel] + number;
        }

        color = Color.FromRgb((byte)channels[0], (byte)channels[1], (byte)channels[2], (byte)channels[3]);
        return true;
    }

    // What follows the opening parenthesis: three channels and an alpha that may be left out, and the closing parenthesis.
    private static bool TryFunction(ReadOnlySpan<char> arguments, out Color color)
    {
        color = default;
        var scanner = new SvgScanner(arguments);
        Span<byte> channels = [0, 0, 0, 255];
        var commas = false;
        for (var i = 0; i < 4; i++)
        {
            var spaced = scanner.SkipSpace();
            if (i > 0)
            {
                if (scanner.Current == ')' && i == 3)
                {
                    break;
                }

                // The separator after the first channel tells which of the two forms this is.
                var comma = scanner.TrySkip(',');
                commas = i == 1 ? comma : commas;
                var separated = commas ? comma : !comma && (i < 3 ? spaced : scanner.TrySkip('/'));
                if (!separated)
                {
                    return false;
                }

                scanner.SkipSpace();
            }

            if (!scanner.TryNumber(out var number))
            {
                return false;
            }

            var percent = scanner.TrySkip('%');

            // A channel is a number of 0 to 255, an alpha one of 0 to 1; either may be a percentage of its range.
            var scaled = percent ? number * 255 / 100 : i < 3 ? number : number * 255;
            channels[i] = (byte)Math.Round(Math.Clamp(scaled, 0, 255), MidpointRounding.AwayFromZero);
        }

        scanner.SkipSpace();
        if (!scanner.TrySkip(')') || !scanner.AtEnd)
        {
            return false;
        }

        color = Color.FromRgb(channels[0], channels[1], channels[2], channels[3]);
        return true;
    }
}
