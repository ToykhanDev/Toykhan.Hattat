using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// A text that is laid out as its element asks, before the room that its section has left is known: the lines that the text has and how many of
/// them the box holds. <see cref="TextFitter.Place"/> finishes it.
/// </summary>
/// <param name="Element">The element that the text is for.</param>
/// <param name="Text">The text, as the values gave it.</param>
/// <param name="Layout">The lines of the text, or null for an empty text, which has nothing to print (a layout of "" is one empty line, which a
/// box would hold and an ellipsis would not cut).</param>
/// <param name="LinesThatFit">The lines that the box holds: the most lines whose heights together pass the height of the box by 0.1 mm at most,
/// and one at least. 0 for an empty text.</param>
/// <param name="CanGrow">Whether the lines are wrapped by words and the box may grow for those that it does not hold.</param>
internal sealed record NaturalText(ReportTextElement Element, string Text, TextLayout? Layout, int LinesThatFit, bool CanGrow);

/// <summary>A text as it is printed: the lines that are printed, where they start in the box and how much the box has grown for them.</summary>
/// <param name="Layout">The lines that are printed, with an ellipsis where the text is cut, or null for an empty text.</param>
/// <param name="Offset">The distance in units from the top of the box to the top of the first line: 0 for <see cref="VerticalAlign.Top"/>, and for
/// <see cref="VerticalAlign.Middle"/> half of what the box has over the lines that it holds, rounded down (it is below 0 when the lines are higher
/// than the box).</param>
/// <param name="Growth">How much the box grows, in units: the heights of the printed lines after those that the box holds. 0 for a box that does
/// not grow.</param>
internal readonly record struct PlacedText(TextLayout? Layout, long Offset, long Growth);

/// <summary>
/// Fits a text in its box: which lines are printed, how much the box grows, where the lines start and what is cut. A section uses it for the texts
/// that it asks the values for, and the pages use it for the number of a page, which is known only when the pages are counted. All measures are
/// whole units (<see cref="ReportUnits"/>).
/// </summary>
internal sealed class TextFitter
{
    private readonly FontCollection _fonts;
    private readonly MissingGlyphBehavior _missingGlyphs;
    private readonly WarningCollector _warnings;

