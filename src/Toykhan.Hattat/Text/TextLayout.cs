using System.Buffers;
using System.Collections.ObjectModel;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat;

/// <summary>
/// A text laid out in lines: where each line starts and ends in the text, how wide, how high and where its baseline is. It is made
/// with <see cref="Create"/>, from a text, a style and the fonts of an application, and does not change afterwards. A layout is what
/// the measures of a text are read from (its <see cref="Width"/>, <see cref="Height"/> and <see cref="LineCount"/>), and what is
/// drawn when the text is put on a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paragraphs.</b> The text is divided into paragraphs at the places where a line must end (line feed, carriage return, the two
/// together, the line and paragraph separators and the line tabulation, form feed and next line characters: UAX #14). A paragraph keeps
/// the character that ends it. A text that ends with a line end has no empty line after it; two line ends in a row make an empty line, as in
/// <c>"a\n\nb"</c>, which has three. Each paragraph has a line at least, an empty one too, and its own direction
/// (<see cref="TextLayoutOptions.Direction"/>).
/// </para>
/// <para>
/// <b>Lines.</b> A paragraph is wrapped in <see cref="TextLayoutOptions.MaxWidth"/> at the places that UAX #14 allows, and a word that
/// is wider than the width is broken between clusters. The spaces that end a line hang over its edge and are not counted in its
/// <see cref="TextLine.Width"/>. Right-to-left text is put in the order in which it is seen (UAX #9).
/// </para>
/// <para>
/// <b>Height.</b> The height of a line is that which the fonts ask for: the ascent, the descent and the line gap that the font file gives
/// (the typographic metrics of the OS/2 table if the font asks for them, otherwise those of the hhea table), the largest of each of
/// the fonts that the paragraph uses; or the size times <see cref="TextStyle.LineHeight"/> if the style has one. The baseline is
/// at the distance of the ascent below the top of the line, and in the middle of what a line has over the ascent and the descent if
/// the line is higher than that. All of it is counted in whole numbers of 1/64 of a point, so that the same text has the same lines on
/// every system.
/// </para>
/// <para>
/// <b>Cutting.</b> <see cref="TextLayoutOptions.MaxLines"/> leaves out the lines after the last that is allowed;
/// <see cref="TextLayoutOptions.Wrap"/> false, with a width, cuts a line that is too wide. Where the text is cut the ellipsis is put
/// (<see cref="TextLayoutOptions.Ellipsis"/>), and <see cref="IsTruncated"/> tells that something was cut. <see cref="Text"/> is
/// not changed: <see cref="TextLine.TextStart"/> and <see cref="TextLine.TextLength"/> show the text that is kept, and the ellipsis is
/// only in the glyphs of the line.
/// </para>
/// <para>
/// A layout can be made from any number of threads at once with the same <see cref="FontCollection"/>, which is frozen when the first
/// one is made (fonts and the fallback chain can no longer be added). A layout and its lines can be read from any number of threads.
/// </para>
/// <para>
/// A layout keeps the collection that it was made with (its glyphs belong to the fonts of it), so the collection stays in memory as long as any
/// layout of it does.
/// </para>
/// </remarks>
public sealed class TextLayout
{
    private static readonly TextLayoutOptions DefaultOptions = new();

    // The characters after which UAX #14 makes a break mandatory (rules LB4 and LB5), by the class that each has: BK (the line tabulation U+000B,
    // the form feed U+000C, the line separator U+2028 and the paragraph separator U+2029), CR (the carriage return), LF (the line feed) and NL
    // (next line, U+0085). A carriage return that a line feed follows is one end of a line with it (CR x LF), which ParagraphEnd takes into account.
    // No other character has one of these classes (a test holds it over the whole code space), and the ends that they give are those that the line
    // breaker gives (a test holds it for every character and every start).
    private static readonly SearchValues<char> LineEnds = SearchValues.Create("\n\r\v\f\U00000085\U00002028\U00002029");

    private TextLayout(
        string text,
        Length width,
        Length height,
        bool isTruncated,
        ReadOnlyCollection<TextLine> lines,
        ReadOnlyCollection<HattatWarning> warnings,
        ReadOnlyCollection<LayoutLine> layoutLines,
        ReadOnlyCollection<int> baselinesFixed,
        ReadOnlyCollection<TextDecoration[]> decorations,
        FontCollection fonts)
    {
        Text = text;
        Width = width;
        Height = height;
        IsTruncated = isTruncated;
        Lines = lines;
        Warnings = warnings;
        LayoutLines = layoutLines;
        BaselinesFixed = baselinesFixed;
        Decorations = decorations;
        Fonts = fonts;
    }

    /// <summary>The text that was laid out, as it was given: it does not change when a line is cut.</summary>
    public string Text { get; }

