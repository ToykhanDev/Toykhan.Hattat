namespace Toykhan.Hattat.Svg;

/// <summary>The path data of SVG, the value of the <c>d</c> attribute.</summary>
internal static class SvgPathData
{
    /// <summary>
    /// Adds what the data draws to the path. False when the data has an error, which leaves in the path what is drawn before it, as SVG says: a
    /// letter that is no command, a command without all of its numbers, a number that is not finite (the sums of a relative command and the
    /// reflected control points included), or data that does not start with a move. A curve of the second degree and an arc are added as cubic
    /// curves. The text is read once, from the start to the end.
    /// </summary>
    /// <exception cref="SvgPathLimitException">The path has no room for more verbs.</exception>
    public static bool Parse(string d, SvgPath path)
    {
        var scanner = new SvgScanner(d);
        var pen = new Pen(path);
        var command = '\0';
        while (true)
        {
            scanner.SkipSpace();
            if (scanner.AtEnd)
            {
                return true;
            }

            var next = scanner.Current;
            if (IsCommand(next))
            {
                if (command == '\0' && next is not ('M' or 'm'))
                {
                    return false;
                }

                command = next;
                scanner.Advance();
                scanner.SkipSpace();
            }
            else
            {
                // More numbers of the command before, which a close does not take.
                if (command is '\0' or 'Z' or 'z')
                {
                    return false;
                }

                if (scanner.TrySkip(','))
                {
                    scanner.SkipSpace();
                }

                // The numbers that follow those of a move are those of a line.
                command = command switch { 'M' => 'L', 'm' => 'l', _ => command };
            }

            if (!pen.Draw(command, ref scanner))
            {
                return false;
            }
        }
    }

    private static bool IsCommand(char c) =>
        c is 'M' or 'm' or 'L' or 'l' or 'H' or 'h' or 'V' or 'v' or 'C' or 'c' or 'S' or 's' or 'Q' or 'q' or 'T' or 't' or 'A' or 'a' or 'Z' or 'z';

    // What the next segment depends on: the point where the pen is, where its subpath started, and the last control point of the curve before, which
    // a smooth curve of the same kind reflects.
    private sealed class Pen(SvgPath path)
    {
        private SvgPoint _at;
        private SvgPoint _start;
        private SvgPoint? _cubicControl;
        private SvgPoint? _quadraticControl;

        // Reads the numbers of one segment and adds it. Nothing is added unless all of them are read.
        public bool Draw(char command, ref SvgScanner scanner)
        {
            var origin = char.IsAsciiLetterLower(command) ? _at : default;
            SvgPoint? cubicControl = null;
            SvgPoint? quadraticControl = null;
            SvgPoint end;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    if (!TryPoint(ref scanner, origin, out end))
                    {
                        return false;
                    }

                    path.MoveTo(end.X, end.Y);
                    _start = end;
                    break;
                case 'L':
                    if (!TryPoint(ref scanner, origin, out end))
                    {
                        return false;
                    }

                    path.LineTo(end.X, end.Y);
                    break;
                case 'H':
                case 'V':
                    if (!scanner.TryNumber(out var along))
                    {
                        return false;
                    }

                    end = command is 'H' or 'h' ? new SvgPoint(origin.X + along, _at.Y) : new SvgPoint(_at.X, origin.Y + along);
                    if (!end.IsFinite)
                    {
                        return false;
                    }

                    path.LineTo(end.X, end.Y);
                    break;
                case 'C':
                    if (!TryPoint(ref scanner, origin, out var first) || !TryNextPoint(ref scanner, origin, out var second)
                        || !TryNextPoint(ref scanner, origin, out end))
                    {
                        return false;
                    }

                    path.CubicTo(first.X, first.Y, second.X, second.Y, end.X, end.Y);
                    cubicControl = second;
                    break;
                case 'S':
                    var reflected = Reflected(_cubicControl);
                    if (!reflected.IsFinite || !TryPoint(ref scanner, origin, out var control) || !TryNextPoint(ref scanner, origin, out end))
                    {
                        return false;
                    }

                    path.CubicTo(reflected.X, reflected.Y, control.X, control.Y, end.X, end.Y);
                    cubicControl = control;
                    break;
                case 'Q':
                    if (!TryPoint(ref scanner, origin, out var quadratic) || !TryNextPoint(ref scanner, origin, out end)
                        || !AddQuadratic(quadratic, end))
                    {
                        return false;
                    }

                    quadraticControl = quadratic;
                    break;
                case 'T':
                    var mirrored = Reflected(_quadraticControl);
                    if (!mirrored.IsFinite || !TryPoint(ref scanner, origin, out end) || !AddQuadratic(mirrored, end))
                    {
                        return false;
                    }

                    quadraticControl = mirrored;
                    break;
                case 'A':
                    if (!DrawArc(ref scanner, origin, out end))
                    {
                        return false;
                    }

                    break;
                default:
                    path.Close();
                    end = _start;
                    break;
            }

