namespace Toykhan.Hattat.Svg;

/// <summary>
/// How much of the edges of one path is in each row of the visible part of the page: its height is cut into bands, and an edge adds to each band what
/// it has of its height. Edges that are piled up are found wherever the other points of the path are. An edge is added in constant time, and the
/// bands are read once for a path. One object is used for one path after the other.
/// </summary>
internal sealed class SvgRows
{
    // A band is as high as a row of pixels of an image of 96 dots to the inch (48 units), and higher only where the visible part has more of those
    // than the most that are made: a page taller than any paper size.
    private const double Row = 48;
    private const int MostBands = 4096;

    private readonly double _top;
    private readonly double _bottom;
    private readonly double _band;

    // What an edge has of the bands where it starts and ends, and how many edges start or stop going through a whole band there.
    private readonly double[] _part;
    private readonly double[] _whole;
    private int _first = int.MaxValue;
    private int _last = -1;

    /// <param name="top">The top of the visible part.</param>
    /// <param name="bottom">The bottom of the visible part; not above the top.</param>
    public SvgRows(double top, double bottom)
    {
        _top = top;
        _bottom = bottom;
        _band = Math.Max(Row, (bottom - top) / MostBands);

        // The band of the bottom itself is one of them, and one more takes the end of the last edge.
        var count = (int)(Math.Max(bottom - top, 0) / _band) + 2;
        _part = new double[count];
        _whole = new double[count];
    }

    /// <summary>
    /// The highest and the lowest height that has been added, within the visible part; the largest and the smallest number when none has. The tests
    /// hold them against what the renderer draws.
    /// </summary>
    public (double Top, double Bottom) Reached { get; private set; } = (double.MaxValue, double.MinValue);

    /// <summary>Adds what of an edge between two heights is in the visible part, as many times as said.</summary>
    public void Add(double from, double to, double times)
    {
        var upper = Math.Clamp(Math.Min(from, to), _top, _bottom) - _top;
        var lower = Math.Clamp(Math.Max(from, to), _top, _bottom) - _top;
        if (!(lower > upper))
        {
            return;
        }

        Reached = (Math.Min(Reached.Top, upper + _top), Math.Max(Reached.Bottom, lower + _top));
        var (start, end) = ((int)(upper / _band), (int)(lower / _band));
        _first = Math.Min(_first, start);
        _last = Math.Max(_last, end);
        if (start == end)
        {
            _part[start] += (lower - upper) * times;
            return;
        }

        _part[start] += (((start + 1) * _band) - upper) * times;
        _part[end] += (lower - (end * _band)) * times;
        _whole[start + 1] += times;
        _whole[end] -= times;
    }

    /// <summary>
    /// Gives the sum of the heights that were added, and the sum over the bands of the square of what each has, divided by the height of a band; the
    /// object is then empty again.
    /// </summary>
    public (double Sum, double Square) Take()
    {
        var (sum, square, through) = (0.0, 0.0, 0.0);
        for (var i = _first; i <= _last; i++)
        {
            through += _whole[i];
            var rows = _part[i] + (through * _band);
            sum += rows;
            square += rows * rows / _band;
            _part[i] = 0;
            _whole[i] = 0;
        }

        (_first, _last) = (int.MaxValue, -1);
        return (sum, square);
    }
}
