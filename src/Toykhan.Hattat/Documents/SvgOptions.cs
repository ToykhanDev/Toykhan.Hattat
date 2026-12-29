namespace Toykhan.Hattat;

/// <summary>How an SVG drawing is read.</summary>
public sealed record SvgOptions
{
    /// <summary>
    /// Whether something in the file that is not supported, and so is not drawn, fails the reading with <see cref="HattatImageException"/>. When it
    /// is false (the default) it is left out and reported with a warning of <see cref="HattatWarningKind.SvgFeatureNotSupported"/>, once for each
    /// feature.
    /// </summary>
    public bool ThrowOnUnsupported { get; init; }

    /// <summary>
    /// The largest file that is read, in bytes (10,000,000 by default); a larger one is refused with <see cref="HattatImageException"/>. It must be
    /// above 0: otherwise the reading throws <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    public int MaxBytes { get; init; } = 10_000_000;
}
