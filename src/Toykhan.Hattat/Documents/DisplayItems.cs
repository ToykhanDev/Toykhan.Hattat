using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Documents;

/// <summary>
/// One thing to draw on a page. The coordinates of every item count from the top left corner of the page (not of the content area:
/// the margin is added), grow to the right and downward, and are whole numbers of 1/64 of a point. A position that a number cannot
/// hold stops at the largest or the smallest number.
/// </summary>
internal abstract record DisplayItem;

/// <summary>
/// The glyphs of one run of a line, drawn with the left end of the run at <paramref name="XFixed"/> on the baseline at
/// <paramref name="BaselineYFixed"/>; the positions of the glyphs inside the run are those of <paramref name="Run"/>. The text of the run
/// (<see cref="GlyphRun.Utf8Text"/>, with the clusters that are places in it) is the text that the file carries for the glyphs: the text of the
/// source that the run stands for, without U+0000, and not the text that the shaper was given (see <see cref="RunText"/>). An item of the ellipsis
/// has the mark, which is in the text of no source.
/// </summary>
internal sealed record GlyphRunItem(GlyphRun Run, int XFixed, int BaselineYFixed, Color Color) : DisplayItem;

/// <summary>
/// A straight line of a thickness between two points, with flat ends. It is visible: its colour is not fully transparent and its thickness is above
/// 0. The line is solid when <paramref name="DashFixed"/> and <paramref name="GapFixed"/> are 0. When both are above 0 it is made of dashes of that
/// length with gaps of that length between them, which start at the first point; the last dash ends at the second point.
/// </summary>
internal sealed record LineItem(
    int X1Fixed, int Y1Fixed, int X2Fixed, int Y2Fixed, int ThicknessFixed, Color Color, int DashFixed = 0, int GapFixed = 0) : DisplayItem;

/// <summary>
/// A rectangle. <paramref name="Stroke"/> is drawn inside the rectangle, so the rectangle does not grow with <paramref name="StrokeWidthFixed"/>. The
/// item has something to see: a fill that is not fully transparent, or a stroke that is not fully transparent and has a width above 0. What cannot be seen
/// is not in it: a stroke that cannot be seen is <see cref="Color.Transparent"/> with a width of 0.
/// </summary>
internal sealed record RectItem(int XFixed, int YFixed, int WidthFixed, int HeightFixed, Color Fill, Color Stroke, int StrokeWidthFixed) : DisplayItem;

/// <summary>
/// An image in the box that its position and size give: <paramref name="Image"/> drawn as large as the box, which has the proportions of the image
/// already (the placement in the box that the page was given is done when the item is made). <paramref name="Grayscale"/> says that it is drawn in
/// grey tones, and <paramref name="Alpha"/> how opaque it is: 255 as it is. An image with an alpha of 0 cannot be seen and is not put in a list.
/// </summary>
internal sealed record ImageItem(
    DocumentImage Image, int XFixed, int YFixed, int WidthFixed, int HeightFixed, bool Grayscale, byte Alpha = 255) : DisplayItem;

/// <summary>A step of a path. It takes as many points of its shape as the comment on it says.</summary>
internal enum PathVerb : byte
{
    /// <summary>Starts a new subpath at a point. One point.</summary>
    Move,

    /// <summary>A straight line to a point. One point.</summary>
    Line,

    /// <summary>A cubic Bezier curve: two control points and the point where it ends. Three points.</summary>
    Cubic,

    /// <summary>A straight line back to where the subpath started, which closes it. No point.</summary>
    Close,
}

/// <summary>How the ends of the open subpaths and of the dashes of a stroke look. The order is that of PDF.</summary>
internal enum StrokeCap : byte
{
    /// <summary>Flat, at the end.</summary>
    Butt,

    /// <summary>A half circle around the end.</summary>
    Round,

    /// <summary>Flat, half of the width beyond the end.</summary>
    Square,
}

/// <summary>How the corners of a stroke look. The order is that of PDF.</summary>
internal enum StrokeJoin : byte
{
    /// <summary>The outer edges are carried on until they meet; a corner that would reach farther than the miter limit allows is cut off.</summary>
    Miter,

    /// <summary>Round.</summary>
    Round,

    /// <summary>Cut off.</summary>
    Bevel,
}

/// <summary>
/// The outline of a path: its verbs, and the points that they take, in the order of the verbs, as pairs of x and y in 1/64 pt, placed on the page. It
/// starts with <see cref="PathVerb.Move"/> and has exactly the points that its verbs take; a shape that does not is refused when it is made
/// (<see cref="ArgumentException"/>), so that what draws it can rely on it. The lists are not copied: who makes a shape does not change them
/// afterwards.
/// </summary>
internal sealed record PathShape(IReadOnlyList<PathVerb> Verbs, IReadOnlyList<int> Points)
{
    /// <summary>The steps.</summary>
    public IReadOnlyList<PathVerb> Verbs { get; } = Verbs ?? throw new ArgumentNullException(nameof(Verbs));

