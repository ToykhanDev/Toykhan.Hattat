using System.Globalization;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

// What a page is made of, and where, that the other tests of the drawing leave to the sums: which row each picture is asked for in each kind of
// section, the size of the page and its four margins, the colours, the page number, and a line that is drawn by its centre. Each is a thing that a
// reader of the page sees, and that a change which draws something else would leave looking nearly right.
public sealed partial class ReportDrawingTests
{
    // A picture whose key is the title of the row that the section is asked for, so that the picture says which row it was asked in.
    private static ImageElement Faces(double x, double y, double width, double height) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Width = Length.Pt(width),
        Height = Length.Pt(height),
        Column = "title",
    };

    // One picture for each title that Rows(count) has, and no other.
    private static Dictionary<string, DocumentImage> FacesOf(int count) =>
        Enumerable.Range(1, count).ToDictionary(i => $"Row {i:D2}", _ => ImageStubs.New(), StringComparer.Ordinal);

    private static Func<ReportOptions, ReportOptions> WithFaces(Dictionary<string, DocumentImage> faces) =>
        options => options with { Images = key => faces.GetValueOrDefault(key) };

    // ---- which row a picture is asked for -------------------------------------------------------------------------------------------

    [Fact]
    public void A_picture_of_a_column_is_asked_for_the_row_that_the_kind_of_its_section_has_the_values_of()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 30, Faces(0, 0, 20, 20)),
            Group(ReportSectionKind.GroupHeader, 30, repeat: false, Faces(0, 0, 20, 20)),
            Section(ReportSectionKind.Detail, 100, Cell("title")),
            Group(ReportSectionKind.GroupFooter, 30, repeat: false, Faces(0, 0, 20, 20)),
            Section(ReportSectionKind.ReportFooter, 30, Faces(0, 0, 20, 20)));
        template = template with { Groups = [TemplateSamples.Key("g")] };
        var faces = FacesOf(5);
        var rows = Enumerable.Range(1, 5).Select(i => (IReadOnlyList<object?>)[i <= 3 ? "a" : "b", $"Row {i:D2}"]).ToList();

        var result = Render(fonts, template, new ReportData(["g", "title"], rows), WithFaces(faces));

        // The report header has the first row, a group header the first row of its group, a group footer the last row of its group, and the report
        // footer the last row of the report. The first of the footers is the one that the first row of its group would get wrong.
        Assert.Empty(result.Warnings);
        var pictures = Drawn.Pictures(Assert.Single(Drawn.Lists(result)));
        var expected = new[]
        {
            (faces["Row 01"], Y(0)),
            (faces["Row 01"], Y(30)),
            (faces["Row 03"], Y(360)),
            (faces["Row 04"], Y(390)),
            (faces["Row 05"], Y(620)),
            (faces["Row 05"], Y(650)),
        };
        Assert.Equal(expected.Length, pictures.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Same(expected[i].Item1, pictures[i].Image);
            Assert.Equal(expected[i].Item2, pictures[i].YFixed);
        }
    }

    [Fact]
    public void A_picture_of_a_column_in_the_page_header_and_the_page_footer_is_that_of_the_first_row_and_of_the_last_row_of_each_page()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.PageHeader, 20, Faces(0, 0, 20, 20)),
            Section(ReportSectionKind.Detail, 200, Cell("title")),
            Section(ReportSectionKind.PageFooter, 20, Faces(0, 0, 20, 20)));
        var faces = FacesOf(7);

        var result = Render(fonts, template, Rows(7), WithFaces(faces));

        // Seven rows of 200 pt, three to a page: pages of rows 1 to 3, 4 to 6 and 7. The header is at the top of the content area and the footer at
        // its foot, and a page header that was given the row of the footer would show the last row where the first belongs, and the other way round.
        Assert.Empty(result.Warnings);
        var pages = Drawn.Lists(result);
        Assert.Equal(3, pages.Count);
        var foot = Margin + At(U(PageSize.A4.Height.Points) - (2 * U(20)) - U(20));
        var expected = new[]
        {
            new[] { (faces["Row 01"], Y(0)), (faces["Row 03"], foot) },
            new[] { (faces["Row 04"], Y(0)), (faces["Row 06"], foot) },
            new[] { (faces["Row 07"], Y(0)), (faces["Row 07"], foot) },
        };
        for (var page = 0; page < 3; page++)
        {
            var pictures = Drawn.Pictures(pages[page]);
            Assert.Equal(2, pictures.Count);
            for (var i = 0; i < 2; i++)
            {
                Assert.Same(expected[page][i].Item1, pictures[i].Image);
                Assert.Equal(expected[page][i].Item2, pictures[i].YFixed);
            }
        }
    }

    [Fact]
    public void A_picture_of_a_column_under_a_text_that_grows_goes_down_with_it_in_the_row_that_it_belongs_to()
    {
        using var fonts = TestFonts.Collection();
        var growing = Label("A\nB\nC\nD", height: 20) with { CanGrow = true, Width = Length.Pt(100) };
        var template = Template(Section(ReportSectionKind.Detail, 100, growing, Faces(120, 50, 30, 30), Faces(160, 0, 30, 30)));
        var faces = FacesOf(2);

        var result = Render(fonts, template, Rows(2), WithFaces(faces));

        // The text grows by 20 pt and the section with it, so the second row starts 120 pt down. What is under the text goes down by the growth
        // (it is at 50 pt, and at 70 pt in the first row); what is beside the text, at the top, stays where it is.
        var pictures = Drawn.Pictures(Drawn.Lists(result)[0]);
        var expected = new[]
        {
            (faces["Row 01"], Y(70)),
            (faces["Row 01"], Y(0)),
            (faces["Row 02"], Y(190)),
            (faces["Row 02"], Y(120)),
        };
        Assert.Equal(expected.Length, pictures.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Same(expected[i].Item1, pictures[i].Image);
            Assert.Equal(expected[i].Item2, pictures[i].YFixed);
        }
    }

    // ---- the page: its size and its four margins -------------------------------------------------------------------------------------

    [Fact]
    public void The_page_has_the_size_of_the_template_and_each_of_its_four_margins_is_on_its_own_edge()
    {
        using var fonts = TestFonts.Collection();
        var size = new PageSize(Length.Pt(300), Length.Pt(420));
        var template = Template(
            Section(ReportSectionKind.Detail, 100, Box(Red, 0, 0, 260, 10), Label("R", x: 160, y: 20, width: 100) with { Align = TextAlign.End }),
            Section(ReportSectionKind.PageFooter, 20, Box(Yellow, 0, 0, 260, 20))) with
        {
            PageSize = size,
            MarginLeft = Length.Pt(10),
            MarginTop = Length.Pt(20),
            MarginRight = Length.Pt(30),
            MarginBottom = Length.Pt(40),
        };

        var result = Render(fonts, template, Rows(1));

        // The page is 300 by 420 pt and has 260 pt of width (300 less 10 and 30) and 360 pt of height (420 less 20 and 40) to put things in. The
        // first thing starts 10 pt from the left and 20 pt from the top. The footer is at the foot of the content area, so its top is 340 pt below
        // the top margin (360 less its own 20). A text at the right of its box ends at the right of the box, 270 pt from the left of the page.
        var page = Assert.Single(result.Document.Pages);
        Assert.Equal(size, page.Size);
        Assert.Equal(260, page.ContentWidth.Points);
        Assert.Equal(360, page.ContentHeight.Points);
        var list = Assert.Single(Drawn.Lists(result));
        var rectangles = Drawn.Rectangles(list);
        Assert.Equal((Drawn.Fixed(10), Drawn.Fixed(20), Drawn.Fixed(260)), (rectangles[0].XFixed, rectangles[0].YFixed, rectangles[0].WidthFixed));
        var foot = (rectangles[1].XFixed, rectangles[1].YFixed, rectangles[1].WidthFixed);
        Assert.Equal((Drawn.Fixed(10), Drawn.Fixed(20 + 340), Drawn.Fixed(260)), foot);
        var run = Assert.Single(list.Items.OfType<GlyphRunItem>());
        Assert.InRange(run.XFixed, Drawn.Fixed(10 + 160 + 85), Drawn.Fixed(10 + 160 + 100));
    }

    // ---- colours ------------------------------------------------------------------------------------------------------------------------

    private static TextStyle Colored(Color color) => BookshopOrder.Style() with { Color = color };

    [Fact]
    public void A_text_and_a_page_number_are_drawn_in_the_color_of_their_style()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(
                ReportSectionKind.Detail,
                100,
                Label("Fixed") with { Style = Colored(Red) },
                Cell("title", y: 20) with { Style = Colored(Blue) }),
            Section(ReportSectionKind.PageFooter, 20, Number("{page}") with { Style = Colored(Green) }));

        var result = Render(fonts, template, Rows(1));

        var runs = Drawn.Lists(result)[0].Items.OfType<GlyphRunItem>().ToList();
        Assert.Equal(Red, runs.Single(run => Drawn.TextOf(run) == "Fixed").Color);
        Assert.Equal(Blue, runs.Single(run => Drawn.TextOf(run) == "Row 01").Color);
        Assert.Equal(Green, runs.Single(run => Drawn.TextOf(run) == "1").Color);
    }

    [Fact]
    public void A_background_that_is_see_through_is_drawn_with_its_color_and_one_that_cannot_be_seen_is_not_drawn()
    {
        using var fonts = TestFonts.Collection();
        var half = Color.FromHex("#FF000080");
        var barely = Color.FromHex("#FF000001");
        var template = Template(Section(
            ReportSectionKind.Detail,
            100,
            Label("Half") with { Background = half },
            Label("Barely", y: 20) with { Background = barely },
            Label("None", y: 40) with { Background = Color.FromHex("#FF000000") }));

        var result = Render(fonts, template, Rows(1));

        var fills = Drawn.Rectangles(Drawn.Lists(result)[0]).Select(rectangle => rectangle.Fill).ToArray();
        Assert.Equal(new[] { half, barely }, fills);
    }

    // ---- the page number -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_page_number_in_the_middle_of_a_tall_box_has_its_background_over_the_whole_box_and_its_line_in_the_middle()
    {
        using var fonts = TestFonts.Collection();
        var tall = Number("{page}") with { Height = Length.Pt(40), Background = Yellow };
        var template = Template(
            Section(ReportSectionKind.Detail, 100, Cell("title")),
            Section(ReportSectionKind.PageFooter, 40, tall, tall with { VerticalAlign = VerticalAlign.Middle, X = Length.Pt(150) }));

        var result = Render(fonts, template, Rows(1));

        // The two numbers have the same box (40 pt high, 20 pt from the foot of the page's content), and a line of 10 pt is 15 pt lower in the one
        // that is in the middle. A background is the box that is printed, and not the place of the line.
        var list = Drawn.Lists(result)[0];
        var top = Margin + At(U(PageSize.A4.Height.Points) - (2 * U(20)) - U(40));
        var rectangles = Drawn.Rectangles(list);
        var boxes = rectangles.Select(rectangle => (rectangle.YFixed, rectangle.HeightFixed));
        Assert.Equal(new[] { (top, Drawn.Fixed(40)), (top, Drawn.Fixed(40)) }, boxes);
        var runs = list.Items.OfType<GlyphRunItem>().Where(run => Drawn.TextOf(run) == "1").ToList();
        Assert.Equal(2, runs.Count);
        Assert.Equal(runs[0].BaselineYFixed + Drawn.Fixed(15), runs[1].BaselineYFixed);
    }

    [Theory]
    [InlineData(MissingGlyphBehavior.WarnAndUsePlaceholder, false, true)]
    [InlineData(MissingGlyphBehavior.UsePlaceholderSilently, false, false)]
    [InlineData(MissingGlyphBehavior.ThrowException, true, false)]
    public void A_page_number_pattern_with_a_character_that_no_font_has_is_dealt_with_as_the_option_says(
        MissingGlyphBehavior behavior,
        bool throws,
        bool warns)
    {
        using var fonts = TestFonts.LatinOnlyCollection();
        var template = NumberedPages("{page} " + Arabic + " {pages}");

        if (throws)
        {
            Assert.Throws<HattatFontException>(() => Render(fonts, template, Rows(2), options => options with { MissingGlyphs = behavior }));
            return;
        }

        var result = Render(fonts, template, Rows(2), options => options with { MissingGlyphs = behavior });

        Assert.Empty(result.Warnings);
        Assert.Equal(warns, result.Document.Warnings.Count > 0);
        Assert.Equal(2, result.Document.Pages.Count);
    }

    [Fact]
    public void A_page_number_of_a_thousand_pages_and_more_has_no_separator_of_thousands()
    {
        using var fonts = TestFonts.Collection();
        var culture = new CultureInfo("en-US");
        var saved = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = culture;
        try
        {
            // A page of 100 by 60 pt with 5 pt of margin has 40 pt of height, of which the footer takes 12: one row of 28 pt to a page.
            var template = Template(
                Section(ReportSectionKind.Detail, 28, Box(Grey, 0, 0, 10, 10)),
                Section(ReportSectionKind.PageFooter, 12, Number("{page}/{pages}", width: 80))) with
            {
                PageSize = new PageSize(Length.Pt(100), Length.Pt(60)),
                MarginLeft = Length.Pt(5),
                MarginTop = Length.Pt(5),
                MarginRight = Length.Pt(5),
                MarginBottom = Length.Pt(5),
            };

            var result = Render(fonts, template, Rows(1000), options => options with { Culture = culture });

            var pages = Drawn.Lists(result);
            Assert.Equal(1000, pages.Count);
            Assert.Empty(result.Warnings);
            OrdinalAssert.Equal(["1/1000", "999/1000", "1000/1000"], new[] { 0, 998, 999 }.Select(page => Drawn.Texts(pages[page])[^1]));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = saved;
        }
    }

    // ---- a line is given to the page by its centre -----------------------------------------------------------------------------------

    [Fact]
    public void The_centre_of_a_line_is_worked_out_in_units_and_made_a_length_once_for_a_thin_horizontal_line_and_for_a_thin_vertical_one()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(
            ReportSectionKind.Detail,
            10.7,
            new LineElement { X = Length.Pt(0.4), Y = Length.Pt(0.7), Length = Length.Pt(30), Thickness = Length.Pt(1.3), Color = Red },
            new LineElement
            {
                X = Length.Pt(10.7),
                Y = Length.Pt(0.7),
                Orientation = LineOrientation.Vertical,
                Length = Length.Pt(5),
                Thickness = Length.Pt(1.3),
                Color = Blue,
            }));

        var result = Render(fonts, template, Rows(2));

        // The second row is 10.7 pt down. Added up in units and made a length once, the sum is not what the two parts are when each is made first
        // (the horizontal line is centred 0.65 pt below its top, and the vertical one 0.65 pt right of its left).
        var row = U(10.7);
        var top = row + U(0.7);
        var half = U(1.3) / 2;
        Assert.NotEqual(At(top + half), At(top) + At(half));
        Assert.NotEqual(At(U(10.7) + half), At(U(10.7)) + At(half));
        var lines = Drawn.Lines(Drawn.Lists(result)[0]);
        var horizontal = lines.Where(line => line.Color == Red).ElementAt(1);
        Assert.Equal(Margin + At(top + half), horizontal.Y1Fixed);
        Assert.Equal(horizontal.Y1Fixed, horizontal.Y2Fixed);
        var vertical = lines.Where(line => line.Color == Blue).ElementAt(1);
        Assert.Equal(Margin + At(U(10.7) + half), vertical.X1Fixed);
        Assert.Equal(vertical.X1Fixed, vertical.X2Fixed);
        Assert.Equal(Margin + At(top), vertical.Y1Fixed);
    }
}
