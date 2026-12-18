using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Rebuilds the logical text of a page from what the PDF itself records, without reader heuristics.
///
/// The page's glyphs are split into units in content order. Glyphs inside a marked-content span that
/// carries ActualText form one unit whose value is that ActualText; every other glyph is a unit with
/// its own Unicode value. Inside content marked ReversedChars the units are reversed as whole units:
/// the characters inside a unit are never reversed. The units are then joined.
/// </summary>
internal static class LogicalTextReader
{
    /// <summary>
    /// Units whose baselines differ by no more than this (in points) are on the same line. The baseline of a unit is that of its first glyph, and
    /// a glyph that is a mark (the dots and the vowel signs of Arabic) is put by its font a few points above or below the line: for the text of 12 pt
    /// that the tests set, up to 3 pt; and the lines of such text are 14 pt or more apart. So the limit is between the two.
    /// </summary>
    private const double SameLine = 5;

    public static string Read(byte[] pdf, int pageNumber = 1) => string.Concat(ReadUnits(pdf, pageNumber).Select(u => u.Text));

    /// <summary>
    /// The text of the page as lines: the units of <see cref="Read"/> in content order, a new line starting where the baseline of the
    /// unit (that of its first glyph) is not that of the line before it, to 5 pt. The text of a line is as <see cref="Read"/> gives
    /// it (a line is made of whole units, and a right-to-left run is reversed inside its unit only), and a line is not trimmed.
    /// </summary>
    public static IReadOnlyList<string> ReadLines(byte[] pdf, int pageNumber = 1)
    {
        var lines = new List<string>();
        StringBuilder? line = null;
        var lineBaseline = 0.0;
        foreach (var unit in ReadUnits(pdf, pageNumber))
        {
            if (line is not null && Math.Abs(unit.BaselineY - lineBaseline) > SameLine)
            {
                lines.Add(line.ToString());
                line = null;
            }

            if (line is null)
            {
                line = new StringBuilder();
                lineBaseline = unit.BaselineY;
            }

            line.Append(unit.Text);
        }

        if (line is not null)
        {
            lines.Add(line.ToString());
        }

        return lines;
    }

    private static List<Unit> ReadUnits(byte[] pdf, int pageNumber)
    {
        using var document = PdfDocument.Open(pdf);
        var page = document.GetPage(pageNumber);

        var order = new Dictionary<Letter, int>(ReferenceEqualityComparer.Instance);
        foreach (var letter in page.Letters)
        {
            order[letter] = order.Count;
        }

        var units = new List<Unit>();
        var claimed = new HashSet<Letter>(ReferenceEqualityComparer.Instance);
        foreach (var element in page.GetMarkedContents())
        {
            var unit = ReadElement(element, order, claimed);
            if (unit is not null)
            {
                units.Add(unit);
            }
        }

        foreach (var letter in page.Letters)
        {
            if (!claimed.Contains(letter))
            {
                units.Add(new Unit(order[letter], letter.Value, letter.StartBaseLine.Y));
            }
        }

        return units.OrderBy(u => u.Position).ToList();
    }

    private static Unit? ReadElement(MarkedContentElement element, Dictionary<Letter, int> order, HashSet<Letter> claimed)
    {
        var letters = AllLetters(element).Where(order.ContainsKey).ToList();
        if (letters.Count == 0)
        {
            return null;
        }

        var first = letters.MinBy(l => order[l])!;
        var position = order[first];
        if (element.ActualText is not null)
        {
            claimed.UnionWith(letters);
            return new Unit(position, element.ActualText, first.StartBaseLine.Y);
        }

        var units = new List<Unit>();
        foreach (var child in element.Children)
        {
            var unit = ReadElement(child, order, claimed);
            if (unit is not null)
            {
                units.Add(unit);
            }
        }

        foreach (var letter in element.Letters)
        {
            if (order.ContainsKey(letter) && claimed.Add(letter))
            {
                units.Add(new Unit(order[letter], letter.Value, letter.StartBaseLine.Y));
            }
        }

        IEnumerable<Unit> ordered = units.OrderBy(u => u.Position);
        if (element.Tag == "ReversedChars")
        {
            ordered = ordered.Reverse();
        }

        var text = new StringBuilder();
        foreach (var unit in ordered)
        {
            text.Append(unit.Text);
        }

        return new Unit(position, text.ToString(), first.StartBaseLine.Y);
    }

    private static IEnumerable<Letter> AllLetters(MarkedContentElement element) =>
        element.Letters.Concat(element.Children.SelectMany(AllLetters));

    private sealed record Unit(int Position, string Text, double BaselineY);
}
