using System.Globalization;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// What the tests of the layout of a section work with: the fonts of the tests, a <see cref="FakeValues"/>, a collector of the warnings, the fitter
/// and the layouter made over them, and short ways to write the elements and the sections of a test. The text of a test has a line height that the
/// style gives (10 pt times 1.2: 12 pt, a whole number of units), so the height of a line does not depend on the font and the numbers of a test are
/// worked out by hand.
/// </summary>
internal sealed class LayoutRig : IDisposable
{
    /// <summary>The height of a line of <see cref="Style"/> with its defaults: 12 pt, in units.</summary>
    internal const long LineUnits = 12 * ReportUnits.PerPoint;

    internal LayoutRig(FontCollection? fonts = null, MissingGlyphBehavior missing = MissingGlyphBehavior.WarnAndUsePlaceholder)
    {
        Fonts = fonts ?? TestFonts.Collection();
        Fitter = new TextFitter(Fonts, missing, Warnings);
        Layouter = new SectionLayouter(Values, Fonts, missing, Warnings);
    }

    internal FontCollection Fonts { get; }

    internal FakeValues Values { get; } = new();

    internal WarningCollector Warnings { get; } = new();

    internal TextFitter Fitter { get; }

    internal SectionLayouter Layouter { get; }

    public void Dispose() => Fonts.Dispose();

    /// <summary>The length in units, as the layout takes it from a length in millimetres.</summary>
    internal static long U(double mm) => ReportUnits.Of(Length.Mm(mm));

    /// <summary>A style whose line is <paramref name="size"/> times <paramref name="lineHeight"/> points high, whatever the font.</summary>
    internal static TextStyle Style(double size = 10, double lineHeight = 1.2, string family = TestCollections.LatinFamily) =>
        new() { FontFamily = family, Size = size, LineHeight = lineHeight };

    /// <summary>The text of <paramref name="count"/> short lines, each in a paragraph of its own: <c>L1\nL2\nL3</c>.</summary>
    internal static string Lines(int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(number => string.Create(CultureInfo.InvariantCulture, $"L{number}")));

    internal static StaticTextElement Label(
        string text,
        double yMm,
        double heightMm,
        double xMm = 0,
        double widthMm = 100,
        bool grows = true,
        int? maxLines = null,
        VerticalAlign vertical = VerticalAlign.Top,
        TextStyle? style = null,
        TextAlign align = TextAlign.Start,
        TextDirection direction = TextDirection.Auto) => new()
        {
            Text = text,
            X = Length.Mm(xMm),
            Y = Length.Mm(yMm),
            Width = Length.Mm(widthMm),
            Height = Length.Mm(heightMm),
            Style = style ?? Style(),
            CanGrow = grows,
            MaxLines = maxLines,
            VerticalAlign = vertical,
            Align = align,
            Direction = direction,
        };

    internal static RectangleElement Rectangle(double yMm, double heightMm, bool stretch = false, double xMm = 0, double widthMm = 100) => new()
    {
        X = Length.Mm(xMm),
        Y = Length.Mm(yMm),
        Width = Length.Mm(widthMm),
        Height = Length.Mm(heightMm),
        Stroke = Color.Black,
        StrokeWidth = Length.Mm(0.2),
        StretchToSection = stretch,
    };

    internal static LineElement VerticalLine(double yMm, double lengthMm, bool stretch = false, double xMm = 0) => new()
    {
        X = Length.Mm(xMm),
        Y = Length.Mm(yMm),
        Orientation = LineOrientation.Vertical,
        Length = Length.Mm(lengthMm),
        Thickness = Length.Mm(0.2),
        StretchToSection = stretch,
    };

    internal static LineElement HorizontalLine(double yMm, double lengthMm = 100, double thicknessMm = 0.2) => new()
    {
        Y = Length.Mm(yMm),
        Length = Length.Mm(lengthMm),
        Thickness = Length.Mm(thicknessMm),
    };

    internal static ImageElement Picture(double yMm, double heightMm, double xMm = 0, double widthMm = 20) => new()
    {
        X = Length.Mm(xMm),
        Y = Length.Mm(yMm),
        Width = Length.Mm(widthMm),
        Height = Length.Mm(heightMm),
        Key = "cover",
    };

    internal static ReportSection Section(double heightMm, params ReportElement[] elements) =>
        Section(ReportSectionKind.Detail, heightMm, elements);

    internal static ReportSection Section(ReportSectionKind kind, double heightMm, params ReportElement[] elements) => new()
    {
        Kind = kind,
        GroupLevel = kind is ReportSectionKind.GroupHeader or ReportSectionKind.GroupFooter ? 1 : 0,
        Height = Length.Mm(heightMm),
        Elements = elements,
    };

    /// <summary>Lays a section out: with a body that is far higher than any section of a test, unless the test gives one.</summary>
    internal LaidOutSection Lay(
        ReportSection section,
        double bodyMm = 10_000,
        int sectionIndex = 0,
        int valueRow = 0,
        int firstRow = 0,
        int lastRow = 0) =>
        Layouter.LayOut(section, sectionIndex, valueRow, firstRow, lastRow, U(bodyMm));

    /// <summary>
    /// Six paragraphs, Latin and Chinese in turn: with a style that gives no line height, the lines are of two heights (the Chinese ones are higher),
    /// as the lines of an address that has a Latin and a Chinese part are.
    /// </summary>
    internal const string MixedText = "L1\n\U00004E2D\nL3\n\U00004E2D\nL5\n\U00004E2D";

    /// <summary>A style whose lines are as high as the fonts make them (no line height): <see cref="MixedText"/> has lines of two heights.</summary>
    internal static TextStyle OfTheFonts => new() { FontFamily = TestCollections.LatinFamily, Size = 10 };

    /// <summary>The heights of the lines of <see cref="MixedText"/> in <see cref="OfTheFonts"/>, in units.</summary>
    internal long[] MixedHeights() =>
        LineHeights(TextLayout.Create(MixedText, OfTheFonts, Fonts, new TextLayoutOptions { MaxWidth = Length.Mm(100) }));

    /// <summary>A text of <see cref="MixedText"/> in a box of a height in units.</summary>
    internal static StaticTextElement MixedLabel(long heightUnits, bool grows = true, VerticalAlign vertical = VerticalAlign.Top) =>
        Label(MixedText, 0, 1, grows: grows, vertical: vertical, style: OfTheFonts) with { Height = ReportUnits.ToLength(heightUnits) };

    /// <summary>The height of the first line of a layout, in units.</summary>
    internal static long FirstLine(TextLayout layout) => ReportUnits.Of(layout.Lines[0].Height);

    /// <summary>The heights of the lines of a layout, in units.</summary>
    internal static long[] LineHeights(TextLayout layout) => layout.Lines.Select(line => ReportUnits.Of(line.Height)).ToArray();

    /// <summary>The text that a line of the layout covers, as it is in the text (an ellipsis is not in it).</summary>
    internal static string LineText(TextLayout layout, int line) =>
        layout.Text.Substring(layout.Lines[line].TextStart, layout.Lines[line].TextLength);
}
