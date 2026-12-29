using System.Globalization;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// The path data of SVG and the shapes that are added to a path. The expected numbers are worked out by hand from the rules of SVG, not taken from
/// the code under test.
/// </summary>
public class SvgPathDataTests
{
    private const double Unit = 1.0 / 64;

    // The share of the radius by which a cubic curve for a quarter of a circle leaves the circle is 0.00027.
    private const double QuarterError = 0.0003;

    private static SvgPath Parsed(string d, bool expected = true)
    {
        var path = new SvgPath();
        Assert.Equal(expected, SvgPathData.Parse(d, path));
        return path;
    }

    // "M1,2 L3,4 C5,6 7,8 9,10 Z": the verbs of a path and their points, rounded to six places.
    private static string Text(SvgPath path)
    {
        var text = new StringBuilder();
        var next = 0;
        foreach (var verb in path.Verbs)
        {
            var (letter, count) = verb switch
            {
                PathVerb.Move => ('M', 1),
                PathVerb.Line => ('L', 1),
                PathVerb.Cubic => ('C', 3),
                _ => ('Z', 0),
            };
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(letter);
            for (var i = 0; i < count; i++)
            {
                var point = path.Points[next++];
                text.Append(i == 0 ? string.Empty : " ").Append(Number(point.X)).Append(',').Append(Number(point.Y));
            }
        }

        Assert.Equal(path.Points.Count, next);
        return text.ToString();
    }

    // Adding 0 makes a negative zero positive.
    private static string Number(double value) => (Math.Round(value, 6) + 0.0).ToString("0.######", CultureInfo.InvariantCulture);

    private static void Reads(string expected, string d, bool result = true) => OrdinalAssert.Equal([expected], [Text(Parsed(d, result))]);

    [Theory]
    [InlineData("M1 2 L3 4", "M1,2 L3,4")]
    [InlineData("m1 2 l3 4", "M1,2 L4,6")]
    [InlineData("M1 2 L5 5 m1 1 l1 0", "M1,2 L5,5 M6,6 L7,6")]
    [InlineData("M1 2 L5 5 M1 1 l1 0", "M1,2 L5,5 M1,1 L2,1")]
    [InlineData("M1 2 H9", "M1,2 L9,2")]
    [InlineData("M1 2 h9", "M1,2 L10,2")]
    [InlineData("M1 2 V9", "M1,2 L1,9")]
    [InlineData("M1 2 v9", "M1,2 L1,11")]
    [InlineData("M10 10 C11 12 13 14 15 16", "M10,10 C11,12 13,14 15,16")]
    [InlineData("M10 10 c1 2 3 4 5 6", "M10,10 C11,12 13,14 15,16")]
    [InlineData("M0 0 C1 2 3 4 5 6 S9 10 11 12", "M0,0 C1,2 3,4 5,6 C7,8 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 5 6 s4 4 6 6", "M0,0 C1,2 3,4 5,6 C7,8 9,10 11,12")]
    [InlineData("M0 0 S3 4 5 6 S9 10 11 12", "M0,0 C0,0 3,4 5,6 C7,8 9,10 11,12")]
    [InlineData("M0 0 Q3 6 9 0", "M0,0 C2,4 5,4 9,0")]
    [InlineData("M10 10 q3 6 9 0", "M10,10 C12,14 15,14 19,10")]
    [InlineData("M0 0 Q3 6 9 0 T18 0", "M0,0 C2,4 5,4 9,0 C13,-4 16,-4 18,0")]
    [InlineData("M0 0 Q3 6 9 0 t9 0", "M0,0 C2,4 5,4 9,0 C13,-4 16,-4 18,0")]
    [InlineData("M0 0 Q3 6 9 0 T18 0 T27 0", "M0,0 C2,4 5,4 9,0 C13,-4 16,-4 18,0 C20,4 23,4 27,0")]
    [InlineData("M0 0 T9 3", "M0,0 C0,0 3,1 9,3")]
    [InlineData("M1 1 L5 1 L5 5 Z", "M1,1 L5,1 L5,5 Z")]
    [InlineData("m1 1 l4 0 l0 4 z", "M1,1 L5,1 L5,5 Z")]
    public void Every_command_is_read_absolute_and_relative(string d, string expected) => Reads(expected, d);

