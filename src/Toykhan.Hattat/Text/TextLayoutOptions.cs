namespace Toykhan.Hattat;

/// <summary>
/// How a text is laid out: the width it is wrapped in, the number of lines it may have, what is done with the text that does not fit, how
/// the lines are aligned, and what is done with a character that no font has. All of it is optional; <c>new TextLayoutOptions()</c> lays the
/// text out in one line for each paragraph, as wide as the text is, and reports a character that is missing. The options are a value that
/// does not change; make another with <c>with</c>. They are checked when the layout is made (<see cref="TextLayout.Create"/>).
/// </summary>
public sealed record TextLayoutOptions
{
    /// <summary>
    /// The width that the text is wrapped in, above 0. <see langword="null"/> (the default) is no width: no line is wrapped, so each
    /// paragraph is one line however wide it is, and lines are not aligned (there is nothing to align them in): every line starts at
    /// the left edge, whatever <see cref="Align"/> says. A line that has a single cluster (a letter with its marks) wider than the width is
    /// wider than the width, as a line is never empty.
    /// </summary>
    public Length? MaxWidth { get; init; }

    /// <summary>
    /// The most lines the layout may have, 1 or more. <see langword="null"/> (the default) is no limit. Lines that come after the last one
    /// are left out and the layout is <see cref="TextLayout.IsTruncated"/>; if <see cref="Ellipsis"/> is on, the last line that is
    /// kept ends with the ellipsis. The paragraphs that start after the last line that is kept are not looked at, so a character
    /// in them that no font has is not reported.
    /// </summary>
    public int? MaxLines { get; init; }

    /// <summary>
    /// Whether the lines are wrapped to <see cref="MaxWidth"/>. The default is true. If it is false each paragraph is one line, and
    /// <see cref="MaxWidth"/>, if there is one, is the width that the lines are aligned in and that a line that is wider than it is cut
    /// to: with the ellipsis if <see cref="Ellipsis"/> is on, otherwise at the last cluster that fits. A line that is cut makes the layout
    /// <see cref="TextLayout.IsTruncated"/>.
    /// </summary>
    public bool Wrap { get; init; } = true;

    /// <summary>
    /// Whether the text that is left out is replaced by an ellipsis: the character "…" (U+2026) if a font has it, otherwise three full
    /// stops. The default is true. The ellipsis ends the last line that is kept when <see cref="MaxLines"/> leaves out text, and the
    /// lines that are cut to the width when <see cref="Wrap"/> is false. It is at the end of the text in the order in which the text is
    /// read: in right-to-left text it is at the left of the line. If it is false the text is cut with nothing in its place.
    /// </summary>
    public bool Ellipsis { get; init; } = true;

    /// <summary>
    /// Where the lines stand in <see cref="MaxWidth"/>. The default is <see cref="TextAlign.Start"/>, the edge where each paragraph
    /// starts. A line is aligned by its letters: the spaces that end it hang over the edge. Without a width there is nothing to align
    /// in, and every line starts at the left edge.
    /// </summary>
    public TextAlign Align { get; init; } = TextAlign.Start;

    /// <summary>
    /// The direction of the paragraphs. The default is <see cref="TextDirection.Auto"/>: each paragraph (the text between two line
    /// ends) takes the direction of its first letter that has one, so a text may have paragraphs of both directions.
    /// </summary>
    public TextDirection Direction { get; init; } = TextDirection.Auto;

    /// <summary>
    /// What is done with a character that none of the fonts has. The default is
    /// <see cref="MissingGlyphBehavior.WarnAndUsePlaceholder"/>.
    /// </summary>
    public MissingGlyphBehavior MissingGlyphs { get; init; } = MissingGlyphBehavior.WarnAndUsePlaceholder;
}
