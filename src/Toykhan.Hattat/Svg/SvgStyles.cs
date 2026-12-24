using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Svg;

internal enum SvgPaintKind : byte
{
    None,
    Color,
    CurrentColor,
}

/// <summary>
/// A fill or a stroke as it is written: nothing, a colour, or the colour of the <c>color</c> property of the element that is painted.
/// </summary>
internal readonly record struct SvgPaint(SvgPaintKind Kind, Color Color)
{
    public static SvgPaint None => default;

    public static SvgPaint Black => new(SvgPaintKind.Color, Color.Black);
}

/// <summary>A dash list, doubled already when it was odd, with the sum of its lengths: none and 0 for a solid line.</summary>
internal sealed record SvgDashes(IReadOnlyList<double> Lengths, double Sum)
{
    public static SvgDashes Solid { get; } = new([], 0);
}

/// <summary>
/// The values that are in force on an element: those that are inherited, and the two that are not (the opacity and whether it is displayed).
/// </summary>
internal sealed record SvgStyle
{
    public static SvgStyle Initial { get; } = new();

    public SvgPaint Fill { get; init; } = SvgPaint.Black;

    public bool EvenOdd { get; init; }

    public double FillOpacity { get; init; } = 1;

    public SvgPaint Stroke { get; init; } = SvgPaint.None;

    public double StrokeWidth { get; init; } = 1;

    public StrokeCap Cap { get; init; }

    public StrokeJoin Join { get; init; }

    public double MiterLimit { get; init; } = 4;

    public SvgDashes Dashes { get; init; } = SvgDashes.Solid;

    public double DashOffset { get; init; }

    public double StrokeOpacity { get; init; } = 1;

    public Color Color { get; init; } = Color.Black;

    public bool Visible { get; init; } = true;

    public double Opacity { get; init; } = 1;

    public bool Displayed { get; init; } = true;
}

/// <summary>
/// The styles of a drawing: the rules of its style sheets and the cascade that gives the values on an element. The sources from the weakest to the
/// strongest are the presentation attributes, the element selectors, the class selectors, the id selectors and the <c>style</c> attribute; of two of
/// one strength the later wins. A value that cannot be read is reported and does not count, so that a weaker one stays.
/// </summary>
/// <remarks>
/// The rules of one selector are put together as they are read, so that an element looks each of its selectors up once: a file of one rule written
/// 100,000 times costs no more for its elements than a file with it written once. A block of declarations is not changed after it is made, and the
/// selectors of a list share it.
/// </remarks>
internal sealed partial class SvgStyles(SvgReport report, IReadOnlyDictionary<string, string> elementNames, double viewWidth, double viewHeight)
{
    private enum Property : byte
    {
        Fill,
        FillRule,
        FillOpacity,
        Stroke,
        StrokeWidth,
        StrokeLineCap,
        StrokeLineJoin,
        StrokeMiterLimit,
        StrokeDashArray,
        StrokeDashOffset,
        StrokeOpacity,
        Color,
        Visibility,
        Display,
        Opacity,

        // The geometry that CSS may give: it is not taken, only compared with what the attributes say.
        X,
        Y,
        Width,
        Height,
        Cx,
        Cy,
        R,
        Rx,
        Ry,
        D,
    }

    private const int ComputedCount = (int)Property.Opacity + 1;
    private const int PropertyCount = (int)Property.D + 1;

    // A length that CSS gives to a property of the geometry; a number that is not one is a value that cannot be compared. A keyword has no number.
    private sealed record Geometry(double Number, bool Percent, string? Keyword);

    // A declaration of a property that is read; a value of null is "inherit". Order says which rule of the sheets it is of.
    private readonly record struct Declaration(Property Property, object? Value, int Order);

    private readonly Dictionary<string, Declaration[]> _elements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Declaration[]> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Declaration[]> _ids = new(StringComparer.Ordinal);

    // The cascade of one element, taken again for each.
    private readonly object?[] _values = new object?[PropertyCount];
    private readonly long[] _priorities = new long[PropertyCount];

    private int _rules;

    /// <summary>The diagonal of the view box divided by the root of 2, the length that a percentage of a width of a line is a part of.</summary>
    public double Diagonal { get; } = double.Hypot(viewWidth, viewHeight) / Math.Sqrt(2);

    public double ViewWidth { get; } = viewWidth;

    public double ViewHeight { get; } = viewHeight;

