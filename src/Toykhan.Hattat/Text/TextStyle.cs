namespace Toykhan.Hattat;

/// <summary>
/// How a piece of text looks: the font it is set in, its size, weight and slant, its color, the lines under and through it,
/// the height of its lines and the language it is written in. A style is a value that does not change; make another with <c>with</c>.
/// The whole text of a text box has one style.
/// </summary>
public sealed record TextStyle
{
    /// <summary>
    /// The family of the font, as the font registers under it in the <see cref="FontCollection"/> (the name is compared
    /// without regard to case). Each character is drawn with the first font that has a glyph for it: the face of this family
    /// that matches <see cref="Weight"/> and <see cref="Italic"/>, then the face of each family of the fallback chain
    /// (<see cref="FontCollection.SetFallback"/>) in order. A family that is not registered is reported and the first family of
    /// the chain is used instead.
    /// </summary>
    /// <remarks>
    /// A combining mark stays with the character before it, in the font that has glyphs for both; if the first font that has the
    /// character does not have the mark, the two move on to the next font together. A space, a digit or a punctuation mark (a
    /// character that belongs to no script) keeps the font of the character before it if that font has a glyph for it, as
    /// long as it is in the same run of one direction and one script. A character that starts such a run is looked up in
    /// the order of the chain: the European digits in a sentence of Arabic, which are a left-to-right run of their own, are drawn
    /// in the family that was asked for if it has digits, and in the first font of the chain that has them if not.
    /// </remarks>
    public required string FontFamily { get; init; }

    /// <summary>The size of the font in points: above 0 and at most 10,000. The default is 10.</summary>
    public double Size { get; init; } = 10;

    /// <summary>
    /// The weight of the font from 1 to 1000 (400 is regular, 700 is bold). The default is 400. When the family has no face of
    /// exactly this weight the nearest is used (the heavier one when two are equally near) and the layout reports it;
    /// the text is never made bolder by drawing it again.
    /// </summary>
    public int Weight { get; init; } = 400;

    /// <summary>
    /// Whether the font is italic. When the family has no italic face an upright one is used and the layout reports it; the
    /// text is never slanted artificially.
    /// </summary>
    public bool Italic { get; init; }

    /// <summary>The color of the text. The default is black.</summary>
    public Color Color { get; init; } = Color.Black;

    /// <summary>
    /// Whether a line is drawn under the text. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each printed line has one straight line along it, from its first letter to its last: the spaces that start a line are under it, the spaces
    /// that end it and hang over its edge are not, the ellipsis of a line that is cut is, and a line that is empty or has only spaces has none. A
    /// tab and a no-break space do not hang: they are a part of the width of their line and the line runs under them, also where they end a line or
    /// are all that it has. It is in the color of the text and is drawn before the letters of its line, so a letter that hangs crosses it; in a
    /// color that is not opaque the two are darker where they cross.
    /// </para>
    /// <para>
    /// Its place and thickness are those that the font file gives for the face of <see cref="FontFamily"/> that <see cref="Weight"/> and
    /// <see cref="Italic"/> choose (the first family of the fallback chain if the family is not registered), whichever fonts draw the letters,
    /// and are taken from the size alone for a font that gives no usable value. It changes nothing in the layout: the lines, their measures and
    /// the warnings are those of the same style without it.
    /// </para>
    /// </remarks>
    public bool Underline { get; init; }

    /// <summary>
    /// Whether a line is drawn through the text. The default is <see langword="false"/>. It runs as far along each line as the line of
    /// <see cref="Underline"/> does, at the height that the font gives for striking text out, and like it is drawn before the letters.
    /// </summary>
    public bool Strikethrough { get; init; }

    /// <summary>
    /// The height of a line as a multiple of <see cref="Size"/> (1.2 for a line that is 20 percent higher than the text), above
    /// 0 and at most 10. <see langword="null"/> (the default) is the height that the font asks for: its ascent, its descent
    /// and its line gap together.
    /// </summary>
    public double? LineHeight { get; init; }

    /// <summary>
    /// The language the text is written in, as a BCP 47 tag (<c>"tr"</c>, <c>"ar"</c>, <c>"ro"</c>). It decides which of
    /// the forms of a letter a font has for a language is used; most fonts have none, and then it changes nothing.
    /// <see langword="null"/> (the default), an empty text and white space mean that the language is not known: the language
    /// of the machine is never used, so the same text looks the same everywhere.
    /// </summary>
    /// <remarks>
    /// A tag is 2 to 8 ASCII letters and then any number of parts of 1 to 8 ASCII letters and digits, each after <c>-</c> or
    /// <c>_</c>, 35 characters at most. A value that has not this form does not throw: the language is then not known, so a mistyped
    /// tag goes unnoticed. That is also so for a locale name with a suffix (<c>"tr.UTF-8"</c>, <c>"ro_RO@euro"</c>), a value with a
    /// space at the end, a tag that begins with <c>x-</c> or <c>i-</c> and a value longer than 35 characters. The shaping engine keeps
    /// every different tag until the process ends, so take tags from a fixed set and not from data that can hold any number of
    /// different values.
    /// </remarks>
    public string? Language { get; init; }
}
