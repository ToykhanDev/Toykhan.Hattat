using System.Buffers;
using System.Text;

namespace Toykhan.Hattat.Documents;

/// <summary>
/// Checks the address of a link and writes it in ASCII (see <see cref="LinkArea.Uri"/>). Nothing here reads a culture or the Unicode data of
/// the system, so an address has the same ASCII form on every system: the <c>IdnMapping</c> of .NET is not used, as what it gives for some names
/// depends on whether the process has ICU, and a different name is a link to a different server.
/// </summary>
internal static class LinkAddress
{
    private const int LongestAddress = 8000;
    private const int LongestLabel = 63;
    private const int LongestName = 253;

    /// <summary>The address in ASCII.</summary>
    /// <param name="uri">The address.</param>
    /// <param name="parameterName">The name that an exception gives for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is null.</exception>
    /// <exception cref="ArgumentException">The address is not accepted. The message says why and has nothing of the address.</exception>
    public static string ToAscii(string uri, string parameterName = "uri")
    {
        ArgumentNullException.ThrowIfNull(uri, parameterName);

        // The ASCII form is never shorter than the address, so this also bounds the work that is done on it.
        if (uri.Length > LongestAddress)
        {
            throw TooLong(parameterName);
        }

        CheckCharacters(uri, parameterName);

        var colon = uri.IndexOf(':', StringComparison.Ordinal);
        var scheme = colon < 0 ? default : uri.AsSpan(0, colon);
        var web = IsScheme(scheme, "http") || IsScheme(scheme, "https");
        if (!web && !IsScheme(scheme, "mailto") && !IsScheme(scheme, "tel"))
        {
            throw Refused("only http, https, mailto and tel addresses are allowed, with the scheme in front", parameterName);
        }

        var ascii = web ? WebAddress(uri, colon, parameterName) : OtherAddress(uri, colon, parameterName);
        return ascii.Length > LongestAddress ? throw TooLong(parameterName) : ascii;
    }

    // Schemes are ASCII: a letter outside ASCII is never taken for one of their letters.
    private static bool IsScheme(ReadOnlySpan<char> scheme, string name) => scheme.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static string OtherAddress(string uri, int colon, string parameterName) => colon == uri.Length - 1
        ? throw Refused("there is nothing after the scheme", parameterName)
        : Escape(uri);

    // The server name is after "//" and before the first of / ? #, after the last @ (what comes before it names the user) and before the colon of a
    // number. After that colon come ASCII digits or nothing: how many and how large is left to what follows the link.
    private static string WebAddress(string uri, int colon, string parameterName)
    {
        if (!uri.AsSpan(colon + 1).StartsWith("//", StringComparison.Ordinal))
        {
            throw Refused("an http or https address has // after the scheme", parameterName);
        }

        var start = colon + 3;
        var end = uri.AsSpan(start).IndexOfAny('/', '?', '#');
        end = end < 0 ? uri.Length : start + end;

        var at = uri.AsSpan(start, end - start).LastIndexOf('@');
        var hostStart = start + at + 1;
        var server = uri.AsSpan(hostStart, end - hostStart);

        string host;
        int hostLength;
        if (server.StartsWith("[", StringComparison.Ordinal))
        {
            // An address of IP version 6 is written as it is.
            var close = server.IndexOf(']');
            if (close < 0 || (close + 1 < server.Length && server[close + 1] != ':'))
            {
                throw Refused("a bracket of a server address is closed, and only a colon follows it", parameterName);
            }

            if (close == 1)
            {
                throw NoHost(parameterName);
            }

            hostLength = close + 1;
            host = server[..hostLength].ToString();
            if (!Ascii.IsValid(host))
            {
                throw NotAccepted("an address in brackets has a character outside ASCII", parameterName);
            }
        }
        else
        {
            var numberAt = server.IndexOf(':');
            hostLength = numberAt < 0 ? server.Length : numberAt;
            host = HostToAscii(server[..hostLength].ToString(), parameterName);
        }

        CheckNumber(server[hostLength..], parameterName);
        return Escape(uri[..hostStart]) + host + Escape(uri[(hostStart + hostLength)..]);
    }

    // What follows the server name: nothing, or a colon with ASCII digits after it (or nothing).
    private static void CheckNumber(ReadOnlySpan<char> rest, string parameterName)
    {
        if (rest.Length > 1 && rest[1..].ContainsAnyExceptInRange('0', '9'))
        {
            throw Refused("the number after the server name is made of the digits 0 to 9 only", parameterName);
        }
    }

