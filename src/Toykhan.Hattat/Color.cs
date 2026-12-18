namespace Toykhan.Hattat;

/// <summary>An sRGB color with an alpha channel. Each channel is a byte; alpha 255 is opaque and 0 is transparent.</summary>
public readonly struct Color : IEquatable<Color>
{
    private Color(byte red, byte green, byte blue, byte alpha)
    {
        Red = red;
        Green = green;
        Blue = blue;
        Alpha = alpha;
    }

    /// <summary>Opaque black.</summary>
    public static Color Black => new(0, 0, 0, 255);

    /// <summary>Opaque white.</summary>
    public static Color White => new(255, 255, 255, 255);

    /// <summary>Fully transparent black.</summary>
    public static Color Transparent => default;

    /// <summary>The red channel.</summary>
    public byte Red { get; }

    /// <summary>The green channel.</summary>
    public byte Green { get; }

    /// <summary>The blue channel.</summary>
    public byte Blue { get; }

    /// <summary>The alpha channel: 255 is opaque, 0 is transparent.</summary>
    public byte Alpha { get; }

    /// <summary>Creates a color from its channels.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="alpha">The alpha channel; 255 (the default) is opaque.</param>
    public static Color FromRgb(byte red, byte green, byte blue, byte alpha = 255) => new(red, green, blue, alpha);

    /// <summary>
    /// Reads a color from hexadecimal text: "#RGB", "#RRGGBB" or "#RRGGBBAA". The leading "#" is optional and
    /// the digits may be in either case.
    /// </summary>
    /// <param name="hex">The text to read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hex"/> is null.</exception>
    /// <exception cref="FormatException">The text is not one of the three forms.</exception>
    public static Color FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        var digits = hex.AsSpan();
        if (digits.Length > 0 && digits[0] == '#')
        {
            digits = digits[1..];
        }

        switch (digits.Length)
        {
            case 3:
                return new Color(
                    ShortChannel(digits[0], hex),
                    ShortChannel(digits[1], hex),
                    ShortChannel(digits[2], hex),
                    255);
            case 6:
                return new Color(Channel(digits, 0, hex), Channel(digits, 2, hex), Channel(digits, 4, hex), 255);
            case 8:
                return new Color(Channel(digits, 0, hex), Channel(digits, 2, hex), Channel(digits, 4, hex), Channel(digits, 6, hex));
            default:
                throw new FormatException($"'{hex}' is not a color: use #RGB, #RRGGBB or #RRGGBBAA.");
        }
    }

    /// <summary>Tells whether two colors have the same four channels.</summary>
    public static bool operator ==(Color left, Color right) => left.Equals(right);

    /// <summary>Tells whether two colors differ in any channel.</summary>
    public static bool operator !=(Color left, Color right) => !left.Equals(right);

    /// <inheritdoc />
    public bool Equals(Color other) =>
        Red == other.Red && Green == other.Green && Blue == other.Blue && Alpha == other.Alpha;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Color other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Red, Green, Blue, Alpha);

    /// <summary>Returns "#RRGGBB", or "#RRGGBBAA" when the alpha channel is not 255. The digits are upper case.</summary>
    public override string ToString() =>
        Alpha == 255
            ? string.Create(7, this, static (span, c) => Write(span, c, withAlpha: false))
            : string.Create(9, this, static (span, c) => Write(span, c, withAlpha: true));

    private static void Write(Span<char> span, Color color, bool withAlpha)
    {
        span[0] = '#';
        WriteByte(span, 1, color.Red);
        WriteByte(span, 3, color.Green);
        WriteByte(span, 5, color.Blue);
        if (withAlpha)
        {
            WriteByte(span, 7, color.Alpha);
        }
    }

    private static void WriteByte(Span<char> span, int index, byte value)
    {
        const string digits = "0123456789ABCDEF";
        span[index] = digits[value >> 4];
        span[index + 1] = digits[value & 0xF];
    }

    private static byte ShortChannel(char digit, string text)
    {
        var value = Digit(digit, text);
        return (byte)(value * 17);
    }

    private static byte Channel(ReadOnlySpan<char> digits, int index, string text) =>
        (byte)((Digit(digits[index], text) << 4) | Digit(digits[index + 1], text));

    private static int Digit(char c, string text)
    {
        if (c >= '0' && c <= '9')
        {
            return c - '0';
        }

        if (c >= 'a' && c <= 'f')
        {
            return c - 'a' + 10;
        }

        if (c >= 'A' && c <= 'F')
        {
            return c - 'A' + 10;
        }

        throw new FormatException($"'{text}' is not a color: '{c}' is not a hexadecimal digit.");
    }
}
