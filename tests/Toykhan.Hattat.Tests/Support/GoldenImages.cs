using System.Globalization;
using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The kinds of system that the golden images of the sample document are judged on apart from one another: the golden images are made on
/// Linux x64, and the font engine of each other kind of system puts the edges of the letters a little differently.
/// </summary>
internal enum ImageSystem
{
    /// <summary>Linux on x64, glibc and musl: where the golden images are made, and where they are reproduced to the pixel.</summary>
    LinuxX64,

    /// <summary>Linux on arm64, glibc and musl.</summary>
    LinuxArm64,

    /// <summary>Windows, on any processor.</summary>
    Windows,

    /// <summary>macOS, on any processor.</summary>
    MacOS,
}

/// <summary>
/// What a part of a page may differ from its golden image by: at least <paramref name="MinInkRatio"/> of the ink of the one is in the other, at most
/// <paramref name="MaxMeanAbs"/> grey levels on average over the pixels that are ink in either, and at most <paramref name="MaxDifference"/> in all over those pixels.
/// </summary>
internal readonly record struct ImageLimits(double MinInkRatio, double MaxMeanAbs, long MaxDifference);

/// <summary>
/// The worst that a part was measured to differ from its golden image by, over the systems of a kind: the least ink ratio, and the greatest mean difference and
/// total difference, each the worst of its own (see <see cref="InkDiff"/>).
/// </summary>
internal readonly record struct ImageWorst(double InkRatio, double MeanAbs, long Difference);

/// <summary>A row of the table of limits: what a part measured at worst on the systems of a kind, and the limits that were set from it.</summary>
internal readonly record struct ImageCalibration(ImageWorst Worst, ImageLimits Limits);

/// <summary>
/// What a part of a page, or a whole page, was measured to differ from its golden image by: how many pixels of ink the golden image has there, and the
/// three numbers of <see cref="InkDiff"/> (the ink ratio, the mean difference and the total difference).
/// </summary>
internal readonly record struct ImageMeasurement(string Name, int GoldenInk, double InkRatio, double MeanAbs, long Difference);

/// <summary>A measured part and the limits that it is judged by on the system: none where the table has no row for the part.</summary>
internal readonly record struct JudgedPart(ImageMeasurement Measurement, ImageLimits? Limits);

/// <summary>
/// The comparison of the rendered pages of the sample document with their golden images, on every system: which kind of system this is, the limits of
/// each kind for each part of the pages, what a part is measured to differ by, what is said of the parts that are beyond their limits, and the log of the
/// measurements that a build machine writes to a file (<see cref="LogVariable"/>), whether the test passes or not, so that the limits can be set from what
/// each system gives.
/// </summary>
internal static class GoldenImages
{
    /// <summary>
    /// The name of an environment variable. When it names a file, the test of the golden images appends to it one line for each part of the pages
    /// (and one for each whole page) whether the test passes or not: the system, the part, the ink ratio, the mean difference, the total difference, the
    /// limits that were in force (the least ink ratio, the greatest mean difference and the greatest total difference, "-" where the table has no row for the
    /// part), whether the part was within them ("ok" or "FAIL") and the runtime, separated by tabs. It is not set by default, and nothing is written then.
    /// </summary>
    public const string LogVariable = "HATTAT_IMAGE_DIFF_LOG";

    /// <summary>
    /// What a part of a page may differ from its golden image by on Linux x64, as the total of the grey differences of its pixels (see
    /// <see cref="InkDiff.Difference"/>). The golden images are made there, and Linux x64 gives their pixels exactly (CI: every part measured an ink
    /// ratio of 1, a mean difference of 0 and a total difference of 0). A box of text on the sample pages has from 560 to 3,900 pixels of ink, and the
    /// first measurements of the Linux systems gave the pixels of the gate page to within 0.01 of a grey level on average over the ink, so that
    /// noise would be up to about 20 in all, which the limit has to let through (it is not "a few ones"); 100 is five times that. It is far under
    /// what the smallest mark of a letter makes (the dot of an Arabic letter is 315 to 335, a dot of an i about 420, the dot of a capital I with a
    /// dot about 410, the umlaut of a capital O about 650, the dots of an o with an umlaut about 630; see <see cref="SmallestMarkLoss"/>). The ink
    /// ratio and the mean difference, which are the other limits, do not always see one such mark in a line of text: the dot of an i, the dot of a
    /// capital I with a dot and the dots of an o with an umlaut are let go by (ratios of 0.9955 to 0.9968, where 0.995 is the limit). So this
    /// limit is what makes the test catch a lost mark.
    /// It is also the floor of the limits of the other kinds of system: none of them is stricter.
    /// </summary>
    public const long StrictMaxDifference = 100;