    private static string HostToAscii(string host, string parameterName)
    {
        if (host.Length == 0)
        {
            throw NoHost(parameterName);
        }

        var labels = host.Split('.');

        // One dot at the end stands for the root and is not a part of the name.
        var count = labels.Length > 1 && labels[^1].Length == 0 ? labels.Length - 1 : labels.Length;
        var length = count - 1;
        for (var i = 0; i < count; i++)
        {
            var label = labels[i];
            if (label.Length == 0)
            {
                throw Refused("the server name has an empty part", parameterName);
            }

            // The ASCII form of a part is never shorter than the part, so a long one is refused before it is encoded.
            if (label.Length <= LongestLabel && !Ascii.IsValid(label))
            {
                labels[i] = label = Encode(label, parameterName);
            }

            if (label.Length > LongestLabel)
            {
                throw Refused("a part of the server name has more than 63 characters in its ASCII form", parameterName);
            }

            length += label.Length;
        }

        return length > LongestName
            ? throw Refused("the server name has more than 253 characters in its ASCII form", parameterName)
            : string.Join('.', labels);
    }

    // A part of a server name that has a character outside ASCII, as "xn--" and its punycode. Its ASCII capitals are made small, as the systems
    // that read names do; nothing else is mapped.
    private static string Encode(string label, string parameterName)
    {
        if (label.StartsWith("xn--", StringComparison.OrdinalIgnoreCase))
        {
            throw NotAccepted("a part of its server name begins with xn-- and has a character outside ASCII", parameterName);
        }

        var characters = label.ToCharArray();
        for (var i = 0; i < characters.Length; i++)
        {
            var c = characters[i];
            if (char.IsAsciiLetterUpper(c))
            {
                characters[i] = (char)(c | 0x20);
            }
            else if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' || IsNameLetter(c)))
            {
                throw NotInTheList(parameterName);
            }
        }

        return "xn--" + Punycode(characters);
    }

    // The characters outside ASCII that a server name may have: letters that are small (or have no case), in their composed form, and that every
    // system keeps as they are when it reads a name. A character that is not here is refused, not guessed: the list has not every letter of the
    // alphabets that it takes letters of. Marks that combine are left out, and with them the scripts that need them (Devanagari, Thai and others).
    private static bool IsNameLetter(char c) => (int)c switch
    {
        // Latin: the small letters of Latin-1 and of Latin Extended-A, and s and t with a comma below, the schwa, o and u with a horn, and the
        // small letters with marks of Latin Extended Additional.
        >= 0x00DF and <= 0x00FF => c != (char)0x00F7,
        >= 0x0101 and <= 0x0131 => (c & 1) == 1 && c != (char)0x0133,
        0x0135 or 0x0137 or 0x0138 or 0x013A or 0x013C or 0x013E or 0x0142 or 0x0144 or 0x0146 or 0x0148 => true,
        >= 0x014B and <= 0x0177 => (c & 1) == 1,
        0x017A or 0x017C or 0x017E => true,
        0x01A1 or 0x01B0 or 0x0219 or 0x021B or 0x0259 => true,
        (>= 0x1E01 and <= 0x1E95) or (>= 0x1EA1 and <= 0x1EFF) => (c & 1) == 1,

        // Greek and Cyrillic.
        0x0390 or (>= 0x03AC and <= 0x03CE) => true,
        >= 0x0430 and <= 0x045F => true,
        (>= 0x0461 and <= 0x0481) or (>= 0x048B and <= 0x04BF) or (>= 0x04D1 and <= 0x052F) => (c & 1) == 1,

        // Armenian, Hebrew, Arabic (with the letters and the digits of Persian and Urdu).
        (>= 0x0561 and <= 0x0586) or (>= 0x05D0 and <= 0x05EA) => true,
        (>= 0x0621 and <= 0x063A) or (>= 0x0641 and <= 0x064A) or (>= 0x0660 and <= 0x0669) or (>= 0x06F0 and <= 0x06F9) => true,
        0x0679 or 0x067E or 0x0686 or 0x0688 or 0x0691 or 0x0698 or 0x06A9 or 0x06AF or 0x06BA or 0x06BE => true,
        (>= 0x06C0 and <= 0x06C3) or 0x06CC or 0x06D2 or 0x06D3 => true,

        // Japanese kana, Chinese characters, Korean syllables.
        0x3005 or (>= 0x3041 and <= 0x3096) or (>= 0x30A1 and <= 0x30FA) or 0x30FC => true,
        (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7A3) => true,

        _ => false,
    };

