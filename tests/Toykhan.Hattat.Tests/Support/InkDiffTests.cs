using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>The comparison of two images that the golden image tests are made with: what counts as ink, and what the two numbers it gives are made of.</summary>
public class InkDiffTests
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

    [Fact]
    public void The_difference_is_the_total_of_the_grey_differences_of_the_pixels_that_are_ink_in_either_image()
    {
        // Ink is a grey value below 250. (2,2) is ink in both: |0 - 40| = 40. (5,5) is ink in the first only: |100 - 255| = 155. (7,7) is ink in the
        // second only: |255 - 0| = 255. (8,8) is 252 in the second, which is not ink, and white in the first: it is not counted.
        var first = Png(10, 10, (2, 2, 0), (5, 5, 100));
        var second = Png(10, 10, (2, 2, 40), (7, 7, 0), (8, 8, 252));

        Assert.Equal(40 + 155 + 255, InkDiff.Difference(first, second, 0, 0, 10, 10));
        Assert.Equal(40 + 155 + 255, InkDiff.Difference(second, first, 0, 0, 10, 10)); // the same the other way

        // The mean that Compare gives is that total over the three pixels that are ink in either image.
        var (ratio, meanAbs) = InkDiff.Compare(first, second, 0, 0, 10, 10);
        Assert.Equal(150, meanAbs);
        Assert.Equal(2.0 / 2.0, ratio); // two ink pixels in each image
    }

    [Fact]
    public void Images_that_are_the_same_have_no_difference()
    {
        var image = Png(20, 12, (3, 4, 0), (10, 6, 128), (19, 11, 249));

        Assert.Equal(0, InkDiff.Difference(image, image, 0, 0, 20, 12));
        Assert.Equal((1.0, 0.0), InkDiff.Compare(image, image, 0, 0, 20, 12));
    }

    [Fact]
    public void The_difference_counts_only_the_pixels_of_the_rectangle_that_lie_in_the_images()
    {
        var first = Png(10, 10, (1, 1, 0), (8, 8, 0));
        var second = Png(10, 10);

        Assert.Equal(255, InkDiff.Difference(first, second, 0, 0, 5, 5)); // only (1,1)
        Assert.Equal(255, InkDiff.Difference(first, second, 5, 5, 20, 20)); // only (8,8): the rest of the rectangle is outside the images
        Assert.Equal(0, InkDiff.Difference(first, second, 2, 2, 5, 5)); // neither
        Assert.Equal(510, InkDiff.Difference(first, second, -5, -5, 100, 100)); // both
        Assert.Equal(0, InkDiff.Difference(first, second, 0, 0, 0, 0)); // an empty rectangle
    }

    [Fact]
    public void Images_of_different_sizes_cannot_be_compared()
    {
        Assert.Throws<ArgumentException>(() => InkDiff.Difference(Png(10, 10), Png(10, 11), 0, 0, 10, 10));
    }
}
