using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Fonts;

/// <summary>
/// The parts of the matcher that text layout builds on besides Match and Resolve: the primary face, the fallback chain,
/// the variable-font query and the glyph check of a face. Matching and the chain itself are in FontCollectionTests.
/// </summary>
public class FontMatcherTests
{
    private const string Regular = "NotoSans-Regular.ttf";
    private const string Bold = "NotoSans-Bold.ttf";
    private const string Variable = "HattatTestVariable.ttf";
    private const string Arabic = "NotoSansArabic-Regular.ttf";

    [Fact]
    public void MatchPrimary_gives_the_face_of_a_registered_family()
    {
        using var fonts = Collection(Regular, Bold);

        var face = fonts.Matcher.MatchPrimary("noto sans", 700, false, out var familyFound, out var substituted);

        Assert.True(familyFound);
        Assert.False(substituted);
        Assert.Equal(700, FontMetadataReader.Read(face).Weight);
    }

    [Fact]
    public void MatchPrimary_flags_a_weight_that_had_to_be_replaced()
    {
        using var fonts = Collection(Regular, Bold);

        var face = fonts.Matcher.MatchPrimary("Noto Sans", 600, true, out var familyFound, out var substituted);

        Assert.True(familyFound);
        Assert.True(substituted);
        Assert.Equal(700, FontMetadataReader.Read(face).Weight);
    }

    [Fact]
    public void MatchPrimary_uses_the_first_family_of_the_chain_when_the_family_is_not_registered()
    {
        using var fonts = Collection(Arabic, Regular, Bold);
        fonts.SetFallback("Noto Sans", "Noto Sans Arabic");

        var face = fonts.Matcher.MatchPrimary("No such family", 700, false, out var familyFound, out var substituted);

        Assert.False(familyFound);
        var metadata = FontMetadataReader.Read(face);
        Assert.Equal("Noto Sans", metadata.Family); // the first of the chain, which is not the first that was registered
        Assert.Equal(700, metadata.Weight); // the weight is matched in that family
        Assert.False(substituted);

        face = fonts.Matcher.MatchPrimary("No such family", 500, false, out familyFound, out substituted);
        Assert.False(familyFound);
        Assert.True(substituted);
        Assert.Equal(400, FontMetadataReader.Read(face).Weight);
    }

    [Fact]
    public void MatchPrimary_fails_when_the_family_is_not_registered_and_there_is_no_chain()
    {
        using var fonts = Collection(Regular);
        var matcher = fonts.Matcher;

        var ex = Assert.Throws<HattatFontException>(() => matcher.MatchPrimary("No such family", 400, false, out _, out _));

        Assert.Contains("No such family", ex.Message);
    }

    [Fact]
    public void MatchPrimary_fails_for_a_collection_without_fonts()
    {
        using var fonts = new FontCollection();
        var matcher = fonts.Matcher;

        Assert.Throws<HattatFontException>(() => matcher.MatchPrimary("Noto Sans", 400, false, out _, out _));
        Assert.Null(matcher.Match("Noto Sans", 400, false, out _));
        Assert.Null(matcher.Resolve("Noto Sans", 400, false, 'A', out _));
    }

    [Fact]
    public void The_matcher_reports_the_chain_the_collection_had_when_it_was_first_used()
    {
        using var withoutChain = Collection(Regular, Arabic);
        using var withChain = Collection(Regular, Arabic);
        withChain.SetFallback("noto sans arabic", "Noto Sans");

        Assert.Empty(withoutChain.Matcher.Fallback);
        Assert.Equal(new[] { "Noto Sans Arabic", "Noto Sans" }, withChain.Matcher.Fallback);
    }