    // Punycode (RFC 3492) of a part of at most 63 characters that are not surrogates: no number here gets near the end of an int.
    private static string Punycode(char[] label)
    {
        const int Base = 36, TMin = 1, TMax = 26, Skew = 38, Damp = 700, InitialBias = 72, InitialN = 128;

        var output = new StringBuilder();
        foreach (var c in label)
        {
            if (char.IsAscii(c))
            {
                output.Append(c);
            }
        }

        var basic = output.Length;
        if (basic > 0)
        {
            output.Append('-');
        }

        var (n, delta, bias, done) = (InitialN, 0, InitialBias, basic);
        while (done < label.Length)
        {
            var next = int.MaxValue;
            foreach (var c in label)
            {
                if (c >= n && c < next)
                {
                    next = c;
                }
            }

            delta += (next - n) * (done + 1);
            n = next;
            foreach (var c in label)
            {
                if (c < n)
                {
                    delta++;
                }
                else if (c == n)
                {
                    var q = delta;
                    for (var k = Base; ; k += Base)
                    {
                        var t = Math.Clamp(k - bias, TMin, TMax);
                        if (q < t)
                        {
                            break;
                        }

                        output.Append(Digit(t + ((q - t) % (Base - t))));
                        q = (q - t) / (Base - t);
                    }

                    output.Append(Digit(q));

                    // The bias of the next number.
                    var scaled = done == basic ? delta / Damp : delta / 2;
                    scaled += scaled / (done + 1);
                    var shift = 0;
                    while (scaled > (Base - TMin) * TMax / 2)
                    {
                        scaled /= Base - TMin;
                        shift += Base;
                    }

                    bias = shift + ((Base - TMin + 1) * scaled / (scaled + Skew));
                    delta = 0;
                    done++;
                }
            }

            delta++;
            n++;
        }

        return output.ToString();

        static char Digit(int value) => (char)(value < 26 ? 'a' + value : '0' + value - 26);
    }

    // No space, control character, delimiter that ends an address where it is quoted, or surrogate without its pair.
    private static void CheckCharacters(string uri, string parameterName)
    {
        var rest = uri.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var length) != OperationStatus.Done)
            {
                throw Refused("it has a surrogate that has no pair", parameterName);
            }

            var c = rest[0];
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                throw Refused("it has a space or a control character", parameterName);
            }

            if (rune.Value is '\\' or '<' or '>' or '"')
            {
                throw Refused("it has one of the characters \\ < > \"", parameterName);
            }

            rest = rest[length..];
        }
    }

    // The characters outside ASCII as the %XX of their UTF-8 bytes; every ASCII character as it is.
    private static string Escape(string text)
    {
        if (Ascii.IsValid(text))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        Span<byte> bytes = stackalloc byte[4];
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.IsAscii)
            {
                result.Append((char)rune.Value);
                continue;
            }

            var count = rune.EncodeToUtf8(bytes);
            for (var i = 0; i < count; i++)
            {
                result.Append('%').Append(Hex(bytes[i] >> 4)).Append(Hex(bytes[i] & 0xF));
            }
        }

        return result.ToString();

        static char Hex(int value) => (char)(value < 10 ? '0' + value : 'A' + value - 10);
    }

    private static ArgumentException Refused(string reason, string parameterName) =>
        new($"The address of a link is not accepted: {reason}.", parameterName);

    private static ArgumentException TooLong(string parameterName) =>
        Refused("it has more than 8000 characters in its ASCII form", parameterName);

    private static ArgumentException NoHost(string parameterName) => Refused("it has no server name", parameterName);

    private static ArgumentException NotInTheList(string parameterName) => NotAccepted(
        "its server name has a character that is not in the list of those that are written in the same way by every system "
            + "(a capital letter outside ASCII is not: write it in lower case)",
        parameterName);

    private static ArgumentException NotAccepted(string reason, string parameterName) =>
        Refused($"{reason}; write the host in its ASCII form (xn--)", parameterName);
}
