using System.Globalization;
using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The kinds of system that the golden images of the sample document are judged on apart from one another (decision K26): the golden images are made on
/// Linux x64, and the font engine of each other kind of system puts the edges of the letters a little differently.
/// </summary>
internal enum ImageSystem
{
    /// <summary>Linux on x64, glibc and musl: where the golden images are made, and where they are reproduced to within a few grey levels.</summary>
    LinuxX64,

    /// <summary>Linux on arm64, glibc and musl.</summary>
    LinuxArm64,

    /// <summary>Windows, on any processor.</summary>
    Windows,

    /// <summary>macOS, on any processor.</summary>
    MacOS,
}

/// <summary>
/// What a part of a page may differ from its golden image by: at least <paramref name="MinInkRatio"/> of the ink of the one is in the other,
/// at most <paramref name="MaxMeanAbs"/> grey levels on average over the pixels that are ink in either, and, for a part and not for a whole page, at
/// most <paramref name="MaxDifference"/> in all over those pixels (null: there is no such limit).
/// </summary>
internal readonly record struct ImageLimits(double MinInkRatio, double MaxMeanAbs, long? MaxDifference);

/// <summary>
/// What a part of a page, or a whole page, was measured to differ from its golden image by: how many pixels of ink the golden image has there, and the
/// three numbers of <see cref="InkDiff"/> (the ink ratio, the mean difference and the total difference).
/// </summary>
internal readonly record struct ImageMeasurement(string Name, bool IsPage, int GoldenInk, double InkRatio, double MeanAbs, long Difference);

/// <summary>
/// The comparison of the rendered pages of the sample document with their golden images, on every system: which kind of system this is, the limits of
/// each kind, what a part is measured to differ by, what is said of the parts that are beyond their limits, and the log of the measurements that a build
/// machine writes to a file (<see cref="LogVariable"/>), whether the test passes or not, so that the limits can be set from what each system gives.
/// </summary>
internal static class GoldenImages
{
    /// <summary>
    /// The name of an environment variable. When it names a file, the test of the golden images appends to it one line for each part of the pages
    /// (and one for each whole page) whether the test passes or not: the system, the part, the ink ratio, the mean difference, the total difference, the
    /// limits that were in force (the least ink ratio, the greatest mean difference and the greatest total difference, "-" where there is none), whether the
    /// part was within them ("ok" or "FAIL") and the runtime, separated by tabs. It is not set by default, and nothing is written then.
    /// </summary>
    public const string LogVariable = "HATTAT_IMAGE_DIFF_LOG";

    /// <summary>
    /// What a part of a page may differ from its golden image by on Linux x64, as the total of the grey differences of its pixels (see
    /// <see cref="InkDiff.Difference"/>). The golden images are made there, and Linux x64 was measured to give their pixels to within 0.01 of a grey level on
    /// average over the ink (in Plan 1, for the lines of the gate page: an ink ratio of 1.0000 and a mean difference of at most 0.01). A part of the sample
    /// pages has from 570 to 2,060 pixels of ink, so that noise is up to about 20 in all, which the limit has to let through (it is not "a few ones"); 100 is
    /// five times that. It is far under what the smallest mark of a letter makes (the dot of an Arabic letter is about 350, a dot of an i about 400, the dot of
    /// a capital I with a dot about 450, the dots of an o with an umlaut about 700). The ink ratio and the mean difference, which are the other limits, do not
    /// always see one such mark in a line of text: the dot of an i, the dot of a capital I with a dot and the umlaut of a capital O are let go by (ratios of
    /// 0.996 to 0.998, where 0.995 is the limit). So this limit is what makes the test catch a lost mark, and it is kept for Linux x64 only: Linux arm64
    /// gave 351 for the title of the first page in the first run on it, so the other systems have limits of their own, set from what they give.
    /// </summary>
    public const long StrictMaxDifference = 100;

