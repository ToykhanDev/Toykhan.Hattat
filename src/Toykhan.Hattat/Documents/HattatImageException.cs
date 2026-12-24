namespace Toykhan.Hattat;

/// <summary>
/// Thrown when the bytes of an image cannot be used: there are none, the file is not complete or is damaged, the format is not PNG, JPEG or WebP, or the
/// image is larger than the library accepts.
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
