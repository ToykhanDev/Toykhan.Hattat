namespace Toykhan.Hattat;

/// <summary>
/// Thrown when font data cannot be used: the bytes are not a font, the font is damaged,
/// the requested face does not exist, or a native font operation failed.
/// </summary>
public sealed class HattatFontException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    public HattatFontException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the error that caused it.</summary>
    public HattatFontException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