    /// <summary>The width of the widest line: from its first letter to its last, without the spaces that end a line and hang over its edge.</summary>
    public Length Width { get; }

    /// <summary>The height of the layout: the heights of its lines added.</summary>
    public Length Height { get; }

    /// <summary>The number of lines; at least 1 (an empty text is one empty line).</summary>
    public int LineCount => Lines.Count;

    /// <summary>The lines, in the order of the text.</summary>
    public IReadOnlyList<TextLine> Lines { get; }

    /// <summary>
    /// Whether the text was cut: lines were left out because of <see cref="TextLayoutOptions.MaxLines"/>, or a line was cut because it is
    /// wider than <see cref="TextLayoutOptions.MaxWidth"/> and <see cref="TextLayoutOptions.Wrap"/> is false. It is true whether or not an
    /// ellipsis took the place of what was left out.
    /// </summary>
    public bool IsTruncated { get; }

    /// <summary>
    /// What the library has to say about the fonts of the text, each warning once: a character that no font has, a family that is
    /// not registered, a weight or a slant that a font has no face of, a variable font. The last two are said for each font that
    /// draws some of the text, by name, and for no font that draws none of it. What the application does with them is its decision;
    /// nothing is done silently.
    /// </summary>
    public IReadOnlyList<HattatWarning> Warnings { get; }

    /// <summary>
    /// The lines as the layout makes them, for drawing: the glyph runs of each line in the order in which they are seen, with their
    /// positions from the left edge of the width. The indices of a line and of its fragments count from the start of <see cref="Text"/>.
    /// The fragment of an ellipsis has a length of 0.
    /// </summary>
    internal IReadOnlyList<LayoutLine> LayoutLines { get; }

    /// <summary>
    /// The baseline of each line in 1/64 of a point, counted from the top edge of the layout: the heights of the lines before it, and its
    /// baseline in its own line. Positions of a line that is farther from the top than an int can count (33 million points) stop at the largest number.
    /// </summary>
    internal IReadOnlyList<int> BaselinesFixed { get; }

    /// <summary>
    /// The underline and the strikeout of each line, in the order in which they are drawn, before the letters of the line; none for a line that has
    /// no letters and for a style that has neither. Their places are counted as those of <see cref="LayoutLines"/> and <see cref="BaselinesFixed"/>.
    /// </summary>
    internal IReadOnlyList<TextDecoration[]> Decorations { get; }

    /// <summary>
    /// The collection of fonts that the layout was made with: the glyphs of its lines belong to its fonts, so a page of a document that has another
    /// collection does not take the layout (see <see cref="Page.AddText(TextLayout, Length, Length, Color)"/>).
    /// </summary>
    internal FontCollection Fonts { get; }

    /// <summary>One line that is kept, with what it needs to be measured: its paragraph, the height of the lines of that paragraph and their baseline in them.</summary>
    private readonly record struct Placed(LayoutLine Line, ShapedParagraph Paragraph, int Height, int Baseline);

    /// <summary>Lays the text out.</summary>
    /// <param name="text">The text. It may be empty, and has no limit of length; any character is allowed.</param>
    /// <param name="style">
    /// The style of the whole text: the font family, the size from above 0 to 10,000 points, the weight from 1 to 1000, the line height
    /// from above 0 to 10 times the size, and the language.
    /// </param>
    /// <param name="fonts">The fonts of the application. The collection is frozen: fonts can no longer be added to it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TextLayoutOptions"/>.</param>
    /// <returns>The layout of the text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/>, <paramref name="style"/> or <paramref name="fonts"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size, the weight or the line height of <paramref name="style"/> is outside what is allowed, or an option is: the width is not
    /// above 0, the number of lines is not 1 or more, or the alignment, the direction or the behavior for missing characters is not
    /// one of the defined values.
    /// </exception>
    /// <exception cref="ArgumentException">The style has no font family.</exception>
    /// <exception cref="HattatFontException">
    /// A character is missing and <see cref="TextLayoutOptions.MissingGlyphs"/> is <see cref="MissingGlyphBehavior.ThrowException"/>, or the
    /// family of the style is not registered and the collection has no fallback chain.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public static TextLayout Create(string text, TextStyle style, FontCollection fonts, TextLayoutOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(fonts);
        options ??= DefaultOptions;
        ValidateStyle(style);
        ValidateOptions(options);

        var matcher = fonts.Matcher;
        var warnings = new List<HattatWarning>();
        var maxWidth = options.MaxWidth is { } width ? WidthFixed(width) : int.MaxValue;