    /// <summary>
    /// What the loss of the smallest mark of a letter in the sample pages makes in the total difference on Linux x64: the dot of the Arabic letter
    /// beh in the arabic box of the sample page (315; the dot of noon in it is 334, and 317 in the mixed box). The test of the marks in
    /// ImageOutputTests holds on Linux x64 that none of the marks that it measures makes less.
    /// </summary>
    public const long SmallestMarkLoss = 315;

    /// <summary>The GitHub Actions run whose measurements the limits of the other kinds of system are set from for the parts of the sample pages (the commit f1dfcd1).</summary>
    public const string CalibrationRun = "49761430836";

    /// <summary>The GitHub Actions run whose measurements the limits of the other kinds of system are set from for the page of pictures and the pages of the orders (the commit 2664fcb).</summary>
    public const string PageCalibrationRun = "49947866559";

    /// <summary>The limits of Linux x64, for every part: the ink ratio at least 0.995, the mean difference at most 1 and the total difference at most <see cref="StrictMaxDifference"/>.</summary>
    public static ImageLimits Strict => new(0.995, 1.0, StrictMaxDifference);

    /// <summary>What a part measures when nothing differs: an ink ratio of 1, and a mean difference and a total difference of 0.</summary>
    public static ImageWorst Perfect => new(1.0, 0.0, 0);

    /// <summary>The parts of the sample pages that are compared with their golden images: the boxes of text, the line and the rectangle, and the whole of each page.</summary>
    public static IReadOnlyList<string> Parts { get; } =
        ["title", "rule", "rectangle", "english", "turkish", "arabic", "chinese", "mixed", "rtl", "ellipsis", "page-two", "page 1", "page 2"];

    /// <summary>The parts of the page of pictures: the backdrop, each picture, and the whole page.</summary>
    public static IReadOnlyList<string> PictureParts { get; } =
        ["backdrop", "small-code", "large-code", "colours", "colours-grey", "faded", "faded-grey", "page 1 of pictures"];

    /// <summary>The parts of the pages of the orders: each of the five pages, as a whole.</summary>
    public static IReadOnlyList<string> OrderParts { get; } = Enumerable.Range(1, 5).Select(page => $"page {page} of the orders").ToArray();

    /// <summary>The parts of the page of drawings: each drawing, and the whole page.</summary>
    public static IReadOnlyList<string> DrawingParts { get; } =
        ["drawing", "drawing-grey-faded", "drawing-cover", "drawing-stretch", "page 1 of drawings"];

    /// <summary>
    /// Every part that is compared with a golden image: those of the sample pages, of the page of pictures, of the pages of the orders and of the
    /// page of drawings.
    /// </summary>
    public static IReadOnlyList<string> AllParts { get; } = [.. Parts, .. PictureParts, .. OrderParts, .. DrawingParts];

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

    /// <summary>The rows of the table of limits of a kind of system: for each part, what it measured at worst and the limits that were set from it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a kind of system.</exception>
    public static IReadOnlyDictionary<string, ImageCalibration> Calibrations(ImageSystem system) =>
        Tables.TryGetValue(system, out var rows) ? rows : throw new ArgumentOutOfRangeException(nameof(system), system, "Not a kind of system.");

    /// <summary>The limits that a part is judged by on a kind of system, or null where the table has no row for the part.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a kind of system.</exception>
    public static ImageLimits? LimitsOf(ImageSystem system, string part) =>
        Calibrations(system).TryGetValue(part, out var row) ? row.Limits : null;

