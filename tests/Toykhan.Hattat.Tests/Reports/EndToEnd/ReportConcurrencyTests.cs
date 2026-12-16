using System.Collections;
using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What a report keeps to however it is run: the same bytes from the same template on every thread, in every culture and in every run; and a stop
/// that is asked for (a token, or an exception of the application) that ends the work at once, comes out as what it is and leaves nothing of a
/// document behind.
/// </summary>
[Collection(NativeObjects.CollectionName)]
public sealed class ReportConcurrencyTests
{
    private static byte[] Make(FontCollection fonts, BookshopOrder.ImageSet images, ReportTemplate template, ReportData data) =>
        Drawn.Pdf(Report.Render(template, data, BookshopOrder.Options(fonts, images)));

    // ---- the same bytes ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_same_template_on_two_threads_gives_the_same_bytes()
    {
        using var fonts = TestFonts.Collection();
        var images = new BookshopOrder.ImageSet();
        var template = BookshopOrder.Template();
        var alone = Make(fonts, images, template, BookshopOrder.Both());
        var made = new byte[2][];

        ConcurrentWork.Run(2, worker => made[worker] = Make(fonts, images, template, BookshopOrder.Both()));

        Assert.True(alone.AsSpan().SequenceEqual(made[0]), "the bytes of the first thread are not those of a run that is alone");
        Assert.True(alone.AsSpan().SequenceEqual(made[1]), "the bytes of the second thread are not those of a run that is alone");
    }

    [Fact]
    public void Many_threads_that_make_reports_all_the_time_give_the_same_bytes_each_time()
    {
        using var fonts = TestFonts.Collection();
        var images = new BookshopOrder.ImageSet();
        var template = BookshopOrder.Template();
        var longOrder = Make(fonts, images, template, BookshopOrder.Long());
        var shortOrder = Make(fonts, images, template, BookshopOrder.Short());
        Assert.False(longOrder.AsSpan().SequenceEqual(shortOrder));

        ConcurrentWork.Run(8, worker =>
        {
            for (var round = 0; round < 3; round++)
            {
                var useLong = (worker + round) % 2 == 0;
                var bytes = Make(fonts, images, template, useLong ? BookshopOrder.Long() : BookshopOrder.Short());
                var expected = useLong ? longOrder : shortOrder;
                Assert.True(expected.AsSpan().SequenceEqual(bytes), $"worker {worker}, round {round}: not the bytes of a run that is alone");
            }
        });
    }

    [Fact]
    public void Two_separate_runs_give_the_same_bytes()
    {
        byte[] Run()
        {
            using var fonts = TestFonts.Collection();
            return Make(fonts, new BookshopOrder.ImageSet(), BookshopOrder.Template(), BookshopOrder.Both());
        }

        var first = Run();
        var second = Run();

        Assert.True(first.AsSpan().SequenceEqual(second));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    public void The_culture_of_the_thread_changes_nothing(string name)
    {
        using var fonts = TestFonts.Collection();
        var images = new BookshopOrder.ImageSet();
        var template = BookshopOrder.Template();
        var expected = Make(fonts, images, template, BookshopOrder.Both());
        var saved = Thread.CurrentThread.CurrentCulture;
        var savedUi = Thread.CurrentThread.CurrentUICulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
            Thread.CurrentThread.CurrentUICulture = new CultureInfo(name);

            var bytes = Make(fonts, images, template, BookshopOrder.Both());

            Assert.True(expected.AsSpan().SequenceEqual(bytes));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
            Thread.CurrentThread.CurrentUICulture = savedUi;
        }
    }

    // ---- stopping --------------------------------------------------------------------------------------------------------------------

    // Rows that are counted as they are read, and that cancel a token after some of them.
    private sealed class WatchedRows(int count, int cancelAfter, CancellationTokenSource? source) : IEnumerable<IReadOnlyList<object?>>
    {
        public int Read { get; private set; }

