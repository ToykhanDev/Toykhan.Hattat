using System.Globalization;
using System.Text;
using System.Text.Json;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locks the shaping result of the sample texts: glyph ids, clusters and positions rounded to 1/64 pt.
/// The same file must match on every supported system.
/// </summary>
internal static class GoldenShaping
{
    private const float SizePt = 12;

    private sealed record Entry(string Name, int[] GlyphIds, long[] Clusters, int[] X64, int Advance64);

    public static void AssertMatches(string fileName)
    {
        var actual = Shape();
        if (Golden.UpdateRequested)
        {
            File.WriteAllText(Golden.SourcePath(fileName), Serialize(actual), new UTF8Encoding(false));
            Golden.FailAfterUpdate(fileName);
        }

        var expected = Deserialize(File.ReadAllText(Golden.OutputPath(fileName)));
        OrdinalAssert.Equal(expected.Select(e => e.Name), actual.Select(e => e.Name));
        foreach (var (want, got) in expected.Zip(actual))
        {
            Assert.True(want.GlyphIds.SequenceEqual(got.GlyphIds), $"{want.Name}: glyph ids differ");
            Assert.True(want.Clusters.SequenceEqual(got.Clusters), $"{want.Name}: clusters differ");
            Assert.True(want.X64.SequenceEqual(got.X64), $"{want.Name}: positions differ");
            Assert.True(want.Advance64 == got.Advance64, $"{want.Name}: advance differs");
        }
    }

    private static List<Entry> Shape()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        using var ligature = TestFonts.ArabicLigature();
        using var cjk = TestFonts.Cjk();
        return new List<Entry>
        {
            One("turkish", latin, TestText.Turkish, RunDirection.LeftToRight),
            One("arabic-no-ligature", arabic, TestText.ArabicNoLigature, RunDirection.RightToLeft),
            One("arabic-lam-alef", ligature, TestText.ArabicLamAlef, RunDirection.RightToLeft),
            One("chinese", cjk, TestText.Chinese, RunDirection.LeftToRight),
            One("mixed-0", latin, TestText.MixedPieces[0], RunDirection.LeftToRight),
            One("mixed-1", arabic, TestText.MixedPieces[1], RunDirection.RightToLeft),
            One("mixed-2", latin, TestText.MixedPieces[2], RunDirection.LeftToRight),
        };
    }

    private static Entry One(string name, FontFace face, string text, RunDirection direction)
    {
        var run = HarfBuzzShaper.Shape(face, text, SizePt, direction);
        return new Entry(
            name,
            run.GlyphIds.Select(g => (int)g).ToArray(),
            run.Clusters.Select(c => (long)c).ToArray(),
            run.X.Select(Round64).ToArray(),
            Round64(run.Advance));
    }

    private static int Round64(float value) => (int)MathF.Round(value * 64, MidpointRounding.AwayFromZero);

    // Written by hand so that each array stays on one line and diffs stay readable.
    private static string Serialize(List<Entry> entries)
    {
        var text = new StringBuilder();
        text.Append("{\n  \"sizePt\": ").Append(SizePt.ToString(CultureInfo.InvariantCulture)).Append(",\n  \"runs\": [\n");
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            text.Append("    {\n");
            text.Append("      \"name\": \"").Append(e.Name).Append("\",\n");
            text.Append("      \"glyphIds\": [").AppendJoin(", ", e.GlyphIds).Append("],\n");
            text.Append("      \"clusters\": [").AppendJoin(", ", e.Clusters).Append("],\n");
            text.Append("      \"x64\": [").AppendJoin(", ", e.X64).Append("],\n");
            text.Append("      \"advance64\": ").Append(e.Advance64).Append('\n');
            text.Append(i == entries.Count - 1 ? "    }\n" : "    },\n");
        }

        text.Append("  ]\n}\n");
        return text.ToString();
    }

    private static List<Entry> Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        var entries = new List<Entry>();
        foreach (var run in document.RootElement.GetProperty("runs").EnumerateArray())
        {
            entries.Add(new Entry(
                run.GetProperty("name").GetString()!,
                run.GetProperty("glyphIds").EnumerateArray().Select(v => v.GetInt32()).ToArray(),
                run.GetProperty("clusters").EnumerateArray().Select(v => v.GetInt64()).ToArray(),
                run.GetProperty("x64").EnumerateArray().Select(v => v.GetInt32()).ToArray(),
                run.GetProperty("advance64").GetInt32()));
        }

        return entries;
    }
}
