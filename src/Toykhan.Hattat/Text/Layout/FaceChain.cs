using System.Globalization;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// The fonts that a style can use, in the order they are tried: the face of the family that was asked for, then the face of each
/// family of the fallback chain, each matched for the weight and slant of the style (the same fonts, in the same order, as
/// <see cref="FontMatcher.Resolve"/> looks through). It answers which of them has a glyph for a character, and remembers the
/// answers: a font is asked once for each different character, not once for each character of the text, as every question
/// takes a lock on the face and a call into the native library. One chain is made for one paragraph (one call of
/// <see cref="ShapedParagraph.Shape"/>) and is used by one thread.
/// </summary>
/// <remarks>
/// <para>
/// It is also where the warnings about the fonts of a style are made: that the family is not registered, that the face is not
/// the weight and slant asked for, that the font is a variable one.
/// </para>
/// <para>
/// The warning about the family is made when the chain is made. The other two are made for each font that draws some of the text
/// (<see cref="ReportUse"/>), once for each font and not once for each style: a font of the fallback chain that is a substitute too
/// is reported on its own, and each message says which font it is. A font that draws none of the text is not reported, and that
/// includes the font that the style asks for when every character is drawn by a font that follows it.
/// </para>
/// </remarks>
internal sealed class FaceChain
{
    /// <summary>The number that stands for "no font": no font of the chain has a glyph.</summary>
    public const int None = -1;

    private readonly TextStyle _style;
    private readonly FontMatcher _fonts;
    private readonly List<HattatWarning> _warnings;
    private readonly FontFace[] _faces;
    private readonly bool[] _substituted;
    private readonly bool[] _reported;
    private readonly Dictionary<int, bool>?[] _has;
    private readonly Dictionary<int, int> _firstWith = new();
    private int _glyphLookups;

    private FaceChain(TextStyle style, FontMatcher fonts, List<HattatWarning> warnings, FontFace[] faces, bool[] substituted)
    {
        _style = style;
        _fonts = fonts;
        _warnings = warnings;
        _faces = faces;
        _substituted = substituted;
        _reported = new bool[faces.Length];
        _has = new Dictionary<int, bool>?[faces.Length];
    }

    /// <summary>The number of fonts in the chain; at least one.</summary>
    public int Count => _faces.Length;

    /// <summary>The font that the style asks for (the first of the chain if its family is not registered): the one that its placeholder and its metrics come from.</summary>
    public FontFace Primary => _faces[0];

    /// <summary>The number of times a font has been asked whether it has a glyph for a character. For tests: it grows with the number of different characters.</summary>
    public int GlyphLookups => _glyphLookups;

    /// <summary>The font at the index.</summary>
    public FontFace this[int index] => _faces[index];

    /// <summary>
    /// Makes the chain of a style and reports that its family is not registered. What is wrong with a font (its weight or slant, a
    /// variable font) is reported when the font draws some of the text, see <see cref="ReportUse"/>: not here, not even for the first
    /// font, which may draw none of it.
    /// </summary>
    /// <exception cref="HattatFontException">The family is not registered and there is no fallback chain.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The weight is outside 1..1000.</exception>
    public static FaceChain Create(FontMatcher fonts, TextStyle style, List<HattatWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(warnings);

        var primary = fonts.MatchPrimary(style.FontFamily, style.Weight, style.Italic, out var familyFound, out var substituted);
        var faces = new List<FontFace> { primary };
        var substitutions = new List<bool> { substituted };
        foreach (var name in fonts.Fallback)
        {
            var face = fonts.Match(name, style.Weight, style.Italic, out var isSubstituted);
            if (face is not null && !faces.Contains(face))
            {
                faces.Add(face);
                substitutions.Add(isSubstituted);
            }
        }

        if (!familyFound)
        {
            warnings.Add(new HattatWarning(
                HattatWarningKind.FontFamilyNotFound,
                $"No font of the family '{MessageText.Name(style.FontFamily)}' is registered; the first family of the fallback chain, "
                + $"'{MessageText.Name(FontMetadataReader.Read(primary).Family)}', is used instead."));
        }

        return new FaceChain(style, fonts, warnings, faces.ToArray(), substitutions.ToArray());
    }

    /// <summary>The index of the font in the chain, or <see cref="None"/> if it is not one of them.</summary>
    public int IndexOf(FontFace face) => Array.IndexOf(_faces, face);

