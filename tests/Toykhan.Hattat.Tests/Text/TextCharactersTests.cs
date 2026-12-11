using System.Globalization;
using System.Text;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// Which characters are invisible, which are given to the shaper as other characters, and which ones go with the character
/// before them. The expected sets are written out here from the Unicode data (UCD 17.0.0) and from what HarfBuzz does
/// with a character, which the sweeps ask of HarfBuzz itself.
/// </summary>
public class TextCharactersTests
{
    private const string Latin = "NotoSans-Regular.ttf";

    private const int ZeroWidthSpace = 0x200B;

    // The characters that HarfBuzz hides: what hb_unicode_funcs_t::is_default_ignorable says, as ranges of code points.
    // HarfBuzz replaces each with the glyph of the space and gives it no advance.
    private static readonly (int First, int Last)[] HiddenByTheShaper =
    [
        (0x00AD, 0x00AD), (0x034F, 0x034F), (0x061C, 0x061C), (0x17B4, 0x17B5), (0x180B, 0x180E), (0x200B, 0x200F),
        (0x202A, 0x202E), (0x2060, 0x206F), (0xFE00, 0xFE0F), (0xFEFF, 0xFEFF), (0xFFF0, 0xFFF8), (0x1D173, 0x1D17A),
        (0xE0000, 0xE0FFF),
    ];

    // The format characters (General_Category Cf, UCD 17.0.0) that HarfBuzz does not hide: fonts have glyphs for them and
    // they are drawn like letters (a sign before a number, the end of a verse, the controls of the hieroglyph writing).
    private static readonly (int First, int Last)[] FormatCharactersThatAreDrawn =
    [
        (0x0600, 0x0605), (0x06DD, 0x06DD), (0x070F, 0x070F), (0x0890, 0x0891), (0x08E2, 0x08E2), (0xFFF9, 0xFFFB),
        (0x110BD, 0x110BD), (0x110CD, 0x110CD), (0x13430, 0x1343F), (0x1BCA0, 0x1BCA3),
    ];

    private static bool In((int First, int Last)[] ranges, int codePoint) =>
        ranges.Any(range => codePoint >= range.First && codePoint <= range.Last);

    private static IEnumerable<int> AllCodePoints() =>
        Enumerable.Range(0, 0x110000).Where(codePoint => codePoint is < 0xD800 or > 0xDFFF);

    // ---- control characters and separators ---------------------------------------------------------------------------

    [Fact]
    public void Every_control_character_is_invisible_but_the_tab()
    {
        var controls = Enumerable.Range(0, 0x20).Concat(Enumerable.Range(0x7F, 0x21)).ToArray();
        Assert.Equal(65, controls.Length); // the 32 of the first block of ASCII, DEL, and the 32 of the second block of Latin-1

        foreach (var control in controls)
        {
            Assert.Equal(UnicodeCategory.Control, UnicodeProperties.GetGeneralCategory(control));
            Assert.Equal(control != '\t', TextCharacters.IsInvisible(control));
        }
    }

    [Fact]
    public void The_line_and_paragraph_separators_are_invisible()
    {
        Assert.Equal(UnicodeCategory.LineSeparator, UnicodeProperties.GetGeneralCategory(0x2028));
        Assert.Equal(UnicodeCategory.ParagraphSeparator, UnicodeProperties.GetGeneralCategory(0x2029));
        Assert.True(TextCharacters.IsInvisible(0x2028));
        Assert.True(TextCharacters.IsInvisible(0x2029));
    }

    // What the shaper is given in place of a character: the tab is a space, and the characters that are invisible and that
    // HarfBuzz does not hide itself (the controls, the separators) are a zero width space, which it hides. NUL is among them: no
    // NUL reaches the text of a glyph run. Everything else is given as it is, the hidden characters too (the zero width joiner
    // and non-joiner decide how the letters around them join, and HarfBuzz does hide them).
    [Theory]
    [InlineData(0x09, 0x20)]
    [InlineData(0x00, ZeroWidthSpace)]
    [InlineData(0x01, ZeroWidthSpace)]
    [InlineData(0x0A, ZeroWidthSpace)]
    [InlineData(0x0D, ZeroWidthSpace)]
    [InlineData(0x1F, ZeroWidthSpace)]
    [InlineData(0x7F, ZeroWidthSpace)]
    [InlineData(0x85, ZeroWidthSpace)]
    [InlineData(0x9F, ZeroWidthSpace)]
    [InlineData(0x2028, ZeroWidthSpace)]
    [InlineData(0x2029, ZeroWidthSpace)]
    [InlineData(0x200B, 0x200B)]
    [InlineData(0x200C, 0x200C)]
    [InlineData(0x200D, 0x200D)]
    [InlineData(0x202E, 0x202E)]
    [InlineData(0xFEFF, 0xFEFF)]
    [InlineData(0x41, 0x41)]
    [InlineData(0x20, 0x20)]
    [InlineData(0x0600, 0x0600)]
    [InlineData(0xD800, 0xD800)]
    [InlineData(0x1F600, 0x1F600)]
    public void The_shaper_is_given(int codePoint, int expected) =>
        Assert.Equal(expected, TextCharacters.ShapingCodePoint(codePoint));

