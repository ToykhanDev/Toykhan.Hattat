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
    public static string Read(byte[] pdf, int pageNumber = 1)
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
                units.Add(new Unit(order[letter], letter.Value));
            }
        }

        return string.Concat(units.OrderBy(u => u.Position).Select(u => u.Text));
    }

    private static Unit? ReadElement(MarkedContentElement element, Dictionary<Letter, int> order, HashSet<Letter> claimed)
    {
        var letters = AllLetters(element).Where(order.ContainsKey).ToList();
        if (letters.Count == 0)
        {
            return null;
        }

        var position = letters.Min(l => order[l]);
        if (element.ActualText is not null)
        {
            claimed.UnionWith(letters);
            return new Unit(position, element.ActualText.TrimStart('\uFEFF'));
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
                units.Add(new Unit(order[letter], letter.Value));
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

        return new Unit(position, text.ToString());
    }

    private static IEnumerable<Letter> AllLetters(MarkedContentElement element) =>
        element.Letters.Concat(element.Children.SelectMany(AllLetters));

    private sealed record Unit(int Position, string Text);
}