    /// <summary>
    /// Whether the font at the index has a glyph for the code point. The answer is remembered.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The font collection has been disposed.</exception>
    public bool Has(int index, int codePoint)
    {
        var known = _has[index] ??= new Dictionary<int, bool>();
        if (known.TryGetValue(codePoint, out var has))
        {
            return has;
        }

        _glyphLookups++;
        has = _faces[index].TryGetGlyph(codePoint, out _);
        known.Add(codePoint, has);
        return has;
    }

    /// <summary>The first font of the chain that has a glyph for the code point, or <see cref="None"/>. The answer is remembered.</summary>
    public int FirstWith(int codePoint)
    {
        if (_firstWith.TryGetValue(codePoint, out var found))
        {
            return found;
        }

        found = None;
        for (var index = 0; index < _faces.Length && found == None; index++)
        {
            if (Has(index, codePoint))
            {
                found = index;
            }
        }

        _firstWith.Add(codePoint, found);
        return found;
    }

    /// <summary>
    /// The font for a character and the combining marks that go with it (a cluster: the first code point is the character, any
    /// that follow are marks that need a glyph too), or <see cref="None"/> if no font of the chain has the character.
    /// </summary>
    /// <remarks>
    /// The first font in the order of the chain that has a glyph for the whole cluster is the one; if no font has all of it,
    /// the first that has the character (a mark that it lacks is then a character that is missing in it). A character that has
    /// no script of its own (<paramref name="weak"/>: a space, a digit, a punctuation mark) goes first to the font that the
    /// character before it was in, if that is a font that has a glyph for the cluster.
    /// </remarks>
    /// <param name="cluster">The text of the cluster in UTF-16.</param>
    /// <param name="previous">The font of the character before, in the same run, or <see cref="None"/> if it has none or this is the first.</param>
    /// <param name="weak">Whether the character belongs to no script (Common or Inherited).</param>
    public int ResolveCluster(ReadOnlySpan<char> cluster, int previous, bool weak)
    {
        var baseCodePoint = TextCharacters.ShapingCodePoint(TextCharacters.CodePointAt(cluster, 0, out var baseUnits));
        if (cluster.Length == baseUnits)
        {
            return weak && previous >= 0 && Has(previous, baseCodePoint) ? previous : FirstWith(baseCodePoint);
        }

        if (weak && previous >= 0 && HasAll(previous, baseCodePoint, cluster[baseUnits..]))
        {
            return previous;
        }

        for (var index = 0; index < _faces.Length; index++)
        {
            if (HasAll(index, baseCodePoint, cluster[baseUnits..]))
            {
                return index;
            }
        }

        return weak && previous >= 0 && Has(previous, baseCodePoint) ? previous : FirstWith(baseCodePoint);
    }

    /// <summary>
    /// Makes the warnings about the font at the index if they have not been made: that its weight or slant is not what the style
    /// asks for, and that it is a variable font, of which only the default instance is used. Each is made once for the font, and
    /// names it (its family). Called when the font draws some of the text: a font that is never used is never reported.
    /// </summary>
    public void ReportUse(int index)
    {
        if (_reported[index])
        {
            return;
        }

        _reported[index] = true;
        var face = _faces[index];
        if (_substituted[index])
        {
            var metadata = FontMetadataReader.Read(face);
            _warnings.Add(new HattatWarning(
                HattatWarningKind.FontWeightSubstituted,
                $"The font family '{MessageText.Name(metadata.Family)}' has no {Describe(_style.Weight, _style.Italic)}; "
                + $"the {Describe(metadata.Weight, metadata.Italic)} is used instead."));
        }

        if (_fonts.IsVariable(face))
        {
            _warnings.Add(new HattatWarning(
                HattatWarningKind.VariableFontDefaultInstance,
                $"The font '{MessageText.Name(FontMetadataReader.Read(face).Family)}' is a variable font; "
                + "its default instance is used, and no other instance of it is chosen."));
        }
    }

    private bool HasAll(int index, int baseCodePoint, ReadOnlySpan<char> marks)
    {
        if (!Has(index, baseCodePoint))
        {
            return false;
        }

        var position = 0;
        while (position < marks.Length)
        {
            var mark = TextCharacters.CodePointAt(marks, position, out var units);
            position += units;
            if (!Has(index, mark))
            {
                return false;
            }
        }

        return true;
    }

    private static string Describe(int weight, bool italic) =>
        $"{(italic ? "italic" : "upright")} face of weight {weight.ToString(CultureInfo.InvariantCulture)}";
}