    /// <summary>
    /// The limits that are set for a part from the worst that it measured on the systems of a kind. The ink ratio may be 0.01 lower than that, or a
    /// quarter of what was lost lower if that is more, and is taken down to 4 decimals. The mean difference may be a quarter more, taken up to a multiple of 0.5.
    /// The total difference may be a half more, taken up to a multiple of 50. No limit is stricter than that of Linux x64 (<see cref="Strict"/>): the ink ratio
    /// is at most 0.99 whatever was measured (it is under the 0.995 of Linux x64 by the margin of 0.01), and the mean difference and the total difference are not
    /// under the 1 and the 100 of Linux x64. A part that was measured not to differ at all has the limits of Linux x64 as they are (the margin alone would give
    /// it an ink ratio of 0.99).
    /// </summary>
    public static ImageLimits LimitsFor(ImageWorst worst)
    {
        if (worst.MeanAbs == 0 && worst.Difference == 0)
        {
            return Strict;
        }

        var ink = (decimal)worst.InkRatio;
        var minInkRatio = decimal.Floor((ink - Math.Max(0.01m, 0.25m * (1m - ink))) * 10_000m) / 10_000m;
        var maxMeanAbs = decimal.Ceiling((decimal)worst.MeanAbs * 1.25m / 0.5m) * 0.5m;
        var maxDifference = (((3 * worst.Difference) + 99) / 100) * 50;
        return new ImageLimits((double)minInkRatio, Math.Max(Strict.MaxMeanAbs, (double)maxMeanAbs), Math.Max(StrictMaxDifference, maxDifference));
    }

    // ---- the limits of the other kinds of system ------------------------------------------------------------------------------

    // One set of golden images (made on Linux x64), and for each other kind of system limits for each part of the pages, set from what
    // the part measured on it in CI with a margin (see LimitsFor). The numbers of the parts of the sample pages are those of GitHub Actions run 49761430836
    // (commit f1dfcd1), and those of the page of pictures and the pages of the orders (the rows at the top of each table) those of run 49947866559
    // (commit 2664fcb), from the lines of the log of the golden images (the step "Gate measurements" of each job prints it under "image diff"). A row reads
    //
    //     ["part"] = new(new(ink ratio, mean difference, total difference), new(least ink ratio, greatest mean difference, greatest total difference)),
    //
    // the first three being the worst that the part measured over the systems of the kind (the least ink ratio, and the greatest of each of the others), and the
    // last three the limits that were set from them. A kind has all the systems that CI ran of it: Linux arm64 is glibc (.NET 8 and 10) and musl (.NET 10), and
    // Windows and macOS are x64 and arm64 (.NET 8 and 10 each). On Linux x64 (glibc with .NET 8 and 10, musl with .NET 10) every part measured an ink ratio of
    // 1.00000, a mean difference of 0.000 and a total difference of 0, which is why its limits are the strict ones for every part.
    //
    // To set the limits again (a new runner image, a new SkiaSharp), take the worst of each part from the log of a run and change the first three numbers of its
    // row: the test of the table says what the last three have to be.

