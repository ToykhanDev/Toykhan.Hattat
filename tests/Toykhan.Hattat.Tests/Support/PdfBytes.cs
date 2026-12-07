using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Looks at the raw bytes of a PDF. Skia does not compress dictionaries, so font entries are visible as text.</summary>
internal static class PdfBytes
{
    /// <summary>Every /Length1 value: the uncompressed size of each embedded TrueType font program.</summary>
    public static IReadOnlyList<int> EmbeddedFontLengths(byte[] pdf) =>
        Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Length1\s+(\d+)")
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToArray();

    public static bool ContainsType3Font(byte[] pdf) =>
        Regex.IsMatch(Encoding.Latin1.GetString(pdf), @"/Subtype\s*/Type3\b");
}
