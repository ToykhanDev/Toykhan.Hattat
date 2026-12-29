using System.Buffers.Binary;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// A family name comes from a font file or from data, so a message shows its control, format and line separator characters and its lone
/// surrogates as U+FFFD; the name itself is stored and matched as it is.
/// </summary>
public class FontNameInMessagesTests
{
    // Nine code units, as "Noto Sans" has, so that it can be written over the name of a test font: a line feed, a right-to-left override,
    // a line separator, a paragraph separator, a zero width space and a bell.
    private const string FontName = "No\u000A\u202E\u2028\u2029\u200B\u0007s";

    private const string ShownFontName = "No\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD\uFFFDs";

    // A name of data: a C1 control, a bidirectional isolate, a format character outside the basic plane (U+E0001), a lone high and a lone
    // low surrogate, and a supplementary letter (U+20000), which stays.
    private const string AskedName = "Shelf\u0085\u2066\U000E0001\uD800x\uDC00\U00020000";

    private const string ShownAskedName = "Shelf\uFFFD\uFFFD\uFFFD\uFFFDx\uFFFD\U00020000";

    [Fact]
    public void An_unregistered_family_is_shown_clean_when_there_is_no_fallback()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var error = Assert.Throws<HattatFontException>(() => TextLayout.Create("a", Style(AskedName), fonts));

        Assert.Equal(
            $"No font of the family '{ShownAskedName}' is registered, and there is no fallback family to use instead.", error.Message,
            StringComparer.Ordinal);
    }

    [Fact]
    public void An_unregistered_fallback_family_is_shown_clean()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");

        var error = Assert.Throws<ArgumentException>(() => fonts.SetFallback(AskedName));

        Assert.StartsWith($"No font of the family '{ShownAskedName}' is registered, so", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_names_of_a_family_that_is_not_found_are_shown_clean()
    {
        using var fonts = Renamed("NotoSans-Regular.ttf");
        fonts.SetFallback(FontName);

        var layout = TextLayout.Create("a", Style(AskedName), fonts);

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(
            $"No font of the family '{ShownAskedName}' is registered; the first family of the fallback chain, '{ShownFontName}', is used instead.",
            warning.Message, StringComparer.Ordinal);
    }

    [Fact]
    public void A_font_keeps_its_name_and_the_substituted_weight_warning_shows_it_clean()
    {
        using var fonts = Renamed("NotoSans-Regular.ttf");

        var layout = TextLayout.Create("a", Style(FontName) with { Weight = 700 }, fonts);

        OrdinalAssert.Equal([FontName], fonts.Families);
        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.FontWeightSubstituted, warning.Kind);
        Assert.StartsWith($"The font family '{ShownFontName}' has no ", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_variable_font_warning_shows_the_name_clean()
    {
        using var fonts = Renamed("HattatTestVariable.ttf");

        var layout = TextLayout.Create("a", Style(FontName), fonts);

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(HattatWarningKind.VariableFontDefaultInstance, warning.Kind);
        Assert.StartsWith($"The font '{ShownFontName}' is a variable font;", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_missing_glyph_warning_shows_the_name_clean()
    {
        using var fonts = Renamed("NotoSans-Regular.ttf");

        var layout = TextLayout.Create("\u4E00", Style(FontName), fonts);

        var warning = Assert.Single(layout.Warnings);
        Assert.Equal(
            $"The font '{ShownFontName}' has no glyph for U+4E00, and no font of the fallback chain could be used for it; "
            + $"the placeholder glyph of '{ShownFontName}' is used.",
            warning.Message, StringComparer.Ordinal);
    }

    [Fact]
    public void The_missing_glyph_error_shows_the_name_clean()
    {
        using var fonts = Renamed("NotoSans-Regular.ttf");
        var options = new TextLayoutOptions { MissingGlyphs = MissingGlyphBehavior.ThrowException };

        var error = Assert.Throws<HattatFontException>(() => TextLayout.Create("\u4E00", Style(FontName), fonts, options));

        Assert.StartsWith($"No glyph for U+4E00 is available: the font '{ShownFontName}' has none,", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_template_error_of_an_unregistered_family_shows_it_clean()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(), TemplateSamples.Detail, 0, e => e with { Style = TemplateSamples.Style() with { FontFamily = AskedName } });

        var error = Assert.Single(TemplateValidator.Validate(template, fonts));

        Assert.Equal(
            $"The font family '{ShownAskedName}' of the text style is not registered in the fonts of the report.", error.Message,
            StringComparer.Ordinal);
    }

    private static TextStyle Style(string family) => new() { FontFamily = family, Size = 10 };

    // A collection of one test font whose family name "Noto Sans" is overwritten by FontName, in the file.
    private static FontCollection Renamed(string file)
    {
        var font = TestFonts.Bytes(file);
        var record = TestFonts.NameRecords(font, 1).Single();
        var table = TestFonts.TableRange(font, "name").Offset;
        var storage = table + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(table + 4));
        var offset = storage + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(record + 10));
        Assert.Equal(FontName.Length * 2, BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(record + 8)));
        Encoding.BigEndianUnicode.GetBytes(FontName, font.AsSpan(offset));

        var fonts = new FontCollection();
        fonts.Add(font);
        return fonts;
    }
}