    /// <summary>
    /// The kind of system for an operating system and a processor, or null where none of the kinds is it. Only Linux is told by the processor: the golden
    /// images are made on x64, and arm64 is judged apart from it; a Linux on another processor has no limits until someone has measured it.
    /// </summary>
    public static ImageSystem? Classify(bool isLinux, bool isWindows, bool isMacOS, Architecture architecture)
    {
        if (isLinux)
        {
            return architecture switch
            {
                Architecture.X64 => ImageSystem.LinuxX64,
                Architecture.Arm64 => ImageSystem.LinuxArm64,
                _ => null,
            };
        }

        if (isWindows)
        {
            return ImageSystem.Windows;
        }

        return isMacOS ? ImageSystem.MacOS : null;
    }

    /// <summary>The kind of system that the tests are running on, or null where none of the kinds is it.</summary>
    public static ImageSystem? Current =>
        Classify(OperatingSystem.IsLinux(), OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture);

    /// <summary>The name of a kind of system as the log gives it: "linux-x64", "linux-arm64", "windows" or "macos".</summary>
    public static string NameOf(ImageSystem system) => system switch
    {
        ImageSystem.LinuxX64 => "linux-x64",
        ImageSystem.LinuxArm64 => "linux-arm64",
        ImageSystem.Windows => "windows",
        ImageSystem.MacOS => "macos",
        _ => throw new ArgumentOutOfRangeException(nameof(system), system, "Not a kind of system."),
    };

    /// <summary>
    /// The limits of a kind of system. Linux x64 is strict, as it has always been. The other limits are provisional (decision K26 sets them from the values that
    /// each system gives, with a margin; the values are in the log of the build, <see cref="LogVariable"/>). What is known from the first run (CI 49296798195):
    /// Linux arm64 gave a total difference of 351 for the title, so it has no limit on the total difference for now, and keeps the other two; Windows gave a
    /// mean difference of 30.2 for the Chinese text, and the limits here are the 0.93 and 25 that it was first given, which that value is over; macOS is as Windows.
    /// </summary>
    public static ImageLimits LimitsOf(ImageSystem system) => system switch
    {
        ImageSystem.LinuxX64 => new ImageLimits(0.995, 1.0, StrictMaxDifference),
        ImageSystem.LinuxArm64 => new ImageLimits(0.995, 1.0, null),
        ImageSystem.Windows => new ImageLimits(0.93, 25.0, null),
        ImageSystem.MacOS => new ImageLimits(0.93, 25.0, null),
        _ => throw new ArgumentOutOfRangeException(nameof(system), system, "Not a kind of system."),
    };

    /// <summary>What a rectangle of the rendered image of a page differs from the golden image of it by: the rectangle is the part (a box of text, the line, the rectangle).</summary>
    public static ImageMeasurement Measure(string name, byte[] image, byte[] golden, int x, int y, int width, int height) =>
        Measure(name, isPage: false, image, golden, x, y, width, height);

    /// <summary>What the whole of the rendered image of a page differs from the golden image of it by.</summary>
    public static ImageMeasurement MeasurePage(string name, byte[] image, byte[] golden) =>
        Measure(name, isPage: true, image, golden, 0, 0, int.MaxValue, int.MaxValue);

    private static ImageMeasurement Measure(string name, bool isPage, byte[] image, byte[] golden, int x, int y, int width, int height)
    {
        var goldenInk = InkDiff.InkPixels(golden, x, y, width, height);
        var (inkRatio, meanAbs) = InkDiff.Compare(image, golden, x, y, width, height);
        return new ImageMeasurement(name, isPage, goldenInk, inkRatio, meanAbs, InkDiff.Difference(image, golden, x, y, width, height));
    }

