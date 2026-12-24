using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Svg;

/// <summary>
/// Makes a drawing from the elements of a file: the sizes of the root first, on which percentages and the style sheets depend, then the shapes and
/// groups with their styles and transforms. The commands of the paths and the dashes of the lines are limited over the whole drawing. One object
/// makes one drawing.
/// </summary>
internal sealed class SvgBuilder(SvgReport report)
{
    private const int MaxVerbs = 1_000_000;

    // Skia draws a line solid, without an error, after about 1,000,000 dashes, so the limit is taken while the drawing is read.
    private const double MaxDashes = 100_000;

    // The dashes that lie over each other, weighted by the width as a part of the longer side of the view box. 1,500 of it is drawn in a few seconds
    // at 300 dpi on a page of the size of A4.
    private const double MaxStacked = 1_500;

    // What all wide dashed lines cost together, however long their patterns are. At the limit a page of the size of A4 is drawn in a few seconds.
    private const double MaxCost = 10_000;

    // The largest width or height of a drawing in CSS pixels; a number of pixels of it fits in an int.
    private const double MaxSize = 1e9;

    private SvgStyles _styles = null!;
    private int _verbs;
    private double _dashes;
    private double _stacked;
    private double _cost;

    public SvgDrawing Drawing(SvgElement root, Dictionary<string, string> ids, List<SvgElement> sheets)
    {
        var (width, height, viewBox, empty) = Sizes(root);
        var aspect = Aspect(root["preserveAspectRatio"]);
        var parts = new List<SvgNode>();
        byte alpha = 255;
        if (!empty)
        {
            _styles = new SvgStyles(report, ids, viewBox.Width, viewBox.Height);
            foreach (var sheet in sheets)
            {
                AddSheet(sheet);
            }

            alpha = Root(root, parts);
        }

        return new SvgDrawing(width, height, viewBox, aspect, new SvgGroup(alpha, parts), report.Warnings);
    }

