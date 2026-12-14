using System.Runtime;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// The parts of the Skia back end that the PDF and the page image are made of: the typefaces of a document (one subset of each font for the whole
/// of it, or the whole font), the drawing of a glyph run with the blank glyph that makes Skia write the text of a missing character, the buffer
/// that takes what Skia writes, and the drawing of a display list. Each is released on every path.
/// </summary>
public class SkiaBackendTests
{
    private static readonly Color Black = Color.Black;

    private static GlyphRun Shape(FontFace face, string text, RunDirection direction = RunDirection.LeftToRight) =>
        HarfBuzzShaper.Shape(face, text, 14, direction);

    // A display list of a page of 300 x 100 pt with one glyph run for each text given, one under the other.
    private static DisplayList ListOf(params (FontFace Face, string Text)[] runs)
    {
        var items = runs.Select((run, i) => (DisplayItem)new GlyphRunItem(Shape(run.Face, run.Text), 10 * 64, (20 + (20 * i)) * 64, Black)).ToList();
        return new DisplayList(300 * 64, 100 * 64, items);
    }

    private static bool HasOutline(SKTypeface typeface, FontFace face, char character)
    {
        Assert.True(face.TryGetGlyph(character, out var glyph));
        using var font = new SKFont(typeface, 100);
        using var path = font.GetGlyphPath((ushort)glyph);
        return path is not null && path.PointCount > 0;
    }

    // What a display list is drawn as, as the pixels of a bitmap.
    private static byte[] Pixels(DisplayList list, SkiaTypefaceCache typefaces)
    {
        using var bitmap = new SKBitmap(300, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        SkiaDisplayListRenderer.Draw(canvas, list, typefaces, PartOrder.Glyphs);
        return bitmap.Bytes;
    }

    // ---- the typefaces of a document --------------------------------------------------------------------------------------

    [Fact]
    public void One_subset_of_a_font_has_the_glyphs_of_every_page()
    {
        using var face = TestFonts.Latin();
        var pages = new[] { ListOf((face, "Alpha")), ListOf((face, "Zulu")), ListOf((face, "Alpha Zulu Alpha")) };
        using var cache = new SkiaTypefaceCache(pages, subset: true);

        var typeface = cache.Get(face);

        Assert.Same(typeface, cache.Get(face)); // one for the font, whatever the number of pages and runs
        foreach (var character in "AlphZu")
        {
            Assert.True(HasOutline(typeface, face, character), $"the subset has no outline for {character}");
        }

        foreach (var character in "QWXYB")
        {
            Assert.False(HasOutline(typeface, face, character), $"the subset has {character}, which no page uses"); // a subset, not the font
        }
    }

    [Fact]
    public void Without_subsetting_the_typeface_has_the_whole_font()
    {
        using var face = TestFonts.Latin();
        using var cache = new SkiaTypefaceCache([ListOf((face, "Alpha"))], subset: false);

        var typeface = cache.Get(face);

        foreach (var character in "AlphQWXYZB")
        {
            Assert.True(HasOutline(typeface, face, character), $"the typeface has no outline for {character}");
        }

        Assert.Equal(face.GlyphCount, typeface.GlyphCount);
    }

    [Fact]
    public void Each_face_has_its_own_typeface_and_a_face_that_is_not_in_the_pages_has_none()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        using var stranger = TestFonts.Cjk();
        using var cache = new SkiaTypefaceCache([ListOf((latin, "Alpha"), (arabic, TestText.ArabicNoLigature), (latin, "Beta"))], subset: true);

        Assert.NotSame(cache.Get(latin), cache.Get(arabic));
        Assert.Throws<ArgumentException>(() => cache.Get(stranger));
        Assert.Throws<ArgumentNullException>(() => cache.Get(null!));
        Assert.Throws<ArgumentNullException>(() => new SkiaTypefaceCache(null!, subset: true));
    }

    [Fact]
    public void A_page_without_text_needs_no_typeface()
    {
        using var cache = new SkiaTypefaceCache([new DisplayList(300 * 64, 100 * 64, [])], subset: true);

        using var face = TestFonts.Latin();
        Assert.Throws<ArgumentException>(() => cache.Get(face));
    }

    [Fact]
    public void Disposing_the_cache_releases_its_typefaces_once_and_for_all()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();
        var made = new List<SKTypeface>();
        var cache = new SkiaTypefaceCache([ListOf((latin, "Alpha"), (arabic, TestText.ArabicNoLigature))], subset: true, made.Add);

        Assert.Equal(2, made.Count);
        Assert.All(made, typeface => Assert.NotEqual(IntPtr.Zero, typeface.Handle));

        cache.Dispose();
        cache.Dispose(); // as often as it is called

