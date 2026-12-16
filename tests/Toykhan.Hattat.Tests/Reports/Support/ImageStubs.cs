using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// <see cref="DocumentImage"/> objects for the tests that only pass an image on and compare which one it is. Each is a real image, a few pixels of
/// PNG that is read as any file is, and no two have the same pixels, so that two of them differ in their objects and in what the display list says of
/// them.
/// </summary>
internal static class ImageStubs
{
    private static int _made;

    /// <summary>A new image, which is not any other.</summary>
    internal static DocumentImage New()
    {
        var number = Interlocked.Increment(ref _made);
        return TestImages.Load(TestImages.Png(2, 2, (x, y) => ((byte)number, (byte)(number >> 8), (byte)((x * 2) + y), 255)));
    }
}
