using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat;

/// <summary>
/// A page of a <see cref="Document"/>. It is made by <see cref="Document.AddPage(PageSize, Length)"/>. What is added to it has its
/// position counted from the top left corner of the content area, which is the page without its margins; y grows downward.
/// </summary>
/// <remarks>
/// Items lie over each other in the order in which they are added. An item that is partly or all outside the content area or the page is
/// kept as it is: nothing is cut. A page does not support two threads that add to it at the same time, nor one that adds to it while the document
/// is written or drawn; a page that is done is read by any number of threads (see <see cref="Document"/>).
/// </remarks>
public sealed class Page
{
    // A position in 1/64 of a point is kept as a number of 64 bits that stops at this size (far beyond what an int holds), so that a margin
    // that is added later cannot take it back inside the range of an int, and a length of any size has a value.
    private const double Limit = 4e12;

    private readonly Document _document;
    private readonly int _leftFixed;
    private readonly int _topFixed;
    private readonly int _widthFixed;
    private readonly int _heightFixed;
    private readonly List<Entry> _entries = [];

    internal Page(Document document, PageSize size, Length left, Length top, Length right, Length bottom)
    {
        _document = document;
        Size = size;
        ContentWidth = size.Width - left - right;
        ContentHeight = size.Height - top - bottom;
        _leftFixed = Fixed.FromPoints(left.Points);
        _topFixed = Fixed.FromPoints(top.Points);
        _widthFixed = Fixed.FromPoints(size.Width.Points);
        _heightFixed = Fixed.FromPoints(size.Height.Points);
    }

    /// <summary>The size of the page.</summary>
    public PageSize Size { get; }

    /// <summary>The width of the content area: the width of the page without the left and the right margin.</summary>
    public Length ContentWidth { get; }

    /// <summary>The height of the content area: the height of the page without the top and the bottom margin.</summary>
    public Length ContentHeight { get; }

    /// <summary>
    /// Lays a text out in the box and puts it on the page. The layout is made now, with the fonts of the document, and is given back so that
    /// its measures (<see cref="TextLayout.Height"/>, <see cref="TextLayout.LineCount"/>) can be used to place what comes next. The
    /// warnings of the layout are added to <see cref="Document.Warnings"/>.
    /// </summary>
    /// <param name="box">The box.</param>
    /// <returns>The layout of the text as it is printed: with the lines that the box has room for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="box"/>, or its text or its style, is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width of the box is not above 0, its height is negative, its number of lines is below 1, its alignment or direction is not
    /// one of the defined values, or the style is outside what <see cref="TextLayout.Create"/> accepts.
    /// </exception>
    /// <exception cref="HattatFontException">
    /// A character is missing and the document says <see cref="MissingGlyphBehavior.ThrowException"/>, or the family of the style is not
    /// registered and the collection has no fallback chain.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <remarks>If an exception is thrown nothing of the box is added to the page and no warning to the document.</remarks>
    public TextLayout AddText(TextBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        if (box.Text is null)
        {
            throw new ArgumentNullException(nameof(box), "The text of the box is null.");
        }

        if (box.Style is null)
        {
            throw new ArgumentNullException(nameof(box), "The style of the box is null.");
        }

        if (!(box.Width.Points > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Width, "The width of the box must be greater than 0.");
        }

        if (box.Height is { } boxHeight && !(boxHeight.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(box), boxHeight, "The height of the box must not be negative.");
        }

        if (box.MaxLines is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.MaxLines, "The maximum number of lines must be 1 or more.");
        }

