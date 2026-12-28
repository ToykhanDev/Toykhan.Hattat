using System.Globalization;
using System.Reflection;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Documents.Images;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Svg;

namespace Toykhan.Hattat.Tests.Docs;

// The limits and the defaults that the pages about drawing and images name. It is a file of its own so that its `using` lines are not taken for
// those that the samples of the pages are compiled with.
public sealed partial class DocumentationSamplesTests
{
    // The numbers that the pages about drawing and images give: each is compared with the constant of the code that it tells of.
    [Fact]
    public void The_limits_of_lines_links_underlines_and_drawings_that_the_docs_name_are_those_of_the_code()
    {
        var (dash, gap) = LinePattern.Dashed.Lengths(64);
        var (dot, dotGap) = LinePattern.Dotted.Lengths(64);
        AssertSays("docs/lines-and-links.md", $"dashes of {Number(dash / 64)} widths of the line with gaps of {Number(gap / 64)} widths");
        AssertSays("docs/lines-and-links.md", $"dashes of {Number(dot / 64)} width with gaps of {Number(dotGap / 64)} width");
        AssertSays("docs/lines-and-links.md", $"more than {Grouped(Constant(typeof(Page), "MostDashes"))} dashes");
        AssertSays("docs/reports.md", $"more than {Grouped(Constant(typeof(Page), "MostDashes"))} dashes");

        AssertSays("docs/lines-and-links.md", $"at most {Grouped(Constant(typeof(LinkAddress), "LongestAddress"))} characters");
        var label = Number(Constant(typeof(LinkAddress), "LongestLabel"));
        var name = Number(Constant(typeof(LinkAddress), "LongestName"));
        AssertSays("docs/lines-and-links.md", $"at most {label} characters and the whole name at most {name}");

        // In thousandths of the size of the text.
        AssertSays("docs/lines-and-links.md", $"a thickness of {Percent(Constant(typeof(FontLineMetrics), "DefaultThickness"))}");
        var underlineTop = Percent(-Constant(typeof(FontLineMetrics), "DefaultUnderlineTop"));
        AssertSays("docs/lines-and-links.md", $"top {underlineTop} of the size under the baseline");
        AssertSays("docs/lines-and-links.md", $"{Percent(Constant(typeof(FontLineMetrics), "DefaultStrikeoutTop"))} of the size above it");
        AssertSays("docs/lines-and-links.md", $"above a fifth ({Percent(1000 / Constant(typeof(FontLineMetrics), "ThickestPerEm"))}) of the size");

        AssertSays("docs/images.md", $"`SvgOptions.MaxBytes` bytes ({Number(new SvgOptions().MaxBytes / 1_000_000)} million by default)");
        AssertSays("docs/images.md", $"elements more than {Number(Constant(typeof(SvgReader), "MaxDepth"))} deep");
        AssertSays("docs/images.md", $"more than {Grouped(Constant(typeof(SvgReader), "MaxElements"))} elements");
        AssertSays("docs/images.md", $"more than {Grouped(Constant(typeof(SvgBuilder), "MaxVerbs"))} path commands");
        AssertSays("docs/images.md", $"more than {Number(ImageHeader.MaxPixels / 1_000_000)} million pixels");

        static long Constant(Type type, string name) => Convert.ToInt64(
            type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue(),
            CultureInfo.InvariantCulture);
        static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        static string Grouped(long value) => value.ToString("#,0", CultureInfo.InvariantCulture);
        static string Percent(long thousandths) => (thousandths / 10.0).ToString("0.#", CultureInfo.InvariantCulture) + " %";
    }
}
