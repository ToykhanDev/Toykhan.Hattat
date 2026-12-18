namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The invented document that the golden files of the pictures use: one A5 page with a 10 mm margin that has a light blue backdrop, two pictures of
/// bars of a code (a small one that is enlarged and a large one that is made smaller), four colours that are drawn in colour and in grey, and a
/// picture that is partly transparent, in grey, over the backdrop. Every picture is a PNG that the tests write themselves (see
/// <see cref="TestImages"/>), so the hashes of the files in the golden display list are the same on every system. The pictures lie one under the
/// other and none of them touches another.
/// </summary>
internal static class PictureSample
{
    /// <summary>The colour of the backdrop that the transparent picture lies on.</summary>
    public static readonly Color Backdrop = Color.FromHex("#CFE2F3");

    /// <summary>The widths, in pixels, of the bars and the spaces of the small code, one after the other, a bar first.</summary>
    private static readonly int[] Widths = [1, 2, 1, 3, 1, 1, 2, 1, 3, 2, 1, 1, 2, 3, 1, 2, 1, 1, 3, 2, 1, 2, 1, 1];

    /// <summary>The picture of the small code: black bars on white, each of its pixels as wide as it is in the list above, and 6 pixels
    /// high.</summary>
    public static byte[] SmallCode() => Code(Widths, 6);

    /// <summary>The picture of the large code: the pattern of the small one three times over and each bar four times as wide (468 pixels), 40 pixels
    /// high.</summary>
    public static byte[] LargeCode() => Code(Enumerable.Repeat(Widths.Select(width => width * 4), 3).SelectMany(widths => widths).ToArray(), 40);

    /// <summary>Four columns of colour (red, green, blue, white), 8 pixels wide and 4 high.</summary>
    public static byte[] Colours() => TestImages.FourColours(8, 4);

    /// <summary>A picture of 4 x 4 pixels that is more transparent from column to column: red with alpha 0, 85, 170 and 255.</summary>
    public static byte[] Faded() => TestImages.Png(4, 4, (x, _) => (230, 30, 30, (byte)(x * 85)));

    /// <summary>Builds the document, and tells where the pictures and the backdrop are (the regions have no text).</summary>
    public static (Document Document, IReadOnlyList<SampleRegion> Regions) Build(FontCollection fonts)
    {
        var regions = new List<SampleRegion>();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(10));
        var margin = Length.Mm(10).Points;

        page.AddRectangle(new Rectangle { X = Length.Zero, Y = Length.Mm(150), Width = Length.Mm(128), Height = Length.Mm(30), Fill = Backdrop });
        regions.Add(new SampleRegion(0, "backdrop", margin, margin + Length.Mm(150).Points, Length.Mm(128).Points, Length.Mm(30).Points, null));

        Picture(page, regions, "small-code", SmallCode(), 0, 0, 120, 14, ImageAlign.TopLeft, grayscale: false);
        Picture(page, regions, "large-code", LargeCode(), 0, 20, 60, 8, ImageAlign.TopLeft, grayscale: false);
        Picture(page, regions, "colours", Colours(), 0, 34, 60, 30, ImageAlign.TopLeft, grayscale: false);
        Picture(page, regions, "colours-grey", Colours(), 66, 34, 60, 30, ImageAlign.TopRight, grayscale: true);
        Picture(page, regions, "faded", Faded(), 0, 70, 30, 30, ImageAlign.Center, grayscale: false);
        Picture(page, regions, "faded-grey", Faded(), 40, 154, 40, 22, ImageAlign.Center, grayscale: true);
        return (document, regions);
    }

    // A picture in a box; the region is the box (the part of the page that the test compares), in points from the top left corner of the page.
    private static void Picture(
        Page page, List<SampleRegion> regions, string name, byte[] file,
        double xMm, double yMm, double widthMm, double heightMm, ImageAlign align, bool grayscale)
    {
        page.AddImage(new ImageBox
        {
            X = Length.Mm(xMm),
            Y = Length.Mm(yMm),
            Width = Length.Mm(widthMm),
            Height = Length.Mm(heightMm),
            Image = TestImages.Load(file),
            Align = align,
            Grayscale = grayscale,
        });
        var margin = Length.Mm(10).Points;
        regions.Add(new SampleRegion(
            0, name, margin + Length.Mm(xMm).Points, margin + Length.Mm(yMm).Points, Length.Mm(widthMm).Points, Length.Mm(heightMm).Points, null));
    }

    // Black bars and white spaces, one after the other, a bar first, of the given widths in pixels.
    private static byte[] Code(int[] widths, int height)
    {
        var columns = new List<byte>();
        for (var i = 0; i < widths.Length; i++)
        {
            columns.AddRange(Enumerable.Repeat(i % 2 == 0 ? (byte)0 : (byte)255, widths[i]));
        }

        return TestImages.PngGray(columns.Count, height, (x, _) => columns[x]);
    }
}
