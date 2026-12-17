using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Random sections against a reference that is written on its own: it works out the areas of what is drawn from the template and from how much the
/// text at the top of the section grows, and says for each vertical line whether it is kept for the lines that go on from it, without the code of the
/// renderer. A section is drawn twice, one row under the other, and what is looked at is where the lines of the second row that begin at the top of
/// the row start: each is joined to the kept lines of the first row that end at the bottom of that row, by the longest of them, and not to the
/// others.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // A section of 60 pt that has a text at the top that grows by 20 pt: what is under it (at 20 pt or lower) slides by that, and the bottom of what
    // stretches goes down by it. Everything is on a grid of half a point, so every sum is exact.
    private const double RandomSection = 60;
    private const double RandomGrowth = 20;

    private static readonly Color[] RandomColors =
    [
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#000000"),
        Color.FromHex("#FF0000"),
        Color.FromHex("#B0B0B080"),
        Color.FromHex("#B0B0B0FE"),
    ];

    private static readonly Color[] RandomPaints =
    [
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#B0B0B0"),
        Color.FromHex("#000000"),
        Color.FromHex("#FF0000"),
        Color.FromHex("#B0B0B080"),
        Color.FromHex("#B0B0B000"),
        Color.Transparent,
    ];

    private static T Pick<T>(Random random, IReadOnlyList<T> values) => values[random.Next(values.Count)];

    // The elements of a random section, in a random order: lines of the two sorts (those that begin at the top of the section, which are what the
    // second row is looked at by, and those that end at the bottom of it), and what paints or does not.
    private static List<ReportElement> RandomSectionElements(Random random)
    {
        var elements = new List<ReportElement>
        {
            Label("A\nB\nC\nD", x: 60, y: 0, width: 100, height: 20) with { CanGrow = true },
        };
        var columns = new[] { 10.0, 12.0, 30.0 };
        var thicknesses = new[] { 2.0, 4.0 };
        var count = random.Next(3, 10);
        for (var i = 0; i < count; i++)
        {
            switch (random.Next(8))
            {
                case 0 or 1:
                    elements.Add(Rule(Pick(random, new[] { 5.0, 10, 20, 30, 40, 60 }), Pick(random, columns), Pick(random, thicknesses),
                        Pick(random, RandomColors), 0, random.Next(2) == 0));
                    break;
                case 2 or 3:
                    var length = Pick(random, new[] { 0.5, 1.5, 2.5, 3.5, 20.5, 30.5 });
                    elements.Add(Rule(length, Pick(random, columns), Pick(random, thicknesses), Pick(random, RandomColors), RandomSection - length,
                        random.Next(2) == 0));
                    break;
                case 4:
                    var thickness = Pick(random, new[] { 1.0, 2.0 });
                    var barTop = Pick(random, new[] { 0.0, 1, 5, 10, 21, 40, 55, 58, 58.5, 59 });
                    elements.Add(Bar(
                        barTop + thickness <= RandomSection ? barTop : 0,
                        thickness,
                        Pick(random, new[] { 0.0, 5, 8, 9, 14, 16 }),
                        Pick(random, new[] { 5.0, 10, 30, 100 }),
                        Pick(random, RandomPaints)));
                    break;
                case 5:
                    var top = Pick(random, new[] { 0.0, 10, 20, 40, 50, 55 });
                    var height = Pick(random, new[] { 2.0, 5, 10 });
                    height = Math.Min(height, RandomSection - top);
                    elements.Add(Frame(
                        Pick(random, new[] { 0.0, 8, 12 }),
                        top,
                        Pick(random, new[] { 4.0, 6, 30, 100 }),
                        height,
                        Pick(random, RandomPaints),
                        Pick(random, new[] { 0.0, 1, 2, 3 }),
                        random.Next(2) == 0 ? Pick(random, RandomPaints) : null) with { StretchToSection = random.Next(3) == 0 });
                    break;
                case 6:
                    elements.Add(Label("A", x: Pick(random, new[] { 0.0, 9, 16 }), y: Pick(random, new[] { 0.0, 10, 20, 30, 48 }), width: 40) with
                    {
                        Background = random.Next(4) == 0 ? Color.Transparent : Pick(random, RandomPaints),
                    });
                    break;
                default:
                    elements.Add(Picture(
                        Pick(random, new[] { 0.0, 9 }),
                        Pick(random, new[] { 0.0, 10, 30, 50 }),
                        Pick(random, new[] { 5.0, 30 }),
                        Pick(random, new[] { 3.0, 10 }),
                        random.Next(3) == 0 ? "q" : "p"));
                    break;
            }
        }

        // The growing text may be anywhere in the order of the template; the rest are in the order that they were made in.
        var growing = elements[0];
        elements.RemoveAt(0);
        elements.Insert(random.Next(elements.Count + 1), growing);
        return elements;
    }

    // ---- the reference ----------------------------------------------------------------------------------------------------------------

    private readonly record struct Area(double Left, double Right, double Top, double Bottom, Color Color);

    // Where an element is when the section has grown, in points from the top of the section: the top slides by the growth if the element is under the
    // text that grows, and the bottom with it, or by the growth of the section if the element stretches.
    private static (double Top, double Bottom) Where(ReportElement element, double height, bool stretch)
    {
        var shift = element.Y.Points >= RandomGrowth ? RandomGrowth : 0;
        return (element.Y.Points + shift, element.Y.Points + height + (stretch ? RandomGrowth : shift));
    }

    private static bool Meet(double lowA, double highA, double lowB, double highB) => Math.Min(highA, highB) - Math.Max(lowA, lowB) > 0;

    // What an element paints, as areas.
    private static List<Area> Paint(ReportElement element)
    {
        var areas = new List<Area>();
        switch (element)
        {
            case LineElement { Orientation: LineOrientation.Horizontal } bar when bar.Color.Alpha > 0:
                var (barTop, barBottom) = Where(bar, bar.Thickness.Points, false);
                areas.Add(new Area(bar.X.Points, bar.X.Points + bar.Length.Points, barTop, barBottom, bar.Color));
                break;
            case LineElement { Orientation: LineOrientation.Vertical } rule when rule.Color.Alpha > 0:
                var (ruleTop, ruleBottom) = Where(rule, rule.Length.Points, rule.StretchToSection);
                areas.Add(new Area(rule.X.Points, rule.X.Points + rule.Thickness.Points, ruleTop, ruleBottom, rule.Color));
                break;
            case RectangleElement frame:
                var (top, bottom) = Where(frame, frame.Height.Points, frame.StretchToSection);
                var (left, right) = (frame.X.Points, frame.X.Points + frame.Width.Points);
                if (frame.Fill.Alpha > 0)
                {
                    areas.Add(new Area(left, right, top, bottom, frame.Fill));
                }

                var width = frame.StrokeWidth.Points;
                if (frame.Stroke.Alpha > 0 && width > 0)
                {
                    if (right - left > 2 * width && bottom - top > 2 * width)
                    {
                        areas.Add(new Area(left, right, top, top + width, frame.Stroke));
                        areas.Add(new Area(left, right, bottom - width, bottom, frame.Stroke));
                        areas.Add(new Area(left, left + width, top, bottom, frame.Stroke));
                        areas.Add(new Area(right - width, right, top, bottom, frame.Stroke));
                    }
                    else
                    {
                        areas.Add(new Area(left, right, top, bottom, frame.Stroke));
                    }
                }

                break;
            case ReportTextElement { Background.Alpha: > 0 } text:
                var (textTop, textBottom) = Where(text, 12, false);
                areas.Add(new Area(text.X.Points, text.X.Points + text.Width.Points, textTop, textBottom, text.Background));
                break;
            case ImageElement { Key: "p" } picture:
                var (pictureTop, pictureBottom) = Where(picture, picture.Height.Points, false);
                areas.Add(new Area(picture.X.Points, picture.X.Points + picture.Width.Points, pictureTop, pictureBottom, Color.Transparent));
                break;
        }

        return areas;
    }

    // Whether the last point of the line (or all of it, if it is shorter) is painted over by an element that comes after it in the template. A
    // picture has no color of its own, and it is not the color of the line; the others are not counted when they are opaque and of the color of
    // the line.
    private static bool PaintedOver(IReadOnlyList<ReportElement> elements, int index)
    {
        var line = (LineElement)elements[index];
        var (top, bottom) = Where(line, line.Length.Points, line.StretchToSection);
        var end = Math.Min(1.0, bottom - top);
        for (var next = index + 1; next < elements.Count; next++)
        {
            foreach (var area in Paint(elements[next]))
            {
                var picture = elements[next] is ImageElement;
                if (!picture && area.Color.Alpha == 255 && area.Color.Equals(line.Color))
                {
                    continue;
                }

                var across = Meet(line.X.Points, line.X.Points + line.Thickness.Points, area.Left, area.Right);
                if (across && Meet(bottom - end, bottom, area.Top, area.Bottom))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsRule(ReportElement element) => element is LineElement { Orientation: LineOrientation.Vertical };

    [Fact]
    public void Random_sections_keep_a_line_for_the_lines_that_go_on_from_it_exactly_when_nothing_after_it_paints_over_its_last_point()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var random = new Random(17122026);
        var sections = 0;
        var painted = 0;
        var joined = 0;
        var mismatches = new List<string>();
        var section = RandomSection + RandomGrowth;
        while (sections < 2_500)
        {
            var elements = RandomSectionElements(random);
            var rules = elements.Where(IsRule).Cast<LineElement>().ToList();
            if (rules.Count == 0)
            {
                continue;
            }

            sections++;
            var template = Template(Section(ReportSectionKind.Detail, RandomSection, elements.ToArray()));
            var result = Render(fonts, template, Rows(2), options => options with { Images = key => key == "p" ? image : null });
            var lines = Verticals(result);
            Assert.Equal(2 * rules.Count, lines.Count);

            // What the rules of the first row are for the second: the longest of those that are kept and end at the bottom of the section.
            var kept = new List<(LineElement Line, double Length)>();
            for (var index = 0; index < elements.Count; index++)
            {
                if (elements[index] is not LineElement { Orientation: LineOrientation.Vertical } rule || rule.Color.Alpha != 255)
                {
                    continue;
                }

                var (top, bottom) = Where(rule, rule.Length.Points, rule.StretchToSection);
                if (PaintedOver(elements, index))
                {
                    painted++;
                }
                else if (Math.Abs(bottom - section) < 1e-9)
                {
                    kept.Add((rule, bottom - top));
                }
            }

            for (var number = 0; number < rules.Count; number++)
            {
                var rule = rules[number];
                if (rule.Y.Points != 0)
                {
                    continue;
                }

                var longest = kept.Where(k => k.Line.X == rule.X && k.Line.Thickness == rule.Thickness && k.Line.Color.Equals(rule.Color))
                    .Select(k => k.Length).DefaultIfEmpty(0).Max();
                var expected = rule.Color.Alpha == 255 && longest > 0 ? section - Math.Min(1.0, longest) : section;
                if (expected < section)
                {
                    joined++;
                }

                var actual = lines[rules.Count + number].Top;
                if (actual != Drawn.Fixed(expected))
                {
                    mismatches.Add($"section {sections}, line {number}: expected {expected} pt and drew from {actual / 64.0} pt");
                }
            }
        }

        Assert.Empty(mismatches.Take(5));
        Assert.True(painted > 500, $"{painted} lines were painted over: the random sections must have them often.");
        Assert.True(joined > 300, $"{joined} lines were joined: the random sections must have them often.");
    }
}
