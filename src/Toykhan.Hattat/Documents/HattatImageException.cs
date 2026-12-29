namespace Toykhan.Hattat;

/// <summary>
/// Thrown when the bytes of an image cannot be used: there are none, the file is not complete or is damaged, its format is not one that is accepted
/// (PNG, JPEG or WebP, and SVG for <see cref="DocumentImage.LoadSvg"/>), or the image is larger than the library accepts. An SVG drawing
/// is refused also when it cannot be read or has more than is drawn, when it is loaded or when it is put on a page.
/// </summary>
public sealed class HattatImageException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    public HattatImageException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the error that caused it.</summary>
    public HattatImageException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
