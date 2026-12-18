using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Bidi;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// The division of a paragraph into items: runs of one direction level, one script and one font. The expected items were
/// worked out by hand from the rules (the bidirectional levels of UAX #9, the script runs of UAX #24 and the glyphs that the
/// test fonts have, which are read from their character maps in the comments), not taken from the output of the code. An item
/// is written as "(start,length,Script,level,family)" in UTF-16 code units; "none" is no family: no font has a glyph.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class TextItemizerTests
{
    private const string Latin = TestCollections.LatinFamily;
    private const string ArabicFamily = TestCollections.ArabicFamily;

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static List<TextItem> Itemize(
        FontCollection fonts,
        string text,
        string family = Latin,
        TextDirection direction = TextDirection.Auto,
        List<HattatWarning>? warnings = null,
        int weight = 400)
    {
        var style = new TextStyle { FontFamily = family, Size = 12, Weight = weight };
        var bidi = BidiParagraph.Analyze(text, direction);
        var items = TextItemizer.Itemize(text, bidi, style, fonts.Matcher, warnings ?? []);
        AssertTiles(text, bidi, items);
        return items;
    }

    private static string Describe(IEnumerable<TextItem> items) =>
        string.Join(" ", items.Select(item => $"({item.Start},{item.Length},{item.Script},{item.Level},{(item.Face is null ? "none" : FontMetadataReader.Read(item.Face).Family)})"));

    // The items follow each other without a gap or an overlap and cover the whole text, none is empty, every code unit of an
    // item has the level of the item, and two neighbours are never the same in level, script and font (they would be one).
    private static void AssertTiles(string text, BidiParagraph bidi, List<TextItem> items)
    {
        var position = 0;
        TextItem? previous = null;
        foreach (var item in items)
        {
            Assert.Equal(position, item.Start);
            Assert.True(item.Length > 0, "An item is not empty.");
            for (var i = item.Start; i < item.Start + item.Length; i++)
            {
                Assert.Equal(item.Level, bidi.Levels[i]);
            }

            if (previous is { } before)
            {
                Assert.False(
                    before.Level == item.Level && before.Script == item.Script && ReferenceEquals(before.Face, item.Face),
                    $"Items at {before.Start} and {item.Start} are the same in level, script and font.");
            }

            position += item.Length;
            previous = item;
        }

        Assert.Equal(text.Length, position);
    }

    private static string Family(FontFace face) => FontMetadataReader.Read(face).Family;

    // ---- the cases of the brief ------------------------------------------------------------------------------------------

    // Latin, Arabic, Latin: 3 items. The Arabic item ends at 20 and not at 21: the space at index 20 has the level of the
    // paragraph (0), as it is between an Arabic and a Latin letter (rule N2), so the Arabic item (level 1) is [10,20). The
    // script runs of UAX #24 have that space in the Arabic run [10,21), and so [20,21) would be an item of its own, of the
    // level 0 and the script Arabic and with nothing but a space in it. A part that has only characters of the scripts Common and
    // Inherited does not make an item: it joins the part that follows it if that has the same level, here the Latin [21,32),
    // which gives the Latin item [20,32).
    [Fact]
    public void Mixed_paragraph_items()
    {
        using var fonts = TestCollections.LatinArabic();

        var items = Itemize(fonts, TestText.MixedParagraph);

        Assert.Equal(
            $"(0,10,Latin,0,{Latin}) (10,10,Arabic,1,{ArabicFamily}) (20,12,Latin,0,{Latin})",
            Describe(items));
    }

    // The number 4821 is at the level 2: the digits of a number in Arabic text are read from left to right, in a text that is
    // read from right to left. So it is an item of its own, and the script it has is the one around it: Arabic, as the
    // digits have none (Common) and the script runs give them the one of the text. The font is the one that the chain gives
    // first for a digit: the family that was asked for (Noto Sans) has digits, so it is that one and not the Arabic one that
    // the words around it have. The space after it starts a run (level 1 after level 2), so it too
    // is looked for in the order of the chain and is Noto Sans; the Arabic letters after it are Noto Sans Arabic.
    [Fact]
    public void Digits_inside_rtl_paragraph()
    {
        using var fonts = TestCollections.LatinArabic();

        var items = Itemize(fonts, TestText.RtlParagraph);

        Assert.Equal(
            $"(0,12,Arabic,1,{ArabicFamily}) (12,4,Arabic,2,{Latin}) (16,1,Arabic,1,{Latin}) (17,12,Arabic,1,{ArabicFamily})",
            Describe(items));
        var digits = Assert.Single(items, item => item.Level == 2);
        Assert.Equal("4821", TestText.RtlParagraph.Substring(digits.Start, digits.Length));
        Assert.Equal(UnicodeScript.Arabic, digits.Script);
    }

    [Fact]
    public void The_digits_of_a_number_are_in_the_first_font_of_the_chain_that_has_them()
    {
        // Noto Sans Arabic has digits too, and is the family asked for here: so it is that one, and the text is three items
        // of one font each (the levels 1, 2, 1).
        using var fonts = TestCollections.LatinArabic();

        var items = Itemize(fonts, TestText.RtlParagraph, family: ArabicFamily);

        Assert.Equal(
            $"(0,12,Arabic,1,{ArabicFamily}) (12,4,Arabic,2,{ArabicFamily}) (16,13,Arabic,1,{ArabicFamily})",
            Describe(items));
    }

    [Fact]
    public void Combining_mark_stays_with_base_font()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,2,Latin,0,{Latin})", Describe(Itemize(fonts, "e\u0301")));
    }

    // An Arabic letter with a fatha: Noto Sans has neither, so the cluster goes to the next font, and it is whole in it.
    [Fact]
    public void Cluster_falls_back_as_a_whole()
    {
        using var fonts = TestCollections.LatinArabic();

        var items = Itemize(fonts, "ش\u064E");

        Assert.Equal($"(0,2,Arabic,1,{ArabicFamily})", Describe(items));
        Assert.DoesNotContain(items, item => item.Face is not null && Family(item.Face) == Latin);
    }

    // The digit 1 is in Noto Sans and in Noto Sans Arabic; the fatha is in Noto Sans Arabic only. The first font of the chain
    // that has the digit (Noto Sans) is the one that does not have the whole cluster, so the cluster moves on, the digit with
    // it: a mark does not stay behind in another font than its base.
    [Fact]
    public void A_cluster_moves_to_the_next_font_with_its_base_even_if_the_first_font_has_the_base()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,2,Common,0,{ArabicFamily})", Describe(Itemize(fonts, "1\u064E")));
    }

    // 'a' is in Noto Sans only, the fatha in Noto Sans Arabic only: no font has the whole cluster. The base decides: the cluster
    // is in the first font that has it, and the fatha, which that font does not have, is shaped as a placeholder and reported
    // (see ShapedParagraphTests).
    [Fact]
    public void A_cluster_that_no_font_has_whole_is_in_the_first_font_that_has_its_base()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,2,Latin,0,{Latin})", Describe(Itemize(fonts, "a\u064E")));
    }

    // ---- fonts within a run ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_font_change_inside_a_script_run_is_a_boundary()
    {
        // "Hello, " is a Latin run; the two ideographs and the exclamation mark are a Han run, in which the mark goes with the
        // font of the ideographs before it: the test CJK font has the mark.
        using var fonts = TestCollections.LatinArabicCjk();

        Assert.Equal(
            $"(0,7,Latin,0,{Latin}) (7,3,Han,0,{TestCollections.CjkFamily})",
            Describe(Itemize(fonts, "Hello, 文物!")));
    }

    // The space after an Arabic word goes with the Arabic font, although Noto Sans (the family asked for) has a space too: it
    // keeps the font of the character before it if that font has a glyph for it, and Noto Sans Arabic has.
    [Fact]
    public void A_space_stays_with_the_font_of_the_letters_before_it()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,8,Arabic,1,{ArabicFamily})", Describe(Itemize(fonts, "كتاب جيد")));
    }

    // A character that the font before it does not have is looked for in the chain: Noto Sans Arabic has no parentheses.
    [Fact]
    public void A_character_that_the_font_before_it_lacks_goes_to_the_first_font_that_has_it()
    {
        using var fonts = TestCollections.LatinArabic();

        // The Arabic word and the space are Noto Sans Arabic; the parenthesis, at the end of an Arabic paragraph (level 1), is Noto Sans.
        Assert.Equal(
            $"(0,5,Arabic,1,{ArabicFamily}) (5,1,Arabic,1,{Latin})",
            Describe(Itemize(fonts, "ناشر (")));
    }

    // A space that starts a run is not looked for in the font of the run before: it is in the first font of the chain that
    // has it. Here the paragraph is right to left, its first character is the space, and the Arabic letters after it are in
    // another font.
    [Fact]
    public void A_character_that_starts_a_run_is_looked_for_in_the_order_of_the_chain()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,1,Arabic,1,{Latin}) (1,4,Arabic,1,{ArabicFamily})",
            Describe(Itemize(fonts, " ناشر")));
    }

    [Fact]
    public void The_weight_that_was_asked_for_chooses_the_face()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf");

        var bold = Assert.Single(Itemize(fonts, "Hello", weight: 700));
        var regular = Assert.Single(Itemize(fonts, "Hello", weight: 400));

        Assert.Equal(700, FontMetadataReader.Read(bold.Face!).Weight);
        Assert.Equal(400, FontMetadataReader.Read(regular.Face!).Weight);
    }

    [Fact]
    public void The_slant_that_was_asked_for_chooses_the_face()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Italic.ttf");
        var warnings = new List<HattatWarning>();
        var style = new TextStyle { FontFamily = Latin, Size = 12, Italic = true };

        var items = TextItemizer.Itemize("Hello", BidiParagraph.Analyze("Hello", TextDirection.Auto), style, fonts.Matcher, warnings);

        Assert.True(FontMetadataReader.Read(Assert.Single(items).Face!).Italic);
        Assert.Empty(warnings);
    }

    // The family has no italic face: the upright one is used, which is reported, and nothing is slanted.
    [Fact]
    public void An_italic_that_is_not_there_is_reported()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf");
        var warnings = new List<HattatWarning>();
        var style = new TextStyle { FontFamily = Latin, Size = 12, Italic = true };

        var items = TextItemizer.Itemize("Hello", BidiParagraph.Analyze("Hello", TextDirection.Auto), style, fonts.Matcher, warnings);

        Assert.False(FontMetadataReader.Read(Assert.Single(items).Face!).Italic);
        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.Contains("italic", warning.Message, StringComparison.Ordinal);
        Assert.Contains("upright", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("noto sans")]
    [InlineData("NOTO SANS")]
    [InlineData("Noto sans")]
    public void The_family_is_found_whatever_the_case_of_its_name(string family)
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var items = Itemize(fonts, "Hello", family: family, warnings: warnings);

        Assert.Equal($"(0,5,Latin,0,{Latin})", Describe(items));
        Assert.Empty(warnings);
    }

    // The family that was asked for is also the first of the chain: it is one font of the chain, not two (the chain has the
    // fonts of Noto Sans and of Noto Sans Arabic only, once each: an Arabic character is the same font as one asked for in Arabic).
    [Fact]
    public void A_family_that_is_asked_for_and_in_the_chain_is_one_font()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = 12 };

        var chain = FaceChain.Create(fonts.Matcher, style, []);

        Assert.Equal(2, chain.Count);
        OrdinalAssert.Equal(new[] { Latin, ArabicFamily }, new[] { Family(chain[0]), Family(chain[1]) });
        Assert.Same(chain.Primary, chain[0]);
        Assert.Equal(1, chain.IndexOf(chain[1]));
        using var stranger = TestFonts.Cjk();
        Assert.Equal(FaceChain.None, chain.IndexOf(stranger));
    }

    [Fact]
    public void A_family_that_is_not_registered_leaves_the_chain_as_it_is()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = "Nope", Size = 12 };

        var chain = FaceChain.Create(fonts.Matcher, style, []);

        Assert.Equal(2, chain.Count);
        Assert.Equal(Latin, Family(chain.Primary));
    }

    [Fact]
    public void The_chain_checks_its_arguments()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin };

        Assert.Throws<ArgumentNullException>(() => FaceChain.Create(null!, style, []));
        Assert.Throws<ArgumentNullException>(() => FaceChain.Create(fonts.Matcher, null!, []));
        Assert.Throws<ArgumentNullException>(() => FaceChain.Create(fonts.Matcher, style, null!));
        Assert.Throws<ArgumentNullException>(() => TextItemizer.Itemize("abc", BidiParagraph.Analyze("abc", TextDirection.Auto), (FaceChain)null!));
    }

    // ---- characters that no font has ---------------------------------------------------------------------------------------

    [Fact]
    public void A_character_that_no_font_has_is_an_item_without_a_font()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,1,Latin,0,{Latin}) (1,1,Han,0,none) (2,1,Latin,0,{Latin})",
            Describe(Itemize(fonts, "a中b")));
        Assert.Equal("(0,3,Han,0,none)", Describe(Itemize(fonts, "中中文")));
    }

    [Fact]
    public void A_character_that_a_font_of_the_chain_has_is_in_that_font()
    {
        using var fonts = TestCollections.LatinArabicCjk();

        Assert.Equal($"(0,3,Han,0,{TestCollections.CjkFamily})", Describe(Itemize(fonts, "中中文")));
    }

    // A lone surrogate is a character of its own that no font has; a pair is one character, of two code units.
    [Fact]
    public void Surrogates_are_characters_that_no_font_has()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,1,Latin,0,{Latin}) (1,1,Latin,0,none) (2,1,Latin,0,{Latin})",
            Describe(Itemize(fonts, "a\uD800b")));
        Assert.Equal(
            $"(0,1,Latin,0,{Latin}) (1,2,Latin,0,none) (3,1,Latin,0,{Latin})",
            Describe(Itemize(fonts, "a😀b")));
    }

    // ---- invisible characters ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("a\u200Bb")]
    [InlineData("a\u0000b")]
    [InlineData("a\tb")]
    [InlineData("a\u2028b")]
    [InlineData("a\r\nb")]
    [InlineData("a\n")]
    public void An_invisible_character_goes_with_the_font_of_the_character_before_it(string text)
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,{text.Length},Latin,0,{Latin})", Describe(Itemize(fonts, text)));
    }

    // The right-to-left override (U+202E) is invisible and makes the level of 'b' 1, so 'b' is an item of its own; the override
    // itself has the level of the character before it, and goes with it.
    [Fact]
    public void An_override_is_in_the_item_before_it()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,2,Latin,0,{Latin}) (2,1,Latin,1,{Latin})", Describe(Itemize(fonts, "a\u202Eb")));
    }

    [Fact]
    public void A_text_that_starts_with_an_invisible_character_has_the_font_of_the_first_character_that_is_drawn()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,2,Latin,0,{Latin})", Describe(Itemize(fonts, "\u200Ba")));
        Assert.Equal($"(0,3,Arabic,1,{ArabicFamily})", Describe(Itemize(fonts, "\uFEFFشر")));
    }

    [Fact]
    public void A_text_of_invisible_characters_is_an_item_without_a_font()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        Assert.Equal("(0,1,Common,0,none)", Describe(Itemize(fonts, "\u200B", warnings: warnings)));
        Assert.Equal("(0,3,Common,0,none)", Describe(Itemize(fonts, "\n\u200D\r")));
        Assert.Empty(warnings);
    }

    [Fact]
    public void The_joiners_stay_in_the_item_of_the_letters_that_they_join_or_keep_apart()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,3,Arabic,1,{ArabicFamily})", Describe(Itemize(fonts, "ب\u200Cب")));
        Assert.Equal($"(0,3,Arabic,1,{ArabicFamily})", Describe(Itemize(fonts, "ب\u200Dب")));
    }

    // A combining mark that comes after an invisible character has no base to go with: it is a character that belongs to no script,
    // so it goes to the font of the character before it if that font has a glyph for it, as a space does. Noto Sans and DejaVu Sans
    // both have the combining acute (U+0301); the Arabic letter before it is only in DejaVu Sans. Without the invisible character
    // between them the acute is a mark of the letter and is in its font in any case.
    [Fact]
    public void A_mark_that_has_lost_its_base_keeps_the_font_of_the_character_before_it()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "DejaVuSans.ttf");
        fonts.SetFallback(Latin, "DejaVu Sans");

        Assert.Equal("(0,3,Arabic,1,DejaVu Sans)", Describe(Itemize(fonts, "\u0628\u200B\u0301")));
        Assert.Equal("(0,2,Arabic,1,DejaVu Sans)", Describe(Itemize(fonts, "\u0628\u0301")));
    }

    [Fact]
    public void An_invisible_character_after_a_character_that_no_font_has_is_in_its_item()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal("(0,2,Han,0,none)", Describe(Itemize(fonts, "中\u200B")));
    }

    // A format character that the shaper does not hide is drawn like a letter: Noto Sans Arabic has the Arabic number sign
    // (U+0600, the script Arabic and the bidirectional class AN, so level 2 in a left to right paragraph) and Noto Sans has not.
    // It does not go with the font before it as the invisible ones do: where no font has it, it is a character that is missing.
    [Fact]
    public void A_format_character_that_is_drawn_needs_a_glyph()
    {
        using var fonts = TestCollections.LatinArabic();
        using var latinOnly = TestCollections.Of("NotoSans-Regular.ttf");

        Assert.Equal($"(0,1,Latin,0,{Latin}) (1,1,Arabic,2,{ArabicFamily})", Describe(Itemize(fonts, "a\u0600")));
        Assert.Equal($"(0,1,Latin,0,{Latin}) (1,1,Arabic,2,none)", Describe(Itemize(latinOnly, "a\u0600")));
    }

    // ---- directions, scripts and the parts of a paragraph that only have weak characters --------------------------------------

    // Hebrew has no font here: its item has none. The space after it is at the level of the paragraph (0) and the script runs
    // have it in the Hebrew run, but a part with a space only joins the Latin that follows (see Mixed_paragraph_items).
    [Fact]
    public void A_part_with_weak_characters_only_joins_the_part_that_follows_it_if_the_level_is_the_same()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,4,Latin,0,{Latin}) (4,4,Hebrew,1,none) (8,4,Latin,0,{Latin})",
            Describe(Itemize(fonts, "abc שלום def")));
    }

    // At the end of the text there is nothing for the space to join: an item of its own, in the script of the run that it is in.
    [Fact]
    public void A_part_with_weak_characters_only_at_the_end_is_an_item_of_its_own()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,4,Latin,0,{Latin}) (4,4,Hebrew,1,none) (8,1,Hebrew,0,{Latin})",
            Describe(Itemize(fonts, "abc שלום ")));
    }

    [Fact]
    public void The_direction_of_the_paragraph_sets_the_level()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,3,Latin,2,{Latin})", Describe(Itemize(fonts, "abc", direction: TextDirection.RightToLeft)));
        Assert.Equal($"(0,3,Latin,0,{Latin})", Describe(Itemize(fonts, "abc", direction: TextDirection.LeftToRight)));
    }

    // Digits have no script of their own: the item is Common, which the shaper takes as "decide from the text".
    [Fact]
    public void A_text_without_a_script_of_its_own_is_Common()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal($"(0,3,Common,0,{Latin})", Describe(Itemize(fonts, "123")));
    }

    [Fact]
    public void Brackets_and_what_is_inside_them_are_items_of_their_own_by_level_and_script()
    {
        // 'a (' is level 0 and Latin; the Arabic letter is level 1; the closing bracket takes the script of its opening one (Latin)
        // and is level 0, so it is an item of its own, a run that has only a bracket in it.
        using var fonts = TestCollections.LatinArabic();

        Assert.Equal(
            $"(0,3,Latin,0,{Latin}) (3,1,Arabic,1,{ArabicFamily}) (4,1,Latin,0,{Latin})",
            Describe(Itemize(fonts, "a (ب)")));
    }

    [Fact]
    public void An_empty_text_has_no_items()
    {
        using var fonts = TestCollections.LatinArabic();

        Assert.Empty(Itemize(fonts, string.Empty));
    }

    // ---- the font of a character is the one that FontMatcher.Resolve gives ---------------------------------------------------

    // Resolve is a method of its own (tested in FontCollectionTests) that gives the first font of the chain that has a glyph
    // for a code point. A character alone is the start of its run, so the itemizer must come to the same font.
    [Fact]
    public void A_character_alone_has_the_font_that_Resolve_gives()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var ascii = string.Concat(Enumerable.Range(0x20, 0x5F).Select(character => (char)character)); // every printable ASCII character
        var samples = new[] { TestText.Turkish, TestText.ArabicNoLigature, TestText.ArabicLamAlef, TestText.Chinese, TestText.CjkParagraph, TestText.MixedParagraph, TestText.RtlParagraph, "\u0600\u0301\u064E\U0001F600 \u05E9\u2026 \u0410\u03B1\u20AC\u2014\u00A0\u3000", ascii };
        var codePoints = samples.SelectMany(sample => sample.EnumerateRunes()).Select(rune => rune.Value).Distinct()
            .Where(codePoint => !TextCharacters.IsInvisible(codePoint) && codePoint is not (>= 0xD800 and <= 0xDFFF)).ToList();
        Assert.True(codePoints.Count > 140, "The samples should have many different characters.");

        foreach (var codePoint in codePoints)
        {
            var text = char.ConvertFromUtf32(codePoint);
            var item = Assert.Single(Itemize(fonts, text));
            var expected = fonts.Matcher.Resolve(Latin, 400, false, codePoint, out _);

            Assert.True(ReferenceEquals(expected, item.Face), $"U+{codePoint:X4}: {(item.Face is null ? "none" : Family(item.Face))} instead of {(expected is null ? "none" : Family(expected))}");
        }
    }

    // ---- warnings --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Unknown_family_uses_fallback_and_warns()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        var items = Itemize(fonts, "Hello", family: "Nope", warnings: warnings);

        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.FontFamilyNotFound, warning.Kind);
        Assert.Contains("Nope", warning.Message, StringComparison.Ordinal);
        Assert.Equal($"(0,5,Latin,0,{Latin})", Describe(items)); // the first family of the chain
    }

    [Fact]
    public void An_unknown_family_without_a_chain_fails()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var exception = Assert.Throws<HattatFontException>(() => Itemize(fonts, "Hello", family: "Nope"));
        Assert.Contains("Nope", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_text_still_reports_the_family_that_is_not_there()
    {
        // The line of an empty paragraph has the height of the font that is used instead, so the substitution is reported.
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        Assert.Empty(Itemize(fonts, string.Empty, family: "Nope", warnings: warnings));

        Assert.Equal(HattatWarningKind.FontFamilyNotFound, Assert.Single(warnings).Kind);
    }

    [Fact]
    public void Weight_substitution_warns_once()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf");
        var warnings = new List<HattatWarning>();

        // Three items (Latin, Arabic letters that no font here has, Latin) in the face of weight 700 that is nearest to 600.
        var items = Itemize(fonts, "Hello ناشر Hello", weight: 600, warnings: warnings);

        Assert.True(items.Count >= 2);
        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.Contains(Latin, warning.Message, StringComparison.Ordinal);
        Assert.Contains("600", warning.Message, StringComparison.Ordinal);
        Assert.Contains("700", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_exact_weight_is_not_reported()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf");
        var warnings = new List<HattatWarning>();

        Itemize(fonts, "Hello", weight: 700, warnings: warnings);

        Assert.Empty(warnings);
    }

    // The Arabic font has one face, of weight 400: for bold text (700) it is a substitution too, and one the application should
    // know about, as it is not made bolder.
    [Fact]
    public void The_weight_substitution_of_a_font_of_the_chain_that_is_used_is_reported()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf", "NotoSansArabic-Regular.ttf");
        fonts.SetFallback(Latin, ArabicFamily);
        var warnings = new List<HattatWarning>();

        Itemize(fonts, "Hello ناشر", weight: 700, warnings: warnings);

        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.Contains(ArabicFamily, warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_font_of_the_chain_that_the_text_does_not_use_is_not_reported()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf", "NotoSans-Bold.ttf", "NotoSansArabic-Regular.ttf");
        fonts.SetFallback(Latin, ArabicFamily);
        var warnings = new List<HattatWarning>();

        Itemize(fonts, "Hello", weight: 700, warnings: warnings);

        Assert.Empty(warnings);
    }

    [Fact]
    public void A_variable_font_is_reported_once_for_each_face_that_is_used()
    {
        using var fonts = TestCollections.Of("HattatTestVariable.ttf", "NotoSansArabic-Regular.ttf");
        fonts.SetFallback(Latin, ArabicFamily);
        var warnings = new List<HattatWarning>();

        // The variable font is the one used for the Latin words, in three items. The Arabic one is not variable.
        Itemize(fonts, "Hello ناشر Hello ناشر Hello", warnings: warnings);

        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.VariableFontDefaultInstance, warning.Kind);
        Assert.Contains(Latin, warning.Message, StringComparison.Ordinal);
    }

    // ---- the warnings are made for the fonts that draw the text ----------------------------------------------------------
    //
    // The ruling: a warning about the weight or about a variable font is made once for each font that draws some of the text, not once
    // for each style; a font of the fallback chain that is a substitute too is reported on its own, and the message says which font it is;
    // the font that the style asks for is not reported when it draws none of the text. In the first tests the fonts have a face of weight
    // 400 only and the text is of weight 700, so that every font that draws is a substitute.

    [Fact]
    public void Each_substituted_font_that_draws_some_of_the_text_is_reported_by_name()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        // Noto Sans (the family that is asked for) draws the Latin word, Noto Sans Arabic (the next of the chain) the Arabic one.
        var items = Itemize(fonts, "Hello ناشر", weight: 700, warnings: warnings);

        OrdinalAssert.Equal([Latin, ArabicFamily], items.Select(item => Family(item.Face!)).Distinct());
        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, warning => Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind));
        Assert.Contains($"'{Latin}'", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains($"'{ArabicFamily}'", warnings[1].Message, StringComparison.Ordinal);
        Assert.DoesNotContain($"'{ArabicFamily}'", warnings[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain($"'{Latin}'", warnings[1].Message, StringComparison.Ordinal);
        Assert.All(warnings, warning => Assert.Contains("weight 700", warning.Message, StringComparison.Ordinal));
        Assert.All(warnings, warning => Assert.Contains("weight 400", warning.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void A_substituted_first_font_that_draws_none_of_the_text_is_not_reported()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        // Noto Sans is the font that the style asks for, and it has no face of weight 700; but every letter is Arabic, so it draws nothing.
        var items = Itemize(fonts, "ناشر", weight: 700, warnings: warnings);

        Assert.Equal(ArabicFamily, Family(Assert.Single(items).Face!));
        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.Contains($"'{ArabicFamily}'", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain($"'{Latin}'", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_variable_first_font_that_draws_none_of_the_text_is_not_reported()
    {
        using var fonts = TestCollections.Of("HattatTestVariable.ttf", "NotoSansArabic-Regular.ttf");
        fonts.SetFallback(Latin, ArabicFamily);
        var warnings = new List<HattatWarning>();

        // The variable font is the one that the style asks for, and it has no Arabic letters.
        var items = Itemize(fonts, "ناشر", warnings: warnings);

        Assert.Equal(ArabicFamily, Family(Assert.Single(items).Face!));
        Assert.Empty(warnings);

        // Where it does draw some of the text it is reported, and only for that.
        Itemize(fonts, "Hello ناشر", warnings: warnings);
        var warning = Assert.Single(warnings);
        Assert.Equal(HattatWarningKind.VariableFontDefaultInstance, warning.Kind);
        Assert.Contains($"'{Latin}'", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_substituted_font_that_draws_in_many_items_is_reported_once()
    {
        using var fonts = TestCollections.LatinArabic();
        var warnings = new List<HattatWarning>();

        // Five items: Noto Sans in three of them and Noto Sans Arabic in two. Two warnings, one for each font.
        var items = Itemize(fonts, "Hello ناشر Hello ناشر Hello", weight: 700, warnings: warnings);

        Assert.Equal(5, items.Count);
        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, warning => Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind));
        Assert.Contains($"'{Latin}'", warnings[0].Message, StringComparison.Ordinal);
        Assert.Contains($"'{ArabicFamily}'", warnings[1].Message, StringComparison.Ordinal);
    }

    // ---- how much work the lookups are -------------------------------------------------------------------------------------

    // A font is asked for a glyph (a lock and a call into the native library) once for each different character of a
    // paragraph, not once for each character: the question has the same answer every time within a run, and a paragraph of a
    // million characters is not a million locks on one face.
    [Fact]
    public void The_fonts_are_asked_once_for_each_character_that_is_different()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = 12 };

        int Lookups(string text)
        {
            var chain = FaceChain.Create(fonts.Matcher, style, []);
            TextItemizer.Itemize(text, BidiParagraph.Analyze(text, TextDirection.Auto), chain);
            return chain.GlyphLookups;
        }

        var once = TestText.MixedParagraph + " ";
        var many = string.Concat(Enumerable.Repeat(once, 500));
        var different = once.Distinct().Count();

        var lookups = Lookups(many);

        Assert.Equal(Lookups(once), lookups); // nothing is asked again for a text that has no new character
        Assert.True(lookups <= 2 * different, $"{lookups} lookups for {different} different characters and two fonts.");
    }

    [Fact]
    public void Itemizing_takes_time_in_step_with_the_text()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin, Size = 12 };
        var unit = TestText.MixedParagraph + " " + TestText.RtlParagraph + " ";

        string Make(int size) => string.Concat(Enumerable.Repeat(unit, (size / unit.Length) + 1))[..size];
        int Work(string text) => TextItemizer.Itemize(text, BidiParagraph.Analyze(text, TextDirection.Auto), style, fonts.Matcher, []).Count;

        var result = LinearTime.AssertLinear("itemizing", 100_000, Make, Work);

        Assert.True(result.Small > 100);
        Assert.True(result.Large > 5 * result.Small);
    }

    // ---- arguments ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_arguments_are_checked()
    {
        using var fonts = TestCollections.LatinArabic();
        var style = new TextStyle { FontFamily = Latin };
        var bidi = BidiParagraph.Analyze("abc", TextDirection.Auto);

        Assert.Throws<ArgumentNullException>(() => TextItemizer.Itemize("abc", null!, style, fonts.Matcher, []));
        Assert.Throws<ArgumentNullException>(() => TextItemizer.Itemize("abc", bidi, null!, fonts.Matcher, []));
        Assert.Throws<ArgumentNullException>(() => TextItemizer.Itemize("abc", bidi, style, null!, []));
        Assert.Throws<ArgumentNullException>(() => TextItemizer.Itemize("abc", bidi, style, fonts.Matcher, null!));
        Assert.Throws<ArgumentException>(() => TextItemizer.Itemize("abcd", bidi, style, fonts.Matcher, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextItemizer.Itemize("abc", bidi, new TextStyle { FontFamily = Latin, Weight = 0 }, fonts.Matcher, []));
    }
}
