using System.Diagnostics;
using System.Globalization;
using System.Text;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Svg.SvgTrees;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>
/// The SVG file is not trusted: what is refused is refused with <see cref="HattatImageException"/> and nothing else, the limits are tried from both
/// sides, nothing outside the file is opened, and the reading ends.
/// </summary>
public class SvgSafetyTests
{
    // How long reading a file that is made to be slow may take. The longest of these readings took 0.5 s on the slowest machine of the CI, and a
    // machine that stalls can add some seconds to it. Growth that is out of step with the size of such files is caught by
    // SvgReaderTimeTests.Reading_takes_time_in_step_with_the_size; this limit is below the 30 s of the hang guard.
    internal static readonly TimeSpan ReadingLimit = TimeSpan.FromSeconds(20);

    private static string File(string content, string root = "viewBox=\"0 0 10 10\"") =>
        $"<svg xmlns=\"{SvgTrees.Namespace}\" {root}>{content}</svg>";

    private static HattatImageException Refused(string file, SvgOptions? options = null) =>
        Assert.Throws<HattatImageException>(() => Read(file, options));

    // A file that is not there: whatever tried to open it would fail.
    private static string Missing(string name) => new Uri(Path.Combine(AppContext.BaseDirectory, "not-there", name)).AbsoluteUri;

    private static HattatImageException Refused(byte[] bytes) => Assert.Throws<HattatImageException>(() => SvgReader.Read(bytes, new SvgOptions()));

    // A file may say the same unsupported thing a million times over: nothing is built for what has been said, or once no more warnings are taken.
    [Theory]
    [InlineData(1)]
    [InlineData(150)]
    public void A_feature_that_has_been_reported_costs_nothing_more(int features)
    {
        var report = new SvgReport(false);
        var names = Enumerable.Range(0, features).Select(i => $"a-feature-with-a-name-that-is-longer-than-forty-characters-{i}").ToArray();
        void SayAll()
        {
            foreach (var name in names)
            {
                report.Unsupported(name, " value");
                report.Unsupported("linearGradient");
            }
        }

        SayAll();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            SayAll();
        }

        // Far less than the 100 bytes and more that building one message takes, 2,000 times over at least.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 10_000);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml at all")]
    [InlineData("<svg")]
    [InlineData("<svg><g></svg>")]
    [InlineData("<svg></svg><svg></svg>")]
    [InlineData("<svg a=\"1\" a=\"2\"/>")]
    [InlineData("<svg>\u0001</svg>")]
    [InlineData("<!DOCTYPE svg>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"no-such-encoding\"?><svg/>")]
    public void A_file_that_is_not_well_formed_xml_is_refused(string file) => Refused(file);

    [Theory]
    [InlineData("<html/>")]
    [InlineData("<SVG/>")]
    [InlineData("<svg xmlns=\"urn:other\"/>")]
    public void A_file_whose_root_is_not_svg_is_refused(string file) =>
        Assert.Contains("root", Refused(file).Message, StringComparison.Ordinal);

    [Fact]
    public void Bytes_that_are_not_text_are_refused()
    {
        Refused([0xFF, 0xFE, 0x00]);
        Refused(Encoding.UTF8.GetBytes("<svg a=\"").Concat(new byte[] { 0xC3, 0x28 }).Concat(Encoding.UTF8.GetBytes("\"/>")).ToArray());
        Refused([0x00, 0x00, 0x00, 0x00]);
    }

