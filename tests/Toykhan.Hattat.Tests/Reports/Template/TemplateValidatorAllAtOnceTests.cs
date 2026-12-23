using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Template;

/// <summary>
/// That the check finds all that is wrong with a template, in the order of the template: one error does not hide another that does not depend on it,
/// and the values on the edge of what is right are right.
/// </summary>
public class TemplateValidatorAllAtOnceTests
{
    private const string Content = "inside the width of the content area";
    private const string Section = "inside the height of the section";
    private const string Elements = "width and the height of the text";

    private static readonly Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)> Pairs = BuildPairs();

    public static TheoryData<string> PairNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in Pairs.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    private static string Detail(int element) => $"Sections[{TemplateSamples.Detail}].Elements[{element}]";

    private static Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)> BuildPairs()
    {
        var pairs = new Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)>(StringComparer.Ordinal);
        void Pair(string name, Func<ReportTemplate> make, params (string Path, string Fragment)[] expected) => pairs.Add(name, (make, expected));

        ReportTemplate V() => TemplateSamples.Valid();
        ReportTemplate Detailed<T>(ReportTemplate template, int element, Func<T, T> change)
            where T : ReportElement => TemplateSamples.EditElement(template, TemplateSamples.Detail, element, change);

        // a margin and the place of an element: the vertical measures do not hide the horizontal ones, and the other way round
        Pair(
            "top-margin-below-zero-and-element-too-wide",
            () => Detailed<ColumnElement>(V() with { MarginTop = Length.Mm(-1) }, 0, e => e with { Width = Length.Mm(250) }),
            ("MarginTop", "below 0"),
            (Detail(0), Content));
        Pair(
            "bottom-margin-below-zero-and-element-too-wide",
            () => Detailed<ColumnElement>(V() with { MarginBottom = Length.Mm(-1) }, 0, e => e with { Width = Length.Mm(250) }),
            ("MarginBottom", "below 0"),
            (Detail(0), Content));
        Pair(
            "top-and-bottom-margins-too-large-and-element-too-wide",
            () => Detailed<ColumnElement>(V() with { MarginTop = Length.Mm(150), MarginBottom = Length.Mm(150) }, 0,
                e => e with { Width = Length.Mm(250) }),
            ("MarginBottom", "top and the bottom margin"),
            (Detail(0), Content));
        Pair(
            "left-margin-below-zero-and-element-too-low",
            () => Detailed<ColumnElement>(V() with { MarginLeft = Length.Mm(-1) }, 0, e => e with { Y = Length.Mm(3) }),
            ("MarginLeft", "below 0"),
            (Detail(0), Section));
        Pair(
            "right-margin-below-zero-and-element-too-low",
            () => Detailed<ColumnElement>(V() with { MarginRight = Length.Mm(-1) }, 0, e => e with { Y = Length.Mm(3) }),
            ("MarginRight", "below 0"),
            (Detail(0), Section));
        Pair(
            "side-margins-too-large-and-element-too-low",
            () => Detailed<ColumnElement>(V() with { MarginLeft = Length.Mm(150), MarginRight = Length.Mm(100) }, 0,
                e => e with { Y = Length.Mm(3) }),
            ("MarginRight", "left and the right margin"),
            (Detail(0), Section));
        Pair(
            "bottom-margin-below-zero-and-side-margins-too-large",
            () => V() with { MarginBottom = Length.Mm(-1), MarginLeft = Length.Mm(150), MarginRight = Length.Mm(100) },
            ("MarginRight", "left and the right margin"),
            ("MarginBottom", "below 0"));
        Pair(
            "top-margin-below-zero-and-side-margins-too-large",
            () => V() with { MarginTop = Length.Mm(-1), MarginLeft = Length.Mm(150), MarginRight = Length.Mm(100) },
            ("MarginTop", "below 0"),
            ("MarginRight", "left and the right margin"));
        Pair(
            "left-margin-below-zero-and-bottom-margin-too-large",
            () => V() with { MarginLeft = Length.Mm(-1), MarginTop = Length.Mm(150), MarginBottom = Length.Mm(150) },
            ("MarginLeft", "below 0"),
            ("MarginBottom", "top and the bottom margin"));

        // the size of an element and its place
        Pair(
            "text-has-no-width-and-is-below-its-section",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Width = Length.Zero, Y = Length.Mm(50) }),
            (Detail(0), Elements),
            (Detail(0), Section));
        Pair(
            "text-has-no-height-and-is-left-of-the-content-area",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Height = Length.Zero, X = Length.Mm(-5) }),
            (Detail(0), Elements),
            (Detail(0), Content));
        Pair(
            "rectangle-has-no-width-and-is-below-its-section",
            () => Detailed<RectangleElement>(V(), 5, e => e with { Width = Length.Zero, Y = Length.Mm(50) }),
            (Detail(5), "width and the height of the rectangle"),
            (Detail(5), Section));
        Pair(
            "image-has-no-height-and-is-right-of-the-content-area",
            () => Detailed<ImageElement>(V(), 3, e => e with { Height = Length.Zero, X = Length.Mm(200) }),
            (Detail(3), "width and the height of the image"),
            (Detail(3), Content));
        Pair(
            "horizontal-line-has-no-length-and-is-below-its-section",
            () => Detailed<LineElement>(V(), 4, e => e with { Length = Length.Zero, Y = Length.Mm(50) }),
            (Detail(4), "length of the line"),
            (Detail(4), Section));
        Pair(
            "vertical-line-has-no-length-and-is-right-of-the-content-area",
            () => Detailed<LineElement>(V(), 4, e => e with { Orientation = LineOrientation.Vertical, Length = Length.Zero, X = Length.Mm(200),
                Y = Length.Zero }),
            (Detail(4), "length of the line"),
            (Detail(4), Content));
        Pair(
            "horizontal-line-has-a-negative-thickness-and-is-too-long",
            () => Detailed<LineElement>(V(), 4, e => e with { Thickness = Length.Mm(-1), Length = Length.Mm(250) }),
            (Detail(4), "thickness of the line"),
            (Detail(4), Content));

        // the place of an element that has no size, or has a size that is wrong: what it says of where it begins is still true
        Pair(
            "text-has-no-width-and-is-left-of-the-content-area",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Width = Length.Zero, X = Length.Mm(-50) }),
            (Detail(0), Elements),
            (Detail(0), Content));
        Pair(
            "text-has-no-width-and-begins-right-of-the-content-area",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Width = Length.Zero, X = Length.Mm(500) }),
            (Detail(0), Elements),
            (Detail(0), Content));
        Pair(
            "text-has-no-height-and-is-above-its-section",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Height = Length.Zero, Y = Length.Mm(-50) }),
            (Detail(0), Elements),
            (Detail(0), Section));
        Pair(
            "text-has-no-height-and-begins-below-its-section",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Height = Length.Zero, Y = Length.Mm(50) }),
            (Detail(0), Elements),
            (Detail(0), Section));
        Pair(
            "rectangle-has-no-height-and-is-above-its-section",
            () => Detailed<RectangleElement>(V(), 5, e => e with { Height = Length.Zero, Y = Length.Mm(-50) }),
            (Detail(5), "width and the height of the rectangle"),
            (Detail(5), Section));
        Pair(
            "image-has-no-width-and-begins-right-of-the-content-area",
            () => Detailed<ImageElement>(V(), 3, e => e with { Width = Length.Zero, X = Length.Mm(500) }),
            (Detail(3), "width and the height of the image"),
            (Detail(3), Content));
        Pair(
            "section-has-no-height-and-an-element-is-above-it",
            () => TemplateSamples.EditElement<ColumnElement>(
                TemplateSamples.EditSection(V(), TemplateSamples.Detail, s => s with { Height = Length.Zero }),
                TemplateSamples.Detail,
                0,
                e => e with { Y = Length.Mm(-50) }),
            ($"Sections[{TemplateSamples.Detail}]", "height of the section is not above 0"),
            (Detail(0), Section));
        Pair(
            "left-margin-below-zero-and-element-is-left-of-the-content-area",
            () => Detailed<ColumnElement>(V() with { MarginLeft = Length.Mm(-1) }, 0, e => e with { X = Length.Mm(-50) }),
            ("MarginLeft", "below 0"),
            (Detail(0), Content));
        Pair(
            "left-margin-below-zero-and-element-is-too-wide",
            () => Detailed<ColumnElement>(V() with { MarginLeft = Length.Mm(-50) }, 0, e => e with { Width = Length.Mm(205) }),
            ("MarginLeft", "below 0"),
            (Detail(0), Content));
        Pair(
            "line-has-no-orientation-and-is-left-of-the-content-area",
            () => Detailed<LineElement>(V(), 4, e => e with { Orientation = (LineOrientation)9, X = Length.Mm(-50) }),
            (Detail(4), "orientation of the line"),
            (Detail(4), Content));
        Pair(
            "line-has-no-orientation-and-is-above-its-section",
            () => Detailed<LineElement>(V(), 4, e => e with { Orientation = (LineOrientation)9, Y = Length.Mm(-50) }),
            (Detail(4), "orientation of the line"),
            (Detail(4), Section));

        // a margin that fills the page by itself is told even when the other margin is wrong
        Pair(
            "left-margin-below-zero-and-right-margin-wider-than-the-page",
            () => V() with { MarginLeft = Length.Mm(-50), MarginRight = Length.Mm(220) },
            ("MarginLeft", "below 0"),
            ("MarginRight", "left and the right margin"));
        Pair(
            "top-margin-below-zero-and-bottom-margin-higher-than-the-page",
            () => V() with { MarginTop = Length.Mm(-50), MarginBottom = Length.Mm(300) },
            ("MarginTop", "below 0"),
            ("MarginBottom", "top and the bottom margin"));
        Pair(
            "right-margin-below-zero-and-left-margin-wider-than-the-page",
            () => V() with { MarginLeft = Length.Mm(220), MarginRight = Length.Mm(-50) },
            ("MarginRight", "below 0"),
            ("MarginRight", "left and the right margin"));
        Pair(
            "bottom-margin-below-zero-and-top-margin-higher-than-the-page",
            () => V() with { MarginTop = Length.Mm(300), MarginBottom = Length.Mm(-50) },
            ("MarginBottom", "below 0"),
            ("MarginBottom", "top and the bottom margin"));

        // the pieces of a format
        Pair(
            "format-has-eleven-decimals-and-a-date-pattern-that-is-not-one",
            () => Detailed<ColumnElement>(V(), 1, e => e with { Format = new ReportFormat { Decimals = 11, DatePattern = "%" } }),
            (Detail(1), "Decimals is not from 0 to 10"),
            (Detail(1), "not a date pattern"));
        Pair(
            "format-has-an-empty-date-pattern-and-a-negative-number-of-decimals",
            () => Detailed<ColumnElement>(V(), 1, e => e with { Format = new ReportFormat { Decimals = -1, DatePattern = " " } }),
            (Detail(1), "Decimals is not from 0 to 10"),
            (Detail(1), "DatePattern is empty"));

        // the pieces of a style
        Pair(
            "style-has-no-size-and-a-family-that-is-not-registered",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style(0) with { FontFamily = "No Such Family" } }),
            (Detail(0), "font size"),
            (Detail(0), "'No Such Family'"));
        Pair(
            "style-has-no-weight-and-a-family-that-is-not-registered",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style() with { Weight = 0, FontFamily = "No Such Family" } }),
            (Detail(0), "font weight"),
            (Detail(0), "'No Such Family'"));
        Pair(
            "style-has-no-line-height-and-a-family-that-is-not-registered",
            () => Detailed<ColumnElement>(V(), 0,
                e => e with { Style = TemplateSamples.Style() with { LineHeight = 0, FontFamily = "No Such Family" } }),
            (Detail(0), "line height"),
            (Detail(0), "'No Such Family'"));
        Pair(
            "style-has-no-family-and-no-size",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style(0) with { FontFamily = string.Empty } }),
            (Detail(0), "font size"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-and-no-weight",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style() with { FontFamily = " ", Weight = 0 } }),
            (Detail(0), "font weight"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-and-no-line-height",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style() with { FontFamily = string.Empty, LineHeight = 0 } }),
            (Detail(0), "line height"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-no-size-no-weight-and-no-line-height",
            () => Detailed<ColumnElement>(V(), 0,
                e => e with { Style = TemplateSamples.Style(0) with { FontFamily = string.Empty, Weight = 0, LineHeight = 0 } }),
            (Detail(0), "font size"),
            (Detail(0), "font weight"),
            (Detail(0), "line height"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-at-all",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style() with { FontFamily = null! } }),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-at-all-and-no-size",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style(0) with { FontFamily = null! } }),
            (Detail(0), "font size"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-family-at-all-no-weight-and-no-line-height",
            () => Detailed<ColumnElement>(V(), 0,
                e => e with { Style = TemplateSamples.Style() with { FontFamily = null!, Weight = 0, LineHeight = 0 } }),
            (Detail(0), "font weight"),
            (Detail(0), "line height"),
            (Detail(0), "no font family"));
        Pair(
            "style-has-no-size-no-weight-and-no-line-height",
            () => Detailed<ColumnElement>(V(), 0, e => e with { Style = TemplateSamples.Style(0) with { Weight = 0, LineHeight = 0 } }),
            (Detail(0), "font size"),
            (Detail(0), "font weight"),
            (Detail(0), "line height"));

        Pair(
            "section-has-no-kind-and-a-level-that-no-kind-has",
            () => TemplateSamples.EditSection(V(), TemplateSamples.Detail, s => s with { Kind = (ReportSectionKind)99, GroupLevel = 7 }),
            ($"Sections[{TemplateSamples.Detail}]", "kind of the section"),
            ($"Sections[{TemplateSamples.Detail}]", "group level of a section is from 0 to 3"));

        // a section of a kind that is not defined: a level that no kind has is told, and a level that some kind has is not
        foreach (var level in new[] { -1, 4 })
        {
            Pair(
                $"section-has-no-kind-and-level-{(level < 0 ? "below-zero" : "past-the-groups")}",
                () => TemplateSamples.EditSection(V(), TemplateSamples.Detail, s => s with { Kind = (ReportSectionKind)99, GroupLevel = level }),
                ($"Sections[{TemplateSamples.Detail}]", "kind of the section"),
                ($"Sections[{TemplateSamples.Detail}]", "group level of a section is from 0 to 3"));
        }

        foreach (var level in new[] { 0, 3 })
        {
            Pair(
                $"section-has-no-kind-and-level-{level}",
                () => TemplateSamples.EditSection(V(), TemplateSamples.Detail, s => s with { Kind = (ReportSectionKind)99, GroupLevel = level }),
                ($"Sections[{TemplateSamples.Detail}]", "kind of the section"));
        }

        // the left edge of the content area is told where the width of the content area is not known
        Pair(
            "page-size-is-the-default-value-and-element-is-left-of-the-content-area",
            () => Detailed<ColumnElement>(V() with { PageSize = default }, 0, e => e with { X = Length.Mm(-50) }),
            ("PageSize", "no width or no height"),
            (Detail(0), Content));
        Pair(
            "margins-fill-the-page-and-element-is-left-of-the-content-area",
            () => Detailed<ColumnElement>(V() with { MarginLeft = Length.Mm(150), MarginRight = Length.Mm(100) }, 0,
                e => e with { X = Length.Mm(-50) }),
            ("MarginRight", "left and the right margin"),
            (Detail(0), Content));

        // an aggregate
        Pair(
            "aggregate-has-no-function-and-an-empty-column",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 1,
                e => e with { Function = (AggregateFunction)99, Column = string.Empty }),
            ("Sections[4].Elements[1]", "function of the aggregate"),
            ("Sections[4].Elements[1]", "column of the aggregate is empty"));

        // the order: the template's, whatever the order in which the rules are found
        Pair(
            "page-bands-come-with-their-section-not-after-all-sections",
            () => new ReportTemplate
            {
                PageSize = PageSize.A4,
                MarginTop = Length.Mm(10),
                MarginBottom = Length.Mm(10),
                Sections =
                [
                    TemplateSamples.Section(ReportSectionKind.PageHeader, 0, 150),
                    TemplateSamples.Section(ReportSectionKind.PageFooter, 0, 130),
                    TemplateSamples.Section(ReportSectionKind.Detail, 0, 7, TemplateSamples.Column(string.Empty)),
                ],
            },
            ("Sections[1]", "no room for the body"),
            ("Sections[2].Elements[0]", "name of the column is empty"));
        Pair(
            "page-bands-come-after-the-elements-of-the-sections-before-them",
            () => new ReportTemplate
            {
                PageSize = PageSize.A4,
                MarginTop = Length.Mm(10),
                MarginBottom = Length.Mm(10),
                Sections =
                [
                    TemplateSamples.Section(ReportSectionKind.PageHeader, 0, 150, TemplateSamples.Column(string.Empty)),
                    TemplateSamples.Section(ReportSectionKind.PageFooter, 0, 130, TemplateSamples.Column(string.Empty)),
                    TemplateSamples.Section(ReportSectionKind.Detail, 0, 7, TemplateSamples.Column(string.Empty)),
                ],
            },
            ("Sections[0].Elements[0]", "name of the column is empty"),
            ("Sections[1]", "no room for the body"),
            ("Sections[1].Elements[0]", "name of the column is empty"),
            ("Sections[2].Elements[0]", "name of the column is empty"));
        Pair(
            "page-bands-come-in-the-section-of-the-page-header-when-there-is-no-footer",
            () => new ReportTemplate
            {
                PageSize = PageSize.A4,
                MarginTop = Length.Mm(10),
                MarginBottom = Length.Mm(10),
                Sections =
                [
                    TemplateSamples.Section(ReportSectionKind.Detail, 0, 7, TemplateSamples.Column(string.Empty)),
                    TemplateSamples.Section(ReportSectionKind.PageHeader, 0, 277),
                ],
            },
            ("Sections[0].Elements[0]", "name of the column is empty"),
            ("Sections[1]", "no room for the body"));
        Pair(
            "column-that-is-a-key-twice-comes-in-the-place-of-the-key",
            () => new ReportTemplate { PageSize = PageSize.A4, Groups = [new("a"), new("a")], Sorting = [null!], Sections = [] },
            ("Groups[1]", "already a key"),
            ("Sorting[0]", "key is null"));
        Pair(
            "column-of-the-sorting-that-is-a-key-of-the-groups-comes-in-its-place",
            () => new ReportTemplate { PageSize = PageSize.A4, Groups = [new("a")], Sorting = [new(string.Empty), new("a"), null!], Sections = [] },
            ("Sorting[0]", "column is empty"),
            ("Sorting[1]", "already a key"),
            ("Sorting[2]", "key is null"));
        Pair(
            "too-many-groups-come-before-the-keys-of-the-groups",
            () => new ReportTemplate { PageSize = PageSize.A4, Groups = [new("a"), new("b"), new("c"), new("a")], Sections = [] },
            ("Groups", "most is 3"),
            ("Groups[3]", "already a key"));

        return pairs;
    }

    [Theory]
    [MemberData(nameof(PairNames))]
    public void An_error_does_not_hide_another_that_does_not_depend_on_it(string pair)
    {
        using var fonts = TestFonts.Collection();
        var (make, expected) = Pairs[pair];

        var errors = TemplateValidator.Validate(make(), fonts);

        OrdinalAssert.Equal(expected.Select(e => e.Path), errors.Select(e => e.Path));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(
                errors[i].Message.Contains(expected[i].Fragment, StringComparison.Ordinal),
                $"The message of {pair} at {expected[i].Path} is '{errors[i].Message}' and does not have '{expected[i].Fragment}'.");
        }
    }

    [Fact]
    public void The_message_of_a_style_has_nothing_that_the_runtime_adds()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            0,
            e => e with { Style = TemplateSamples.Style(0) with { Weight = 0, LineHeight = 0 } });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.Equal(3, errors.Count);
        foreach (var error in errors)
        {
            Assert.DoesNotContain("(Parameter", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Actual value", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain('\n', error.Message);
        }
    }

    [Fact]
    public void All_the_errors_of_a_template_that_is_wrong_in_every_part_come_in_the_order_of_the_template()
    {
        using var fonts = TestFonts.Collection();
        var template = new ReportTemplate
        {
            PageSize = PageSize.A4,
            MarginLeft = Length.Mm(-1),
            MarginTop = Length.Mm(-1),
            MarginRight = Length.Mm(-1),
            MarginBottom = Length.Mm(-1),
            Groups = [new("a"), new("a")],
            Sorting = [new("b"), null!],
            Sections =
            [
                TemplateSamples.Section(ReportSectionKind.PageFooter, 0, 0, TemplateSamples.Column(string.Empty, widthMm: 0)),
                TemplateSamples.Section(ReportSectionKind.PageFooter, 0, 5),
                TemplateSamples.Section(ReportSectionKind.Detail, 0, 5, TemplateSamples.Column("x", 500, 20)),
            ],
        };

        var errors = TemplateValidator.Validate(template, fonts);

        OrdinalAssert.Equal(
            [
                "MarginLeft",
                "MarginTop",
                "MarginRight",
                "MarginBottom",
                "Groups[1]",
                "Sorting[1]",
                "Sections[0]",
                "Sections[0].Elements[0]",
                "Sections[0].Elements[0]",
                "Sections[1]",
                "Sections[2].Elements[0]",
                "Sections[2].Elements[0]",
            ],
            errors.Select(e => e.Path));
    }

    [Theory]
    [InlineData("yyyy-MM-dd")]
    [InlineData("d")]
    [InlineData("G")]
    [InlineData("o")]
    [InlineData("O")]
    [InlineData("s")]
    [InlineData("u")]
    [InlineData("r")]
    [InlineData("yyyy-MM-dd K")]
    [InlineData("yyyy-MM-dd 'z'")]
    [InlineData("yyyy-MM-dd \\z")]
    [InlineData("yyyy-MM-dd \"zone z\"")]
    [InlineData("%d")]
    [InlineData("%U")]
    [InlineData("yyyy 'U'")]
    [InlineData("'\\' z'")]
    [InlineData("\"\\\" z\"")]
    [InlineData("yyyy 'it\\'s z'")]
    public void A_date_pattern_that_does_not_read_the_time_zone_is_right(string pattern)
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            2,
            e => e with { Format = new ReportFormat { DatePattern = pattern } });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.True(errors.Count == 0, string.Join(" | ", errors.Select(e => $"{e.Path}: {e.Message}")));
    }

    // A page header of the height that is left over, and a page footer of 10 mm, in A4 with margins of 10 mm above and below: they leave a body
    // of the given number of units, to the unit (the lengths are made from units, which give themselves back).
    private static ReportTemplate BandsOf(long bodyUnits)
    {
        var margin = Length.Mm(10);
        var content = ReportUnits.Of(Length.Pt(PageSize.A4.Height.Points - margin.Points - margin.Points));
        var header = ReportUnits.ToLength(content - ReportUnits.Of(margin) - bodyUnits);
        return new ReportTemplate
        {
            PageSize = PageSize.A4,
            MarginTop = margin,
            MarginBottom = margin,
            Sections =
            [
                TemplateSamples.Section(ReportSectionKind.PageHeader, 0, 0) with { Height = header },
                TemplateSamples.Section(ReportSectionKind.PageFooter, 0, 0) with { Height = margin },
            ],
        };
    }

    [Fact]
    public void A_body_that_is_the_margin_of_a_tenth_of_a_millimetre_is_no_body()
    {
        using var fonts = TestFonts.Collection();

        var errors = TemplateValidator.Validate(BandsOf(ReportUnits.FitTolerance), fonts);

        OrdinalAssert.Equal(["Sections[1]"], errors.Select(e => e.Path));
        Assert.Contains("no room for the body", errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_body_that_is_one_unit_more_than_the_margin_is_a_body()
    {
        using var fonts = TestFonts.Collection();

        Assert.Empty(TemplateValidator.Validate(BandsOf(ReportUnits.FitTolerance + 1), fonts));
        Assert.Empty(TemplateValidator.Validate(BandsOf(ReportUnits.FitTolerance * 4), fonts));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(18_576)]
    public void A_body_that_is_not_more_than_the_margin_is_no_body_whatever_the_rounding(long bodyUnits)
    {
        using var fonts = TestFonts.Collection();

        var errors = TemplateValidator.Validate(BandsOf(bodyUnits), fonts);

        OrdinalAssert.Equal(["Sections[1]"], errors.Select(e => e.Path));
    }

    // The values on the edge of what is right: the check does not refuse them.
    [Theory]
    [InlineData("decimals-0")]
    [InlineData("decimals-10")]
    [InlineData("max-lines-1")]
    [InlineData("line-thickness-0")]
    [InlineData("outline-width-0")]
    [InlineData("empty-static-text")]
    [InlineData("page-bands-leave-a-body-of-twice-the-tolerance")]
    [InlineData("keys-that-differ-in-case")]
    [InlineData("margins-of-the-width-less-a-tolerance")]
    [InlineData("rectangle-by-a-tenth-of-a-millimetre-left")]
    [InlineData("rectangle-by-a-tenth-of-a-millimetre-below")]
    [InlineData("image-by-a-tenth-of-a-millimetre-above")]
    [InlineData("image-by-a-tenth-of-a-millimetre-right")]
    [InlineData("line-by-a-tenth-of-a-millimetre-right")]
    [InlineData("vertical-line-by-a-tenth-of-a-millimetre-below")]
    [InlineData("narrow-content-area-by-a-tenth-of-a-millimetre")]
    [InlineData("low-section-by-a-tenth-of-a-millimetre")]
    [InlineData("group-header-is-repeated-and-starts-a-page")]
    [InlineData("detail-starts-a-page")]
    [InlineData("page-bands-leave-a-body-of-the-tolerance-and-a-unit")]
    public void A_value_on_the_edge_of_what_is_right_is_right(string name)
    {
        using var fonts = TestFonts.Collection();
        var template = Edge(name);

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.True(errors.Count == 0, string.Join(" | ", errors.Select(e => $"{e.Path}: {e.Message}")));
    }

    private static ReportTemplate Edge(string name)
    {
        var v = TemplateSamples.Valid();
        ReportTemplate Detailed<T>(int element, Func<T, T> change)
            where T : ReportElement => TemplateSamples.EditElement(v, TemplateSamples.Detail, element, change);

        return name switch
        {
            "decimals-0" => Detailed<ColumnElement>(1, e => e with { Format = new ReportFormat { Decimals = 0 } }),
            "decimals-10" => Detailed<ColumnElement>(1, e => e with { Format = new ReportFormat { Decimals = 10 } }),
            "max-lines-1" => Detailed<ColumnElement>(0, e => e with { MaxLines = 1 }),
            "line-thickness-0" => Detailed<LineElement>(4, e => e with { Thickness = Length.Zero }),
            "outline-width-0" => Detailed<RectangleElement>(5, e => e with { StrokeWidth = Length.Zero }),
            "empty-static-text" => TemplateSamples.EditElement<StaticTextElement>(v, TemplateSamples.ReportHeader, 0,
                e => e with { Text = string.Empty }),
            "page-bands-leave-a-body-of-twice-the-tolerance" => TemplateSamples.EditSection(
                TemplateSamples.EditSection(v, TemplateSamples.PageHeader, s => s with { Height = Length.Mm(200) }),
                TemplateSamples.PageFooter,
                s => s with { Height = Length.Mm(76.8) }),
            "keys-that-differ-in-case" => v with { Groups = [new("shelf")], Sorting = [new("SHELF")] },
            "margins-of-the-width-less-a-tolerance" => v with { MarginLeft = Length.Mm(104.9), MarginRight = Length.Mm(104.9), Sections = [] },
            "rectangle-by-a-tenth-of-a-millimetre-left" => Detailed<RectangleElement>(5, e => e with { X = Length.Mm(-0.1) }),
            "rectangle-by-a-tenth-of-a-millimetre-below" => Detailed<RectangleElement>(5, e => e with { Y = Length.Mm(2.1) }),
            "image-by-a-tenth-of-a-millimetre-above" => Detailed<ImageElement>(3, e => e with { Y = Length.Mm(-0.1) }),
            "image-by-a-tenth-of-a-millimetre-right" => Detailed<ImageElement>(3, e => e with { X = Length.Mm(180.1) }),
            "line-by-a-tenth-of-a-millimetre-right" => Detailed<LineElement>(4, e => e with { X = Length.Mm(0.1) }),
            "vertical-line-by-a-tenth-of-a-millimetre-below" => Detailed<LineElement>(4, e => e with { Orientation = LineOrientation.Vertical,
                Y = Length.Mm(0.1), Length = Length.Mm(7), Thickness = Length.Mm(0.2) }),
            "narrow-content-area-by-a-tenth-of-a-millimetre" => new ReportTemplate
            {
                PageSize = PageSize.A4,
                MarginLeft = Length.Mm(1),
                MarginRight = Length.Mm(20),
                Sections = [TemplateSamples.Section(ReportSectionKind.ReportHeader, 0, 15, TemplateSamples.Static("Orders", widthMm: 189.1))],
            },
            "low-section-by-a-tenth-of-a-millimetre" => Detailed<ColumnElement>(0, e => e with { Y = Length.Mm(2.1) }),
            "group-header-is-repeated-and-starts-a-page" => TemplateSamples.EditSection(v, TemplateSamples.GroupHeader,
                s => s with { StartOnNewPage = true, RepeatOnEveryPage = true }),
            "page-bands-leave-a-body-of-the-tolerance-and-a-unit" => BandsOf(ReportUnits.FitTolerance + 1),
            "detail-starts-a-page" => TemplateSamples.EditSection(v, TemplateSamples.Detail, s => s with { StartOnNewPage = true }),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No such edge."),
        };
    }
}