            _at = end;
            _cubicControl = cubicControl;
            _quadraticControl = quadraticControl;
            return true;
        }

        private static bool TryPoint(ref SvgScanner scanner, SvgPoint origin, out SvgPoint point)
        {
            point = default;
            if (!scanner.TryNumber(out var x))
            {
                return false;
            }

            scanner.SkipSeparator();
            if (!scanner.TryNumber(out var y))
            {
                return false;
            }

            point = new SvgPoint(origin.X + x, origin.Y + y);
            return point.IsFinite;
        }

        private static bool TryNextPoint(ref SvgScanner scanner, SvgPoint origin, out SvgPoint point)
        {
            scanner.SkipSeparator();
            return TryPoint(ref scanner, origin, out point);
        }

        // A flag of an arc is one character, so that the next number may follow it at once.
        private static bool TryFlag(ref SvgScanner scanner, out bool flag)
        {
            scanner.SkipSeparator();
            flag = scanner.Current == '1';
            return scanner.TrySkip('0') || scanner.TrySkip('1');
        }

        // The control point before, seen from the other side of the point where the pen is; that point itself when there is none.
        private SvgPoint Reflected(SvgPoint? control) =>
            control is { } c ? new SvgPoint((2 * _at.X) - c.X, (2 * _at.Y) - c.Y) : _at;

        // The cubic curve that is the curve of the second degree: its control points are two thirds of the way from each end to the one of the
        // quadratic curve. The thirds are taken before the sum, which cannot then pass the largest number on the way.
        private bool AddQuadratic(SvgPoint control, SvgPoint end)
        {
            const double TwoThirds = 2.0 / 3;
            var (x, y) = (TwoThirds * control.X, TwoThirds * control.Y);
            var first = new SvgPoint((_at.X / 3) + x, (_at.Y / 3) + y);
            var second = new SvgPoint((end.X / 3) + x, (end.Y / 3) + y);
            if (!first.IsFinite || !second.IsFinite)
            {
                return false;
            }

            path.CubicTo(first.X, first.Y, second.X, second.Y, end.X, end.Y);
            return true;
        }

        private bool DrawArc(ref SvgScanner scanner, SvgPoint origin, out SvgPoint end)
        {
            end = default;
            if (!scanner.TryNumber(out var rx))
            {
                return false;
            }

            scanner.SkipSeparator();
            if (!scanner.TryNumber(out var ry))
            {
                return false;
            }

            scanner.SkipSeparator();
            if (!scanner.TryNumber(out var rotation) || !TryFlag(ref scanner, out var large) || !TryFlag(ref scanner, out var sweep)
                || !TryNextPoint(ref scanner, origin, out end))
            {
                return false;
            }

            return AddArc(Math.Abs(rx), Math.Abs(ry), rotation, large, sweep, end);
        }

