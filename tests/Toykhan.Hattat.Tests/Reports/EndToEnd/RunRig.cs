using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>Pieces and sections made by hand, in units, for the tests of the parts that decide where the pieces of a rule are drawn.</summary>
internal static class RunRig
{
    internal const long Point = ReportUnits.PerPoint;

    internal static readonly Color Grey = Color.FromHex("#B0B0B0");
    internal static readonly Color Black = Color.FromHex("#000000");
    internal static readonly Color Red = Color.FromHex("#FF0000");
    internal static readonly Color Yellow = Color.FromHex("#FFFF00");

    /// <summary>The extents of the fonts of the tests, for the letters of texts that have a line height; the fonts live as long as they do.</summary>
    internal static readonly FontExtents Extents = new(TestFonts.Collection());

    /// <summary>A piece of a rule at 10 pt from the left and 4 pt wide, in the first section, as the first element of it.</summary>
    internal static LinePiece Piece(long top, long bottom, long left = 10 * Point, long thickness = 4 * Point, Color? color = null) =>
        new(0, 0, left, thickness, color ?? Grey, top, bottom);

    internal static LineElement Rule(double x = 10, double thickness = 4, Color? color = null) => new()
    {
        X = Length.Pt(x),
        Orientation = LineOrientation.Vertical,
        Length = Length.Pt(1),
        Thickness = Length.Pt(thickness),
        Color = color ?? Grey,
    };

    internal static LineElement Bar(double x, double length, double thickness, Color color) => new()
    {
        X = Length.Pt(x),
        Orientation = LineOrientation.Horizontal,
        Length = Length.Pt(length),
        Thickness = Length.Pt(thickness),
        Color = color,
    };

    internal static RectangleElement Frame(double x, double width, Color? fill = null, Color? stroke = null, double strokeWidth = 0) => new()
    {
        X = Length.Pt(x),
        Width = Length.Pt(width),
        Height = Length.Pt(1),
        Fill = fill ?? Color.Transparent,
        Stroke = stroke ?? Color.Transparent,
        StrokeWidth = Length.Pt(strokeWidth),
    };

    internal static StaticTextElement Label(double x, double width, Color? background = null) => new()
    {
        Text = "A",
        X = Length.Pt(x),
        Width = Length.Pt(width),
        Height = Length.Pt(1),
        Style = BookshopOrder.Style(),
        Background = background ?? Color.Transparent,
    };

    internal static ImageElement Picture(double x, double width) => new()
    {
        X = Length.Pt(x),
        Width = Length.Pt(width),
        Height = Length.Pt(1),
        Key = "k",
    };

    /// <summary>
    /// A text as it is printed, with the lines that the text engine makes of it (a box of the given left edge and width, the whole height of the
    /// section unless told otherwise), so that the places of its letters are real.
    /// </summary>
    internal static LaidOutElement Printed(
        FontCollection fonts,
        string text,
        double x,
        double width,
        TextAlign align = TextAlign.Left,
        Color? background = null,
        TextDirection direction = TextDirection.Auto,
        long top = 0,
        long height = 100 * Point,
        TextStyle? textStyle = null)
    {
        var style = textStyle ?? BookshopOrder.Style();
        var element = new StaticTextElement
        {
            Text = text,
            X = Length.Pt(x),
            Width = Length.Pt(width),
            Height = Length.Pt(1),
            Align = align,
            Direction = direction,
            Style = style,
            Background = background ?? Color.Transparent,
        };
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(width), Align = align, Direction = direction };
        var layout = TextLayout.Create(text, style, fonts, options);
        return new LaidOutElement(element, "Sections[0].Elements[0]", top, height, layout, top);
    }

    internal static DocumentImage Image() => TestImages.Load(TestImages.Png(4, 4, (x, y) => ((byte)(x * 60), (byte)(y * 60), 90, 255)));

    /// <summary>An element as it is printed: where it is in its section and how high.</summary>
    internal static LaidOutElement Placed(ReportElement element, long top, long height) =>
        new(element, "Sections[0].Elements[0]", top, height, null, top);

    internal static LaidOutSection Laid(long height, params LaidOutElement[] elements) =>
        new(new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Pt(1) }, 0, height, elements);

    internal static PageSection Section(long top, long height, params LaidOutElement[] elements) => new(Laid(height, elements), top, null, null);

    /// <summary>The lines of the runs of a page, each as the section and place of the element that it is drawn before, and its span.</summary>
    internal static List<(int Section, int Before, long Top, long Bottom)> Lines(VerticalRuns runs, IReadOnlyList<PageSection> sections)
    {
        var lines = new List<(int, int, long, long)>();
        for (var s = 0; s < sections.Count; s++)
        {
            for (var i = 0; i <= sections[s].Layout.Elements.Count; i++)
            {
                foreach (var line in runs.Before(s, i) ?? [])
                {
                    lines.Add((s, i, line.Top, line.Bottom));
                }
            }
        }

        return lines;
    }
}