    // ---- the characters that the shaper hides --------------------------------------------------------------------------

    [Fact]
    public void The_characters_that_the_shaper_hides_are_invisible()
    {
        foreach (var (first, last) in HiddenByTheShaper)
        {
            for (var codePoint = first; codePoint <= last; codePoint++)
            {
                Assert.True(TextCharacters.IsHiddenByShaper(codePoint), $"U+{codePoint:X4}");
                Assert.True(TextCharacters.IsInvisible(codePoint), $"U+{codePoint:X4}");
            }
        }
    }

    // The ranges just outside the hidden ones are characters that are drawn.
    [Theory]
    [InlineData(0x00AC)]
    [InlineData(0x00AE)]
    [InlineData(0x034E)]
    [InlineData(0x0350)]
    [InlineData(0x061B)]
    [InlineData(0x061D)]
    [InlineData(0x17B3)]
    [InlineData(0x17B6)]
    [InlineData(0x180A)]
    [InlineData(0x180F)] // Mongolian free variation selector four: a default ignorable character that HarfBuzz does not hide
    [InlineData(0x200A)]
    [InlineData(0x2010)]
    [InlineData(0x202F)]
    [InlineData(0x205F)]
    [InlineData(0x2070)]
    [InlineData(0xFDFF)]
    [InlineData(0xFE10)]
    [InlineData(0xFEFE)]
    [InlineData(0xFF00)]
    [InlineData(0xFFF9)]
    [InlineData(0x1D172)]
    [InlineData(0x1D17B)]
    [InlineData(0xDFFFF)]
    [InlineData(0xE1000)]
    [InlineData(0x115F)] // Hangul fillers are default ignorable in Unicode and are drawn (as blank glyphs) by HarfBuzz
    [InlineData(0x3164)]
    [InlineData(0xFFA0)]
    [InlineData(0x1BCA0)]
    public void The_characters_next_to_the_hidden_ones_are_not_hidden(int codePoint)
    {
        Assert.False(TextCharacters.IsHiddenByShaper(codePoint));
        Assert.False(TextCharacters.IsInvisible(codePoint));
    }