    [Theory]
    [InlineData("M125 75 A100 50 0 0 1 225 125", "M125 75 a100 50 0 0 1 100 50")]
    [InlineData("M10 0 A10 10 0 0 1 0 10 A10 10 0 0 1 -10 0", "M10 0 a10 10 0 0 1 -10 10 10 10 0 0 1 -10 -10")]
    public void An_arc_is_read_absolute_and_relative(string absolute, string relative)
    {
        var expected = Text(Parsed(absolute));

        Assert.StartsWith("M", expected, StringComparison.Ordinal);
        Assert.Contains(" C", expected, StringComparison.Ordinal);
        Reads(expected, relative);
    }

    [Theory]
    [InlineData("M0 0 Q1 1 5 6 S9 10 11 12", "M0,0 C0.666667,0.666667 2.333333,2.666667 5,6 C5,6 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 6 6 T9 9", "M0,0 C1,2 3,4 6,6 C6,6 7,7 9,9")]
    [InlineData("M0 0 C1 2 3 4 5 6 L5 6 S9 10 11 12", "M0,0 C1,2 3,4 5,6 L5,6 C5,6 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 5 6 M5 6 S9 10 11 12", "M0,0 C1,2 3,4 5,6 M5,6 C5,6 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 0 0 Z S9 10 11 12", "M0,0 C1,2 3,4 0,0 Z M0,0 C0,0 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 5 6 A0 0 0 0 0 5 6 S9 10 11 12", "M0,0 C1,2 3,4 5,6 C5,6 9,10 11,12")]
    [InlineData("M0 0 C1 2 3 4 6 6 S6 6 6 6 T9 9", "M0,0 C1,2 3,4 6,6 C9,8 6,6 6,6 C6,6 7,7 9,9")]
    public void A_smooth_curve_reflects_only_a_curve_of_its_own_kind(string d, string expected) => Reads(expected, d);

    [Theory]
    [InlineData("M0 0 1 1 2 3", "M0,0 L1,1 L2,3")]
    [InlineData("m1 1 2 2 3 3", "M1,1 L3,3 L6,6")]
    [InlineData("M0 0 L1 1 2 2", "M0,0 L1,1 L2,2")]
    [InlineData("M0 0 H1 2 h3", "M0,0 L1,0 L2,0 L5,0")]
    [InlineData("M0 0 v1 2", "M0,0 L0,1 L0,3")]
    [InlineData("M0 0 c1 1 2 2 3 3 1 1 2 2 3 3", "M0,0 C1,1 2,2 3,3 C4,4 5,5 6,6")]
    [InlineData("M0 0 S1 1 2 2 3 3 4 4", "M0,0 C0,0 1,1 2,2 C3,3 3,3 4,4")]
    [InlineData("M0 0 Q3 6 9 0 12 -6 18 0", "M0,0 C2,4 5,4 9,0 C11,-4 14,-4 18,0")]
    [InlineData("M0 0 Q3 6 9 0 T18 0 27 0", "M0,0 C2,4 5,4 9,0 C13,-4 16,-4 18,0 C20,4 23,4 27,0")]
    [InlineData("M0 0 A0 0 0 0 0 1 1 0 0 0 0 0 2 2", "M0,0 L1,1 L2,2")]
    public void A_command_goes_on_with_more_numbers(string d, string expected) => Reads(expected, d);

