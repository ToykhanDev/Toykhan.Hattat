using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit.Abstractions;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Deciding where the pieces of a vertical rule are drawn costs the pieces of a page, and for each piece in a chain the elements of its own section:
/// a report with many column lines and many other elements takes time in step with the number of its rows, whether the lines are in one section
/// that is printed over and over (a page has 2,400 column lines) or in a page header and many short rows (a page has 60 rows in a chain).
/// </summary>
[Collection(LinearTime.CollectionName)]
public sealed class ReportTimeLineEndsTests(ITestOutputHelper output)
{
    private const int Columns = 60;
    private const int Others = 60;

    // A row that is 20 pt high, with 60 column lines of three colors, each 1 pt wide and 8 pt apart, and 60 other elements that paint over some of
    // the lines and not over others: bars of two colours, rectangles that have a fill or an outline, and texts that have a background.
    private static ReportTemplate Template()
    {
        var colors = new[] { Color.FromHex("#B0B0B0"), Color.FromHex("#000000"), Color.FromHex("#FF0000") };
        var elements = new List<ReportElement>();
        for (var column = 0; column < Columns; column++)
        {
            elements.Add(new LineElement
            {
                X = Length.Pt(column * 8),
                Orientation = LineOrientation.Vertical,
                Length = Length.Pt(20),
                Thickness = Length.Pt(1),
                Color = colors[column % 3],
            });
        }

        for (var other = 0; other < Others; other++)
        {
            var x = Length.Pt(other * 8);
            elements.Add((other % 4) switch
            {
                0 => new LineElement { X = x, Y = Length.Pt(18), Length = Length.Pt(8), Thickness = Length.Pt(2), Color = colors[other % 3] },
                1 => new RectangleElement
                {
                    X = x,
                    Y = Length.Pt(10),
                    Width = Length.Pt(8),
                    Height = Length.Pt(10),
                    Stroke = colors[(other + 1) % 3],
                    StrokeWidth = Length.Pt(1),
                },
                2 => new RectangleElement { X = x, Y = Length.Pt(16), Width = Length.Pt(8), Height = Length.Pt(4), Fill = colors[(other + 2) % 3] },
                _ => new StaticTextElement
                {
                    Text = "A",
                    X = x,
                    Y = Length.Pt(8),
                    Width = Length.Pt(8),
                    Height = Length.Pt(12),
                    Style = BookshopOrder.Style(8),
                    Background = colors[other % 3],
                },
            });
        }

        return new ReportTemplate
        {
            PageSize = PageSize.A4,
            MarginLeft = Length.Pt(20),
            MarginTop = Length.Pt(20),
            MarginRight = Length.Pt(20),
            MarginBottom = Length.Pt(20),
            Sorting = [TemplateSamples.Key("c")],
            Sections = [new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Pt(20), Elements = elements }],
        };
    }

    private static ReportData Data(int rows) => new(["c"], Enumerable.Range(0, rows).Select(row => (IReadOnlyList<object?>)[$"R{row:D6}"]).ToList());

    [Fact]
    public void The_time_to_decide_where_many_lines_in_many_sections_are_drawn_grows_in_step_with_the_number_of_rows()
    {
        using var fonts = TestFonts.Collection();
        var template = Template();
        var options = new ReportOptions { Fonts = fonts, Culture = CultureInfo.InvariantCulture };
        _ = Report.Render(template, Data(100), options); // warm

        var result = LinearTime.AssertLinear(
            "make a report of many rows with many lines",
            size: 20_000,
            create: Data,
            work: data => Report.Render(template, data, options).Document.Pages.Count,
            hangLimit: TimeSpan.FromSeconds(120));

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"20000 rows of {Columns} lines and {Others} other elements: {result.LargeRun.Time.TotalMilliseconds:F0} ms; ratio {result.Ratio:F2}."));
    }

    // A table of short rows with a page header: 12 column lines that run from the page header through every row of the page, and a black line along
    // the foot of each row, which is over the column lines, so each column of a page is one line drawn under the black lines.
    private static ReportTemplate LongTable()
    {
        var grey = Color.FromHex("#B0B0B0");
        ReportElement Column(double x, double height) => new LineElement
        {
            X = Length.Pt(x),
            Orientation = LineOrientation.Vertical,
            Length = Length.Pt(height),
            Thickness = Length.Pt(1),
            Color = grey,
        };

        var columns = Enumerable.Range(0, 12).Select(column => column * 40.0).ToList();
        var foot = new LineElement
        {
            X = Length.Pt(0),
            Y = Length.Pt(11),
            Length = Length.Pt(440),
            Thickness = Length.Pt(1),
            Color = Color.FromHex("#000000"),
        };
        return new ReportTemplate
        {
            PageSize = PageSize.A4,
            MarginLeft = Length.Pt(20),
            MarginTop = Length.Pt(20),
            MarginRight = Length.Pt(20),
            MarginBottom = Length.Pt(20),
            Sorting = [TemplateSamples.Key("c")],
            Sections =
            [
                new ReportSection
                {
                    Kind = ReportSectionKind.PageHeader,
                    Height = Length.Pt(60),
                    Elements = columns.Select(x => Column(x, 60)).ToList(),
                },
                new ReportSection
                {
                    Kind = ReportSectionKind.Detail,
                    Height = Length.Pt(12),
                    Elements = columns.Select(x => Column(x, 12)).Append(foot).ToList(),
                },
            ],
        };
    }

    [Fact]
    public void The_time_to_draw_a_table_of_short_rows_under_a_page_header_grows_in_step_with_the_number_of_rows()
    {
        using var fonts = TestFonts.Collection();
        var template = LongTable();
        var options = new ReportOptions { Fonts = fonts, Culture = CultureInfo.InvariantCulture };
        _ = Report.Render(template, Data(100), options); // warm

        var result = LinearTime.AssertLinear(
            "make a report of many short rows with column lines through them",
            size: 20_000,
            create: Data,
            work: data => Report.Render(template, data, options).Document.Pages.Count,
            hangLimit: TimeSpan.FromSeconds(120));

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"20000 short rows of 12 column lines: {result.LargeRun.Time.TotalMilliseconds:F0} ms; ratio {result.Ratio:F2}."));
    }
}
