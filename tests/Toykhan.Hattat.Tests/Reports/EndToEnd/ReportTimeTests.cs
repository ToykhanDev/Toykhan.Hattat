using System.Diagnostics;
using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit.Abstractions;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// How a long report goes: five thousand rows of twelve fields are made into pages and a PDF file (what it costs is measured and written to the
/// output of the test, with no limit: the size of a machine is not a rule), and the time to make a report grows in step with the number of its rows.
/// </summary>
[Collection(LinearTime.CollectionName)]
public sealed class ReportTimeTests(ITestOutputHelper output)
{
    private const int Fields = 12;
    private const double Megabyte = 1024.0 * 1024;

    // A list of twelve fields to a row, in groups of ten rows that have a header and a footer, with a report header, a page header and a page footer.
    private static ReportTemplate Template()
    {
        var elements = new List<ReportElement>();
        var width = 46.0;
        for (var field = 0; field < Fields; field++)
        {
            elements.Add(new ColumnElement
            {
                Column = $"c{field + 1:D2}",
                X = Length.Pt(field * width),
                Width = Length.Pt(width - 2),
                Height = Length.Pt(12),
                Style = BookshopOrder.Style(8),
                Format = field is 6 or 7 or 8 ? new ReportFormat { Decimals = 2, UseGrouping = true } : null,
            });
        }

        var style = BookshopOrder.Style(8);
        var large = BookshopOrder.Style(12);
        return new ReportTemplate
        {
            PageSize = PageSize.A4,
            MarginLeft = Length.Pt(20),
            MarginTop = Length.Pt(20),
            MarginRight = Length.Pt(20),
            MarginBottom = Length.Pt(20),
            Groups = [TemplateSamples.Key("c01")],
            Sorting = [TemplateSamples.Key("c02")],
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.ReportHeader,
                    Height = Length.Pt(20),
                    Elements =
                    [
                        new StaticTextElement { Text = "Stock list", Width = Length.Pt(200), Height = Length.Pt(14), Style = large },
                    ],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.PageHeader,
                    Height = Length.Pt(14),
                    Elements = [new StaticTextElement { Text = "Harbourside Books", Width = Length.Pt(200), Height = Length.Pt(12), Style = style }],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.GroupHeader,
                    GroupLevel = 1,
                    Height = Length.Pt(14),
                    Elements = [new ColumnElement { Column = "c01", Width = Length.Pt(100), Height = Length.Pt(12), Style = BookshopOrder.Style(8) }],
                },
                new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Pt(12), Elements = elements },
                new ReportSection
                {
                    Kind = ReportSectionKind.GroupFooter,
                    GroupLevel = 1,
                    Height = Length.Pt(14),
                    Elements =
                    [
                        new AggregateElement { Function = AggregateFunction.Count, Width = Length.Pt(60), Height = Length.Pt(12), Style = style },
                        new AggregateElement
                        {
                            Function = AggregateFunction.Sum,
                            Column = "c07",
                            X = Length.Pt(80),
                            Width = Length.Pt(80),
                            Height = Length.Pt(12),
                            Style = style,
                        },
                    ],
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.PageFooter,
                    Height = Length.Pt(14),
                    Elements = [new PageNumberElement { Width = Length.Pt(100), Height = Length.Pt(12), Style = style }],
                },
            ],
        };
    }

    private static ReportData Data(int rows) => new(
        Enumerable.Range(1, Fields).Select(field => $"c{field:D2}").ToList(),
        Enumerable.Range(0, rows).Select(row => (IReadOnlyList<object?>)new object?[]
        {
            $"G{row / 10:D5}",
            $"R{row:D6}",
            "Heron",
            "Harbour",
            "Lantern",
            "Almanac",
            row % 97,
            (row % 1000) + 0.25m,
            12345.5m + row,
            new DateOnly(2026, 1 + (row % 12), 1 + (row % 28)),
            row,
            "Shelf " + ((row % 9) + 1),
        }).ToList());

    private static ReportOptions Options(FontCollection fonts) => new() { Fonts = fonts, Culture = CultureInfo.InvariantCulture };

    [Fact]
    public void Five_thousand_rows_of_twelve_fields()
    {
        using var fonts = TestFonts.Collection();
        var template = Template();
        var data = Data(5_000);
        var options = Options(fonts);
        _ = Report.Render(template, Data(200), options); // fonts, shaping and the JIT are warm, as they are in a service that makes reports all day

        GC.Collect();
        var process = Process.GetCurrentProcess();
        var before = process.WorkingSet64;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var stopwatch = Stopwatch.StartNew();
        var result = Report.Render(template, data, options);
        var rendered = stopwatch.Elapsed;
        using var stream = new MemoryStream();
        result.Document.SavePdf(stream);
        var total = stopwatch.Elapsed;
        var made = GC.GetTotalAllocatedBytes(precise: true) - allocated;

        // No limit is set on what a machine takes: the figures are written, and read by whoever looks at them. What is a rule is that the report is
        // complete: all the rows are in it, once, and nothing was left out.
        process.Refresh();
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"5000 rows x 12 fields: {result.Document.Pages.Count} pages; layout and drawing {rendered.TotalMilliseconds:F0} ms; " +
            $"with the PDF {total.TotalMilliseconds:F0} ms; allocated {made / Megabyte:F0} MB; " +
            $"working set {before / Megabyte:F0} MB before and at most {process.PeakWorkingSet64 / Megabyte:F0} MB after; " +
            $"PDF {stream.Length / 1024.0:F0} KB."));
        Assert.Empty(result.Warnings);
        Assert.True(result.Document.Pages.Count > 50);
        var texts = Drawn.Lists(result).SelectMany(Drawn.Texts).ToList();
        Assert.Equal(5_000, texts.Count(text => text.StartsWith('R') && text.Length == 7 && char.IsAsciiDigit(text[^1])));

        // The 500 groups of ten rows: the group of a row is a field of the row, and the header of its group has it too.
        Assert.Equal(5_500, texts.Count(text => text.StartsWith('G') && text.Length == 6));
        Assert.True(stream.Length > 100_000);
    }

    [Fact]
    public void The_time_to_make_a_report_grows_in_step_with_the_number_of_its_rows()
    {
        using var fonts = TestFonts.Collection();
        var template = Template();
        var options = Options(fonts);

        // A report of 50,000 rows takes 6 to 7 seconds of work and as much again for the garbage collector on a fast machine, which is half of the
        // limit for a run that does not end (20 s): a runner that is two or three times slower would fail a test whose rule is the ratio. The limit is
        // for work that never ends, so it is six times as long here.
        var result = LinearTime.AssertLinear(
            "make a report of many rows",
            size: 50_000,
            create: Data,
            work: data =>
            {
                var report = Report.Render(template, data, options);
                return report.Document.Pages.Count;
            },
            hangLimit: TimeSpan.FromSeconds(120));

        // What the time is per row is written, and not judged: it is the size of the machine that sets it. More than a millisecond a row is a finding
        // for the report that is written about the work, not a failure of the test (the ratio above is the rule).
        var large = result.LargeRun.Time.TotalMilliseconds;
        var perRow = large / 50_000;
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"50000 rows: {large:F0} ms ({perRow:F3} ms a row), {result.Large} pages; " +
            $"5000 rows: {result.SmallRun.Time.TotalMilliseconds:F0} ms; ratio {result.Ratio:F2}."));
    }
}