    [Theory]
    [InlineData("M1.5.5-3-4", "M1.5,0.5 L-3,-4")]
    [InlineData("M-.5+.5z", "M-0.5,0.5 Z")]
    [InlineData("M5. .5 L1e1 1E+1 1e-1-1e0", "M5,0.5 L10,10 L0.1,-1")]
    [InlineData("M 0,0\tL\r\n1 , 1\f2,2", "M0,0 L1,1 L2,2")]
    [InlineData("  M0 0L1 1ZM2 2L3 3  ", "M0,0 L1,1 Z M2,2 L3,3")]
    public void Numbers_and_commands_may_stand_next_to_each_other(string d, string expected) => Reads(expected, d);

    [Theory]
    [InlineData("M0 0 a1 1 0 011 1")]
    [InlineData("M0 0 a1 1 0 0 1 1 1")]
    [InlineData("M0 0 a1,1,0,0,1,1,1")]
    [InlineData("M0 0 a1 1 0 0,11,1")]
    [InlineData("M0 0 A1 1 0 011 1")]
    public void The_flags_of_an_arc_need_no_separator(string d)
    {
        var expected = Text(Parsed("M0 0 A 1 1 0 0 1 1 1"));

        Assert.StartsWith("M0,0 C", expected, StringComparison.Ordinal);
        Reads(expected, d);
    }

    [Theory]
    [InlineData("M0 0 a1 1 0 2 1 1 1")]
    [InlineData("M0 0 a1 1 0 0 2 1 1")]
    [InlineData("M0 0 a1 1 0 .0 1 1 1")]
    [InlineData("M0 0 a1 1 0 0 1 1")]
    [InlineData("M0 0 a1 1 0")]
    public void A_flag_is_0_or_1(string d) => Assert.Empty(Parsed(d, false).Verbs);

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n\f ")]
    public void Empty_data_is_an_empty_path(string d) => Assert.Empty(Parsed(d).Verbs);

    [Theory]
    [InlineData("L1 1")]
    [InlineData("1 1 L2 2")]
    [InlineData("Z")]
    [InlineData("H5 M0 0 L1 1")]
    [InlineData("none")]
    [InlineData(",M0 0 L1 1")]
    public void Data_that_does_not_start_with_a_move_is_an_empty_path(string d) => Assert.Empty(Parsed(d, false).Verbs);

    [Theory]
    [InlineData("M0 0 L1 1 L2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 X L2 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 L x 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 Z 5 5", "M0,0 L1,1 Z")]
    [InlineData("M0 0 L1 1 z,L2 2", "M0,0 L1,1 Z")]
    [InlineData("M0 0 L1 1,", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1,L2 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1,,2 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 L,2 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 L2,,2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 C1 2 3 4 5", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 L. 2", "M0,0 L1,1")]
    [InlineData("M0 0 L1 1 L2 2e", "M0,0 L1,1 L2,2")]
    public void An_error_keeps_what_is_before_it(string d, string expected) => Reads(expected, d, result: false);

    [Theory]
    [InlineData("M0 0 L1 1 L1e999 0")]
    [InlineData("M0 0 L1 1 L0 -1e999")]
    [InlineData("M0 0 L1 1 L1e99999999999999999999 0")]
    [InlineData("M0 0 L1 1 L NaN 0")]
    [InlineData("M0 0 L1 1 LInfinity 0")]
    [InlineData("M0 0 L1 1 L-Infinity 0")]
    [InlineData("M0 0 L1 1 A1e999 1 0 0 1 2 2")]
    public void A_number_that_is_not_finite_is_an_error(string d) => Reads("M0,0 L1,1", d, result: false);

    [Theory]
    [InlineData("M0 0 l1e308 0 1e308 0", 2)]
    [InlineData("M0 0 H1e308 h1e308", 2)]
    [InlineData("M0 0 V1e308 v1e308", 2)]
    [InlineData("M1e308 1e308 m1e308 0 L1 1", 0)]
    [InlineData("M1e308 0 c1e308 0 0 0 0 0", 0)]
    [InlineData("M1e308 0 q1e308 0 0 0", 0)]
    [InlineData("M0 0 C0 0 -1e308 0 1e308 0 S0 0 0 0", 2)]
    [InlineData("M0 0 Q-1e308 0 1e308 0 T0 0", 2)]
    [InlineData("M1e308 0 a1 1 0 0 1 1e308 0", 0)]
    public void A_sum_that_is_not_finite_is_an_error(string d, int verbs) => Assert.Equal(verbs, Parsed(d, false).Verbs.Count);