        // The arc from the point where the pen is, by the conversion to the centre of SVG 2, appendix B.2. The ellipse is taken as the unit circle
        // that is stretched by the radii and then turned; in it the two ends are a chord of the length 2h, so the arc takes 2 asin(h) or the rest of
        // the turn, and the centre is not needed: the points are placed from the start of the arc, which keeps them exact when the radii are far
        // larger than the arc.
        private bool AddArc(double rx, double ry, double rotation, bool large, bool sweep, SvgPoint end)
        {
            var from = _at;
            if (from == end)
            {
                return true;
            }

            var (sin, cos) = Math.SinCos(rotation % 360 * Math.PI / 180);
            var halfX = (from.X / 2) - (end.X / 2);
            var halfY = (from.Y / 2) - (end.Y / 2);
            var u = ((cos * halfX) + (sin * halfY)) / rx;
            var v = ((cos * halfY) - (sin * halfX)) / ry;
            var h = double.Hypot(u, v);

            // A radius of 0, or one so far from the length of the arc that the numbers give out, leaves a line.
            if (!(rx > 0 && ry > 0 && h > 0 && double.IsFinite(h)))
            {
                path.LineTo(end.X, end.Y);
                return true;
            }

            var (nx, ny) = (u / h, v / h);
            if (h > 1)
            {
                // Radii that are too small for the two ends are made as large as they need to be.
                (rx, ry, h) = (rx * h, ry * h, 1);
            }

            var k = Math.Sqrt((1 - h) * (1 + h));
            if (large == sweep)
            {
                k = -k;
            }

            var start = Math.Atan2((h * ny) + (k * nx), (h * nx) - (k * ny));
            var turn = 2 * Math.Asin(h);
            turn = large ? (2 * Math.PI) - turn : turn;
            turn = sweep ? turn : -turn;

            // Pieces of a quarter of a turn at most, with a little to spare, so that a half turn that the numbers make a hair longer is two pieces.
            var pieces = Math.Max(1, (int)Math.Ceiling((Math.Abs(turn) / (Math.PI / 2)) - 1e-6));
            var piece = turn / pieces;
            var handle = 4.0 / 3 * Math.Tan(piece / 4);

            // The point of the unit circle, as seen from the start of the arc, in the units of the drawing.
            SvgPoint Placed(double x, double y)
            {
                var (stretchedX, stretchedY) = (rx * x, ry * y);
                return new SvgPoint(from.X + (cos * stretchedX) - (sin * stretchedY), from.Y + (sin * stretchedX) + (cos * stretchedY));
            }

            // Where the circle is at an angle from the start of the arc, as seen from the start: by the sum formulas, which keep a small angle whole.
            (double X, double Y) Offset(double angle)
            {
                var (middleSin, middleCos) = Math.SinCos(start + (angle / 2));
                var chord = 2 * Math.Sin(angle / 2);
                return (-chord * middleSin, chord * middleCos);
            }

            // The points of all pieces are made before any is added: an arc that is not finite all the way is an error, and draws nothing.
            Span<SvgPoint> curves = stackalloc SvgPoint[4 * 3];
            var before = (X: 0.0, Y: 0.0);
            for (var i = 1; i <= pieces; i++)
            {
                var after = Offset(piece * i);
                var (fromSin, fromCos) = Math.SinCos(start + (piece * (i - 1)));
                var (toSin, toCos) = Math.SinCos(start + (piece * i));
                var first = Placed(before.X - (handle * fromSin), before.Y + (handle * fromCos));
                var second = Placed(after.X + (handle * toSin), after.Y - (handle * toCos));

                // The last curve ends exactly where the arc does.
                var to = i == pieces ? end : Placed(after.X, after.Y);
                if (!first.IsFinite || !second.IsFinite || !to.IsFinite)
                {
                    return false;
                }

                var at = 3 * (i - 1);
                (curves[at], curves[at + 1], curves[at + 2]) = (first, second, to);
                before = after;
            }

            for (var at = 0; at < 3 * pieces; at += 3)
            {
                var (first, second, to) = (curves[at], curves[at + 1], curves[at + 2]);
                path.CubicTo(first.X, first.Y, second.X, second.Y, to.X, to.Y);
            }

            return true;
        }
    }
}