        Assert.All(made, typeface => Assert.Equal(IntPtr.Zero, typeface.Handle));
        Assert.Throws<ObjectDisposedException>(() => cache.Get(latin));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cache_that_cannot_be_made_releases_the_typefaces_that_it_made(bool subset)
    {
        using var latin = TestFonts.Latin();
        var arabic = TestFonts.Arabic();
        var pages = new[] { ListOf((latin, "Alpha"), (arabic, TestText.ArabicNoLigature)) };
        arabic.Dispose(); // the second font is no longer there when the cache comes to it
        var made = new List<SKTypeface>();

        Assert.Throws<ObjectDisposedException>(() => new SkiaTypefaceCache(pages, subset, made.Add));

        Assert.Single(made); // the first was made, the second could not be
        Assert.All(made, typeface => Assert.Equal(IntPtr.Zero, typeface.Handle));
    }

    [Fact]
    public void A_typeface_does_not_depend_on_the_managed_bytes_that_it_was_made_from()
    {
        // The bytes of a subset are an array of the garbage collector's, which is let go of when the typeface is made; the collector may then
        // move it, free it and give its place to other arrays. Skia has to have its own copy.
        using var face = TestFonts.Latin();
        var list = ListOf((face, "Alpha Beta"));
        using var reference = new SkiaTypefaceCache([list], subset: true);
        var expected = Pixels(list, reference);

        using var cache = new SkiaTypefaceCache([list], subset: true);
        var reused = new List<byte[]>();
        CollectAndReuseMemory(face.Data.Length, reused);

        Assert.Equal(expected, Pixels(list, cache));
        GC.KeepAlive(reused);
    }