    // The list of the hidden characters is HarfBuzz's own and the library has to follow it: a character that this list
    // misses is drawn as a box with the width of a letter, one that it has too many leaves a gap in the text with no glyph.
    // So every code point is asked of HarfBuzz: a character in the middle of two digits is hidden if HarfBuzz puts the glyph
    // of the space there and gives it no advance. (Digits and not letters: a letter and a mark may make a single glyph.)
    [Fact]
    public void The_list_of_hidden_characters_is_the_one_of_HarfBuzz()
    {
        using var face = TestFonts.Latin();
        Assert.True(face.TryGetGlyph(' ', out var space));
        var problems = new List<string>();

        foreach (var codePoint in AllCodePoints())
        {
            var glyphs = RawShaping.Shape(face, "1" + char.ConvertFromUtf32(codePoint) + "1", rightToLeft: false);
            var hidden = glyphs.Length == 3 && glyphs[1].Id == space && glyphs[1].XAdvance == 0;
            if (hidden != TextCharacters.IsHiddenByShaper(codePoint) && problems.Count < 20)
            {
                problems.Add($"U+{codePoint:X4}: HarfBuzz {(hidden ? "hides" : "draws")} it, the library says {(hidden ? "drawn" : "hidden")}");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // ---- format characters that are drawn --------------------------------------------------------------------------------

    [Fact]
    public void Every_format_character_is_invisible_but_those_that_are_drawn()
    {
        var drawn = new List<int>();
        foreach (var codePoint in AllCodePoints().Where(codePoint => UnicodeProperties.GetGeneralCategory(codePoint) == UnicodeCategory.Format))
        {
            if (TextCharacters.IsInvisible(codePoint))
            {
                Assert.True(TextCharacters.IsHiddenByShaper(codePoint), $"U+{codePoint:X4} is invisible and HarfBuzz does not hide it");
            }
            else
            {
                drawn.Add(codePoint);
            }
        }

        // The characters that this version of Unicode has as format characters and that are drawn, all of them: a new one that
        // a later version adds must be decided on, so it is a failure here.
        var expected = FormatCharactersThatAreDrawn.SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1)).ToArray();
        Assert.Equal(expected, drawn.ToArray());
    }

    [Fact]
    public void A_format_character_that_is_drawn_is_given_to_the_shaper_as_it_is_and_has_to_have_a_glyph()
    {
        foreach (var (first, last) in FormatCharactersThatAreDrawn)
        {
            for (var codePoint = first; codePoint <= last; codePoint++)
            {
                Assert.False(TextCharacters.IsInvisible(codePoint), $"U+{codePoint:X4}");
                Assert.Equal(codePoint, TextCharacters.ShapingCodePoint(codePoint));
            }
        }
    }

    // ---- ordinary characters ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x41)]
    [InlineData(0x7A)]
    [InlineData(0x30)]
    [InlineData(0x20)]
    [InlineData(0x09)]
    [InlineData(0xA0)] // no-break space
    [InlineData(0x2003)] // em space
    [InlineData(0x3000)] // ideographic space
    [InlineData(0x0301)] // a combining mark
    [InlineData(0x0634)]
    [InlineData(0x4E2D)]
    [InlineData(0xFFFD)]
    [InlineData(0x1F600)]
    [InlineData(0xD800)] // half of a surrogate pair: drawn as a placeholder, and reported
    [InlineData(0xDFFF)]
    [InlineData(0x10FFFF)]
    public void Ordinary_characters_are_not_invisible(int codePoint) => Assert.False(TextCharacters.IsInvisible(codePoint));

    // ---- marks -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x0301, true)] // Mn
    [InlineData(0x064E, true)] // Mn, Arabic fatha
    [InlineData(0x0903, true)] // Mc, Devanagari sign visarga
    [InlineData(0x20DD, true)] // Me, combining enclosing circle
    [InlineData(0x034F, false)] // Mn, combining grapheme joiner: hidden by the shaper
    [InlineData(0xFE0F, false)] // Mn, variation selector 16: hidden
    [InlineData(0xE0100, false)] // Mn, variation selector 17: hidden
    [InlineData(0x180B, false)] // Mn, Mongolian free variation selector: hidden
    [InlineData(0x17B4, false)] // Mn, Khmer vowel inherent Aq: hidden
    [InlineData(0x200D, false)] // zero width joiner: Cf
    [InlineData(0x41, false)]
    [InlineData(0x31, false)]
    [InlineData(0x20, false)]
    [InlineData(0x0640, false)] // Arabic tatweel: Lm
    [InlineData(0xD800, false)]
    public void A_mark_goes_with_the_character_before_it_unless_it_is_hidden(int codePoint, bool expected) =>
        Assert.Equal(expected, TextCharacters.IsMark(codePoint));

    // ---- reading code points -----------------------------------------------------------------------------------------------

    [Fact]
    public void A_surrogate_pair_is_one_code_point_and_a_surrogate_alone_is_one_of_its_own()
    {
        const string text = "a\uD83D\uDE00\uD800b\uDC00\uD83D";

        Assert.Equal((0x61, 1), Read(text, 0));
        Assert.Equal((0x1F600, 2), Read(text, 1)); // a pair
        Assert.Equal((0xD800, 1), Read(text, 3)); // a high surrogate and then a letter
        Assert.Equal((0x62, 1), Read(text, 4));
        Assert.Equal((0xDC00, 1), Read(text, 5)); // a low surrogate alone
        Assert.Equal((0xD83D, 1), Read(text, 6)); // a high surrogate at the end
    }

    private static (int CodePoint, int Units) Read(string text, int index)
    {
        var codePoint = TextCharacters.CodePointAt(text, index, out var units);
        return (codePoint, units);
    }

    // ---- what the shaper does with the invisible characters -----------------------------------------------------------------

    // Every character that is invisible, put between two letters: it is shaped without an error and comes out as no ink and
    // no width. A glyph that draws something (the box of a character that the font does not have, the glyph of a control that
    // the font has for no good reason: Noto Sans has one for U+2028) or that has an advance would be a character that was not
    // made invisible. The shaped glyph of the character is the glyph of the space, which draws nothing.
    [Fact]
    public void Every_invisible_character_shapes_to_no_ink_and_no_width()
    {
        using var face = TestFonts.Latin();
        Assert.True(face.TryGetGlyph(' ', out var space));
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        var problems = new List<string>();
        var checkedCount = 0;

        foreach (var codePoint in AllCodePoints().Where(TextCharacters.IsInvisible))
        {
            var text = "a" + char.ConvertFromUtf32(codePoint) + "b";
            var item = new TextItem(0, text.Length, 0, UnicodeScript.Latin, null);
            var shaped = ShapedItem.Create(item, text, face, style);
            checkedCount++;

            // Three glyphs: a, the invisible one, b; or two, if HarfBuzz has dropped the invisible one.
            var run = shaped.Run;
            var ok = run.GlyphIds.Length == 3
                ? run.GlyphIds[1] == space && run.AdvancesFixed[1] == 0 && run.AdvancesFixed[0] > 0 && run.AdvancesFixed[2] > 0
                : run.GlyphIds.Length == 2 && run.AdvancesFixed.All(advance => advance > 0);
            if (!ok && problems.Count < 20)
            {
                problems.Add($"U+{codePoint:X4}: glyphs {string.Join(",", run.GlyphIds)} advances {string.Join(",", run.AdvancesFixed)}");
            }
        }

        Assert.True(checkedCount > 4000, $"Only {checkedCount} invisible characters were tried.");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_shaped_text_of_a_glyph_run_never_has_a_NUL()
    {
        using var face = TestFonts.Latin();
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        var text = "a\u0000b\u0001c";
        var shaped = ShapedItem.Create(new TextItem(0, text.Length, 0, UnicodeScript.Latin, null), text, face, style);

        Assert.DoesNotContain((byte)0, shaped.Run.Utf8Text);
        Assert.Equal("a\u200Bb\u200Bc", Encoding.UTF8.GetString(shaped.Run.Utf8Text));
    }
}