    // The first quarters of these arcs have finite points and the ones after them do not: none of the arc is drawn.
    [Theory]
    [InlineData("M0 0 L1 1 A1e308 1e308 0 1 1 11 1")]
    [InlineData("M0 0 L1 1 A1e308 1e308 0 1 0 11 1")]
    public void An_arc_that_is_not_finite_all_the_way_is_not_drawn_in_part(string d) => Reads("M0,0 L1,1", d, result: false);

    [Theory]
    [InlineData("M0 0 L1 1 Z L2 2", "M0,0 L1,1 Z M0,0 L2,2")]
    [InlineData("M1 1 L5 5 Z l1 0", "M1,1 L5,5 Z M1,1 L2,1")]
    [InlineData("M1 1 L2 2 z m1 1 l1 0", "M1,1 L2,2 Z M2,2 L3,2")]
    [InlineData("M1 1 L2 2 Z H5", "M1,1 L2,2 Z M1,1 L5,1")]
    [InlineData("M1 1 L2 2 Z C1 2 3 4 5 6", "M1,1 L2,2 Z M1,1 C1,2 3,4 5,6")]
    [InlineData("M1 1 L2 2 Z Z z", "M1,1 L2,2 Z")]
    public void A_path_goes_on_after_a_close_from_where_it_closed(string d, string expected) => Reads(expected, d);

    [Theory]
    [InlineData("M1 1", "")]
    [InlineData("M1 1 M2 2 m1 1", "")]
    [InlineData("M0 0 M1 1 M2 2 L3 3", "M2,2 L3,3")]
    [InlineData("M0 0 L1 1 M5 5", "M0,0 L1,1")]
    [InlineData("M1 1 Z", "M1,1 Z")]
    [InlineData("M1 1 L1 1", "M1,1 L1,1")]
    [InlineData("M1 1 h0 M2 2 v0", "M1,1 L1,1 M2,2 L2,2")]
    public void A_subpath_of_a_move_alone_is_not_written(string d, string expected) => Reads(expected, d);

    [Fact]
    public void A_curve_between_far_points_is_read_while_its_points_are_finite()
    {
        // The distance from the start to the control point is above the largest number; the control points of the cubic curve are not.
        var path = Parsed("M-1e308 0 Q1e308 0 0 0");

        Assert.Equal([PathVerb.Move, PathVerb.Cubic], path.Verbs);
        Assert.All(path.Points, point => Assert.True(double.IsFinite(point.X)));
    }

    [Fact]
    public void Parsing_adds_to_what_the_path_has()
    {
        var path = Parsed("M5 5 L6 6");

        Assert.True(SvgPathData.Parse("m1 1 l1 0", path));

        OrdinalAssert.Equal(["M5,5 L6,6 M1,1 L2,1"], [Text(path)]);
    }

