using Toykhan.Hattat.Documents;

namespace Toykhan.Hattat.Svg;

/// <summary>A point of a drawing, in the units of the drawing.</summary>
internal readonly record struct SvgPoint(double X, double Y)
{
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);
}

/// <summary>A path would have more verbs than it was given room for.</summary>
internal sealed class SvgPathLimitException : Exception;

/// <summary>
/// The outline of a shape of a drawing, in the units of the drawing: its verbs, and the points that they take, as <see cref="PathVerb"/> says. A
/// subpath is written when something is drawn in it, so that a move that nothing follows leaves nothing; a close right after a move is written, and
/// so is a line of no length, because a round or square end of a stroke draws a dot there.
/// </summary>
/// <param name="maxVerbs">The most verbs that the path may have; one more throws <see cref="SvgPathLimitException"/>.</param>
internal sealed class SvgPath(int maxVerbs = int.MaxValue)
{
    // How far the control points of a cubic curve for a quarter of an ellipse are from its ends, as a share of the radius: 4/3 * tan(pi/8).
    private const double Quarter = 0.5522847498307936;

    private readonly List<PathVerb> _verbs = [];
    private readonly List<SvgPoint> _points = [];

    // Where the subpath that is being made starts; after a close, the one that a line would start from there.
    private SvgPoint _start;

    // Whether the subpath has been written and not closed, and whether a move to its start has been asked for and not yet written.
    private bool _open;
    private bool _moved;

    public IReadOnlyList<PathVerb> Verbs => _verbs;

    public IReadOnlyList<SvgPoint> Points => _points;

    public void MoveTo(double x, double y)
    {
        _start = new SvgPoint(x, y);
        _open = false;
        _moved = true;
    }

    public void LineTo(double x, double y)
    {
        Open();
        Add(PathVerb.Line);
        _points.Add(new SvgPoint(x, y));
    }

    public void CubicTo(double x1, double y1, double x2, double y2, double x, double y)
    {
        Open();
        Add(PathVerb.Cubic);
        _points.Add(new SvgPoint(x1, y1));
        _points.Add(new SvgPoint(x2, y2));
        _points.Add(new SvgPoint(x, y));
    }

    /// <summary>Closes the subpath, or writes the move that nothing followed with a close; a subpath that is closed already stays as it is.</summary>
    public void Close()
    {
        if (!_open && !_moved)
        {
            return;
        }

        Open();
        Add(PathVerb.Close);
        _open = false;
    }

    /// <summary>
    /// Adds the outline of a <c>rect</c>, clockwise from the left end of its top side. A radius that is not given, or is below 0, is that of the
    /// other one; each is at most half of its side; corners are sharp when a radius is 0. A rectangle without a width and a height above 0, or one
    /// whose far corner is not finite, adds nothing.
    /// </summary>
    public void AddRect(double x, double y, double width, double height, double? rx = null, double? ry = null)
    {
        var (right, bottom) = (x + width, y + height);
        if (!(width > 0 && height > 0 && double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(right) && double.IsFinite(bottom)))
        {
            return;
        }

        var across = rx >= 0 ? rx : null;
        var down = ry >= 0 ? ry : null;
        var cornerX = Math.Min(across ?? down ?? 0, width / 2);
        var cornerY = Math.Min(down ?? across ?? 0, height / 2);
        if (!(cornerX > 0 && cornerY > 0))
        {
            MoveTo(x, y);
            LineTo(right, y);
            LineTo(right, bottom);
            LineTo(x, bottom);
            Close();
            return;
        }

        var (handleX, handleY) = (Quarter * cornerX, Quarter * cornerY);
        var (innerLeft, innerTop, innerRight, innerBottom) = (x + cornerX, y + cornerY, right - cornerX, bottom - cornerY);

        // A side that the two corners fill has no straight part.
        var hasAcross = cornerX < width / 2;
        var hasDown = cornerY < height / 2;
        MoveTo(innerLeft, y);
        if (hasAcross)
        {
            LineTo(innerRight, y);
        }

        CubicTo(innerRight + handleX, y, right, innerTop - handleY, right, innerTop);
        if (hasDown)
        {
            LineTo(right, innerBottom);
        }

        CubicTo(right, innerBottom + handleY, innerRight + handleX, bottom, innerRight, bottom);
        if (hasAcross)
        {
            LineTo(innerLeft, bottom);
        }

        CubicTo(innerLeft - handleX, bottom, x, innerBottom + handleY, x, innerBottom);
        if (hasDown)
        {
            LineTo(x, innerTop);
        }

        CubicTo(x, innerTop - handleY, innerLeft - handleX, y, innerLeft, y);
        Close();
    }

    /// <summary>
    /// Adds the outline of an ellipse, as four curves from its right end, first downwards (the direction in which SVG draws a <c>circle</c>, which
    /// the dashes of a stroke follow). An ellipse without radii above 0, or one whose ends are not finite, adds nothing.
    /// </summary>
    public void AddEllipse(double cx, double cy, double rx, double ry)
    {
        var (left, top, right, bottom) = (cx - rx, cy - ry, cx + rx, cy + ry);
        if (!(rx > 0 && ry > 0 && double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(right) && double.IsFinite(bottom)))
        {
            return;
        }

        var (handleX, handleY) = (Quarter * rx, Quarter * ry);
        MoveTo(right, cy);
        CubicTo(right, cy + handleY, cx + handleX, bottom, cx, bottom);
        CubicTo(cx - handleX, bottom, left, cy + handleY, left, cy);
        CubicTo(left, cy - handleY, cx - handleX, top, cx, top);
        CubicTo(cx + handleX, top, right, cy - handleY, right, cy);
        Close();
    }

    /// <summary>
    /// Takes every point of the path, and the one that it would go on from, through the matrix. False when a point is no longer finite: the path
    /// cannot be drawn then.
    /// </summary>
    public bool Transform(SvgMatrix matrix)
    {
        var finite = true;
        for (var i = 0; i < _points.Count; i++)
        {
            _points[i] = matrix.Apply(_points[i]);
            finite &= _points[i].IsFinite;
        }

        _start = matrix.Apply(_start);
        return finite;
    }

    // Writes the move of the subpath that something is about to be drawn in.
    private void Open()
    {
        if (_open)
        {
            return;
        }

        Add(PathVerb.Move);
        _points.Add(_start);
        _open = true;
        _moved = false;
    }

    private void Add(PathVerb verb)
    {
        if (_verbs.Count >= maxVerbs)
        {
            throw new SvgPathLimitException();
        }

        _verbs.Add(verb);
    }
}
