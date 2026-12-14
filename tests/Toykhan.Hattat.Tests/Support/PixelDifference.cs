using System.Globalization;
using System.Text;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Says what differs between two pictures that are meant to be the same, so that a failure tells where, and not only that.</summary>
internal static class PixelDifference
{
    /// <summary>How many bytes are named in the description, at most.</summary>
    public const int DefaultLimit = 12;

    /// <summary>
    /// The description of what differs between two pictures of the same format, as the bytes of their pixels: how many bytes differ, how much they differ by
    /// at most, and the first <paramref name="limit"/> of them, each with the column and the row of its pixel, which of the bytes of the pixel it is (by
    /// the name of the colour that the format has there) and its two values. Null when the pictures are the same.
    /// </summary>
    /// <param name="first">The bytes of the pixels of the first picture, row after row.</param>
    /// <param name="second">The bytes of the pixels of the second picture.</param>
    /// <param name="info">The size and the colour type of the pictures: the width tells where a row ends, the colour type which byte of a pixel is which.</param>
    /// <param name="limit">How many of the bytes that differ are named.</param>
    public static string? Describe(byte[] first, byte[] second, SKImageInfo info, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Length != second.Length)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the pictures are not of one size: {first.Length} bytes and {second.Length}");
        }

        var bytesPerPixel = info.BytesPerPixel;
        var channels = ChannelNames(info.ColorType);
        var count = 0;
        var largest = 0;
        var named = new StringBuilder();
        for (var i = 0; i < first.Length; i++)
        {
            var difference = Math.Abs(first[i] - second[i]);
            if (difference == 0)
            {
                continue;
            }

            count++;
            largest = Math.Max(largest, difference);
            if (count <= limit)
            {
                var pixel = i / bytesPerPixel;
                var channel = i % bytesPerPixel;
                named.Append(CultureInfo.InvariantCulture, $"\n  x={pixel % info.Width} y={pixel / info.Width} {(channel < channels.Length ? channels[channel] : $"byte {channel}")}: {first[i]} and {second[i]}");
            }
        }

        if (count == 0)
        {
            return null;
        }

        var more = count > limit ? string.Create(CultureInfo.InvariantCulture, $"\n  and {count - limit} more") : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{count} of {first.Length} bytes differ, by {largest} at most ({info.ColorType}, {info.Width} x {info.Height} pixels); the first:{named}{more}");
    }

    // The colours of the bytes of a pixel, in the order that the format stores them; a format that is not listed has its bytes called by number.
    private static string[] ChannelNames(SKColorType colorType) => colorType switch
    {
        SKColorType.Bgra8888 => ["blue", "green", "red", "alpha"],
        SKColorType.Rgba8888 => ["red", "green", "blue", "alpha"],
        SKColorType.Gray8 or SKColorType.Alpha8 => ["grey"],
        _ => [],
    };
}