    /// <summary>Takes the rules of one style sheet, after those of the sheets before it.</summary>
    public void AddSheet(string sheet)
    {
        foreach (var rule in SvgCss.Rules(sheet))
        {
            if (rule.AtName is { } at)
            {
                report.Unsupported(at);
                continue;
            }

            var order = ++_rules;
            var problems = new List<(string Name, string Suffix)>();
            var block = Block(rule.Body, order, problems);
            foreach (var (name, suffix) in problems)
            {
                report.Unsupported(name, suffix);
            }

            foreach (var selector in SvgCss.Split(rule.Prelude, ','))
            {
                Add(selector, block);
            }
        }
    }

    /// <summary>
    /// The values on an element of the given name, classes, id, presentation attributes and <c>style</c> attribute, under a parent with the given
    /// values. What cannot be read in the attributes is put in <paramref name="problems"/>, to be reported if the element is drawn.
    /// </summary>
    public SvgStyle Compute(SvgElement element, SvgStyle parent, List<(string Name, string Suffix)> problems)
    {
        Array.Clear(_priorities);
        var style = element["style"];

        if (element.Attributes is { } attributes)
        {
            foreach (var (name, value) in attributes)
            {
                // A condition is not looked at: the element is drawn whatever it says.
                if (name is "requiredExtensions" or "systemLanguage" or "requiredFeatures")
                {
                    problems.Add((name, string.Empty));
                    continue;
                }

                // "transform" is an attribute of its own, which is read with the geometry.
                if (name != "transform" && Reportable(name, value, problems))
                {
                    continue;
                }

                if (TryProperty(name, out var property) && TryValue(property, value, problems, out var parsed))
                {
                    Apply(property, parsed, 0, 0);
                }
            }
        }

        if (_elements.Count > 0 && _elements.TryGetValue(element.Name, out var ofElement))
        {
            Apply(ofElement, 1);
        }

        if (_classes.Count > 0 && element["class"] is { } classes)
        {
            foreach (var name in classes.Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (_classes.TryGetValue(name, out var ofClass))
                {
                    Apply(ofClass, 2);
                }
            }
        }

        if (_ids.Count > 0 && element["id"] is { } id && _ids.TryGetValue(id, out var ofId))
        {
            Apply(ofId, 3);
        }

        if (style is not null)
        {
            Apply(Block(SvgCss.WithoutComments(style), 0, problems), 4);
        }

        ReportGeometry(element, problems);
        return Resolve(parent);
    }

    // The properties of the geometry that the element uses and that CSS gives another value than its attribute does. The size of the root in
    // percent says nothing about a size, as in the attribute.
    private void ReportGeometry(SvgElement element, List<(string Name, string Suffix)> problems)
    {
        ReadOnlySpan<Property> used = element.Name switch
        {
            "svg" => [Property.Width, Property.Height],
            "rect" => [Property.X, Property.Y, Property.Width, Property.Height, Property.Rx, Property.Ry],
            "circle" => [Property.Cx, Property.Cy, Property.R],
            "ellipse" => [Property.Cx, Property.Cy, Property.Rx, Property.Ry],
            "path" => [Property.D],
            _ => [],
        };
        foreach (var property in used)
        {
            if (_priorities[(int)property] != 0 && _values[(int)property] is Geometry css && !SaysTheSame(element, property, css))
            {
                problems.Add((NameOf(property), " in CSS"));
            }
        }
    }

    private bool SaysTheSame(SvgElement element, Property property, Geometry css)
    {
        // Of the root only its sizes are here: a percentage says nothing about a size, and neither does a keyword.
        if (element.Name == "svg" && (css.Percent || css.Keyword is not null))
        {
            return true;
        }

        // The value of the parent is not looked up, so it cannot be told whether it is that of the attribute.
        if (css.Keyword == "inherit")
        {
            return false;
        }

        if (css.Keyword is not null)
        {
            return KeywordSaysTheSame(element, property);
        }

        if (property == Property.D)
        {
            return false;
        }

        if (element[NameOf(property)] is not { } attribute)
        {
            // Without the attribute 0 is the same as nothing, except for the size of the root, and for a radius that the other one would give.
            var other = property == Property.Rx ? "ry" : property == Property.Ry ? "rx" : null;
            return !css.Percent && css.Number == 0 && element.Name != "svg" && (other is null || element[other] is null);
        }

        var written = ReadGeometry(attribute);
        return written.Keyword is null && written.Percent == css.Percent && Math.Abs(written.Number - css.Number) < 1e-9;
    }