    [Fact]
    public void IsVariable_is_answered_from_what_was_read_when_the_font_was_added()
    {
        using var fonts = new FontCollection();
        fonts.Add(TestFonts.Bytes(Regular));
        fonts.Add(TestFonts.Bytes(Arabic));
        using var variable = Collection(Variable);

        var latin = fonts.Matcher.Match("Noto Sans", 400, false, out _)!;
        var arabic = fonts.Matcher.Match("Noto Sans Arabic", 400, false, out _)!;
        var variableFace = variable.Matcher.Match("Noto Sans", 400, false, out _)!;

        Assert.False(fonts.Matcher.IsVariable(latin));
        Assert.False(fonts.Matcher.IsVariable(arabic));
        Assert.True(variable.Matcher.IsVariable(variableFace));
    }

    [Fact]
    public void IsVariable_rejects_a_face_that_does_not_belong_to_the_collection()
    {
        using var fonts = Collection(Regular);
        using var stranger = TestFonts.Latin();
        var matcher = fonts.Matcher;

        Assert.Throws<ArgumentException>(() => matcher.IsVariable(stranger));
        Assert.Throws<ArgumentNullException>(() => matcher.IsVariable(null!));
    }

    [Fact]
    public void Arguments_are_checked()
    {
        using var fonts = Collection(Regular);
        var matcher = fonts.Matcher;

        Assert.Throws<ArgumentNullException>(() => matcher.Match(null!, 400, false, out _));
        Assert.Throws<ArgumentNullException>(() => matcher.Resolve(null!, 400, false, 'A', out _));
        Assert.Throws<ArgumentNullException>(() => matcher.MatchPrimary(null!, 400, false, out _, out _));

        foreach (var weight in new[] { 0, -1, 1001, int.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => matcher.Match("Noto Sans", weight, false, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => matcher.Resolve("Noto Sans", weight, false, 'A', out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => matcher.MatchPrimary("Noto Sans", weight, false, out _, out _));
        }

        foreach (var codePoint in new[] { -1, 0x110000, int.MaxValue, int.MinValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => matcher.Resolve("Noto Sans", 400, false, codePoint, out _));
        }

        // The ends of the range are fine, and so is half of a surrogate pair, which text layout passes on for broken text:
        // no font has a glyph for it.
        foreach (var weight in new[] { 1, 1000 })
        {
            Assert.NotNull(matcher.Match("Noto Sans", weight, false, out _));
        }

        _ = matcher.Resolve("Noto Sans", 400, false, 0, out _); // U+0000 is a code point like any other

        foreach (var codePoint in new[] { 0xD800, 0xDFFF, 0x10FFFF })
        {
            Assert.Null(matcher.Resolve("Noto Sans", 400, false, codePoint, out var substituted));
            Assert.False(substituted);
        }
    }

    [Fact]
    public void TryGetGlyph_tells_whether_a_face_has_a_glyph_for_a_code_point()
    {
        using var latin = TestFonts.Latin();
        using var arabic = TestFonts.Arabic();

        Assert.True(latin.TryGetGlyph('A', out var glyph));
        Assert.NotEqual(0u, glyph);
        Assert.True(arabic.TryGetGlyph(0x0634, out glyph));
        Assert.NotEqual(0u, glyph);

        Assert.False(latin.TryGetGlyph(0x0634, out glyph)); // an Arabic letter in a Latin font
        Assert.Equal(0u, glyph);
        Assert.False(arabic.TryGetGlyph('A', out _));
        Assert.False(latin.TryGetGlyph(0x1F600, out _));
        Assert.False(latin.TryGetGlyph(0xD800, out _)); // half of a surrogate pair
        Assert.False(latin.TryGetGlyph(-1, out _));
        Assert.False(latin.TryGetGlyph(0x110000, out _));
    }

    [Fact]
    public void TryGetGlyph_is_refused_on_a_disposed_face()
    {
        var face = TestFonts.Latin();
        face.Dispose();

        Assert.Throws<ObjectDisposedException>(() => face.TryGetGlyph('A', out _));
    }

    private static FontCollection Collection(params string[] files)
    {
        var fonts = new FontCollection();
        foreach (var file in files)
        {
            fonts.Add(TestFonts.Bytes(file));
        }

        return fonts;
    }
}
