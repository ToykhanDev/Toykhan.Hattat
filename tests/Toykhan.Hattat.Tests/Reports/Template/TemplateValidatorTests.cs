using System.Diagnostics.CodeAnalysis;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Template;

/// <summary>
/// The templates that the tests of the reports work with: a right template of a bookshop order list that has every kind of section and every kind of
/// element, and what is needed to change a part of it.
/// </summary>
internal static class TemplateSamples
{
    // The places of the sections of the right template.
    internal const int ReportHeader = 0;
    internal const int PageHeader = 1;
    internal const int GroupHeader = 2;
    internal const int Detail = 3;
    internal const int GroupFooter = 4;
    internal const int ReportFooter = 5;
    internal const int PageFooter = 6;

    internal static TextStyle Style(double size = 10) => new() { FontFamily = TestCollections.LatinFamily, Size = size };

    internal static ReportSortKey Key(string column) => new(column);

    internal static ReportSection Section(ReportSectionKind kind, int level, double heightMm, params ReportElement[] elements) =>
        new() { Kind = kind, GroupLevel = level, Height = Length.Mm(heightMm), Elements = elements };

    internal static StaticTextElement Static(string text, double xMm = 0, double yMm = 0, double widthMm = 100, double heightMm = 5) =>
        new() { Text = text, X = Length.Mm(xMm), Y = Length.Mm(yMm), Width = Length.Mm(widthMm), Height = Length.Mm(heightMm), Style = Style() };

    internal static ColumnElement Column(string column, double xMm = 0, double yMm = 0, double widthMm = 100, double heightMm = 5,
        ReportFormat? format = null) =>
        new() { Column = column, X = Length.Mm(xMm), Y = Length.Mm(yMm), Width = Length.Mm(widthMm), Height = Length.Mm(heightMm), Style = Style(),
            Format = format };

    /// <summary>
    /// A4 with margins of 10 mm (a content area of 190 mm by 277 mm), one group (the shelf of a book), the books of a shelf in order of their titles,
    /// and a section of every kind: seven sections, whose places are the constants of this class. The detail has six elements: a title, a price, a
    /// date, an image, a line and a rectangle.
    /// </summary>
    internal static ReportTemplate Valid() => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Mm(10),
        MarginTop = Length.Mm(10),
        MarginRight = Length.Mm(10),
        MarginBottom = Length.Mm(10),
        Groups = [Key("shelf")],
        Sorting = [Key("title")],
        Sections =
        [
            Section(ReportSectionKind.ReportHeader, 0, 15, Static("Hattat Books: open orders", widthMm: 190, heightMm: 8)),
            Section(ReportSectionKind.PageHeader, 0, 10, Static("Orders", widthMm: 190, heightMm: 6)),
            Section(ReportSectionKind.GroupHeader, 1, 8, Column("shelf", heightMm: 6)),
            Section(
                ReportSectionKind.Detail,
                0,
                7,
                Column("title"),
                Column("price", 100, widthMm: 30, format: new ReportFormat { Decimals = 2, UseGrouping = true }),
                Column("published", 130, widthMm: 30, format: new ReportFormat { DatePattern = "yyyy-MM-dd" }),
                new ImageElement { X = Length.Mm(170), Width = Length.Mm(10), Height = Length.Mm(6), Key = "cover" },
                new LineElement { Y = Length.Mm(6.5), Length = Length.Mm(190), Thickness = Length.Mm(0.2) },
                new RectangleElement { X = Length.Mm(182), Width = Length.Mm(6), Height = Length.Mm(5), Stroke = Color.Black,
                    StrokeWidth = Length.Mm(0.2) }),
            Section(
                ReportSectionKind.GroupFooter,
                1,
                8,
                new AggregateElement { Function = AggregateFunction.Sum, Column = "price", Width = Length.Mm(100), Height = Length.Mm(6),
                    Style = Style() },
                new AggregateElement { Function = AggregateFunction.Count, X = Length.Mm(100), Width = Length.Mm(30), Height = Length.Mm(6),
                    Style = Style() }),
            Section(ReportSectionKind.ReportFooter, 0, 8, new ParameterElement { Name = "printedBy", Width = Length.Mm(100), Height = Length.Mm(6),
                Style = Style() }),
            Section(ReportSectionKind.PageFooter, 0, 10, new PageNumberElement { Width = Length.Mm(190), Height = Length.Mm(6), Style = Style(),
                Align = TextAlign.Right }),
        ],
    };

    internal static ReportTemplate EditSection(ReportTemplate template, int section, Func<ReportSection, ReportSection> change) =>
        template with { Sections = template.Sections.Select((s, i) => i == section ? change(s) : s).ToList() };

    internal static ReportTemplate EditElement<T>(ReportTemplate template, int section, int element, Func<T, T> change)
        where T : ReportElement =>
        EditSection(template, section, s => s with { Elements = s.Elements.Select((e, i) => i == element ? change((T)e) : e).ToList() });

    internal static ReportTemplate AddSection(ReportTemplate template, ReportSection section) => template with { Sections = [.. template.Sections,
        section] };

    internal static ReportTemplate AddElement(ReportTemplate template, int section, ReportElement element) =>
        EditSection(template, section, s => s with { Elements = [.. s.Elements, element] });

    /// <summary>An element of a kind that the library does not have: a record can be derived from through its copy constructor.</summary>
    internal sealed record UnknownElement : ReportElement
    {
        internal UnknownElement(ReportElement original)
            : base(original)
        {
        }
    }

    /// <summary>A text of a kind that the library does not have: it has every field of a text, which the check of a text finds right.</summary>
    internal sealed record UnknownText : ReportTextElement
    {
        [SetsRequiredMembers]
        internal UnknownText(ReportTextElement original)
            : base(original)
        {
        }
    }
}

