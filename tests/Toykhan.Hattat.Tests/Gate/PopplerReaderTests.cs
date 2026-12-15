using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// Pins what one widely used reader (poppler's pdftotext) extracts from the gate page.
/// Builds of the tool differ in exactly the behaviour pinned here (the pdftotext that ships with
/// Git for Windows, for one, reads the ligature line correctly), so the tests run only where
/// HATTAT_REQUIRE_POPPLER=1 says the reference build is installed: the Linux x64 CI job.
/// Everywhere else they are reported as skipped.
/// </summary>
public class PopplerReaderTests
{
    [RequiresPopplerFact]
    public void Poppler_reads_latin_and_chinese_lines_exactly()
    {
        var lines = PopplerText.PdfToText(GatePage.RenderPdf());
        Assert.Contains(TestText.Turkish, lines);
        Assert.Contains(TestText.Chinese, lines);
    }

    [RequiresPopplerFact]
    public void Poppler_reads_arabic_exactly_when_letters_are_single_glyphs()
    {
        using var face = TestFonts.ArabicLigature();
        var run = HarfBuzzShaper.Shape(face, TestText.ArabicNoLigature, 14, RunDirection.RightToLeft);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        var lines = PopplerText.PdfToText(GatePdf.Render(new[] { run }, _ => typeface));
        Assert.Contains(TestText.ArabicNoLigature, lines);
    }

    [RequiresPopplerFact]
    public void Poppler_adds_spaces_around_letters_drawn_with_separate_mark_glyphs()
    {
        var lines = PopplerText.PdfToText(GatePage.RenderPdf());

        // Known deviation of this reader: every letter is right and in order, but a space appears
        // next to each letter that the font draws as a base glyph plus a dot glyph.
        // If it ever goes away, the first assertion says so.
        Assert.DoesNotContain(TestText.ArabicNoLigature, lines);
        var letters = TestText.ArabicNoLigature.Replace(" ", "");
        Assert.Contains(letters, lines.Select(line => line.Replace(" ", "")));
    }

    [RequiresPopplerFact]
    public void Poppler_swaps_the_letters_of_rtl_ligature_clusters()
    {
        var lines = PopplerText.PdfToText(GatePage.RenderPdf());

        // Known deviation of this reader: the two letters of a lam-alef ligature come out swapped.
        // If it ever goes away, the first assertion says so.
        Assert.DoesNotContain(TestText.ArabicLamAlef, lines);
        Assert.Contains("\u0642\u0627\u0626\u0645\u0629 \u0627\u0625\u0644\u0635\u062F\u0627\u0631\u0627\u062A \u0627\u0644\u0643\u0627\u0644\u0633\u064A\u0643\u064A\u0629 \u0641\u064A \u0627\u0644\u0645\u0643\u062A\u0628\u0629", lines);
    }
}