    // Linux arm64: the anti-aliasing of the shapes (the line, the rectangle) and of the title differs a little from Linux x64; the other boxes of
    // text are within 12 of its pixels in all.
    private static readonly Dictionary<string, ImageCalibration> LinuxArm64 = new()
    {
        // The page of pictures: the backdrop, each picture and the whole page.
        ["backdrop"] = new(new(1.00000, 0.012, 658), new(0.99, 1.0, 1000)),
        ["small-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["large-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["colours"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["colours-grey"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["faded"] = new(new(1.00000, 0.006, 57), new(0.99, 1.0, 100)),
        ["faded-grey"] = new(new(1.00000, 0.005, 62), new(0.99, 1.0, 100)),
        ["page 1 of pictures"] = new(new(1.00000, 0.006, 715), new(0.99, 1.0, 1100)),
        // The page of drawings: not measured on this system yet. Each part has the numbers of the page of shapes that differs most on Linux arm64
        // ("page 2 of the orders"), until a run of CI gives its own.
        ["drawing"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-grey-faded"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-cover"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-stretch"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["page 1 of drawings"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        // The five pages of the two orders.
        ["page 1 of the orders"] = new(new(1.00000, 0.031, 961), new(0.99, 1.0, 1450)),
        ["page 2 of the orders"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["page 3 of the orders"] = new(new(0.99935, 0.051, 2023), new(0.9893, 1.0, 3050)),
        ["page 4 of the orders"] = new(new(1.00000, 0.032, 950), new(0.99, 1.0, 1450)),
        ["page 5 of the orders"] = new(new(0.99950, 0.061, 3132), new(0.9895, 1.0, 4700)),
        // The sample document: the title, the line, the rectangle, each box of text and each page.
        ["title"] = new(new(0.99601, 0.142, 321), new(0.986, 1.0, 500)),
        ["rule"] = new(new(1.00000, 0.333, 1047), new(0.99, 1.0, 1600)),
        ["rectangle"] = new(new(1.00000, 0.004, 299), new(0.99, 1.0, 450)),
        ["english"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["turkish"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["arabic"] = new(new(1.00000, 0.012, 7), new(0.99, 1.0, 100)),
        ["chinese"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["mixed"] = new(new(1.00000, 0.004, 5), new(0.99, 1.0, 100)),
        ["rtl"] = new(new(1.00000, 0.012, 12), new(0.99, 1.0, 100)),
        ["ellipsis"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["page-two"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["page 1"] = new(new(0.99991, 0.017, 1691), new(0.9899, 1.0, 2550)),
        ["page 2"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
    };

    // Windows: its own font engine, which puts the edge of every letter differently; the line and the rectangle differ as they do on Linux arm64.
    private static readonly Dictionary<string, ImageCalibration> Windows = new()
    {
        // The page of pictures: the backdrop, each picture and the whole page.
        ["backdrop"] = new(new(1.00000, 0.012, 658), new(0.99, 1.0, 1000)),
        ["small-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["large-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["colours"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["colours-grey"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["faded"] = new(new(1.00000, 0.006, 57), new(0.99, 1.0, 100)),
        ["faded-grey"] = new(new(1.00000, 0.005, 62), new(0.99, 1.0, 100)),
        ["page 1 of pictures"] = new(new(1.00000, 0.006, 715), new(0.99, 1.0, 1100)),
        // The page of drawings: not measured on this system yet. Each part has the numbers of the page of shapes that differs most on Linux arm64
        // ("page 2 of the orders"), until a run of CI gives its own.
        ["drawing"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-grey-faded"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-cover"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-stretch"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["page 1 of drawings"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        // The five pages of the two orders.
        ["page 1 of the orders"] = new(new(0.98766, 2.861, 88952), new(0.9776, 4.0, 133450)),
        ["page 2 of the orders"] = new(new(0.99538, 1.551, 149159), new(0.9853, 2.0, 223750)),
        ["page 3 of the orders"] = new(new(0.99175, 2.071, 82402), new(0.9817, 3.0, 123650)),
        ["page 4 of the orders"] = new(new(0.99095, 2.647, 79131), new(0.9809, 3.5, 118700)),
        ["page 5 of the orders"] = new(new(0.99412, 1.943, 100243), new(0.9841, 2.5, 150400)),
        // The sample document: the title, the line, the rectangle, each box of text and each page.
        ["title"] = new(new(0.97871, 5.463, 12363), new(0.9687, 7.0, 18550)),
        ["rule"] = new(new(1.00000, 0.333, 1047), new(0.99, 1.0, 1600)),
        ["rectangle"] = new(new(1.00000, 0.004, 299), new(0.99, 1.0, 450)),
        ["english"] = new(new(0.98779, 11.696, 22128), new(0.9777, 15.0, 33200)),
        ["turkish"] = new(new(0.99125, 11.266, 20921), new(0.9812, 14.5, 31400)),
        ["arabic"] = new(new(0.98401, 9.442, 5410), new(0.974, 12.0, 8150)),
        ["chinese"] = new(new(0.95158, 31.058, 34102), new(0.9394, 39.0, 51200)),
        ["mixed"] = new(new(0.97947, 9.987, 13772), new(0.9694, 12.5, 20700)),
        ["rtl"] = new(new(0.97741, 9.681, 9962), new(0.9674, 12.5, 14950)),
        ["ellipsis"] = new(new(0.97642, 11.748, 23485), new(0.9664, 15.0, 35250)),
        ["page-two"] = new(new(0.97935, 11.211, 44285), new(0.9693, 14.5, 66450)),
        ["page 1"] = new(new(0.99857, 1.439, 143489), new(0.9885, 2.0, 215250)),
        ["page 2"] = new(new(0.97935, 11.211, 44285), new(0.9693, 14.5, 66450)),
    };

    // macOS: its own font engine, which puts the edge of every letter differently; the line and the rectangle differ a little otherwise than on Windows.
    private static readonly Dictionary<string, ImageCalibration> MacOS = new()
    {
        // The page of pictures: the backdrop, each picture and the whole page.
        ["backdrop"] = new(new(1.00000, 0.012, 658), new(0.99, 1.0, 1000)),
        ["small-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["large-code"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["colours"] = new(new(1.00000, 0.017, 341), new(0.99, 1.0, 550)),
        ["colours-grey"] = new(new(1.00000, 0.000, 0), new(0.995, 1.0, 100)),
        ["faded"] = new(new(1.00000, 0.020, 199), new(0.99, 1.0, 300)),
        ["faded-grey"] = new(new(1.00000, 0.005, 62), new(0.99, 1.0, 100)),
        ["page 1 of pictures"] = new(new(1.00000, 0.010, 1198), new(0.99, 1.0, 1800)),
        // The page of drawings: not measured on this system yet. Each part has the numbers of the page of shapes that differs most on Linux arm64
        // ("page 2 of the orders"), until a run of CI gives its own.
        ["drawing"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-grey-faded"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-cover"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["drawing-stretch"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        ["page 1 of drawings"] = new(new(0.99973, 0.066, 6362), new(0.9897, 1.0, 9550)),
        // The five pages of the two orders.
        ["page 1 of the orders"] = new(new(0.99952, 1.660, 51694), new(0.9895, 2.5, 77550)),
        ["page 2 of the orders"] = new(new(0.99975, 0.922, 88791), new(0.9897, 1.5, 133200)),
        ["page 3 of the orders"] = new(new(0.99952, 1.199, 47789), new(0.9895, 1.5, 71700)),
        ["page 4 of the orders"] = new(new(0.99987, 1.425, 42621), new(0.9898, 2.0, 63950)),
        ["page 5 of the orders"] = new(new(0.99926, 1.121, 57874), new(0.9892, 1.5, 86850)),
        // The sample document: the title, the line, the rectangle, each box of text and each page.
        ["title"] = new(new(0.99424, 2.308, 5228), new(0.9842, 3.0, 7850)),
        ["rule"] = new(new(1.00000, 0.666, 2093), new(0.99, 1.0, 3150)),
        ["rectangle"] = new(new(1.00000, 0.002, 153), new(0.99, 1.0, 250)),
        ["english"] = new(new(0.99363, 6.671, 12628), new(0.9836, 8.5, 18950)),
        ["turkish"] = new(new(0.98196, 7.385, 13700), new(0.9719, 9.5, 20550)),
        ["arabic"] = new(new(0.99470, 3.609, 2068), new(0.9847, 5.0, 3150)),
        ["chinese"] = new(new(0.99805, 2.030, 2083), new(0.988, 3.0, 3150)),
        ["mixed"] = new(new(0.99413, 5.302, 7301), new(0.9841, 7.0, 11000)),
        ["rtl"] = new(new(0.99607, 4.457, 4573), new(0.986, 6.0, 6900)),
        ["ellipsis"] = new(new(0.99147, 6.505, 13063), new(0.9814, 8.5, 19600)),
        ["page-two"] = new(new(0.99465, 6.361, 25175), new(0.9846, 8.0, 37800)),
        ["page 1"] = new(new(0.99918, 0.631, 62890), new(0.9891, 1.0, 94350)),
        ["page 2"] = new(new(0.99465, 6.361, 25175), new(0.9846, 8.0, 37800)),
    };

    private static readonly IReadOnlyDictionary<ImageSystem, IReadOnlyDictionary<string, ImageCalibration>> Tables =
        new Dictionary<ImageSystem, IReadOnlyDictionary<string, ImageCalibration>>
        {
            [ImageSystem.LinuxX64] = AllParts.ToDictionary(part => part, _ => new ImageCalibration(Perfect, Strict)),
            [ImageSystem.LinuxArm64] = LinuxArm64,
            [ImageSystem.Windows] = Windows,
            [ImageSystem.MacOS] = MacOS,
        };

    /// <summary>What a rectangle of the rendered image of a page differs from the golden image of it by: the rectangle is the part (a box of text, the line, the rectangle).</summary>
    public static ImageMeasurement Measure(string name, byte[] image, byte[] golden, int x, int y, int width, int height)
    {
        var goldenInk = InkDiff.InkPixels(golden, x, y, width, height);
        var (inkRatio, meanAbs) = InkDiff.Compare(image, golden, x, y, width, height);
        return new ImageMeasurement(name, goldenInk, inkRatio, meanAbs, InkDiff.Difference(image, golden, x, y, width, height));
    }

    /// <summary>What the whole of the rendered image of a page differs from the golden image of it by.</summary>
    public static ImageMeasurement MeasurePage(string name, byte[] image, byte[] golden) =>
        Measure(name, image, golden, 0, 0, int.MaxValue, int.MaxValue);

    /// <summary>Every limit that a part is beyond, each said with its value and its limit; none if it is within them all (a part with no limits is not).</summary>
    public static IReadOnlyList<string> FailuresOf(JudgedPart part)
    {
        var measurement = part.Measurement;
        var failures = new List<string>();
        if (measurement.GoldenInk == 0)
        {
            failures.Add("the golden image has nothing in it");
        }

        if (part.Limits is not { } limits)
        {
            failures.Add("no limits are set for it (add a row to the table of GoldenImages; the log has what it gives)");
            return failures;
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

        if (measurement.Difference > limits.MaxDifference)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture, $"total difference {measurement.Difference}, at most {limits.MaxDifference} is allowed"));
        }

        return failures;
    }

    /// <summary>
    /// What is said of the parts when some are beyond their limits: every one of them, with its values, not only the first; null when all are within them.
    /// </summary>
    public static string? FailureMessage(ImageSystem system, IReadOnlyList<JudgedPart> parts)
    {
        var lines = new List<string>();
        foreach (var part in parts)
        {
            var failures = FailuresOf(part);
            if (failures.Count > 0)
            {
                lines.Add($"  {part.Measurement.Name}: {string.Join("; ", failures)}");
            }
        }

        return lines.Count == 0
            ? null
            : $"{lines.Count} of {parts.Count} parts differ from the golden images by more than the limits of {NameOf(system)}:\n{string.Join("\n", lines)}";
    }

    /// <summary>
    /// Judges the measurements by the limits that the table has for their parts on the system: writes them to the log (see <see cref="LogVariable"/>), whether
    /// they are within their limits or not, and then gives what is said of those that are beyond them (see <see cref="FailureMessage"/>): null when none is.
    /// The log comes first, so that a system that fails has written what it gives.
    /// </summary>
    public static string? Judge(ImageSystem system, IReadOnlyList<ImageMeasurement> measurements)
    {
        var parts = measurements.Select(measurement => new JudgedPart(measurement, LimitsOf(system, measurement.Name))).ToList();
        Log(system, parts);
        return FailureMessage(system, parts);
    }

    /// <summary>The line of the log for a part (see <see cref="LogVariable"/>), with its line break.</summary>
    public static string LogLine(ImageSystem system, JudgedPart part, string runtime)
    {
        var measurement = part.Measurement;
        var limits = part.Limits is { } set
            ? string.Create(CultureInfo.InvariantCulture, $"{set.MinInkRatio}\t{set.MaxMeanAbs}\t{set.MaxDifference}")
            : "-\t-\t-";
        var result = FailuresOf(part).Count == 0 ? "ok" : "FAIL";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{NameOf(system)}\t{measurement.Name}\t{measurement.InkRatio:F5}\t{measurement.MeanAbs:F3}\t{measurement.Difference}\t{limits}\t{result}\t{runtime}\n");
    }

    /// <summary>
    /// Appends the lines of the parts to the file that <see cref="LogVariable"/> names, if it names one. The runtime of the test is in each line:
    /// the tests of every target framework write to the one file.
    /// </summary>
    public static void Log(ImageSystem system, IReadOnlyList<JudgedPart> parts) =>
        Append(Environment.GetEnvironmentVariable(LogVariable), system, parts, RuntimeInformation.FrameworkDescription);

    /// <summary>Appends the lines of the parts to the file, if there is a path; nothing is written, and no file is made, where there is none.</summary>
    public static void Append(string? path, ImageSystem system, IReadOnlyList<JudgedPart> parts, string runtime)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var text = string.Concat(parts.Select(part => LogLine(system, part, runtime)));

        SharedLog.Append(path, text);
    }
}
