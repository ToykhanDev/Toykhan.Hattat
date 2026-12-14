using System.Globalization;
using System.Text;
using System.Text.Json;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locks the items of the sample paragraphs as ShapedParagraph.Shape gives them: where each item starts and ends, its
/// direction level, script and font, the glyph ids of its run, and for each cluster the start, the advance in 1/64 of a point
/// and whether a break before it needs the text shaped again. The same file must match on every supported system.
/// </summary>
internal static class GoldenShapedItems
{
    private const double SizePt = 12;

    private sealed record Item(
        int Start,
        int Length,
        int Level,
        string Script,
        string Family,
        int[] GlyphIds,
        int[] ClusterStarts,
        int[] ClusterAdvances64,
        int[] UnsafeClusters,
        int Advance64);

    private sealed record Sample(string Name, int ParagraphLevel, int Ascent64, int Descent64, int LineGap64, List<Item> Items);

    public static void AssertMatches(string fileName)
    {
        var actual = Build();
        if (Golden.UpdateRequested)
        {
            File.WriteAllText(Golden.SourcePath(fileName), Serialize(actual), new UTF8Encoding(false));
            Golden.FailAfterUpdate(fileName);
        }

        var expected = Deserialize(File.ReadAllText(Golden.OutputPath(fileName)));
        OrdinalAssert.Equal(expected.Select(sample => sample.Name), actual.Select(sample => sample.Name));
        foreach (var (want, got) in expected.Zip(actual))
        {
            Assert.True(
                (want.ParagraphLevel, want.Ascent64, want.Descent64, want.LineGap64) == (got.ParagraphLevel, got.Ascent64, got.Descent64, got.LineGap64),
                $"{want.Name}: the paragraph level or the metrics differ");
            Assert.Equal(want.Items.Count, got.Items.Count);
            for (var i = 0; i < want.Items.Count; i++)
            {
                var (a, b) = (want.Items[i], got.Items[i]);
                var label = $"{want.Name}, item {i}";
                Assert.True((a.Start, a.Length, a.Level, a.Script, a.Family) == (b.Start, b.Length, b.Level, b.Script, b.Family), $"{label}: the range, level, script or font differ");
                Assert.True(a.GlyphIds.SequenceEqual(b.GlyphIds), $"{label}: glyph ids differ");
                Assert.True(a.ClusterStarts.SequenceEqual(b.ClusterStarts), $"{label}: cluster starts differ");
                Assert.True(a.ClusterAdvances64.SequenceEqual(b.ClusterAdvances64), $"{label}: cluster advances differ");
                Assert.True(a.UnsafeClusters.SequenceEqual(b.UnsafeClusters), $"{label}: the clusters that are unsafe to break differ");
                Assert.True(a.Advance64 == b.Advance64, $"{label}: advance differs");
            }
        }
    }

    private static List<Sample> Build()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = SizePt };
        var samples = new (string Name, string Text)[]
        {
            ("mixed", TestText.MixedParagraph),
            ("rtl", TestText.RtlParagraph),
            ("cjk", TestText.CjkParagraph),
            ("long-token", TestText.LongToken),
        };

        return samples.Select(sample =>
        {
            var paragraph = ShapedParagraph.Shape(sample.Text, 0, sample.Text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
            return new Sample(
                sample.Name,
                paragraph.Bidi.ParagraphLevel,
                paragraph.AscentFixed,
                paragraph.DescentFixed,
                paragraph.LineGapFixed,
                paragraph.Items.Select(shaped => new Item(
                    shaped.Item.Start,
                    shaped.Item.Length,
                    shaped.Item.Level,
                    shaped.Item.Script.ToString(),
                    FontMetadataReader.Read(shaped.Run.Face).Family,
                    shaped.Run.GlyphIds.Select(glyph => (int)glyph).ToArray(),
                    shaped.ClusterStarts,
                    shaped.ClusterAdvancesFixed,
                    shaped.ClusterStarts.Where((_, cluster) => shaped.UnsafeToBreak[cluster]).ToArray(),
                    shaped.AdvanceFixed)).ToList());
        }).ToList();
    }

    // Written by hand so that each array stays on one line and diffs stay readable.
    private static string Serialize(List<Sample> samples)
    {
        var text = new StringBuilder();
        text.Append("{\n  \"sizePt\": ").Append(SizePt.ToString(CultureInfo.InvariantCulture)).Append(",\n  \"samples\": [\n");
        for (var s = 0; s < samples.Count; s++)
        {
            var sample = samples[s];
            text.Append("    {\n");
            text.Append("      \"name\": \"").Append(sample.Name).Append("\",\n");
            text.Append("      \"paragraphLevel\": ").Append(sample.ParagraphLevel).Append(",\n");
            text.Append("      \"ascent64\": ").Append(sample.Ascent64).Append(",\n");
            text.Append("      \"descent64\": ").Append(sample.Descent64).Append(",\n");
            text.Append("      \"lineGap64\": ").Append(sample.LineGap64).Append(",\n");
            text.Append("      \"items\": [\n");
            for (var i = 0; i < sample.Items.Count; i++)
            {
                var item = sample.Items[i];
                text.Append("        {\n");
                text.Append("          \"start\": ").Append(item.Start).Append(", \"length\": ").Append(item.Length).Append(", \"level\": ").Append(item.Level).Append(",\n");
                text.Append("          \"script\": \"").Append(item.Script).Append("\", \"family\": \"").Append(item.Family).Append("\",\n");
                text.Append("          \"glyphIds\": [").AppendJoin(", ", item.GlyphIds).Append("],\n");
                text.Append("          \"clusterStarts\": [").AppendJoin(", ", item.ClusterStarts).Append("],\n");
                text.Append("          \"clusterAdvances64\": [").AppendJoin(", ", item.ClusterAdvances64).Append("],\n");
                text.Append("          \"unsafeClusters\": [").AppendJoin(", ", item.UnsafeClusters).Append("],\n");
                text.Append("          \"advance64\": ").Append(item.Advance64).Append('\n');
                text.Append(i == sample.Items.Count - 1 ? "        }\n" : "        },\n");
            }

            text.Append("      ]\n");
            text.Append(s == samples.Count - 1 ? "    }\n" : "    },\n");
        }

        text.Append("  ]\n}\n");
        return text.ToString();
    }

    private static List<Sample> Deserialize(string json)
    {
        static int[] Ints(JsonElement array) => array.EnumerateArray().Select(value => value.GetInt32()).ToArray();

        using var document = JsonDocument.Parse(json);
        var samples = new List<Sample>();
        foreach (var sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            var items = sample.GetProperty("items").EnumerateArray().Select(item => new Item(
                item.GetProperty("start").GetInt32(),
                item.GetProperty("length").GetInt32(),
                item.GetProperty("level").GetInt32(),
                item.GetProperty("script").GetString()!,
                item.GetProperty("family").GetString()!,
                Ints(item.GetProperty("glyphIds")),
                Ints(item.GetProperty("clusterStarts")),
                Ints(item.GetProperty("clusterAdvances64")),
                Ints(item.GetProperty("unsafeClusters")),
                item.GetProperty("advance64").GetInt32())).ToList();
            samples.Add(new Sample(
                sample.GetProperty("name").GetString()!,
                sample.GetProperty("paragraphLevel").GetInt32(),
                sample.GetProperty("ascent64").GetInt32(),
                sample.GetProperty("descent64").GetInt32(),
                sample.GetProperty("lineGap64").GetInt32(),
                items));
        }

        return samples;
    }
}
