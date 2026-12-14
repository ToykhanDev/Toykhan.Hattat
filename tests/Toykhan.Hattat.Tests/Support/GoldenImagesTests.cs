using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The kinds of system that the golden images are judged on, the limits of each, how a part is measured and judged, what is said when some are beyond
/// their limits, and the log that each system writes of what it gives (decision K26), so that the test of the golden images can be trusted to look at
/// every part on every system.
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
    public void Every_kind_of_system_has_a_name_of_its_own_and_limits()
    {
        var kinds = Enum.GetValues<ImageSystem>();

        Assert.Equal(["linux-x64", "linux-arm64", "windows", "macos"], kinds.Select(GoldenImages.NameOf));
        Assert.Equal(kinds.Length, kinds.Select(GoldenImages.NameOf).Distinct().Count());
        foreach (var kind in kinds)
        {
            var limits = GoldenImages.LimitsOf(kind);
            Assert.InRange(limits.MinInkRatio, 0.5, 1.0);
            Assert.InRange(limits.MaxMeanAbs, 0.0, 255.0);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => GoldenImages.NameOf((ImageSystem)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => GoldenImages.LimitsOf((ImageSystem)99));
    }

    [Fact]
    public void The_limits_of_each_kind_of_system_are_those_of_the_table()
    {
        // Linux x64 is where the golden images are made: its limits are what they were before the kinds of system were told apart (the ink ratio of 0.995,
        // the mean difference of 1, and the total difference of 100 that sees one lost mark of a letter).
        Assert.Equal(new ImageLimits(0.995, 1.0, 100), GoldenImages.LimitsOf(ImageSystem.LinuxX64));
        Assert.Equal(100, GoldenImages.StrictMaxDifference);

        // The others are provisional until the values of the first run on each are in (the total difference of Linux arm64 is not judged for now).
        Assert.Equal(new ImageLimits(0.995, 1.0, null), GoldenImages.LimitsOf(ImageSystem.LinuxArm64));
        Assert.Equal(new ImageLimits(0.93, 25.0, null), GoldenImages.LimitsOf(ImageSystem.Windows));
        Assert.Equal(new ImageLimits(0.93, 25.0, null), GoldenImages.LimitsOf(ImageSystem.MacOS));
    }

    [Fact]
    public void No_kind_of_system_is_judged_more_strictly_than_Linux_x64()
    {
        var strict = GoldenImages.LimitsOf(ImageSystem.LinuxX64);

        foreach (var kind in Enum.GetValues<ImageSystem>())
        {
            var limits = GoldenImages.LimitsOf(kind);
            Assert.True(limits.MinInkRatio <= strict.MinInkRatio, $"{GoldenImages.NameOf(kind)}: ink ratio");
            Assert.True(limits.MaxMeanAbs >= strict.MaxMeanAbs, $"{GoldenImages.NameOf(kind)}: mean difference");
            Assert.True(limits.MaxDifference is null || limits.MaxDifference >= strict.MaxDifference, $"{GoldenImages.NameOf(kind)}: total difference");
        }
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

        Assert.Equal(new ImageMeasurement("part", false, 2, 1.0, 150.0, 450), part);

        // Only the pixels of the rectangle count: the first of the three is not in it, and the golden image has one pixel of ink there.
        var corner = GoldenImages.Measure("corner", image, golden, 4, 4, 6, 6);
        Assert.Equal(new ImageMeasurement("corner", false, 1, 1.0, 205.0, 410), corner);

        // The golden image has nothing where nothing is: the measurement says so, and judges it as a failure of its own (below).
        Assert.Equal(0, GoldenImages.Measure("empty", image, golden, 8, 0, 2, 2).GoldenInk);
    }

    [Fact]
    public void A_whole_page_is_measured_as_one_part_that_is_all_of_it()
    {
        var image = Png(10, 10, (2, 2, 40), (7, 7, 0));
        var golden = Png(10, 10, (2, 2, 0), (5, 5, 100));

        var page = GoldenImages.MeasurePage("page 1", image, golden);

        Assert.Equal(new ImageMeasurement("page 1", true, 2, 1.0, 150.0, 450), page);
        Assert.Equal(GoldenImages.Measure("page 1", image, golden, 0, 0, 10, 10) with { IsPage = true }, page);
    }

    // ---- judging a part -------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_part_within_every_limit_has_no_failure_and_the_limits_themselves_are_within()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Empty(GoldenImages.FailuresOf(limits, new ImageMeasurement("inside", false, 900, 0.9999, 0.2, 20)));
        Assert.Empty(GoldenImages.FailuresOf(limits, new ImageMeasurement("on the limits", false, 900, 0.995, 1.0, 100)));
    }

    [Fact]
    public void Each_limit_that_a_part_is_beyond_is_named_with_its_value_and_its_limit()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Equal(
            ["ink ratio 0.99, at least 0.995 is needed"],
            GoldenImages.FailuresOf(limits, new ImageMeasurement("ink", false, 900, 0.99, 0.2, 20)));
        Assert.Equal(
            ["mean abs 30.5, at most 1 is allowed"],
            GoldenImages.FailuresOf(limits, new ImageMeasurement("mean", false, 900, 0.999, 30.5, 20)));
        Assert.Equal(
            ["total difference 351, at most 100 is allowed"],
            GoldenImages.FailuresOf(limits, new ImageMeasurement("difference", false, 900, 0.999, 0.2, 351)));
        Assert.Equal(
            ["the golden image has nothing in it"],
            GoldenImages.FailuresOf(limits, new ImageMeasurement("nothing", false, 0, 1.0, 0.0, 0)));

        // All that it is beyond, not the first only, in a fixed order.
        Assert.Equal(
            ["ink ratio 0.5, at least 0.995 is needed", "mean abs 30.5, at most 1 is allowed", "total difference 351, at most 100 is allowed"],
            GoldenImages.FailuresOf(limits, new ImageMeasurement("all", false, 900, 0.5, 30.5, 351)));
    }

    [Fact]
    public void A_number_that_is_not_a_number_is_beyond_the_limits()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Equal(2, GoldenImages.FailuresOf(limits, new ImageMeasurement("nan", false, 900, double.NaN, double.NaN, 0)).Count);
    }

    [Fact]
    public void A_limit_that_is_not_set_is_not_judged_and_a_whole_page_has_no_limit_on_the_total_difference()
    {
        var withoutDifference = new ImageLimits(0.995, 1.0, null);
        var strict = new ImageLimits(0.995, 1.0, 100);

        Assert.Empty(GoldenImages.FailuresOf(withoutDifference, new ImageMeasurement("title", false, 900, 0.999, 0.2, 351)));
        Assert.Empty(GoldenImages.FailuresOf(strict, new ImageMeasurement("page 1", true, 900, 0.999, 0.2, 351)));
        Assert.Single(GoldenImages.FailuresOf(strict, new ImageMeasurement("title", false, 900, 0.999, 0.2, 351)));
    }

    [Fact]
    public void The_message_names_every_part_that_is_beyond_its_limits_and_none_that_is_not()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);
        var measurements = new[]
        {
            new ImageMeasurement("title", false, 900, 0.999, 0.4, 351),
            new ImageMeasurement("rule", false, 300, 1.0, 0.0, 0),
            new ImageMeasurement("chinese", false, 900, 0.97, 30.2, 80),
            new ImageMeasurement("page 1", true, 9000, 0.999, 0.1, 400),
        };

        var message = GoldenImages.FailureMessage(ImageSystem.LinuxArm64, limits, measurements);

        Assert.Equal(
            "2 of 4 parts differ from the golden images by more than the limits of linux-arm64:\n" +
            "  title: total difference 351, at most 100 is allowed\n" +
            "  chinese: ink ratio 0.97, at least 0.995 is needed; mean abs 30.2, at most 1 is allowed",
            message);
        Assert.Null(GoldenImages.FailureMessage(ImageSystem.LinuxArm64, limits, [measurements[1], measurements[3]]));
        Assert.Null(GoldenImages.FailureMessage(ImageSystem.LinuxArm64, limits, []));
    }

    // ---- the log ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_line_of_the_log_has_the_values_the_limits_that_were_in_force_and_whether_they_were_kept()
    {
        var limits = new ImageLimits(0.995, 1.0, 100);

        Assert.Equal(
            "linux-arm64\ttitle\t0.99714\t0.457\t351\t0.995\t1\t100\tFAIL\t.NET 10.0.0\n",
            GoldenImages.LogLine(ImageSystem.LinuxArm64, limits, new ImageMeasurement("title", false, 900, 0.99714159, 0.4567891, 351), ".NET 10.0.0"));
        Assert.Equal(
            "linux-x64\trule\t1.00000\t0.000\t0\t0.995\t1\t100\tok\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.LinuxX64, limits, new ImageMeasurement("rule", false, 300, 1.0, 0.0, 0), ".NET 8.0.34"));
        Assert.Equal(
            "windows\tchinese\t0.93500\t30.209\t812\t0.93\t25\t-\tFAIL\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.Windows, new ImageLimits(0.93, 25.0, null), new ImageMeasurement("chinese", false, 900, 0.935, 30.208943, 812), ".NET 8.0.34"));

        // A whole page has no limit on the total difference, whatever the limits say.
        Assert.Equal(
            "linux-x64\tpage 2\t0.99900\t0.100\t400\t0.995\t1\t-\tok\t.NET 8.0.34\n",
            GoldenImages.LogLine(ImageSystem.LinuxX64, limits, new ImageMeasurement("page 2", true, 9000, 0.999, 0.1, 400), ".NET 8.0.34"));
    }

    [Fact]
    public void The_log_is_in_the_invariant_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            Assert.Equal(
                "macos\tarabic\t0.99714\t0.457\t351\t0.93\t25\t-\tok\t.NET 8.0.34\n",
                GoldenImages.LogLine(ImageSystem.MacOS, new ImageLimits(0.93, 25.0, null), new ImageMeasurement("arabic", false, 900, 0.99714159, 0.4567891, 351), ".NET 8.0.34"));
            Assert.Equal(
                ["ink ratio 0.5, at least 0.995 is needed"],
                GoldenImages.FailuresOf(new ImageLimits(0.995, 1.0, null), new ImageMeasurement("x", false, 900, 0.5, 0.5, 0)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_lines_are_appended_to_the_file_one_for_each_measurement_and_none_is_made_without_a_path()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hattat-image-diff-{Guid.NewGuid():N}.log");
        var limits = new ImageLimits(0.995, 1.0, 100);
        var measurements = new[]
        {
            new ImageMeasurement("title", false, 900, 0.999, 0.4, 351),
            new ImageMeasurement("page 1", true, 9000, 0.999, 0.1, 400),
        };
        try
        {
            GoldenImages.Append(null, ImageSystem.LinuxX64, limits, measurements, "runtime");
            GoldenImages.Append(string.Empty, ImageSystem.LinuxX64, limits, measurements, "runtime");
            Assert.False(File.Exists(path));

            GoldenImages.Append(path, ImageSystem.LinuxX64, limits, measurements, ".NET 8");
            GoldenImages.Append(path, ImageSystem.LinuxArm64, limits, measurements.Take(1).ToArray(), ".NET 10"); // a second test run adds to the file

            Assert.Equal(
                [
                    "linux-x64\ttitle\t0.99900\t0.400\t351\t0.995\t1\t100\tFAIL\t.NET 8",
                    "linux-x64\tpage 1\t0.99900\t0.100\t400\t0.995\t1\t-\tok\t.NET 8",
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
        var limits = new ImageLimits(0.995, 1.0, 100);
        var measurements = new[]
        {
            new ImageMeasurement("title", false, 900, 0.999, 0.4, 351),
            new ImageMeasurement("rule", false, 300, 1.0, 0.0, 0),
        };
        try
        {
            Assert.Equal("HATTAT_IMAGE_DIFF_LOG", GoldenImages.LogVariable);

            // Not set: the failure is given, and nothing is written.
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, null);
            Assert.NotNull(GoldenImages.Judge(ImageSystem.LinuxX64, limits, measurements));
            Assert.False(File.Exists(path));

            // Set: the failure is given all the same, and every part is in the file, the one that failed and the one that did not.
            Environment.SetEnvironmentVariable(GoldenImages.LogVariable, path);
            var failure = GoldenImages.Judge(ImageSystem.LinuxX64, limits, measurements);
            Assert.Contains("title: total difference 351, at most 100 is allowed", failure);

            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("linux-x64\ttitle\t0.99900\t0.400\t351\t0.995\t1\t100\tFAIL\t", lines[0]);
            Assert.StartsWith("linux-x64\trule\t1.00000\t0.000\t0\t0.995\t1\t100\tok\t", lines[1]);
            Assert.EndsWith(RuntimeInformation.FrameworkDescription, lines[0]); // the runtime is in each line: the tests of both target frameworks write to the one file

            // Nothing beyond its limits: no failure, and the lines are written too.
            Assert.Null(GoldenImages.Judge(ImageSystem.LinuxX64, limits, [measurements[1]]));
            Assert.Equal(3, File.ReadAllLines(path).Length);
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
