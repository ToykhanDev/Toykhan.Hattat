using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Svg;

/// <summary>The values of the properties as they are written.</summary>
internal sealed partial class SvgStyles
{
    private const double MaxMiterLimit = 10_000;

    // Whether the value of a property is one that can be read; a problem is noted when it is not. A null value with true is "inherit".
    private bool TryValue(Property property, string text, List<(string Name, string Suffix)> problems, out object? value)
    {
        value = null;
        var trimmed = text.AsSpan().Trim(" \t\n\f\r");
        if (Is(trimmed, "inherit") || (property == Property.Color && Is(trimmed, "currentColor")))
        {
            return true;
        }

        var noted = problems.Count;
        value = property switch
        {
            Property.Fill or Property.Stroke => Paint(text, trimmed, problems),
            Property.FillRule => Is(trimmed, "nonzero") ? false : Is(trimmed, "evenodd") ? true : null,
            Property.FillOpacity or Property.StrokeOpacity or Property.Opacity => Opacity(trimmed),
            Property.StrokeWidth => Length(trimmed, problems) is { } width && width >= 0 ? width : null,
            Property.StrokeLineCap =>
                Is(trimmed, "butt") ? StrokeCap.Butt : Is(trimmed, "round") ? StrokeCap.Round : Is(trimmed, "square") ? StrokeCap.Square : null,
            Property.StrokeLineJoin =>
                Is(trimmed, "miter") ? StrokeJoin.Miter : Is(trimmed, "round") ? StrokeJoin.Round : Is(trimmed, "bevel") ? StrokeJoin.Bevel : null,
            Property.StrokeMiterLimit => Miter(trimmed),
            Property.StrokeDashArray => Dashes(text, problems),
            Property.StrokeDashOffset => Length(trimmed, problems),
            Property.Color => SvgColors.TryParse(text, out var color) ? color : null,
            Property.Visibility => Is(trimmed, "visible") ? true : Is(trimmed, "hidden") || Is(trimmed, "collapse") ? false : null,
            _ => !Is(trimmed, "none"),
        };
        if (value is not null)
        {
            return true;
        }

        // A unit that is not known has been noted by its own name already.
        if (problems.Count == noted)
        {
            problems.Add((NameOf(property), " value"));
        }

        return false;
    }

    // A colour, none, the current colour, or a reference to a paint server, which is not drawn and is reported by the name of its element.
    private object? Paint(string text, ReadOnlySpan<char> trimmed, List<(string Name, string Suffix)> problems)
    {
        if (Is(trimmed, "none"))
        {
            return SvgPaint.None;
        }

        if (Is(trimmed, "currentColor"))
        {
            return new SvgPaint(SvgPaintKind.CurrentColor, default);
        }

        if (trimmed.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            var close = trimmed.IndexOf(')');
            if (close < 0)
            {
                return null;
            }

            var target = trimmed[4..close].Trim(" \t\n\f\r\"'");
            var isHere = target.Length > 1 && target[0] == '#';
            var name = isHere && elementNames.TryGetValue(target[1..].ToString(), out var element) ? element : "paint server";
            problems.Add((name, string.Empty));
            return SvgPaint.None;
        }

        return SvgColors.TryParse(text, out var color) ? new SvgPaint(SvgPaintKind.Color, color) : null;
    }

    private static object? Opacity(ReadOnlySpan<char> text)
    {
        var scanner = new SvgScanner(text);
        if (!scanner.TryNumber(out var number))
        {
            return null;
        }

        number = scanner.TrySkip('%') ? number / 100 : number;
        return scanner.AtEnd ? Math.Clamp(number, 0, 1) : null;
    }

    private static object? Miter(ReadOnlySpan<char> text)
    {
        var scanner = new SvgScanner(text);
        return scanner.TryNumber(out var limit) && scanner.AtEnd && limit >= 1 ? Math.Min(limit, MaxMiterLimit) : null;
    }

    // A length of a property; a unit that is not known is noted by its name.
    private double? Length(ReadOnlySpan<char> text, List<(string Name, string Suffix)> problems)
    {
        if (SvgLengths.TryParse(text, Diagonal, out var value, out var unit))
        {
            return value;
        }

        if (unit is not null)
        {
            problems.Add((unit, " unit"));
        }

        return null;
    }

    // "none", or lengths that are separated by commas or white space: none below 0, an odd number of them twice over, and a sum of 0 for a solid
    // line.
    private object? Dashes(string text, List<(string Name, string Suffix)> problems)
    {
        var trimmed = text.AsSpan().Trim(" \t\n\f\r");
        if (Is(trimmed, "none"))
        {
            return SvgDashes.Solid;
        }

        var lengths = new List<double>();
        var at = 0;
        while (at < trimmed.Length)
        {
            var end = at;
            while (end < trimmed.Length && trimmed[end] != ',' && !SvgScanner.IsSpace(trimmed[end]))
            {
                end++;
            }

            if (Length(trimmed[at..end], problems) is not { } length || length < 0)
            {
                return null;
            }

            lengths.Add(length);
            var separator = new SvgScanner(trimmed[end..]);
            separator.SkipSeparator();
            at = trimmed.Length - separator.Rest.Length;

            // A comma is followed by a length.
            if (at == trimmed.Length && trimmed[^1] == ',')
            {
                return null;
            }
        }

        var sum = lengths.Sum();
        if (!(sum > 0))
        {
            return lengths.Count > 0 ? SvgDashes.Solid : null;
        }

        if (lengths.Count % 2 != 0)
        {
            lengths.AddRange(lengths.ToArray());
            sum *= 2;
        }

        return new SvgDashes(lengths.ToArray(), sum);
    }
}
