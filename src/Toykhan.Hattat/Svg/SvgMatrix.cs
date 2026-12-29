namespace Toykhan.Hattat.Svg;

/// <summary>
/// An affine transform of SVG, which takes (x, y) to (Ax + Cy + E, Bx + Dy + F): the numbers of <c>matrix(a b c d e f)</c>. The default value is the
/// matrix of zeros, not <see cref="Identity"/>.
/// </summary>
internal readonly record struct SvgMatrix(double A, double B, double C, double D, double E, double F)
{
    // How far from each other the two axes may be in length, and from a right angle, for the scale to be taken as uniform: a part of the length.
    private const double Tolerance = 1e-6;

    public static SvgMatrix Identity => new(1, 0, 0, 1, 0, 0);

    private bool IsFinite =>
        double.IsFinite(A) && double.IsFinite(B) && double.IsFinite(C) && double.IsFinite(D) && double.IsFinite(E) && double.IsFinite(F);

    // The largest of the four numbers that turn and stretch, without its sign.
    private double Largest => Math.Max(Math.Max(Math.Abs(A), Math.Abs(B)), Math.Max(Math.Abs(C), Math.Abs(D)));

    /// <summary>
    /// Whether the matrix stretches every direction alike, so that a circle stays a circle: it may turn, mirror and move as well. The width of a
    /// stroke can then be taken through it.
    /// </summary>
    public bool IsUniformScale
    {
        get
        {
            var largest = Largest;
            if (largest == 0)
            {
                return true;
            }

            // Divided by the largest number first, so that no square passes the largest or the smallest number.
            var (a, b, c, d) = (A / largest, B / largest, C / largest, D / largest);
            var (first, second) = (double.Hypot(a, b), double.Hypot(c, d));
            return Math.Abs(first - second) <= Tolerance * Math.Max(first, second)
                && Math.Abs((a * c) + (b * d)) <= Tolerance * first * second;
        }
    }

    /// <summary>
    /// The difference between the largest and the smallest factor by which the matrix stretches a direction: 0 when it stretches all alike.
    /// </summary>
    public double Spread => Math.Min(double.Hypot(A + D, B - C), double.Hypot(A - D, B + C));

    /// <summary>The root of the factor by which the matrix changes an area: the scale of a uniform one.</summary>
    public double ScaleFactor
    {
        get
        {
            var largest = Largest;
            return largest == 0
                ? 0
                : largest * Math.Sqrt(Math.Abs((A / largest * (D / largest)) - (B / largest * (C / largest))));
        }
    }

    /// <summary>The matrix that applies <paramref name="inner"/> first and then <paramref name="outer"/>.</summary>
    public static SvgMatrix operator *(SvgMatrix outer, SvgMatrix inner) => new(
        (outer.A * inner.A) + (outer.C * inner.B),
        (outer.B * inner.A) + (outer.D * inner.B),
        (outer.A * inner.C) + (outer.C * inner.D),
        (outer.B * inner.C) + (outer.D * inner.D),
        (outer.A * inner.E) + (outer.C * inner.F) + outer.E,
        (outer.B * inner.E) + (outer.D * inner.F) + outer.F);

    public SvgPoint Apply(SvgPoint point) => new((A * point.X) + (C * point.Y) + E, (B * point.X) + (D * point.Y) + F);

    /// <summary>
    /// Reads the value of a <c>transform</c> attribute: <c>matrix</c>, <c>translate</c>, <c>scale</c>, <c>rotate</c>, <c>skewX</c> and <c>skewY</c>,
    /// applied from the last to the first. An empty list is <see cref="Identity"/>. False, with <paramref name="matrix"/> the identity, when a part
    /// of the list is broken or the numbers of the matrix are not finite: no part of the list counts then.
    /// </summary>
    public static bool TryParse(string text, out SvgMatrix matrix)
    {
        matrix = Identity;
        var scanner = new SvgScanner(text);
        var all = Identity;
        scanner.SkipSpace();
        Span<double> numbers = stackalloc double[6];
        while (!scanner.AtEnd)
        {
            if (!TryTransform(ref scanner, numbers, out var one))
            {
                return false;
            }

            all *= one;

            // Commas stand between two transforms only, not after the last one.
            var comma = false;
            scanner.SkipSpace();
            while (scanner.TrySkip(','))
            {
                comma = true;
                scanner.SkipSpace();
            }

            if (comma && scanner.AtEnd)
            {
                return false;
            }
        }

        if (!all.IsFinite)
        {
            return false;
        }

        matrix = all;
        return true;
    }

    private static bool TryTransform(ref SvgScanner scanner, scoped Span<double> numbers, out SvgMatrix matrix)
    {
        matrix = Identity;
        var kind = ReadName(ref scanner);
        scanner.SkipSpace();
        if (kind == Kind.None || !scanner.TrySkip('('))
        {
            return false;
        }

        scanner.SkipSpace();
        var count = 0;
        while (!scanner.TrySkip(')'))
        {
            if (count > 0)
            {
                scanner.SkipSeparator();
            }

            if (count == numbers.Length || !scanner.TryNumber(out numbers[count]))
            {
                return false;
            }

            count++;
            scanner.SkipSpace();
        }

        switch (kind)
        {
            case Kind.Matrix when count == 6:
                matrix = new SvgMatrix(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5]);
                return true;
            case Kind.Translate when count is 1 or 2:
                matrix = new SvgMatrix(1, 0, 0, 1, numbers[0], count == 2 ? numbers[1] : 0);
                return true;
            case Kind.Scale when count is 1 or 2:
                matrix = new SvgMatrix(numbers[0], 0, 0, count == 2 ? numbers[1] : numbers[0], 0, 0);
                return true;
            case Kind.Rotate when count is 1 or 3:
                var (sin, cos) = Math.SinCos(numbers[0] % 360 * Math.PI / 180);
                var turn = new SvgMatrix(cos, sin, -sin, cos, 0, 0);
                matrix = count == 1
                    ? turn
                    : new SvgMatrix(1, 0, 0, 1, numbers[1], numbers[2]) * turn * new SvgMatrix(1, 0, 0, 1, -numbers[1], -numbers[2]);
                return true;
            case Kind.SkewX when count == 1:
                matrix = new SvgMatrix(1, 0, Math.Tan(numbers[0] % 180 * Math.PI / 180), 1, 0, 0);
                return true;
            case Kind.SkewY when count == 1:
                matrix = new SvgMatrix(1, Math.Tan(numbers[0] % 180 * Math.PI / 180), 0, 1, 0, 0);
                return true;
            default:
                return false;
        }
    }

    private static Kind ReadName(ref SvgScanner scanner)
    {
        // The longest of the names has nine letters; one more letter is enough to tell that a word is none of them.
        Span<char> name = stackalloc char[10];
        var length = 0;
        while (length < name.Length && char.IsAsciiLetter(scanner.Current))
        {
            name[length++] = scanner.Current;
            scanner.Advance();
        }

        return name[..length] switch
        {
            "matrix" => Kind.Matrix,
            "translate" => Kind.Translate,
            "scale" => Kind.Scale,
            "rotate" => Kind.Rotate,
            "skewX" => Kind.SkewX,
            "skewY" => Kind.SkewY,
            _ => Kind.None,
        };
    }

    private enum Kind
    {
        None,
        Matrix,
        Translate,
        Scale,
        Rotate,
        SkewX,
        SkewY,
    }
}