    [Fact]
    public void A_compressed_svg_is_refused_by_its_name()
    {
        var exception = Refused([0x1F, 0x8B, 0x08, 0x00]);

        Assert.Contains("svgz", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void A_largest_size_of_0_or_below_is_refused(int most) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Read(File(string.Empty), new SvgOptions { MaxBytes = most }));

    [Fact]
    public void A_file_of_the_largest_size_is_read_and_a_larger_one_is_refused()
    {
        var bytes = Encoding.UTF8.GetBytes(File(string.Empty));

        SvgReader.Read(bytes, new SvgOptions { MaxBytes = bytes.Length });
        Assert.Throws<HattatImageException>(() => SvgReader.Read(bytes, new SvgOptions { MaxBytes = bytes.Length - 1 }));
        Assert.Equal(10_000_000, new SvgOptions().MaxBytes);
    }

    [Theory]
    [InlineData("height=\"1\" viewBox=\"0 0 1e-300 1e300\"")]
    [InlineData("width=\"2e9\"")]
    public void A_size_that_is_out_of_range_is_refused(string root) =>
        Assert.Contains("out of range", Refused(File(string.Empty, root)).Message, StringComparison.Ordinal);

    [Fact]
    public void The_message_has_the_line_and_nothing_of_the_file()
    {
        var exception = Refused("<svg>\n\n<secretname attribute=\"secretvalue\"></svg>");

        Assert.Contains("line 3", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("<!DOCTYPE svg [<!ENTITY secretentity \"x\">]>", "<title>&secretentity;</title>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY secretentity \"x\">]>", "<path d=\"&secretentity;\"/>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY secretentity SYSTEM \"file:///etc/hostname\">]>", "<title>&secretentity;</title>")]
    [InlineData("", "<title>&secretentity;</title>")]
    public void A_reference_to_an_entity_is_refused(string doctype, string content)
    {
        var exception = Refused(doctype + File(content));

        Assert.DoesNotContain("secretentity", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Entities_that_are_defined_and_not_referred_to_do_no_harm()
    {
        var drawing = Read(
            "<!DOCTYPE svg [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]>"
            + File("<path d=\"M0 0 H1 V1\"/>"));

        Assert.Single(drawing.Root.Children);
    }

    [Fact]
    public void A_billion_laughs_file_is_refused_at_once()
    {
        var doctype = new StringBuilder("<!DOCTYPE svg [<!ENTITY a0 \"ha\">");
        for (var i = 1; i <= 30; i++)
        {
            var reference = "&a" + (i - 1).ToString(CultureInfo.InvariantCulture) + ";";
            doctype.Append("<!ENTITY a").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" \"")
                .Append(string.Concat(Enumerable.Repeat(reference, 10))).Append("\">");
        }

        var file = doctype.Append("]>").Append(File("<title>&a30;</title>")).ToString();
        var watch = Stopwatch.StartNew();

        HangGuard.Run("a billion laughs", () => Refused(file));

        Assert.True(watch.Elapsed < ReadingLimit, $"{watch.Elapsed}");
    }

    [Fact]
    public void The_type_of_the_document_is_passed_over_and_nothing_of_it_is_opened()
    {
        var doctype = $"<!DOCTYPE svg SYSTEM \"{Missing("a.dtd")}\" [<!ENTITY % p SYSTEM \"{Missing("b.dtd")}\"> %p;]>";

        var drawing = HangGuard.Run("an external type", () => Read(doctype + File("<path d=\"M0 0 H1 V1\"/>")));

        Assert.Single(drawing.Root.Children);
    }

    [Fact]
    public void References_to_other_files_are_not_opened()
    {
        var file = $"<?xml-stylesheet href=\"{Missing("a.css")}\"?>" + File(
            $"<style>@import url({Missing("b.css")});</style><image href=\"{Missing("c.png")}\"/><use href=\"{Missing("d.svg")}#x\"/>"
            + $"<path d=\"M0 0 H1 V1\" fill=\"url({Missing("e.svg")}#x)\" stroke=\"red\"/>");

        var drawing = HangGuard.Run("outside references", () => Read(file));

        OrdinalAssert.Equal(["@import", "image", "use", "paint server"], Features(drawing));
        Assert.Single(drawing.Root.Children);
    }

    [Theory]
    [InlineData("g")]
    [InlineData("text")]
    [InlineData("x:y")]
    public void The_depth_of_elements_is_at_most_64(string name)
    {
        string Nested(int depth) =>
            $"<svg xmlns=\"{SvgTrees.Namespace}\" xmlns:x=\"urn:x\">"
            + string.Concat(Enumerable.Repeat($"<{name}>", depth - 1)) + string.Concat(Enumerable.Repeat($"</{name}>", depth - 1)) + "</svg>";

        Read(Nested(64));
        Assert.Contains("deep", Refused(Nested(65)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_element_at_depth_65_is_refused_too()
    {
        var file = File(string.Concat(Enumerable.Repeat("<g>", 63)) + "<rect/>" + string.Concat(Enumerable.Repeat("</g>", 63)));

        Refused(file);
        Read(File(string.Concat(Enumerable.Repeat("<g>", 62)) + "<rect/>" + string.Concat(Enumerable.Repeat("</g>", 62))));
    }

    [Fact]
    public void Two_hundred_levels_of_groups_are_refused()
    {
        Refused(File(string.Concat(Enumerable.Repeat("<g>", 200)) + string.Concat(Enumerable.Repeat("</g>", 200))));
    }

    [Theory]
    [InlineData("<rect/>")]
    [InlineData("<x:y/>")]
    public void There_are_at_most_50000_elements(string element)
    {
        string Many(int count) => File(string.Concat(Enumerable.Repeat(element, count - 1)), "xmlns:x=\"urn:x\" viewBox=\"0 0 1 1\"");

        Read(Many(50_000));
        Assert.Contains("elements", Refused(Many(50_001)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_paths_of_a_drawing_have_at_most_1000000_commands_together()
    {
        // A path of "M0 0" and n lines has n + 1 commands.
        string Lines(int lines) => "<path d=\"M0 0" + string.Concat(Enumerable.Repeat(" 1 1", lines)) + "\"/>";

        Read(File(Lines(999_999)));
        Assert.Contains("commands", Refused(File(Lines(1_000_000))).Message, StringComparison.Ordinal);
        Read(File(Lines(499_999) + Lines(499_999)));
        Refused(File(Lines(499_999) + Lines(500_000)));
        Refused(File(Lines(999_999) + "<rect width=\"1\" height=\"1\"/>"));
        Refused(File(Lines(999_998) + "<polyline points=\"1 1 2 2 3 3\"/>"));
    }

    [Fact]
    public void The_commands_of_a_path_that_is_not_drawn_are_not_counted()
    {
        var path = "<path fill=\"none\" d=\"M0 0" + string.Concat(Enumerable.Repeat(" 1 1", 600_000)) + "\"/>";

        Read(File(path + path + "<defs>" + path + "</defs>"));
    }

    [Theory]
    [InlineData("<path d=\"M0 0 H100000\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"1 1\"/>")]
    [InlineData("<path d=\"M0 0 H50000\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"1 1\"/>"
        + "<path d=\"M0 0 H50000\" stroke=\"red\" stroke-dasharray=\"1\"/>")]
    [InlineData("<path d=\"M0 0 H25000\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"1\" transform=\"scale(4)\"/>")]
    [InlineData("<path d=\"M0 0 H100 V100 H0 Z\" fill=\"none\" stroke=\"red\" stroke-dasharray=\".004\"/>")]
    // The line that closes a path counts in its length: there and back, 97,532 dashes and gaps.
    [InlineData("<path d=\"M0 0 L1000 1000 Z\" fill=\"none\" stroke=\"red\" stroke-dasharray=\".029\"/>")]
    public void A_drawing_with_100000_dashes_is_read(string content) => Read(File(content));

    [Theory]
    [InlineData("<path d=\"M0 0 H100002\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"1 1\"/>")]
    [InlineData("<path d=\"M0 0 H50000\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"1 1\"/>"
        + "<path d=\"M0 0 H50002\" stroke=\"red\" stroke-dasharray=\"1\"/>")]
    [InlineData("<path d=\"M0 0 H100 V100 H0 Z\" fill=\"none\" stroke=\"red\" stroke-dasharray=\".0039\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" stroke=\"red\" stroke-dasharray=\"1e-300\"/>")]
    [InlineData("<path d=\"M-1e308 0 H1e308\" stroke=\"red\" stroke-dasharray=\"1e308\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" stroke=\"red\" stroke-dasharray=\"1e-300\" transform=\"scale(1e-100)\"/>")]
    [InlineData("<g stroke=\"red\" stroke-dasharray=\".00009\"><line x2=\"10\"/></g>")]
    // 101,015 with the line that closes the path, half of them without it.
    [InlineData("<path d=\"M0 0 L1000 1000 Z\" fill=\"none\" stroke=\"red\" stroke-dasharray=\".028\"/>")]
    public void Too_many_dashes_are_refused(string content) =>
        Assert.Contains("too many dashes", Refused(File(content)).Message, StringComparison.Ordinal);

    // Wide lines with patterns far shorter than their width lay thousands of dashes over each other, and each is drawn on every row of the line: the
    // product of the number of dashes and the width, as a part of the longer side of the view box, is at most 1,500.
    [Theory]
    [InlineData(900, "round", "0.0202")]
    [InlineData(900, "butt", "0.55")]
    [InlineData(900, "square", "0.55")]
    [InlineData(100, "butt", "0.06")]
    public void Too_many_dashes_that_lie_over_each_other_are_refused(int width, string cap, string dashes) =>
        Assert.Contains("too many dashes", Refused(WideLine(width, cap, dashes)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData(900, "round", "0.65")]
    [InlineData(900, "butt", "0.65")]
    [InlineData(100, "butt", "0.07")]
    [InlineData(20, "butt", "0.1")] // thin: at most as many dashes as any other line
    [InlineData(10, "round", "0 16")] // dotted
    [InlineData(50, "butt", "1 1")]
    [InlineData(900, "butt", "8 8")]
    public void Dashed_and_dotted_wide_lines_are_read(int width, string cap, string dashes) => Read(WideLine(width, cap, dashes));

    [Fact]
    public void The_dashes_over_each_other_of_all_shapes_count_together()
    {
        const string line = "<path d=\"M0 500H1000\" stroke=\"red\" stroke-width=\"900\" stroke-dasharray=\"1\"/>";
        var root = "viewBox=\"0 0 1000 1000\"";

        // 1,000 dashes and gaps of 900 of 1,000 units are 900 for each.
        Read(File(line, root));
        Assert.Contains("too many dashes", Refused(File(line + line, root)).Message, StringComparison.Ordinal);
    }

    // Under the overlap that is counted as nothing, the dashes of all lines together are limited too: the number of the dashes times the width, as a
    // part of the longer side of the view box, is at most 10,000, and with round ends, which are curves, at most a quarter of that.
    [Theory]
    [InlineData(39, 900, "butt", "3.55")]
    [InlineData(39, 900, "square", "3.55")]
    [InlineData(9, 900, "round", "3.55")]
    [InlineData(40, 200, "butt", "0.8")]
    [InlineData(10, 100, "round", "0.4")]
    public void Wide_dashed_lines_up_to_the_limit_of_all_are_read(int lines, int width, string cap, string dashes) =>
        Read(File(SvgSample.WideDashes(lines, width, cap, dashes), "viewBox=\"0 0 1000 1000\""));

    [Theory]
    [InlineData(40, 900, "butt", "3.55")]
    [InlineData(40, 900, "square", "3.55")]
    [InlineData(10, 900, "round", "3.55")]
    [InlineData(350, 900, "round", "3.55")]
    [InlineData(41, 200, "butt", "0.8")]
    [InlineData(11, 100, "round", "0.4")]
    public void Wide_dashed_lines_beyond_the_limit_of_all_are_refused(int lines, int width, string cap, string dashes) =>
        Assert.Contains(
            "too many dashes",
            Refused(File(SvgSample.WideDashes(lines, width, cap, dashes), "viewBox=\"0 0 1000 1000\"")).Message,
            StringComparison.Ordinal);

    // What drawings have: many thin dashed lines, a grid of dots, a frame and a wide band.
    [Theory]
    [InlineData(200, 2, "butt", "4 2")]
    [InlineData(200, 6, "round", "0 12")]
    [InlineData(100, 20, "round", "0 40")]
    [InlineData(20, 100, "butt", "20 10")]
    public void Many_ordinary_dashed_and_dotted_lines_are_read(int lines, int width, string cap, string dashes) =>
        Read(File(SvgSample.WideDashes(lines, width, cap, dashes), "viewBox=\"0 0 1000 1000\""));

    // A dash is painted over the whole width of its line, however short the line is: the limits count the width, not the length, of short wide lines.
    // Of the lines of 14 units, 3 have 1,437 of the 1,500 of the dashes over each other, and 79 with flat ends or 19 with round ones have less than
    // the 10,000 of all.
    [Theory]
    [InlineData(3, "butt", "0.0263")]
    [InlineData(3, "round", "0.0263")]
    [InlineData(79, "butt", "0.1")]
    [InlineData(19, "round", "0.1")]
    public void Short_wide_dashed_lines_up_to_the_limit_are_read(int lines, string cap, string dashes) =>
        Read(File(SvgSample.WideDashes(lines, 900, cap, dashes, 14), "viewBox=\"0 0 1000 1000\""));

    [Theory]
    [InlineData(4, "butt", "0.0263")]
    [InlineData(4, "round", "0.0263")]
    [InlineData(180, "round", "0.0263")]
    [InlineData(80, "butt", "0.1")]
    [InlineData(20, "round", "0.1")]
    public void Short_wide_dashed_lines_beyond_the_limit_are_refused(int lines, string cap, string dashes) =>
        Assert.Contains(
            "too many dashes",
            Refused(File(SvgSample.WideDashes(lines, 900, cap, dashes, 14), "viewBox=\"0 0 1000 1000\"")).Message,
            StringComparison.Ordinal);

    [Theory]
    [InlineData(500, 2, "butt", "4 2")]
    [InlineData(500, 6, "round", "0 12")]
    [InlineData(200, 20, "butt", "4 2")]
    public void Many_ordinary_short_dashed_lines_are_read(int lines, int width, string cap, string dashes) =>
        Read(File(SvgSample.WideDashes(lines, width, cap, dashes, 14), "viewBox=\"0 0 1000 1000\""));

    private static string WideLine(int width, string cap, string dashes) => File(
        string.Create(
            CultureInfo.InvariantCulture,
            $"<path d=\"M0 500H1000\" stroke=\"red\" stroke-width=\"{width}\" stroke-linecap=\"{cap}\" stroke-dasharray=\"{dashes}\"/>"),
        "viewBox=\"0 0 1000 1000\"");

    [Fact]
    public void The_entries_of_a_dash_list_count_for_each_shape_that_has_it()
    {
        var list = string.Join(' ', Enumerable.Repeat("1000", 50_000));
        var shape = "<path d=\"M0 0 H1 V1\" stroke=\"red\"/>";

        Read(File($"<g stroke-dasharray=\"{list}\">{shape}{shape}</g>"));
        Refused(File($"<g stroke-dasharray=\"{list}\">{shape}{shape}{shape}</g>"));
        Read(File($"<g stroke-dasharray=\"{list}\"><path d=\"M0 0 H1 V1\"/></g>"));
    }

    [Fact]
    public void Dashes_of_lines_that_are_not_drawn_are_not_counted()
    {
        Read(File(
            "<path d=\"M0 0 H100000 V100000\" stroke-dasharray=\"1\"/>"
            + "<path d=\"M0 0 H100000 V100000\" stroke=\"red\" stroke-width=\"0\" stroke-dasharray=\"1\"/>"));
    }

    [Theory]
    [InlineData("<path d=\"M1e999 0 H1\"/>")]
    [InlineData("<path d=\"M0 0 L1e308 1e308 l1e308 1e308\" stroke=\"red\"/>")]
    [InlineData("<rect x=\"NaN\" width=\"Infinity\" height=\"1e999\"/>")]
    [InlineData("<rect width=\"1e308\" height=\"1e308\" x=\"1e308\"/>")]
    [InlineData("<circle r=\"1e308\" stroke=\"red\" transform=\"scale(1e308) rotate(1e999)\"/>")]
    [InlineData("<path d=\"M0 0 A1e308 1e308 0 0 1 1e308 1e308\" stroke=\"red\" stroke-width=\"1e308mm\"/>")]
    [InlineData("<g transform=\"translate(1e308) translate(1e308) scale(1e308)\"><rect width=\"1\" height=\"1\"/></g>")]
    [InlineData("<g transform=\"scale(1e-200)\"><g transform=\"scale(1e-200)\"><rect width=\"1\" height=\"1\"/></g></g>")]
    public void Numbers_that_are_too_large_or_not_numbers_end_in_a_drawing(string content)
    {
        var drawing = HangGuard.Run(content, () => Read(File(content)));

        Assert.All(drawing.Root.Children, node =>
        {
            var shape = (SvgShape)node;
            Assert.All(shape.Points, point => Assert.True(shape.Transform.Apply(point).IsFinite));
        });
    }

    [Fact]
    public void Files_that_are_broken_at_random_are_read_or_refused()
    {
        var source = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY a \"b\">]>"
            + "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:i=\"urn:i\" width=\"10mm\" viewBox=\"0 0 100 50\""
            + " preserveAspectRatio=\"xMinYMin slice\">"
            + "<defs><linearGradient id=\"g\"/></defs><style type=\"text/css\"><![CDATA[.a{fill:url(#g);stroke:#123;stroke-dasharray:1 2 3}"
            + " g > a{x:1!important} @media x{y{}}]]></style>"
            + "<g transform=\"translate(1,2) rotate(30) skewX(3)\" opacity=\".5\" fill=\"currentColor\" color=\"rgb(1,2,3)\">"
            + "<path class=\"a\" d=\"M0 0 C1 2 3 4 5 6 a1 1 0 011 1z\"/>"
            + "<rect x=\"1\" y=\"2\" width=\"50%\" height=\"4pt\" rx=\"1\"/><circle r=\"3\" stroke=\"red\" stroke-width=\"2\"/><ellipse rx=\"2\"/>"
            + "<line x2=\"3\"/><polyline points=\"1,2 3,4\"/><polygon points=\"1,2 3,4 5,6\" style=\"fill-rule:evenodd;opacity:.5\"/></g>"
            + "<text>t</text></svg>");
        var random = new Random(20261224);
        var alphabet = "<>\"'=/&;:{}()#.!@*[]% -0123456789eEMmLlAaZzxy"u8.ToArray();
        var options = new SvgOptions();
        var read = 0;

        // Files of one run of the guard: all of them in one run take seconds, and longer than its limit on a slow and busy machine.
        const int batch = 250;
        for (var done = 0; done < 20_000; done += batch)
        {
            read += HangGuard.Run("broken files", () =>
            {
                var count = 0;
                for (var i = 0; i < batch; i++)
                {
                    var bytes = source.ToList();
                    for (var change = random.Next(1, 5); change > 0; change--)
                    {
                        var at = random.Next(bytes.Count);
                        switch (random.Next(4))
                        {
                            case 0:
                                bytes[at] = alphabet[random.Next(alphabet.Length)];
                                break;
                            case 1:
                                bytes[at] = (byte)random.Next(256);
                                break;
                            case 2:
                                bytes.RemoveRange(at, Math.Min(random.Next(1, 30), bytes.Count - at));
                                break;
                            default:
                                var from = random.Next(bytes.Count);
                                bytes.InsertRange(at, bytes.GetRange(from, Math.Min(random.Next(1, 40), bytes.Count - from)));
                                break;
                        }
                    }

                    try
                    {
                        SvgReader.Read([.. bytes], options);
                        count++;
                    }
                    catch (HattatImageException)
                    {
                    }
                }

                return count;
            });
        }

        // Some of the changes leave a file that can still be read; the test would say nothing if none did.
        Assert.InRange(read, 1, 19_999);
    }
}

/// <summary>The time of reading a drawing grows with the size of the file, whatever the file is made of.</summary>
[Collection(LinearTime.CollectionName)]
public class SvgReaderTimeTests
{
    private static byte[] File(string content) =>
        Encoding.UTF8.GetBytes($"<svg xmlns=\"{SvgTrees.Namespace}\" viewBox=\"0 0 10 10\">{content}</svg>");

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static string Numbered(int count, Func<string, string> part) =>
        string.Concat(Enumerable.Range(0, count).Select(i => part(i.ToString(CultureInfo.InvariantCulture))));

    private static TimeSpan Timed(byte[] bytes)
    {
        var watch = Stopwatch.StartNew();
        HangGuard.Run("a large drawing", () => SvgReader.Read(bytes, new SvgOptions()));
        return watch.Elapsed;
    }

    public static TheoryData<string> Large => new()
    {
        "rules",
        "selectors",
        "classes",
        "comments",
        "attributes",
        "brackets",
        "namespaces",
        "doctype",
        "text",
        "ids",
        "points",
    };

    // Files near the largest size that is read, each of one kind of thing that could be read in more than a pass.
    private static byte[] LargeFile(string kind, int scale) => kind switch
    {
        // The same selector many times, and many elements that it matches.
        "rules" => File("<style>" + Repeat(".a{fill:red}", 2_000 * scale) + "</style>" + Repeat("<rect class=\"a\"/>", 490 * scale)),
        "selectors" => File("<style>" + Repeat(".a,.b,.c,.d,.e,.f{fill:red;stroke:red;opacity:1;display:inline}", 1_000 * scale) + "</style>"
            + Repeat("<rect class=\"a b c d e f\"/>", 490 * scale)),
        "classes" => File("<style>.a{fill:red}</style><rect class=\"" + Repeat("a ", 40_000 * scale) + "\"/>"),
        "comments" => File("<style>" + Repeat("/**/", 20_000 * scale) + Repeat("/*", 2) + "</style>"),
        "attributes" => File("<g " + Numbered(700 * scale, i => "a" + i + "=\"1\" ") + "/>"),
        "brackets" => File("<style>" + Repeat("(", 20_000 * scale) + Repeat("a{", 10_000 * scale) + "</style>"),
        "namespaces" => File("<g " + Numbered(500 * scale, i => "xmlns:a" + i + "=\"u\" ") + "/>"),
        "doctype" => Encoding.UTF8.GetBytes(
            "<!DOCTYPE svg [" + Repeat("<!ENTITY a \"b\">", 6_000 * scale) + "]><svg xmlns=\"" + SvgTrees.Namespace + "\"/>"),
        "text" => File("<style>" + Repeat("a<!---->", 12_000 * scale) + "</style>"),
        "ids" => File("<style>" + Numbered(2_000 * scale, i => "#i" + i + "{fill:url(#i1)}") + "</style>"
            + Repeat("<rect id=\"i1\"/>", 490 * scale)),
        _ => File("<polyline points=\"" + Repeat("1 1 ", 9_000 * scale) + "\"/>"),
    };

    [Theory]
    [MemberData(nameof(Large))]
    public void Reading_takes_time_in_step_with_the_size(string kind) => LinearTime.AssertLinear(
        "svg " + kind, 100, scale => LargeFile(kind, scale), bytes => SvgReader.Read(bytes, new SvgOptions()).Warnings.Count);

    [Theory]
    [MemberData(nameof(Large))]
    public void A_large_file_is_near_the_largest_size(string kind) =>
        Assert.InRange(LargeFile(kind, 100).Length, 700_000, new SvgOptions().MaxBytes);

    [Theory]
    [MemberData(nameof(Large))]
    public void A_large_file_is_read_within_20_seconds(string kind)
    {
        var elapsed = Timed(LargeFile(kind, 100));

        Assert.True(elapsed < SvgSafetyTests.ReadingLimit, $"{kind}: {elapsed}");
    }
}