        public IEnumerator<IReadOnlyList<object?>> GetEnumerator()
        {
            for (var i = 0; i < count; i++)
            {
                Read++;
                if (Read == cancelAfter)
                {
                    source?.Cancel();
                }

                yield return [$"Row {i:D4}"];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static ReportTemplate Lines(params ReportElement[] pageHeader) => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Pt(20),
        MarginTop = Length.Pt(20),
        MarginRight = Length.Pt(20),
        MarginBottom = Length.Pt(20),
        Sorting = [TemplateSamples.Key("title")],
        Sections =
        [
            new ReportSection { Kind = ReportSectionKind.PageHeader, Height = Length.Pt(20), Elements = pageHeader },
            new ReportSection
            {
                Kind = ReportSectionKind.Detail,
                Height = Length.Pt(100),
                Elements =
                [
                    new ColumnElement { Column = "title", Width = Length.Pt(100), Height = Length.Pt(12), Style = BookshopOrder.Style() },
                    new ImageElement { X = Length.Pt(110), Width = Length.Pt(20), Height = Length.Pt(20), Column = "title" },
                ],
            },
        ],
    };

    [Fact]
    public void A_token_that_is_cancelled_before_the_call_reads_no_row()
    {
        using var fonts = TestFonts.Collection();
        using var source = new CancellationTokenSource();
        source.Cancel();
        var rows = new WatchedRows(10, 0, null);
        var data = new ReportData(["title"], rows);

        Assert.Throws<OperationCanceledException>(() => Report.Render(Lines(), data, BookshopOrder.Options(fonts), source.Token));

        Assert.Equal(0, rows.Read);
    }

    [Fact]
    public void Cancelling_between_rows_stops_the_reading()
    {
        using var fonts = TestFonts.Collection();
        using var source = new CancellationTokenSource();
        var rows = new WatchedRows(5_000, 10, source);
        var data = new ReportData(["title"], rows);

        Assert.Throws<OperationCanceledException>(() => Report.Render(Lines(), data, BookshopOrder.Options(fonts), source.Token));

        // The row that cancels is read, and the token is looked at before the next: the other thousands of rows are not read.
        Assert.InRange(rows.Read, 10, 12);
    }

    [Fact]
    public void Cancelling_in_the_layout_stops_it_before_the_next_section()
    {
        using var fonts = TestFonts.Collection();
        using var source = new CancellationTokenSource();
        var asked = 0;
        var options = BookshopOrder.Options(fonts) with
        {
            Images = key =>
            {
                if (++asked == 3)
                {
                    source.Cancel();
                }

                return null;
            },
        };
        var rows = new ReportData(["title"], Enumerable.Range(0, 500).Select(i => (IReadOnlyList<object?>)[$"Row {i:D4}"]).ToList());

        Assert.Throws<OperationCanceledException>(() => Report.Render(Lines(), rows, options, source.Token));

        // The section that was laid out when the token was cancelled is the last that is laid out.
        Assert.InRange(asked, 3, 4);
    }

    [Fact]
    public void Cancelling_between_pages_stops_the_drawing_before_the_next_page()
    {
        using var fonts = TestFonts.Collection();
        using var source = new CancellationTokenSource();
        var asked = 0;
        var header = new ParameterElement { Name = "title", Width = Length.Pt(100), Height = Length.Pt(12), Style = BookshopOrder.Style() };
        var options = new ReportOptions
        {
            Fonts = fonts,
            Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["title"] = "Orders" },
            Formatter = value =>
            {
                if (value.Source == ReportValueSource.Parameter && ++asked == 1)
                {
                    source.Cancel();
                }

                return null;
            },
        };
        var rows = new ReportData(["title"], Enumerable.Range(0, 30).Select(i => (IReadOnlyList<object?>)[$"Row {i:D4}"]).ToList());

        // Thirty details of 100 pt are five pages. The page header is laid out when its page is drawn, and the first page is drawn before the token
        // is looked at again: the second page is not.
        Assert.Throws<OperationCanceledException>(() => Report.Render(Lines(header), rows, options, source.Token));

        Assert.Equal(1, asked);
    }

