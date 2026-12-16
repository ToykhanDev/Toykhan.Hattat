using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// The acceptance layout of the design (RM section 7): two documents, the first long, on A4 pages. The template, the data and the flow that the data
/// makes with the template are given here together, so that the three parts that meet in the flow test against one thing: the data side builds the
/// flow from <see cref="Data"/> and <see cref="Template"/> and compares it with <see cref="Flow()"/>; the layout paginates <see cref="Flow()"/> and
/// expects the five pages of the table; the drawing draws them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The report.</b> An order has a form (the header of group 1, a whole page high), then a list (the header of group 2: it starts on a new page and
/// is printed again on every page that the list goes on to) of the books that are on it, by shelf (the header of group 3), and a note at the end of
/// the list (the footer of group 2). The groups are <c>order</c>, <c>list</c> and <c>shelf</c>; the rows are put in order by <c>title</c> in a shelf.
/// </para>
/// <para>
/// <b>Rows.</b> After the rows are put in order there are eight: order A-1001 has rows 0 to 5 (shelf S1 has rows 0 to 2, shelf S2 has 3 and 4, shelf
/// S3 has 5), and order B-2002 has rows 6 and 7, all in shelf S1. <see cref="Data"/> gives them mixed up, as the data side gets them.
/// </para>
/// <para>
/// <b>Pages.</b> A page has a body of 257 mm (the content of 277 mm, less the page header and the page footer of 10 mm each); the form is as high as
/// the body, a detail is 70 mm high, so three of them and the headers go on a page. The pages are the table of the design: 1 the form of A; 2 the
/// list header and rows 0 to 2 (the header of shelf S2 goes with its first row and does not fit, so it is the next page's); 3 the list header again,
/// the shelves S2 and S3 with rows 3 to 5, and the note; 4 the form of B (it does not fit under the note); 5 the list header, the shelf and rows 6
/// and 7, and the note.
/// </para>
/// </remarks>
internal static class AcceptanceSample
{
    /// <summary>The place of the page header in <see cref="Template"/>.</summary>
    internal const int PageHeader = 0;

    /// <summary>The place of the header of the order, the form, which is a group of level 1.</summary>
    internal const int Form = 1;

    /// <summary>The place of the header of the list, a group of level 2 that starts on a new page and is repeated.</summary>
    internal const int ListHeader = 2;

    /// <summary>The place of the header of a shelf, a group of level 3.</summary>
    internal const int ShelfHeader = 3;

    /// <summary>The place of the detail, a book.</summary>
    internal const int Book = 4;

    /// <summary>The place of the footer of the list, a group of level 2: its note.</summary>
    internal const int ListFooter = 5;

    /// <summary>The place of the page footer.</summary>
    internal const int PageFooter = 6;

    /// <summary>The number of the rows.</summary>
    internal const int RowCount = 8;

    /// <summary>
    /// The place in <see cref="ReportFlow.Body"/> of the first block of each of the five pages of the design: the form of A, the list header of A,
    /// the header of the shelf S2 (the list header is printed again above it), the form of B, and the list header of B. The report header is not in
    /// the body, and there is none.
    /// </summary>
    internal static readonly IReadOnlyList<int> PageStarts = [0, 1, 6, 12, 13];