    // The arc of the pictures of the SVG specification: an ellipse of 100 by 50 from (125, 75) to (225, 125). The two ellipses through both points
    // have their centres at (225, 75) and (125, 125).
    [Theory]
    [InlineData(0, 0, 225, 75, 180, -90, 1)]
    [InlineData(1, 1, 225, 75, 180, 270, 3)]
    [InlineData(0, 1, 125, 125, 270, 90, 1)]
    [InlineData(1, 0, 125, 125, 270, -270, 3)]
    public void The_flags_of_an_arc_choose_among_the_four_arcs(
        int large, int sweep, double centerX, double centerY, double from, double turn, int curves)
    {
        var path = Parsed(string.Create(CultureInfo.InvariantCulture, $"M125 75 a100 50 0 {large} {sweep} 100 50"));

        Assert.Equal([PathVerb.Move, .. Enumerable.Repeat(PathVerb.Cubic, curves)], path.Verbs);
        Assert.Equal(new SvgPoint(125, 75), path.Points[0]);
        Assert.Equal(new SvgPoint(225, 125), path.Points[^1]);
        var middle = AtShare(path, 0.5);
        var angle = (from + (turn / 2)) * Math.PI / 180;
        Assert.Equal(centerX + (100 * Math.Cos(angle)), middle.X, Unit);
        Assert.Equal(centerY + (50 * Math.Sin(angle)), middle.Y, Unit);

        // Every point of the curves is on the ellipse of the centre, and the curves go round it in the direction of the sweep.
        var turned = 0.0;
        var before = from * Math.PI / 180;
        for (var i = 1; i <= 300; i++)
        {
            var point = AtShare(path, i / 300.0);
            var (x, y) = ((point.X - centerX) / 100, (point.Y - centerY) / 50);
            Assert.Equal(1, double.Hypot(x, y), QuarterError);
            var now = Math.Atan2(y, x);
            var step = Math.IEEERemainder(now - before, 2 * Math.PI);
            Assert.True(sweep == 1 ? step > 0 : step < 0);
            turned += step;
            before = now;
        }

        Assert.Equal(turn * Math.PI / 180, turned, 1e-6);
    }

    [Fact]
    public void An_arc_of_a_turned_ellipse_is_turned()
    {
        // The ellipse of 4 by 2 at (0, 0), turned by 30 degrees, from its angle 0 to its angle 90.
        var path = Parsed("M3.4641016151377544 2 A4 2 30 0 1 -1 1.7320508075688772");

        Assert.Equal([PathVerb.Move, PathVerb.Cubic], path.Verbs);
        var middle = AtShare(path, 0.5);
        Assert.Equal(1.742383, middle.X, 1e-6);
        Assert.Equal(2.638958, middle.Y, 1e-6);

        // A turn of 390 degrees is that of 30, one of -150 is the same ellipse as well.
        OrdinalAssert.Equal([Text(path)], [Text(Parsed("M3.4641016151377544 2 A4 2 390 0 1 -1 1.7320508075688772"))]);
        OrdinalAssert.Equal([Text(path)], [Text(Parsed("M3.4641016151377544 2 A4 2 -150 0 1 -1 1.7320508075688772"))]);
    }

    [Theory]
    [InlineData("M0 0 A0 5 0 0 1 10 0", "M0,0 L10,0")]
    [InlineData("M0 0 A5 0 0 0 1 10 0", "M0,0 L10,0")]
    [InlineData("M0 0 A0 0 0 1 0 10 0", "M0,0 L10,0")]
    [InlineData("M0 0 A1e-320 1e-320 0 0 1 10 0", "M0,0 L10,0")]
    [InlineData("M1 1 A5 5 0 0 1 1 1 L2 2", "M1,1 L2,2")]
    [InlineData("M1 1 A5 5 0 1 1 1 1", "")]
    public void An_arc_without_a_radius_is_a_line_and_one_without_a_length_is_nothing(string d, string expected) => Reads(expected, d);

