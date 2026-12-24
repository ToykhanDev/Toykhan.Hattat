using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// A picture or a drawing is not trusted up to the page that has it: files that are broken at random are loaded, put on a page, saved and drawn,
/// and whatever is refused on the way is refused with <see cref="HattatImageException"/> and nothing else.
/// </summary>
public class BrokenPictureTests
{
    // Files of one run of the guard, so that each run is far within its limit.
    private const int Batch = 250;

    private const string Drawing =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10mm\" viewBox=\"0 0 100 50\" preserveAspectRatio=\"xMinYMin slice\">"
        + "<defs><linearGradient id=\"g\"/></defs><style>.a{fill:url(#g);stroke:#123;stroke-dasharray:1 2 3;stroke-linecap:square}</style>"
        + "<g transform=\"translate(1,2) rotate(30) skewX(3)\" opacity=\".5\" fill=\"currentColor\">"
        + "<path class=\"a\" d=\"M0 0 C1 2 3 4 5 6 a1 1 0 011 1z M30 30h0\"/>"
        + "<rect x=\"1\" y=\"2\" width=\"50%\" height=\"4pt\" rx=\"1\"/><circle cx=\"20\" cy=\"20\" r=\"9\" stroke=\"red\" stroke-width=\"4\"/>"
        + "<ellipse rx=\"2\"/><line x2=\"30\" stroke=\"blue\"/><polyline points=\"1,2 30,4\"/>"
        + "<polygon points=\"1,2 30,4 5,40\" style=\"fill-rule:evenodd;opacity:.5\"/></g></svg>";

    // Numbers at the ends of what a number can be, put where a change finds a number.
    private static readonly byte[][] Extremes =
        [.. new[] { "1e308", "-1e308", "1e-308", "1e999", "2147483647", "-2147483648", "0", "-0", "99999999999", ".0001", "NaN", "Infinity" }
            .Select(Encoding.UTF8.GetBytes)];

    [Fact]
    public void Drawings_that_are_broken_at_random_are_drawn_or_refused()
    {
        var source = Encoding.UTF8.GetBytes(Drawing);
        var random = new Random(20261224);
        var alphabet = "<>\"'=/&;:{}()#.!@*[]% -0123456789eEMmLlAaZzxy"u8.ToArray();

        var drawn = Run(3_000, () => Broken(source, random, alphabet), bytes => DocumentImage.LoadSvg(new MemoryStream(bytes)));

        Assert.InRange(drawn, 100, 2_900);
    }

    [Fact]
    public void WebP_pictures_that_are_broken_at_random_are_drawn_or_refused()
    {
        static SkiaSharp.SKColor Pixel(int x, int y) => new((byte)(x * 37), (byte)(y * 91), (byte)(x * y), (byte)(200 + x));
        var lossless = TestImages.WebP(16, 8, Pixel, lossless: true);
        byte[][] sources =
        [
            TestImages.WebP(16, 8, (x, y) => new SkiaSharp.SKColor((byte)(x * 37), (byte)(y * 91), 1)),
            lossless,
            TestImages.WebP(16, 8, Pixel),
            TestImages.WebPWithExifOrientation(lossless, 16, 8, 6),
            TestImages.AnimatedWebP(32, 20, 16, 8, lossless, lossless),
        ];
        var random = new Random(20261224);
        var next = 0;

        var drawn = Run(3_000, () => Broken(sources[next++ % sources.Length], random, null), bytes => TestImages.Load(bytes));

        Assert.InRange(drawn, 100, 2_900);
    }

    // Loads, places, saves and draws each file; returns how many came to the end.
    private static int Run(int files, Func<byte[]> next, Func<byte[], DocumentImage> load)
    {
        using var fonts = TestFonts.Collection();
        var drawn = 0;
        for (var done = 0; done < files; done += Batch)
        {
            drawn += HangGuard.Run("broken pictures", () =>
            {
                var count = 0;
                for (var i = 0; i < Batch; i++)
                {
                    var bytes = next();
                    try
                    {
                        var image = load(bytes);

                        // A change of a size in a header asks for a picture of up to 100 million pixels, which would only take time and memory.
                        if ((long)image.PixelWidth * image.PixelHeight > 1_000_000)
                        {
                            continue;
                        }

                        var document = new Document(new DocumentOptions { Fonts = fonts });
                        document.AddPage(new PageSize(Length.Pt(100), Length.Pt(100)), Length.Pt(0))
                            .AddImage(new ImageBox { Width = Length.Pt(90), Height = Length.Pt(90), Image = image });
                        using var pdf = new MemoryStream();
                        document.SavePdf(pdf);
                        document.RenderPage(0, 36);
                        count++;
                    }
                    catch (HattatImageException)
                    {
                    }
                }

                return count;
            });
        }

        return drawn;
    }

    // One to four changes: a byte of the alphabet or of any value, a part taken out, a part written again or, in a text, an extreme number.
    private static byte[] Broken(byte[] source, Random random, byte[]? alphabet)
    {
        var bytes = source.ToList();
        for (var change = random.Next(1, 5); change > 0; change--)
        {
            var at = random.Next(bytes.Count);
            switch (random.Next(alphabet is null ? 4 : 6))
            {
                case 0:
                    bytes[at] = alphabet is null ? (byte)random.Next(256) : alphabet[random.Next(alphabet.Length)];
                    break;
                case 1:
                    bytes[at] = (byte)random.Next(256);
                    break;
                case 2:
                    bytes.RemoveRange(at, Math.Min(random.Next(1, 30), bytes.Count - at));
                    break;
                case 3:
                    var from = random.Next(bytes.Count);
                    bytes.InsertRange(at, bytes.GetRange(from, Math.Min(random.Next(1, 40), bytes.Count - from)));
                    break;
                default:
                    var digit = bytes.FindIndex(at, value => value is >= (byte)'0' and <= (byte)'9');
                    if (digit >= 0)
                    {
                        bytes.RemoveAt(digit);
                        bytes.InsertRange(digit, Extremes[random.Next(Extremes.Length)]);
                    }

                    break;
            }
        }

        return [.. bytes];
    }
}
