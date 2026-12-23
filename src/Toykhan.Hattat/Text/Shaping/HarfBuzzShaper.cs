using System.Text;
using HarfBuzzSharp;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Text.Shaping;

/// <summary>Shapes text of a single font and direction with HarfBuzz.</summary>
internal static class HarfBuzzShaper
{
    /// <summary>The largest font size in points that can be shaped.</summary>
    private const float MaxSizePt = 10_000f;

    // The longest language tag that BCP 47 asks an implementation to hold.
    private const int MaxLanguageTagLength = 35;

    // The language is fixed instead of taken from the process locale, which HarfBuzz would otherwise
    // use: the same input must shape the same way on every machine.
    private static readonly Language UndeterminedLanguage = new("und");

    // The scripts that tell HarfBuzz nothing (hb_script_t values, the ISO 15924 codes Zyyy, Zinh and Zzzz), and 0, which is no script.
    private const uint ScriptCommon = 0x5A797979;
    private const uint ScriptInherited = 0x5A696E68;
    private const uint ScriptUnknown = 0x5A7A7A7A;

    /// <summary>
    /// Shapes the text. The script is taken from the first strong character of the text (HarfBuzz segment guessing);
    /// callers must split mixed-script text into runs of one script before shaping. The direction is the one given.
    /// An unpaired surrogate is shaped as U+FFFD. Safe to call from several threads with the same face. This is
    /// <see cref="Shape(FontFace, ReadOnlySpan{char}, float, RunDirection, uint, string)"/> with no script and no language.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not greater than 0 and at most 10,000, or the direction is not one of the defined values.
    /// </exception>
    /// <exception cref="OverflowException">The advance of a glyph is more than 2^31 / 64 points at this size.</exception>
    public static GlyphRun Shape(FontFace face, string text, float sizePt, RunDirection direction)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(text);
        return Shape(face, text.AsSpan(), sizePt, direction, 0, null);
    }

    /// <summary>
    /// Shapes the text with the script and the language that are given. An unpaired surrogate is shaped as U+FFFD, and the text
    /// of the run has U+FFFD for it. Safe to call from several threads with the same face.
    /// </summary>
    /// <param name="face">The face to shape with.</param>
    /// <param name="text">The text, of one direction and one script; it is not changed (a character that must not reach the shaper as it is, the tab for example, is replaced by the caller).</param>
    /// <param name="sizePt">The font size in points, above 0 and up to 10,000.</param>
    /// <param name="direction">The direction of the text.</param>
    /// <param name="script">
    /// The script as HarfBuzz holds it (an hb_script_t, the ISO 15924 code as one number: see
    /// <see cref="Toykhan.Hattat.Unicode.UnicodeProperties.ToHarfBuzzScript"/>). 0, Common, Inherited and Unknown leave it to
    /// HarfBuzz to guess it from the first strong character of the text.
    /// </param>
    /// <param name="language">
    /// A BCP 47 tag, which decides the localized forms that a font has. <see langword="null"/>, an empty text or white space is
    /// "undetermined" (und): never the language of the machine.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not greater than 0 and at most 10,000, or the direction is not one of the defined values.
    /// </exception>
    /// <exception cref="OverflowException">The advance of a glyph is more than 2^31 / 64 points at this size.</exception>
    public static GlyphRun Shape(FontFace face, ReadOnlySpan<char> text, float sizePt, RunDirection direction, uint script, string? language)
    {
        ArgumentNullException.ThrowIfNull(face);

        // NaN and infinity fail the comparison as well. Both checks come before the face is acquired and before
        // the empty text returns early, so a bad argument is never accepted just because there is nothing to shape.
        if (!(sizePt > 0 && sizePt <= MaxSizePt))
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be greater than 0 and at most 10,000.");
        }

        if (direction is not (RunDirection.LeftToRight or RunDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "The direction must be LeftToRight or RightToLeft.");
        }

        using var lease = face.Acquire();
        var font = lease.HbFont;
        var utf8 = new byte[Encoding.UTF8.GetByteCount(text)];
        Encoding.UTF8.GetBytes(text, utf8);
        if (utf8.Length == 0)
        {
            return new GlyphRun(face, sizePt, direction, [], [], [], [], utf8, 0, [], [], []);
        }

        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf8(utf8);
        buffer.Direction = direction == RunDirection.RightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        buffer.Language = LanguageOf(language);
        if (script is 0 or ScriptCommon or ScriptInherited or ScriptUnknown)
        {
            buffer.GuessSegmentProperties();
        }
        else
        {
            buffer.Script = script;
        }

        font.Shape(buffer);

        var infos = buffer.GlyphInfos;
        var positions = buffer.GlyphPositions;
        var count = infos.Length;
        var glyphIds = new ushort[count];
        var x = new float[count];
        var y = new float[count];
        var clusters = new uint[count];
        var advancesFixed = new int[count];
        var unsafeToBreak = new bool[count];
        var penX = new float[count];

        // Positions arrive in font units because the HarfBuzz font is scaled to units-per-em.
        var unitsPerEm = face.UnitsPerEm;
        var scale = (double)sizePt / unitsPerEm;
        long pen = 0;
        for (var i = 0; i < count; i++)
        {
            glyphIds[i] = checked((ushort)infos[i].Codepoint);
            clusters[i] = infos[i].Cluster;
            unsafeToBreak[i] = (infos[i].GlyphFlags & GlyphFlags.UnsafeToBreak) != 0;
            penX[i] = (float)(pen * scale);
            x[i] = (float)((pen + positions[i].XOffset) * scale);
            y[i] = (float)(positions[i].YOffset * scale);
            advancesFixed[i] = Fixed.FromFontUnits(positions[i].XAdvance, sizePt, unitsPerEm);
            pen += positions[i].XAdvance;
        }

        return new GlyphRun(face, sizePt, direction, glyphIds, x, y, clusters, utf8, (float)(pen * scale), advancesFixed, unsafeToBreak, penX);
    }

    /// <summary>
    /// The language that the buffer is given for a language of the application: that language if it has the form of a tag, or "und"
    /// if it does not or there is none. An empty text would be taken by HarfBuzz as no language and replaced by the one of the locale of
    /// the process. HarfBuzz keeps every different tag until the process ends, so what has not the form of a tag is not given to it.
    /// </summary>
    internal static Language LanguageOf(string? language) =>
        language is not null && IsLanguageTag(language) ? new Language(language) : UndeterminedLanguage;

    // A first part of 2 to 8 ASCII letters, then parts of 1 to 8 ASCII letters and digits, each after '-' or '_'; at most 35 characters.
    private static bool IsLanguageTag(string tag)
    {
        if (tag.Length > MaxLanguageTagLength)
        {
            return false;
        }

        var isFirst = true;
        var length = 0;
        foreach (var c in tag)
        {
            if (c is '-' or '_')
            {
                if (length < (isFirst ? 2 : 1))
                {
                    return false;
                }

                isFirst = false;
                length = 0;
            }
            else if (!(isFirst ? char.IsAsciiLetter(c) : char.IsAsciiLetterOrDigit(c)) || ++length > 8)
            {
                return false;
            }
        }

        return length >= (isFirst ? 2 : 1);
    }
}