    /// <summary>
    /// The template. It is right (the check finds no error). The groups are <c>order</c>, <c>list</c> and <c>shelf</c>; the sorting is by
    /// <c>title</c>. The page header has the order of the first row of the page, the list header the number of the books on the order, the book a
    /// title, a price and a cover (an image whose key is in the column <c>cover</c>), the note of the list the sum of the prices and the number of
    /// the books on the order, and the page footer the title of the last row of the page and the number of the page.
    /// </summary>
    internal static ReportTemplate Template() => new()
    {
        PageSize = PageSize.A4,
        MarginLeft = Length.Mm(10),
        MarginTop = Length.Mm(10),
        MarginRight = Length.Mm(10),
        MarginBottom = Length.Mm(10),
        Groups = [TemplateSamples.Key("order"), TemplateSamples.Key("list"), TemplateSamples.Key("shelf")],
        Sorting = [TemplateSamples.Key("title")],
        Sections =
        [
            TemplateSamples.Section(
                ReportSectionKind.PageHeader,
                0,
                10,
                TemplateSamples.Column("order", widthMm: 100, heightMm: 6)),
            TemplateSamples.Section(
                ReportSectionKind.GroupHeader,
                1,
                257,
                TemplateSamples.Static("Order form", widthMm: 190, heightMm: 8),
                TemplateSamples.Column("order", yMm: 10, widthMm: 100, heightMm: 8)),
            ListHeaderSection(),
            TemplateSamples.Section(ReportSectionKind.GroupHeader, 3, 8, TemplateSamples.Column("shelf", heightMm: 6)),
            TemplateSamples.Section(
                ReportSectionKind.Detail,
                0,
                70,
                TemplateSamples.Column("title", widthMm: 120, heightMm: 6),
                TemplateSamples.Column("price", 130, widthMm: 30, heightMm: 6, format: new ReportFormat { Decimals = 2 }),
                new ImageElement { Y = Length.Mm(10), Width = Length.Mm(40), Height = Length.Mm(58), Column = "cover" }),
            TemplateSamples.Section(
                ReportSectionKind.GroupFooter,
                2,
                8,
                new AggregateElement { Function = AggregateFunction.Sum, Column = "price", Width = Length.Mm(100), Height = Length.Mm(6),
                    Style = TemplateSamples.Style() },
                new AggregateElement { Function = AggregateFunction.Count, X = Length.Mm(100), Width = Length.Mm(30), Height = Length.Mm(6),
                    Style = TemplateSamples.Style() }),
            TemplateSamples.Section(
                ReportSectionKind.PageFooter,
                0,
                10,
                TemplateSamples.Column("title", widthMm: 100, heightMm: 6),
                new PageNumberElement { X = Length.Mm(100), Width = Length.Mm(90), Height = Length.Mm(6), Style = TemplateSamples.Style(),
                    Align = TextAlign.Right }),
        ],
    };

    private static ReportSection ListHeaderSection() => new()
    {
        Kind = ReportSectionKind.GroupHeader,
        GroupLevel = 2,
        Height = Length.Mm(10),
        StartOnNewPage = true,
        RepeatOnEveryPage = true,
        Elements =
        [
            TemplateSamples.Static("Books on the order", widthMm: 120, heightMm: 6),
            new AggregateElement { Function = AggregateFunction.Count, X = Length.Mm(130), Width = Length.Mm(30), Height = Length.Mm(6),
                Style = TemplateSamples.Style() },
        ],
    };

    /// <summary>
    /// The data: the columns <c>order</c>, <c>list</c>, <c>shelf</c>, <c>title</c>, <c>price</c> (a decimal) and <c>cover</c> (a key of an image;
    /// empty for a book that has none). The rows are not in order: put in order by the groups and by <c>title</c> they are the rows that
    /// <see cref="Flow()"/> has, and the titles run from A to H, so that the title of a row tells its place.
    /// </summary>
    internal static ReportData Data() => new(
        ["order", "list", "shelf", "title", "price", "cover"],
        [
            ["B-2002", "books", "S1", "Harbour Lamps", 6.60m, "cover-08"],
            ["A-1001", "books", "S2", "Ember Letters", 11.00m, string.Empty],
            ["A-1001", "books", "S1", "Clockwork Orchard", 15.25m, "cover-03"],
            ["A-1001", "books", "S3", "Fathoms", 7.75m, "cover-06"],
            ["B-2002", "books", "S1", "Gardens of Salt", 13.40m, "cover-07"],
            ["A-1001", "books", "S1", "Atlas of Quiet Harbours", 12.50m, "cover-01"],
            ["A-1001", "books", "S2", "Dune Light", 9.99m, "cover-04"],
            ["A-1001", "books", "S1", "Bread and Binding", 8.00m, "cover-02"],
        ]);

    /// <summary>The flow that <see cref="Data"/> makes with <see cref="Template"/>, over the sections of a new template.</summary>
    internal static ReportFlow Flow() => Flow(Template());

    /// <summary>
    /// The flow that <see cref="Data"/> makes with a template of the shape of <see cref="Template"/>, over the sections of that template.
    /// </summary>
    /// <param name="template">The template, which has the sections at the places that this class says.</param>
    internal static ReportFlow Flow(ReportTemplate template) => FlowOf.For(template, RowCount)
        .Open(1, 0, 5).Open(2, 0, 5)
        .Open(3, 0, 2).Detail(0).Detail(1).Detail(2).Close(3)
        .Open(3, 3, 4).Detail(3).Detail(4).Close(3)
        .Open(3, 5, 5).Detail(5).Close(3)
        .Close(2).Close(1)
        .Open(1, 6, 7).Open(2, 6, 7)
        .Open(3, 6, 7).Detail(6).Detail(7).Close(3)
        .Close(2).Close(1)
        .Done();
}
