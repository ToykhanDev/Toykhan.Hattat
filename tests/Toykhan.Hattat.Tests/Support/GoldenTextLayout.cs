using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locks what TextLayout gives for sample texts: the size of the layout, and for each line where it starts and ends in the text, its
/// width, the height of the line, its baseline (all in 1/64 of a point), its direction, and for each fragment (in visual order) the
/// range of the text, the direction level, the position and the advance. The same file must match on every supported system: the
/// positions are whole numbers and the shaping is HarfBuzz's.
/// </summary>
internal static class GoldenTextLayout
{
    private const double SizePt = 12;

    private sealed record Fragment(int TextStart, int TextLength, int Level, int X64, int Advance64);

    private sealed record Line(int TextStart, int TextLength, int Width64, int Baseline64, int Height64, bool RightToLeft, List<Fragment> Fragments);

    private sealed record Layout(string Name, int Width64, int Height64, bool Truncated, List<Line> Lines);

    private sealed record Sample(string Name, string Text, double? LineHeight, TextLayoutOptions Options);

    // The samples: a left-to-right text that wraps (with a kerned pair and ligatures), a right-to-left text, a mixed one with a line height,
    // Chinese aligned at the right, text that is cut by the number of lines (left to right and right to left), a text of several
    // paragraphs (an empty one, the line ends of three kinds, a paragraph of Arabic and the next one of Latin), and a text that is not wrapped.
    private static readonly Sample[] Samples =
    [
        new("ltr", "Book Corner 24.300 pp, AVATAR To fi ffi waffle", null, new() { MaxWidth = Length.Pt(150) }),
        new("rtl", TestText.RtlParagraph, null, new() { MaxWidth = Length.Pt(90) }),
        new("mixed", TestText.MixedParagraph, 1.5, new() { MaxWidth = Length.Pt(100), Align = TextAlign.Center }),
        new("cjk", TestText.CjkParagraph, null, new() { MaxWidth = Length.Pt(72), Align = TextAlign.Right }),
        new("ellipsis", "The paperback arrived at Book Corner in the morning and was on the shelf by the afternoon", null, new() { MaxWidth = Length.Pt(120), MaxLines = 2 }),
        new("ellipsis-rtl", string.Join(" ", Enumerable.Repeat(TestText.ArabicNoLigature, 3)), null, new() { MaxWidth = Length.Pt(90), MaxLines = 2 }),
        new(
            "paragraphs",
            "Book Corner\n\nAVATAR To fi ffi waffle\r\n" + TestText.ArabicNoLigature + "\U00002029Reading 123",
            null,
            new() { MaxWidth = Length.Pt(100) }),
        new(
            "no-wrap",
            "Book Corner 24.300 pp, AVATAR To fi ffi waffle\nshort\nAVATAR To",
            null,
            new() { Wrap = false, MaxWidth = Length.Pt(90), Align = TextAlign.Right }),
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
        OrdinalAssert.Equal(expected.Select(layout => layout.Name), actual.Select(layout => layout.Name));
        foreach (var (want, got) in expected.Zip(actual))
        {
            var label = want.Name;
            Assert.True(
                (want.Width64, want.Height64, want.Truncated) == (got.Width64, got.Height64, got.Truncated),
                $"{label}: the size of the layout or whether it is cut differ");
            Assert.True(
                want.Lines.Select(line => (line.TextStart, line.TextLength)).SequenceEqual(got.Lines.Select(line => (line.TextStart, line.TextLength))),
                $"{label}: the lines are in other places of the text");
            for (var i = 0; i < want.Lines.Count; i++)
            {
                var (a, b) = (want.Lines[i], got.Lines[i]);
                Assert.True(
                    (a.Width64, a.Baseline64, a.Height64, a.RightToLeft) == (b.Width64, b.Baseline64, b.Height64, b.RightToLeft),
                    $"{label}, line {i}: the width, the baseline, the height or the direction differ");
                Assert.True(a.Fragments.SequenceEqual(b.Fragments), $"{label}, line {i}: the fragments differ");
            }
        }
    }

    private static List<Layout> Build()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var layouts = new List<Layout>();
        foreach (var sample in Samples)
        {
            var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = SizePt, LineHeight = sample.LineHeight };
            var layout = HangGuard.Run("TextLayout.Create", () => TextLayout.Create(sample.Text, style, fonts, sample.Options));
            var lines = new List<Line>();
            for (var i = 0; i < layout.LineCount; i++)
            {
                var line = layout.Lines[i];
                var inner = layout.LayoutLines[i];
                lines.Add(new Line(
                    line.TextStart,
                    line.TextLength,
                    inner.WidthFixed,
                    layout.BaselinesFixed[i],
                    Fixed64(line.Height),
                    line.IsRightToLeft,
                    inner.Fragments.Select(fragment => new Fragment(fragment.TextStart, fragment.TextLength, fragment.Level, fragment.XFixed, fragment.AdvanceFixed)).ToList()));
            }

            layouts.Add(new Layout(sample.Name, Fixed64(layout.Width), Fixed64(layout.Height), layout.IsTruncated, lines));
        }

        return layouts;
    }

    // The length in 1/64 of a point: every length of a layout is a whole number of them.
    private static int Fixed64(Length length) => checked((int)Math.Round(length.Points * 64, MidpointRounding.AwayFromZero));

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
            text.Append("      \"name\": \"").Append(layout.Name).Append("\", \"width64\": ").Append(N(layout.Width64)).Append(", \"height64\": ").Append(N(layout.Height64));
            text.Append(", \"truncated\": ").Append(layout.Truncated ? "true" : "false").Append(",\n");
            text.Append("      \"lines\": [\n");
            for (var i = 0; i < layout.Lines.Count; i++)
            {
                var line = layout.Lines[i];
                text.Append("        {\n");
                text.Append("          \"start\": ").Append(N(line.TextStart)).Append(", \"length\": ").Append(N(line.TextLength));
                text.Append(", \"width64\": ").Append(N(line.Width64)).Append(", \"baseline64\": ").Append(N(line.Baseline64)).Append(", \"height64\": ").Append(N(line.Height64));
                text.Append(", \"rtl\": ").Append(line.RightToLeft ? "true" : "false").Append(",\n");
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
                line.GetProperty("baseline64").GetInt32(),
                line.GetProperty("height64").GetInt32(),
                line.GetProperty("rtl").GetBoolean(),
                line.GetProperty("fragments").EnumerateArray().Select(fragment =>
                {
                    var numbers = fragment.EnumerateArray().Select(value => value.GetInt32()).ToArray();
                    return new Fragment(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
                }).ToList())).ToList();
            layouts.Add(new Layout(
                layout.GetProperty("name").GetString()!,
                layout.GetProperty("width64").GetInt32(),
                layout.GetProperty("height64").GetInt32(),
                layout.GetProperty("truncated").GetBoolean(),
                lines));
        }

        return layouts;
    }
}
