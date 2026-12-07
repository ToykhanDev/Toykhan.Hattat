using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// Pins what one widely used reader (poppler's pdftotext) extracts from the gate page.
/// Builds of the tool differ in exactly the behaviour pinned here (the pdftotext that ships with
/// Git for Windows, for one, reads the ligature line correctly), so the tests run only where
/// HATTAT_REQUIRE_POPPLER=1 says the reference build is installed: the Linux x64 CI job.
/// Everywhere else they return without asserting.
/// </summary>
public class PopplerReaderTests
{
    [Fact]
    public void Poppler_reads_latin_and_chinese_lines_exactly()
    {
        var lines = PdfToText(GatePage.RenderPdf());
        if (lines is null)
        {
            return;
        }

        Assert.Contains(TestText.Turkish, lines);
        Assert.Contains(TestText.Chinese, lines);
    }

    [Fact]
    public void Poppler_reads_arabic_exactly_when_letters_are_single_glyphs()
    {
        using var face = TestFonts.ArabicLigature();
        var run = HarfBuzzShaper.Shape(face, TestText.ArabicNoLigature, 14, RunDirection.RightToLeft);
        using var typeface = SkiaTypefaceFactory.Create(face.Data, 0);
        var lines = PdfToText(GatePdf.Render(new[] { run }, _ => typeface));
        if (lines is null)
        {
            return;
        }

        Assert.Contains(TestText.ArabicNoLigature, lines);
    }

    [Fact]
    public void Poppler_adds_spaces_around_letters_drawn_with_separate_mark_glyphs()
    {
        var lines = PdfToText(GatePage.RenderPdf());
        if (lines is null)
        {
            return;
        }

        // Known deviation of this reader: every letter is right and in order, but a space appears
        // next to each letter that the font draws as a base glyph plus a dot glyph.
        // If it ever goes away, the first assertion says so.
        Assert.DoesNotContain(TestText.ArabicNoLigature, lines);
        var letters = TestText.ArabicNoLigature.Replace(" ", "");
        Assert.Contains(letters, lines.Select(line => line.Replace(" ", "")));
    }

    [Fact]
    public void Poppler_swaps_the_letters_of_rtl_ligature_clusters()
    {
        var lines = PdfToText(GatePage.RenderPdf());
        if (lines is null)
        {
            return;
        }

        // Known deviation of this reader: the two letters of a lam-alef ligature come out swapped.
        // If it ever goes away, the first assertion says so.
        Assert.DoesNotContain(TestText.ArabicLamAlef, lines);
        Assert.Contains("\u0628\u064A\u0627\u0646 \u0627\u0644\u0634\u062D\u0646\u0629 \u0645\u064A\u0646\u0627\u0621 \u062C\u062F\u0629 \u0627\u0625\u0644\u0633\u0627\u0644\u0645\u064A", lines);
    }

    /// <summary>Runs "pdftotext file -" and returns the trimmed lines without Unicode format characters; null where the reference build is not required.</summary>
    private static string[]? PdfToText(byte[] pdf)
    {
        if (Environment.GetEnvironmentVariable("HATTAT_REQUIRE_POPPLER") != "1")
        {
            return null;
        }

        var path = Path.Combine(Path.GetTempPath(), $"hattat-gate-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, pdf);
        try
        {
            var start = new ProcessStartInfo("pdftotext")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
            };
            start.ArgumentList.Add("-enc");
            start.ArgumentList.Add("UTF-8");
            start.ArgumentList.Add(path);
            start.ArgumentList.Add("-");

            Process process;
            try
            {
                process = Process.Start(start)!;
            }
            catch (Win32Exception)
            {
                Assert.Fail("pdftotext is required here (HATTAT_REQUIRE_POPPLER=1) but was not found on PATH.");
                return null;
            }

            using (process)
            {
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, $"pdftotext failed with exit code {process.ExitCode}: {error}");
                return output
                    .Split('\n')
                    .Select(line => new string(line.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim())
                    .Where(line => line.Length > 0)
                    .ToArray();
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