    // The other keywords that a property takes give its initial value: no path, a radius that follows the other one, and a length of 0.
    private bool KeywordSaysTheSame(SvgElement element, Property property)
    {
        var attribute = element[NameOf(property)];
        if (property == Property.D)
        {
            return attribute is null || attribute.Trim() is "" or "none";
        }

        var written = attribute is null ? null : ReadGeometry(attribute);
        if (written is null or { Keyword: not null })
        {
            return true;
        }

        // A radius follows the attribute of the other one only when CSS does not give the other one too, and not in percent: a percentage of the
        // width is not the same length as one of the height.
        if (property is Property.Rx or Property.Ry)
        {
            var other = property == Property.Rx ? Property.Ry : Property.Rx;
            if (element[NameOf(other)] is { } sibling && ReadGeometry(sibling) is { Keyword: null } follows)
            {
                return _priorities[(int)other] == 0 && !written.Percent && !follows.Percent && Math.Abs(written.Number - follows.Number) < 1e-9;
            }
        }

        return written.Number == 0;
    }

    private static Geometry ReadGeometry(ReadOnlySpan<char> text)
    {
        var trimmed = text.Trim(" \t\n\f\r");
        var keyword = Is(trimmed, "auto") ? "auto" : Is(trimmed, "none") ? "none" : Is(trimmed, "inherit") ? "inherit"
            : Is(trimmed, "initial") || Is(trimmed, "unset") ? "initial" : null;
        if (keyword is not null)
        {
            return new Geometry(0, false, keyword);
        }

        var percent = trimmed.EndsWith("%");
        return new Geometry(SvgLengths.TryParse(trimmed, percent ? 100 : 0, out var number, out _) ? number : double.NaN, percent, null);
    }

    // Whether CSS has the keyword for the property: a declaration with another is none, as browsers take it.
    private static bool Takes(Property property, string keyword) => keyword switch
    {
        "auto" => property is Property.Width or Property.Height or Property.Rx or Property.Ry,
        "none" => property == Property.D,
        _ => true,
    };

    // The attribute or property that changes what is drawn and is not supported: true when it is one, and reported unless it says the default.
    private static bool Reportable(string name, string value, List<(string Name, string Suffix)> problems)
    {
        var known = name.ToLowerInvariant() switch
        {
            "clip-path" => "clip-path",
            "mask" => "mask",
            "filter" => "filter",
            "marker" => "marker",
            "marker-start" => "marker-start",
            "marker-mid" => "marker-mid",
            "marker-end" => "marker-end",
            "mix-blend-mode" => "mix-blend-mode",
            "vector-effect" => "vector-effect",
            "paint-order" => "paint-order",
            "transform" => "transform",
            "transform-origin" => "transform-origin",
            "rotate" => "rotate",
            "scale" => "scale",
            "translate" => "translate",
            "offset-path" => "offset-path",
            "zoom" => "zoom",
            "clip" => "clip",
            "mask-image" => "mask-image",
            "mask-border" => "mask-border",
            "backdrop-filter" => "backdrop-filter",
            "-webkit-mask" => "-webkit-mask",
            "-webkit-mask-image" => "-webkit-mask-image",
            "-webkit-clip-path" => "-webkit-clip-path",
            "-webkit-filter" => "-webkit-filter",
            "-webkit-transform" => "-webkit-transform",
            "-webkit-mask-box-image" => "-webkit-mask-box-image",
            "offset" => "offset",
            _ => null,
        };
        if (known is null)
        {
            return false;
        }

        if (!IsDefault(known, value.AsSpan().Trim()))
        {
            problems.Add((known, string.Empty));
        }

        return true;
    }

    private static bool IsDefault(string name, ReadOnlySpan<char> value)
    {
        if (value.IsEmpty || Is(value, "inherit") || Is(value, "initial") || Is(value, "unset"))
        {
            return true;
        }

        return name switch
        {
            "mix-blend-mode" => Is(value, "normal"),
            "rotate" => Is(value, "none") || value is "0" || Is(value, "0deg"),
            "scale" => Is(value, "none") || value is "1" or "1 1" or "100%",
            "translate" => Is(value, "none") || value is "0" or "0 0" || Is(value, "0px") || Is(value, "0px 0px"),
            "zoom" => Is(value, "normal") || value is "1" or "100%",
            "clip" => Is(value, "auto"),
            "offset" => Is(value, "none") || Is(value, "normal"),

            // The order matters only when the stroke goes under the fill: the parts that are not named follow in the order fill, stroke, markers.
            "paint-order" => Is(value, "normal") || StrokeIsNotBeforeFill(value.ToString()),
            "transform-origin" => value is "0 0" or "0" || Is(value, "0px 0px") || value is "0% 0%",
            _ => Is(value, "none"),
        };
    }