    private void AddSheet(SvgElement sheet)
    {
        if (sheet["type"] is { Length: > 0 } type && !type.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (sheet["media"] is { Length: > 0 } media && !media.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            report.Unsupported("style media");
            return;
        }

        _styles.AddSheet(sheet.Text?.ToString() ?? string.Empty);
    }

    // The parts of the root and how opaque they are together.
    private byte Root(SvgElement root, List<SvgNode> parts)
    {
        var problems = new List<(string Name, string Suffix)>();
        var style = _styles.Compute(root, SvgStyle.Initial, problems);
        if (!style.Displayed)
        {
            return 255;
        }

        Report(problems);
        if (root["transform"] is { } transform && transform.Trim() is not ("" or "none"))
        {
            report.Unsupported("transform on svg");
        }

        var alpha = Alpha(style.Opacity);
        foreach (var child in root.Children)
        {
            Element(child, style, SvgMatrix.Identity, parts, alpha > 0);
        }

        if (alpha == 0 || parts.Count == 0)
        {
            parts.Clear();
            return 255;
        }

        return alpha;
    }

    // Adds what an element draws to the parts of its group. Nothing is added when "drawn" is false, but what is not supported is still reported.
    private void Element(SvgElement element, SvgStyle parent, SvgMatrix matrix, List<SvgNode> into, bool drawn)
    {
        if (element.Name is "title" or "desc" or "metadata" or "defs" or "style")
        {
            return;
        }

        var problems = new List<(string Name, string Suffix)>();
        var style = _styles.Compute(element, parent, problems);
        if (!style.Displayed)
        {
            return;
        }

        var isShape = element.Name is "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon";
        if (!isShape && element.Name != "g")
        {
            report.Unsupported(element.Name);
            return;
        }

        Report(problems);
        matrix *= Transform(element);
        if (isShape)
        {
            // An animation in a shape is reported; the shape is drawn as it stands.
            foreach (var child in element.Children)
            {
                if (child.Name is not ("title" or "desc" or "metadata" or "defs" or "style"))
                {
                    report.Unsupported(child.Name);
                }
            }

            if (drawn)
            {
                Shape(element, style, matrix, into);
            }

            return;
        }

        var alpha = Alpha(style.Opacity);
        var parts = alpha == 255 ? into : [];
        foreach (var child in element.Children)
        {
            Element(child, style, matrix, parts, drawn && alpha > 0);
        }

        if (alpha is > 0 and < 255 && parts.Count > 0)
        {
            into.Add(new SvgGroup(alpha, parts));
        }
    }

    private void Shape(SvgElement element, SvgStyle style, SvgMatrix matrix, List<SvgNode> into)
    {
        // A transform that takes the plane to a line or a point, or one that is not finite, draws nothing.
        if (!style.Visible || !(matrix.ScaleFactor > 0))
        {
            return;
        }

        var fill = element.Name == "line" ? default : Resolve(style.Fill, style);
        var stroke = style.StrokeWidth > 0 ? Resolve(style.Stroke, style) : default;
        var fillAlpha = fill.Alpha * style.FillOpacity;
        var strokeAlpha = stroke.Alpha * style.StrokeOpacity;
        var isFilled = Rounded(fillAlpha) > 0;
        var isStroked = Rounded(strokeAlpha) > 0;
        if (!isFilled && !isStroked)
        {
            return;
        }

        // The opacity of a shape with one paint goes into the paint; with two, the shape is faded as a whole.
        var group = byte.MaxValue;
        if (isFilled && isStroked)
        {
            group = Alpha(style.Opacity);
        }
        else
        {
            fillAlpha *= style.Opacity;
            strokeAlpha *= style.Opacity;
            isFilled = Rounded(fillAlpha) > 0;
            isStroked = Rounded(strokeAlpha) > 0;
        }

        if (group == 0 || (!isFilled && !isStroked))
        {
            return;
        }

        var path = Geometry(element);
        if (path.Verbs.Count == 0)
        {
            return;
        }

        _verbs += path.Verbs.Count;
        foreach (var point in path.Points)
        {
            if (!matrix.Apply(point).IsFinite)
            {
                return;
            }
        }

        SvgStroke? pen = null;
        if (isStroked)
        {
            if (!matrix.IsUniformScale)
            {
                report.UnevenStroke();
            }

            if (style.Dashes.Lengths.Count > 0)
            {
                CountDashes(path, matrix, style.Dashes, style.StrokeWidth, style.Cap);
                if (element["pathLength"] is not null)
                {
                    report.Unsupported("pathLength");
                }
            }

            pen = new SvgStroke(style.StrokeWidth, style.Cap, style.Join, style.MiterLimit, style.Dashes.Lengths, style.DashOffset);
        }

        var shape = new SvgShape(
            path.Verbs,
            path.Points,
            matrix,
            isFilled ? WithAlpha(fill, fillAlpha) : Color.Transparent,
            style.EvenOdd,
            isStroked ? WithAlpha(stroke, strokeAlpha) : Color.Transparent,
            pen);
        into.Add(group == 255 ? shape : new SvgGroup(group, [shape]));
    }

    private static Color Resolve(SvgPaint paint, SvgStyle style) => paint.Kind switch
    {
        SvgPaintKind.Color => paint.Color,
        SvgPaintKind.CurrentColor => style.Color,
        _ => default,
    };

    private static byte Rounded(double alpha) => (byte)Math.Round(alpha, MidpointRounding.AwayFromZero);

    private static byte Alpha(double opacity) => Rounded(opacity * 255);

    private static Color WithAlpha(Color color, double alpha) => Color.FromRgb(color.Red, color.Green, color.Blue, Rounded(alpha));

    private SvgMatrix Transform(SvgElement element)
    {
        if (element["transform"] is not { } text || text.AsSpan().Trim() is "none")
        {
            return SvgMatrix.Identity;
        }

        if (!SvgMatrix.TryParse(text, out var matrix))
        {
            report.Unsupported("transform", " value");
        }

        return matrix;
    }

    // The outline of a shape element, within the commands that are left.
    private SvgPath Geometry(SvgElement element)
    {
        var path = new SvgPath(MaxVerbs - _verbs);
        var (width, height) = (_styles.ViewWidth, _styles.ViewHeight);
        try
        {
            switch (element.Name)
            {
                case "path":
                    if (element["d"] is { } d && d.Trim() != "none" && !SvgPathData.Parse(d, path))
                    {
                        report.Unsupported("d", " value");
                    }

                    break;
                case "rect":
                    path.AddRect(
                        Coordinate(element, "x", width),
                        Coordinate(element, "y", height),
                        Size(element, "width", width) ?? 0,
                        Size(element, "height", height) ?? 0,
                        Size(element, "rx", width),
                        Size(element, "ry", height));
                    break;
                case "circle":
                    var r = Size(element, "r", _styles.Diagonal) ?? 0;
                    path.AddEllipse(Coordinate(element, "cx", width), Coordinate(element, "cy", height), r, r);
                    break;
                case "ellipse":
                    var across = Size(element, "rx", width);
                    var down = Size(element, "ry", height);
                    path.AddEllipse(
                        Coordinate(element, "cx", width), Coordinate(element, "cy", height), across ?? down ?? 0, down ?? across ?? 0);
                    break;
                case "line":
                    path.MoveTo(Coordinate(element, "x1", width), Coordinate(element, "y1", height));
                    path.LineTo(Coordinate(element, "x2", width), Coordinate(element, "y2", height));
                    break;
                default:
                    Points(element, path);
                    break;
            }
        }
        catch (SvgPathLimitException)
        {
            throw new HattatImageException("The paths of the SVG have more than 1,000,000 commands.");
        }

        return path;
    }

    // The list of a polyline or a polygon, drawn to where it breaks.
    private void Points(SvgElement element, SvgPath path)
    {
        var scanner = new SvgScanner(element["points"]);
        scanner.SkipSpace();
        var first = true;
        while (!scanner.AtEnd)
        {
            if (!scanner.TryNumber(out var x))
            {
                report.Unsupported("points", " value");
                break;
            }

            scanner.SkipSeparator();
            if (!scanner.TryNumber(out var y))
            {
                report.Unsupported("points", " value");
                break;
            }

            if (first)
            {
                path.MoveTo(x, y);
                first = false;
            }
            else
            {
                path.LineTo(x, y);
            }

            scanner.SkipSpace();
            if (scanner.TrySkip(','))
            {
                scanner.SkipSpace();
                if (scanner.AtEnd)
                {
                    report.Unsupported("points", " value");
                }
            }
        }

        if (element.Name == "polygon")
        {
            path.Close();
        }
    }

    private double Coordinate(SvgElement element, string name, double percentOf) => Length(element[name], name, percentOf) ?? 0;

    // A width, a height or a radius: none below 0, and "auto" or nothing for one that is not given.
    private double? Size(SvgElement element, string name, double percentOf)
    {
        var text = element[name];
        if (text is null || text.Trim() == "auto")
        {
            return null;
        }

        var value = Length(text, name, percentOf);
        if (value < 0)
        {
            report.Unsupported(name, " value");
            return null;
        }

        return value;
    }

    // A length of an attribute; null when it is not given or cannot be read, which is reported.
    private double? Length(string? text, string name, double percentOf)
    {
        if (text is null)
        {
            return null;
        }

        if (SvgLengths.TryParse(text, percentOf, out var value, out var unit))
        {
            return value;
        }

        if (unit is null)
        {
            report.Unsupported(name, " value");
        }
        else
        {
            report.Unsupported(unit, " unit");
        }

        return null;
    }

    // Each dash and gap of the pattern counts once at least for a shape that has it, so that what is made for every shape is limited too.
    private void CountDashes(SvgPath path, SvgMatrix matrix, SvgDashes dashes, double width, StrokeCap cap)
    {
        var length = 0.0;
        var (start, at) = (default(SvgPoint), default(SvgPoint));
        var next = 0;
        foreach (var verb in path.Verbs)
        {
            if (verb == PathVerb.Close)
            {
                length += Distance(at, start);
                at = start;
                continue;
            }

            for (var i = verb == PathVerb.Cubic ? 3 : 1; i > 0; i--)
            {
                var point = matrix.Apply(path.Points[next++]);
                if (verb == PathVerb.Move)
                {
                    start = point;
                }
                else
                {
                    length += Distance(at, point);
                }

                at = point;
            }
        }

        // The pattern is in the units of the shape, and the length is that after the transform.
        var pattern = dashes.Sum * matrix.ScaleFactor;
        var segments = dashes.Lengths.Count * Math.Max(1, length / pattern);
        _dashes += segments;

        // A sum that is not a number is one too many as well.
        if (!(_dashes <= MaxDashes))
        {
            throw new HattatImageException("The SVG has too many dashes: the lines are far longer than their dash patterns.");
        }

        var side = Math.Max(_styles.ViewWidth, _styles.ViewHeight);
        var across = width * matrix.ScaleFactor;
        _stacked += SvgDashStacks.Weight(segments, length, pattern, across, side, SvgDashStacks.FreeOverlap);
        _cost += SvgDashStacks.Cost(segments, length, across, side, cap);
        if (!(_stacked <= MaxStacked && _cost <= MaxCost))
        {
            throw new HattatImageException("The SVG has too many dashes over each other: the lines are far wider than their dash patterns.");
        }
    }

    private static double Distance(SvgPoint from, SvgPoint to) => double.Hypot(to.X - from.X, to.Y - from.Y);

    private void Report(List<(string Name, string Suffix)> problems)
    {
        foreach (var (name, suffix) in problems)
        {
            report.Unsupported(name, suffix);
        }
    }

    // The size of the drawing, its view box, and whether it shows nothing.
    private (double Width, double Height, SvgViewBox ViewBox, bool Empty) Sizes(SvgElement root)
    {
        var width = RootLength(root["width"], "width");
        var height = RootLength(root["height"], "height");
        var box = ViewBox(root["viewBox"]);
        var empty = width == 0 || height == 0 || box is { Width: 0 } || box is { Height: 0 };

        var ratio = box is { Width: > 0, Height: > 0 } view ? view.Height / view.Width : (double?)null;
        var across = width ?? (height is { } h && ratio is { } r ? h / r : box?.Width ?? 300);
        var down = height ?? (width is { } w && ratio is { } s ? w * s : box?.Height ?? 150);
        if (empty)
        {
            (across, down) = (Math.Max(across, 1), Math.Max(down, 1));
        }

        if (!(across > 0 && down > 0 && across <= MaxSize && down <= MaxSize))
        {
            throw new HattatImageException("The size of the SVG is out of range.");
        }

        return (across, down, empty || box is null ? new SvgViewBox(0, 0, across, down) : box.Value, empty);
    }

    // The width or height of the root; a percentage says nothing about a size, and is left out silently.
    private double? RootLength(string? text, string name)
    {
        if (text is null || text.AsSpan().TrimEnd().EndsWith("%", StringComparison.Ordinal) || text.Trim() == "auto")
        {
            return null;
        }

        var value = Length(text, name, 0);
        if (value < 0)
        {
            throw new HattatImageException($"The {name} of the SVG is below 0.");
        }

        return value;
    }

    private SvgViewBox? ViewBox(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var scanner = new SvgScanner(text);
        Span<double> numbers = stackalloc double[4];
        scanner.SkipSpace();
        for (var i = 0; i < numbers.Length; i++)
        {
            if (i > 0)
            {
                scanner.SkipSeparator();
            }

            if (!scanner.TryNumber(out numbers[i]))
            {
                report.Unsupported("viewBox", " value");
                return null;
            }
        }

        scanner.SkipSpace();
        if (!scanner.AtEnd)
        {
            report.Unsupported("viewBox", " value");
            return null;
        }

        if (numbers[2] < 0 || numbers[3] < 0)
        {
            throw new HattatImageException("The viewBox of the SVG has a width or a height below 0.");
        }

        return new SvgViewBox(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    private SvgAspect Aspect(string? text)
    {
        if (text is null)
        {
            return SvgAspect.Default;
        }

        var words = text.Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var next = words is ["defer", ..] ? 1 : 0;
        var rest = words.Length - next;
        if (rest is 1 or 2 && (rest == 1 || words[next + 1] is "meet" or "slice"))
        {
            var slice = rest == 2 && words[next + 1] == "slice";
            var align = words[next];
            if (align == "none")
            {
                return new SvgAspect(true, SvgAlignment.Mid, SvgAlignment.Mid, false);
            }

            if (align is ['x', _, _, _, 'Y', _, _, _] && Alignment(align[1..4]) is { } x && Alignment(align[5..]) is { } y)
            {
                return new SvgAspect(false, x, y, slice);
            }
        }

        report.Unsupported("preserveAspectRatio", " value");
        return SvgAspect.Default;
    }

    private static SvgAlignment? Alignment(string word) => word switch
    {
        "Min" => SvgAlignment.Min,
        "Mid" => SvgAlignment.Mid,
        "Max" => SvgAlignment.Max,
        _ => null,
    };
}
