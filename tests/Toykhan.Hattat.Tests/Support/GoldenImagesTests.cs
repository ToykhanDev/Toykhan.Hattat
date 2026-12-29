using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The kinds of system that the golden images are judged on, the limits of each kind for each part of the sample pages and the rule that sets them from
/// what each part measured in CI, how a part is measured and judged, what is said when some are beyond their limits, and the log that each system writes
/// of what it gives, so that the test of the golden images can be trusted to look at every part on every system.
/// </summary>
[Collection(GoldenImagesCollection.Name)]
public class GoldenImagesTests
{
    // A white image with grey pixels at the given places (the grey is the same in red, green and blue).
    private static byte[] Png(int width, int height, params (int X, int Y, byte Grey)[] pixels)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.White);
        foreach (var (x, y, grey) in pixels)
        {
            bitmap.SetPixel(x, y, new SKColor(grey, grey, grey));
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static ImageMeasurement Measured(string name, double inkRatio, double meanAbs, long difference, int goldenInk = 900) =>
        new(name, goldenInk, inkRatio, meanAbs, difference);

    private static JudgedPart Judged(string name, double inkRatio, double meanAbs, long difference, ImageLimits? limits) =>
        new(Measured(name, inkRatio, meanAbs, difference), limits);

    // The parts of the sample pages: the boxes of text, the line and the rectangle that the sample document has, and each of its pages.
    private static string[] PartsOfTheSample()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = SampleDocument.BuildWithRegions(fonts);
        return regions.Select(region => region.Name).Concat(Enumerable.Range(1, document.Pages.Count).Select(page => $"page {page}")).Order(StringComparer.Ordinal).ToArray();
    }

    // The parts of the page of pictures: each region of the picture sample, and the whole page.
    private static string[] PartsOfThePictures()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = PictureSample.Build(fonts);
        return regions.Select(region => region.Name).Concat(Enumerable.Range(1, document.Pages.Count).Select(page => $"page {page} of pictures")).Order(StringComparer.Ordinal).ToArray();
    }

    // The parts of the pages of the orders: one for each golden page of the orders (page-orders-1.png, page-orders-2.png ...).
    private static string[] PartsOfTheOrders()
    {
        var pages = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "golden"), "page-orders-*.png").Length;
        Assert.True(pages > 0, "the golden pages of the orders are not beside the tests");
        return Enumerable.Range(1, pages).Select(page => $"page {page} of the orders").Order(StringComparer.Ordinal).ToArray();
    }

    // The parts of the page of drawings: each region of the drawing sample, and the whole page.
    private static string[] PartsOfTheDrawings()
    {
        using var fonts = TestFonts.Collection();
        var (document, regions) = SvgSample.Build(fonts);
        var pages = Enumerable.Range(1, document.Pages.Count).Select(page => $"page {page} of drawings");
        return regions.Select(region => region.Name).Concat(pages).Order(StringComparer.Ordinal).ToArray();
    }

    private static readonly ImageSystem[] OtherSystems = [ImageSystem.LinuxArm64, ImageSystem.Windows, ImageSystem.MacOS];

    // ---- the kinds of system -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true, false, false, Architecture.X64, "linux-x64")]
    [InlineData(true, false, false, Architecture.Arm64, "linux-arm64")]
    [InlineData(false, true, false, Architecture.X64, "windows")]
    [InlineData(false, true, false, Architecture.Arm64, "windows")]
    [InlineData(false, true, false, Architecture.X86, "windows")]
    [InlineData(false, false, true, Architecture.X64, "macos")]
    [InlineData(false, false, true, Architecture.Arm64, "macos")]
    [InlineData(true, false, false, Architecture.Arm, null)] // a Linux on a processor that nobody has measured has no limits
    [InlineData(true, false, false, Architecture.X86, null)]
    [InlineData(true, false, false, Architecture.S390x, null)]
    [InlineData(false, false, false, Architecture.X64, null)] // another operating system
    [InlineData(false, false, false, Architecture.Arm64, null)]
    public void A_system_is_classified_by_its_operating_system_and_for_Linux_by_its_processor(
        bool isLinux, bool isWindows, bool isMacOS, Architecture architecture, string? expected)
    {
        var system = GoldenImages.Classify(isLinux, isWindows, isMacOS, architecture);

        Assert.Equal(expected, system is { } kind ? GoldenImages.NameOf(kind) : null);
    }

    [Fact]
    public void The_system_that_the_tests_run_on_is_one_of_the_kinds()
    {
        // Every system that CI runs on has limits: a test run on one that does not fails, and says so (see the test of the golden images).
        var expected = GoldenImages.Classify(OperatingSystem.IsLinux(), OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture);

        Assert.NotNull(GoldenImages.Current);
        Assert.Equal(expected, GoldenImages.Current);
    }

    [Fact]
    public void Every_kind_of_system_has_a_name_of_its_own()
    {
        var kinds = Enum.GetValues<ImageSystem>();

        OrdinalAssert.Equal(["linux-x64", "linux-arm64", "windows", "macos"], kinds.Select(GoldenImages.NameOf));
        Assert.Throws<ArgumentOutOfRangeException>(() => GoldenImages.NameOf((ImageSystem)99));
    }

    // ---- the limits of each kind of system, for each part -------------------------------------------------------------------

    [Fact]
    public void Every_part_of_the_sample_pages_has_limits_on_every_kind_of_system_and_nothing_else_has()
    {
        // A box added to the sample document, a picture, or a page, has to be given its row (and its numbers from CI) before the build is green on every system.
        var sample = PartsOfTheSample();
        var pictures = PartsOfThePictures();
        var orders = PartsOfTheOrders();
        var drawings = PartsOfTheDrawings();
        var parts = sample.Concat(pictures).Concat(orders).Concat(drawings).Order(StringComparer.Ordinal).ToArray();

        OrdinalAssert.Equal(sample, GoldenImages.Parts.Order(StringComparer.Ordinal).ToArray());
        OrdinalAssert.Equal(pictures, GoldenImages.PictureParts.Order(StringComparer.Ordinal).ToArray());
        OrdinalAssert.Equal(orders, GoldenImages.OrderParts.Order(StringComparer.Ordinal).ToArray());
        OrdinalAssert.Equal(drawings, GoldenImages.DrawingParts.Order(StringComparer.Ordinal).ToArray());
        OrdinalAssert.Equal(parts, GoldenImages.AllParts.Order(StringComparer.Ordinal).ToArray());
        foreach (var system in Enum.GetValues<ImageSystem>())
        {
            OrdinalAssert.Equal(parts, GoldenImages.Calibrations(system).Keys.Order(StringComparer.Ordinal).ToArray());
            foreach (var part in parts)
            {
                Assert.True(GoldenImages.LimitsOf(system, part) is not null, $"{GoldenImages.NameOf(system)}: {part}");
            }

            Assert.Null(GoldenImages.LimitsOf(system, "a part that the sample does not have"));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => GoldenImages.LimitsOf((ImageSystem)99, "title"));
        Assert.Throws<ArgumentOutOfRangeException>(() => GoldenImages.Calibrations((ImageSystem)99));
    }

    [Fact]
    public void A_part_is_in_one_list_of_parts_only()
    {
        // The parts of the sample document stay as they are (the test above holds it); those of the pictures and of the orders are in lists of their own.
        var all = GoldenImages.Parts.Concat(GoldenImages.PictureParts).Concat(GoldenImages.OrderParts).Concat(GoldenImages.DrawingParts).ToArray();

        Assert.Equal(all.Length, all.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(all.Length, GoldenImages.AllParts.Count);
        Assert.Equal(all.Length, GoldenImages.Calibrations(ImageSystem.LinuxX64).Count);
    }

    [Fact]
    public void Linux_x64_has_the_strict_limits_for_every_part()
    {
        // Linux x64 is where the golden images are made: its limits are what they were before the kinds of system were told apart (the ink ratio of 0.995,
        // the mean difference of 1, and the total difference of 100 that sees one lost mark of a letter), and every part measured nothing that differs there.
        Assert.Equal(new ImageLimits(0.995, 1.0, 100), GoldenImages.Strict);
        Assert.Equal(100, GoldenImages.StrictMaxDifference);
        foreach (var part in GoldenImages.AllParts)
        {
            Assert.Equal(GoldenImages.Strict, GoldenImages.LimitsOf(ImageSystem.LinuxX64, part));
            Assert.Equal(new ImageWorst(1.0, 0.0, 0), GoldenImages.Calibrations(ImageSystem.LinuxX64)[part].Worst);
        }
    }

    [Fact]
    public void The_limits_of_the_other_kinds_of_system_are_what_the_rule_gives_for_what_each_part_measured()
    {
        // Each row of the table has what the part measured at worst, and the limits that were set from it: they are the ones that the rule gives.
        foreach (var system in OtherSystems)
        {
            foreach (var (part, calibration) in GoldenImages.Calibrations(system))
            {
                var given = GoldenImages.LimitsFor(calibration.Worst);
                Assert.True(given == calibration.Limits, $"{GoldenImages.NameOf(system)}: {part}: the limits are {calibration.Limits}, the rule gives {given} for {calibration.Worst}");
            }
        }
    }

    [Theory]
    [InlineData((int)ImageSystem.LinuxArm64, "drawing", 0.99996, 0.016, 817)]
    [InlineData((int)ImageSystem.LinuxArm64, "drawing-grey-faded", 0.99985, 0.180, 2386)]
    [InlineData((int)ImageSystem.LinuxArm64, "drawing-cover", 0.99908, 0.024, 260)]
    [InlineData((int)ImageSystem.LinuxArm64, "drawing-stretch", 1.00000, 0.023, 607)]
    [InlineData((int)ImageSystem.LinuxArm64, "page 1 of drawings", 0.99990, 0.040, 4070)]
    [InlineData((int)ImageSystem.Windows, "drawing", 0.99996, 0.016, 817)]
    [InlineData((int)ImageSystem.Windows, "drawing-grey-faded", 0.99985, 0.180, 2386)]
    [InlineData((int)ImageSystem.Windows, "drawing-cover", 0.99908, 0.024, 260)]
    [InlineData((int)ImageSystem.Windows, "drawing-stretch", 1.00000, 0.023, 607)]
    [InlineData((int)ImageSystem.Windows, "page 1 of drawings", 0.99990, 0.040, 4070)]
    [InlineData((int)ImageSystem.MacOS, "drawing", 0.99998, 0.142, 7337)]
    [InlineData((int)ImageSystem.MacOS, "drawing-grey-faded", 0.99992, 1.005, 13316)]
    [InlineData((int)ImageSystem.MacOS, "drawing-cover", 0.99881, 0.196, 2138)]
    [InlineData((int)ImageSystem.MacOS, "drawing-stretch", 0.99992, 0.148, 3899)]
    [InlineData((int)ImageSystem.MacOS, "page 1 of drawings", 0.99987, 0.261, 26690)]
    public void The_rows_of_the_drawings_are_what_CI_measured_and_let_it_through(
        int system, string part, double inkRatio, double meanAbs, long difference)
    {
        // What the jobs of the run of GoldenImages.DrawingCalibrationRun measured at worst on the systems of each kind.
        var kind = (ImageSystem)system;
        var failures = GoldenImages.FailuresOf(new JudgedPart(Measured(part, inkRatio, meanAbs, difference), GoldenImages.LimitsOf(kind, part)));

        Assert.True(failures.Count == 0, $"{GoldenImages.NameOf(kind)}: {part}: {string.Join("; ", failures)}");
        Assert.Equal(new ImageWorst(inkRatio, meanAbs, difference), GoldenImages.Calibrations(kind)[part].Worst);
    }

    [Fact]
    public void Every_part_is_within_its_limits_at_the_worst_that_was_measured_for_it()
    {
        foreach (var system in Enum.GetValues<ImageSystem>())
        {
            foreach (var (part, calibration) in GoldenImages.Calibrations(system))
            {
                var worst = calibration.Worst;
                var failures = GoldenImages.FailuresOf(new JudgedPart(Measured(part, worst.InkRatio, worst.MeanAbs, worst.Difference), calibration.Limits));

                Assert.True(failures.Count == 0, $"{GoldenImages.NameOf(system)}: {part}: {string.Join("; ", failures)}");
            }
        }
    }

    [Fact]
    public void The_rule_gives_limits_from_the_worst_with_a_margin_and_none_that_is_stricter_than_those_of_Linux_x64()
    {
        // Nothing differs: the limits of Linux x64 as they are (the margin alone would give an ink ratio of 0.99).
        Assert.Equal(GoldenImages.Strict, GoldenImages.LimitsFor(new ImageWorst(1.0, 0.0, 0)));

        // The ink ratio: 0.01 below the worst, or a quarter of what was lost below it if that is more, taken down to 4 decimals, and not above 0.995.
        Assert.Equal(0.9875, GoldenImages.LimitsFor(new ImageWorst(0.99751, 0.146, 351)).MinInkRatio); // 0.98751
        Assert.Equal(0.9316, GoldenImages.LimitsFor(new ImageWorst(0.94532, 30.209, 37157)).MinInkRatio); // a quarter of 0.05468 is 0.01367: 0.93165
        Assert.Equal(0.875, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 5)).MinInkRatio); // a quarter of 0.1 is 0.025
        Assert.Equal(0.99, GoldenImages.LimitsFor(new ImageWorst(1.0, 0.004, 299)).MinInkRatio); // nothing lost, but something differs: 0.01 below 1
        Assert.Equal(0.995, GoldenImages.LimitsFor(new ImageWorst(1.0, 0.0, 0)).MinInkRatio);

        // The mean difference: a quarter more, taken up to a multiple of 0.5, and not under 1.
        Assert.Equal(38.0, GoldenImages.LimitsFor(new ImageWorst(0.9, 30.209, 5)).MaxMeanAbs); // 37.76125
        Assert.Equal(2.0, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.6, 5)).MaxMeanAbs); // 2.0 exactly: not taken to 2.5
        Assert.Equal(2.5, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.61, 5)).MaxMeanAbs); // 2.0125
        Assert.Equal(1.0, GoldenImages.LimitsFor(new ImageWorst(0.9, 0.4, 5)).MaxMeanAbs); // 0.5, under the 1 of Linux x64
        Assert.Equal(1.0, GoldenImages.LimitsFor(new ImageWorst(0.9, 0.8, 5)).MaxMeanAbs); // 1.0 exactly

        // The total difference: a half more, taken up to a multiple of 50, and not under 100.
        Assert.Equal(550, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 351)).MaxDifference); // 526.5
        Assert.Equal(300, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 200)).MaxDifference); // 300 exactly: not taken to 350
        Assert.Equal(350, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 201)).MaxDifference); // 301.5
        Assert.Equal(150, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 100)).MaxDifference);
        Assert.Equal(150, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 67)).MaxDifference); // 100.5
        Assert.Equal(100, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 66)).MaxDifference); // 99
        Assert.Equal(100, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 8)).MaxDifference); // under the 100 of Linux x64
        Assert.Equal(220450, GoldenImages.LimitsFor(new ImageWorst(0.9, 1.0, 146934)).MaxDifference); // 220401
    }

    [Fact]
    public void Some_limits_are_spelled_out()
    {
        // Worked out by hand from the worst that CI measured (the rows of the table have the numbers): the rule is not what is being repeated here.
        Assert.Equal(new ImageLimits(0.9394, 39.0, 51200), GoldenImages.LimitsOf(ImageSystem.Windows, "chinese")); // 0.95158, 31.058, 34102
        Assert.Equal(new ImageLimits(0.99, 1.0, 1600), GoldenImages.LimitsOf(ImageSystem.Windows, "rule")); // 1, 0.333, 1047
        Assert.Equal(new ImageLimits(0.9885, 2.0, 215250), GoldenImages.LimitsOf(ImageSystem.Windows, "page 1")); // 0.99857, 1.439, 143489
        Assert.Equal(new ImageLimits(0.986, 1.0, 500), GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "title")); // 0.99601, 0.142, 321
        Assert.Equal(new ImageLimits(0.99, 1.0, 450), GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "rectangle")); // 1, 0.004, 299
        Assert.Equal(GoldenImages.Strict, GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "english")); // measured to differ in nothing
        Assert.Equal(new ImageLimits(0.9847, 5.0, 3150), GoldenImages.LimitsOf(ImageSystem.MacOS, "arabic")); // 0.99470, 3.609, 2068
        Assert.Equal(new ImageLimits(0.9846, 8.0, 37800), GoldenImages.LimitsOf(ImageSystem.MacOS, "page 2")); // 0.99465, 6.361, 25175

        // The page of pictures and the pages of the orders.
        Assert.Equal(new ImageLimits(0.9776, 4.0, 133450), GoldenImages.LimitsOf(ImageSystem.Windows, "page 1 of the orders")); // 0.98766, 2.861, 88952
        Assert.Equal(new ImageLimits(0.9853, 2.0, 223750), GoldenImages.LimitsOf(ImageSystem.Windows, "page 2 of the orders")); // 0.99538, 1.551, 149159
        Assert.Equal(new ImageLimits(0.9897, 1.0, 9550), GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "page 2 of the orders")); // 0.99973, 0.066, 6362
        Assert.Equal(new ImageLimits(0.9892, 1.5, 86850), GoldenImages.LimitsOf(ImageSystem.MacOS, "page 5 of the orders")); // 0.99926, 1.121, 57874
        Assert.Equal(new ImageLimits(0.99, 1.0, 1100), GoldenImages.LimitsOf(ImageSystem.Windows, "page 1 of pictures")); // 1, 0.006, 715
        Assert.Equal(new ImageLimits(0.99, 1.0, 1800), GoldenImages.LimitsOf(ImageSystem.MacOS, "page 1 of pictures")); // 1, 0.010, 1198
        Assert.Equal(new ImageLimits(0.99, 1.0, 1000), GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "backdrop")); // 1, 0.012, 658
        Assert.Equal(new ImageLimits(0.99, 1.0, 550), GoldenImages.LimitsOf(ImageSystem.MacOS, "colours")); // 1, 0.017, 341
        Assert.Equal(GoldenImages.Strict, GoldenImages.LimitsOf(ImageSystem.Windows, "small-code")); // measured to differ in nothing
        Assert.Equal(GoldenImages.Strict, GoldenImages.LimitsOf(ImageSystem.LinuxArm64, "colours")); // measured to differ in nothing
    }

    [Fact]
    public void No_limit_of_any_kind_of_system_is_stricter_than_that_of_Linux_x64()
    {
        var strict = GoldenImages.Strict;

        foreach (var system in Enum.GetValues<ImageSystem>())
        {
            foreach (var part in GoldenImages.AllParts)
            {
                var limits = GoldenImages.LimitsOf(system, part)!.Value;
                Assert.True(limits.MinInkRatio <= strict.MinInkRatio, $"{GoldenImages.NameOf(system)}: {part}: ink ratio");
                Assert.True(limits.MaxMeanAbs >= strict.MaxMeanAbs, $"{GoldenImages.NameOf(system)}: {part}: mean difference");
                Assert.True(limits.MaxDifference >= strict.MaxDifference, $"{GoldenImages.NameOf(system)}: {part}: total difference");
            }
        }
    }

    [Fact]
    public void The_limits_see_the_loss_of_a_mark_of_a_letter_on_Linux_and_do_not_on_Windows_and_macOS()
    {
        // What the comment of the test of the golden images says. A lost mark of a letter makes a total difference of 315 (the dot of the Arabic
        // letter beh, the smallest; 334 for the dot of noon) to 645 in the text of 12 pt (see the test of the limit of Linux x64 in ImageOutputTests,
        // which holds that none makes less than SmallestMarkLoss), and 1,725 for the dot of the i of the title (bold, 17 pt, navy, in the sample
        // page): measured on Linux x64. A limit under the mark sees its loss.
        const long SmallestMark = GoldenImages.SmallestMarkLoss;
        const long DotOfTheTitle = 1725;
        var text = new[] { "title", "english", "turkish", "arabic", "chinese", "mixed", "rtl", "ellipsis", "page-two" };
        static long LimitOf(ImageSystem system, string part) => GoldenImages.LimitsOf(system, part)!.Value.MaxDifference;

        // Linux x64: every part of text. Linux arm64: the same, the title having the limit of 500, which the dot of its i is over.
        foreach (var part in text)
        {
            Assert.True(LimitOf(ImageSystem.LinuxX64, part) < SmallestMark, $"linux-x64: {part}");
            Assert.True(LimitOf(ImageSystem.LinuxArm64, part) < (part == "title" ? DotOfTheTitle : SmallestMark), $"linux-arm64: {part}");
        }

        // Windows and macOS: no part of text has a limit that the loss of the largest of the marks reaches.
        foreach (var system in new[] { ImageSystem.Windows, ImageSystem.MacOS })
        {
            foreach (var part in text)
            {
                Assert.True(LimitOf(system, part) > DotOfTheTitle, $"{GoldenImages.NameOf(system)}: {part}");
            }
        }
    }

    [Fact]
    public void A_box_or_a_line_that_is_missing_is_beyond_the_limits_of_every_other_kind_of_system()
    {
        // The limits of Windows and macOS do not see one lost mark, but they have to see a gross fault: a part of the golden page that is blank in
        // the image (a box of text, the line or the rectangle gone), and the lower half of a box of several lines. Each is measured as the golden
        // test measures it. A box that is all blank has no ink at all, so any limit of the ink ratio above 0 sees it: the lower half of a box of
        // several lines is what tests the limits of a box of text (the words of a box of one line are in the next test). The box of Chinese is
        // one word, and the line and the rectangle are one mark each, so for these three the right half, the right quarter and the right eighth of
        // the ink of each are painted white in turn (the line and the rectangle also the right thirty-second): a part that is gone and not all of it,
        // which a limit that is loose by the loss of an eighth of the ink of a box of Chinese, or of a thirty-second of a mark, does not see.
        using var fonts = TestFonts.Collection();
        var (_, regions) = SampleDocument.BuildWithRegions(fonts);
        var several = new[] { "mixed", "ellipsis", "page-two" };
        var oneMark = new[] { "chinese", "rule", "rectangle" };
        var names = new[] { "page-sample-1.png", "page-sample-2.png" };

        foreach (var region in regions)
        {
            var golden = File.ReadAllBytes(Golden.OutputPath(names[region.Page]));
            var (x, y, width, height) = region.Pixels(96);
            var faults = new List<(string Fault, byte[] Image)> { ("missing", Blanked(golden, x, y, width, height)) };
            if (several.Contains(region.Name))
            {
                faults.Add(("lower half missing", Blanked(golden, x, y + (height / 2), width, height - (height / 2))));
            }

            if (oneMark.Contains(region.Name))
            {
                var ink = InkExtent(golden, x, y, width, height);
                var parts = new List<(string Fault, int Kept, int Of)>
                {
                    ("right half of the ink missing", 1, 2),
                    ("right quarter of the ink missing", 3, 4),
                    ("right eighth of the ink missing", 7, 8),
                };
                if (region.Name != "chinese")
                {
                    // A mark of one piece loses nothing else than that piece, and its limits are as strict as those of Linux (ink ratio of 0.99).
                    parts.Add(("right thirty-second of the ink missing", 31, 32));
                }

                foreach (var (fault, kept, of) in parts)
                {
                    var from = ink.X + (ink.Width * kept / of);
                    faults.Add((fault, Blanked(golden, from, y, x + width - from, height)));
                }
            }

            foreach (var (fault, image) in faults)
            {
                var measurement = GoldenImages.Measure(region.Name, image, golden, x, y, width, height);
                foreach (var system in OtherSystems)
                {
                    var failures = GoldenImages.FailuresOf(new JudgedPart(measurement, GoldenImages.LimitsOf(system, region.Name)));
                    Assert.True(failures.Count > 0, $"{GoldenImages.NameOf(system)}: {region.Name}: {fault} is within the limits ({measurement})");
                }
            }
        }
    }

    [Fact]
    public void A_word_of_a_box_of_text_that_is_missing_is_beyond_the_limits_of_every_other_kind_of_system()
    {
        // A word is a group of ink that blank columns of 4 pixels or more set apart from the next in its line (a space of 12 pt text at 96 dpi
        // is about 4 pixels, a gap between two letters at most 3). Each word of each box of text but that of the second page is painted white
        // in the golden image in its turn, and what it measures has to be beyond the limits of Linux arm64, Windows and macOS: so a limit of
        // the total difference that is set above what a word makes (a word of one line has no other half to lose) is seen here. One of these
        // is the dot of an Arabic letter, the smallest of the marks.
        using var fonts = TestFonts.Collection();
        var (_, regions) = SampleDocument.BuildWithRegions(fonts);
        var golden = File.ReadAllBytes(Golden.OutputPath("page-sample-1.png"));
        var boxes = new[] { "title", "english", "turkish", "arabic", "chinese", "mixed", "rtl", "ellipsis" };

        foreach (var name in boxes)
        {
            var region = regions.Single(each => each.Name == name);
            var (x, y, width, height) = region.Pixels(96);
            var words = WordsOf(golden, x, y, width, height);
            Assert.NotEmpty(words);
            foreach (var word in words)
            {
                var image = Blanked(golden, word.X, word.Y, word.Width, word.Height);
                var measurement = GoldenImages.Measure(name, image, golden, x, y, width, height);
                foreach (var system in OtherSystems)
                {
                    var failures = GoldenImages.FailuresOf(new JudgedPart(measurement, GoldenImages.LimitsOf(system, name)));
                    Assert.True(failures.Count > 0, $"{GoldenImages.NameOf(system)}: {name}: the word at {word} is missing and is within the limits ({measurement})");
                }
            }
        }
    }

    [Fact]
    public void The_words_of_the_boxes_of_text_are_those_of_their_texts()
    {
        // Without this the test of the words could run over nothing: the words that are found are as many as the words that the text has (a box that
        // has its text cut, or that is of one script of no spaces, is told by its own count).
        using var fonts = TestFonts.Collection();
        var (_, regions) = SampleDocument.BuildWithRegions(fonts);
        var golden = File.ReadAllBytes(Golden.OutputPath("page-sample-1.png"));
        var texts = new Dictionary<string, string>
        {
            ["title"] = SampleDocument.Title,
            ["english"] = SampleDocument.English,
            ["turkish"] = TestText.Turkish,
            ["arabic"] = TestText.ArabicNoLigature,
            ["mixed"] = TestText.MixedParagraph,
            ["rtl"] = TestText.RtlParagraph,
        };

        foreach (var (name, text) in texts)
        {
            var (x, y, width, height) = regions.Single(each => each.Name == name).Pixels(96);
            Assert.Equal(text.Split(' ').Length, WordsOf(golden, x, y, width, height).Count);
        }

        var (cx, cy, cw, ch) = regions.Single(each => each.Name == "chinese").Pixels(96);
        Assert.NotEmpty(WordsOf(golden, cx, cy, cw, ch));
    }

    // The words of a part of a golden image: the rectangles of the groups of ink in each line of it (the rows that have ink, set apart from the
    // next line by a blank row), each group set apart from the next by blank columns of 4 or more.
    private static List<(int X, int Y, int Width, int Height)> WordsOf(byte[] png, int x, int y, int width, int height)
    {
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        var right = Math.Min(bitmap.Width, x + width);
        var bottom = Math.Min(bitmap.Height, y + height);
        bool IsInk(int column, int row)
        {
            var colour = bitmap.GetPixel(column, row);
            return (colour.Red + colour.Green + colour.Blue) / 3 < 250;
        }

        bool RowHasInk(int row) => Enumerable.Range(x, right - x).Any(column => IsInk(column, row));
        var words = new List<(int, int, int, int)>();
        var rowAt = y;
        while (rowAt < bottom)
        {
            if (!RowHasInk(rowAt))
            {
                rowAt++;
                continue;
            }

            var lineFrom = rowAt;
            while (rowAt < bottom && RowHasInk(rowAt))
            {
                rowAt++;
            }

            var lineTo = rowAt; // exclusive
            bool ColumnHasInk(int column) => Enumerable.Range(lineFrom, lineTo - lineFrom).Any(row => IsInk(column, row));
            int? start = null;
            var blank = 0;
            for (var column = x; column <= right; column++)
            {
                var ink = column < right && ColumnHasInk(column);
                if (ink)
                {
                    start ??= column;
                    blank = 0;
                }
                else if (start is not null)
                {
                    blank++;
                    if (blank >= 4 || column == right)
                    {
                        var end = column - blank + 1; // exclusive: the column after the last that has ink
                        words.Add((start.Value, lineFrom, end - start.Value, lineTo - lineFrom));
                        start = null;
                        blank = 0;
                    }
                }
            }
        }

        return words;
    }

    // The rectangle that the ink of a part of a golden image is in (what WordsOf counts as ink: a pixel that is not nearly white).
    private static (int X, int Y, int Width, int Height) InkExtent(byte[] png, int x, int y, int width, int height)
    {
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        var right = Math.Min(bitmap.Width, x + width);
        var bottom = Math.Min(bitmap.Height, y + height);
        int left = right, top = bottom, last = x - 1, lowest = y - 1;
        for (var row = y; row < bottom; row++)
        {
            for (var column = x; column < right; column++)
            {
                var colour = bitmap.GetPixel(column, row);
                if ((colour.Red + colour.Green + colour.Blue) / 3 < 250)
                {
                    left = Math.Min(left, column);
                    top = Math.Min(top, row);
                    last = Math.Max(last, column);
                    lowest = Math.Max(lowest, row);
                }
            }
        }

        Assert.True(last >= left, "the part has no ink");
        return (left, top, last - left + 1, lowest - top + 1);
    }

    // The golden image with a rectangle of it painted white.
    private static byte[] Blanked(byte[] png, int x, int y, int width, int height)
    {
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("The PNG could not be decoded.");
        using (var canvas = new SKCanvas(bitmap))
        {
            using var white = new SKPaint { Color = SKColors.White };
            canvas.DrawRect(SKRect.Create(x, y, width, height), white);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // ---- measuring a part ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_part_is_measured_with_the_numbers_of_the_ink_comparison()
    {
        // Ink is a grey value below 250. The image has (2,2) at 40 and (7,7) at 0; the golden image has (2,2) at 0 and (5,5) at 100. Two pixels of ink in each;
        // three that are ink in either: |40 - 0| + |255 - 100| + |0 - 255| = 450, which is 150 on average.
        var image = Png(10, 10, (2, 2, 40), (7, 7, 0));
        var golden = Png(10, 10, (2, 2, 0), (5, 5, 100));

        var part = GoldenImages.Measure("part", image, golden, 0, 0, 10, 10);

        Assert.Equal(new ImageMeasurement("part", 2, 1.0, 150.0, 450), part);

        // Only the pixels of the rectangle count: the first of the three is not in it, and the golden image has one pixel of ink there.
        var corner = GoldenImages.Measure("corner", image, golden, 4, 4, 6, 6);
        Assert.Equal(new ImageMeasurement("corner", 1, 1.0, 205.0, 410), corner);

        // The golden image has nothing where nothing is: the measurement says so, and judges it as a failure of its own (below).
        Assert.Equal(0, GoldenImages.Measure("empty", image, golden, 8, 0, 2, 2).GoldenInk);
    }

    [Fact]
    public void A_whole_page_is_measured_as_one_part_that_is_all_of_it()
    {
        var image = Png(10, 10, (2, 2, 40), (7, 7, 0));
        var golden = Png(10, 10, (2, 2, 0), (5, 5, 100));

        var page = GoldenImages.MeasurePage("page 1", image, golden);

        Assert.Equal(new ImageMeasurement("page 1", 2, 1.0, 150.0, 450), page);
        Assert.Equal(GoldenImages.Measure("page 1", image, golden, 0, 0, 10, 10), page);
    }

    // ---- judging a part -------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_part_within_every_limit_has_no_failure_and_the_limits_themselves_are_within()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Empty(GoldenImages.FailuresOf(Judged("inside", 0.9999, 0.2, 20, limits)));
        Assert.Empty(GoldenImages.FailuresOf(Judged("on the limits", 0.995, 1.0, 100, limits)));
    }

    [Fact]
    public void Each_limit_that_a_part_is_beyond_is_named_with_its_value_and_its_limit()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        OrdinalAssert.Equal(["ink ratio 0.99, at least 0.995 is needed"], GoldenImages.FailuresOf(Judged("ink", 0.99, 0.2, 20, limits)));
        OrdinalAssert.Equal(["mean abs 30.5, at most 1 is allowed"], GoldenImages.FailuresOf(Judged("mean", 0.999, 30.5, 20, limits)));
        OrdinalAssert.Equal(["total difference 351, at most 100 is allowed"], GoldenImages.FailuresOf(Judged("difference", 0.999, 0.2, 351, limits)));
        OrdinalAssert.Equal(["the golden image has nothing in it"], GoldenImages.FailuresOf(new JudgedPart(Measured("nothing", 1.0, 0.0, 0, goldenInk: 0), limits)));

        // All that it is beyond, not the first only, in a fixed order.
        OrdinalAssert.Equal(
            ["ink ratio 0.5, at least 0.995 is needed", "mean abs 30.5, at most 1 is allowed", "total difference 351, at most 100 is allowed"],
            GoldenImages.FailuresOf(Judged("all", 0.5, 30.5, 351, limits)));
    }

    [Fact]
    public void A_number_that_is_not_a_number_is_beyond_the_limits()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Equal(2, GoldenImages.FailuresOf(Judged("nan", double.NaN, double.NaN, 0, limits)).Count);
    }

    [Fact]
    public void A_part_that_has_no_limits_on_the_system_fails_and_says_so()
    {
        // A part that the table has no row for is not let through: what it gives is in the log, for the row to be made from.
        var part = Judged("a new box", 1.0, 0.0, 0, limits: null);

        OrdinalAssert.Equal(["no limits are set for it (add a row to the table of GoldenImages; the log has what it gives)"], GoldenImages.FailuresOf(part));
        Assert.Equal(
            "1 of 1 parts differ from the golden images by more than the limits of macos:\n" +
            "  a new box: no limits are set for it (add a row to the table of GoldenImages; the log has what it gives)",
            GoldenImages.FailureMessage(ImageSystem.MacOS, [part]));
    }

    [Fact]
    public void The_message_names_every_part_that_is_beyond_its_limits_and_none_that_is_not()
    {
        var strict = new ImageLimits(0.995, 1.0, 100);
        var wide = new ImageLimits(0.93, 25.0, 60000);
        var parts = new[]
        {
            Judged("title", 0.999, 0.4, 351, strict),
            Judged("rule", 1.0, 0.0, 0, strict),
            Judged("chinese", 0.9, 30.2, 80, wide),
            Judged("page 1", 0.999, 0.1, 400, wide),
        };

        var message = GoldenImages.FailureMessage(ImageSystem.LinuxArm64, parts);

        Assert.Equal(
            "2 of 4 parts differ from the golden images by more than the limits of linux-arm64:\n" +
            "  title: total difference 351, at most 100 is allowed\n" +
            "  chinese: ink ratio 0.9, at least 0.93 is needed; mean abs 30.2, at most 25 is allowed",
            message);
        Assert.Null(GoldenImages.FailureMessage(ImageSystem.LinuxArm64, [parts[1], parts[3]]));
        Assert.Null(GoldenImages.FailureMessage(ImageSystem.LinuxArm64, []));
    }

    // ---- the log ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_line_of_the_log_has_the_values_the_limits_that_were_in_force_and_whether_they_were_kept()
    {
        var strict = new ImageLimits(0.995, 1.0, 100);

        Assert.Equal(
            "linux-arm64\ttitle\t0.99714\t0.457\t351\t0.995\t1\t100\tFAIL\t.NET 10.0.0\n",
            GoldenImages.LogLine(ImageSystem.LinuxArm64, Judged("title", 0.99714159, 0.4567891, 351, strict), ".NET 10.0.0"));
        Assert.Equal(
            "linux-x64\trule\t1.00000\t0.000\t0\t0.995\t1\t100\tok\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.LinuxX64, Judged("rule", 1.0, 0.0, 0, strict), ".NET 8.0.34"));
        Assert.Equal(
            "windows\tchinese\t0.93500\t30.209\t812\t0.9316\t38\t55750\tok\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.Windows, Judged("chinese", 0.935, 30.208943, 812, new ImageLimits(0.9316, 38.0, 55750)), ".NET 8.0.34"));
        Assert.Equal(
            "macos\tpage 1\t0.99900\t0.100\t94301\t0.9895\t1\t94300\tFAIL\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.MacOS, Judged("page 1", 0.999, 0.1, 94301, new ImageLimits(0.9895, 1.0, 94300)), ".NET 8.0.34"));

        // A part that has no limits: they are not in the line, and it did not pass.
        Assert.Equal(
            "linux-x64\ta new box\t1.00000\t0.000\t0\t-\t-\t-\tFAIL\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.LinuxX64, Judged("a new box", 1.0, 0.0, 0, limits: null), ".NET 8.0.34"));
    }

    [Fact]
    public void The_log_is_in_the_invariant_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal(
                "macos\tarabic\t0.99714\t0.457\t351\t0.9882\t5.5\t3750\tok\t.NET 8.0.34\n",
                GoldenImages.LogLine(ImageSystem.MacOS, Judged("arabic", 0.99714159, 0.4567891, 351, new ImageLimits(0.9882, 5.5, 3750)), ".NET 8.0.34"));
            OrdinalAssert.Equal(
                ["ink ratio 0.5, at least 0.995 is needed"],
                GoldenImages.FailuresOf(Judged("x", 0.5, 0.5, 0, new ImageLimits(0.995, 1.0, 100))));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_lines_are_appended_to_the_file_one_for_each_part_and_none_is_made_without_a_path()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-image-diff-{Guid.NewGuid():N}.log");
        var strict = new ImageLimits(0.995, 1.0, 100);
        var parts = new[] { Judged("title", 0.999, 0.4, 351, strict), Judged("page 1", 0.999, 0.1, 400, strict) };
        try
        {
            GoldenImages.Append(null, ImageSystem.LinuxX64, parts, "runtime");
            GoldenImages.Append(string.Empty, ImageSystem.LinuxX64, parts, "runtime");
            Assert.False(File.Exists(path));

            GoldenImages.Append(path, ImageSystem.LinuxX64, parts, ".NET 8");
            GoldenImages.Append(path, ImageSystem.LinuxArm64, parts.Take(1).ToArray(), ".NET 10"); // a second test run adds to the file

            OrdinalAssert.Equal(
                [
                    "linux-x64\ttitle\t0.99900\t0.400\t351\t0.995\t1\t100\tFAIL\t.NET 8",
                    "linux-x64\tpage 1\t0.99900\t0.100\t400\t0.995\t1\t100\tFAIL\t.NET 8",
                    "linux-arm64\ttitle\t0.99900\t0.400\t351\t0.995\t1\t100\tFAIL\t.NET 10",
                ],
                File.ReadAllLines(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_variable_names_the_file_that_the_test_writes_to_and_a_part_that_fails_is_written_before_it_is_reported()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-image-diff-{Guid.NewGuid():N}.log");
        var before = Environment.GetEnvironmentVariable(GoldenImages.LogVariable);
        var measurements = new[] { Measured("title", 0.999, 0.4, 351), Measured("rule", 1.0, 0.0, 0) };
        try
        {
            Assert.Equal("HATTAT_IMAGE_DIFF_LOG", GoldenImages.LogVariable);

            // Not set: the failure is given, and nothing is written.
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, null);
            Assert.NotNull(GoldenImages.Judge(ImageSystem.LinuxX64, measurements));
            Assert.False(File.Exists(path));

            // Set: the failure is given all the same (the limits are those of the table), and every part is in the file, the one that failed and the one that did not.
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, path);
            var failure = GoldenImages.Judge(ImageSystem.LinuxX64, measurements);
            Assert.Contains("title: total difference 351, at most 100 is allowed", failure, StringComparison.Ordinal);

            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("linux-x64\ttitle\t0.99900\t0.400\t351\t0.995\t1\t100\tFAIL\t", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("linux-x64\trule\t1.00000\t0.000\t0\t0.995\t1\t100\tok\t", lines[1], StringComparison.Ordinal);
            Assert.EndsWith(RuntimeInformation.FrameworkDescription, lines[0], StringComparison.Ordinal); // the runtime is in each line: the tests of both target frameworks write to the one file

            // Nothing beyond its limits: no failure, and the lines are written too. The limits of a part are those of its kind of system: what is a failure on
            // Linux x64 (351) is not on Windows, whose limits for the title are wide.
            Assert.Null(GoldenImages.Judge(ImageSystem.LinuxX64, [measurements[1]]));
            Assert.Equal(3, File.ReadAllLines(path).Length);
            Assert.Null(GoldenImages.Judge(ImageSystem.Windows, [measurements[0]]));
            Assert.StartsWith("windows\ttitle\t0.99900\t0.400\t351\t0.9687\t7\t18550\tok\t", File.ReadAllLines(path)[3], StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, before);
            File.Delete(path);
        }
    }

    [Fact]
    public void A_part_that_the_table_has_no_row_for_fails_the_judgement_and_is_in_the_log_without_limits()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-image-diff-{Guid.NewGuid():N}.log");
        var before = Environment.GetEnvironmentVariable(GoldenImages.LogVariable);
        try
        {
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, path);

            var failure = GoldenImages.Judge(ImageSystem.Windows, [Measured("a new box", 0.97, 5.0, 4000)]);

            Assert.Contains("a new box: no limits are set for it", failure, StringComparison.Ordinal);
            Assert.StartsWith("windows\ta new box\t0.97000\t5.000\t4000\t-\t-\t-\tFAIL\t", Assert.Single(File.ReadAllLines(path)), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, before);
            File.Delete(path);
        }
    }
}

/// <summary>
/// The collection of the tests that set the variable of the log of the golden images: xUnit runs it after the parallel ones have finished and with no other
/// test beside it, so that the variable is never changed while the test of the golden images is reading it.
/// </summary>
[CollectionDefinition(GoldenImagesCollection.Name, DisableParallelization = true)]
public sealed class GoldenImagesCollection
{
    /// <summary>The name of the collection.</summary>
    public const string Name = "Golden images log";
}