    // What the garbage collector may do to a heap at any time, done at once: a collection of every generation that compacts the large object heap
    // too (it moves what is not pinned and frees what nothing refers to), then arrays that are written over, put where the freed and the moved
    // arrays were: some of the given size (the large object heap) and 2 MB of small ones.
    private static void CollectAndReuseMemory(int size, List<byte[]> reused)
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < 4; i++)
        {
            var array = new byte[size];
            Array.Fill(array, (byte)0xAB);
            reused.Add(array);
        }

        for (var i = 0; i < 512; i++)
        {
            var array = new byte[4096];
            Array.Fill(array, (byte)0xAB);
            reused.Add(array);
        }
    }

    // ---- the blank glyph that goes with a missing character ----------------------------------------------------------------

    [Fact]
    public void The_blank_glyph_of_a_face_is_its_space_or_glyph_0_when_it_has_none()
    {
        using var latin = TestFonts.Latin();
        Assert.True(latin.TryGetGlyph(0x20, out var space));
        Assert.Equal((int)space, SkiaGlyphRunPainter.BlankGlyphOf(latin));

        using var bare = FontFace.Load(FontSubsetter.Subset(latin, TestFonts.GlyphIds(latin, "A")));
        Assert.False(bare.TryGetGlyph(0x20, out _));
        Assert.Equal(0, SkiaGlyphRunPainter.BlankGlyphOf(bare));
    }

    [Fact]
    public void A_glyph_0_that_is_alone_in_its_cluster_gets_a_blank_glyph_before_it()
    {
        using var face = TestFonts.Latin();
        var run = Shape(face, "A\u4E2DB\u4E2E\u4E2DC");
        Assert.Equal([36, 0, 37, 0, 0, 38], run.GlyphIds.Select(id => (int)id));

        var glyphs = SkiaGlyphRunPainter.Expand(run, blankGlyph: 3);

        Assert.Equal([36, 3, 0, 37, 3, 0, 3, 0, 38], glyphs.GlyphIds.Select(id => (int)id));
        Assert.Equal([0u, 1, 1, 4, 5, 5, 8, 8, 11], glyphs.Clusters);
        Assert.Equal([run.X[0], run.X[1], run.X[1], run.X[2], run.X[3], run.X[3], run.X[4], run.X[4], run.X[5]], glyphs.X); // the blank glyph is where the glyph 0 is
        Assert.Equal(Enumerable.Repeat(0f, 9), glyphs.Y);
    }

    [Fact]
    public void A_glyph_0_that_has_company_in_its_cluster_gets_no_blank_glyph()
    {
        using var face = TestFonts.Latin();
        var run = Shape(face, "AB") with { GlyphIds = [0, 40, 41, 0], Clusters = [0, 1, 1, 1], X = [0, 5, 6, 7], Y = [0, 0, 0, 0], Utf8Text = "A\u4E2D"u8.ToArray() };

        var glyphs = SkiaGlyphRunPainter.Expand(run, blankGlyph: 3);

        // The first is alone in its cluster (cluster 0) and gets one; the last is in a cluster of three glyphs, which Skia gives the text to
        // without help, and gets none.
        Assert.Equal([3, 0, 40, 41, 0], glyphs.GlyphIds.Select(id => (int)id));
        Assert.Equal([0u, 0, 1, 1, 1], glyphs.Clusters);
        Assert.Equal([0f, 0, 5, 6, 7], glyphs.X);
    }

    [Fact]
    public void Without_a_blank_glyph_the_run_is_drawn_as_it_is()
    {
        using var face = TestFonts.Latin();
        var run = Shape(face, "A\u4E2DB");

        var glyphs = SkiaGlyphRunPainter.Expand(run, blankGlyph: -1);

        Assert.Equal(run.GlyphIds, glyphs.GlyphIds);
        Assert.Equal(run.Clusters, glyphs.Clusters);
        Assert.Equal(run.X, glyphs.X);
    }

    [Fact]
    public void A_blank_glyph_draws_nothing_and_a_run_without_glyph_0_does_not_change()
    {
        using var face = TestFonts.Latin();
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        Assert.True(face.TryGetGlyph(0x20, out var space));

        byte[] Render(string text, int blank)
        {
            using var bitmap = new SKBitmap(200, 40);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            SkiaGlyphRunPainter.Draw(canvas, Shape(face, text), typeface, 5, 25, SKColors.Black, blank);
            return bitmap.Bytes;
        }

        // Alongside a glyph 0 the glyph of the space adds no ink; the ink of the glyph 0 (a box) is there.
        Assert.Equal(Render("A\u4E2DB", -1), Render("A\u4E2DB", (int)space));
        Assert.NotEqual(Render("AB", -1), Render("A\u4E2DB", (int)space));
        Assert.Equal(Render("Alpha Beta", -1), Render("Alpha Beta", (int)space));

        // Where the face has no space the glyph 0 is drawn twice, in the same place: the box is the same shape, and only the edges that Skia
        // smooths are a little darker.
        var once = Render("A\u4E2DB", -1);
        var twice = Render("A\u4E2DB", 0);
        Assert.Equal(once.Length, twice.Length);
        Assert.Equal(0, Enumerable.Range(0, once.Length).Count(i => once[i] == 255 && twice[i] != 255)); // nothing is inked that was white
    }

    [Fact]
    public void The_painter_without_a_blank_glyph_given_looks_for_the_one_of_the_face()
    {
        using var face = TestFonts.Latin();
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        Assert.True(face.TryGetGlyph(0x20, out var space));
        var run = Shape(face, "A\u4E2DB");

        byte[] Render(Action<SKCanvas> draw)
        {
            using var stream = new MemoryStream();
            using (var document = SKDocument.CreatePdf(stream, SKDocumentPdfMetadata.Default))
            {
                draw(document.BeginPage(200, 40));
                document.EndPage();
                document.Close();
            }

            return stream.ToArray();
        }

        var legacy = Render(canvas => SkiaGlyphRunPainter.Draw(canvas, run, typeface, 5, 25, SKColors.Black));
        var explicitBlank = Render(canvas => SkiaGlyphRunPainter.Draw(canvas, run, typeface, 5, 25, SKColors.Black, (int)space));

        Assert.Equal(explicitBlank, legacy);
        Assert.Equal("A\u4E2DB", LogicalTextReader.Read(legacy));
    }

    // ---- the buffer that takes what Skia writes ----------------------------------------------------------------------------

    [Fact]
    public void The_buffer_keeps_what_Skia_writes_and_Skia_writes_a_file()
    {
        using var buffer = new SkiaPdfBuffer();
        using (var document = SKDocument.CreatePdf(buffer, SKDocumentPdfMetadata.Default))
        {
            using var paint = new SKPaint { Color = SKColors.Black };
            document.BeginPage(100, 100).DrawRect(0, 0, 10, 10, paint);
            document.EndPage();
            document.Close();
        }

        buffer.ThrowIfFailed();
        var bytes = buffer.ToArray();
        Assert.StartsWith("%PDF-", System.Text.Encoding.Latin1.GetString(bytes, 0, 5), StringComparison.Ordinal);
        Assert.Contains("%%EOF", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.Equal(bytes.Length, buffer.Length);
    }

    [Fact]
    public void The_buffer_lets_go_of_what_has_been_taken_and_keeps_the_place_in_the_file()
    {
        using var buffer = new SkiaPdfBuffer();

        buffer.Write(new byte[] { 1, 2, 3, 4, 5 }, 0, 5);
        Assert.Equal(5, buffer.Position);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, buffer.Pending.ToArray());

        // What was taken is gone from the buffer, and Skia, who asks where it is in the file, is told what it was told: the place does not go back.
        buffer.Release();
        Assert.Equal(0, buffer.Length);
        Assert.Empty(buffer.Pending.ToArray());
        Assert.Equal(5, buffer.Position);

        buffer.Write(new byte[] { 6, 7 }, 0, 2);
        Assert.Equal(7, buffer.Position);
        Assert.Equal(new byte[] { 6, 7 }, buffer.Pending.ToArray());
        Assert.Equal(2, buffer.Length);

        buffer.Release();
        buffer.Release(); // nothing is held, nothing is let go, and the place is where it was
        Assert.Equal(7, buffer.Position);
    }

    [Fact]
    public void A_move_of_the_position_of_the_buffer_is_a_failure_that_is_kept_and_not_thrown()
    {
        // The position is the one thing that Skia asks of the stream, and it only reads it. If a later version of the library moved it, the call
        // would come from native code, where an exception ends the process: the buffer keeps it, as it keeps the failure of a write.
        using var buffer = new SkiaPdfBuffer();
        buffer.Write(new byte[] { 1, 2, 3 }, 0, 3);

        buffer.Position = 0; // not thrown

        Assert.Equal(3, buffer.Position); // and not moved
        Assert.Throws<NotSupportedException>(buffer.ThrowIfFailed);
        buffer.Write(new byte[] { 4 }, 0, 1); // what comes after a failure is not taken
        Assert.Equal(3, buffer.Length);
    }

    [Fact]
    public void A_buffer_that_is_never_let_go_of_has_the_whole_file()
    {
        // The writer that makes the whole file before it writes any of it: the buffer holds what Skia writes, and its place is its length.
        using var buffer = new SkiaPdfBuffer();
        using (var document = SKDocument.CreatePdf(buffer, SKDocumentPdfMetadata.Default))
        {
            using var paint = new SKPaint { Color = SKColors.Black };
            document.BeginPage(100, 100).DrawRect(0, 0, 10, 10, paint);
            document.EndPage();
            document.Close();
        }

        buffer.ThrowIfFailed();
        Assert.Equal(buffer.Length, buffer.Position);
        Assert.Equal(buffer.ToArray(), buffer.Pending.ToArray());
        Assert.Equal("%PDF-", System.Text.Encoding.Latin1.GetString(buffer.Pending.Span[..5]));
    }

    [Fact]
    public void A_buffer_that_cannot_take_what_Skia_writes_does_not_throw_into_Skia()
    {
        // Skia calls the buffer from native code, where an exception ends the process. The buffer holds the first failure and gives it when asked.
        var writes = 0;
        using var buffer = new SkiaPdfBuffer(beforeWrite: () =>
        {
            if (++writes == 3)
            {
                throw new IOException("There is no more room.");
            }
        });

        using (var document = SKDocument.CreatePdf(buffer, SKDocumentPdfMetadata.Default))
        {
            using var paint = new SKPaint { Color = SKColors.Black };
            document.BeginPage(100, 100).DrawRect(0, 0, 10, 10, paint);
            document.EndPage();
            document.Close(); // the process is here still
        }

        Assert.Equal(3, writes); // what Skia writes after the failure is not taken, and the hook is not asked for it
        var failure = Assert.Throws<IOException>(buffer.ThrowIfFailed);
        Assert.Equal("There is no more room.", failure.Message);
        Assert.Throws<IOException>(buffer.ThrowIfFailed); // as often as it is asked
    }

    [Fact]
    public void Every_kind_of_write_that_fails_is_held_and_not_thrown()
    {
        // Skia calls the write of an array, but the buffer is a stream, and any kind of write that a caller makes must keep the failure to itself.
        var kinds = new (string Name, Action<SkiaPdfBuffer> Write)[]
        {
            ("array", buffer => buffer.Write(new byte[] { 1, 2, 3 }, 0, 3)),
            ("span", buffer => buffer.Write(new byte[] { 1, 2, 3 }.AsSpan())),
            ("byte", buffer => buffer.WriteByte(1)),
        };
        foreach (var (name, write) in kinds)
        {
            var calls = 0;
            using var buffer = new SkiaPdfBuffer(beforeWrite: () =>
            {
                if (++calls == 2)
                {
                    throw new IOException($"The {name} write failed.");
                }
            });

            write(buffer); // the first is taken
            write(buffer); // the second fails, and the failure is not thrown here
            write(buffer); // what comes after it is not taken

            Assert.Equal(2, calls); // the hook is not asked again
            Assert.Equal(write == kinds[2].Write ? 1 : 3, buffer.Length); // only the first write is in the buffer
            Assert.Equal($"The {name} write failed.", Assert.Throws<IOException>(buffer.ThrowIfFailed).Message);
        }
    }

    // ---- the drawing of a display list --------------------------------------------------------------------------------------

    // The picture that the tests of long runs are drawn on: 4000 pt wide at a pixel to the point, in the format that a bitmap of that size alone has.
    private static readonly SKImageInfo PictureInfo = new(4000, 40);

    private static byte[] PictureOf(Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(PictureInfo);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        draw(canvas);
        return bitmap.Bytes;
    }

    private const string ArabicWords = "\u0634\u0631\u0643\u0629 \u0627\u0644\u0646\u0648\u0631 ";

    // The run with its glyphs pulled together to a fraction of the distance between them, so that each overlaps the next, as the letters of a joined script do.
    private static GlyphRun Squeezed(GlyphRun run, float factor) => run with
    {
        X = run.X.Select(x => x * factor).ToArray(),
        PenX = run.PenX.Select(x => x * factor).ToArray(),
        Advance = run.Advance * factor,
    };

    // The run drawn in parts, as the page image draws it, and drawn whole: the two pictures are to be the same, to the byte. If they are not, the message says
    // which bytes differ, and where the parts begin, so that a difference can be put next to the places where two parts meet.
    private static void AssertPartsAreTheWhole(FontFace face, GlyphRun run)
    {
        Assert.True(run.GlyphIds.Length > 2 * SkiaDisplayListRenderer.MaxGlyphsPerDraw); // three parts at least
        var list = new DisplayList(4000 * 64, 40 * 64, [new GlyphRunItem(run, 10 * 64, 25 * 64, Black)]);
        using var cache = new SkiaTypefaceCache([list], subset: false);

        var inParts = PictureOf(canvas => SkiaDisplayListRenderer.Draw(canvas, list, cache, PartOrder.Glyphs));
        var whole = PictureOf(canvas => SkiaGlyphRunPainter.Draw(canvas, run, cache.Get(face), 10, 25, SKColors.Black, cache.BlankGlyph(face)));

        var difference = PixelDifference.Describe(whole, inParts, PictureInfo);
        Assert.True(difference is null, $"{difference}\nthe parts begin at x = {string.Join(", ", SkiaDisplayListRenderer.InParts(run).Select(part => 10 + part.PenX[0]).Order())}");
        Assert.True(whole.Count(value => value != 255) > 1000); // there is ink: the comparison is not of two white pages
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_run_drawn_in_parts_is_the_same_picture_as_one_drawn_whole(bool rightToLeft)
    {
        using var face = rightToLeft ? TestFonts.Arabic() : TestFonts.Latin();
        var text = rightToLeft ? string.Concat(Enumerable.Repeat(ArabicWords, 40)) : string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var run = HarfBuzzShaper.Shape(face, text, 6, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight);

        // The parts are cut from the run where a cluster begins and drawn where the run has them, so the pixels are the same ones.
        AssertPartsAreTheWhole(face, run);
    }

    // Skia blends in 8 bits, where one glyph over another is not the other over the one to the last grey level (that is the case wherever the edges of two
    // glyphs, each covering only a part of a pixel, share a pixel). So the picture of a run is not only where its glyphs are, but in which order they are
    // drawn: and the glyphs of the parts of a run have to be drawn in the order that those of the whole run are, which is that of the glyphs, also for a
    // run that goes from right to left (its parts are drawn from the last to the first only for a file, which has to read in the order of the text).
    [Theory]
    [InlineData(false, 0.5f)]
    [InlineData(true, 0.9f)]
    [InlineData(true, 0.7f)]
    [InlineData(true, 0.5f)]
    public void Glyphs_that_overlap_are_blended_in_the_same_order_in_parts_and_whole(bool rightToLeft, float factor)
    {
        using var face = rightToLeft ? TestFonts.Arabic() : TestFonts.Latin();
        var text = rightToLeft ? string.Concat(Enumerable.Repeat(ArabicWords, 40)) : string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var run = Squeezed(HarfBuzzShaper.Shape(face, text, 6, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight), factor);

        AssertPartsAreTheWhole(face, run);
    }

    [Fact]
    public void Joined_letters_of_a_long_run_are_the_same_picture_in_parts_and_whole()
    {
        // The letters of a word of Arabic are joined, and so a glyph meets the next one where it ends: this run is of one letter that joins to the next,
        // as written, with nothing pulled together.
        using var face = TestFonts.Arabic();
        var run = HarfBuzzShaper.Shape(face, new string('\u0628', 600), 6, RunDirection.RightToLeft);

        AssertPartsAreTheWhole(face, run);
    }

    // A part that is cut from a run and drawn where it begins has the positions of its glyphs counted from there, and the sum of that and where it begins can
    // differ from the position that the run has by the last bit of a float. Skia puts a glyph at a quarter of a pixel (the positions of 4 to a pixel are the
    // ones that it has pictures of), and a glyph whose position is at the edge of one goes to the next with that bit: at 16.19 pt the glyph 313 of this run is
    // such a glyph, and sits a quarter of a pixel off where the whole run puts it (a difference of up to 94 grey levels in the pixels of that glyph).
    [Fact]
    public void A_glyph_that_the_cut_would_move_by_a_quarter_of_a_pixel_is_where_the_whole_run_has_it()
    {
        using var face = TestFonts.Latin();
        var run = HarfBuzzShaper.Shape(face, string.Concat(Enumerable.Repeat("abcdefghij", 60)), 16.19f, RunDirection.LeftToRight);

        AssertPartsAreTheWhole(face, run);
    }

    [Fact]
    public void The_image_of_a_page_is_the_picture_of_a_long_run_drawn_whole()
    {
        // The page image draws the display list: the picture that it makes of a long run is that of the run drawn whole, on a surface that has the format of
        // the image, as the PNG that it gives (the glyphs overlap, so that a part drawn in the wrong order would show).
        using var face = TestFonts.Arabic();
        var run = Squeezed(HarfBuzzShaper.Shape(face, string.Concat(Enumerable.Repeat(ArabicWords, 40)), 6, RunDirection.RightToLeft), 0.5f);
        var list = new DisplayList(4000 * 64, 40 * 64, [new GlyphRunItem(run, 10 * 64, 25 * 64, Black)]);
        using var cache = new SkiaTypefaceCache([list], subset: false);

        var png = SkiaImageRenderer.RenderPng(list, new PageSize(Length.Pt(4000), Length.Pt(40)), 72);

        using var surface = SKSurface.Create(new SKImageInfo(4000, 40, SKColorType.Rgba8888, SKAlphaType.Premul))!;
        surface.Canvas.Clear(SKColors.White);
        SkiaGlyphRunPainter.Draw(surface.Canvas, run, cache.Get(face), 10, 25, SKColors.Black, cache.BlankGlyph(face));
        using var snapshot = surface.Snapshot();
        using var encoded = snapshot.Encode(SKEncodedImageFormat.Png, 100);

        using var fromImage = SKBitmap.Decode(png)!;
        using var fromWhole = SKBitmap.Decode(encoded)!;
        Assert.Equal(fromWhole.Info, fromImage.Info);
        var difference = PixelDifference.Describe(fromWhole.Bytes, fromImage.Bytes, fromImage.Info);
        Assert.True(difference is null, difference);
        Assert.True(fromWhole.Bytes.Count(value => value != 255) > 1000);
    }

    [Fact]
    public void The_parts_of_a_run_that_goes_from_right_to_left_are_in_a_file_in_the_order_of_the_text_and_in_a_picture_in_the_order_of_the_glyphs()
    {
        using var face = TestFonts.Arabic();
        var run = HarfBuzzShaper.Shape(face, string.Concat(Enumerable.Repeat(ArabicWords, 40)).TrimEnd(), 6, RunDirection.RightToLeft);
        Assert.True(SkiaDisplayListRenderer.InParts(run).Count > 2);
        var whole = LogicalTextReader.Read(DrawnWhole(face, run));
        Assert.True(whole.Length > 300);

        // For a file the parts are drawn from the last to the first, so that the text reads in order, as that of the run drawn whole does.
        Assert.Equal(whole, LogicalTextReader.Read(DrawnInTheList(face, run, order: PartOrder.Text)));

        // In the order of the glyphs the first part is the one that is on the left, which has the end of the text: the file reads in another order.
        Assert.NotEqual(whole, LogicalTextReader.Read(DrawnInTheList(face, run, order: PartOrder.Glyphs)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_parts_of_a_run_are_cut_in_the_order_of_its_glyphs_whichever_way_it_goes(bool rightToLeft)
    {
        using var face = rightToLeft ? TestFonts.Arabic() : TestFonts.Latin();
        var text = rightToLeft ? string.Concat(Enumerable.Repeat(ArabicWords, 40)) : string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var run = HarfBuzzShaper.Shape(face, text, 6, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight);

        var parts = SkiaDisplayListRenderer.InParts(run);

        Assert.True(parts.Count > 2);
        Assert.Equal(0f, parts[0].PenX[0]); // the part that has the first glyph is the first
        Assert.Equal(parts.Select(part => part.PenX[0]).Order(), parts.Select(part => part.PenX[0])); // and each starts further on than the one before it
        Assert.Equal(run.GlyphIds, parts.SelectMany(part => part.GlyphIds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_parts_of_a_run_have_the_positions_that_the_run_has_to_the_bit(bool rightToLeft)
    {
        using var face = rightToLeft ? TestFonts.Arabic() : TestFonts.Latin();
        var text = rightToLeft ? string.Concat(Enumerable.Repeat(ArabicWords, 40)) : string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var run = HarfBuzzShaper.Shape(face, text, 16.19f, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight);

        var parts = SkiaDisplayListRenderer.InParts(run);

        // Put together, the parts are the run: what a part is drawn at is where the run is drawn, with no sum of a position and where the part begins between.
        Assert.True(parts.Count > 2);
        Assert.Equal(run.X.Select(BitConverter.SingleToInt32Bits), parts.SelectMany(part => part.X).Select(BitConverter.SingleToInt32Bits));
        Assert.Equal(run.Y.Select(BitConverter.SingleToInt32Bits), parts.SelectMany(part => part.Y).Select(BitConverter.SingleToInt32Bits));
        Assert.Equal(run.PenX.Select(BitConverter.SingleToInt32Bits), parts.SelectMany(part => part.PenX).Select(BitConverter.SingleToInt32Bits));
        Assert.Equal(run.GlyphIds, parts.SelectMany(part => part.GlyphIds));
        Assert.Equal(run.Clusters.Length, parts.Sum(part => part.Clusters.Length));
    }

    // ---- a run whose clusters are out of order ------------------------------------------------------------------------------

    // The run in the order of the other direction: its glyphs and what goes with them the other way round, its clusters going down as those of a run
    // that goes from right to left do.
    private static GlyphRun AsRightToLeft(GlyphRun run) => run with
    {
        Direction = RunDirection.RightToLeft,
        GlyphIds = Backwards(run.GlyphIds),
        X = Backwards(run.X),
        Y = Backwards(run.Y),
        Clusters = Backwards(run.Clusters),
        AdvancesFixed = Backwards(run.AdvancesFixed),
        UnsafeToBreak = Backwards(run.UnsafeToBreak),
        PenX = Backwards(run.PenX),
    };

    private static T[] Backwards<T>(T[] values)
    {
        var copy = (T[])values.Clone();
        Array.Reverse(copy);
        return copy;
    }

    // The clusters of two glyphs next to each other the wrong way round.
    private static GlyphRun WithClustersSwapped(GlyphRun run, int at)
    {
        var clusters = (uint[])run.Clusters.Clone();
        (clusters[at - 1], clusters[at]) = (clusters[at], clusters[at - 1]);
        return run with { Clusters = clusters };
    }

    // A PDF of one page that the draw is made on.
    private static byte[] PdfOf(float width, float height, Action<SKCanvas> draw)
    {
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream, SKDocumentPdfMetadata.Default))
        {
            draw(document.BeginPage(width, height));
            document.EndPage();
            document.Close();
        }

        return stream.ToArray();
    }

    // A run that is longer than the page: the drawing library leaves out the glyphs that are not on the page, one by one, whether it is given the run whole or
    // in parts, so the text that is read back from the file is the same, and is not the whole text of the run. (The picture is the same too, which is
    // checked above; the bytes of the file are not: a part is a piece of text of its own, so the content has another grouping.)
    [Theory]
    [InlineData(false, 1000)] // the parts that begin after the edge of the page are wholly off it
    [InlineData(false, 2500)] // the edge is in the second part
    [InlineData(true, 1000)]
    [InlineData(true, 2500)]
    public void A_run_that_goes_past_the_edge_of_the_page_has_the_same_text_in_the_file_in_parts_and_whole(bool rightToLeft, int pageWidth)
    {
        using var face = rightToLeft ? TestFonts.Arabic() : TestFonts.Latin();
        var text = rightToLeft
            ? string.Concat(Enumerable.Repeat("\u0634\u0631\u0643\u0629 \u0627\u0644\u0646\u0648\u0631 ", 600)).TrimEnd()
            : string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var run = HarfBuzzShaper.Shape(face, text, 14, rightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight);
        Assert.True(run.Advance > pageWidth + (2 * SkiaDisplayListRenderer.MaxGlyphsPerDraw)); // well over the edge, by more than a part
        Assert.True(run.GlyphIds.Length > 2 * SkiaDisplayListRenderer.MaxGlyphsPerDraw);
        Assert.True(SkiaDisplayListRenderer.InParts(run).Count > 2);

        var whole = LogicalTextReader.Read(DrawnWhole(face, run, pageWidth));
        var inParts = LogicalTextReader.Read(DrawnInTheList(face, run, pageWidth));

        Assert.Equal(whole, inParts);
        Assert.NotEqual(text, inParts); // what is not on the page is not in the file, in either way
        Assert.True(inParts.Length > 20, "what is on the page is");
    }

    // A run is cut into parts at the places where a cluster begins, which the clusters say where they are only if they are in the order that the
    // shaper gives them in: up in a run that goes from left to right, down in one that goes from right to left. A run in another order has no place
    // that is known to be one, wherever the disorder is (also inside what would be a part), and is drawn whole, however long it is: slowly, and right.
    [Theory]
    [InlineData(false, 100)] // the disorder is inside what would be the first part
    [InlineData(false, 256)] // it is where the first part would end
    [InlineData(false, 400)]
    [InlineData(true, 100)]
    [InlineData(true, 256)]
    [InlineData(true, 400)]
    public void A_long_run_with_two_clusters_the_wrong_way_round_is_drawn_whole(bool rightToLeft, int at)
    {
        using var face = TestFonts.Latin();
        var inOrder = LongRun(face, rightToLeft);
        var run = WithClustersSwapped(inOrder, at);

        // The control: the same run with its clusters in order is cut into parts.
        Assert.True(SkiaDisplayListRenderer.InParts(inOrder).Count > 2);

        // The run is one part, as it is, where it is.
        Assert.Same(run, Assert.Single(SkiaDisplayListRenderer.InParts(run)));

        // What the drawing of the display list makes of it is what the painter makes of the whole run, to the byte.
        Assert.Equal(DrawnWhole(face, run), DrawnInTheList(face, run));
    }

    // The clusters of a run all go against its direction (up in a run that is to go from right to left, down in one that is to go from left to right):
    // the run is not cut, and what Skia reads in the clusters is a text that goes the other way, which it writes so that it is read back in order.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_run_whose_clusters_go_against_its_direction_is_drawn_whole_and_reads_back_in_order(bool clustersGoDown)
    {
        using var face = TestFonts.Latin();
        var text = string.Concat(Enumerable.Repeat("abcdefghij", 60));
        var inOrder = LongRun(face, rightToLeft: clustersGoDown);

        // The glyphs and the clusters are those of a run that goes one way; the run says that it goes the other.
        var run = inOrder with { Direction = clustersGoDown ? RunDirection.LeftToRight : RunDirection.RightToLeft };

        Assert.Same(run, Assert.Single(SkiaDisplayListRenderer.InParts(run)));
        var drawn = DrawnInTheList(face, run);
        Assert.Equal(DrawnWhole(face, run), drawn);
        Assert.Equal(text, LogicalTextReader.Read(drawn));
        Assert.Equal(text, LogicalTextReader.Read(DrawnInTheList(face, inOrder))); // as that of the run in order is, which is drawn in parts
    }

    [Fact]
    public void A_run_whose_arrays_do_not_agree_is_not_cut()
    {
        using var face = TestFonts.Latin();
        var run = LongRun(face, rightToLeft: false);

        // The painter says what is wrong with such a run; cutting it is not the place to find out, and not a place to fail with a message about parts.
        foreach (var broken in new[]
        {
            run with { X = run.X[1..] },
            run with { Y = run.Y[1..] },
            run with { PenX = run.PenX[1..] },
            run with { AdvancesFixed = run.AdvancesFixed[1..] },
            run with { UnsafeToBreak = run.UnsafeToBreak[1..] },
            run with { Clusters = run.Clusters[1..] },
        })
        {
            Assert.Same(broken, Assert.Single(SkiaDisplayListRenderer.InParts(broken)));
        }

        // A cluster outside the text is as little a place to cut (the last one is, so the order of the clusters is not what is wrong with it).
        var clusters = (uint[])run.Clusters.Clone();
        clusters[^1] = (uint)run.Utf8Text.Length;
        var outside = run with { Clusters = clusters };
        Assert.Same(outside, Assert.Single(SkiaDisplayListRenderer.InParts(outside)));
    }

    // The run of "abcdefghij" 60 times: 600 glyphs, one for each character, each its own cluster, in 6 pt so that the page of 4000 pt holds them all;
    // for a run that goes from right to left the glyphs are the other way round and the clusters go down.
    private static GlyphRun LongRun(FontFace face, bool rightToLeft)
    {
        var run = HarfBuzzShaper.Shape(face, string.Concat(Enumerable.Repeat("abcdefghij", 60)), 6, RunDirection.LeftToRight);
        Assert.Equal(600, run.GlyphIds.Length);
        return rightToLeft ? AsRightToLeft(run) : run;
    }

    // The run on a page of the given width (4000 pt holds the runs of the tests above), drawn as the display list is drawn, which cuts it into parts if it can be.
    // The parts of the page of a file are in the order of the text, as the PDF writer draws them.
    private static byte[] DrawnInTheList(FontFace face, GlyphRun run, int pageWidth = 4000, PartOrder order = PartOrder.Text)
    {
        var list = new DisplayList(pageWidth * 64, 40 * 64, [new GlyphRunItem(run, 10 * 64, 25 * 64, Black)]);
        using var cache = new SkiaTypefaceCache([list], subset: true);
        return PdfOf(pageWidth, 40, canvas => SkiaDisplayListRenderer.Draw(canvas, list, cache, order));
    }

    // The same run drawn whole by the painter.
    private static byte[] DrawnWhole(FontFace face, GlyphRun run, int pageWidth = 4000)
    {
        var list = new DisplayList(pageWidth * 64, 40 * 64, [new GlyphRunItem(run, 10 * 64, 25 * 64, Black)]);
        using var cache = new SkiaTypefaceCache([list], subset: true);
        return PdfOf(pageWidth, 40, canvas => SkiaGlyphRunPainter.Draw(canvas, run, cache.Get(face), 10, 25, SKColors.Black, cache.BlankGlyph(face)));
    }

    [Fact]
    public void Draw_refuses_unknown_items_and_missing_arguments()
    {
        using var face = TestFonts.Latin();
        var list = ListOf((face, "Alpha"));
        using var cache = new SkiaTypefaceCache([list], subset: false);
        using var bitmap = new SKBitmap(300, 100);
        using var canvas = new SKCanvas(bitmap);

        Assert.Throws<ArgumentNullException>(() => SkiaDisplayListRenderer.Draw(null!, list, cache, PartOrder.Glyphs));
        Assert.Throws<ArgumentNullException>(() => SkiaDisplayListRenderer.Draw(canvas, null!, cache, PartOrder.Glyphs));
        Assert.Throws<ArgumentNullException>(() => SkiaDisplayListRenderer.Draw(canvas, list, null!, PartOrder.Glyphs));
        Assert.Throws<NotSupportedException>(() => SkiaDisplayListRenderer.Draw(canvas, new DisplayList(64, 64, [new StrangeItem()]), cache, PartOrder.Glyphs));
        Assert.Equal("partOrder", Assert.Throws<ArgumentOutOfRangeException>(() => SkiaDisplayListRenderer.Draw(canvas, list, cache, (PartOrder)99)).ParamName);
    }

    private sealed record StrangeItem : DisplayItem;
}
