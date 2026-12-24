using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Skia;
using Toykhan.Hattat.Tests.Support;
using UglyToad.PdfPig;

namespace Toykhan.Hattat.Tests.Output;

/// <summary>
/// The title, the author, the other texts and the date of <see cref="DocumentOptions"/>: what the PDF has of them. The date is the part that the
/// drawing library does not write right (it adds the offset of the machine to a time that it was given in UTC), so the field is written again before
/// it is out.
/// </summary>
public class PdfInformationTests
{
    private static readonly DateTimeOffset Created = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);
    private const string CreatedInFile = "D:20250304050607+00'00'";
    private const string Trap = "/CreationDate (D:19990101000000+00'00')";

    private static DocumentOptions Options() => new() { Fonts = new FontCollection() };

    private static Document Build(DocumentOptions options)
    {
        var document = new Document(options);
        var box = new Rectangle { Width = Length.Pt(50), Height = Length.Pt(20), Fill = Color.Black };
        document.AddPage(PageSize.A4, Length.Pt(20)).AddRectangle(box);
        return document;
    }

    // The file as each of the two ways of saving gives it: they are the same bytes, which is checked here.
    private static byte[] Save(Document document)
    {
        using var whole = new MemoryStream();
        document.SavePdf(whole);
        using var paged = new MemoryStream();
        document.SavePdfAsync(paged).GetAwaiter().GetResult();
        Assert.Equal(whole.ToArray(), paged.ToArray());
        return whole.ToArray();
    }

    private static string Raw(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    [Theory]
    [InlineData("Sipari\U0000015F \U000000F6zeti: \U00000130kinci raf\U00000131n \U000000E7izelgesi (\U0000011F, \U000000FC)")]
    [InlineData("\U00000628\U0000064A\U00000627\U00000646 \U00000627\U00000644\U00000643\U0000062A\U00000628 2025")]
    [InlineData("Order 481 (copy) \\ Book Corner")]
    public void The_pdf_has_the_six_fields_as_they_were_given(string title)
    {
        var document = Build(Options() with
        {
            Title = title,
            Author = "A. Reader \U0000015E",
            Subject = "Books (two shelves)",
            Keywords = "order, shelf, \U00000643\U0000062A\U00000627\U00000628",
            Creator = "Shelf List \U0001F4DA",
            Created = Created,
        });

        using var read = PdfDocument.Open(Save(document));

        Assert.Equal(title, read.Information.Title, StringComparer.Ordinal);
        Assert.Equal("A. Reader \U0000015E", read.Information.Author, StringComparer.Ordinal);
        Assert.Equal("Books (two shelves)", read.Information.Subject, StringComparer.Ordinal);
        Assert.Equal("order, shelf, \U00000643\U0000062A\U00000627\U00000628", read.Information.Keywords, StringComparer.Ordinal);
        Assert.Equal("Shelf List \U0001F4DA", read.Information.Creator, StringComparer.Ordinal);
        Assert.Equal(CreatedInFile, read.Information.CreationDate, StringComparer.Ordinal);
        Assert.Null(read.Information.Producer);
        Assert.Null(read.Information.ModifiedDate);
    }

    [Theory]
    [InlineData("Title")]
    [InlineData("Author")]
    [InlineData("Subject")]
    [InlineData("Keywords")]
    [InlineData("Creator")]
    public void A_field_that_is_given_alone_is_the_only_one_that_is_written(string field)
    {
        var text = Raw(Save(Build(With(Options(), field, "Night shelf"))));

        foreach (var key in new[] { "Title", "Author", "Subject", "Keywords", "Creator", "Producer", "CreationDate", "ModDate" })
        {
            Assert.Equal(key == field, text.Contains($"/{key} ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_date_that_is_given_alone_is_the_only_field_that_is_written()
    {
        var text = Raw(Save(Build(Options() with { Created = Created })));

        Assert.Contains($"/CreationDate ({CreatedInFile})>>", text, StringComparison.Ordinal);
        foreach (var key in new[] { "Title", "Author", "Subject", "Keywords", "Creator", "Producer", "ModDate" })
        {
            Assert.DoesNotContain($"/{key} ", text, StringComparison.Ordinal);
        }
    }

    // The reference is the file that the drawing library writes with its default information, which is what a document with no information was
    // written with.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_document_with_no_information_is_the_same_file_as_before(string? nothing)
    {
        var document = Build(Options() with { Title = nothing, Author = nothing, Subject = nothing, Keywords = nothing, Creator = nothing });
        var lists = document.BuildDisplayLists();
        using var reference = new MemoryStream();
        using (var typefaces = new SkiaTypefaceCache(lists, subset: true))
        using (var images = new SkiaImageCache(lists))
        using (var file = SKDocument.CreatePdf(reference, SKDocumentPdfMetadata.Default))
        {
            var canvas = file.BeginPage(lists[0].WidthFixed / 64f, lists[0].HeightFixed / 64f);
            SkiaDisplayListRenderer.Draw(canvas, lists[0], typefaces, PartOrder.Text, images, links: true);
            file.EndPage();
            file.Close();
        }

        var saved = Save(document);

        Assert.Equal(Convert.ToHexString(SHA256.HashData(reference.ToArray())), Convert.ToHexString(SHA256.HashData(saved)));
    }

    [Fact]
    public void A_text_of_spaces_is_written()
    {
        using var read = PdfDocument.Open(Save(Build(Options() with { Title = "   " })));

        Assert.Equal("   ", read.Information.Title, StringComparer.Ordinal);
    }

    // Line ends are written as escapes, so that the end of the information dictionary (a line end and "endobj") is not made by a text.
    [Fact]
    public void Control_characters_in_a_text_give_a_file_that_reads_and_has_the_date()
    {
        const string Title = "one\nendobj\n" + Trap + "\r\ntwo\0three\u0001";
        using var read = PdfDocument.Open(Save(Build(Options() with { Title = Title, Keywords = "a\0b", Created = Created })));

        Assert.Equal(Title, read.Information.Title, StringComparer.Ordinal);
        Assert.Equal("a\0b", read.Information.Keywords, StringComparer.Ordinal);
        Assert.Equal(CreatedInFile, read.Information.CreationDate, StringComparer.Ordinal);
    }

    public static TheoryData<string, string> Unpaired()
    {
        var data = new TheoryData<string, string>();
        foreach (var field in new[] { "Title", "Author", "Subject", "Keywords", "Creator" })
        {
            data.Add(field, "high");
            data.Add(field, "low");
            data.Add(field, "reversed");
        }

        return data;
    }

    // The text is made in the test: a surrogate with no pair is not a value that the runner of the tests can carry from one to the other.
    [Theory]
    [MemberData(nameof(Unpaired))]
    public void A_surrogate_that_has_no_pair_is_refused_when_the_document_is_made(string field, string kind)
    {
        var bad = kind switch
        {
            "high" => "Secret " + (char)0xD83D,
            "low" => (char)0xDCDA + " Secret",
            _ => "Secret " + (char)0xDCDA + (char)0xD83D,
        };

        var error = Assert.Throws<ArgumentException>(() => new Document(With(Options(), field, bad)));

        Assert.Equal("options", error.ParamName);
        Assert.Contains(field, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    // A time with an offset is written as the time in UTC, to the second that it is in: not rounded up.
    [InlineData("2025-03-04T01:30:07.9999999+05:30", "D:20250303200007+00'00'")]
    [InlineData("2025-12-31T23:30:00.5000000-02:00", "D:20260101013000+00'00'")]
    [InlineData("0001-01-01T00:00:00.0000000+00:00", "D:00010101000000+00'00'")]
    [InlineData("9999-12-31T23:59:59.9999999+00:00", "D:99991231235959+00'00'")]
    public void The_date_is_written_in_UTC_to_the_whole_second(string created, string written)
    {
        var when = DateTimeOffset.ParseExact(created, "O", CultureInfo.InvariantCulture);

        using var read = PdfDocument.Open(Save(Build(Options() with { Created = when })));

        Assert.Equal(written, read.Information.CreationDate, StringComparer.Ordinal);
    }

    // The calendars of these cultures are not the one of the file.
    [Theory]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    public void The_date_does_not_depend_on_the_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Assert.Contains($"/CreationDate ({CreatedInFile})", Raw(Save(Build(Options() with { Created = Created }))), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_clock_is_not_read()
    {
        var calls = IlCalls.CalledBy(typeof(PdfInformation)).Concat(IlCalls.CalledBy(typeof(SkiaPdfWriter))).ToArray();

        Assert.NotEmpty(calls);
        foreach (var clock in new[] { ".get_Now", ".get_UtcNow", ".get_Today" })
        {
            Assert.DoesNotContain(calls, call => call.EndsWith(clock, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_title_that_holds_the_pattern_of_the_date_is_left_as_it_is()
    {
        var pdf = Save(Build(Options() with { Title = Trap, Created = Created }));

        using var read = PdfDocument.Open(pdf);

        Assert.Equal(Trap, read.Information.Title, StringComparer.Ordinal);
        Assert.Equal(CreatedInFile, read.Information.CreationDate, StringComparer.Ordinal);

        // In the file the parentheses of the title are escaped, so the pattern is there once: in the field of the date.
        Assert.Equal(1, Raw(pdf).Split("/CreationDate (D:").Length - 1);
    }

    // A JPEG is in the PDF as it is, so a comment in it is bytes of the file; they are on the first page, which is what is held when the date is
    // written.
    [Fact]
    public async Task A_picture_that_holds_the_pattern_of_the_date_is_left_as_it_is()
    {
        var jpeg = TestImages.Jpeg(8, 8, (x, y) => new SKColor((byte)(x * 30), (byte)(y * 30), 90));
        var comment = Encoding.ASCII.GetBytes("\nendobj\n" + Trap);
        byte[] marked = [.. jpeg.AsSpan(0, 2), 0xFF, 0xFE, 0, (byte)(comment.Length + 2), .. comment, .. jpeg.AsSpan(2)];
        var document = new Document(Options() with { Created = Created });
        document.AddPage(PageSize.A4, Length.Pt(20)).AddImage(new ImageBox
        {
            Image = DocumentImage.Load(TestImages.Stream(marked)),
            Width = Length.Pt(40),
            Height = Length.Pt(40),
        });

        var pdf = Save(document);
        using var paged = new MemoryStream();
        await document.SavePdfAsync(paged);

        foreach (var file in new[] { pdf, paged.ToArray() })
        {
            Assert.True(file.AsSpan().IndexOf(marked) > 0, "the file does not hold the bytes of the picture as they were given");
            using var read = PdfDocument.Open(file);
            Assert.Equal(CreatedInFile, read.Information.CreationDate, StringComparer.Ordinal);
        }
    }

    // The information is written by the drawing library at the start of the first page; a long one is held whole there.
    [Fact]
    public void A_long_information_and_many_pages_have_the_date_in_both_ways_of_saving()
    {
        var keywords = new string('k', 200_000);
        var document = Build(Options() with { Keywords = keywords, Created = Created });
        for (var i = 0; i < 5; i++)
        {
            document.AddPage(PageSize.A5, Length.Zero);
        }

        using var read = PdfDocument.Open(Save(document));

        Assert.Equal(6, read.NumberOfPages);
        Assert.Equal(keywords, read.Information.Keywords, StringComparer.Ordinal);
        Assert.Equal(CreatedInFile, read.Information.CreationDate, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_buffer_that_fails_gives_its_own_failure_and_not_that_of_the_date()
    {
        var options = Options() with { Created = Created };
        var lists = Build(options).BuildDisplayLists();
        var information = PdfInformation.From(options);
        static SkiaPdfBuffer Failing() => new(static () => throw new IOException("no room"));
        using var stream = new MemoryStream();

        Assert.Equal("no room", Assert.Throws<IOException>(() => SkiaPdfWriter.Write(lists, stream, Failing, information)).Message);
        var error = await Assert.ThrowsAsync<IOException>(
            () => SkiaPdfWriter.WriteAsync(lists, stream, CancellationToken.None, progress: null, Failing, information));

        Assert.Equal("no room", error.Message);
        Assert.Equal(0, stream.Length);
    }

    private const string Head = "%PDF-1.4\n1 0 obj\n<</Title (a)\n";

    [Fact]
    public void The_field_of_the_date_is_written_over_in_its_place()
    {
        var bytes = Encoding.ASCII.GetBytes(Head + "/CreationDate (D:20000101000000-21'00')>>\nendobj\nrest\n");

        PdfInformation.WriteDate(bytes, Created.UtcDateTime);

        Assert.Equal(Head + "/CreationDate (" + CreatedInFile + ")>>\nendobj\nrest\n", Encoding.ASCII.GetString(bytes), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("/Creator (b)>>\nendobj\n")] // no field
    [InlineData(">>\nendobj\n2 0 obj\n<</CreationDate (D:20000101000000+05'00')>>\nendobj\n")] // a field, but not in the information
    [InlineData("/CreationDate (D:20000101000000Z)>>\nendobj\n")] // shorter
    [InlineData("/CreationDate (D:20000101000000+05'00'00)>>\nendobj\n")] // longer
    [InlineData("/CreationDate (D:20000101000000+05'")] // cut
    [InlineData("/CreationDate (D:20000101000000+05'00')>>")] // no end of the dictionary
    public void A_date_that_cannot_be_written_over_is_an_error_and_nothing_is_changed(string rest)
    {
        var bytes = Encoding.ASCII.GetBytes(Head + rest);

        var error = Assert.Throws<InvalidOperationException>(() => PdfInformation.WriteDate(bytes, Created.UtcDateTime));

        Assert.Contains("date", error.Message, StringComparison.Ordinal);
        Assert.Equal(Head + rest, Encoding.ASCII.GetString(bytes), StringComparer.Ordinal);
    }

    // The zone of a process is read from the variable TZ, so each zone is a process of its own: the same test assembly, started with a startup hook.
    [TimeZoneVariableFact]
    public void The_files_are_the_same_in_every_time_zone()
    {
        using var fonts = TestFonts.Collection();
        using var here = new MemoryStream();
        TimeZoneDocument(fonts).SavePdf(here);
        Assert.Contains("/CreationDate (D:20250704200007+00'00')", Raw(here.ToArray()), StringComparison.Ordinal);
        var expected = Convert.ToBase64String(here.ToArray());

        foreach (var (zone, minutes) in new[] { ("UTC", 0), ("Europe/Athens", 180), ("Asia/Kolkata", 330), ("America/St_Johns", -150) })
        {
            var lines = RunInZone(zone);

            // The zone has taken effect in the process: without this line the test would pass where the variable is not read.
            Assert.Equal(minutes.ToString(CultureInfo.InvariantCulture), lines[0], StringComparer.Ordinal);
            Assert.Equal(expected, lines[1], StringComparer.Ordinal);
            Assert.Equal(expected, lines[2], StringComparer.Ordinal);
        }
    }

    // 4 July: a summer time, at an hour that the offset of a zone takes to another day.
    private static readonly DateTimeOffset ZoneCreated = new(2025, 7, 5, 1, 30, 7, TimeSpan.FromMinutes(330));

    private static Document TimeZoneDocument(FontCollection fonts)
    {
        var document = new Document(new DocumentOptions { Fonts = fonts, Title = "Shelf list", Created = ZoneCreated });
        var page = document.AddPage(PageSize.A5, Length.Mm(10));
        var style = new TextStyle { FontFamily = TestCollections.LatinFamily, Size = 12 };
        page.AddText(new TextBox { Width = Length.Pt(200), Text = "Book Corner", Style = style });
        return document;
    }

    // What the process of a zone does: the offset of its zone at the date in minutes, and the two files.
    internal static void WriteForTimeZone(TextWriter output)
    {
        using var fonts = TestFonts.Collection();
        var document = TimeZoneDocument(fonts);
        using var whole = new MemoryStream();
        document.SavePdf(whole);
        using var paged = new MemoryStream();
        document.SavePdfAsync(paged).GetAwaiter().GetResult();
        output.WriteLine(((int)TimeZoneInfo.Local.GetUtcOffset(ZoneCreated).TotalMinutes).ToString(CultureInfo.InvariantCulture));
        output.WriteLine(Convert.ToBase64String(whole.ToArray()));
        output.WriteLine(Convert.ToBase64String(paged.ToArray()));
    }

    private static string[] RunInZone(string zone)
    {
        var assembly = typeof(PdfInformationTests).Assembly.Location;

        // The runtime folder is shared/Microsoft.NETCore.App/<version> under the folder of the dotnet that runs the tests.
        var dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet"));
        var start = new ProcessStartInfo(dotnet) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(assembly);
        start.Environment["TZ"] = zone;
        start.Environment["DOTNET_STARTUP_HOOKS"] = assembly;
        start.Environment[global::StartupHook.TimeZoneVariable] = "1";

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The process of the zone {zone} did not end.");
        }

        Assert.True(process.ExitCode == 0, $"The process of the zone {zone} ended with {process.ExitCode}: {errors.GetAwaiter().GetResult()}");
        return output.GetAwaiter().GetResult().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static DocumentOptions With(DocumentOptions options, string field, string value) => field switch
    {
        "Title" => options with { Title = value },
        "Author" => options with { Author = value },
        "Subject" => options with { Subject = value },
        "Keywords" => options with { Keywords = value },
        _ => options with { Creator = value },
    };
}