    /// <summary>Makes a fitter that lays texts out with the fonts and tells what is cut to the collector.</summary>
    /// <param name="fonts">The fonts of the report.</param>
    /// <param name="missingGlyphs">What a layout does with a character that no font has: what the report says, and not the default of the
    /// layout.</param>
    /// <param name="warnings">The collector that a cut text is told to.</param>
    internal TextFitter(FontCollection fonts, MissingGlyphBehavior missingGlyphs, WarningCollector warnings)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(warnings);
        _fonts = fonts;
        _missingGlyphs = missingGlyphs;
        _warnings = warnings;
    }

    /// <summary>
    /// Lays a text out in the width of its element and counts the lines that the height of the element holds. A line feed starts a line. A text
    /// that may grow is wrapped by words; one that may not is not wrapped, and a line that is wider than the box is cut with an ellipsis. The most
    /// lines of the element holds for both.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="text">The text.</param>
    /// <param name="canGrow">Whether the text may grow its box: the element says so, and so does its section.</param>
    /// <returns>The text with its lines.</returns>
    internal NaturalText Measure(ReportTextElement element, string text, bool canGrow)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return new NaturalText(element, text, null, 0, canGrow);
        }

        var layout = LayOutLines(element, text, canGrow, element.MaxLines);
        var box = ReportUnits.Of(element.Height);
        long sum = 0;
        var fit = 0;
        while (fit < layout.LineCount)
        {
            sum += HeightOf(layout, fit);
            if (!ReportUnits.Fits(sum, box))
            {
                break;
            }

            fit++;
        }

        return new NaturalText(element, text, layout, Math.Max(1, fit), canGrow);
    }

    /// <summary>
    /// Decides how many lines are printed and what that does to the box. A box that does not grow prints the lines that it holds. A box that grows
    /// prints all its lines but for those that would take its slide and its growth together past the room of the section by more than 0.1 mm; the
    /// lines that the box holds are printed whatever the room. A text that is printed with fewer lines than it has is laid out again, once, with
    /// that many as its most, so that the last line ends with an ellipsis. A cut text, whether it has lines that are not printed or a line that is
    /// wider than the box, is told as one <see cref="ReportWarningKind.TextCut"/>.
    /// </summary>
    /// <param name="natural">The text and its lines, from <see cref="Measure"/>.</param>
    /// <param name="path">The path of the element, for the warning.</param>
    /// <param name="shift">How far the element slides down, in units.</param>
    /// <param name="share">The room that the section has left to grow in, in units.</param>
    /// <returns>The lines that are printed, where they start and how much the box has grown.</returns>
    internal PlacedText Place(NaturalText natural, string path, long shift, long share)
    {
        ArgumentNullException.ThrowIfNull(natural);
        ArgumentNullException.ThrowIfNull(path);
        if (natural.Layout is not { } layout)
        {
            return new PlacedText(null, 0, 0);
        }

        var fit = natural.LinesThatFit;
        var printed = natural.CanGrow ? layout.LineCount : Math.Min(layout.LineCount, fit);
        long growth = 0;
        for (var line = fit; line < printed; line++)
        {
            growth += HeightOf(layout, line);
        }

        while (printed > fit && !ReportUnits.Fits(shift + growth, share))
        {
            printed--;
            growth -= HeightOf(layout, printed);
        }

        // The heights of the lines are those of the first layout, for the room and for the offset: the ellipsis of a cut does not change the height
        // of the line that ends with it.
        var printedLayout = printed < layout.LineCount ? LayOutLines(natural.Element, natural.Text, natural.CanGrow, printed) : layout;
        if (printedLayout.IsTruncated)
        {
            _warnings.Add(ReportWarningKind.TextCut, path, null);
        }

        return new PlacedText(printedLayout, OffsetOf(natural.Element, layout, Math.Min(fit, printed)), growth);
    }

    /// <summary>
    /// Places a text that is known after the layout of its section, the number of a page, as a box that does not grow places it: with the lines that
    /// the box holds, its alignment, its direction and its place in the height, and an ellipsis and a warning where the text is cut.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="path">The path of the element, for the warning.</param>
    /// <param name="text">The text.</param>
    /// <returns>The text as it is printed.</returns>
    internal PlacedText PlaceFixed(ReportTextElement element, string path, string text) =>
        Place(Measure(element, text, canGrow: false), path, shift: 0, share: 0);

    private TextLayout LayOutLines(ReportTextElement element, string text, bool wrap, int? maxLines) => TextLayout.Create(
        text,
        element.Style,
        _fonts,
        new TextLayoutOptions
        {
            MaxWidth = ReportUnits.ToLength(ReportUnits.Of(element.Width)),
            MaxLines = maxLines,
            Wrap = wrap,
            Ellipsis = true,
            Align = element.Align,
            Direction = element.Direction,
            MissingGlyphs = _missingGlyphs,
        });

    private static long HeightOf(TextLayout layout, int line) => ReportUnits.Of(layout.Lines[line].Height);

    // Middle centres the lines that the box holds. A shift of one bit rounds an odd number down, below 0 as well. A line that is higher than its box
    // gives an offset below 0, which is kept: the line is centred on the box and stands out of it by the same on both sides.
    private static long OffsetOf(ReportTextElement element, TextLayout layout, int lines)
    {
        if (element.VerticalAlign != VerticalAlign.Middle)
        {
            return 0;
        }

        long held = 0;
        for (var line = 0; line < lines; line++)
        {
            held += HeightOf(layout, line);
        }

        return (ReportUnits.Of(element.Height) - held) >> 1;
    }
}
