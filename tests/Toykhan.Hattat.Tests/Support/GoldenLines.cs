using System.Globalization;
using System.Text;
using System.Text.Json;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locks the lines of the sample texts as LineBuilder.Build gives them: for each text and width, where each line starts and ends,
/// its width and the width of its trailing spaces, whether it ends at a mandatory break, and for each fragment (in visual order)
/// the range of the text, the direction level, the position and the advance in 1/64 of a point. The same file must match on every
/// supported system: the positions are whole numbers and the shaping is HarfBuzz's.
/// </summary>
internal static class GoldenLines
{
    private const double SizePt = 12;

    private sealed record Fragment(int TextStart, int TextLength, int Level, int X64, int Advance64);

    private sealed record Line(int TextStart, int TextLength, int Width64, int Trailing64, bool EndsWithMandatoryBreak, List<Fragment> Fragments);

    private sealed record Layout(string Name, string Align, int MaxWidth64, List<Line> Lines);

    // The texts, the alignment of each and the widths (in 1/64 of a point; int.MaxValue is no wrapping). The widths are chosen so
    // that the lines break in the ways that matter: at spaces, with spaces that hang, inside a word (an emergency break, in the middle
    // of a kerned pair or of a joined Arabic word, which shapes the two lines again), inside a ligature's place, and between
    // ideographs, where a closing punctuation mark may not start a line unless a line is one ideograph wide.
    private static readonly (string Name, string Text, TextAlign Align, int[] Widths64)[] Samples =
    [
        ("latin", "Mersin Port 24.300 kg, AVATAR To fi ffi waffle", TextAlign.Start, [int.MaxValue, 150 * 64, 40 * 64, 1382]),
        ("mixed", TestText.MixedParagraph, TextAlign.Center, [int.MaxValue, 100 * 64, 45 * 64, 22 * 64]),
        ("rtl", TestText.RtlParagraph, TextAlign.Start, [400 * 64, 90 * 64, 40 * 64, 14 * 64]),
        ("cjk", TestText.CjkParagraph, TextAlign.Right, [int.MaxValue, 72 * 64, 30 * 64, 12 * 64]),
    ];

    public static void AssertMatches(string fileName)
    {
        var actual = Build();
        if (Golden.UpdateRequested)
        {
            File.WriteAllText(Golden.SourcePath(fileName), Serialize(actual), new UTF8Encoding(false));
            Golden.FailAfterUpdate(fileName);
        }

        var expected = Deserialize(File.ReadAllText(Golden.OutputPath(fileName)));
        OrdinalAssert.Equal(
            expected.Select(layout => $"{layout.Name} {layout.Align} {layout.MaxWidth64}"),
            actual.Select(layout => $"{layout.Name} {layout.Align} {layout.MaxWidth64}"));
        foreach (var (want, got) in expected.Zip(actual))
        {
            var label = $"{want.Name} at {want.MaxWidth64}";
            Assert.True(
                want.Lines.Select(line => (line.TextStart, line.TextLength)).SequenceEqual(got.Lines.Select(line => (line.TextStart, line.TextLength))),
                $"{label}: the lines break at other places");
            for (var i = 0; i < want.Lines.Count; i++)
            {
                var (a, b) = (want.Lines[i], got.Lines[i]);
                Assert.True(
                    (a.Width64, a.Trailing64, a.EndsWithMandatoryBreak) == (b.Width64, b.Trailing64, b.EndsWithMandatoryBreak),
                    $"{label}, line {i}: the width, the trailing spaces or the end of the line differ");
                Assert.True(a.Fragments.SequenceEqual(b.Fragments), $"{label}, line {i}: the fragments differ");
            }
        }
    }

    private static List<Layout> Build()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = SizePt };
        var layouts = new List<Layout>();
        foreach (var (name, text, align, widths) in Samples)
        {
            var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
            foreach (var width in widths)
            {
                var lines = HangGuard.Run("LineBuilder.Build", () => LineBuilder.Build(paragraph, text, style, width, align, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
                layouts.Add(new Layout(
                    name,
                    align.ToString(),
                    width,
                    lines.Select(line => new Line(
                        line.TextStart,
                        line.TextLength,
                        line.WidthFixed,
                        line.TrailingWhitespaceFixed,
                        line.EndsWithMandatoryBreak,
                        line.Fragments.Select(fragment => new Fragment(fragment.TextStart, fragment.TextLength, fragment.Level, fragment.XFixed, fragment.AdvanceFixed)).ToList())).ToList()));
            }
        }

        return layouts;
    }

    // Written by hand so that each line and each fragment stays on one line and diffs stay readable. The numbers are written with the
    // invariant culture: some cultures write the minus sign of a negative number as another character than "-", which is not JSON.
    private static string Serialize(List<Layout> layouts)
    {
        var text = new StringBuilder();
        text.Append("{\n  \"sizePt\": ").Append(N(SizePt)).Append(",\n  \"layouts\": [\n");
        for (var l = 0; l < layouts.Count; l++)
        {
            var layout = layouts[l];
            text.Append("    {\n");
            text.Append("      \"name\": \"").Append(layout.Name).Append("\", \"align\": \"").Append(layout.Align).Append("\", \"maxWidth64\": ").Append(N(layout.MaxWidth64)).Append(",\n");
            text.Append("      \"lines\": [\n");
            for (var i = 0; i < layout.Lines.Count; i++)
            {
                var line = layout.Lines[i];
                text.Append("        {\n");
                text.Append("          \"start\": ").Append(N(line.TextStart)).Append(", \"length\": ").Append(N(line.TextLength));
                text.Append(", \"width64\": ").Append(N(line.Width64)).Append(", \"trailing64\": ").Append(N(line.Trailing64));
                text.Append(", \"mandatory\": ").Append(line.EndsWithMandatoryBreak ? "true" : "false").Append(",\n");
                text.Append("          \"fragments\": [\n");
                for (var f = 0; f < line.Fragments.Count; f++)
                {
                    var fragment = line.Fragments[f];
                    text.Append("            [").Append(N(fragment.TextStart)).Append(", ").Append(N(fragment.TextLength)).Append(", ").Append(N(fragment.Level));
                    text.Append(", ").Append(N(fragment.X64)).Append(", ").Append(N(fragment.Advance64)).Append(f == line.Fragments.Count - 1 ? "]\n" : "],\n");
                }

                text.Append("          ]\n");
                text.Append(i == layout.Lines.Count - 1 ? "        }\n" : "        },\n");
            }

            text.Append("      ]\n");
            text.Append(l == layouts.Count - 1 ? "    }\n" : "    },\n");
        }

        text.Append("  ]\n}\n");
        return text.ToString();
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string N(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static List<Layout> Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        var layouts = new List<Layout>();
        foreach (var layout in document.RootElement.GetProperty("layouts").EnumerateArray())
        {
            var lines = layout.GetProperty("lines").EnumerateArray().Select(line => new Line(
                line.GetProperty("start").GetInt32(),
                line.GetProperty("length").GetInt32(),
                line.GetProperty("width64").GetInt32(),
                line.GetProperty("trailing64").GetInt32(),
                line.GetProperty("mandatory").GetBoolean(),
                line.GetProperty("fragments").EnumerateArray().Select(fragment =>
                {
                    var numbers = fragment.EnumerateArray().Select(value => value.GetInt32()).ToArray();
                    return new Fragment(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
                }).ToList())).ToList();
            layouts.Add(new Layout(
                layout.GetProperty("name").GetString()!,
                layout.GetProperty("align").GetString()!,
                layout.GetProperty("maxWidth64").GetInt32(),
                lines));
        }

        return layouts;
    }
}
