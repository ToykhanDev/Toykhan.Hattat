using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Fonts;

public class FontCollectionTests
{
    private const string Regular = "NotoSans-Regular.ttf";
    private const string Bold = "NotoSans-Bold.ttf";
    private const string Italic = "NotoSans-Italic.ttf";
    private const string Variable = "HattatTestVariable.ttf";
    private const string Arabic = "NotoSansArabic-Regular.ttf";
    private const string Cjk = "HattatTestCJK-Regular.otf";
    private const string DejaVu = "DejaVuSans.ttf";

    // The CJK test font is named "Noto Sans CJK SC" in its name table; "HattatTestCJK" is only the name of the file.
    private const string CjkFamily = "Noto Sans CJK SC";

    // ---- Registration and matching ----

    [Fact]
    public void Add_returns_the_family_name()
    {
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(TestFonts.Bytes(Regular)));
        OrdinalAssert.Equal(new[] { "DejaVu Sans" }, fonts.Add(TestFonts.Bytes(DejaVu)));
    }

    [Fact]
    public void Families_are_listed_once_in_the_order_of_registration()
    {
        using var fonts = new FontCollection();
        Assert.Empty(fonts.Families);

        fonts.Add(TestFonts.Bytes(Regular));
        fonts.Add(TestFonts.Bytes(Arabic));
        fonts.Add(TestFonts.Bytes(Bold)); // another face of a family that is already there
        fonts.Add(TestFonts.Bytes(DejaVu));

        OrdinalAssert.Equal(new[] { "Noto Sans", "Noto Sans Arabic", "DejaVu Sans" }, fonts.Families);
    }

    [Fact]
    public void Exact_weight_is_matched()
    {
        using var fonts = Collection(Regular, Bold);
        var matcher = fonts.Matcher;

        var bold = matcher.Match("Noto Sans", 700, false, out var substituted);
        Assert.Equal(700, Describe(bold).Weight);
        Assert.False(substituted);

        var regular = matcher.Match("Noto Sans", 400, false, out substituted);
        Assert.Equal(400, Describe(regular).Weight);
        Assert.False(substituted);
    }

    // Only Regular (400) and Bold (700) are registered: the nearest weight is used, a tie goes to the heavier face.
    [Theory]
    [InlineData(1, 400)]
    [InlineData(300, 400)]
    [InlineData(450, 400)]
    [InlineData(500, 400)] // 100 from Regular, 200 from Bold
    [InlineData(549, 400)]
    [InlineData(550, 700)] // 150 from both
    [InlineData(551, 700)]
    [InlineData(600, 700)] // 200 from Regular, 100 from Bold
    [InlineData(900, 700)]
    [InlineData(1000, 700)]
    public void Nearest_weight_is_used_and_flagged(int requested, int expected)
    {
        using var fonts = Collection(Regular, Bold);

        var face = fonts.Matcher.Match("Noto Sans", requested, false, out var substituted);

        Assert.Equal(expected, Describe(face).Weight);
        Assert.True(substituted);
    }

    [Theory]
    [InlineData(400, 400)]
    [InlineData(700, 700)]
    [InlineData(550, 700)] // the weight rule applies as well
    public void Italic_falls_back_to_upright_and_is_flagged(int weight, int expectedWeight)
    {
        using var fonts = Collection(Regular, Bold);

        var face = fonts.Matcher.Match("Noto Sans", weight, true, out var substituted);

        var metadata = Describe(face);
        Assert.False(metadata.Italic); // a face of the family, not a slanted copy of one
        Assert.Equal(expectedWeight, metadata.Weight);
        Assert.True(substituted);
    }

    [Fact]
    public void Upright_falls_back_to_italic_and_is_flagged()
    {
        using var fonts = Collection(Italic);

        var face = fonts.Matcher.Match("Noto Sans", 400, false, out var substituted);

        Assert.True(Describe(face).Italic);
        Assert.True(substituted);
    }

    // The same style comes first, the nearest weight second.
    [Theory]
    [InlineData(400, false, 400, false, false)]
    [InlineData(700, false, 700, false, false)]
    [InlineData(400, true, 400, true, false)]
    [InlineData(700, true, 400, true, true)] // the italic face of weight 400, not the upright bold one
    public void The_same_style_is_preferred_to_the_nearer_weight(int weight, bool italic, int expectedWeight, bool expectedItalic, bool expectedSubstituted)
    {
        using var fonts = Collection(Regular, Bold, Italic);

        var face = fonts.Matcher.Match("Noto Sans", weight, italic, out var substituted);

        var metadata = Describe(face);
        Assert.Equal(expectedWeight, metadata.Weight);
        Assert.Equal(expectedItalic, metadata.Italic);
        Assert.Equal(expectedSubstituted, substituted);
    }

    [Fact]
    public void An_unregistered_family_is_not_matched()
    {
        using var fonts = Collection(Regular);

        Assert.Null(fonts.Matcher.Match("Noto Serif", 400, false, out var substituted));
        Assert.False(substituted);
    }

    // In Turkish the capital of "i" is the dotted "İ" and the lower case of "I" is the dotless "ı", so a comparison that follows
    // the culture takes "ARABIC" for another word than "Arabic". The culture of the thread must not matter, whether it is Turkish
    // when the collection is set up, when it is used, or both.
    [Theory]
    [InlineData("invariant", "invariant")]
    [InlineData("invariant", "tr-TR")]
    [InlineData("tr-TR", "invariant")]
    [InlineData("tr-TR", "tr-TR")]
    public void Family_lookup_ignores_case_and_culture(string setUpCulture, string useCulture)
    {
        string[] names = ["Noto Sans", "NOTO SANS", "noto sans", "Noto Sans Arabic", "NOTO SANS ARABIC", "noto sans arabic"];
        using var fonts = InCulture(setUpCulture, () => Collection(Regular, Arabic));
        var matcher = InCulture(setUpCulture, () => fonts.Matcher);

        InCulture(useCulture, () =>
        {
            foreach (var name in names)
            {
                Assert.NotNull(matcher.Match(name, 400, false, out _));
                Assert.NotNull(matcher.Resolve(name, 400, false, ' ', out _));
                matcher.MatchPrimary(name, 400, false, out var familyFound, out _);
                Assert.True(familyFound);
            }
        });
    }

    // The same for registering: the Arabic family has an "i" in its name, and its second face is spelled in capitals.
    [Theory]
    [InlineData("invariant")]
    [InlineData("tr-TR")]
    public void Families_that_differ_only_in_case_are_one_family_with_the_first_spelling(string cultureName)
    {
        var arabicBold = TestFonts.Bytes(Arabic);
        UpperCaseFamilyName(arabicBold);
        BinaryPrimitives.WriteUInt16BigEndian(arabicBold.AsSpan(TestFonts.TableRange(arabicBold, "OS/2").Offset + 4), 700); // usWeightClass

        InCulture(cultureName, () =>
        {
            using var fonts = new FontCollection();
            fonts.Add(TestFonts.Bytes(Arabic));

            OrdinalAssert.Equal(new[] { "Noto Sans Arabic" }, fonts.Add(arabicBold)); // named as the family is listed
            OrdinalAssert.Equal(new[] { "Noto Sans Arabic" }, fonts.Families);

            fonts.SetFallback("NOTO SANS ARABIC");
            OrdinalAssert.Equal(new[] { "Noto Sans Arabic" }, fonts.Fallback);
            Assert.Equal(700, Describe(fonts.Matcher.Match("noto sans arabic", 700, false, out _)).Weight);
        });
    }

    [Fact]
    public void Fallback_resolves_per_code_point()
    {
        using var fonts = Collection(Regular, Arabic, Cjk);
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic", CjkFamily);
        var matcher = fonts.Matcher;

        Assert.Equal("Noto Sans", Family(matcher.Resolve("Noto Sans", 400, false, 'A', out var substituted)));
        Assert.False(substituted);
        Assert.Equal("Noto Sans Arabic", Family(matcher.Resolve("Noto Sans", 400, false, 0x0634, out substituted))); // SHEEN
        Assert.False(substituted);
        Assert.Equal(CjkFamily, Family(matcher.Resolve("Noto Sans", 400, false, 0x4E2D, out substituted))); // the ideograph for "middle"
        Assert.False(substituted);
        Assert.Null(matcher.Resolve("Noto Sans", 400, false, 0x1F600, out substituted)); // an emoji: no registered font has it
        Assert.False(substituted);
    }

    [Fact]
    public void The_requested_family_is_tried_before_the_fallback_chain()
    {
        using var fonts = Collection(Regular, Arabic, Cjk);
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic", CjkFamily);

        // The CJK font has the Latin letters too, but the chain would give Noto Sans.
        Assert.Equal(CjkFamily, Family(fonts.Matcher.Resolve(CjkFamily, 400, false, 'A', out _)));
    }

    [Fact]
    public void An_unregistered_family_goes_straight_to_the_fallback_chain()
    {
        using var fonts = Collection(Regular, Arabic);
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");
        var matcher = fonts.Matcher;

        Assert.Equal("Noto Sans", Family(matcher.Resolve("No such family", 400, false, 'A', out _)));
        Assert.Equal("Noto Sans Arabic", Family(matcher.Resolve("No such family", 400, false, 0x0634, out _)));
    }

    [Fact]
    public void Without_a_fallback_chain_only_the_requested_family_is_used()
    {
        using var fonts = Collection(Regular, Arabic);
        var matcher = fonts.Matcher;

        Assert.Equal("Noto Sans", Family(matcher.Resolve("Noto Sans", 400, false, 'A', out _)));
        Assert.Null(matcher.Resolve("Noto Sans", 400, false, 0x0634, out _));
        Assert.Null(matcher.Resolve("No such family", 400, false, 'A', out _));
    }

    [Fact]
    public void Every_family_of_the_chain_gets_the_same_weight_and_style_matching()
    {
        using var fonts = Collection(Regular, Bold, Arabic); // the Arabic font has no bold face
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");
        var matcher = fonts.Matcher;

        var latin = matcher.Resolve("Noto Sans", 700, false, 'A', out var substituted);
        Assert.Equal(700, Describe(latin).Weight);
        Assert.False(substituted);

        var arabic = matcher.Resolve("Noto Sans", 700, false, 0x0634, out substituted);
        Assert.Equal("Noto Sans Arabic", Family(arabic));
        Assert.Equal(400, Describe(arabic).Weight);
        Assert.True(substituted); // the weight was not available in the family that has the letter
    }

    // ---- Fallback chain ----

    [Fact]
    public void SetFallback_keeps_the_order_and_names_the_families_as_registered()
    {
        using var fonts = Collection(Regular, Arabic, Cjk);
        Assert.Empty(fonts.Fallback);

        fonts.SetFallback("noto sans cjk sc", "NOTO SANS ARABIC", "Noto Sans");

        OrdinalAssert.Equal(new[] { CjkFamily, "Noto Sans Arabic", "Noto Sans" }, fonts.Fallback);
    }

    [Fact]
    public void SetFallback_replaces_the_chain_and_drops_repeated_families()
    {
        using var fonts = Collection(Regular, Arabic);
        fonts.SetFallback("Noto Sans", "NOTO SANS", "Noto Sans Arabic", "Noto Sans");
        OrdinalAssert.Equal(new[] { "Noto Sans", "Noto Sans Arabic" }, fonts.Fallback);

        fonts.SetFallback("Noto Sans Arabic");
        OrdinalAssert.Equal(new[] { "Noto Sans Arabic" }, fonts.Fallback);

        fonts.SetFallback();
        Assert.Empty(fonts.Fallback);
    }

    [Fact]
    public void SetFallback_rejects_unknown_family()
    {
        using var fonts = Collection(Regular);
        fonts.SetFallback("Noto Sans");

        var ex = Assert.Throws<ArgumentException>(() => fonts.SetFallback("Noto Sans", "Inter Display"));

        Assert.Contains("Inter Display", ex.Message, StringComparison.Ordinal);
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Fallback); // the chain that was set is still there
    }

    [Fact]
    public void SetFallback_rejects_null()
    {
        using var fonts = Collection(Regular);

        Assert.Throws<ArgumentNullException>(() => fonts.SetFallback(null!));
        Assert.Throws<ArgumentException>(() => fonts.SetFallback("Noto Sans", null!));
        Assert.Empty(fonts.Fallback);
    }

    [Fact]
    public void Families_and_Fallback_are_snapshots_that_cannot_be_changed()
    {
        using var fonts = Collection(Regular);
        fonts.SetFallback("Noto Sans");
        var families = fonts.Families;
        var fallback = fonts.Fallback;

        Assert.Throws<NotSupportedException>(() => ((IList<string>)families).Add("Another"));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)fallback)[0] = "Another");

        fonts.Add(TestFonts.Bytes(Arabic));
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");
        OrdinalAssert.Equal(new[] { "Noto Sans" }, families); // what was read earlier does not change under the reader
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fallback);
        OrdinalAssert.Equal(new[] { "Noto Sans", "Noto Sans Arabic" }, fonts.Families);
        OrdinalAssert.Equal(new[] { "Noto Sans", "Noto Sans Arabic" }, fonts.Fallback);
    }

    // ---- What Add accepts ----

    // The same file twice is one registration: the second Add finds the family, weight and style taken and ignores the
    // face; it registers nothing, so it names no family.
    [Fact]
    public void The_same_file_added_twice_is_ignored()
    {
        using var fonts = new FontCollection();
        var bytes = TestFonts.Bytes(Regular);

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(bytes));
        Assert.Empty(fonts.Add(bytes));
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families);
    }

    [Theory]
    [InlineData(Regular, Variable, false)]
    [InlineData(Variable, Regular, true)]
    public void The_first_face_stays_when_another_file_has_the_same_family_weight_and_style(string first, string second, bool firstIsVariable)
    {
        using var fonts = new FontCollection();
        fonts.Add(TestFonts.Bytes(first));

        Assert.Empty(fonts.Add(TestFonts.Bytes(second))); // Noto Sans, 400, upright in both files

        var face = fonts.Matcher.Match("Noto Sans", 400, false, out var substituted);
        Assert.NotNull(face);
        Assert.False(substituted);
        Assert.Equal(firstIsVariable, fonts.Matcher.IsVariable(face));
        Assert.True(face.Data.Span.SequenceEqual(TestFonts.Bytes(first)));
    }

    [Fact]
    public void A_variable_font_is_registered_at_its_default_instance()
    {
        using var fonts = Collection(Variable);
        var matcher = fonts.Matcher;

        var exact = matcher.Match("Noto Sans", 400, false, out var substituted);
        Assert.True(matcher.IsVariable(exact!));
        Assert.False(substituted);

        // No other instance of the font is chosen: a bold request is answered with the default instance and flagged.
        var bold = matcher.Match("Noto Sans", 700, false, out substituted);
        Assert.Same(exact, bold);
        Assert.True(substituted);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("eight bytes")]
    [InlineData("truncated font")]
    [InlineData("not a font header")]
    public void Add_rejects_non_font_data(string kind)
    {
        var data = NonFontData(kind);
        using var fonts = Collection(Regular);
        var before = fonts.Families.ToArray();

        Assert.Throws<HattatFontException>(() => fonts.Add(data));
        Assert.Throws<HattatFontException>(() => fonts.Add(new MemoryStream(data)));

        OrdinalAssert.Equal(before, fonts.Families); // the collection is as it was
        OrdinalAssert.Equal(new[] { "DejaVu Sans" }, fonts.Add(TestFonts.Bytes(DejaVu))); // and still takes a font
    }

    [Fact]
    public void A_collection_file_with_a_damaged_second_face_registers_nothing()
    {
        var damaged = TestFonts.Bytes(DejaVu);
        BinaryPrimitives.WriteUInt32BigEndian(damaged.AsSpan(TestFonts.TableRange(damaged, "head").Offset + 12), 0); // the magic number of 'head'
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), damaged);
        using var fonts = new FontCollection();

        Assert.Throws<HattatFontException>(() => fonts.Add(collection));

        Assert.Empty(fonts.Families);
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(TestFonts.Bytes(Regular)));
    }

    // Either every face of a file is loaded or none is kept: the faces that were loaded before a failure are released.
    [Theory]
    [InlineData(1)] // the second face cannot be loaded: its 'head' table has no magic number
    [InlineData(2)] // the second face loads, but its family cannot be read: it has no 'name' table
    public void The_faces_loaded_before_a_failure_are_released(int loadedFaces)
    {
        var second = TestFonts.Bytes(DejaVu);
        if (loadedFaces == 1)
        {
            BinaryPrimitives.WriteUInt32BigEndian(second.AsSpan(TestFonts.TableRange(second, "head").Offset + 12), 0); // the magic number of 'head'
        }
        else
        {
            Encoding.ASCII.GetBytes("nama", second.AsSpan(TestFonts.DirectoryRecord(second, "name"), 4)); // no 'name' table; the directory stays in order
        }

        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), second);
        var faces = new List<FontFace>();

        Assert.Throws<HattatFontException>(() => FontCollection.LoadFaces(collection, faces));

        Assert.Equal(loadedFaces, faces.Count);
        foreach (var face in faces)
        {
            Assert.Throws<ObjectDisposedException>(() => face.Acquire());
            Assert.False(face.Source.IsPinned); // the copy of the file that the faces shared is released with the last of them
        }
    }

    // The face count is read from the file, which cannot be trusted: every face is a copy of the whole file.
    [Fact]
    public void A_collection_file_that_lists_too_many_faces_is_rejected()
    {
        using var fonts = new FontCollection();

        var tooMany = Assert.Throws<HattatFontException>(() => fonts.Add(CollectionHeader(FontCollection.MaxFacesPerFile + 1, 12 + (4 * (FontCollection.MaxFacesPerFile + 1)))));
        Assert.Contains("at most", tooMany.Message, StringComparison.Ordinal);
        Assert.Contains((FontCollection.MaxFacesPerFile + 1).ToString(CultureInfo.InvariantCulture), tooMany.Message, StringComparison.Ordinal);

        var hostile = Assert.Throws<HattatFontException>(() => fonts.Add(CollectionHeader(uint.MaxValue, 64)));
        Assert.Contains("at most", hostile.Message, StringComparison.Ordinal);

        // The limit itself is allowed: the header is then too short for that many faces, which is another error.
        var cut = Assert.Throws<HattatFontException>(() => fonts.Add(CollectionHeader((uint)FontCollection.MaxFacesPerFile, 12)));
        Assert.DoesNotContain("at most", cut.Message, StringComparison.Ordinal);

        Assert.Throws<HattatFontException>(() => fonts.Add(CollectionHeader(0, 12)));
        Assert.Empty(fonts.Families);
    }

    [Fact]
    public void Collection_face_registers_every_face()
    {
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(DejaVu));
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans", "DejaVu Sans" }, fonts.Add(collection));

        OrdinalAssert.Equal(new[] { "Noto Sans", "DejaVu Sans" }, fonts.Families);
        Assert.Equal(1000, fonts.Matcher.Match("Noto Sans", 400, false, out _)!.UnitsPerEm);
        Assert.Equal(2048, fonts.Matcher.Match("DejaVu Sans", 400, false, out _)!.UnitsPerEm);
    }

    [Fact]
    public void The_faces_of_one_family_in_a_collection_file_are_named_once()
    {
        var collection = TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Bold));
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(collection));

        var regular = fonts.Matcher.Match("Noto Sans", 400, false, out _);
        var bold = fonts.Matcher.Match("Noto Sans", 700, false, out _);
        Assert.Equal(0, regular!.FaceIndex);
        Assert.Equal(1, bold!.FaceIndex);
    }

    [Fact]
    public void The_collection_keeps_its_own_copy_of_the_data()
    {
        var bytes = TestFonts.Bytes(Regular);
        using var fonts = new FontCollection();
        fonts.Add(bytes);
        Array.Clear(bytes);

        var face = fonts.Matcher.Match("Noto Sans", 400, false, out _);

        Assert.True(face!.Data.Span.SequenceEqual(TestFonts.Bytes(Regular)));
    }

    // ---- Streams and files ----

    [Fact]
    public void Stream_is_read_to_end_and_left_open()
    {
        using var stream = new MemoryStream(TestFonts.Bytes(Regular));
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(stream));

        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public void A_stream_is_read_from_its_current_position()
    {
        var font = TestFonts.Bytes(Regular);
        var stream = new MemoryStream();
        stream.Write([1, 2, 3, 4, 5]); // something ahead of the font, which the caller has read already
        stream.Write(font);
        stream.Position = 5;
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(stream));
    }

    [Fact]
    public void A_stream_that_returns_short_reads_is_read_completely()
    {
        using var stream = new TrickleStream(TestFonts.Bytes(Bold));
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Add(stream));

        Assert.Equal(700, Describe(fonts.Matcher.Match("Noto Sans", 700, false, out _)).Weight);
    }

    [Fact]
    public void A_stream_that_cannot_be_read_is_rejected()
    {
        var closed = new MemoryStream();
        closed.Dispose();
        using var fonts = new FontCollection();

        Assert.Throws<ArgumentNullException>(() => fonts.Add((Stream)null!));
        Assert.Throws<ArgumentException>(() => fonts.Add(closed));
    }

    [Fact]
    public void AddFile_registers_the_fonts_of_a_file()
    {
        using var fonts = new FontCollection();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.AddFile(TestFonts.FilePath(Regular)));

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families);
    }

    [Fact]
    public void AddFile_does_not_hide_file_errors_and_rejects_files_that_are_not_fonts()
    {
        using var fonts = new FontCollection();
        var missing = Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "there-is-no-such-file.ttf");

        Assert.Throws<ArgumentNullException>(() => fonts.AddFile(null!));
        Assert.Throws<ArgumentException>(() => fonts.AddFile(string.Empty));
        Assert.Throws<FileNotFoundException>(() => fonts.AddFile(missing));
        Assert.Throws<HattatFontException>(() => fonts.AddFile(TestFonts.FilePath("OFL.txt")));
        Assert.Empty(fonts.Families);
    }

    // ---- Use: freezing ----

    [Fact]
    public void Add_after_first_use_is_rejected()
    {
        using var fonts = Collection(Regular);
        fonts.SetFallback("Noto Sans");
        _ = fonts.Matcher; // what a layout does when it starts to use the collection

        Assert.Throws<InvalidOperationException>(() => fonts.Add(TestFonts.Bytes(Bold)));
        Assert.Throws<InvalidOperationException>(() => fonts.Add(new MemoryStream(TestFonts.Bytes(Bold))));
        Assert.Throws<InvalidOperationException>(() => fonts.AddFile(TestFonts.FilePath(Bold)));
        Assert.Throws<InvalidOperationException>(() => fonts.SetFallback());

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families);
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Fallback);
        Assert.Equal(400, Describe(fonts.Matcher.Match("Noto Sans", 700, false, out _)).Weight); // the Bold file did not get in
    }

    [Fact]
    public void Reading_the_lists_is_not_a_use()
    {
        using var fonts = Collection(Regular);

        _ = fonts.Families;
        _ = fonts.Fallback;

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families);
        fonts.Add(TestFonts.Bytes(Arabic));
        fonts.SetFallback("Noto Sans Arabic");
        OrdinalAssert.Equal(new[] { "Noto Sans", "Noto Sans Arabic" }, fonts.Families);
    }

    [Fact]
    public void The_matcher_is_built_once()
    {
        using var fonts = Collection(Regular);

        Assert.Same(fonts.Matcher, fonts.Matcher);
    }

    [Fact]
    public void Many_threads_that_start_using_a_collection_together_get_one_matcher()
    {
        using var fonts = Collection(Regular, Arabic);
        var seen = new FontMatcher?[32];

        ConcurrentWork.Run(seen.Length, worker => seen[worker] = fonts.Matcher);

        Assert.All(seen, matcher => Assert.Same(seen[0], matcher));
    }

    // Registration is documented as not thread safe, but the moment of the freeze is exact: an Add that races with the
    // first use is either rejected or already part of the collection the first use sees.
    [Fact]
    public void An_Add_that_races_with_the_first_use_is_either_rejected_or_seen_by_it()
    {
        var bold = TestFonts.Bytes(Bold);
        for (var round = 0; round < 50; round++)
        {
            using var fonts = Collection(Regular);
            var added = false;
            FontMatcher? matcher = null;

            ConcurrentWork.Run(2, worker =>
            {
                if (worker == 0)
                {
                    try
                    {
                        fonts.Add(bold);
                        added = true;
                    }
                    catch (InvalidOperationException)
                    {
                        // The collection froze first.
                    }
                }
                else
                {
                    matcher = fonts.Matcher;
                }
            });

            var weight = Describe(matcher!.Match("Noto Sans", 700, false, out _)).Weight;
            Assert.Equal(added ? 700 : 400, weight);
            OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families); // the Bold face belongs to the family that was there
        }
    }

    // ---- Use: concurrency and disposal ----

    [Fact]
    public void Concurrent_resolve_gives_identical_results()
    {
        using var fonts = Collection(Regular, Bold, Italic, Arabic, Cjk, DejaVu);
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic", CjkFamily, "DejaVu Sans");
        var matcher = fonts.Matcher;
        var queries = Queries(10_000);
        var expected = queries.Select(query => Resolve(matcher, query)).ToArray();

        // The queries must reach the different faces and both outcomes of the flag and of "no face", or equal results prove little.
        Assert.True(expected.Select(result => result.Face).Distinct().Count() >= 6);
        Assert.Contains(expected, result => result.Face is null);
        Assert.Contains(expected, result => result.Face is not null && result.Substituted);
        Assert.Contains(expected, result => result.Face is not null && !result.Substituted);

        var mismatches = 0;
        ConcurrentWork.Run(32, worker =>
        {
            for (var n = 0; n < queries.Length; n++)
            {
                var i = (n + (worker * 331)) % queries.Length; // the threads work on different queries at the same moment
                var actual = Resolve(matcher, queries[i]);
                if (!ReferenceEquals(actual.Face, expected[i].Face) || actual.Substituted != expected[i].Substituted)
                {
                    Interlocked.Increment(ref mismatches);
                }
            }
        });

        Assert.Equal(0, mismatches);
    }

    // The collection-level counterpart of the face disposal test: users of the collection that lose the race get an
    // ObjectDisposedException and nothing else (no crash, no other exception). Every resolution that begins after
    // Dispose has returned must fail, which also ends the workers. A race is only likely to show a missing lease, not
    // certain to, so the lease that protects a lookup is locked on its own, with no threads racing, by
    // FontMatcherTests.TryGetGlyph_keeps_the_native_objects_until_the_lookup_is_over. The faces are in three files, or in one file whose
    // faces share one copy of the bytes: the copy has to stay until the last face has let go of it, whichever thread that is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispose_during_resolve_does_not_crash(bool facesShareOneFile)
    {
        var regular = TestFonts.Bytes(Regular);
        var arabic = TestFonts.Bytes(Arabic);
        var cjk = TestFonts.Bytes(Cjk);
        var oneFile = TestFonts.BuildTrueTypeCollection(regular, arabic, cjk);
        int[] codePoints = ['A', 0x0634, 0x4E2D, 0x1F600];
        const int resolvers = 4;

        for (var round = 0; round < 100; round++)
        {
            var fonts = new FontCollection();
            if (facesShareOneFile)
            {
                fonts.Add(oneFile);
            }
            else
            {
                fonts.Add(regular);
                fonts.Add(arabic);
                fonts.Add(cjk);
            }

            fonts.SetFallback("Noto Sans", "Noto Sans Arabic", CjkFamily);
            var matcher = fonts.Matcher;
            using var disposed = new ManualResetEventSlim();
            var resolutions = 0;

            ConcurrentWork.Run(resolvers + 1, worker =>
            {
                if (worker == resolvers)
                {
                    try
                    {
                        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref resolutions) >= resolvers, TimeSpan.FromSeconds(30)), "The resolvers did not start.");
                        fonts.Dispose();
                    }
                    finally
                    {
                        disposed.Set(); // whatever happened, the resolvers must not run on
                    }

                    return;
                }

                for (var n = 0; ; n++)
                {
                    var afterDispose = disposed.IsSet;
                    try
                    {
                        matcher.Resolve("Noto Sans", 400, false, codePoints[n % codePoints.Length], out _);
                        matcher.MatchPrimary("Noto Sans", 700, false, out _, out _);
                        Interlocked.Increment(ref resolutions);
                    }
                    catch (ObjectDisposedException)
                    {
                        return; // the only acceptable way to lose the race
                    }

                    Assert.False(afterDispose, "A resolution that began after Dispose had returned did not fail.");
                }
            });
        }
    }

    // The two lists are names and hold no native object, so they stay readable.
    [Fact]
    public void Families_and_Fallback_can_still_be_read_after_Dispose()
    {
        var fonts = Collection(Regular);
        fonts.SetFallback("Noto Sans");
        fonts.Dispose();

        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Families);
        OrdinalAssert.Equal(new[] { "Noto Sans" }, fonts.Fallback);
    }

    [Fact]
    public void Dispose_closes_the_collection_and_may_be_repeated()
    {
        var fonts = Collection(Regular);
        fonts.Dispose();
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => fonts.Add(TestFonts.Bytes(Bold)));
        Assert.Throws<ObjectDisposedException>(() => fonts.Add(new MemoryStream(TestFonts.Bytes(Bold))));
        Assert.Throws<ObjectDisposedException>(() => fonts.AddFile(TestFonts.FilePath(Bold)));
        Assert.Throws<ObjectDisposedException>(() => fonts.SetFallback("Noto Sans"));
        Assert.Throws<ObjectDisposedException>(() => fonts.Matcher);
    }

    [Fact]
    public void A_matcher_taken_before_Dispose_fails_after_it()
    {
        var fonts = Collection(Regular);
        var matcher = fonts.Matcher;
        var face = matcher.Match("Noto Sans", 400, false, out _);
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => matcher.Match("Noto Sans", 400, false, out _));
        Assert.Throws<ObjectDisposedException>(() => matcher.Resolve("Noto Sans", 400, false, 'A', out _));
        Assert.Throws<ObjectDisposedException>(() => matcher.MatchPrimary("Noto Sans", 400, false, out _, out _));
        Assert.Throws<ObjectDisposedException>(() => matcher.IsVariable(face!));
    }

    [Fact]
    public void Dispose_releases_every_face_of_a_collection_file()
    {
        var fonts = new FontCollection();
        fonts.Add(TestFonts.BuildTrueTypeCollection(TestFonts.Bytes(Regular), TestFonts.Bytes(Bold)));
        var regular = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;
        var bold = fonts.Matcher.Match("Noto Sans", 700, false, out _)!;

        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => regular.Acquire());
        Assert.Throws<ObjectDisposedException>(() => bold.Acquire());
    }

    // A face that is being used when the collection is disposed keeps its native objects until the use ends (FontFace.Acquire).
    [Fact]
    public void Dispose_waits_for_a_face_that_is_in_use()
    {
        var fonts = Collection(Regular);
        var face = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;

        using (var lease = face.Acquire())
        {
            fonts.Dispose();

            Assert.True(lease.HbFont.TryGetGlyph('A', out _));
        }

        Assert.Throws<ObjectDisposedException>(() => face.Acquire());
    }

    // ---- Helpers ----

    private static FontCollection Collection(params string[] files)
    {
        var fonts = new FontCollection();
        foreach (var file in files)
        {
            fonts.Add(TestFonts.Bytes(file));
        }

        return fonts;
    }

    /// <summary>Runs the work with the given culture on the thread ("invariant" is the invariant culture), and restores the culture.</summary>
    private static T InCulture<T>(string cultureName, Func<T> work)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = cultureName == "invariant" ? CultureInfo.InvariantCulture : new CultureInfo(cultureName);
            return work();
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static void InCulture(string cultureName, Action work) => InCulture(cultureName, () =>
    {
        work();
        return 0;
    });

    private static FontMetadata Describe(FontFace? face)
    {
        Assert.NotNull(face);
        return FontMetadataReader.Read(face!);
    }

    private static string Family(FontFace? face) => Describe(face).Family;

    private static byte[] NonFontData(string kind) => kind switch
    {
        "empty" => [],
        "eight bytes" => [1, 2, 3, 4, 5, 6, 7, 8],
        "truncated font" => TestFonts.Bytes(Regular).AsSpan(0, 4096).ToArray(),
        _ => TestFonts.Bytes("OFL.txt"),
    };

    /// <summary>The start of a font collection file ('ttcf', version 1.0, the face count) in a buffer of the given length.</summary>
    private static byte[] CollectionHeader(uint faceCount, int length)
    {
        var data = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(data, 0x74746366);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), faceCount);
        return data;
    }

    /// <summary>Writes the family name (name ID 1) of the font in capitals, in place: the string keeps its length.</summary>
    private static void UpperCaseFamilyName(byte[] font)
    {
        var table = TestFonts.TableRange(font, "name").Offset;
        var storage = table + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(table + 4)); // the string storage starts at this offset of the table
        foreach (var record in TestFonts.NameRecords(font, 1))
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(record + 8));
            int offset = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(record + 10));
            for (var i = 0; i < length; i += 2) // UTF-16, big endian: the letters of this font are in the second byte of each pair
            {
                ref var letter = ref font[storage + offset + i + 1];
                if (font[storage + offset + i] == 0 && letter is >= (byte)'a' and <= (byte)'z')
                {
                    letter -= 32;
                }
            }
        }
    }

    private static Query[] Queries(int count)
    {
        string[] families = ["Noto Sans", "NOTO SANS", "Noto Sans Arabic", CjkFamily, "DejaVu Sans", "No such family"];
        int[] weights = [100, 400, 500, 550, 600, 700, 900];
        int[] codePoints = ['A', 'z', ' ', 0x015F, 0x0627, 0x0634, 0x4E2D, 0x6D77, 0x1F600, 0xD800, 0x10FFFF];
        var queries = new Query[count];
        for (var i = 0; i < count; i++)
        {
            queries[i] = new Query(families[i % families.Length], weights[(i / 3) % weights.Length], (i / 5) % 2 == 1, codePoints[(i * 7) % codePoints.Length]);
        }

        return queries;
    }

    private static Resolution Resolve(FontMatcher matcher, Query query)
    {
        var face = matcher.Resolve(query.Family, query.Weight, query.Italic, query.CodePoint, out var substituted);
        return new Resolution(face, substituted);
    }

    private readonly record struct Query(string Family, int Weight, bool Italic, int CodePoint);

    private readonly record struct Resolution(FontFace? Face, bool Substituted);

    /// <summary>A stream that cannot seek and gives at most a few bytes per read, as a network stream may.</summary>
    private sealed class TrickleStream(byte[] data) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = Math.Min(Math.Min(count, 7), data.Length - _position);
            Array.Copy(data, _position, buffer, offset, n);
            _position += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