    /// <summary>The x and y of the points of the steps.</summary>
    public IReadOnlyList<int> Points { get; } = Fitting(Verbs, Points);

    private static IReadOnlyList<int> Fitting(IReadOnlyList<PathVerb> verbs, IReadOnlyList<int> points)
    {
        ArgumentNullException.ThrowIfNull(points, nameof(Points));
        if (verbs.Count == 0 || verbs[0] != PathVerb.Move)
        {
            throw new ArgumentException("A path starts with a move.", nameof(Verbs));
        }

        long coordinates = 0;
        foreach (var verb in verbs)
        {
            coordinates += verb switch
            {
                PathVerb.Move or PathVerb.Line => 2,
                PathVerb.Cubic => 6,
                PathVerb.Close => 0,
                _ => throw new ArgumentException("A path has moves, lines, cubic curves and closes only.", nameof(Verbs)),
            };
        }

        return points.Count == coordinates
            ? points
            : throw new ArgumentException("The points of a path are those that its verbs take.", nameof(Points));
    }
}

/// <summary>
/// The pen of a path: the width of its line in 1/64 pt (0 draws nothing), its ends and corners, and the longest miter corner in widths of the line.
/// The dashes are the lengths of a dash, a gap, a dash, and so on, in 1/64 pt, along the outline: none for a solid line, or an even number of
/// lengths, none below 0 and at least one above 0; other lists are refused when the stroke is made (<see cref="ArgumentException"/>; who makes a
/// stroke repeats an odd list). <paramref name="DashOffsetFixed"/> is how far into the pattern the outline starts; below 0 it starts that far before
/// the pattern.
/// </summary>
internal sealed record PathStroke(
    int WidthFixed, StrokeCap Cap, StrokeJoin Join, double MiterLimit, IReadOnlyList<int> DashesFixed, int DashOffsetFixed)
{
    /// <summary>The lengths of the dashes and gaps, none for a solid line.</summary>
    public IReadOnlyList<int> DashesFixed { get; } = Paired(DashesFixed);

    private static IReadOnlyList<int> Paired(IReadOnlyList<int> dashes)
    {
        ArgumentNullException.ThrowIfNull(dashes, nameof(DashesFixed));
        return dashes.Count % 2 == 0 && dashes.All(length => length >= 0) && (dashes.Count == 0 || dashes.Any(length => length > 0))
            ? dashes
            : throw new ArgumentException("Dashes are pairs of a dash and a gap, none below 0 and at least one above 0.", nameof(DashesFixed));
    }
}

/// <summary>
/// A path, filled with <paramref name="Fill"/> and then stroked with <paramref name="StrokeColor"/> and <paramref name="Stroke"/>. The subpaths that
/// are not closed are filled as if they were. <paramref name="EvenOdd"/> says that a point is inside when a ray from it crosses the outline an odd
/// number of times; otherwise it is inside when the crossings in the two directions do not cancel. The item has something to see: a paint that cannot
/// be seen is <see cref="Color.Transparent"/>, and a path whose stroke cannot be seen has no <paramref name="Stroke"/>.
/// </summary>
internal sealed record PathItem(PathShape Shape, Color Fill, bool EvenOdd, Color StrokeColor, PathStroke? Stroke) : DisplayItem;

/// <summary>
/// Items that are drawn as one. When <paramref name="ClipXFixed"/> is not null, what they draw outside the rectangle of the four clip numbers is not
/// seen; when it is null, the other three are 0. <paramref name="Alpha"/> is how opaque the group is as a whole: the items are first drawn over each
/// other and the result is then faded, so that one item of the group does not show through another. A group with an alpha of 0 or without items
/// cannot be seen and is not put in a list. Groups may be in groups. A group has no <see cref="LinkItem"/>: links are of the page.
/// </summary>
internal sealed record GroupItem(
    int? ClipXFixed, int ClipYFixed, int ClipWidthFixed, int ClipHeightFixed, byte Alpha, IReadOnlyList<DisplayItem> Items) : DisplayItem;

/// <summary>
/// An area of the page that leads to <paramref name="Address"/> when it is chosen in a PDF. Nothing is drawn for it, and a page image has nothing of
/// it. It is an item of a page, not of a group.
/// </summary>
internal sealed record LinkItem(int XFixed, int YFixed, int WidthFixed, int HeightFixed, string Address) : DisplayItem;

/// <summary>The items of a list with those of its groups.</summary>
internal static class DisplayItemTree
{
    /// <summary>Every item, a group before its items, in the order in which they are drawn.</summary>
    public static IEnumerable<DisplayItem> All(IReadOnlyList<DisplayItem> items)
    {
        foreach (var item in items)
        {
            yield return item;
            if (item is GroupItem group)
            {
                foreach (var inner in All(group.Items))
                {
                    yield return inner;
                }
            }
        }
    }
}
