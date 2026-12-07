using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

public class FontFaceTests
{
    [Fact]
    public void Loads_truetype_font_and_reports_metrics()
    {
        using var face = TestFonts.Latin();
        Assert.Equal(1000, face.UnitsPerEm);
        Assert.True(face.GlyphCount > 1000);
        Assert.True(face.HasTrueTypeOutlines);
    }

    [Fact]
    public void Reports_cff_outlines_for_otf_font()
    {
        using var face = TestFonts.Cjk();
        Assert.False(face.HasTrueTypeOutlines);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    public void Rejects_bytes_that_are_not_a_font(byte[] data)
    {
        Assert.Throws<HattatFontException>(() => FontFace.Load(data));
    }

    [Fact]
    public void Rejects_truncated_font()
    {
        var half = TestFonts.Bytes("NotoSans-Regular.ttf").AsSpan(0, 4096).ToArray();
        Assert.Throws<HattatFontException>(() => FontFace.Load(half));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Rejects_face_index_outside_the_file(int index)
    {
        Assert.Throws<HattatFontException>(() => FontFace.Load(TestFonts.Bytes("NotoSans-Regular.ttf"), index));
    }

    [Fact]
    public async Task Disposing_a_face_while_other_threads_use_it_does_not_crash()
    {
        for (var round = 0; round < 200; round++)
        {
            var face = TestFonts.Latin();
            using var start = new ManualResetEventSlim();
            var shaped = 0;
            var workers = Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            {
                start.Wait();
                try
                {
                    for (var n = 0; n < 20; n++)
                    {
                        var run = HarfBuzzShaper.Shape(face, TestText.Turkish, 12, RunDirection.LeftToRight);
                        Interlocked.Increment(ref shaped);
                        if (i % 2 == 0)
                        {
                            FontSubsetter.Subset(face, run.GlyphIds);
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    // The only acceptable way to lose the race.
                }
            })).ToArray();

            start.Set();
            SpinWait.SpinUntil(() => Volatile.Read(ref shaped) > 0, TimeSpan.FromSeconds(5));
            face.Dispose();
            await Task.WhenAll(workers);
            Assert.Throws<ObjectDisposedException>(() => HarfBuzzShaper.Shape(face, "a", 12, RunDirection.LeftToRight));
        }
    }
}
