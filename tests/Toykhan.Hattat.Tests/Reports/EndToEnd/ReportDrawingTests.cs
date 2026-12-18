using System.Globalization;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// How a report is drawn: the order of what is drawn on a page, where each thing is put, what a rectangle, a line and a picture are given, and what
/// the number of a page is made of. Each test has a template of its own, small enough that the places are worked out by hand: the margins are 20 pt
/// and the sizes are whole points, so a place that is a sum is a sum that the test can write.
/// </summary>
public sealed partial class ReportDrawingTests
{
    private static readonly string Ellipsis = ((char)0x2026).ToString();
    private static readonly Color Red = Color.FromHex("#FF0000");
    private static readonly Color Green = Color.FromHex("#00FF00");
    private static readonly Color Blue = Color.FromHex("#0000FF");
    private static readonly Color Yellow = Color.FromHex("#FFFF00");
    private static readonly Color Grey = Color.FromHex("#808080");
    private static readonly Color Black = Color.Black;

    // The margin of the pages of the tests, in 1/64 of a point.
    private const int Margin = 20 * 64;

    private static ReportTemplate Template(params ReportSection[] sections) => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Pt(20),
        MarginTop = Length.Pt(20),
        MarginRight = Length.Pt(20),
        MarginBottom = Length.Pt(20),
        Sorting = [TemplateSamples.Key("title")],
        Sections = sections,
    };

    private static ReportSection Section(ReportSectionKind kind, double heightPt, params ReportElement[] elements) =>
        new() { Kind = kind, Height = Length.Pt(heightPt), Elements = elements };

    private static ReportSection Group(ReportSectionKind kind, double heightPt, bool repeat, params ReportElement[] elements) =>
        new() { Kind = kind, GroupLevel = 1, Height = Length.Pt(heightPt), RepeatOnEveryPage = repeat, Elements = elements };

    private static RectangleElement Box(Color fill, double x = 0, double y = 0, double width = 100, double height = 10) =>
        new() { X = Length.Pt(x), Y = Length.Pt(y), Width = Length.Pt(width), Height = Length.Pt(height), Fill = fill };

    private static StaticTextElement Label(string text, double x = 0, double y = 0, double width = 200, double height = 12) => new()
    {
        Text = text,
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Width = Length.Pt(width),
        Height = Length.Pt(height),
        Style = BookshopOrder.Style(),
    };

    private static ColumnElement Cell(string column, double x = 0, double y = 0, double width = 200, double height = 12) => new()
    {
        Column = column,
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Width = Length.Pt(width),
        Height = Length.Pt(height),
        Style = BookshopOrder.Style(),
    };

    private static ImageElement Picture(double x, double y, double width, double height, string key) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Width = Length.Pt(width),
        Height = Length.Pt(height),
        Key = key,
    };

    private static PageNumberElement Number(string? pattern = null, double width = 100)
    {
        var number = new PageNumberElement { Width = Length.Pt(width), Height = Length.Pt(12), Style = BookshopOrder.Style() };
        return pattern is null ? number : number with { Pattern = pattern };
    }

    // The ends and the thickness of a line, the box of a rectangle, and the box of a picture, as the display list has them (1/64 of a point).
    private static (int, int, int, int, int) Shape(LineItem line) => (line.X1Fixed, line.Y1Fixed, line.X2Fixed, line.Y2Fixed, line.ThicknessFixed);

    private static (int, int, int, int, Color?, int) Shape(RectItem rectangle) =>
        (rectangle.XFixed, rectangle.YFixed, rectangle.WidthFixed, rectangle.HeightFixed, rectangle.Stroke, rectangle.StrokeWidthFixed);

    private static (int, int, int, int, bool) Shape(ImageItem picture) =>
        (picture.XFixed, picture.YFixed, picture.WidthFixed, picture.HeightFixed, picture.Grayscale);

    // The place, in 1/64 of a point, of a number of points under the top margin.
    private static int Y(double points) => Margin + Drawn.Fixed(points);

    private static ReportData Rows(int count, string column = "title") =>
        new([column], Enumerable.Range(1, count).Select(i => (IReadOnlyList<object?>)[$"Row {i:D2}"]).ToList());

    private static ReportResult Render(
        FontCollection fonts,
        ReportTemplate template,
        ReportData data,
        Func<ReportOptions, ReportOptions>? change = null)
    {
        var options = new ReportOptions { Fonts = fonts };
        return Report.Render(template, data, change is null ? options : change(options));
    }

    // The place, in 1/64 of a point, of a number of units that were added up: made a length once, as the report does.
    private static int At(long units) => Drawn.Fixed(ReportUnits.ToLength(units).Points);

    private static long U(double points) => ReportUnits.Of(Length.Pt(points));

    // ---- the order of drawing ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_parts_of_a_page_are_drawn_in_the_order_of_the_rules_and_each_where_it_belongs()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 30, Box(Red), Label("RH")),
            Section(ReportSectionKind.PageHeader, 20, Box(Blue), Label("PH")),
            Group(ReportSectionKind.GroupHeader, 30, repeat: true, Box(Green), Label("GH")),
            Section(ReportSectionKind.Detail, 200, Box(Grey), Cell("title")),
            Section(ReportSectionKind.PageFooter, 20, Box(Yellow), Label("PF")));
        template = template with { Groups = [TemplateSamples.Key("g")] };
        var rows = Enumerable.Range(1, 6).Select(i => (IReadOnlyList<object?>)["a", $"Row {i}"]).ToList();

        var result = Render(fonts, template, new ReportData(["g", "title"], rows));

        // Page 1: the report header, the page header under it, the header of the group, three books, and the page footer. Page 2: no report header,
        // the header of the group again, and the other three. What is a rectangle of a section is drawn before its text, because the template has it
        // first.
        var pages = Drawn.Lists(result);
        Assert.Equal(2, pages.Count);
        Assert.Empty(result.Warnings);
        OrdinalAssert.Equal(["RH", "PH", "GH", "Row 1", "Row 2", "Row 3", "PF"], Drawn.Texts(pages[0]));
        OrdinalAssert.Equal(["PH", "GH", "Row 4", "Row 5", "Row 6", "PF"], Drawn.Texts(pages[1]));
        Assert.Equal(new[] { Red, Blue, Green, Grey, Grey, Grey, Yellow }, Drawn.Rectangles(pages[0]).Select(rectangle => rectangle.Fill).ToArray());
        Assert.Equal(new[] { Blue, Green, Grey, Grey, Grey, Yellow }, Drawn.Rectangles(pages[1]).Select(rectangle => rectangle.Fill).ToArray());

        // Where: the page header is under the report header on the first page, and at the top on the second; what comes under it follows; the page
        // footer is at the foot of the content area.
        var content = U(PageSize.A4.Height.Points) - (2 * U(20));
        var first = Drawn.Rectangles(pages[0]).Select(rectangle => rectangle.YFixed).ToArray();
        Assert.Equal(new[] { Y(0), Y(30), Y(50), Y(80), Y(280), Y(480), Margin + At(content - U(20)) }, first);
        var second = Drawn.Rectangles(pages[1]).Select(rectangle => rectangle.YFixed).ToArray();
        Assert.Equal(new[] { Y(0), Y(20), Y(50), Y(250), Y(450), Margin + At(content - U(20)) }, second);
    }

    [Fact]
    public void A_background_is_a_rectangle_just_before_its_text_as_big_as_the_printed_box()
    {
        using var fonts = TestFonts.Collection();

        // The text has four lines and its box one of two, so that it grows by two lines (the body has room); a text with no background has no
        // rectangle.
        var growing = Label("A\nB\nC\nD", x: 10, height: 20) with { Background = Yellow, CanGrow = true, Width = Length.Pt(100) };
        var plain = Label("Plain", x: 10, y: 60);
        var template = Template(Section(ReportSectionKind.Detail, 100, growing, plain, Box(Red, 150, 0, 20, 20)));

        var result = Render(fonts, template, Rows(1));

        // The growth of the section and its content are those of the layout: the box has the height that is printed, and the section has it too.
        var items = Drawn.Lists(result)[0].Items;
        var at = items.ToList().FindIndex(item => item is RectItem { Fill: var fill } && fill == Yellow);
        var background = Assert.IsType<RectItem>(items[at]);
        Assert.IsType<GlyphRunItem>(items[at + 1]);
        Assert.Equal(Margin + (10 * 64), background.XFixed);
        Assert.Equal(Margin, background.YFixed);
        Assert.Equal(100 * 64, background.WidthFixed);
        Assert.Equal(40 * 64, background.HeightFixed);

        // The rectangle of the template is the last thing of the section, and has no background of its own: two rectangles in all.
        Assert.Equal(1, items.OfType<RectItem>().Count(rectangle => rectangle.Fill == Yellow));
        Assert.Equal(2, items.OfType<RectItem>().Count());
        var last = Assert.IsType<RectItem>(items[^1]);
        Assert.Equal(Red, last.Fill);
        Assert.Equal(Margin, last.YFixed);
    }

    // Two numbers are added in units, and the sum is made a length: the sum of two lengths that are made first is not the same place.
    [Fact]
    public void A_position_is_added_up_in_units_and_made_a_length_once()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 10.4, Box(Red, 0, 0.4, 20, 5)));

        var result = Render(fonts, template, Rows(2));

        var section = U(10.4);
        var element = U(0.4);
        Assert.NotEqual(At(section + element), At(section) + At(element)); // the case is one where it matters
        var rectangles = Drawn.Rectangles(Drawn.Lists(result)[0]);
        Assert.Equal(new[] { Margin + At(element), Margin + At(section + element) }, rectangles.Select(rectangle => rectangle.YFixed).ToArray());
    }

    [Fact]
    public void The_lines_of_a_text_stand_where_the_box_and_its_vertical_alignment_put_them()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(
            ReportSectionKind.Detail,
            200,
            Label("Top", height: 30),
            Label("Middle", y: 40, height: 30) with { VerticalAlign = VerticalAlign.Middle },
            Label("Above", y: 80, height: 5)));

        var result = Render(fonts, template, Rows(1));

        // A line is 10 pt high: in a box of 30 pt the middle line starts 10 pt lower, and a box that is lower than its line holds it, and the line
        // starts at the top.
        var runs = Drawn.Lists(result)[0].Items.OfType<GlyphRunItem>().ToList();
        var top = runs.Single(item => Drawn.TextOf(item) == "Top").BaselineYFixed;
        var middle = runs.Single(item => Drawn.TextOf(item) == "Middle").BaselineYFixed;
        var above = runs.Single(item => Drawn.TextOf(item) == "Above").BaselineYFixed;
        Assert.Equal(top + (50 * 64), middle);
        Assert.Equal(top + (80 * 64), above);
    }

    // ---- lines and rectangles --------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_line_is_drawn_by_its_centre_and_goes_down_with_what_a_text_above_it_has_grown()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100) };
        var template = Template(Section(
            ReportSectionKind.Detail,
            100,
            growing,
            new LineElement { X = Length.Pt(10), Y = Length.Pt(50), Length = Length.Pt(100), Thickness = Length.Pt(4), Color = Red },
            new LineElement
            {
                X = Length.Pt(150),
                Y = Length.Pt(0),
                Orientation = LineOrientation.Vertical,
                Length = Length.Pt(100),
                Thickness = Length.Pt(6),
                Color = Blue,
            },
            new LineElement
            {
                X = Length.Pt(170),
                Y = Length.Pt(0),
                Orientation = LineOrientation.Vertical,
                Length = Length.Pt(100),
                Thickness = Length.Pt(2),
                Color = Green,
                StretchToSection = true,
            }));

        var result = Render(fonts, template, Rows(1));

        // The text has grown by 20 pt. The horizontal line is under it, so it is 20 pt lower, and is drawn by its centre line: 2 pt below its top,
        // from its left end to its right end. The line that is not stretched keeps its length; the stretched one is as long as the section is now.
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        var horizontal = lines.Single(line => line.Color == Red);
        Assert.Equal((Margin + Drawn.Fixed(10), Y(72), Margin + Drawn.Fixed(110), Y(72), Drawn.Fixed(4)), Shape(horizontal));
        var fixedLength = lines.Single(line => line.Color == Blue);
        Assert.Equal((Margin + Drawn.Fixed(153), Y(0), Margin + Drawn.Fixed(153), Y(100), Drawn.Fixed(6)), Shape(fixedLength));
        var stretched = lines.Single(line => line.Color == Green);
        Assert.Equal((Margin + Drawn.Fixed(171), Y(0), Margin + Drawn.Fixed(171), Y(120), Drawn.Fixed(2)), Shape(stretched));
    }

    [Fact]
    public void A_rectangle_that_stretches_ends_where_its_section_ends_and_one_that_does_not_keeps_its_height()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100) };
        var template = Template(Section(
            ReportSectionKind.Detail,
            100,
            growing,
            Box(Red, 120, 0, 20, 100) with { StretchToSection = true, Stroke = Black, StrokeWidth = Length.Pt(1) },
            Box(Blue, 150, 0, 20, 100)));

        var result = Render(fonts, template, Rows(1));

        var rectangles = Drawn.Rectangles(Drawn.Lists(result)[0]);
        var stretched = rectangles.Single(rectangle => rectangle.Fill == Red);
        Assert.Equal((Margin + Drawn.Fixed(120), Y(0), Drawn.Fixed(20), Drawn.Fixed(120), Black, Drawn.Fixed(1)), Shape(stretched));
        var kept = rectangles.Single(rectangle => rectangle.Fill == Blue);
        Assert.Equal(100 * 64, kept.HeightFixed);
    }

    [Fact]
    public void A_rectangle_prints_with_a_fill_or_with_a_stroke_that_has_a_width_and_a_stroke_without_a_width_prints_nothing_and_says_nothing()
    {
        // The page of the reader's guide says it: a rectangle that is given only its size prints nothing, and so does one that has a Stroke and a
        // StrokeWidth of 0 (the default). Each report has one rectangle on a page of A4 at 72 dpi (595 x 842 pixels); the ink is counted on the whole
        // page.
        using var fonts = TestFonts.Collection();
        var size = new RectangleElement { Width = Length.Pt(100), Height = Length.Pt(40) };

        int InkOf(RectangleElement rectangle, out int warnings)
        {
            var result = Render(fonts, Template(Section(ReportSectionKind.Detail, 60, rectangle)), Rows(1));
            warnings = result.Warnings.Count + result.Document.Warnings.Count;
            return InkDiff.InkPixels(result.Document.RenderPage(0, 72), 0, 0, 595, 842);
        }

        Assert.Equal(0, InkOf(size, out var sizeWarnings));
        Assert.Equal(0, InkOf(size with { Stroke = Black }, out var strokeWarnings));
        Assert.True(InkOf(size with { Stroke = Black, StrokeWidth = Length.Pt(1) }, out var outlineWarnings) > 0);
        Assert.True(InkOf(size with { Fill = Black }, out var fillWarnings) > 0);
        Assert.Equal(0, sizeWarnings + strokeWarnings + outlineWarnings + fillWarnings);
    }

    // ---- pictures -----------------------------------------------------------------------------------------------------------------

    private static DocumentImage Wide() => TestImages.Load(TestImages.Png(40, 20, (x, y) => ((byte)(x * 6), (byte)(y * 12), 90, 255)));

    [Fact]
    public void A_picture_has_the_box_the_alignment_and_the_grey_flag_of_its_element()
    {
        using var fonts = TestFonts.Collection();
        var image = Wide();
        var template = Template(Section(
            ReportSectionKind.Detail,
            200,
            Picture(10, 20, 100, 80, "wide") with { Align = ImageAlign.BottomRight, Grayscale = true },
            Picture(10, 110, 100, 80, "wide") with { Align = ImageAlign.TopLeft }));

        var result = Render(fonts, template, Rows(1), options => options with { Images = key => key == "wide" ? image : null });

        // The image is twice as wide as it is high, so in a box of 100 by 80 it is 100 by 50, and the room that is over (30 pt) goes above it at the
        // bottom right and below it at the top left. The first is grey.
        var pictures = Drawn.Pictures(Drawn.Lists(result)[0]);
        Assert.Equal(2, pictures.Count);
        Assert.All(pictures, picture => Assert.Same(image, picture.Image));
        Assert.Equal((Margin + Drawn.Fixed(10), Y(50), Drawn.Fixed(100), Drawn.Fixed(50), true), Shape(pictures[0]));
        Assert.Equal((Margin + Drawn.Fixed(10), Y(110), Drawn.Fixed(100), Drawn.Fixed(50), false), Shape(pictures[1]));
    }

    private sealed class CountingImages
    {
        private readonly DocumentImage _image = Wide();

        internal List<string> Asked { get; } = [];

        internal DocumentImage? Find(string key)
        {
            Asked.Add(key);
            return string.Equals(key, "logo", StringComparison.Ordinal) ? _image : null;
        }

        internal DocumentImage Logo => _image;
    }

    [Fact]
    public void The_key_of_a_picture_is_asked_once_for_a_block_and_a_header_that_is_printed_again_has_the_answer_of_the_first_time()
    {
        using var fonts = TestFonts.Collection();
        var images = new CountingImages();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 20, Picture(0, 0, 20, 20, "gone-from-the-page-header")),
            Group(
                ReportSectionKind.GroupHeader,
                30,
                repeat: true,
                new ImageElement { Width = Length.Pt(20), Height = Length.Pt(20), Key = "gone-from-the-group" },
                new ImageElement { X = Length.Pt(30), Width = Length.Pt(20), Height = Length.Pt(20), Key = "logo" }),
            Section(ReportSectionKind.Detail, 200, Cell("title")));
        template = template with { Groups = [TemplateSamples.Key("g")] };
        var rows = Enumerable.Range(1, 9).Select(i => (IReadOnlyList<object?>)["a", $"Row {i}"]).ToList();

        var result = Render(fonts, template, new ReportData(["g", "title"], rows), options => options with { Images = images.Find });

        // Nine rows of 200 pt, three to a page: three pages, and the header of the group is on all three. The page header is laid out on every page,
        // and asks on every page (the answer of the application is kept, so it is asked of the application once); the header of the group is laid out
        // once.
        var pages = Drawn.Lists(result);
        Assert.Equal(3, pages.Count);
        var logos = pages.Select(page => Drawn.Pictures(page).Count(picture => ReferenceEquals(picture.Image, images.Logo))).ToArray();
        Assert.Equal(new[] { 1, 1, 1 }, logos);
        var missing = result.Warnings
            .Where(warning => warning.Kind == ReportWarningKind.MissingImage)
            .ToDictionary(warning => warning.Path, StringComparer.Ordinal);
        Assert.Equal(2, missing.Count);
        Assert.Equal(3, missing["Sections[0].Elements[0]"].Count);
        Assert.Equal(1, missing["Sections[1].Elements[0]"].Count);
        Assert.Equal("gone-from-the-page-header", missing["Sections[0].Elements[0]"].Name);
        OrdinalAssert.Equal(["gone-from-the-group", "gone-from-the-page-header", "logo"], images.Asked.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_picture_that_is_used_many_times_is_one_object_of_the_file()
    {
        using var fonts = TestFonts.Collection();
        var byColumn = new ImageElement { Width = Length.Pt(20), Height = Length.Pt(20), Column = "title" };
        var template = Template(Section(ReportSectionKind.Detail, 50, byColumn));
        var one = TestImages.Load(TestImages.Png(4, 4, (x, y) => ((byte)(x * 60), (byte)(y * 60), 10, 255)));
        var other = TestImages.Load(TestImages.Png(4, 4, (x, y) => ((byte)(y * 60), (byte)(x * 60), 10, 255)));

        // Five rows, three that have one picture and two that have another: two objects in the file, whatever the number of the places.
        var rows = new[] { "one", "one", "other", "one", "other" }.Select(key => (IReadOnlyList<object?>)[key]).ToList();
        var result = Render(fonts, template, new ReportData(["title"], rows), options => options with { Images = key => key == "one" ? one : other });

        Assert.Equal(5, Drawn.Pictures(Drawn.Lists(result)[0]).Count);
        Assert.Equal(2, Drawn.ImageObjects(Drawn.Pdf(result)));
    }

    // ---- page numbers -------------------------------------------------------------------------------------------------------------

    private static ReportTemplate NumberedPages(string pattern, double width = 200) => Template(
        Section(ReportSectionKind.Detail, 400, Cell("title")),
        Section(ReportSectionKind.PageFooter, 20, Number(pattern, width)));

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    [InlineData("tr-TR")]
    public void A_page_number_is_written_in_decimal_digits_whatever_the_culture(string name)
    {
        using var fonts = TestFonts.Collection();
        var culture = new CultureInfo(name);
        var saved = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = culture;
        try
        {
            var result = Render(fonts, NumberedPages("{page}/{pages}"), Rows(2), options => options with { Culture = culture });

            var texts = Drawn.Texts(Drawn.Lists(result));
            Assert.Equal("1/2", texts[0][^1]);
            Assert.Equal("2/2", texts[1][^1]);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    [Fact]
    public void A_page_number_pattern_changes_the_two_words_and_leaves_other_braces_as_they_are()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, NumberedPages("{pages}-{page}-{pages} {other} {} {page"), Rows(2));

        var texts = Drawn.Texts(Drawn.Lists(result));
        Assert.Equal("2-1-2 {other} {} {page", texts[0][^1]);
        Assert.Equal("2-2-2 {other} {} {page", texts[1][^1]);
    }

    [Fact]
    public void A_page_number_in_a_header_that_is_printed_again_is_the_number_of_each_page()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Group(ReportSectionKind.GroupHeader, 30, repeat: true, Number()),
            Section(ReportSectionKind.Detail, 300, Cell("title"))) with
        {
            Groups = [TemplateSamples.Key("g")],
        };
        var rows = Enumerable.Range(1, 7).Select(i => (IReadOnlyList<object?>)["a", $"Row {i}"]).ToList();

        var result = Render(fonts, template, new ReportData(["g", "title"], rows));

        // Seven rows of 300 pt, two to a page: four pages, and the header (with the pattern that the element has if none is given) on each of them.
        var texts = Drawn.Texts(Drawn.Lists(result));
        Assert.Equal(4, texts.Count);
        for (var page = 0; page < 4; page++)
        {
            Assert.Equal($"{page + 1} / 4", texts[page][0]);
        }
    }

    [Fact]
    public void A_page_number_that_does_not_fit_its_box_is_cut_and_told()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, NumberedPages("Page {page} of {pages}", width: 12), Rows(2));

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal("Sections[1].Elements[0]", warning.Path);
        Assert.Equal(2, warning.Count);
        Assert.All(Drawn.Texts(Drawn.Lists(result)), page => Assert.Contains(Ellipsis, string.Concat(page), StringComparison.Ordinal));
    }

    // ---- the page header and the page footer -------------------------------------------------------------------------------------------

    private sealed record Asked(ReportValueSource Source, string? Name, AggregateFunction? Function);

    [Fact]
    public void The_page_header_and_the_page_footer_are_laid_out_once_for_each_page_with_the_rows_of_the_page_and_the_range_of_the_report()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(
                ReportSectionKind.PageHeader,
                20,
                Cell("title", width: 100),
                new AggregateElement
                {
                    Function = AggregateFunction.Count,
                    X = Length.Pt(100),
                    Width = Length.Pt(40),
                    Height = Length.Pt(12),
                    Style = BookshopOrder.Style(),
                },
                new AggregateElement
                {
                    Function = AggregateFunction.Sum,
                    Column = "n",
                    X = Length.Pt(140),
                    Width = Length.Pt(60),
                    Height = Length.Pt(12),
                    Style = BookshopOrder.Style(),
                }),
            Section(ReportSectionKind.Detail, 200, Cell("title")),
            Section(
                ReportSectionKind.PageFooter,
                20,
                Cell("title", width: 100),
                new AggregateElement
                {
                    Function = AggregateFunction.Count,
                    X = Length.Pt(100),
                    Width = Length.Pt(40),
                    Height = Length.Pt(12),
                    Style = BookshopOrder.Style(),
                },
                new AggregateElement
                {
                    Function = AggregateFunction.Sum,
                    Column = "n",
                    X = Length.Pt(140),
                    Width = Length.Pt(60),
                    Height = Length.Pt(12),
                    Style = BookshopOrder.Style(),
                }));
        var asked = new List<Asked>();
        var rows = Enumerable.Range(1, 7).Select(i => (IReadOnlyList<object?>)[$"Row {i}", i]).ToList();

        var result = Render(
            fonts,
            template,
            new ReportData(["title", "n"], rows),
            options => options with
            {
                Formatter = value =>
                {
                    asked.Add(new Asked(value.Source, value.Name, value.Function));
                    return null;
                },
            });

        // Seven rows of 200 pt, three to a page: pages of rows 1 to 3, 4 to 6 and 7. The header has the title of the first row of its page, and the
        // number and the sum of all seven rows on each page; the footer has the title of the last row of its page, and the number and the sum of
        // all seven rows as well (a sum of the page footer covers the report, and not the rows of its page).
        var texts = Drawn.Texts(Drawn.Lists(result));
        Assert.Equal(3, texts.Count);
        OrdinalAssert.Equal(["Row 1", "7", "28"], texts[0].Take(3));
        OrdinalAssert.Equal(["Row 4", "7", "28"], texts[1].Take(3));
        OrdinalAssert.Equal(["Row 7", "7", "28"], texts[2].Take(3));
        OrdinalAssert.Equal(["Row 3", "7", "28"], texts[0].TakeLast(3));
        OrdinalAssert.Equal(["Row 6", "7", "28"], texts[1].TakeLast(3));
        OrdinalAssert.Equal(["Row 7", "7", "28"], texts[2].TakeLast(3));

        // Laid out once for each page: the count of the header and that of the footer are asked three times each (and the sums too); nothing else
        // asks for either.
        Assert.Equal(6, asked.Count(value => value.Function == AggregateFunction.Count));
        Assert.Equal(6, asked.Count(value => value.Function == AggregateFunction.Sum));
    }

    [Fact]
    public void The_formatter_is_not_asked_for_a_static_text_or_a_page_number()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 20, Label("Order"), Number()),
            Section(ReportSectionKind.Detail, 100, Cell("title")));
        var asked = new List<string?>();

        var result = Render(
            fonts,
            template,
            Rows(2),
            options => options with { Formatter = value => { asked.Add(value.Name); return null; } });

        var texts = Drawn.Texts(Drawn.Lists(result));
        Assert.Contains("Order", texts[0]);
        Assert.Contains("1 / 1", texts[0]);
        OrdinalAssert.Equal(["title", "title"], asked);
    }

    [Fact]
    public void A_page_header_and_a_page_footer_that_are_not_printed_take_no_room_and_ask_for_nothing()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 40, Cell("no-such-column"), Box(Red)) with { Print = false },
            Section(ReportSectionKind.Detail, 100, Box(Grey), Cell("title")),
            Section(ReportSectionKind.PageFooter, 40, Cell("no-such-column"), Box(Blue)) with { Print = false });
        var asked = 0;

        var result = Render(fonts, template, Rows(8), options => options with { Formatter = _ => { asked++; return null; } });

        // Eight details of 100 pt fill a content area of 801 pt, which a header and a footer of 40 pt each would leave too small for them: one page,
        // with the first detail at the very top, and no color of the header or the footer on it.
        var page = Assert.Single(Drawn.Lists(result));
        Assert.Empty(result.Warnings);
        Assert.Equal(8, Drawn.Rectangles(page).Count);
        Assert.Equal(Margin, Drawn.Rectangles(page)[0].YFixed);
        Assert.All(Drawn.Rectangles(page), rectangle => Assert.Equal(Grey, rectangle.Fill));
        Assert.Equal(8, asked); // the titles of the eight rows, and nothing for the header and the footer
    }

    [Fact]
    public void A_page_header_does_not_grow_and_what_it_cannot_hold_is_cut_and_told()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 20, Label("One\nTwo\nThree", height: 12)),
            Section(ReportSectionKind.Detail, 100, Box(Grey)));

        var result = Render(fonts, template, Rows(2));

        var page = Drawn.Lists(result)[0];
        Assert.Equal(Margin + (20 * 64), Drawn.Rectangles(page)[0].YFixed);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal("Sections[0].Elements[0]", warning.Path);
        var text = string.Concat(Drawn.Texts(page));
        Assert.Contains("One" + Ellipsis, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Two", text, StringComparison.Ordinal);
    }

    // ---- warnings and missing characters ---------------------------------------------------------------------------------------

    private static string Arabic => char.ConvertFromUtf32(0x0627);

    [Fact]
    public void The_warnings_of_the_report_are_those_of_the_collector_and_those_of_the_fonts_stay_with_the_document()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var template = Template(Section(ReportSectionKind.Detail, 50, Label("x " + Arabic + " y"), Cell("missing")));

        var result = Render(fonts, template, Rows(1));

        // A column that is not there is a warning of the report; a character that no font has is a warning of the document, and is not in the first.
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.MissingColumn, warning.Kind);
        Assert.NotEmpty(result.Document.Warnings);
    }

    [Fact]
    public void A_missing_character_is_not_a_warning_when_the_placeholder_is_to_be_used_silently()
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var template = Template(Section(ReportSectionKind.Detail, 50, Label("x " + Arabic + " y")));

        var result = Render(fonts, template, Rows(1), options => options with { MissingGlyphs = MissingGlyphBehavior.UsePlaceholderSilently });

        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
    }

    [Theory]
    [InlineData(1, "detail")]
    [InlineData(7, "detail")]
    [InlineData(7, "header")]
    [InlineData(7, "footer")]
    public void A_missing_character_is_an_exception_on_one_page_and_on_many(int rows, string where)
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var text = Label("x " + Arabic + " y");
        var template = Template(
            Section(ReportSectionKind.PageHeader, 20, where == "header" ? text : Label("Header")),
            Section(ReportSectionKind.Detail, 200, where == "detail" ? text : Label("Detail")),
            Section(ReportSectionKind.PageFooter, 20, where == "footer" ? text : Label("Footer")));

        Assert.Throws<HattatFontException>(
            () => Render(fonts, template, Rows(rows), options => options with { MissingGlyphs = MissingGlyphBehavior.ThrowException }));
    }
}
