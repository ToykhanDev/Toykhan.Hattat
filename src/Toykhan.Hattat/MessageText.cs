using System.Globalization;
using System.Text;

namespace Toykhan.Hattat;

/// <summary>
/// Makes a name fit to be written in a message. A family name comes from a font file or from data and may hold a line break or a mark of
/// direction, which would forge a line of a log or turn the message around. The file is compiled into the library and into the reports, which
/// do not see the internal types of the library.
/// </summary>
internal static class MessageText
{
    /// <summary>
    /// The name with each control, format, line separator and paragraph separator character, and each surrogate without its pair, shown as
    /// U+FFFD. Only a message takes this form: the name is stored and matched as it is.
    /// </summary>
    public static string Name(string name)
    {
        var shown = new StringBuilder(name.Length);

        // The runes of a text have U+FFFD for a surrogate without its pair.
        foreach (var rune in name.EnumerateRunes())
        {
            var hidden = Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            shown.Append(hidden ? Rune.ReplacementChar.ToString() : rune.ToString());
        }

        return shown.ToString();
    }
}
