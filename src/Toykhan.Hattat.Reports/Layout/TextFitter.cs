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
/// <param name="LeftOutFrom">Where in <paramref name="Text"/> the text that the most lines of the element leaves out begins, which the layout does
/// not have: the index of its first character. Null when the most lines leaves out nothing (the element has none, or the text has no more lines
/// than it allows).</param>
internal sealed record NaturalText(
    ReportTextElement Element,
    string Text,
    TextLayout? Layout,
    int LinesThatFit,
    bool CanGrow,
    int? LeftOutFrom = null);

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
    /// lines of the element holds for both: the layout has no more lines than it allows, and <see cref="NaturalText.LeftOutFrom"/> says where the
    /// text that it leaves out begins, so that <see cref="Place"/> can tell whether what is lost is only blank lines.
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

        return new NaturalText(element, text, layout, Math.Max(1, fit), canGrow, LeftOutByMostLines(element, text, canGrow, layout));
    }

    /// <summary>
    /// Decides how many lines are printed and what that does to the box. A box that does not grow prints the lines that it holds. A box that grows
    /// prints all its lines but for those that would take its slide and its growth together past the room of the section by more than 0.1 mm; the
    /// lines that the box holds are printed whatever the room. A text that is printed with fewer lines than it has is laid out again, once, with
    /// that many as its most, so that the last line ends with an ellipsis. A cut text, whether it has lines that are not printed or a line that is
    /// wider than the box, is told as one <see cref="ReportWarningKind.TextCut"/>. Lines that are not printed and are all blank (empty, white
    /// space, or only characters that print nothing, such as a zero width space) are no cut, for the box that cannot grow, for the most lines of
    /// the element and for the room that is left alike: nothing that can be seen is lost, so the text is laid out without them, with no ellipsis,
    /// and nothing is told.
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
        var printedLayout = LayOutPrinted(natural, layout, printed);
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

    // The layout of the lines that are printed. What is left out starts at the first line that is not printed, or where the most lines of the element
    // leaves out the text if all the lines of the layout are printed. If it has a character that can be seen, the last line that is printed ends with
    // an ellipsis (the layout is made with that many lines as its most). If it is blank, nothing that can be seen is lost: the text is laid out
    // without it, so that no line ends with a mark of a cut but a line that is wider than its box. The lines that are printed are the same in both,
    // because the text that is left out starts where a line starts, and the lines before it do not depend on what follows.
    private TextLayout LayOutPrinted(NaturalText natural, TextLayout layout, int printed)
    {
        var leftOut = printed < layout.LineCount ? layout.Lines[printed].TextStart : natural.LeftOutFrom;
        if (leftOut is not { } start)
        {
            return layout;
        }

        if (HasVisibleCharacter(natural.Text, start))
        {
            return printed < layout.LineCount ? LayOutLines(natural.Element, natural.Text, natural.CanGrow, printed) : layout;
        }

        return LayOutLines(natural.Element, natural.Text[..start], natural.CanGrow, natural.Element.MaxLines);
    }

    // Whether the text from an index to its end has a character that can be seen. A character cannot be seen if it is white space (what
    // char.IsWhiteSpace says: the spaces and every line end that the text engine knows: line feed, carriage return, line tabulation, form feed, next
    // line, the line and the paragraph separator) or if it is one of the characters that print nothing (see PrintsNothing). It does not depend on a
    // culture.
    private static bool HasVisibleCharacter(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]) && !PrintsNothing(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    // The characters that have no ink: the soft hyphen, the Arabic letter mark, the Mongolian vowel separator, the zero width characters and the
    // direction marks (U+200B to U+200F), the embeddings and overrides of the bidirectional algorithm (U+202A to U+202E), the word joiner and the
    // invisible operators (U+2060 to U+2064), the isolates and the deprecated format characters (U+2066 to U+206F) and the byte order mark. A text
    // that is copied from the web or written in Arabic has them often. They are a list and not the whole of the Unicode format class, which has
    // characters that are drawn (the Arabic number signs, U+0600 to U+0605 and U+06DD, for one).
    private static bool PrintsNothing(char character) => character is
        '\u00AD' or '\u061C' or '\u180E'
        or (>= '\u200B' and <= '\u200F')
        or (>= '\u202A' and <= '\u202E')
        or (>= '\u2060' and <= '\u2064')
        or (>= '\u2066' and <= '\u206F')
        or '\uFEFF';

    // Where the text that the most lines of the element leaves out begins, or null if it leaves out nothing. The layout of the lines that are
    // allowed cannot say: its last line ends with an ellipsis, which may have taken some of its text, and where its text ends is not where the
    // next line begins. A layout of one line more begins that line where the text that is left out begins. It is made without an ellipsis and
    // with no error for a character that no font has: only where its last line starts is wanted, and that line is not printed.
    private int? LeftOutByMostLines(ReportTextElement element, string text, bool wrap, TextLayout layout)
    {
        if (element.MaxLines is not { } most || most == int.MaxValue || layout.LineCount < most || !layout.IsTruncated)
        {
            return null;
        }

        var probe = TextLayout.Create(
            text,
            element.Style,
            _fonts,
            new TextLayoutOptions
            {
                MaxWidth = ReportUnits.ToLength(ReportUnits.Of(element.Width)),
                MaxLines = most + 1,
                Wrap = wrap,
                Ellipsis = false,
                Align = element.Align,
                Direction = element.Direction,
                MissingGlyphs = MissingGlyphBehavior.UsePlaceholderSilently,
            });
        return probe.LineCount > most ? probe.Lines[most].TextStart : null;
    }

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