public class TemplateValidatorTests
{
    private const string Content = "inside the width of the content area";
    private const string Section = "inside the height of the section";

    // What each rule of the check says about a template that breaks it and nothing else: the errors that it has, the path and a part of the message
    // of each.
    private static readonly Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)> Rules = BuildRules();

    public static TheoryData<string> RuleNames()
    {
        var names = new TheoryData<string>();
        foreach (var name in Rules.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    private static string Detail(int element) => $"Sections[{TemplateSamples.Detail}].Elements[{element}]";

    private static Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)> BuildRules()
    {
        var rules = new Dictionary<string, (Func<ReportTemplate> Make, (string Path, string Fragment)[] Expected)>(StringComparer.Ordinal);
        void Rule(string name, Func<ReportTemplate> make, params (string Path, string Fragment)[] expected) => rules.Add(name, (make, expected));

        ReportTemplate V() => TemplateSamples.Valid();
        ReportTemplate Detailed<T>(int element, Func<T, T> change)
            where T : ReportElement => TemplateSamples.EditElement(V(), TemplateSamples.Detail, element, change);
        ReportTemplate Sectioned(int section, Func<ReportSection, ReportSection> change) => TemplateSamples.EditSection(V(), section, change);

        // the page
        Rule("page-size-is-the-default-value", () => V() with { PageSize = default }, ("PageSize", "no width or no height"));
        Rule("left-margin-below-zero", () => V() with { MarginLeft = Length.Mm(-1) }, ("MarginLeft", "below 0"));
        Rule("top-margin-below-zero", () => V() with { MarginTop = Length.Mm(-1) }, ("MarginTop", "below 0"));
        Rule("right-margin-below-zero", () => V() with { MarginRight = Length.Mm(-1) }, ("MarginRight", "below 0"));
        Rule("bottom-margin-below-zero", () => V() with { MarginBottom = Length.Mm(-1) }, ("MarginBottom", "below 0"));
        Rule("side-margins-leave-no-width", () => V() with { MarginLeft = Length.Mm(100), MarginRight = Length.Mm(120) }, ("MarginRight",
            "left and the right margin"));
        Rule("top-and-bottom-margins-leave-no-height", () => V() with { MarginTop = Length.Mm(150), MarginBottom = Length.Mm(150) }, ("MarginBottom",
            "top and the bottom margin"));
        Rule(
            "side-margins-are-the-whole-width",
            () => V() with { MarginLeft = Length.Pt(PageSize.A4.Width.Points / 2), MarginRight = Length.Pt(PageSize.A4.Width.Points / 2) },
            ("MarginRight", "left and the right margin"));
        Rule(
            "top-and-bottom-margins-are-the-whole-height",
            () => V() with { MarginTop = Length.Pt(PageSize.A4.Height.Points / 2), MarginBottom = Length.Pt(PageSize.A4.Height.Points / 2) },
            ("MarginBottom", "top and the bottom margin"));

        // the groups and the sorting
        Rule("more-than-three-groups", () => V() with { Groups = [new("a"), new("b"), new("c"), new("d")] }, ("Groups", "most is 3"));
        Rule("group-key-is-null", () => V() with { Groups = [null!] }, ("Groups[0]", "key is null"));
        Rule("group-key-has-no-column", () => V() with { Groups = [new("")] }, ("Groups[0]", "column is empty"));
        Rule("sorting-key-is-null", () => V() with { Sorting = [null!] }, ("Sorting[0]", "key is null"));
        Rule("sorting-key-has-no-column", () => V() with { Sorting = [new("")] }, ("Sorting[0]", "column is empty"));
        Rule("column-is-a-key-of-the-groups-and-of-the-sorting", () => V() with { Sorting = [new("shelf")] }, ("Sorting[0]", "already a key"));
        Rule("column-is-a-key-of-the-groups-twice", () => V() with { Groups = [new("shelf"), new("shelf")] }, ("Groups[1]", "already a key"));

        // the sections
        Rule("section-is-null", () => V() with { Sections = [.. V().Sections, null!] }, ("Sections[7]", "section is null"));
        Rule(
            "section-kind-is-not-defined",
            () => TemplateSamples.AddSection(V(), new ReportSection { Kind = (ReportSectionKind)99, Height = Length.Mm(5) }),
            ("Sections[7]", "kind of the section"));
        Rule(
            "kind-and-level-are-used-twice",
            () => TemplateSamples.AddSection(V(), TemplateSamples.Section(ReportSectionKind.Detail, 0, 5)),
            ("Sections[7]", "already Sections[3]"));
        Rule(
            "group-level-is-used-twice",
            () => TemplateSamples.AddSection(V(), TemplateSamples.Section(ReportSectionKind.GroupHeader, 1, 5)),
            ("Sections[7]", "already Sections[2]"));
        Rule("group-header-has-level-zero", () => Sectioned(TemplateSamples.GroupHeader, s => s with { GroupLevel = 0 }), ("Sections[2]",
            "from 1 to 1"));
        Rule("group-footer-is-above-the-groups", () => Sectioned(TemplateSamples.GroupFooter, s => s with { GroupLevel = 2 }), ("Sections[4]",
            "from 1 to 1"));
        Rule(
            "group-sections-without-groups",
            () => V() with { Groups = [] },
            ("Sections[2]", "needs a group"),
            ("Sections[4]", "needs a group"));
        Rule("detail-has-a-group-level", () => Sectioned(TemplateSamples.Detail, s => s with { GroupLevel = 1 }), ("Sections[3]", "is 0"));
        Rule("page-header-has-a-group-level", () => Sectioned(TemplateSamples.PageHeader, s => s with { GroupLevel = 1 }), ("Sections[1]", "is 0"));
        Rule("section-height-is-zero", () => Sectioned(TemplateSamples.Detail, s => s with { Height = Length.Zero }), ("Sections[3]",
            "height of the section"));
        Rule("section-height-is-below-zero", () => Sectioned(TemplateSamples.Detail, s => s with { Height = Length.Mm(-2) }), ("Sections[3]",
            "height of the section"));
        Rule("page-header-starts-a-page", () => Sectioned(TemplateSamples.PageHeader, s => s with { StartOnNewPage = true }), ("Sections[1]",
            "new page"));
        Rule("group-footer-starts-a-page", () => Sectioned(TemplateSamples.GroupFooter, s => s with { StartOnNewPage = true }), ("Sections[4]",
            "new page"));
        Rule("detail-is-repeated-on-every-page", () => Sectioned(TemplateSamples.Detail, s => s with { RepeatOnEveryPage = true }), ("Sections[3]",
            "repeated"));
        Rule(
            "page-header-is-repeated-on-every-page",
            () => Sectioned(TemplateSamples.PageHeader, s => s with { RepeatOnEveryPage = true }),
            ("Sections[1]", "repeated"));
        Rule(
            "page-bands-leave-no-body",
            () => TemplateSamples.EditSection(Sectioned(TemplateSamples.PageHeader, s => s with { Height = Length.Mm(150) }),
                TemplateSamples.PageFooter, s => s with { Height = Length.Mm(130) }),
            ("Sections[6]", "no room for the body"));
        Rule("page-header-alone-fills-the-page", () => Sectioned(TemplateSamples.PageHeader, s => s with { Height = Length.Mm(277) }),
            ("Sections[6]", "no room for the body"));
        Rule(
            "page-header-and-footer-are-the-content-area",
            () => TemplateSamples.EditSection(Sectioned(TemplateSamples.PageHeader, s => s with { Height = Length.Mm(100) }),
                TemplateSamples.PageFooter, s => s with { Height = Length.Mm(177) }),
            ("Sections[6]", "no room for the body"));
        Rule(
            "page-header-and-footer-leave-less-than-the-tolerance",
            () => TemplateSamples.EditSection(Sectioned(TemplateSamples.PageHeader, s => s with { Height = Length.Mm(200) }),
                TemplateSamples.PageFooter, s => s with { Height = Length.Mm(76.95) }),
            ("Sections[6]", "no room for the body"));
        Rule("group-footer-is-repeated-on-every-page", () => Sectioned(TemplateSamples.GroupFooter, s => s with { RepeatOnEveryPage = true }),
            ("Sections[4]", "repeated"));
        Rule("report-footer-starts-a-page", () => Sectioned(TemplateSamples.ReportFooter, s => s with { StartOnNewPage = true }), ("Sections[5]",
            "new page"));

        // an element: what all of them need
        Rule("element-is-null", () => TemplateSamples.AddElement(V(), TemplateSamples.Detail, null!), (Detail(6), "element is null"));
        Rule(
            "element-is-of-a-kind-the-library-does-not-have",
            () => TemplateSamples.AddElement(V(), TemplateSamples.Detail, new TemplateSamples.UnknownElement(TemplateSamples.Column("x"))),
            (Detail(6), "not one that this library knows"));
        Rule("element-is-left-of-the-content-area", () => Detailed<ColumnElement>(0, e => e with { X = Length.Mm(-1) }), (Detail(0), Content));
        Rule("element-is-right-of-the-content-area", () => Detailed<ColumnElement>(0, e => e with { X = Length.Mm(100) }), (Detail(0), Content));
        Rule("element-is-above-its-section", () => Detailed<ColumnElement>(0, e => e with { Y = Length.Mm(-1) }), (Detail(0), Section));
        Rule("element-is-below-its-section", () => Detailed<ColumnElement>(0, e => e with { Y = Length.Mm(3) }), (Detail(0), Section));
        Rule(
            "element-is-of-a-kind-of-text-the-library-does-not-have",
            () => TemplateSamples.AddElement(V(), TemplateSamples.Detail, new TemplateSamples.UnknownText(TemplateSamples.Column("x"))),
            (Detail(6), "not one that this library knows"));

        // a text
        Rule("text-has-no-width", () => Detailed<ColumnElement>(0, e => e with { Width = Length.Zero }), (Detail(0),
            "width and the height of the text"));
        Rule("text-has-no-height", () => Detailed<ColumnElement>(0, e => e with { Height = Length.Zero }), (Detail(0),
            "width and the height of the text"));
        Rule("text-has-a-negative-width", () => Detailed<ColumnElement>(0, e => e with { Width = Length.Mm(-5) }), (Detail(0),
            "width and the height of the text"));
        Rule("text-has-no-lines", () => Detailed<ColumnElement>(0, e => e with { MaxLines = 0 }), (Detail(0), "most lines"));
        Rule("text-alignment-is-not-defined", () => Detailed<ColumnElement>(0, e => e with { Align = (TextAlign)99 }), (Detail(0),
            "alignment is not one of"));
        Rule("text-direction-is-not-defined", () => Detailed<ColumnElement>(0, e => e with { Direction = (TextDirection)99 }), (Detail(0),
            "direction is not one of"));
        Rule(
            "text-vertical-alignment-is-not-defined",
            () => Detailed<ColumnElement>(0, e => e with { VerticalAlign = (VerticalAlign)99 }),
            (Detail(0), "vertical alignment is not one of"));
        Rule(
            "text-in-a-page-header-grows",
            () => TemplateSamples.EditElement<StaticTextElement>(V(), TemplateSamples.PageHeader, 0, e => e with { CanGrow = true }),
            ("Sections[1].Elements[0]", "page header or a page footer does not grow"));
        Rule(
            "text-in-a-page-footer-grows",
            () => TemplateSamples.AddElement(V(), TemplateSamples.PageFooter, TemplateSamples.Column("x") with { CanGrow = true }),
            ("Sections[6].Elements[1]", "page header or a page footer does not grow"));
        Rule(
            "page-number-grows-in-a-detail",
            () => TemplateSamples.AddElement(V(), TemplateSamples.Detail, new PageNumberElement { Width = Length.Mm(30), Height = Length.Mm(5),
                Style = TemplateSamples.Style(), CanGrow = true }),
            (Detail(6), "page number does not grow"));
        Rule("text-has-no-style", () => Detailed<ColumnElement>(0, e => e with { Style = null! }), (Detail(0), "no text style"));
        Rule("style-has-no-size", () => Detailed<ColumnElement>(0, e => e with { Style = TemplateSamples.Style(0) }), (Detail(0),
            "text style is not right"));
        Rule("style-has-no-weight", () => Detailed<ColumnElement>(0, e => e with { Style = TemplateSamples.Style() with { Weight = 0 } }),
            (Detail(0), "text style is not right"));
        Rule("style-has-no-family", () => Detailed<ColumnElement>(0,
            e => e with { Style = TemplateSamples.Style() with { FontFamily = string.Empty } }), (Detail(0), "text style is not right"));
        Rule(
            "style-family-is-not-registered",
            () => Detailed<ColumnElement>(0, e => e with { Style = TemplateSamples.Style() with { FontFamily = "No Such Family" } }),
            (Detail(0), "'No Such Family'"));

        // each kind of text
        Rule(
            "static-text-is-null",
            () => TemplateSamples.EditElement<StaticTextElement>(V(), TemplateSamples.ReportHeader, 0, e => e with { Text = null! }),
            ("Sections[0].Elements[0]", "text is null"));
        Rule("column-has-no-name", () => Detailed<ColumnElement>(0, e => e with { Column = string.Empty }), (Detail(0),
            "name of the column is empty"));
        Rule(
            "parameter-has-no-name",
            () => TemplateSamples.EditElement<ParameterElement>(V(), TemplateSamples.ReportFooter, 0, e => e with { Name = string.Empty }),
            ("Sections[5].Elements[0]", "name of the parameter is empty"));
        Rule(
            "page-number-has-no-pattern",
            () => TemplateSamples.EditElement<PageNumberElement>(V(), TemplateSamples.PageFooter, 0, e => e with { Pattern = string.Empty }),
            ("Sections[6].Elements[0]", "pattern of the page number is empty"));
        Rule(
            "aggregate-is-in-a-detail",
            () => TemplateSamples.AddElement(V(), TemplateSamples.Detail, new AggregateElement { Function = AggregateFunction.Count,
                Width = Length.Mm(30), Height = Length.Mm(5), Style = TemplateSamples.Style() }),
            (Detail(6), "cannot be in a detail"));
        Rule(
            "sum-has-no-column",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 0, e => e with { Column = null }),
            ("Sections[4].Elements[0]", "sum needs"));
        Rule(
            "sum-has-an-empty-column",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 0, e => e with { Column = string.Empty }),
            ("Sections[4].Elements[0]", "sum needs"));
        Rule(
            "count-has-an-empty-column",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 1, e => e with { Column = string.Empty }),
            ("Sections[4].Elements[1]", "column of the aggregate is empty"));
        Rule(
            "aggregate-function-is-not-defined",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 1,
                e => e with { Function = (AggregateFunction)99 }),
            ("Sections[4].Elements[1]", "function of the aggregate"));

        // a format
        Rule(
            "format-has-eleven-decimals",
            () => Detailed<ColumnElement>(1, e => e with { Format = new ReportFormat { Decimals = 11 } }),
            (Detail(1), "Decimals is not from 0 to 10"));
        Rule(
            "format-has-a-negative-number-of-decimals",
            () => Detailed<ColumnElement>(1, e => e with { Format = new ReportFormat { Decimals = -1 } }),
            (Detail(1), "Decimals is not from 0 to 10"));
        Rule(
            "format-of-a-parameter-has-an-empty-date-pattern",
            () => TemplateSamples.EditElement<ParameterElement>(V(), TemplateSamples.ReportFooter, 0,
                e => e with { Format = new ReportFormat { DatePattern = " " } }),
            ("Sections[5].Elements[0]", "DatePattern is empty"));
        Rule(
            "format-of-an-aggregate-has-a-date-pattern-that-is-not-one",
            () => TemplateSamples.EditElement<AggregateElement>(V(), TemplateSamples.GroupFooter, 0,
                e => e with { Format = new ReportFormat { DatePattern = "%" } }),
            ("Sections[4].Elements[0]", "not a date pattern"));

        Rule(
            "format-date-pattern-is-the-universal-full-pattern",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "U" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-has-the-zone-offset",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "yyyy-MM-dd HH:mm zzz" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-has-the-short-zone-offset",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "HH:mm z" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-has-the-zone-offset-after-a-quoted-text",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "yyyy 'z' zz" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-has-the-zone-offset-after-an-escaped-character",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "yyyy \\z z" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-has-the-zone-offset-after-the-quote-of-the-other-kind",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "yyyy \"it's\" z" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-is-one-specifier-of-the-zone",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "%z" } }),
            (Detail(2), "time zone of the machine"));
        Rule(
            "format-date-pattern-is-one-character-that-is-no-pattern",
            () => Detailed<ColumnElement>(2, e => e with { Format = new ReportFormat { DatePattern = "z" } }),
            (Detail(2), "not a date pattern"));

        // a line, a rectangle and an image
        Rule("line-has-no-length", () => Detailed<LineElement>(4, e => e with { Length = Length.Zero }), (Detail(4), "length of the line"));
        Rule("line-has-a-negative-length", () => Detailed<LineElement>(4, e => e with { Length = Length.Mm(-5) }), (Detail(4), "length of the line"));
        Rule(
            "vertical-line-has-a-negative-length",
            () => Detailed<LineElement>(4, e => e with { Orientation = LineOrientation.Vertical, Y = Length.Zero, Length = Length.Mm(-5) }),
            (Detail(4), "length of the line"));
        Rule("line-has-a-negative-thickness", () => Detailed<LineElement>(4, e => e with { Thickness = Length.Mm(-0.1) }), (Detail(4),
            "thickness of the line"));
        Rule("line-orientation-is-not-defined", () => Detailed<LineElement>(4, e => e with { Orientation = (LineOrientation)99 }), (Detail(4),
            "orientation of the line"));
        Rule(
            "line-orientation-is-not-defined-and-its-length-is-not-placed",
            () => Detailed<LineElement>(4, e => e with { Orientation = (LineOrientation)99, Length = Length.Mm(250), Thickness = Length.Mm(1) }),
            (Detail(4), "orientation of the line"));
        Rule(
            "line-orientation-is-not-defined-and-its-thickness-is-not-placed",
            () => Detailed<LineElement>(4, e => e with { Orientation = (LineOrientation)99, X = Length.Mm(189.5), Thickness = Length.Mm(1) }),
            (Detail(4), "orientation of the line"));
        Rule("horizontal-line-is-stretched", () => Detailed<LineElement>(4, e => e with { StretchToSection = true }), (Detail(4),
            "horizontal line cannot be stretched"));
        Rule("horizontal-line-is-longer-than-the-content-area", () => Detailed<LineElement>(4, e => e with { Length = Length.Mm(200) }), (Detail(4),
            Content));
        Rule("horizontal-line-is-thick-below-its-section", () => Detailed<LineElement>(4, e => e with { Thickness = Length.Mm(1) }), (Detail(4),
            Section));
        Rule(
            "vertical-line-is-longer-than-its-section",
            () => Detailed<LineElement>(4, e => e with { Orientation = LineOrientation.Vertical, Y = Length.Zero, Length = Length.Mm(8),
                Thickness = Length.Mm(0.2) }),
            (Detail(4), Section));
        Rule(
            "vertical-line-is-thick-beyond-the-content-area",
            () => Detailed<LineElement>(4, e => e with { Orientation = LineOrientation.Vertical, X = Length.Mm(189.5), Y = Length.Zero,
                Length = Length.Mm(5), Thickness = Length.Mm(1) }),
            (Detail(4), Content));
        Rule("rectangle-has-no-width", () => Detailed<RectangleElement>(5, e => e with { Width = Length.Zero }), (Detail(5),
            "width and the height of the rectangle"));
        Rule("rectangle-has-a-negative-width", () => Detailed<RectangleElement>(5, e => e with { Width = Length.Mm(-5) }), (Detail(5),
            "width and the height of the rectangle"));
        Rule("rectangle-has-a-negative-height", () => Detailed<RectangleElement>(5, e => e with { Height = Length.Mm(-5) }), (Detail(5),
            "width and the height of the rectangle"));
        Rule("rectangle-has-no-height", () => Detailed<RectangleElement>(5, e => e with { Height = Length.Zero }), (Detail(5),
            "width and the height of the rectangle"));
        Rule("rectangle-is-right-of-the-content-area", () => Detailed<RectangleElement>(5, e => e with { X = Length.Mm(185) }), (Detail(5), Content));
        Rule("rectangle-is-above-its-section", () => Detailed<RectangleElement>(5, e => e with { Y = Length.Mm(-1) }), (Detail(5), Section));
        Rule("rectangle-has-a-negative-outline", () => Detailed<RectangleElement>(5, e => e with { StrokeWidth = Length.Mm(-1) }), (Detail(5),
            "outline is below 0"));
        Rule("image-has-no-key-or-column", () => Detailed<ImageElement>(3, e => e with { Key = null }), (Detail(3), "neither a key nor a column"));
        Rule("image-has-a-key-and-a-column", () => Detailed<ImageElement>(3, e => e with { Column = "cover" }), (Detail(3), "a key and a column"));
        Rule("image-has-an-empty-key", () => Detailed<ImageElement>(3, e => e with { Key = string.Empty }), (Detail(3),
            "neither a key nor a column"));
        Rule("image-has-no-height", () => Detailed<ImageElement>(3, e => e with { Height = Length.Zero }), (Detail(3),
            "width and the height of the image"));
        Rule("image-has-a-negative-height", () => Detailed<ImageElement>(3, e => e with { Height = Length.Mm(-5) }), (Detail(3),
            "width and the height of the image"));
        Rule("image-has-a-negative-width", () => Detailed<ImageElement>(3, e => e with { Width = Length.Mm(-5) }), (Detail(3),
            "width and the height of the image"));
        Rule("image-has-no-width", () => Detailed<ImageElement>(3, e => e with { Width = Length.Zero }), (Detail(3),
            "width and the height of the image"));
        Rule("image-is-left-of-the-content-area", () => Detailed<ImageElement>(3, e => e with { X = Length.Mm(-1) }), (Detail(3), Content));
        Rule("image-is-below-its-section", () => Detailed<ImageElement>(3, e => e with { Y = Length.Mm(2) }), (Detail(3), Section));
        Rule("image-alignment-is-not-defined", () => Detailed<ImageElement>(3, e => e with { Align = (ImageAlign)99 }), (Detail(3),
            "alignment of the image"));

        return rules;
    }

    private static string Show(IEnumerable<ReportTemplateError> errors) => string.Join(" | ",
        errors.Select(error => $"{error.Path}: {error.Message}"));

    [Fact]
    public void The_right_template_has_no_error()
    {
        using var fonts = TestFonts.Collection();

        var errors = TemplateValidator.Validate(TemplateSamples.Valid(), fonts);

        Assert.True(errors.Count == 0, Show(errors));
    }

    [Theory]
    [MemberData(nameof(RuleNames))]
    public void Every_rule_is_reported_with_its_path(string rule)
    {
        using var fonts = TestFonts.Collection();
        var (make, expected) = Rules[rule];

        var errors = TemplateValidator.Validate(make(), fonts);

        OrdinalAssert.Equal(expected.Select(e => e.Path), errors.Select(e => e.Path));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(
                errors[i].Message.Contains(expected[i].Fragment, StringComparison.Ordinal),
                $"The message of {rule} at {expected[i].Path} is '{errors[i].Message}' and does not have '{expected[i].Fragment}'.");
        }
    }

    [Fact]
    public void All_errors_come_at_once()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with
        {
            MarginLeft = Length.Mm(-1),
            Sorting = [new("shelf")],
        };
        template = TemplateSamples.EditElement<ColumnElement>(template, TemplateSamples.Detail, 0, e => e with { Column = string.Empty,
            Width = Length.Zero });
        template = TemplateSamples.EditSection(template, TemplateSamples.GroupHeader, s => s with { GroupLevel = 0 });
        template = TemplateSamples.EditElement<ImageElement>(template, TemplateSamples.Detail, 3, e => e with { Key = null });
        template = TemplateSamples.EditElement<AggregateElement>(template, TemplateSamples.GroupFooter, 0, e => e with { Column = null });
        template = TemplateSamples.EditElement<PageNumberElement>(template, TemplateSamples.PageFooter, 0, e => e with { Pattern = string.Empty });

        var errors = TemplateValidator.Validate(template, fonts);

        // The page, the sorting, then each section followed by its elements: the order of the template.
        OrdinalAssert.Equal(
            [
                "MarginLeft",
                "Sorting[0]",
                "Sections[2]",
                "Sections[3].Elements[0]",
                "Sections[3].Elements[0]",
                "Sections[3].Elements[3]",
                "Sections[4].Elements[0]",
                "Sections[6].Elements[0]",
            ],
            errors.Select(e => e.Path));
    }

    [Fact]
    public void The_same_template_has_the_same_errors_in_the_same_order()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with { MarginTop = Length.Mm(-1), Groups = [] };
        template = TemplateSamples.EditElement<ColumnElement>(template, TemplateSamples.Detail, 1, e => e with { Style = TemplateSamples.Style(0) });

        var first = TemplateValidator.Validate(template, fonts);
        var second = TemplateValidator.Validate(template, fonts);

        Assert.NotEmpty(first);
        OrdinalAssert.Equal(first.Select(e => $"{e.Path}: {e.Message}"), second.Select(e => $"{e.Path}: {e.Message}"));
    }

    [Fact]
    public void An_unregistered_font_family_is_an_error_of_its_element()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            1,
            e => e with { Style = TemplateSamples.Style() with { FontFamily = "Missing Family" } });
        template = TemplateSamples.EditElement<StaticTextElement>(
            template,
            TemplateSamples.ReportHeader,
            0,
            e => e with { Style = TemplateSamples.Style() with { FontFamily = "Missing Family" } });

        var errors = TemplateValidator.Validate(template, fonts);

        // The fonts have a fallback chain that would draw the text; the family is still an error, of each element that asks for it, with the same
        // words.
        OrdinalAssert.Equal(["Sections[0].Elements[0]", "Sections[3].Elements[1]"], errors.Select(e => e.Path));
        Assert.Contains("'Missing Family'", errors[0].Message, StringComparison.Ordinal);
        Assert.Equal(errors[0].Message, errors[1].Message, StringComparer.Ordinal);
    }

    [Fact]
    public void A_family_that_is_not_registered_is_an_error_in_fonts_that_have_no_fallback_chain_too()
    {
        using var fonts = TestCollections.Of("NotoSans-Regular.ttf");
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            0,
            e => e with { Style = TemplateSamples.Style() with { FontFamily = "Missing Family" } });

        var errors = TemplateValidator.Validate(template, fonts);

        OrdinalAssert.Equal([Detail(0)], errors.Select(e => e.Path));
        Assert.Contains("The font of the text style cannot be used", errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_style_that_the_fonts_only_stand_in_for_is_not_an_error()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            0,
            e => e with { Style = TemplateSamples.Style() with { Weight = 300, Italic = true, Language = "tr" } });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.True(errors.Count == 0, Show(errors));
    }

    [Fact]
    public void A_characters_that_no_font_has_is_not_an_error_of_the_template()
    {
        using var fonts = TestFonts.LatinOnlyCollection();

        var errors = TemplateValidator.Validate(TemplateSamples.Valid(), fonts);

        Assert.True(errors.Count == 0, Show(errors));
    }

    [Fact]
    public void A_collection_that_is_disposed_is_not_an_error_of_the_template()
    {
        var fonts = TestFonts.Collection();
        fonts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => TemplateValidator.Validate(TemplateSamples.Valid(), fonts));
    }

    [Fact]
    public void The_arguments_of_the_check_are_not_null()
    {
        using var fonts = TestFonts.Collection();

        Assert.Throws<ArgumentNullException>(() => TemplateValidator.Validate(null!, fonts));
        Assert.Throws<ArgumentNullException>(() => TemplateValidator.Validate(TemplateSamples.Valid(), null!));
    }

    [Theory]
    [InlineData("left", 0.0, true)]
    [InlineData("left", 0.09, true)]
    [InlineData("left", 0.1, true)]
    [InlineData("left", 0.11, false)]
    [InlineData("top", 0.09, true)]
    [InlineData("top", 0.1, true)]
    [InlineData("top", 0.11, false)]
    [InlineData("right", 0.0, true)]
    [InlineData("right", 0.09, true)]
    [InlineData("right", 0.1, true)]
    [InlineData("right", 0.11, false)]
    [InlineData("bottom", 0.0, true)]
    [InlineData("bottom", 0.09, true)]
    [InlineData("bottom", 0.1, true)]
    [InlineData("bottom", 0.11, false)]
    public void An_element_may_pass_its_section_by_a_tenth_of_a_millimetre(string side, double overshootMm, bool accepted)
    {
        // The title of the detail is 100 mm wide and 5 mm high, in a section of 7 mm of a content area of 190 mm. It is moved so that one side passes
        // by the overshoot.
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            0,
            e => side switch
            {
                "left" => e with { X = Length.Mm(-overshootMm) },
                "top" => e with { Y = Length.Mm(-overshootMm) },
                "right" => e with { X = Length.Mm(90 + overshootMm) },
                _ => e with { Y = Length.Mm(2 + overshootMm) },
            });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.True(accepted == (errors.Count == 0), $"{side} by {overshootMm} mm: {(accepted ? "refused" : "accepted")}. {Show(errors)}");
    }

    // The size that is the least that the engine has: one unit (1/65,536 of a point), and half of it, which is above 0 and is 0 units.
    private static readonly Length OneUnit = Length.Pt(1.0 / 65_536);
    private static readonly Length HalfUnit = Length.Pt(0.5 / 65_536);

    private static ReportTemplate WithSize(string what, Length size)
    {
        var template = TemplateSamples.Valid();
        return what switch
        {
            "page-width" => template with { PageSize = new PageSize(size, PageSize.A4.Height) },
            "page-height" => template with { PageSize = new PageSize(PageSize.A4.Width, size) },
            "section-height" => TemplateSamples.EditSection(template, TemplateSamples.Detail, s => s with { Height = size, Elements = [] }),
            "text-width" => TemplateSamples.EditElement<ColumnElement>(template, TemplateSamples.Detail, 0, e => e with { Width = size }),
            "text-height" => TemplateSamples.EditElement<ColumnElement>(template, TemplateSamples.Detail, 0, e => e with { Height = size }),
            "horizontal-line-length" => TemplateSamples.EditElement<LineElement>(template, TemplateSamples.Detail, 4, e => e with { Length = size }),
            "vertical-line-length" => TemplateSamples.EditElement<LineElement>(
                template,
                TemplateSamples.Detail,
                4,
                e => e with { Orientation = LineOrientation.Vertical, Y = Length.Zero, Length = size }),
            "rectangle-width" => TemplateSamples.EditElement<RectangleElement>(template, TemplateSamples.Detail, 5, e => e with { Width = size }),
            "rectangle-height" => TemplateSamples.EditElement<RectangleElement>(template, TemplateSamples.Detail, 5, e => e with { Height = size }),
            "image-width" => TemplateSamples.EditElement<ImageElement>(template, TemplateSamples.Detail, 3, e => e with { Width = size }),
            "image-height" => TemplateSamples.EditElement<ImageElement>(template, TemplateSamples.Detail, 3, e => e with { Height = size }),
            _ => throw new ArgumentOutOfRangeException(nameof(what), what, null),
        };
    }

    public static TheoryData<string> SizeNames() =>
    [
        "page-width", "page-height", "section-height", "text-width", "text-height", "horizontal-line-length", "vertical-line-length",
        "rectangle-width", "rectangle-height", "image-width", "image-height",
    ];

    private static string MessageOfSize(string what) => what switch
    {
        "page-width" or "page-height" => "no width or no height",
        "section-height" => "height of the section is not above 0",
        "text-width" or "text-height" => "of the text are not above 0",
        "horizontal-line-length" or "vertical-line-length" => "length of the line is not above 0",
        "rectangle-width" or "rectangle-height" => "of the rectangle are not above 0",
        _ => "of the image are not above 0",
    };

    [Theory]
    [MemberData(nameof(SizeNames))]
    public void A_width_a_height_or_a_length_that_is_above_0_and_is_no_unit_of_the_engine_is_refused(string what)
    {
        using var fonts = TestFonts.Collection();

        var errors = TemplateValidator.Validate(WithSize(what, HalfUnit), fonts);

        Assert.True(
            errors.Any(e => e.Message.Contains(MessageOfSize(what), StringComparison.Ordinal)),
            $"{what}: it is not refused for its size. {Show(errors)}");
    }

    [Theory]
    [MemberData(nameof(SizeNames))]
    public void A_width_a_height_or_a_length_of_one_unit_of_the_engine_is_not_refused_for_its_size(string what)
    {
        // A page of one unit has no content area, and an element in a section of one unit is outside it: those are errors of the places and not of
        // the sizes, so what is looked for is the message of the size.
        using var fonts = TestFonts.Collection();

        var errors = TemplateValidator.Validate(WithSize(what, OneUnit), fonts);

        Assert.True(
            errors.All(e => !e.Message.Contains(MessageOfSize(what), StringComparison.Ordinal)),
            $"{what}: it is refused for its size. {Show(errors)}");
    }

    [Fact]
    public void A_section_of_half_a_unit_is_refused_for_its_height_only_and_its_elements_are_not_measured_against_it()
    {
        // The detail keeps its six elements, which stand in the height of an ordinary section: a height that is no unit of the engine is not a
        // height to stand in, so the elements are not refused for being outside it, and the one error is the height itself.
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditSection(TemplateSamples.Valid(), TemplateSamples.Detail, s => s with { Height = HalfUnit });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.Equal(6, template.Sections[TemplateSamples.Detail].Elements.Count);
        Assert.True(errors.Count == 1, Show(errors));
        OrdinalAssert.Equal(["Sections[3]"], errors.Select(e => e.Path));
        OrdinalAssert.Equal(["The height of the section is not above 0."], errors.Select(e => e.Message));
    }

    [Fact]
    public void A_page_footer_of_half_a_unit_takes_no_room_and_the_page_header_that_fills_the_content_area_is_the_one_that_leaves_no_body()
    {
        // The footer is refused for its height and does not count as a band, so the error of the room is the one of the header, which is first in
        // the order of the sections. A footer that counted (0 units) would put the error on the footer, after its own error.
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditSection(
            TemplateSamples.EditSection(TemplateSamples.Valid(), TemplateSamples.PageHeader, s => s with { Height = Length.Mm(277) }),
            TemplateSamples.PageFooter,
            s => s with { Height = HalfUnit });

        var errors = TemplateValidator.Validate(template, fonts);

        OrdinalAssert.Equal(["Sections[1]", "Sections[6]"], errors.Select(e => e.Path));
        Assert.Contains("no room for the body", errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("height of the section is not above 0", errors[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_section_that_is_not_printed_is_checked_but_does_not_take_room_of_the_body()
    {
        using var fonts = TestFonts.Collection();
        var tall = TemplateSamples.EditSection(
            TemplateSamples.Valid(),
            TemplateSamples.PageFooter,
            s => s with { Height = Length.Mm(270), Print = false, Elements = [] });
        var wrong = TemplateSamples.EditSection(
            TemplateSamples.Valid(),
            TemplateSamples.ReportFooter,
            s => s with { Print = false, Elements = [TemplateSamples.Column("x", widthMm: 0)] });

        Assert.Empty(TemplateValidator.Validate(tall, fonts));
        var errors = TemplateValidator.Validate(wrong, fonts);
        OrdinalAssert.Equal(["Sections[5].Elements[0]"], errors.Select(e => e.Path));
    }

    [Fact]
    public void The_order_of_the_sections_does_not_change_the_check()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid();
        template = template with { Sections = template.Sections.Reverse().ToList() };

        Assert.Empty(TemplateValidator.Validate(template, fonts));
    }

    [Fact]
    public void A_template_of_three_groups_and_no_detail_is_right()
    {
        using var fonts = TestFonts.Collection();
        var template = new ReportTemplate
        {
            PageSize = PageSize.Letter.Landscape(),
            MarginLeft = Length.Mm(5),
            Groups = [new("a"), new("b", Descending: true), new("c")],
            Sections =
            [
                TemplateSamples.Section(ReportSectionKind.GroupHeader, 1, 5) with { StartOnNewPage = true, RepeatOnEveryPage = true },
                TemplateSamples.Section(ReportSectionKind.GroupHeader, 2, 5) with { RepeatOnEveryPage = true },
                TemplateSamples.Section(ReportSectionKind.GroupHeader, 3, 5),
                TemplateSamples.Section(ReportSectionKind.GroupFooter, 3, 5),
                TemplateSamples.Section(ReportSectionKind.Detail, 0, 5) with { StartOnNewPage = true },
            ],
        };

        Assert.Empty(TemplateValidator.Validate(template, fonts));
    }

    [Fact]
    public void A_template_that_has_no_section_is_right()
    {
        using var fonts = TestFonts.Collection();

        Assert.Empty(TemplateValidator.Validate(new ReportTemplate { PageSize = PageSize.A5, Sections = [] }, fonts));
    }

    [Fact]
    public void A_group_level_that_is_above_three_is_not_a_level()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with { Groups = [new("a"), new("b"), new("c"), new("d")], Sorting = [] };
        template = TemplateSamples.AddSection(template, TemplateSamples.Section(ReportSectionKind.GroupHeader, 4, 5));

        var errors = TemplateValidator.Validate(template, fonts);

        OrdinalAssert.Equal(["Groups", "Sections[7]"], errors.Select(e => e.Path));
        Assert.Contains("from 1 to 3", errors[1].Message, StringComparison.Ordinal);
    }
}
