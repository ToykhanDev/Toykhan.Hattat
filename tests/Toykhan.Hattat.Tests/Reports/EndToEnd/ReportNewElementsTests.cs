using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What the template of a report says about the patterns of lines and outlines, the fit and the opacity of an image, and the SVG drawings that the
/// application gives: what is drawn, what is refused by the check of the template, and what is told in the warnings. Positions are in 1/64 of a
/// point.
/// </summary>
public sealed class ReportNewElementsTests
{
    // The margin of the pages, and the height of an A4 page, both in 1/64 of a point.
    private const int Margin = 20 * 64;
    private static readonly int PageHeight = (int)Math.Round(PageSize.A4.Height.Points * 64, MidpointRounding.AwayFromZero);

    private const string Logo = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="10" height="10" fill="#A83232"/></svg>
        """;

    private const string LogoWithAGradient = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><defs><linearGradient id="g"/></defs>
        <rect width="10" height="10" fill="url(#g)" stroke="#A83232"/></svg>
        """;

    private static readonly Color Pale = Color.FromHex("#B0B0B0");

    private static ReportTemplate Template(params ReportSection[] sections) => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Pt(20),
        MarginTop = Length.Pt(20),
        MarginRight = Length.Pt(20),
        MarginBottom = Length.Pt(20),
        Sections = sections,
    };

    private static ReportSection Section(ReportSectionKind kind, double heightPt, params ReportElement[] elements) =>
        new() { Kind = kind, Height = Length.Pt(heightPt), Elements = elements };

    private static ReportSection Detail(double heightPt, params ReportElement[] elements) => Section(ReportSectionKind.Detail, heightPt, elements);

    // A vertical rule at 10 pt from the left, 4 pt thick, from the top of its section.
    private static LineElement Rule(double length, LinePattern pattern, Color? color = null, bool stretch = false) => new()
    {
        X = Length.Pt(10),
        Orientation = LineOrientation.Vertical,
        Length = Length.Pt(length),
        Thickness = Length.Pt(4),
        Color = color ?? Pale,
        Pattern = pattern,
        StretchToSection = stretch,
    };

    private static LineElement Bar(double y, double length, LinePattern pattern, Color color, double thickness = 2, double x = 0) => new()
    {
        X = Length.Pt(x),
        Y = Length.Pt(y),
        Length = Length.Pt(length),
        Thickness = Length.Pt(thickness),
        Color = color,
        Pattern = pattern,
    };

    private static ReportData Rows(int count) =>
        new(["title"], Enumerable.Range(1, count).Select(i => (IReadOnlyList<object?>)[$"Row {i:D2}"]).ToList());

    private static ReportResult Render(FontCollection fonts, ReportTemplate template, ReportData data, Func<string, DocumentImage?>? images = null) =>
        Report.Render(template, data, new ReportOptions { Fonts = fonts, Images = images });

    private static List<ReportTemplateError> Errors(ReportTemplate template)
    {
        using var fonts = TestFonts.Collection();
        return Assert.Throws<ReportTemplateException>(() => Render(fonts, template, Rows(1))).Errors.ToList();
    }

    // The vertical lines of a page as (top, bottom, dash, gap), in the order of drawing.
    private static List<(int Top, int Bottom, int Dash, int Gap)> Verticals(ReportResult result, int page = 0) =>
        Drawn.Lines(Drawn.Lists(result)[page])
            .Where(line => line.X1Fixed == line.X2Fixed)
            .Select(line => (line.Y1Fixed, line.Y2Fixed, line.DashFixed, line.GapFixed))
            .ToList();

    private static DocumentImage Svg(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return DocumentImage.LoadSvg(stream);
    }

    private static DocumentImage Wide() => TestImages.Load(TestImages.Png(4, 2, (x, y) => ((byte)(x * 60), (byte)(y * 90), 90, 255)));

    private static LinePattern Fine(int dash, int gap) => LinePattern.Custom(Length.Pt(dash / 64.0), Length.Pt(gap / 64.0));

    [Fact]
    public void The_defaults_are_those_of_the_core()
    {
        var line = new LineElement { Length = Length.Pt(1), Thickness = Length.Pt(1) };
        var rectangle = new RectangleElement { Width = Length.Pt(1), Height = Length.Pt(1) };
        var image = new ImageElement { Width = Length.Pt(1), Height = Length.Pt(1), Key = "k" };

        Assert.Same(LinePattern.Solid, line.Pattern);
        Assert.Same(LinePattern.Solid, rectangle.StrokePattern);
        Assert.Equal(ImageFit.Contain, image.Fit);
        Assert.Equal(1.0, image.Opacity);
    }

    // ---- lines ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_dashed_rule_through_sections_is_one_line_with_one_pattern()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Detail(100, Rule(100, LinePattern.Dashed, stretch: true))), Rows(3));

        // Dashes of 3 widths and gaps of 2 widths of a line that is 4 pt thick, from the start of the one line.
        Assert.Equal([(Margin, Margin + (300 * 64), 12 * 64, 8 * 64)], Verticals(result));
    }

    [Theory]
    [InlineData(1, 2)] // dashed over dotted
    [InlineData(1, 0)] // dashed over solid
    [InlineData(2, 3)] // dotted over a custom pattern
    public void Rules_of_different_patterns_are_not_joined(int above, int below)
    {
        LinePattern[] patterns = [LinePattern.Solid, LinePattern.Dashed, LinePattern.Dotted, Fine(8 * 64, 8 * 64)];
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100, patterns[above])),
            Detail(100, Rule(100, patterns[below])));

        var lines = Verticals(Render(fonts, template, Rows(1)));

        Assert.Equal([(Margin, Margin + (100 * 64)), (Margin + (100 * 64), Margin + (200 * 64))], lines.Select(line => (line.Top, line.Bottom)));
    }

    [Fact]
    public void Rules_of_equal_patterns_are_joined()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(ReportSectionKind.ReportHeader, 100, Rule(100, Fine(192, 128))),
            Detail(100, Rule(100, Fine(192, 128))));

        Assert.Equal([(Margin, Margin + (200 * 64), 192, 128)], Verticals(Render(fonts, template, Rows(1))));
    }

    // A black bar across the rule after it in one section, and a black fill under it in the next, leave no place for one line: the rule is cut, and
    // each part starts its pattern at its own top. A bar and a fill of the color of the rule cut nothing, dashed or not: the union of two paints of
    // one color does not depend on which comes first.
    [Theory]
    [InlineData("#000000", 2)]
    [InlineData("#B0B0B0", 1)]
    public void A_rule_that_is_cut_starts_its_pattern_again(string color, int parts)
    {
        var paint = Color.FromHex(color);
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(
                ReportSectionKind.ReportHeader,
                100,
                Rule(100, LinePattern.Dashed),
                Bar(50, 100, LinePattern.Dashed, paint),
                new RectangleElement
                {
                    Y = Length.Pt(70), Width = Length.Pt(100), Height = Length.Pt(10), Stroke = paint, StrokeWidth = Length.Pt(2),
                    StrokePattern = LinePattern.Dashed,
                }),
            Detail(
                100,
                new RectangleElement { Y = Length.Pt(50), Width = Length.Pt(100), Height = Length.Pt(10), Fill = paint },
                Rule(100, LinePattern.Dashed)));

        var lines = Verticals(Render(fonts, template, Rows(1)));

        (int, int, int, int)[] expected = parts == 1
            ? [(Margin, Margin + (200 * 64), 768, 512)]
            : [(Margin, Margin + (100 * 64), 768, 512), (Margin + (100 * 64), Margin + (200 * 64), 768, 512)];
        Assert.Equal(expected, lines);
    }

    // An image whose opacity rounds to 0 of 255 puts nothing on the page, so it is no paint that a rule has to be cut for.
    [Theory]
    [InlineData(0.0, 1)]
    [InlineData(0.001, 1)]
    [InlineData(0.002, 2)]
    [InlineData(1.0, 2)]
    public void An_image_that_is_not_drawn_does_not_cut_a_rule(double opacity, int parts)
    {
        using var fonts = TestFonts.Collection();
        var template = Template(
            Section(
                ReportSectionKind.ReportHeader,
                100,
                Rule(100, LinePattern.Dashed),
                new ImageElement { Y = Length.Pt(50), Width = Length.Pt(100), Height = Length.Pt(2), Key = "k", Opacity = opacity }),
            Detail(
                100,
                new RectangleElement { Y = Length.Pt(50), Width = Length.Pt(100), Height = Length.Pt(10), Fill = Color.Black },
                Rule(100, LinePattern.Dashed)));

        var lines = Verticals(Render(fonts, template, Rows(1), _ => Wide()));

        Assert.Equal(parts, lines.Count);
    }

    [Fact]
    public void A_dashed_rule_starts_its_pattern_again_on_each_page()
    {
        using var fonts = TestFonts.Collection();

        // 802 pt of body: 8 rows of 100 pt on the first page, and 4 on the second.
        var result = Render(fonts, Template(Detail(100, Rule(100, LinePattern.Dashed))), Rows(12));

        Assert.Equal(2, Drawn.Lists(result).Count);
        Assert.Equal([(Margin, Margin + (800 * 64), 768, 512)], Verticals(result));
        Assert.Equal([(Margin, Margin + (400 * 64), 768, 512)], Verticals(result, 1));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 384, 256)]
    [InlineData(2, 128, 128)]
    [InlineData(3, 320, 192)]
    public void A_horizontal_line_has_the_dashes_of_its_pattern(int pattern, int dash, int gap)
    {
        LinePattern[] patterns = [LinePattern.Solid, LinePattern.Dashed, LinePattern.Dotted, Fine(320, 192)];
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(20, Bar(5, 100, patterns[pattern], Color.Black)));

        var line = Assert.Single(Drawn.Lines(Drawn.Lists(Render(fonts, template, Rows(1)))[0]));

        Assert.Equal((Margin, Margin + (100 * 64), dash, gap), (line.X1Fixed, line.X2Fixed, line.DashFixed, line.GapFixed));
    }

    [Fact]
    public void A_dashed_vertical_line_that_is_not_opaque_keeps_its_pattern()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(100, Rule(100, LinePattern.Dotted, Color.FromHex("#00000064"))));

        Assert.Equal([(Margin, Margin + (100 * 64), 256, 256)], Verticals(Render(fonts, template, Rows(1))));
    }

    // ---- outlines ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_dashed_outline_is_that_of_the_page()
    {
        using var fonts = TestFonts.Collection();
        var element = new RectangleElement
        {
            X = Length.Pt(10), Y = Length.Pt(5), Width = Length.Pt(101), Height = Length.Pt(41), Fill = Pale, Stroke = Color.Black,
            StrokeWidth = Length.Pt(3), StrokePattern = LinePattern.Dashed,
        };
        var reference = new Document(new DocumentOptions { Fonts = fonts });
        reference.AddPage(PageSize.A4, Length.Pt(20)).AddRectangle(new Rectangle
        {
            X = element.X, Y = element.Y, Width = element.Width, Height = element.Height, Fill = Pale, Stroke = Color.Black,
            StrokeWidth = Length.Pt(3), StrokePattern = LinePattern.Dashed,
        });

        var items = Drawn.Lists(Render(fonts, Template(Detail(60, element)), Rows(1)))[0].Items;

        var expected = reference.BuildDisplayLists()[0].Items;
        Assert.Equal(expected.Count, items.Count);
        Assert.Equal(expected.OfType<RectItem>(), items.OfType<RectItem>());
        var path = Assert.Single(items.OfType<PathItem>());
        var wanted = Assert.Single(expected.OfType<PathItem>());
        Assert.Equal(wanted.Shape.Verbs, path.Shape.Verbs);
        Assert.Equal(wanted.Shape.Points, path.Shape.Points);
        Assert.Equal(Color.Black, path.Fill);
    }

    [Fact]
    public void A_dashed_outline_that_stretches_is_dashed_along_its_grown_sides()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(
            20,
            new RectangleElement
            {
                Width = Length.Pt(100), Height = Length.Pt(20), Stroke = Color.Black, StrokeWidth = Length.Pt(1),
                StrokePattern = LinePattern.Dashed, StretchToSection = true,
            },
            new ColumnElement
            {
                Column = "title", X = Length.Pt(110), Width = Length.Pt(30), Height = Length.Pt(20), Style = BookshopOrder.Style(),
                CanGrow = true,
            }));
        var data = new ReportData(["title"], [["A new paperback for the second shelf of the bookshop by the window"]]);

        var path = Assert.Single(Drawn.Lists(Render(fonts, template, data))[0].Items.OfType<PathItem>());

        Assert.True(path.Shape.Points.Where((_, i) => i % 2 == 1).Max() > Margin + (40 * 64));
    }

    // ---- what is longer than a page can be --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_dashed_rule_longer_than_the_page_is_cut_the_height_of_the_page_below_its_start(bool dashed)
    {
        using var fonts = TestFonts.Collection();
        var pattern = dashed ? Fine(5, 5) : LinePattern.Solid;

        var result = Render(fonts, Template(Detail(20_000, Rule(20_000, pattern))), Rows(1));

        var line = Assert.Single(Verticals(result));
        Assert.Equal((Margin, Margin + (dashed ? PageHeight : 20_000 * 64)), (line.Top, line.Bottom));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_dashed_outline_longer_than_the_page_is_cut_below_the_page(bool dashed)
    {
        using var fonts = TestFonts.Collection();
        var element = new RectangleElement
        {
            Width = Length.Pt(100), Height = Length.Pt(20_000), Stroke = Color.Black, StrokeWidth = Length.Pt(1),
            StrokePattern = dashed ? Fine(5, 5) : LinePattern.Solid,
        };

        var items = Drawn.Lists(Render(fonts, Template(Detail(20_000, element)), Rows(1)))[0].Items;

        if (dashed)
        {
            // The sides end the height of the page below the top, and the bottom side of 1 pt lies below that, off the page.
            var path = Assert.Single(items.OfType<PathItem>());
            Assert.Equal(Margin + PageHeight + 64, path.Shape.Points.Where((_, i) => i % 2 == 1).Max());
        }
        else
        {
            Assert.Equal(20_000 * 64, Assert.Single(items.OfType<RectItem>()).HeightFixed);
        }
    }

    // ---- what the check of the template refuses ---------------------------------------------------------------------------------------

    [Fact]
    public void A_null_pattern_is_an_error_of_the_element_with_its_other_errors()
    {
        var errors = Errors(Template(Detail(
            20,
            new LineElement { Length = Length.Pt(10), Thickness = Length.Pt(-1), Pattern = null! },
            new RectangleElement { Width = Length.Pt(10), Height = Length.Pt(10), StrokeWidth = Length.Pt(-1), StrokePattern = null! })));

        OrdinalAssert.Equal(
            ["Sections[0].Elements[0]", "Sections[0].Elements[0]", "Sections[0].Elements[1]", "Sections[0].Elements[1]"],
            errors.Select(error => error.Path));
        Assert.Contains("pattern of the line", errors[1].Message, StringComparison.Ordinal);
        Assert.Contains("pattern of the outline", errors[3].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData((ImageFit)3, 1.0, "fit of the image")]
    [InlineData((ImageFit)(-1), 1.0, "fit of the image")]
    [InlineData(ImageFit.Contain, -0.01, "opacity of the image")]
    [InlineData(ImageFit.Contain, 1.01, "opacity of the image")]
    [InlineData(ImageFit.Contain, double.NaN, "opacity of the image")]
    [InlineData(ImageFit.Contain, double.PositiveInfinity, "opacity of the image")]
    public void A_fit_and_an_opacity_that_are_not_right_are_errors_of_the_element(ImageFit fit, double opacity, string message)
    {
        var image = new ImageElement { Width = Length.Pt(10), Height = Length.Pt(10), Key = "k", Column = "title", Fit = fit, Opacity = opacity };

        var errors = Errors(Template(Detail(20, image)));

        OrdinalAssert.Equal(["Sections[0].Elements[0]", "Sections[0].Elements[0]"], errors.Select(error => error.Path));
        Assert.Contains(message, errors[1].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void The_ends_of_the_range_of_the_opacity_are_right(double opacity)
    {
        using var fonts = TestFonts.Collection();
        var image = new ImageElement { Width = Length.Pt(10), Height = Length.Pt(10), Key = "k", Opacity = opacity };

        var result = Render(fonts, Template(Detail(20, image)), Rows(1), _ => Wide());

        Assert.Equal(opacity == 1.0 ? 1 : 0, Drawn.Pictures(Drawn.Lists(result)[0]).Count);
    }

    // A pattern that the core refuses when it draws is refused by the check of the template, at the longest length that it can be drawn with: its own
    // for a horizontal line, and the height of the page for a vertical one and the sides of an outline. So Render never fails for it. The page is
    // the largest there is, 14,400 pt.
    [Theory]
    [InlineData("vertical", 5, 4, false)]
    [InlineData("vertical", 5, 5, true)]
    [InlineData("horizontal", 1, 1, false)]
    [InlineData("outline", 5, 4, false)]
    [InlineData("outline", 5, 5, true)]
    public void A_pattern_that_is_too_fine_is_an_error_of_the_element(string kind, int dash, int gap, bool right)
    {
        ReportElement element = kind switch
        {
            "vertical" => Rule(10, Fine(dash, gap)),
            "horizontal" => Bar(0, 14_000, Fine(dash, gap), Color.Black),
            _ => new RectangleElement
            {
                Width = Length.Pt(100), Height = Length.Pt(10), Stroke = Color.Black, StrokeWidth = Length.Pt(1), StrokePattern = Fine(dash, gap),
            },
        };
        var template = Template(Detail(20, element)) with { PageSize = new PageSize(Length.Pt(14_400), Length.Pt(14_400)) };

        if (right)
        {
            using var fonts = TestFonts.Collection();
            Assert.NotEmpty(Drawn.Lists(Render(fonts, template, Rows(1)))[0].Items);
            return;
        }

        var error = Assert.Single(Errors(template));
        Assert.Equal("Sections[0].Elements[0]", error.Path);
        Assert.Contains("too many dashes", error.Message, StringComparison.Ordinal);
        Assert.Equal(kind != "horizontal", error.Message.Contains("is tried at the height of the page", StringComparison.Ordinal));
    }

    // The finest dotted line and outline there are: 1/64 pt of dash and of gap. An A4 page is far too low for them to have too many dashes, however
    // high their sections grow, so the check refuses neither and the report draws both.
    [Theory]
    [InlineData("vertical")]
    [InlineData("outline")]
    public void The_finest_pattern_is_right_on_a_page_that_is_too_low_for_it_to_have_too_many_dashes(string kind)
    {
        using var fonts = TestFonts.Collection();
        ReportElement element = kind == "vertical"
            ? Rule(20_000, Fine(1, 1))
            : new RectangleElement
            {
                Width = Length.Pt(100), Height = Length.Pt(20_000), Stroke = Color.Black, StrokeWidth = Length.Pt(1), StrokePattern = Fine(1, 1),
            };

        var result = Render(fonts, Template(Detail(20_000, element)), Rows(1));

        Assert.NotEmpty(Drawn.Lists(result)[0].Items);
    }

    // The two ends of a line are rounded to 1/64 pt each, so a vertical line that is cut at the height of the page can be drawn 1/64 pt longer than
    // that height. Here the height is just within what the pattern allows and where the line starts moves its far end over: the check counts it.
    [Fact]
    public void A_vertical_line_whose_cut_is_rounded_up_to_too_many_dashes_is_an_error_of_the_element()
    {
        const double Unit = 1.0 / 65_536;
        var line = Rule(4_000, Fine(1, 1)) with { Y = Length.Pt(511 * Unit), StretchToSection = false };
        var template = Template(Detail(5_000, line)) with { PageSize = new PageSize(Length.Pt(842), Length.Pt(3125 + (511 * Unit))) };

        var error = Assert.Single(Errors(template));

        Assert.Equal("Sections[0].Elements[0]", error.Path);
        Assert.Contains("too many dashes", error.Message, StringComparison.Ordinal);
    }

    // The sides of an outline lie between its corners, two stroke widths shorter than the rectangle. A side that stretches is cut at the height of
    // the page, so the check tries it that long, and a top or bottom side as long as it is. With 1/64 pt of dash and of gap a side of 3125 pt has
    // as many dashes as it may have: at 1/64 pt more the check refuses it, so Render never fails for it.
    [Theory]
    [InlineData("height", 0, true)]
    [InlineData("height", 1, false)]
    [InlineData("width", 0, true)]
    [InlineData("width", 1, false)]
    public void A_side_of_an_outline_is_tried_as_long_as_it_is_drawn(string measure, int over, bool right)
    {
        var side = Length.Pt(3125 + (over / 64.0));
        var tall = measure == "height";
        var element = new RectangleElement
        {
            Width = tall ? Length.Pt(100) : Length.Pt(side.Points + 2), Height = tall ? Length.Pt(5_000) : Length.Pt(10),
            Stroke = Color.Black, StrokeWidth = Length.Pt(1), StrokePattern = Fine(1, 1),
        };
        var template = Template(Detail(tall ? 5_000 : 20, element)) with
        {
            PageSize = new PageSize(Length.Pt(4_000), tall ? side : PageSize.A4.Height),
        };

        if (right)
        {
            using var fonts = TestFonts.Collection();
            Assert.Single(Drawn.Lists(Render(fonts, template, Rows(1)))[0].Items.OfType<PathItem>());
            return;
        }

        var error = Assert.Single(Errors(template));
        Assert.Equal("Sections[0].Elements[0]", error.Path);
        Assert.Contains("pattern of the outline makes too many dashes", error.Message, StringComparison.Ordinal);
    }

    // A pattern is tried only on measures that are right: a wrong one has its own error, and no other that would come from trying it.
    [Theory]
    [InlineData("vertical length", "length of the line")]
    [InlineData("horizontal length", "length of the line")]
    [InlineData("vertical thickness", "thickness of the line")]
    [InlineData("horizontal thickness", "thickness of the line")]
    [InlineData("orientation", "orientation of the line")]
    [InlineData("outline width", "width and the height of the rectangle")]
    [InlineData("outline stroke", "width of the outline")]
    public void A_wrong_measure_of_a_patterned_element_is_its_only_error(string wrong, string message)
    {
        var line = Bar(0, 100, Fine(1, 1), Color.Black);
        var vertical = Rule(10, Fine(1, 1));
        var outline = new RectangleElement
        {
            Width = Length.Pt(100), Height = Length.Pt(10), Stroke = Color.Black, StrokeWidth = Length.Pt(1), StrokePattern = Fine(1, 1),
        };
        ReportElement element = wrong switch
        {
            "vertical length" => vertical with { Length = Length.Zero },
            "horizontal length" => line with { Length = Length.Pt(-14_000) },
            "vertical thickness" => vertical with { Thickness = Length.Pt(-1) },
            "horizontal thickness" => line with { Thickness = Length.Pt(-1) },
            "orientation" => line with { Orientation = (LineOrientation)7 },
            "outline width" => outline with { Width = Length.Pt(-100) },
            _ => outline with { StrokeWidth = Length.Pt(-1) },
        };

        var error = Assert.Single(Errors(Template(Detail(20, element))));

        Assert.Equal("Sections[0].Elements[0]", error.Path);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    // The page rounds the two ends of a line to 1/64 pt, so a line can be drawn 1/64 pt longer than its length is. Here the length is just within
    // what the pattern allows, and where the line starts moves its far end over: the check tries the line where it is drawn.
    [Fact]
    public void A_horizontal_line_that_is_rounded_up_to_too_many_dashes_is_an_error_of_the_element()
    {
        const double Unit = 1.0 / 65_536;
        var template = Template(Detail(20, Bar(0, 3125 + (511 * Unit), Fine(1, 1), Color.Black, x: 511 * Unit))) with
        {
            PageSize = new PageSize(Length.Pt(14_400), Length.Pt(842)),
        };

        var error = Assert.Single(Errors(template));

        Assert.Equal("Sections[0].Elements[0]", error.Path);
        Assert.Contains("too many dashes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fine_pattern_of_a_short_horizontal_line_is_right()
    {
        using var fonts = TestFonts.Collection();

        var result = Render(fonts, Template(Detail(20, Bar(0, 500, Fine(1, 1), Color.Black))), Rows(1));

        Assert.Single(Drawn.Lines(Drawn.Lists(result)[0]));
    }

    // A line or an outline that cannot be seen has no dashes, so its pattern is not tried.
    [Fact]
    public void A_pattern_of_what_cannot_be_seen_is_not_tried()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(
            20,
            Rule(10, Fine(1, 1), Color.Transparent),
            new RectangleElement { Width = Length.Pt(100), Height = Length.Pt(10), StrokeWidth = Length.Pt(1), StrokePattern = Fine(1, 1) },
            new RectangleElement { Width = Length.Pt(100), Height = Length.Pt(10), Stroke = Color.Black, StrokePattern = Fine(1, 1) }));

        Assert.Empty(Drawn.Lists(Render(fonts, template, Rows(1)))[0].Items);
    }

    // ---- images -----------------------------------------------------------------------------------------------------------------------

    // The exception of the core says what is wrong with the drawing; the report adds which element it was, and no value of a row.
    [Fact]
    public void A_drawing_with_too_many_dashes_in_its_box_is_refused_with_the_path_of_the_element()
    {
        using var fonts = TestFonts.Collection();
        const string DeepDashes = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 1000">
            <path d="M0 500H1000" stroke="#000000" stroke-width="900" stroke-dasharray="0.61"/></svg>
            """;
        var image = new ImageElement { Width = Length.Pt(1_800), Height = Length.Pt(1_800), Column = "title" };
        var template = Template(Detail(1_800, new LineElement { Length = Length.Pt(10), Thickness = Length.Pt(1) }, image)) with
        {
            PageSize = new PageSize(Length.Pt(2_000), Length.Pt(2_000)),
        };
        var drawing = Svg(DeepDashes);

        var failure = Assert.Throws<HattatImageException>(() => Render(fonts, template, Rows(1), _ => drawing));

        Assert.StartsWith("Sections[0].Elements[1]: ", failure.Message, StringComparison.Ordinal);
        var cause = Assert.IsType<HattatImageException>(failure.InnerException);
        Assert.Contains("too many dashes", cause.Message, StringComparison.Ordinal);
        Assert.EndsWith(cause.Message, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Row 01", failure.Message, StringComparison.Ordinal);
    }

    // The other thing that the page refuses a drawing for: too much work to draw in its box. The same drawing in a small box is drawn.
    [Fact]
    public void A_drawing_that_is_too_much_work_in_its_box_is_refused_with_the_path_of_the_element()
    {
        using var fonts = TestFonts.Collection();
        const string Layer = "<rect width=\"1000\" height=\"1414\" fill=\"#A83232\" fill-opacity=\".5\"/>";
        var drawing = Svg(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1000 1414\">" + string.Concat(Enumerable.Repeat(Layer, 1_000)) + "</svg>");
        var large = new ImageElement { Width = Length.Pt(500), Height = Length.Pt(700), Column = "title" };
        var line = new LineElement { Length = Length.Pt(10), Thickness = Length.Pt(1) };

        var failure = Assert.Throws<HattatImageException>(() => Render(fonts, Template(Detail(700, line, large)), Rows(1), _ => drawing));

        Assert.StartsWith("Sections[0].Elements[1]: ", failure.Message, StringComparison.Ordinal);
        var cause = Assert.IsType<HattatImageException>(failure.InnerException);
        Assert.Contains("too much work to draw in this box", cause.Message, StringComparison.Ordinal);
        Assert.EndsWith(cause.Message, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Row 01", failure.Message, StringComparison.Ordinal);

        var small = large with { Width = Length.Pt(50), Height = Length.Pt(70) };
        var result = Render(fonts, Template(Detail(700, small)), Rows(1), _ => drawing);
        Assert.NotEmpty(Drawn.Lists(result)[0].Items);
    }

    // What the functions of the application throw comes out as it is.
    [Fact]
    public void An_exception_of_the_function_of_the_images_is_not_wrapped()
    {
        using var fonts = TestFonts.Collection();
        var thrown = new HattatImageException("The picture of the shelf cannot be read.");
        var image = new ImageElement { Width = Length.Pt(10), Height = Length.Pt(10), Key = "k" };

        var failure = Assert.Throws<HattatImageException>(() => Render(fonts, Template(Detail(20, image)), Rows(1), _ => throw thrown));

        Assert.Same(thrown, failure);
    }

    [Theory]
    [InlineData(ImageFit.Contain, 1.0, 0, 25, 100, 50, 255)]
    [InlineData(ImageFit.Stretch, 0.5, 0, 0, 100, 100, 128)]
    [InlineData(ImageFit.Cover, 0.25, -50, 0, 200, 100, 64)]
    public void An_image_is_fitted_and_faded_as_the_element_says(
        ImageFit fit, double opacity, int x, int y, int width, int height, byte alpha)
    {
        using var fonts = TestFonts.Collection();
        var image = new ImageElement
        {
            X = Length.Pt(100), Width = Length.Pt(100), Height = Length.Pt(100), Key = "k", Fit = fit, Opacity = opacity,
        };

        var items = Drawn.Lists(Render(fonts, Template(Detail(100, image)), Rows(1), _ => Wide()))[0].Items;

        var item = Assert.Single(items);
        if (fit == ImageFit.Cover)
        {
            var group = Assert.IsType<GroupItem>(item);
            Assert.Equal(
                (Margin + (100 * 64), Margin, 100 * 64, 100 * 64),
                (group.ClipXFixed!.Value, group.ClipYFixed, group.ClipWidthFixed, group.ClipHeightFixed));
            item = Assert.Single(group.Items);
        }

        var picture = Assert.IsType<ImageItem>(item);
        Assert.Equal(
            (Margin + ((100 + x) * 64), Margin + (y * 64), width * 64, height * 64, alpha),
            (picture.XFixed, picture.YFixed, picture.WidthFixed, picture.HeightFixed, picture.Alpha));
    }

    // ---- SVG drawings -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_svg_logo_is_on_every_page_as_paths()
    {
        using var fonts = TestFonts.Collection();
        var logo = Svg(Logo);
        var template = Template(
            Section(ReportSectionKind.PageHeader, 50, new ImageElement { Width = Length.Pt(40), Height = Length.Pt(40), Key = "logo" }),
            Detail(100, Bar(0, 100, LinePattern.Solid, Color.Black)));

        var result = Render(fonts, template, Rows(12), _ => logo);

        var pages = Drawn.Lists(result);
        Assert.Equal(2, pages.Count);
        Assert.All(pages, page => Assert.Single(page.Items.OfType<PathItem>()));
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Document.Warnings);
        Assert.Equal(0, Drawn.ImageObjects(Drawn.Pdf(result)));
    }

    [Fact]
    public void An_svg_with_parts_that_are_not_drawn_is_a_warning_of_the_report()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(
            50,
            new ImageElement { Width = Length.Pt(40), Height = Length.Pt(40), Key = "logo" },
            new ImageElement { X = Length.Pt(50), Width = Length.Pt(40), Height = Length.Pt(40), Column = "title", Opacity = 0 }));
        var logo = Svg(LogoWithAGradient);
        var other = Svg(LogoWithAGradient);

        var result = Render(fonts, template, Rows(3), key => key == "logo" ? logo : other);

        Assert.All(result.Warnings, warning => Assert.Equal((ReportWarningKind.ImagePartNotDrawn, 3), (warning.Kind, warning.Count)));
        OrdinalAssert.Equal(["Sections[0].Elements[0]", "Sections[0].Elements[1]"], result.Warnings.Select(warning => warning.Path));
        OrdinalAssert.Equal(["logo", "title"], result.Warnings.Select(warning => warning.Name));
        OrdinalAssert.Equal(
            [
                "The image \"logo\" has parts that are not drawn, or not as the file says; the warnings of the document say which.",
                "An image of the column \"title\" has parts that are not drawn, or not as the file says; the warnings of the document say which.",
            ],
            result.Warnings.Select(warning => warning.Message).ToArray());

        // What the drawing says is in the document, once, and the report does not copy it.
        var said = Assert.Single(result.Document.Warnings);
        Assert.Equal(HattatWarningKind.SvgFeatureNotSupported, said.Kind);
        Assert.Contains("linearGradient", said.Message, StringComparison.Ordinal);
    }

    // The whole drawing is drawn, but its line with one width: the warning of the report does not say that a part is missing.
    [Fact]
    public void A_drawing_that_is_drawn_in_a_simpler_way_is_a_warning_of_the_report()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(50, new ImageElement { Width = Length.Pt(40), Height = Length.Pt(40), Key = "logo" }));
        var logo = Svg(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 20 10\">"
            + "<rect transform=\"scale(2 1)\" x=\"1\" y=\"1\" width=\"8\" height=\"8\" fill=\"none\" stroke=\"#A83232\"/></svg>");

        var result = Render(fonts, template, Rows(1), _ => logo);

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.ImagePartNotDrawn, warning.Kind);
        OrdinalAssert.Equal(
            ["The image \"logo\" has parts that are not drawn, or not as the file says; the warnings of the document say which."],
            [warning.Message]);
        Assert.Contains("one width", Assert.Single(result.Document.Warnings).Message, StringComparison.Ordinal);
        Assert.NotEmpty(Drawn.Lists(result)[0].Items);
    }

    // The uneven scale comes from the box here, not from the file: it is found when the image is put on the page, and only the document has it.
    [Fact]
    public void A_stroke_that_the_box_stretches_unevenly_is_told_by_the_document_alone()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(
            50,
            new ImageElement { Width = Length.Pt(100), Height = Length.Pt(20), Key = "logo", Fit = ImageFit.Stretch }));
        var logo = Svg(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\">"
            + "<rect x=\"1\" y=\"1\" width=\"8\" height=\"8\" fill=\"none\" stroke=\"#A83232\"/></svg>");

        var result = Render(fonts, template, Rows(1), _ => logo);

        Assert.Empty(result.Warnings);
        var said = Assert.Single(result.Document.Warnings);
        Assert.Equal(HattatWarningKind.SvgFeatureNotSupported, said.Kind);
        Assert.Contains("one width", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_picture_and_a_drawing_that_is_whole_are_no_warning()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Detail(50, new ImageElement { Width = Length.Pt(40), Height = Length.Pt(40), Column = "title" }));
        var logo = Svg(Logo);
        var picture = Wide();

        var result = Render(fonts, template, Rows(2), key => key == "Row 01" ? logo : picture);

        Assert.Empty(result.Warnings);
    }

    // The lines of a drawing that are far longer than their dashes in the box are refused by the core when the image is put on the page.
    [Fact]
    public void A_drawing_with_too_many_dashes_in_its_box_stops_the_report()
    {
        using var fonts = TestFonts.Collection();
        var drawing = Svg(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1000 1000\">"
            + "<path d=\"M0 500H1000\" stroke=\"#000000\" stroke-width=\"900\" stroke-dasharray=\"0.61\"/></svg>");
        ReportTemplate Sized(double side) => new()
        {
            PageSize = new PageSize(Length.Pt(2000), Length.Pt(2000)),
            MarginLeft = Length.Zero,
            MarginTop = Length.Zero,
            MarginRight = Length.Zero,
            MarginBottom = Length.Zero,
            Sections = [Detail(side, new ImageElement { Width = Length.Pt(side), Height = Length.Pt(side), Key = "k" })],
        };

        Assert.Single(Drawn.Lists(Render(fonts, Sized(PageSize.A4.Width.Points), Rows(1), _ => drawing)));
        var failure = Assert.Throws<HattatImageException>(
            () => Render(fonts, Sized(PageSize.A4.Width.Points * 3), Rows(1), _ => drawing));
        Assert.Contains("too many dashes", failure.Message, StringComparison.Ordinal);
    }
}