    private static bool StrokeIsNotBeforeFill(string value)
    {
        var fill = value.IndexOf("fill", StringComparison.OrdinalIgnoreCase);
        var stroke = value.IndexOf("stroke", StringComparison.OrdinalIgnoreCase);
        return stroke < 0 || (fill >= 0 && fill < stroke);
    }

    private static bool Is(ReadOnlySpan<char> value, string word) => value.Equals(word, StringComparison.OrdinalIgnoreCase);

    private static bool TryProperty(string name, out Property property)
    {
        var found = name.ToLowerInvariant() switch
        {
            "fill" => Property.Fill,
            "fill-rule" => Property.FillRule,
            "fill-opacity" => Property.FillOpacity,
            "stroke" => Property.Stroke,
            "stroke-width" => Property.StrokeWidth,
            "stroke-linecap" => Property.StrokeLineCap,
            "stroke-linejoin" => Property.StrokeLineJoin,
            "stroke-miterlimit" => Property.StrokeMiterLimit,
            "stroke-dasharray" => Property.StrokeDashArray,
            "stroke-dashoffset" => Property.StrokeDashOffset,
            "stroke-opacity" => Property.StrokeOpacity,
            "color" => Property.Color,
            "visibility" => Property.Visibility,
            "display" => Property.Display,
            "opacity" => Property.Opacity,
            _ => (Property?)null,
        };
        property = found.GetValueOrDefault();
        return found.HasValue;
    }

    private static Property? GeometryOf(string name) => name.ToLowerInvariant() switch
    {
        "x" => Property.X,
        "y" => Property.Y,
        "width" => Property.Width,
        "height" => Property.Height,
        "cx" => Property.Cx,
        "cy" => Property.Cy,
        "r" => Property.R,
        "rx" => Property.Rx,
        "ry" => Property.Ry,
        "d" => Property.D,
        _ => null,
    };

    private static string NameOf(Property property) => property switch
    {
        Property.Fill => "fill",
        Property.FillRule => "fill-rule",
        Property.FillOpacity => "fill-opacity",
        Property.Stroke => "stroke",
        Property.StrokeWidth => "stroke-width",
        Property.StrokeLineCap => "stroke-linecap",
        Property.StrokeLineJoin => "stroke-linejoin",
        Property.StrokeMiterLimit => "stroke-miterlimit",
        Property.StrokeDashArray => "stroke-dasharray",
        Property.StrokeDashOffset => "stroke-dashoffset",
        Property.StrokeOpacity => "stroke-opacity",
        Property.Color => "color",
        Property.Visibility => "visibility",
        Property.Display => "display",
        Property.Opacity => "opacity",
        Property.X => "x",
        Property.Y => "y",
        Property.Width => "width",
        Property.Height => "height",
        Property.Cx => "cx",
        Property.Cy => "cy",
        Property.R => "r",
        Property.Rx => "rx",
        Property.Ry => "ry",
        _ => "d",
    };

    // The declarations of a block or of a style attribute, the last of each property.
    private Declaration[] Block(string body, int order, List<(string Name, string Suffix)> problems)
    {
        List<Declaration>? declarations = null;
        foreach (var part in SvgCss.Split(body, ';'))
        {
            if (part.Length == 0)
            {
                continue;
            }

            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || part.AsSpan(0, colon).Contains('{'))
            {
                problems.Add(("style", " value"));
                continue;
            }

            var name = part[..colon].TrimEnd();
            var value = part[(colon + 1)..].Trim();
            var mark = value.LastIndexOf('!');
            if (mark >= 0 && value.AsSpan(mark + 1).Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(("!important", string.Empty));
                continue;
            }

            if (Reportable(name, value, problems))
            {
                continue;
            }

            object? parsed;
            if (GeometryOf(name) is { } property)
            {
                var geometry = ReadGeometry(value);
                if (geometry.Keyword is { } keyword && !Takes(property, keyword))
                {
                    continue;
                }

                parsed = geometry;
            }
            else if (!TryProperty(name, out property) || !TryValue(property, value, problems, out parsed))
            {
                continue;
            }

            declarations ??= [];
            declarations.RemoveAll(declaration => declaration.Property == property);
            declarations.Add(new Declaration(property, parsed, order));
        }