    [Fact]
    public void A_radius_below_0_counts_without_its_sign() =>
        OrdinalAssert.Equal([Text(Parsed("M125 75 a100 50 0 1 1 100 50"))], [Text(Parsed("M125 75 a-100 -50 0 1 1 100 50"))]);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e-9, 1e-9)]
    [InlineData(4.9, 4.9)]
    public void Radii_that_are_too_small_for_the_ends_are_made_large_enough(double rx, double ry)
    {
        var path = Parsed(string.Create(CultureInfo.InvariantCulture, $"M0 0 A{rx} {ry} 0 0 1 10 0"));

        // A half circle of the radius 5 around (5, 0), over the top: the sweep goes from the angle 180 to 360.
        Assert.Equal([PathVerb.Move, PathVerb.Cubic, PathVerb.Cubic], path.Verbs);
        Assert.Equal(new SvgPoint(10, 0), path.Points[^1]);
        Assert.Equal(5, path.Points[3].X, 1e-9);
        Assert.Equal(-5, path.Points[3].Y, 1e-9);
    }

    [Fact]
    public void Radii_that_are_far_larger_than_the_arc_give_nearly_a_line()
    {
        var path = Parsed("M0 0 A1e20 1e20 0 0 1 10 0");

        Assert.Equal([PathVerb.Move, PathVerb.Cubic], path.Verbs);
        Assert.Equal(new SvgPoint(10, 0), path.Points[^1]);
        Assert.Equal(10.0 / 3, path.Points[1].X, Unit);
        Assert.Equal(20.0 / 3, path.Points[2].X, Unit);
        Assert.All(path.Points, point => Assert.Equal(0, point.Y, Unit));
    }

    [Theory]
    [InlineData("M10 0 A10 10 0 1 1 9.999 -0.01", 4)]
    [InlineData("M0 0 A1e20 1e20 0 1 1 10 0", 4)]
    [InlineData("M10 0 A10 10 0 0 1 0 10", 1)]
    [InlineData("M10 0 A10 10 0 0 1 -10 0", 2)]
    [InlineData("M10 0 A10 10 0 0 1 -0.01 10", 2)]
    [InlineData("M10 0 A10 10 0 1 1 0 -10", 3)]
    public void An_arc_is_cut_into_pieces_of_90_degrees_at_most(string d, int curves)
    {
        var path = Parsed(d);

        Assert.Equal([PathVerb.Move, .. Enumerable.Repeat(PathVerb.Cubic, curves)], path.Verbs);
        Assert.All(path.Points, point => Assert.True(double.IsFinite(point.X) && double.IsFinite(point.Y)));
    }

    [Theory]
    [InlineData("M100 0 A100 100 0 0 1 0 100")]
    [InlineData("M100 0 C100 55.22847498307936 55.22847498307936 100 0 100")]
    public void A_quarter_of_a_circle_leaves_the_circle_by_little(string d)
    {
        var path = Parsed(d);

        for (var i = 0; i <= 1000; i++)
        {
            var point = AtShare(path, i / 1000.0);
            Assert.Equal(100, double.Hypot(point.X, point.Y), 100 * QuarterError);
        }

        Assert.Equal(55.228475, path.Points[1].Y, 1e-6);
        Assert.Equal(55.228475, path.Points[2].X, 1e-6);
    }

    [Fact]
    public void The_culture_of_the_thread_does_not_change_the_numbers()
    {
        const string d = "M1.5 2.5 L3.25-4.5 a1.5 1.5 0 0 1 3 0";
        var expected = Text(Parsed(d));
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
            var path = Parsed(d);

            Assert.Equal(1.5, path.Points[0].X);
            OrdinalAssert.Equal([expected], [Text(path)]);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Theory]
    [InlineData("M0 0 L1 1 L2 2", 3)]
    [InlineData("M0 0 L1 1 Z", 3)]
    [InlineData("M0 0 Z", 2)]
    [InlineData("M0 0 M1 1 M2 2", 0)]
    [InlineData("M125 75 a100 50 0 1 1 100 50", 4)]
    [InlineData("M0 0 H1 V1 Z h1", 6)]
    public void A_path_takes_as_many_verbs_as_it_was_given_room_for(string d, int verbs)
    {
        var path = new SvgPath(verbs);

        Assert.True(SvgPathData.Parse(d, path));
        Assert.Equal(verbs, path.Verbs.Count);
        if (verbs > 0)
        {
            Assert.Throws<SvgPathLimitException>(() => SvgPathData.Parse(d, new SvgPath(verbs - 1)));
        }
    }

    [Fact]
    public void The_shapes_count_against_the_room_of_the_path_too()
    {
        Assert.Throws<SvgPathLimitException>(() => new SvgPath(4).AddRect(0, 0, 1, 1));
        Assert.Throws<SvgPathLimitException>(() => new SvgPath(5).AddEllipse(0, 0, 1, 1));
        new SvgPath(5).AddRect(0, 0, 1, 1);
        new SvgPath(6).AddEllipse(0, 0, 1, 1);
    }

    [Fact]
    public void A_rectangle_with_sharp_corners()
    {
        var path = new SvgPath();

        path.AddRect(1, 2, 10, 20);

        OrdinalAssert.Equal(["M1,2 L11,2 L11,22 L1,22 Z"], [Text(path)]);
    }

    [Fact]
    public void A_rectangle_with_round_corners()
    {
        var path = new SvgPath();

        path.AddRect(0, 0, 100, 50, 10, 5);

        // 0.5522847498 of 10 is 5.522847498, of 5 it is 2.761423749.
        OrdinalAssert.Equal(
            [
                "M10,0 L90,0 C95.522847,0 100,2.238576 100,5 L100,45 C100,47.761424 95.522847,50 90,50 "
                    + "L10,50 C4.477153,50 0,47.761424 0,45 L0,5 C0,2.238576 4.477153,0 10,0 Z",
            ],
            [Text(path)]);
    }

    [Theory]
    [InlineData(10.0, null, 10, 10)]
    [InlineData(null, 8.0, 8, 8)]
    [InlineData(10.0, -1.0, 10, 10)]
    [InlineData(-1.0, 8.0, 8, 8)]
    [InlineData(80.0, 5.0, 50, 5)]
    [InlineData(5.0, 80.0, 5, 25)]
    [InlineData(80.0, null, 50, 25)]
    [InlineData(null, 80.0, 50, 25)]
    public void The_radii_of_a_rectangle(double? rx, double? ry, double expectedX, double expectedY)
    {
        var path = new SvgPath();

        path.AddRect(0, 0, 100, 50, rx, ry);

        Assert.Equal(new SvgPoint(expectedX, 0), path.Points[0]);
        var firstCurve = path.Verbs.ToList().IndexOf(PathVerb.Cubic);
        Assert.Equal(new SvgPoint(100, expectedY), path.Points[firstCurve + 2]);
    }

    [Fact]
    public void A_rectangle_that_is_all_corner_has_no_straight_sides()
    {
        var path = new SvgPath();

        path.AddRect(0.1, 0.1, 0.2, 0.2, 5, 5);

        Assert.Equal(
            [PathVerb.Move, PathVerb.Cubic, PathVerb.Cubic, PathVerb.Cubic, PathVerb.Cubic, PathVerb.Close], path.Verbs);
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(null, 0.0)]
    [InlineData(5.0, 0.0)]
    [InlineData(-5.0, null)]
    [InlineData(-5.0, -5.0)]
    public void A_radius_of_0_or_below_0_gives_sharp_corners(double? rx, double? ry)
    {
        var path = new SvgPath();

        path.AddRect(0, 0, 10, 10, rx, ry);

        OrdinalAssert.Equal(["M0,0 L10,0 L10,10 L0,10 Z"], [Text(path)]);
    }

    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(0, 0, 10, 0)]
    [InlineData(0, 0, -1, 10)]
    [InlineData(0, 0, 10, double.NaN)]
    [InlineData(double.PositiveInfinity, 0, 10, 10)]
    [InlineData(1e308, 0, 1e308, 10)]
    public void A_rectangle_without_an_area_or_a_finite_place_adds_nothing(double x, double y, double width, double height)
    {
        var path = new SvgPath();

        path.AddRect(x, y, width, height, 1, 1);

        Assert.Empty(path.Verbs);
    }

    [Fact]
    public void An_ellipse_starts_at_the_right_and_goes_down_first()
    {
        var path = new SvgPath();

        path.AddEllipse(10, 20, 10, 5);

        OrdinalAssert.Equal(
            [
                "M20,20 C20,22.761424 15.522847,25 10,25 C4.477153,25 0,22.761424 0,20 C0,17.238576 4.477153,15 10,15 "
                    + "C15.522847,15 20,17.238576 20,20 Z",
            ],
            [Text(path)]);
    }

    [Theory]
    [InlineData(0, 0, 0, 1)]
    [InlineData(0, 0, 1, 0)]
    [InlineData(0, 0, -1, 1)]
    [InlineData(0, 0, 1, double.NaN)]
    [InlineData(double.NaN, 0, 1, 1)]
    [InlineData(1e308, 0, 1e308, 1)]
    public void An_ellipse_without_an_area_or_a_finite_place_adds_nothing(double cx, double cy, double rx, double ry)
    {
        var path = new SvgPath();

        path.AddEllipse(cx, cy, rx, ry);

        Assert.Empty(path.Verbs);
    }

    [Fact]
    public void A_transform_moves_every_point()
    {
        var path = Parsed("M1 1 L2 2 C3 3 4 4 5 5 Z");

        Assert.True(path.Transform(new SvgMatrix(2, 0, 0, 3, 10, 20)));

        OrdinalAssert.Equal(["M12,23 L14,26 C16,29 18,32 20,35 Z"], [Text(path)]);
    }

    [Fact]
    public void A_transform_moves_where_the_path_goes_on_too()
    {
        var path = new SvgPath();
        path.MoveTo(1, 1);

        Assert.True(path.Transform(new SvgMatrix(1, 0, 0, 1, 10, 20)));
        path.LineTo(0, 0);

        OrdinalAssert.Equal(["M11,21 L0,0"], [Text(path)]);
    }

    [Theory]
    [InlineData(1e308, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public void A_transform_says_when_a_point_is_no_longer_finite(double scale, double move)
    {
        var path = Parsed("M10 10 L20 20");

        Assert.False(path.Transform(new SvgMatrix(scale, 0, 0, 1, move, 0)));
    }

    // The point of a path of one move and some curves at a share of the way, each curve taking the same share.
    private static SvgPoint AtShare(SvgPath path, double share)
    {
        var curves = path.Verbs.Count - 1;
        var index = Math.Min((int)(share * curves), curves - 1);
        var t = (share * curves) - index;
        var (p0, p1, p2, p3) = (path.Points[3 * index], path.Points[(3 * index) + 1], path.Points[(3 * index) + 2], path.Points[(3 * index) + 3]);
        var s = 1 - t;
        double Mix(double a, double b, double c, double d) => (s * s * s * a) + (3 * s * s * t * b) + (3 * s * t * t * c) + (t * t * t * d);
        return new SvgPoint(Mix(p0.X, p1.X, p2.X, p3.X), Mix(p0.Y, p1.Y, p2.Y, p3.Y));
    }
}

/// <summary>The time of reading path data grows with the length of the data, whatever it is made of.</summary>
[Collection(LinearTime.CollectionName)]
public class SvgPathDataTimeTests
{
    // The sizes keep the small input under the noise floor of the measurement.
    [Theory]
    [InlineData("L1.5-2 ", 150_000)]
    [InlineData("a1 1 0 011 1", 50_000)]
    [InlineData("M1 1 ", 200_000)]
    [InlineData("Z", 400_000)]
    public void Reading_path_data_takes_time_in_step_with_its_length(string piece, int pieces) => LinearTime.AssertLinear(
        "path data " + piece,
        pieces,
        count => "M0 0 " + string.Concat(Enumerable.Repeat(piece, count)),
        d => SvgPathData.Parse(d, new SvgPath()));

    [Fact]
    public void A_long_number_takes_time_in_step_with_its_length() => LinearTime.AssertLinear(
        "path data of one long number",
        6_000_000,
        count => "M0 0 L0." + new string('1', count) + " 1",
        d => SvgPathData.Parse(d, new SvgPath()));
}
