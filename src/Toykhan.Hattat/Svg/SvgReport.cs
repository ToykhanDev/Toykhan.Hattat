namespace Toykhan.Hattat.Svg;

/// <summary>
/// What a drawing has that is not drawn, each feature once: warnings, or with <c>throwOnUnsupported</c> a failure at the first one. A drawing has at
/// most 100 warnings and one that stands for the rest, so that a file of ever new names cannot grow the list without bound.
/// </summary>
internal sealed class SvgReport(bool throwOnUnsupported)
{
    private const int MaxWarnings = 100;
    private const int MaxNameLength = 40;
    private const string UnevenStrokeName = "stroke in a skewed or unevenly scaled shape";

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    // The names as the file has them, with their suffixes, that need nothing more.
    private readonly HashSet<(string Name, string Suffix)> _said = [];
    private readonly List<HattatWarning> _warnings = [];
    private bool _more;

    public IReadOnlyList<HattatWarning> Warnings => _warnings.AsReadOnly();

    /// <summary>The warning of a line that is drawn through a transform that stretches the plane unevenly; the placing may find one too.</summary>
    public static HattatWarning UnevenStrokeWarning { get; } = new(
        HattatWarningKind.SvgFeatureNotSupported,
        $"The SVG feature '{UnevenStrokeName}' is not supported: the stroke is drawn with one width all along.");

    /// <summary>
    /// Says that a feature is not drawn. <paramref name="name"/> may come from the file: it is cut to 40 characters and shown without control and
    /// format characters. <paramref name="suffix"/> is ours, and is added after that.
    /// </summary>
    public void Unsupported(string name, string suffix = "")
    {
        // A file may say the same thing a million times over: the name is cut and the message built the first time only, and not at all once no more
        // warnings are taken.
        if (_more || !_said.Add((name, suffix)))
        {
            return;
        }

        var shown = Shown(name) + suffix;
        Add(shown, $"The SVG feature '{shown}' is not supported and is not drawn.");
    }

    /// <summary>A line through a transform that stretches the plane unevenly is drawn, but with one width: it is not left out.</summary>
    public void UnevenStroke() => Add(UnevenStrokeName, UnevenStrokeWarning.Message);

    private static string Shown(string name)
    {
        if (name.Length > MaxNameLength)
        {
            // Not in the middle of a character that takes two.
            name = name[..(char.IsHighSurrogate(name[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)];
        }

        return MessageText.Name(name);
    }

    private void Add(string name, string message)
    {
        if (_seen.Contains(name))
        {
            return;
        }

        if (throwOnUnsupported)
        {
            throw new HattatImageException(message);
        }

        if (_warnings.Count < MaxWarnings)
        {
            _seen.Add(name);
            _warnings.Add(new HattatWarning(HattatWarningKind.SvgFeatureNotSupported, message));
        }
        else if (!_more)
        {
            _more = true;
            _warnings.Add(new HattatWarning(HattatWarningKind.SvgFeatureNotSupported, "More SVG features are not supported and are not drawn."));
        }
    }
}