        return declarations?.ToArray() ?? [];
    }

    private void Add(string selector, Declaration[] block)
    {
        var (rules, name) = Selector(selector);
        if (rules is null || block.Length == 0)
        {
            return;
        }

        rules[name] = rules.TryGetValue(name, out var before) ? Merge(before, block) : block;
    }

    // Where a selector keeps its rules: of elements, of classes or of ids. Another selector is reported, and its rules are nowhere.
    private (Dictionary<string, Declaration[]>? Rules, string Name) Selector(string selector)
    {
        var rules = selector.Length > 0 && selector[0] == '.' ? _classes : selector.Length > 0 && selector[0] == '#' ? _ids : _elements;
        var name = ReferenceEquals(rules, _elements) ? selector : selector[1..];
        if (IsName(name))
        {
            return (rules, name);
        }

        var kind = selector.AsSpan() switch
        {
            var text when text.Contains('>') => "child selector",
            var text when text.IndexOfAny('+', '~') >= 0 => "sibling selector",
            var text when text.Contains('[') => "attribute selector",
            var text when text.Contains(':') => "pseudo-class selector",
            var text when text.Contains('*') => "universal selector",
            var text when text.IndexOfAny(" \t\n\f\r") >= 0 => "descendant selector",
            var text when text.Contains('\\') => "selector",
            var text when text.Length > 1 && text[1..].IndexOfAny('.', '#') >= 0 => "compound selector",
            _ => "selector",
        };
        report.Unsupported(kind);
        return (null, name);
    }

    private static bool IsName(string name)
    {
        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 0x7F))
            {
                return false;
            }
        }

        return name.Length > 0;
    }

    // Both blocks have at most one declaration of each property; the newer is of a later rule and wins.
    private static Declaration[] Merge(Declaration[] older, Declaration[] newer)
    {
        if (ReferenceEquals(older, newer))
        {
            return older;
        }

        var kept = 0;
        Span<bool> keep = stackalloc bool[PropertyCount];
        for (var i = 0; i < older.Length; i++)
        {
            keep[i] = !Has(newer, older[i].Property);
            kept += keep[i] ? 1 : 0;
        }

        if (kept == 0)
        {
            return newer;
        }

        var merged = new Declaration[newer.Length + kept];
        newer.CopyTo(merged, 0);
        var next = newer.Length;
        for (var i = 0; i < older.Length; i++)
        {
            if (keep[i])
            {
                merged[next++] = older[i];
            }
        }

        return merged;
    }

    private static bool Has(Declaration[] declarations, Property property)
    {
        foreach (var declaration in declarations)
        {
            if (declaration.Property == property)
            {
                return true;
            }
        }

        return false;
    }

    private void Apply(Declaration[] block, int level)
    {
        foreach (var declaration in block)
        {
            Apply(declaration.Property, declaration.Value, level, declaration.Order);
        }
    }

    private void Apply(Property property, object? value, int level, int order)
    {
        var priority = ((long)(level + 1) << 32) | (uint)order;
        if (priority >= _priorities[(int)property])
        {
            _priorities[(int)property] = priority;
            _values[(int)property] = value;
        }
    }

    // The values of the parent, those that are not inherited set back, and then those of the cascade.
    private SvgStyle Resolve(SvgStyle parent)
    {
        var style = parent with { Opacity = 1, Displayed = true };
        for (var i = 0; i < ComputedCount; i++)
        {
            if (_priorities[i] == 0)
            {
                continue;
            }

            var value = _values[i];
            if (value is null)
            {
                // "inherit": the value of the parent is in place already, except for the opacity, which is not inherited.
                style = (Property)i == Property.Opacity ? style with { Opacity = parent.Opacity } : style;
                continue;
            }

            style = (Property)i switch
            {
                Property.Fill => style with { Fill = (SvgPaint)value },
                Property.FillRule => style with { EvenOdd = (bool)value },
                Property.FillOpacity => style with { FillOpacity = (double)value },
                Property.Stroke => style with { Stroke = (SvgPaint)value },
                Property.StrokeWidth => style with { StrokeWidth = (double)value },
                Property.StrokeLineCap => style with { Cap = (StrokeCap)value },
                Property.StrokeLineJoin => style with { Join = (StrokeJoin)value },
                Property.StrokeMiterLimit => style with { MiterLimit = (double)value },
                Property.StrokeDashArray => style with { Dashes = (SvgDashes)value },
                Property.StrokeDashOffset => style with { DashOffset = (double)value },
                Property.StrokeOpacity => style with { StrokeOpacity = (double)value },
                Property.Color => style with { Color = (Color)value },
                Property.Visibility => style with { Visible = (bool)value },
                Property.Display => style with { Displayed = (bool)value },
                _ => style with { Opacity = (double)value },
            };
        }

        return style;
    }
}
