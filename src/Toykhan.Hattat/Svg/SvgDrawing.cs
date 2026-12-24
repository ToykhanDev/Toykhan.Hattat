using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Svg;

/// <summary>The part of the units of a drawing that is shown: the value of <c>viewBox</c>.</summary>
internal readonly record struct SvgViewBox(double X, double Y, double Width, double Height);

/// <summary>Where the view box stands along one direction of what it is put in, when their proportions differ.</summary>
internal enum SvgAlignment : byte
{
    Min,
    Mid,
    Max,
}

/// <summary>
/// The value of <c>preserveAspectRatio</c>: <paramref name="None"/> stretches the view box to what it is put in, and the other three say nothing
/// then. Otherwise the proportions are kept: the whole view box is seen, or, with <paramref name="Slice"/>, the whole of what it is put in is filled.
/// </summary>
internal readonly record struct SvgAspect(bool None, SvgAlignment X, SvgAlignment Y, bool Slice)
{
    /// <summary><c>xMidYMid meet</c>, the value of a drawing that says nothing.</summary>
    public static SvgAspect Default => new(false, SvgAlignment.Mid, SvgAlignment.Mid, false);
}

/// <summary>
/// What the dashes of wide lines cost: each dash is painted on every row of its line, so that wide dashed lines take time that the number of dashes
/// does not tell, and more so when their patterns are far shorter than their width. Both the reading and the placing count it.
/// </summary>
internal static class SvgDashStacks
{
    /// <summary>
    /// The most dashes over each other that the tighter of the two limits counts as nothing: up to here they count in the wider one only.
    /// </summary>
    public const double FreeOverlap = 128;

    // A round end is two curves, which are several times as much work to fill as the flat end of a dash.
    private const double RoundCost = 4;

    /// <summary>
    /// The number of the dashes times the width of the line (no more than its length), as a part of <paramref name="side"/>, and four times that for
    /// round ends. All lengths are in the same unit.
    /// </summary>
    public static double Cost(double segments, double length, double width, double side, StrokeCap cap) =>
        segments * Math.Min(width, length) / side * (cap == StrokeCap.Round ? RoundCost : 1);

    /// <summary>
    /// The number of the dashes times the width of the line (no more than its length), as a part of <paramref name="side"/>, when more than
    /// <paramref name="freeOverlap"/> patterns lie within that width; 0 otherwise. All are in the same unit.
    /// </summary>
    public static double Weight(double segments, double length, double pattern, double width, double side, double freeOverlap)
    {
        var across = Math.Min(width, length);
        return across / pattern > freeOverlap ? segments * across / side : 0;
    }
}

/// <summary>A part of a drawing: a shape or a group.</summary>
internal abstract class SvgNode;

/// <summary>
/// Parts that are drawn as one. <paramref name="alpha"/> is how opaque the group is as a whole, 255 as it is: the parts are drawn over each other
/// first and the result is then faded. A group with an alpha of 0 or without parts is not in a tree; only the root may have no parts.
/// </summary>
internal sealed class SvgGroup(byte alpha, IReadOnlyList<SvgNode> children) : SvgNode
{
    public byte Alpha { get; } = alpha;

    public IReadOnlyList<SvgNode> Children { get; } = children;
}

/// <summary>
/// The pen of a shape, in the units of the shape (before its transform). The dashes are the lengths of a dash, a gap, a dash, and so on: none for a
/// solid line, or an even number of them, none below 0 and their sum above 0.
/// </summary>
internal sealed class SvgStroke(
    double width, StrokeCap cap, StrokeJoin join, double miterLimit, IReadOnlyList<double> dashes, double dashOffset)
{
    public double Width { get; } = width;

    public StrokeCap Cap { get; } = cap;

    public StrokeJoin Join { get; } = join;

    public double MiterLimit { get; } = miterLimit;

    public IReadOnlyList<double> Dashes { get; } = dashes;

    public double DashOffset { get; } = dashOffset;
}

/// <summary>
/// A shape: the outline that <paramref name="verbs"/> and <paramref name="points"/> give in the units of the shape, which
/// <paramref name="transform"/> takes to the units of the view box. It has something to see: a paint that cannot be seen is
/// <see cref="Color.Transparent"/>, and a shape whose line cannot be seen has no <paramref name="stroke"/>. Every point is finite after the
/// transform, and the transform does not take the plane to a line or a point. The lists are not changed after the drawing is read: what places a
/// shape applies the transform to each point as it reads it.
/// </summary>
internal sealed class SvgShape(
    IReadOnlyList<PathVerb> verbs,
    IReadOnlyList<SvgPoint> points,
    SvgMatrix transform,
    Color fill,
    bool evenOdd,
    Color strokeColor,
    SvgStroke? stroke)
    : SvgNode
{
    public IReadOnlyList<PathVerb> Verbs { get; } = verbs;

    public IReadOnlyList<SvgPoint> Points { get; } = points;

    public SvgMatrix Transform { get; } = transform;

    public Color Fill { get; } = fill;

    public bool EvenOdd { get; } = evenOdd;

    public Color StrokeColor { get; } = strokeColor;

    public SvgStroke? Stroke { get; } = stroke;
}

/// <summary>
/// A drawing that has been read from an SVG file. It does not change, so it may be used by many threads.
/// <paramref name="width"/> and <paramref name="height"/> are its size in CSS pixels, above 0, finite and at most 10^9 (a drawing that says it has
/// none is empty and counts as at least one pixel). <paramref name="viewBox"/> has a width and a height above 0 even then.
/// </summary>
internal sealed class SvgDrawing(
    double width, double height, SvgViewBox viewBox, SvgAspect aspect, SvgGroup root, IReadOnlyList<HattatWarning> warnings)
{
    public double Width { get; } = width;

    public double Height { get; } = height;

    public SvgViewBox ViewBox { get; } = viewBox;

    public SvgAspect Aspect { get; } = aspect;

    public SvgGroup Root { get; } = root;

    /// <summary>What the file has that is not drawn, one warning for each feature.</summary>
    public IReadOnlyList<HattatWarning> Warnings { get; } = warnings;
}