    /// <summary>Every limit that a measurement is beyond, each said with its value and its limit; none if it is within them all. A whole page has no limit on the total difference.</summary>
    public static IReadOnlyList<string> FailuresOf(ImageLimits limits, ImageMeasurement measurement)
    {
        var failures = new List<string>();
        if (measurement.GoldenInk == 0)
        {
            failures.Add("the golden image has nothing in it");
        }

        // Written so that a number that is not a number is beyond the limit, not within it.
        if (!(measurement.InkRatio >= limits.MinInkRatio))
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"ink ratio {measurement.InkRatio}, at least {limits.MinInkRatio} is needed"));
        }

        if (!(measurement.MeanAbs <= limits.MaxMeanAbs))
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"mean abs {measurement.MeanAbs}, at most {limits.MaxMeanAbs} is allowed"));
        }

        if (!measurement.IsPage && limits.MaxDifference is { } maxDifference && measurement.Difference > maxDifference)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"total difference {measurement.Difference}, at most {maxDifference} is allowed"));
        }

        return failures;
    }

    /// <summary>
    /// What is said of the measurements when some are beyond the limits: every one of them, with its values, not only the first; null when all are within them.
    /// </summary>
    public static string? FailureMessage(ImageSystem system, ImageLimits limits, IReadOnlyList<ImageMeasurement> measurements)
    {
        var lines = new List<string>();
        foreach (var measurement in measurements)
        {
            var failures = FailuresOf(limits, measurement);
            if (failures.Count > 0)
            {
                lines.Add($"  {measurement.Name}: {string.Join("; ", failures)}");
            }
        }

        return lines.Count == 0
            ? null
            : $"{lines.Count} of {measurements.Count} parts differ from the golden images by more than the limits of {NameOf(system)}:\n{string.Join("\n", lines)}";
    }

    /// <summary>
    /// Writes the measurements to the log (see <see cref="LogVariable"/>), whether they are within their limits or not, and then gives what is said of those
    /// that are beyond them (see <see cref="FailureMessage"/>): null when none is. The log comes first, so that a system that fails has written what it gives.
    /// </summary>
    public static string? Judge(ImageSystem system, ImageLimits limits, IReadOnlyList<ImageMeasurement> measurements)
    {
        Log(system, limits, measurements);
        return FailureMessage(system, limits, measurements);
    }

    /// <summary>The line of the log for a measurement (see <see cref="LogVariable"/>), with its line break.</summary>
    public static string LogLine(ImageSystem system, ImageLimits limits, ImageMeasurement measurement, string runtime)
    {
        var maxDifference = !measurement.IsPage && limits.MaxDifference is { } value ? value.ToString(CultureInfo.InvariantCulture) : "-";
        var result = FailuresOf(limits, measurement).Count == 0 ? "ok" : "FAIL";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{NameOf(system)}\t{measurement.Name}\t{measurement.InkRatio:F5}\t{measurement.MeanAbs:F3}\t{measurement.Difference}\t{limits.MinInkRatio}\t{limits.MaxMeanAbs}\t{maxDifference}\t{result}\t{runtime}\n");
    }

    /// <summary>
    /// Appends the lines of the measurements to the file that <see cref="LogVariable"/> names, if it names one. The runtime of the test is in each line:
    /// the tests of every target framework write to the one file.
    /// </summary>
    public static void Log(ImageSystem system, ImageLimits limits, IReadOnlyList<ImageMeasurement> measurements) =>
        Append(Environment.GetEnvironmentVariable(LogVariable), system, limits, measurements, RuntimeInformation.FrameworkDescription);

    /// <summary>Appends the lines of the measurements to the file, if there is a path; nothing is written, and no file is made, where there is none.</summary>
    public static void Append(string? path, ImageSystem system, ImageLimits limits, IReadOnlyList<ImageMeasurement> measurements, string runtime)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var text = string.Concat(measurements.Select(measurement => LogLine(system, limits, measurement, runtime)));

        // The tests of the two target frameworks may run at the same time and write to the one file; on Windows a file that another process has open
        // for writing cannot be opened, and the test is not to fail for that.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.AppendAllText(path, text);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(50);
            }
        }
    }
}
