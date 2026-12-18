using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Gate;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Fonts;

/// <summary>
/// The memory that a font file takes. A file that holds several faces (a font collection) is copied once, however many faces it lists:
/// its faces read the same bytes. The copy is pinned where HarfBuzz reads it until the last of the faces has let go of it, and not before.
/// </summary>
public class FontFileSharingTests
{
    private const string Regular = "NotoSans-Regular.ttf";
    private const string Bold = "NotoSans-Bold.ttf";
    private const string Arabic = "NotoSansArabic-Regular.ttf";

    // ---- How much memory a file takes ----

    // A file lists its faces in a header that the file itself writes, and a face costs four bytes there: a file that lists the most
    // faces that are allowed (and that gives every one of them the same, valid table directory) is cheap to make and has to be cheap to
    // register. The copy of the file is what it costs (the font is 600 KB), so what is allocated while the faces are registered is what
    // is measured: the copy, and the objects of the faces, which are small. A copy for each face would be 256 times the file.
    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(FontCollection.MaxFacesPerFile)]
    public void A_collection_file_is_copied_once_whatever_the_number_of_faces_that_it_lists(int faceCount)
    {
        var file = TestFonts.BuildTrueTypeCollectionOfOneFace(TestFonts.Bytes(Regular), faceCount);
        using (var warmUp = new FontCollection())
        {
            warmUp.Add(file); // what is loaded or made once, by the first use of the native libraries, is not what is measured
        }

        using var fonts = new FontCollection();
        var before = GC.GetAllocatedBytesForCurrentThread();
        fonts.Add(file);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var copies = (double)allocated / file.Length;
        Assert.True(
            allocated < 2L * file.Length,
            $"A file of {file.Length} bytes with {faceCount} faces took {allocated} bytes to register: {copies:F1} times its size. One copy of it is 1 time.");
    }

    // The faces of one file are one copy of it in memory, and not a copy each: they refer to the same array.
    [Fact]
    public void The_faces_of_one_collection_file_read_the_same_bytes()
    {
        var file = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Bold), TestFonts.Bytes(Arabic));
        using var fonts = new FontCollection();
        fonts.Add(file);
        var matcher = fonts.Matcher;

        var arrays = new[]
        {
            ArrayOf(matcher.Match("Noto Sans", 400, false, out _)!),
            ArrayOf(matcher.Match("Noto Sans", 700, false, out _)!),
            ArrayOf(matcher.Match("Noto Sans Arabic", 400, false, out _)!),
        };

        Assert.All(arrays, array => Assert.Same(arrays[0], array));
        Assert.Equal(file, arrays[0]); // it is a copy of the file ...
        Assert.NotSame(file, arrays[0]); // ... and not the array of the caller
    }

    // ---- When the copy is released ----

    // The faces of a file are disposed one by one (the collection disposes the faces it ignores at once, and the others when it is
    // disposed). A copy that each face freed for itself would leave the last face reading memory that is free; a count that is too high
    // would never release it.
    [Fact]
    public void The_copy_of_a_file_is_released_with_the_last_face_that_was_loaded_from_it()
    {
        var file = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Bold));
        var faces = new List<FontFace>();
        FontCollection.LoadFaces(file, faces);
        var source = faces[0].Source;
        Assert.Same(source, faces[1].Source);
        Assert.True(source.IsPinned);

        faces[0].Dispose();

        Assert.True(source.IsPinned); // the other face reads it
        Assert.True(faces[1].TryGetGlyph('A', out var glyph));
        Assert.NotEqual(0u, glyph);

        faces[1].Dispose();

        Assert.False(source.IsPinned);
        Assert.Equal(file, faces[1].Data.ToArray()); // an array, which can be read when the face is gone
    }

    [Fact]
    public void A_face_that_was_loaded_from_bytes_releases_its_copy_when_it_is_disposed()
    {
        var face = TestFonts.Latin();
        var source = face.Source;
        Assert.True(source.IsPinned);

        face.Dispose();

        Assert.False(source.IsPinned);
    }

    [Fact]
    public void Disposing_the_collection_releases_the_copy_of_every_file()
    {
        var fonts = new FontCollection();
        fonts.Add(TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Bold)));
        fonts.Add(TestFonts.Bytes(Arabic));
        var matcher = fonts.Matcher;
        var sources = new[]
        {
            matcher.Match("Noto Sans", 400, false, out _)!.Source,
            matcher.Match("Noto Sans", 700, false, out _)!.Source,
            matcher.Match("Noto Sans Arabic", 400, false, out _)!.Source,
        };
        Assert.Equal(2, sources.Distinct().Count()); // the collection file, and the file of one face
        Assert.All(sources, source => Assert.True(source.IsPinned));

        fonts.Dispose();

        Assert.All(sources, source => Assert.False(source.IsPinned));
    }

    // A collection that lists a face five times has one of them registered: the other four are ignored and disposed while the faces are
    // registered, when the one that stays has not been used yet. Its copy has to be where it was and has to be released at the end: the
    // four did not free it for the one that stays, and did not keep it for ever.
    [Fact]
    public void The_faces_that_are_ignored_as_duplicates_neither_free_the_copy_of_the_face_that_stays_nor_keep_it()
    {
        var file = TestFonts.BuildTrueTypeCollectionOfOneFace(TestFonts.Bytes(Regular), 5);
        var fonts = new FontCollection();

        OrdinalAssert.Equal(["Noto Sans"], fonts.Add(file));

        var face = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;
        var source = face.Source;
        Assert.True(source.IsPinned);

        fonts.Dispose();

        Assert.False(source.IsPinned);
    }

    // The failure that a free copy would be (HarfBuzz reading memory that is free) is not one that a test can show without a crash on the
    // machine that is lucky, so the read is done after a collection that moves what it may and memory that is written over what it freed.
    [Fact]
    public void The_face_that_stays_reads_correctly_when_the_faces_ignored_beside_it_are_gone_and_memory_has_moved()
    {
        using var reference = TestFonts.Latin();
        var expected = HarfBuzzShaper.Shape(reference, TestText.Turkish, 12, RunDirection.LeftToRight);

        var file = TestFonts.BuildTrueTypeCollectionOfOneFace(TestFonts.Bytes(Regular), 5);
        using var fonts = new FontCollection();
        fonts.Add(file);
        var face = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;
        Assert.True(face.Source.IsPinned);

        var reused = new List<byte[]>();
        FontFaceTests.CollectAndReuseMemory(file.Length, reused);
        var run = HarfBuzzShaper.Shape(face, TestText.Turkish, 12, RunDirection.LeftToRight);
        GC.KeepAlive(reused);

        Assert.Equal(expected.GlyphIds, run.GlyphIds);
        Assert.Equal(expected.X, run.X);
        Assert.Equal(expected.Advance, run.Advance);
    }

    // The collection is disposed while a face of it is in use (a layout or a save that is running): that face keeps its native objects until
    // the use ends (FontFace.Acquire), so the copy that they read stays too, though the other face of the file has been destroyed.
    [Fact]
    public void The_copy_of_a_file_stays_while_a_face_of_it_is_in_use_when_the_collection_is_disposed()
    {
        var fonts = new FontCollection();
        fonts.Add(TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Arabic)));
        var matcher = fonts.Matcher;
        var latin = matcher.Match("Noto Sans", 400, false, out _)!;
        var arabic = matcher.Match("Noto Sans Arabic", 400, false, out _)!;
        var source = latin.Source;

        using (var lease = latin.Acquire())
        {
            fonts.Dispose();

            Assert.Throws<ObjectDisposedException>(() => arabic.Acquire()); // destroyed with the collection
            Assert.True(source.IsPinned);
            Assert.True(lease.HbFont.TryGetGlyph('A', out _));
        }

        Assert.False(source.IsPinned);
    }

    // A face that cannot be loaded gives back what it took of the file, so that the copy is released when the code that made it is done.
    [Fact]
    public void A_face_that_cannot_be_loaded_leaves_no_hold_on_the_file()
    {
        var font = TestFonts.Bytes(Regular);
        var maxp = TestFonts.TableRange(font, "maxp").Offset;
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(maxp + 4), 0); // numGlyphs follows the 4-byte version: HarfBuzz finds no glyphs
        var file = FontFile.Copy(font);

        var ex = Assert.Throws<HattatFontException>(() => FontFace.Load(file, 0));
        Assert.Equal("The font has no glyphs.", ex.Message); // the failure is the one of the loader, after the hold was taken
        Assert.True(file.IsPinned); // the code that made the file still holds it

        file.Dispose();

        Assert.False(file.IsPinned);
    }

    [Fact]
    public void A_face_index_outside_the_file_leaves_no_hold_on_the_file()
    {
        var file = FontFile.Copy(TestFonts.Bytes(Regular));

        Assert.Throws<HattatFontException>(() => FontFace.Load(file, 1));
        file.Dispose();

        Assert.False(file.IsPinned);
    }

    // The code that made a file gives its hold back once: a second Dispose does not give back the hold of a face.
    [Fact]
    public void Disposing_the_code_that_made_the_file_twice_does_not_give_back_the_hold_of_a_face()
    {
        var file = FontFile.Copy(TestFonts.Bytes(Regular));
        var face = FontFace.Load(file, 0);

        file.Dispose();
        file.Dispose();

        Assert.True(file.IsPinned);
        Assert.True(face.TryGetGlyph('A', out _));

        face.Dispose();

        Assert.False(file.IsPinned);
    }

    [Fact]
    public void A_file_that_has_been_released_cannot_be_held_again()
    {
        var file = FontFile.Copy(TestFonts.Bytes(Regular));
        file.Dispose();

        Assert.Throws<ObjectDisposedException>(() => FontFace.Load(file, 0));
        Assert.Throws<ObjectDisposedException>(() => file.Retain());
    }

    private static byte[] ArrayOf(FontFace face)
    {
        Assert.True(MemoryMarshal.TryGetArray(face.Data, out var segment), "The bytes of the face are not in an array.");
        Assert.Equal(0, segment.Offset);
        Assert.Equal(segment.Array!.Length, segment.Count); // the whole array is the file
        return segment.Array;
    }
}
