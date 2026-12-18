using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>The description of what differs between two pictures: where, in which colour and by how much.</summary>
public class PixelDifferenceTests
{
    // A picture of 5 x 3 pixels of the colour type, all of one grey, as the bytes of its pixels.
    private static byte[] Grey(SKImageInfo info, byte grey) => Enumerable.Repeat(grey, info.Width * info.Height * info.BytesPerPixel).ToArray();

    [Fact]
    public void Pictures_that_are_the_same_have_no_description()
    {
        var info = new SKImageInfo(5, 3, SKColorType.Bgra8888);

        Assert.Null(PixelDifference.Describe(Grey(info, 255), Grey(info, 255), info));
        Assert.Null(PixelDifference.Describe([], [], new SKImageInfo(0, 0, SKColorType.Bgra8888)));
    }

    [Fact]
    public void A_byte_that_differs_is_named_with_the_column_and_the_row_of_its_pixel_its_colour_and_its_two_values()
    {
        var info = new SKImageInfo(5, 3, SKColorType.Bgra8888);
        var first = Grey(info, 255);
        var second = Grey(info, 255);
        var pixel = (2 * 5) + 3; // column 3 of row 2
        second[(pixel * 4) + 2] = 254; // its red byte, which is the third in this format

        var description = PixelDifference.Describe(first, second, info);

        Assert.Equal("1 of 60 bytes differ, by 1 at most (Bgra8888, 5 x 3 pixels); the first:\n  x=3 y=2 red: 255 and 254", description);
    }

    [Fact]
    public void The_colour_of_a_byte_is_that_of_the_format_of_the_pixels()
    {
        var bgra = new SKImageInfo(5, 3, SKColorType.Bgra8888);
        var rgba = new SKImageInfo(5, 3, SKColorType.Rgba8888);
        var second = Grey(bgra, 255);
        second[0] = 0; // the first byte of the first pixel

        Assert.Contains("x=0 y=0 blue: 255 and 0", PixelDifference.Describe(Grey(bgra, 255), second, bgra), StringComparison.Ordinal);
        Assert.Contains("x=0 y=0 red: 255 and 0", PixelDifference.Describe(Grey(rgba, 255), second, rgba), StringComparison.Ordinal);

        // A format that is not one of those has its bytes called by number.
        var other = new SKImageInfo(5, 3, SKColorType.Rgb565);
        var bytes = Grey(other, 255);
        var changed = Grey(other, 255);
        changed[3] = 10; // the second byte of the second pixel (two bytes to the pixel)
        Assert.Contains("x=1 y=0 byte 1: 255 and 10", PixelDifference.Describe(bytes, changed, other), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_first_bytes_that_differ_are_named_and_all_are_counted()
    {
        var info = new SKImageInfo(5, 3, SKColorType.Rgba8888);
        var second = Grey(info, 255);
        for (var i = 0; i < 20; i++)
        {
            second[i] = (byte)(255 - (i == 7 ? 9 : 1)); // 20 bytes differ, one of them by 9
        }

        var description = PixelDifference.Describe(Grey(info, 255), second, info, limit: 3);

        Assert.Equal(
            "20 of 60 bytes differ, by 9 at most (Rgba8888, 5 x 3 pixels); the first:\n" +
            "  x=0 y=0 red: 255 and 254\n" +
            "  x=0 y=0 green: 255 and 254\n" +
            "  x=0 y=0 blue: 255 and 254\n" +
            "  and 17 more",
            description);
        Assert.Equal(PixelDifference.DefaultLimit, PixelDifference.Describe(Grey(info, 255), second, info)!.Split('\n').Count(line => line.StartsWith("  x=", StringComparison.Ordinal)));
    }

    [Fact]
    public void Pictures_of_two_sizes_are_said_to_be_so()
    {
        var info = new SKImageInfo(5, 3, SKColorType.Bgra8888);

        Assert.Equal("the pictures are not of one size: 60 bytes and 56", PixelDifference.Describe(Grey(info, 255), new byte[56], info));
    }
}