        if (box.Align is not (TextAlign.Start or TextAlign.End or TextAlign.Left or TextAlign.Right or TextAlign.Center))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Align, "The alignment is not one of the defined values.");
        }

        if (box.Direction is not (TextDirection.Auto or TextDirection.LeftToRight or TextDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box.Direction, "The direction is not one of the defined values.");
        }

        var layout = LayOut(box);
        _document.AddWarnings(layout.Warnings);
        _entries.Add(new TextEntry(Fx(box.X), Fx(box.Y), layout, box.Style.Color));
        return layout;
    }

    /// <summary>
    /// Puts a text on the page that is already laid out (<see cref="TextLayout.Create"/>), as it is: nothing is laid out again. The layout is
    /// made once and may be put on any number of pages, and in any number of documents that have its collection of fonts; what is put on a
    /// page does not change when the layout is put somewhere else. The warnings of the layout are added to <see cref="Document.Warnings"/>.
    /// </summary>
    /// <param name="layout">The layout. It is made with the font collection of the document.</param>
    /// <param name="x">The distance of the left edge of the width that the lines were aligned in (<see cref="TextLayoutOptions.MaxWidth"/>) from the
    /// left edge of the content area of the page.</param>
    /// <param name="y">The distance of the top edge of the first line from the top edge of the content area of the page (it grows downward).</param>
    /// <param name="color">The colour of the text. The layout has no colour; a colour that cannot be seen is accepted and draws nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is null.</exception>
    /// <exception cref="ArgumentException">The layout was made with another <see cref="FontCollection"/> than that of the document.</exception>
    /// <exception cref="ObjectDisposedException">The font collection of the document has been disposed.</exception>
    /// <remarks>
    /// What this draws is what <see cref="AddText(TextBox)"/> draws for the layout that it gives back, when the box is at the same place and the
    /// style has the same colour. What the document is to do about a character that no font has (<see cref="DocumentOptions.MissingGlyphs"/>) is
    /// for the layouts that it makes itself: a layout that is made already has its warnings, which are added to the document, and it is never an
    /// error here. If an exception is thrown nothing is added to the page and no warning to the document.
    /// </remarks>
    public void AddText(TextLayout layout, Length x, Length y, Color color)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!ReferenceEquals(layout.Fonts, _document.Fonts))
        {
            throw new ArgumentException("The layout was made with another font collection than that of the document.", nameof(layout));
        }

        // The page is saved with the fonts of the collection, so a collection that is disposed stops the layout here and not in SavePdf.
        _document.Fonts.ThrowIfDisposed();
        _document.AddWarnings(layout.Warnings);
        _entries.Add(new TextEntry(Fx(x), Fx(y), layout, color));
    }

    /// <summary>
    /// Puts an image on the page, in a box. The box is made as large as it can be in the box without changing the proportions of the image (a
    /// small image is made larger), and what the box has over stands where <see cref="ImageBox.Align"/> says.
    /// </summary>
    /// <param name="box">The box.</param>
    /// <exception cref="ArgumentNullException"><paramref name="box"/> or its image is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width or the height of the box is not above 0, or its alignment is not one of the defined values.
    /// </exception>
    /// <remarks>If an exception is thrown nothing is added to the page.</remarks>
    public void AddImage(ImageBox box) => throw new NotImplementedException();

    /// <summary>Puts a straight line on the page, with flat ends. A line that cannot be seen (it has no thickness or a fully transparent colour) is accepted and draws nothing.</summary>
    /// <param name="x1">The x of the first end.</param>
    /// <param name="y1">The y of the first end.</param>
    /// <param name="x2">The x of the second end.</param>
    /// <param name="y2">The y of the second end.</param>
    /// <param name="thickness">The thickness; 0 or more.</param>
    /// <param name="color">The colour.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is negative.</exception>
    public void AddLine(Length x1, Length y1, Length x2, Length y2, Length thickness, Color color)
    {
        if (!(thickness.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(thickness), thickness, "The thickness of a line must not be negative.");
        }

        var thicknessFixed = Fx(thickness);
        if (color.Alpha == 0 || thicknessFixed == 0)
        {
            return;
        }

        _entries.Add(new LineEntry(Fx(x1), Fx(y1), Fx(x2), Fx(y2), thicknessFixed, color));
    }

    /// <summary>
    /// Puts a rectangle on the page. A rectangle that cannot be seen (no fill, and no outline or an outline that has no width) is accepted
    /// and draws nothing. The outline is drawn inside the rectangle.
    /// </summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rectangle"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width, the height or the stroke width of the rectangle is negative.</exception>
    public void AddRectangle(Rectangle rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);
        if (!(rectangle.Width.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.Width, "The width of a rectangle must not be negative.");
        }

        if (!(rectangle.Height.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.Height, "The height of a rectangle must not be negative.");
        }

        if (!(rectangle.StrokeWidth.Points >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle.StrokeWidth, "The stroke width of a rectangle must not be negative.");
        }

        var strokeWidth = Fx(rectangle.StrokeWidth);
        var fillSeen = rectangle.Fill.Alpha > 0;
        var strokeSeen = rectangle.Stroke.Alpha > 0 && strokeWidth > 0;
        if (!fillSeen && !strokeSeen)
        {
            return;
        }

        _entries.Add(new RectEntry(
            Fx(rectangle.X),
            Fx(rectangle.Y),
            Fx(rectangle.Width),
            Fx(rectangle.Height),
            fillSeen ? rectangle.Fill : Color.Transparent,
            strokeSeen ? rectangle.Stroke : Color.Transparent,
            strokeSeen ? strokeWidth : 0));
    }

    /// <summary>What is drawn on the page: its items in the order in which they were added, with the margin added to every position.</summary>
    internal DisplayList BuildDisplayList()
    {
        var items = new List<DisplayItem>(_entries.Count);
        foreach (var entry in _entries)
        {
            switch (entry)
            {
                case TextEntry text:
                    AddGlyphRuns(items, text);
                    break;
                case LineEntry line:
                    items.Add(new LineItem(
                        X(line.X1),
                        Y(line.Y1),
                        X(line.X2),
                        Y(line.Y2),
                        Saturate(line.Thickness),
                        line.Color));
                    break;
                case RectEntry rect:
                    items.Add(new RectItem(
                        X(rect.X),
                        Y(rect.Y),
                        Saturate(rect.Width),
                        Saturate(rect.Height),
                        rect.Fill,
                        rect.Stroke,
                        Saturate(rect.StrokeWidth)));
                    break;
            }
        }

        return new DisplayList(_widthFixed, _heightFixed, items);
    }

    // The layout of the box. Without a height it is the layout in the width with the options of the box. With one, the height of the first
    // line is found with a layout of one line (the one line that the box prints at least, with no ellipsis: what that layout says is not kept),
    // and the box is laid out with as many lines as that height fits in it (at least one, and at most MaxLines). So it is the box that MaxLines
    // cuts to that number of lines. Its warnings and its errors are those of the paragraphs that have a printed line (the part of the last one
    // that is cut off too), not of the paragraphs that start after it.
    // The numbers are whole 1/64 of a point.
    private TextLayout LayOut(TextBox box)
    {
        var fonts = _document.Fonts;
        var options = new TextLayoutOptions
        {
            MaxWidth = box.Width,
            MaxLines = box.MaxLines,
            Wrap = box.Wrap,
            Ellipsis = box.Ellipsis,
            Align = box.Align,
            Direction = box.Direction,
            MissingGlyphs = _document.MissingGlyphs,
        };
        if (box.Height is not { } height)
        {
            return TextLayout.Create(box.Text, box.Style, fonts, options);
        }

        var first = TextLayout.Create(box.Text, box.Style, fonts, options with { MaxLines = 1, Ellipsis = false });
        var lineFixed = Math.Round(first.Lines[0].Height.Points * Fixed.One, MidpointRounding.AwayFromZero);
        var heightFixed = Math.Round(height.Points * Fixed.One, MidpointRounding.AwayFromZero);
        var fits = lineFixed <= 0 ? int.MaxValue : (int)Math.Clamp(Math.Floor(heightFixed / lineFixed), 1, int.MaxValue);
        var lines = Math.Min(fits, box.MaxLines ?? int.MaxValue);
        return TextLayout.Create(box.Text, box.Style, fonts, options with { MaxLines = lines });
    }

    // The glyph runs of the lines of a text, line by line; the runs of a line in the order of the text (see DisplayList). The run of an item has the text of the
    // source that its fragment stands for, and not the text that the shaper was given (see RunText): the file is read for the text that was put in.
    private void AddGlyphRuns(List<DisplayItem> items, TextEntry entry)
    {
        var layout = entry.Layout;
        for (var i = 0; i < layout.LayoutLines.Count; i++)
        {
            var fragments = layout.LayoutLines[i].Fragments;
            var baseline = Y(entry.Y + layout.BaselinesFixed[i]);
            foreach (var index in LogicalOrder(fragments))
            {
                var fragment = fragments[index];
                if (fragment.Run.GlyphIds.Length == 0)
                {
                    continue;
                }

                var run = RunText.OfSource(fragment.Run, layout.Text.AsSpan(fragment.TextStart, fragment.TextLength));
                if (run is not null)
                {
                    items.Add(new GlyphRunItem(run, X(entry.X + fragment.XFixed), baseline, entry.Color));
                }
            }
        }
    }

    // The indices of the fragments of a line in the order of the text: by where their text starts. The fragment that has no text (the ellipsis)
    // comes after all of them; fragments that start at the same place keep the order they have in the line, so the result is the same each time.
    private static int[] LogicalOrder(IReadOnlyList<LineFragment> fragments)
    {
        var order = new int[fragments.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        if (order.Length > 1)
        {
            Array.Sort(order, (a, b) =>
            {
                var byText = Key(fragments[a]).CompareTo(Key(fragments[b]));
                return byText != 0 ? byText : a.CompareTo(b);
            });
        }

        return order;

        static long Key(LineFragment fragment) => fragment.TextLength == 0 ? long.MaxValue : fragment.TextStart;
    }

    private int X(long contentX) => Saturate(contentX + _leftFixed);

    private int Y(long contentY) => Saturate(contentY + _topFixed);

    private static int Saturate(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    // A length as a whole number of 1/64 of a point, to the nearest (a half goes away from zero), and no further from zero than the limit.
    private static long Fx(Length length) => (long)Math.Clamp(Math.Round(length.Points * Fixed.One, MidpointRounding.AwayFromZero), -Limit, Limit);

    private abstract record Entry;

    private sealed record TextEntry(long X, long Y, TextLayout Layout, Color Color) : Entry;

    private sealed record LineEntry(long X1, long Y1, long X2, long Y2, long Thickness, Color Color) : Entry;

    private sealed record RectEntry(long X, long Y, long Width, long Height, Color Fill, Color Stroke, long StrokeWidth) : Entry;
}
