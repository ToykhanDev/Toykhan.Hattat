using System.Globalization;

namespace Toykhan.Hattat.Svg;

/// <summary>
/// A place in a text of the little languages of SVG: path data, lists of transforms and colours. It reads their numbers and separators, one after the
/// other and without going back, so that reading a text takes time in step with its length.
/// </summary>
internal ref struct SvgScanner(ReadOnlySpan<char> text)
{
    private readonly ReadOnlySpan<char> _text = text;
    private int _at;

    public readonly bool AtEnd => _at >= _text.Length;

    /// <summary>The character at the place; U+0000 at the end.</summary>
    public readonly char Current => At(_at);

    /// <summary>What has not been read.</summary>
    public readonly ReadOnlySpan<char> Rest => _text[_at..];

    public void Advance() => _at++;

    /// <summary>The white space of SVG: space, tab, line feed, form feed and carriage return.</summary>
    public static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';

    /// <summary>Passes over white space; true when there was some.</summary>
    public bool SkipSpace()
    {
        var from = _at;
        while (!AtEnd && IsSpace(_text[_at]))
        {
            _at++;
        }

        return _at > from;
    }

    public bool TrySkip(char c)
    {
        if (AtEnd || _text[_at] != c)
        {
            return false;
        }

        _at++;
        return true;
    }

    /// <summary>Passes over what may stand between two numbers: white space with at most one comma in it.</summary>
    public void SkipSeparator()
    {
        SkipSpace();
        if (TrySkip(','))
        {
            SkipSpace();
        }
    }

    /// <summary>
    /// Reads a number of SVG: a sign, digits with a decimal point before, among or after them, and an exponent, each but the digits optional. An "e"
    /// that no digits follow is not part of the number. A number that is too large to be finite is not one; "Infinity" and "NaN" are not written
    /// with digits and so are not read at all. No culture has a say in it. The place moves only when a number is read.
    /// </summary>
    public bool TryNumber(out double value)
    {
        value = 0;
        var end = _at;
        if (At(end) is '+' or '-')
        {
            end++;
        }

        var digits = SkipDigits(ref end);
        if (At(end) == '.')
        {
            end++;
            digits += SkipDigits(ref end);
        }

        if (digits == 0)
        {
            return false;
        }

        if (At(end) is 'e' or 'E')
        {
            var exponent = end + 1;
            if (At(exponent) is '+' or '-')
            {
                exponent++;
            }

            if (SkipDigits(ref exponent) > 0)
            {
                end = exponent;
            }
        }

        if (!double.TryParse(_text[_at..end], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            return false;
        }

        _at = end;
        return true;
    }

    private readonly char At(int index) => index < _text.Length ? _text[index] : '\0';

    private readonly int SkipDigits(ref int index)
    {
        var from = index;
        while (char.IsAsciiDigit(At(index)))
        {
            index++;
        }

        return index - from;
    }
}