    [Fact]
    public void A_cancelled_report_leaves_no_native_object()
    {
        using var fonts = TestFonts.Collection();
        var images = new BookshopOrder.ImageSet();
        var template = BookshopOrder.Template();
        var options = BookshopOrder.Options(fonts, images);
        var data = BookshopOrder.Both();
        _ = Drawn.Pdf(Report.Render(template, data, options)); // the images are decoded and the fonts are read once before the objects are counted

        void Cancelled()
        {
            using var source = new CancellationTokenSource();
            var asked = 0;
            var cancelling = options with
            {
                Formatter = _ =>
                {
                    if (++asked == 20)
                    {
                        source.Cancel();
                    }

                    return null;
                },
            };

            Assert.Throws<OperationCanceledException>(() => Report.Render(template, data, cancelling, source.Token));
        }

        void Made()
        {
            var result = Report.Render(template, data, options);
            Assert.Equal(5, result.Document.Pages.Count);
            _ = Drawn.Pdf(result);
            _ = result.Document.RenderPage(0, 36);
        }

        var cancelledLeft = NativeObjects.Left(NativeObjects.Measure(Cancelled));
        Assert.True(cancelledLeft.Count == 0, $"cancelled: left alive: {Describe(cancelledLeft)}");
        var madeLeft = NativeObjects.Left(NativeObjects.Measure(Made));
        Assert.True(madeLeft.Count == 0, $"made: left alive: {Describe(madeLeft)}");
    }

    // ---- what the application gives -----------------------------------------------------------------------------------------------

    private sealed class AppException(string what) : Exception(what);

    private static string Describe(IReadOnlyDictionary<string, int> left) => string.Join(", ", left.Select(pair => $"{pair.Key} x{pair.Value}"));

    [Fact]
    public void An_exception_of_the_images_comes_out_as_it_is()
    {
        using var fonts = TestFonts.Collection();
        var thrown = new AppException("images");
        var options = BookshopOrder.Options(fonts) with { Images = _ => throw thrown };

        var caught = Assert.Throws<AppException>(() => Report.Render(BookshopOrder.Template(), BookshopOrder.Short(), options));

        Assert.Same(thrown, caught);
    }

    [Fact]
    public void An_exception_of_the_formatter_comes_out_as_it_is()
    {
        using var fonts = TestFonts.Collection();
        var thrown = new AppException("formatter");
        var options = BookshopOrder.Options(fonts) with { Formatter = _ => throw thrown };

        var caught = Assert.Throws<AppException>(() => Report.Render(BookshopOrder.Template(), BookshopOrder.Short(), options));

        Assert.Same(thrown, caught);
    }

    [Fact]
    public void An_exception_of_the_comparer_comes_out_as_it_is()
    {
        using var fonts = TestFonts.Collection();
        var thrown = new AppException("comparer");
        var options = BookshopOrder.Options(fonts) with { TextComparer = new ThrowingComparer(thrown) };

        var caught = Assert.Throws<AppException>(() => Report.Render(BookshopOrder.Template(), BookshopOrder.Both(), options));

        Assert.Same(thrown, caught);
    }

    private sealed class ThrowingComparer(Exception thrown) : IComparer<string>
    {
        public int Compare(string? x, string? y) => throw thrown;
    }

    // An exception of the formatter at the page header, which is laid out when the page is drawn, is the same as one at the body.
    [Fact]
    public void An_exception_of_the_formatter_at_the_page_header_comes_out_as_it_is_and_no_document_is_given()
    {
        using var fonts = TestFonts.Collection();
        var thrown = new AppException("page header");
        var header = new ParameterElement { Name = "title", Width = Length.Pt(100), Height = Length.Pt(12), Style = BookshopOrder.Style() };
        var options = new ReportOptions
        {
            Fonts = fonts,
            Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["title"] = "Orders" },
            Formatter = value => value.Source == ReportValueSource.Parameter ? throw thrown : null,
        };
        var rows = new ReportData(["title"], Enumerable.Range(0, 5).Select(i => (IReadOnlyList<object?>)[$"Row {i:D4}"]).ToList());
        ReportResult? result = null;

        var caught = Assert.Throws<AppException>(() => result = Report.Render(Lines(header), rows, options));

        Assert.Same(thrown, caught);
        Assert.Null(result);
    }
}
