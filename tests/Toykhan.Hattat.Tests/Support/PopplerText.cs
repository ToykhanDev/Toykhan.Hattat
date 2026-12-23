using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Reads the text of a PDF with the reference reader, poppler's pdftotext (see <see cref="RequiresPopplerFactAttribute"/>).</summary>
internal static class PopplerText
{
    /// <summary>Runs "pdftotext file -" and returns the trimmed lines without Unicode format characters.</summary>
    public static string[] PdfToText(byte[] pdf)
    {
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
            catch (Win32Exception ex)
            {
                // Assert.Fail does not tell the compiler that it never returns, so the failure is thrown directly.
                throw new Xunit.Sdk.XunitException("pdftotext is required here (HATTAT_REQUIRE_POPPLER=1) but was not found on PATH.", ex);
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