        var placed = LayOutParagraphs(text, style, matcher, options, maxWidth, warnings, out var dropped);
        var cut = CutLines(placed, dropped, text, style, matcher, options, maxWidth, warnings);
        return Measure(text, placed, dropped || cut, warnings, TextDecorator.Create(style, matcher), fonts);
    }

    // The lines of the paragraphs, in order, as many as are kept. The paragraphs end where a line must end, which is found for each paragraph
    // from where it starts (see ParagraphEnd); each is shaped and made into lines on its own, and none is looked at that comes after the
    // last line that is kept, not even to find where it ends. A paragraph that is not wrapped is made without a width, and is moved into it
    // afterwards (see CutLines). dropped is whether there is text after the last line that is kept.
    private static List<Placed> LayOutParagraphs(
        string text,
        TextStyle style,
        FontMatcher matcher,
        TextLayoutOptions options,
        int maxWidth,
        List<HattatWarning> warnings,
        out bool dropped)
    {
        var maxLines = options.MaxLines ?? int.MaxValue;
        var placed = new List<Placed>();
        dropped = false;
        var start = 0;
        do
        {
            if (placed.Count >= maxLines)
            {
                dropped = true;
                break;
            }

            var end = ParagraphEnd(text, start);
            var paragraph = ShapedParagraph.Shape(text, start, end - start, style, options.Direction, matcher, options.MissingGlyphs, warnings);
            var lines = LineBuilder.Build(paragraph, text, style, options.Wrap ? maxWidth : int.MaxValue, options.Align, matcher, options.MissingGlyphs, warnings);
            var (height, baseline) = Vertical(paragraph, style);
            foreach (var line in lines)
            {
                if (placed.Count == maxLines)
                {
                    dropped = true;
                    break;
                }

                placed.Add(new Placed(line, paragraph, height, baseline));
            }

            start = end;
        }
        while (!dropped && start < text.Length);

        return placed;
    }

    // The lines that are cut: a line of a paragraph that is not wrapped and is wider than the width, and the last line when text is left
    // out after it (both with the ellipsis if it is on). The lines that are not wrapped and fit are put where they are aligned. A line
    // that the line builder made for the width is aligned already. Returns whether a line was cut for being wider than the width.
    private static bool CutLines(
        List<Placed> placed,
        bool dropped,
        string text,
        TextStyle style,
        FontMatcher matcher,
        TextLayoutOptions options,
        int maxWidth,
        List<HattatWarning> warnings)
    {
        var notWrappedInAWidth = !options.Wrap && options.MaxWidth is not null;
        Ellipsizer? ellipsizer = null;
        var cut = false;
        for (var i = 0; i < placed.Count; i++)
        {
            var item = placed[i];
            var line = item.Line;
            var overflows = notWrappedInAWidth && line.WidthFixed > maxWidth;
            var closes = dropped && options.Ellipsis && i == placed.Count - 1;
            if (overflows || closes)
            {
                ellipsizer ??= new Ellipsizer(style, matcher, options.MissingGlyphs, warnings);
                var result = ellipsizer.Cut(item.Paragraph, text, line, maxWidth, options.Align, options.Ellipsis);

                // A line that has a single cluster that is wider than the width, cut without an ellipsis, stays as it is.
                cut |= overflows && (options.Ellipsis || result.TextLength < line.TextLength);
                line = result;
            }
            else if (notWrappedInAWidth)
            {
                line = LineAlignment.Align(line, maxWidth, options.Align, (item.Paragraph.Bidi.ParagraphLevel & 1) != 0);
            }

            placed[i] = item with { Line = line };
        }

        return cut;
    }

    // The measures of the layout, and its lines with indices that count from the start of the text.
    private static TextLayout Measure(
        string text, List<Placed> placed, bool isTruncated, List<HattatWarning> warnings, TextDecorator? decorator, FontCollection fonts)
    {
        var textLines = new TextLine[placed.Count];
        var layoutLines = new LayoutLine[placed.Count];
        var baselines = new int[placed.Count];
        var decorations = new TextDecoration[placed.Count][];
        long top = 0;
        long widest = 0;
        for (var i = 0; i < placed.Count; i++)
        {
            var item = placed[i];
            var line = Rebase(item.Line, item.Paragraph.Start);
            var baseline = top + item.Baseline;
            var (inkUp, inkDown) = InkMeter.Measure(line);
            var rightToLeft = (item.Paragraph.Bidi.ParagraphLevel & 1) != 0;
            decorations[i] = decorator?.For(line, rightToLeft) ?? [];
            layoutLines[i] = line;
            baselines[i] = (int)Math.Clamp(baseline, int.MinValue, int.MaxValue);
            textLines[i] = new TextLine(
                line.TextStart,
                line.TextLength,
                Points(line.WidthFixed),
                Points(baseline),
                Points(item.Height),
                Points(baseline - inkUp),
                Points(baseline + inkDown),
                rightToLeft);
            widest = Math.Max(widest, line.WidthFixed);
            top += item.Height;
        }

        return new TextLayout(
            text,
            Points(widest),
            Points(top),
            isTruncated,
            new ReadOnlyCollection<TextLine>(textLines),
            new ReadOnlyCollection<HattatWarning>(warnings.Distinct().ToArray()),
            new ReadOnlyCollection<LayoutLine>(layoutLines),
            new ReadOnlyCollection<int>(baselines),
            new ReadOnlyCollection<TextDecoration[]>(decorations),
            fonts);
    }

    // A length that is a whole number of 1/64 of a point (an int or a long of them): an exact number of points.
    private static Length Points(long fixedPoints) => Length.Pt(fixedPoints / 64.0);

    // The width in 1/64 of a point as the line builder takes it, to the nearest (a half goes away from zero): a width that an int cannot hold
    // is the largest number but one, because the largest is "no width".
    private static int WidthFixed(Length width) =>
        (int)Math.Min(Math.Round(width.Points * Fixed.One, MidpointRounding.AwayFromZero), int.MaxValue - 1);

    // The end of the paragraph that starts at the index: after the first character from there that ends a line, with the line feed that follows it
    // if that is a carriage return, or else the end of the text (which is the end of an empty text too, and of any index that is at or past the
    // end). These are the places where UAX #14 makes a break mandatory (LB4, LB5), found by looking at the characters from the start of the
    // paragraph to its end, and not by breaking the whole text into lines: the text that comes after the last paragraph that is laid out is not
    // gone through.
    internal static int ParagraphEnd(string text, int start)
    {
        if (start >= text.Length)
        {
            return text.Length;
        }

        var found = text.AsSpan(start).IndexOfAny(LineEnds);
        if (found < 0)
        {
            return text.Length;
        }

        var end = start + found + 1;
        return text[end - 1] == '\r' && end < text.Length && text[end] == '\n' ? end + 1 : end;
    }

    // The height of the lines of a paragraph, and the distance of their baseline from their top, in 1/64 of a point. The height is that
    // of the fonts of the paragraph, or the size times the line height of the style; the baseline is below the top by the ascent plus half of
    // what the height has over the ascent and the descent (whole numbers: the half of a negative number is rounded toward zero).
    private static (int Height, int Baseline) Vertical(ShapedParagraph paragraph, TextStyle style)
    {
        long content = (long)paragraph.AscentFixed + paragraph.DescentFixed;
        var height = style.LineHeight is { } factor ? Fixed.FromPoints(style.Size * factor) : Saturate(content + paragraph.LineGapFixed);
        return (height, Saturate(((height - content) / 2) + paragraph.AscentFixed));
    }

    private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    // The line with the indices of the text and of its fragments moved from counting from the start of the paragraph to counting from the start of the text.
    private static LayoutLine Rebase(LayoutLine line, int offset)
    {
        if (offset == 0)
        {
            return line;
        }

        var fragments = new LineFragment[line.Fragments.Count];
        for (var i = 0; i < fragments.Length; i++)
        {
            fragments[i] = line.Fragments[i] with { TextStart = line.Fragments[i].TextStart + offset };
        }

        return line with { TextStart = line.TextStart + offset, Fragments = Array.AsReadOnly(fragments) };
    }

    private static void ValidateStyle(TextStyle style)
    {
        if (style.FontFamily is null)
        {
            throw new ArgumentException("The style has no font family.", nameof(style));
        }

        if (!(style.Size > 0 && style.Size <= 10_000))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style.Size, "The font size must be greater than 0 and at most 10,000.");
        }

        if (style.Weight is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(style), style.Weight, "The font weight must be from 1 to 1000.");
        }

        if (style.LineHeight is { } lineHeight && !(lineHeight > 0 && lineHeight <= 10))
        {
            throw new ArgumentOutOfRangeException(nameof(style), lineHeight, "The line height must be greater than 0 and at most 10.");
        }
    }

    private static void ValidateOptions(TextLayoutOptions options)
    {
        if (options.MaxWidth is { } width && !(width.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options), width, "The maximum width must be greater than 0.");
        }

        if (options.MaxLines is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxLines, "The maximum number of lines must be 1 or more.");
        }

        if (options.Align is not (TextAlign.Start or TextAlign.End or TextAlign.Left or TextAlign.Right or TextAlign.Center))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Align, "The alignment is not one of the defined values.");
        }

        if (options.Direction is not (TextDirection.Auto or TextDirection.LeftToRight or TextDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Direction, "The direction is not one of the defined values.");
        }

        if (options.MissingGlyphs is not (MissingGlyphBehavior.WarnAndUsePlaceholder or MissingGlyphBehavior.ThrowException or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MissingGlyphs, "The behavior for missing characters is not one of the defined values.");
        }
    }
}
