using System.Collections.Concurrent;
using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// The report that the end to end tests make: the order forms of a bookshop, on A4 pages with margins of 10 mm. An order has a form (the header of
/// group 1: a whole page high, with a logo, a frame, the customer, the address in a box that grows, and the totals), a list (the header of group 2: a
/// new page, printed again on every page that the list goes on to) of the books on it, by shelf (the header of group 3), a note at the end of the
/// list (the footer of group 2), and a page header and a page footer with the number of the page. The orders and the books are invented.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pages.</b> The body of a page is 257 mm (the content of 277 mm, less the page header and the page footer of 10 mm each). A book takes 32 mm,
/// the list header 14 mm, a shelf header 8 mm and the note 20 mm. <see cref="ShortOrder"/> has three books on one shelf: its form, and its list on a
/// second page. <see cref="LongOrder"/> has nine, five on one shelf and four on another: its form, and a list that goes over two pages (seven books
/// and the two shelves on the first, and the list header again, two books and the note on the second). <see cref="BothOrders"/> has the long order
/// and then the short one, which makes five pages; the form of the short order does not fit under the note of the long one, so it starts a page.
/// </para>
/// <para>
/// <b>Columns.</b> Twelve: <c>order</c>, <c>list</c>, <c>shelf</c>, <c>title</c>, <c>author</c>, <c>quantity</c>, <c>price</c>, <c>amount</c>,
/// <c>cover</c> (the key of an image), <c>customer</c>, <c>address</c> and <c>placed</c> (a date). <see cref="Options"/> gives only the thousands
/// separator and a pattern of dates as the default format: the number of decimals is that of the format of each element.
/// </para>
/// </remarks>
internal static class BookshopOrder
{
    /// <summary>The place of the page header in <see cref="Template"/>.</summary>
    internal const int PageHeader = 0;

    /// <summary>The place of the form, the header of the order (group 1).</summary>
    internal const int Form = 1;

    /// <summary>The place of the header of the list (group 2).</summary>
    internal const int ListHeader = 2;

    /// <summary>The place of the header of a shelf (group 3).</summary>
    internal const int ShelfHeader = 3;

    /// <summary>The place of the detail, a book.</summary>
    internal const int Book = 4;

    /// <summary>The place of the note at the end of the list (the footer of group 2).</summary>
    internal const int ListFooter = 5;

    /// <summary>The place of the page footer.</summary>
    internal const int PageFooter = 6;

    /// <summary>The height of the box of the address, in millimetres.</summary>
    internal const double AddressBoxMm = 25;

    /// <summary>The order that has a list of two pages.</summary>
    internal const string LongOrderNumber = "ORD-1001";

    /// <summary>The order that has a list of one page.</summary>
    internal const string ShortOrderNumber = "ORD-1002";

    /// <summary>The names of the columns of the data, in order.</summary>
    internal static readonly IReadOnlyList<string> Columns =
        ["order", "list", "shelf", "title", "author", "quantity", "price", "amount", "cover", "customer", "address", "placed"];

    /// <summary>A book on an order: the shelf, the title, the author, the number of copies, the price of a copy and the key of the cover.</summary>
    internal sealed record BookLine(string Shelf, string Title, string Author, int Quantity, decimal Price, string Cover)
    {
        /// <summary>The amount of the line: the copies at their price.</summary>
        internal decimal Amount => Quantity * Price;
    }

    /// <summary>An order: its number, the customer, the address (one line to a line of text), the day and the books.</summary>
    internal sealed record OrderLines(string Number, string Customer, string Address, DateOnly Placed, IReadOnlyList<BookLine> Books)
    {
        /// <summary>The sum of the amounts of the books.</summary>
        internal decimal Total => Books.Sum(book => book.Amount);

        /// <summary>The number of the copies.</summary>
        internal int Copies => Books.Sum(book => book.Quantity);
    }

    /// <summary>The long order: nine books, five on a shelf and four on another, and an address of five lines.</summary>
    internal static OrderLines LongOrder { get; } = new(
        LongOrderNumber,
        "Willow Lane Reading Club",
        "Willow Lane Reading Club\n14 Quill Street\nInkwell Cross\nNorthfold\nNF1 4QL",
        new DateOnly(2026, 3, 12),
        [
            new BookLine("S1", "Atlas of Quiet Harbours", "Mira Tallowby", 2, 12.50m, "cover-01"),
            new BookLine("S1", "Bread and Binding", "Odo Pennywhistle", 1, 8.00m, "cover-02"),
            new BookLine("S1", "Clockwork Orchard", "Ines Verhaal", 3, 15.25m, "cover-03"),
            new BookLine("S1", "Dune Light", "Teo Marchbanks", 1, 9.99m, "cover-04"),
            new BookLine("S1", "Ember Letters", "Lyra Fenwick", 2, 11.00m, "cover-05"),
            new BookLine("S2", "Fathoms", "Corin Aldermoor", 1, 7.75m, "cover-06"),
            new BookLine("S2", "Gardens of Salt", "Mira Tallowby", 4, 13.40m, "cover-07"),
            new BookLine("S2", "Harbour Lamps", "Odo Pennywhistle", 2, 6.60m, "cover-08"),
            new BookLine("S2", "Island of Small Bells", "Ines Verhaal", 1, 1234.50m, "cover-09"),
        ]);

    /// <summary>The short order: three books on a shelf, and an address of three lines.</summary>
    internal static OrderLines ShortOrder { get; } = new(
        ShortOrderNumber,
        "Tern Island Library",
        "Tern Island Library\n2 Gull Walk\nTern Island TI9 2AB",
        new DateOnly(2026, 3, 14),
        [
            new BookLine("S1", "Lanterns of the Lower Town", "Teo Marchbanks", 5, 10.00m, "cover-11"),
            new BookLine("S1", "Salt and Cedar", "Lyra Fenwick", 2, 14.20m, "cover-12"),
            new BookLine("S1", "The Quiet Almanac", "Corin Aldermoor", 1, 21.00m, "cover-13"),
        ]);

    /// <summary>The format that the options of <see cref="Options"/> have: the thousands separator and a pattern of dates, and no number of
    /// decimals.</summary>
    internal static ReportFormat DefaultFormat { get; } = new() { UseGrouping = true, DatePattern = "yyyy-MM-dd" };

    /// <summary>The style of the texts: Noto Sans, 10 pt, and a line as high as the size (so that a box of 25 mm holds seven lines).</summary>
    internal static TextStyle Style(double size = 10) => TemplateSamples.Style(size) with { LineHeight = 1.0 };

    /// <summary>
    /// The template. It is right (the check finds no error). The groups are <c>order</c>, <c>list</c> and <c>shelf</c>, and the books of a shelf are
    /// in order of their titles.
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
            PageHeaderSection(),
            FormSection(),
            ListHeaderSection(),
            TemplateSamples.Section(
                ReportSectionKind.GroupHeader,
                3,
                8,
                new StaticTextElement { Text = "Shelf", Width = Length.Mm(20), Height = Length.Mm(6), Style = Style() },
                new ColumnElement { Column = "shelf", X = Length.Mm(20), Width = Length.Mm(40), Height = Length.Mm(6), Style = Style() }),
            BookSection(),
            ListFooterSection(),
            PageFooterSection(),
        ],
    };

    private static ReportSection PageHeaderSection() => TemplateSamples.Section(
        ReportSectionKind.PageHeader,
        0,
        10,
        new StaticTextElement { Text = "Harbourside Books", Width = Length.Mm(100), Height = Length.Mm(6), Style = Style(9) },
        Field("order", 100, 0, 90) with { Style = Style(9), Align = TextAlign.Right });

    private static StaticTextElement Label(string text, double xMm, double yMm, double widthMm, double heightMm = 6) => new()
    {
        Text = text,
        X = Length.Mm(xMm),
        Y = Length.Mm(yMm),
        Width = Length.Mm(widthMm),
        Height = Length.Mm(heightMm),
        Style = Style(),
    };

    private static ColumnElement Field(string column, double xMm, double yMm, double widthMm, double heightMm = 6) => new()
    {
        Column = column,
        X = Length.Mm(xMm),
        Y = Length.Mm(yMm),
        Width = Length.Mm(widthMm),
        Height = Length.Mm(heightMm),
        Style = Style(),
    };

    private static ReportSection FormSection() => TemplateSamples.Section(
        ReportSectionKind.GroupHeader,
        1,
        257,
        new StaticTextElement { Text = "Order form", Width = Length.Mm(100), Height = Length.Mm(10), Style = Style(18) with { Weight = 700 } },
        new ImageElement { Key = "logo", X = Length.Mm(140), Width = Length.Mm(50), Height = Length.Mm(20), Align = ImageAlign.TopRight },
        new ColumnElement { Column = "order", Y = Length.Mm(12), Width = Length.Mm(100), Height = Length.Mm(6), Style = Style() },
        new RectangleElement
        {
            Y = Length.Mm(30),
            Width = Length.Mm(190),
            Height = Length.Mm(70),
            Stroke = Color.FromHex("#555555"),
            StrokeWidth = Length.Pt(0.75),
        },
        Label("Customer", 5, 33, 40),
        Field("customer", 45, 33, 140),
        Label("Placed on", 5, 41, 40),
        new ColumnElement { Column = "placed", X = Length.Mm(45), Y = Length.Mm(41), Width = Length.Mm(60), Height = Length.Mm(6), Style = Style() },
        Label("Ship to", 5, 49, 40),
        new ColumnElement
        {
            Column = "address",
            X = Length.Mm(45),
            Y = Length.Mm(49),
            Width = Length.Mm(100),
            Height = Length.Mm(AddressBoxMm),
            Style = Style(),
            CanGrow = true,
        },
        new StaticTextElement { Text = "Titles", X = Length.Mm(5), Y = Length.Mm(80), Width = Length.Mm(40), Height = Length.Mm(6), Style = Style() },
        new AggregateElement
        {
            Function = AggregateFunction.Count,
            X = Length.Mm(45),
            Y = Length.Mm(80),
            Width = Length.Mm(30),
            Height = Length.Mm(6),
            Style = Style(),
        },
        Label("Copies", 90, 80, 30),
        new AggregateElement
        {
            Function = AggregateFunction.Sum,
            Column = "quantity",
            X = Length.Mm(120),
            Y = Length.Mm(80),
            Width = Length.Mm(30),
            Height = Length.Mm(6),
            Style = Style(),
        },
        new StaticTextElement { Text = "Total", X = Length.Mm(5), Y = Length.Mm(88), Width = Length.Mm(40), Height = Length.Mm(6), Style = Style() },
        new AggregateElement
        {
            Function = AggregateFunction.Sum,
            Column = "amount",
            Format = new ReportFormat { Decimals = 2 },
            X = Length.Mm(45),
            Y = Length.Mm(88),
            Width = Length.Mm(40),
            Height = Length.Mm(6),
            Style = Style(),
            Background = Color.FromHex("#E6E6E6"),
        },
        new LineElement { Y = Length.Mm(105), Length = Length.Mm(190), Thickness = Length.Pt(0.5), Color = Color.FromHex("#B03A2E") });

    private static ReportSection ListHeaderSection() => new()
    {
        Kind = ReportSectionKind.GroupHeader,
        GroupLevel = 2,
        Height = Length.Mm(14),
        StartOnNewPage = true,
        RepeatOnEveryPage = true,
        Elements =
        [
            new StaticTextElement
            {
                Text = "Books on the order",
                Width = Length.Mm(110),
                Height = Length.Mm(7),
                Style = Style(11),
                Background = Color.FromHex("#E6E6E6"),
            },
            Label("Titles", 110, 0, 40, 7) with { Style = Style(11), Align = TextAlign.Right },
            new AggregateElement
            {
                Function = AggregateFunction.Count,
                X = Length.Mm(150),
                Width = Length.Mm(40),
                Height = Length.Mm(7),
                Style = Style(11),
                Align = TextAlign.Right,
            },
            new LineElement { Y = Length.Mm(12), Length = Length.Mm(190), Thickness = Length.Pt(0.5), Color = Color.FromHex("#B03A2E") },
        ],
    };

    private static ReportSection BookSection() => TemplateSamples.Section(
        ReportSectionKind.Detail,
        0,
        32,
        new ImageElement { Column = "cover", Y = Length.Mm(1), Width = Length.Mm(20), Height = Length.Mm(30), Align = ImageAlign.Left },
        new ColumnElement { Column = "title", X = Length.Mm(24), Y = Length.Mm(2), Width = Length.Mm(92), Height = Length.Mm(6), Style = Style(11) },
        new ColumnElement { Column = "author", X = Length.Mm(24), Y = Length.Mm(10), Width = Length.Mm(92), Height = Length.Mm(6), Style = Style() },
        new ColumnElement
        {
            Column = "quantity",
            X = Length.Mm(120),
            Y = Length.Mm(2),
            Width = Length.Mm(16),
            Height = Length.Mm(6),
            Style = Style(),
            Align = TextAlign.Right,
        },
        new ColumnElement
        {
            Column = "price",
            Format = new ReportFormat { Decimals = 2 },
            X = Length.Mm(138),
            Y = Length.Mm(2),
            Width = Length.Mm(24),
            Height = Length.Mm(6),
            Style = Style(),
            Align = TextAlign.Right,
        },
        new ColumnElement
        {
            Column = "amount",
            Format = new ReportFormat { Decimals = 2 },
            X = Length.Mm(164),
            Y = Length.Mm(2),
            Width = Length.Mm(26),
            Height = Length.Mm(6),
            Style = Style(),
            Align = TextAlign.Right,
        },
        new LineElement { Y = Length.Mm(31), Length = Length.Mm(190), Thickness = Length.Pt(0.25), Color = Color.FromHex("#A0A0A0") });

    private static ReportSection ListFooterSection() => TemplateSamples.Section(
        ReportSectionKind.GroupFooter,
        2,
        20,
        new ParameterElement { Name = "packedBy", Width = Length.Mm(100), Height = Length.Mm(6), Style = Style() },
        new StaticTextElement
        {
            Text = "Handle with care.\nKeep dry.",
            Y = Length.Mm(8),
            Width = Length.Mm(100),
            Height = Length.Mm(10),
            Style = Style(),
            CanGrow = true,
        },
        new AggregateElement
        {
            Function = AggregateFunction.Sum,
            Column = "amount",
            Format = new ReportFormat { Decimals = 2 },
            X = Length.Mm(120),
            Width = Length.Mm(70),
            Height = Length.Mm(6),
            Style = Style(),
            Align = TextAlign.Right,
        });

    private static ReportSection PageFooterSection() => TemplateSamples.Section(
        ReportSectionKind.PageFooter,
        0,
        10,
        new ColumnElement { Column = "customer", Width = Length.Mm(100), Height = Length.Mm(6), Style = Style(9) },
        new PageNumberElement
        {
            Pattern = "Page {page} of {pages}",
            X = Length.Mm(100),
            Width = Length.Mm(90),
            Height = Length.Mm(6),
            Style = Style(9),
            Align = TextAlign.Right,
        });

    /// <summary>The data of some orders, with the rows mixed up (the last first, then the first, and so on): the report puts them in order.</summary>
    internal static ReportData Data(params OrderLines[] orders)
    {
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var order in orders)
        {
            foreach (var book in order.Books)
            {
                rows.Add(
                [
                    order.Number,
                    "books",
                    book.Shelf,
                    book.Title,
                    book.Author,
                    book.Quantity,
                    book.Price,
                    book.Amount,
                    book.Cover,
                    order.Customer,
                    order.Address,
                    order.Placed,
                ]);
            }
        }

        var mixed = new List<IReadOnlyList<object?>>();
        for (int low = 0, high = rows.Count - 1; low <= high; low++, high--)
        {
            mixed.Add(rows[high]);
            if (low != high)
            {
                mixed.Add(rows[low]);
            }
        }

        return new ReportData(Columns, mixed);
    }

    /// <summary>The data of the long order alone.</summary>
    internal static ReportData Long() => Data(LongOrder);

    /// <summary>The data of the short order alone.</summary>
    internal static ReportData Short() => Data(ShortOrder);

    /// <summary>The data of the two orders in one file: the long one comes first in the report (its number is the lower), and then the short
    /// one.</summary>
    internal static ReportData Both() => Data(ShortOrder, LongOrder);

    /// <summary>The images of the report: a logo and a cover for each key of <c>cover-</c> and a number. Each is made once, so that a key gives one
    /// object.</summary>
    internal sealed class ImageSet
    {
        private readonly ConcurrentDictionary<string, DocumentImage> _made = new(StringComparer.Ordinal);

        /// <summary>The number of the keys that were asked for, with repeats.</summary>
        internal int Asked => _asked;

        private int _asked;

        /// <summary>Finds the image of a key, or null for a key that has none.</summary>
        internal DocumentImage? Find(string key)
        {
            Interlocked.Increment(ref _asked);
            if (string.Equals(key, "logo", StringComparison.Ordinal))
            {
                return _made.GetOrAdd(key, _ => TestImages.Load(TestImages.Png(40, 16, Logo)));
            }

            if (key.StartsWith("cover-", StringComparison.Ordinal)
                && int.TryParse(key.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return _made.GetOrAdd(key, _ => TestImages.Load(TestImages.Png(20, 30, (x, y) => Cover(number, x, y))));
            }

            return null;
        }

        // The logo: squares of a red, every other one clearer, so that what is drawn behind it can be seen through it.
        private static (byte R, byte G, byte B, byte A) Logo(int x, int y) => (0xB0, 0x3A, 0x2E, (byte)(((x / 4) + (y / 4)) % 2 == 0 ? 255 : 160));

        // Stripes of a colour that the number of the cover gives, so that no two covers are alike.
        private static (byte R, byte G, byte B, byte A) Cover(int number, int x, int y)
        {
            var tone = (byte)(60 + ((number * 37) % 150));
            return y < 5 || y >= 25
                ? ((byte)(tone / 2), (byte)(255 - tone), tone, (byte)255)
                : ((byte)(tone + (x * 3)), (byte)(20 + (y * 4)), (byte)(255 - tone), (byte)255);
        }
    }

    /// <summary>The options of the report: the fonts, the images, the parameter of the note and the default format.</summary>
    internal static ReportOptions Options(
        FontCollection fonts,
        ImageSet? images = null,
        MissingGlyphBehavior missingGlyphs = MissingGlyphBehavior.WarnAndUsePlaceholder)
    {
        images ??= new ImageSet();
        return new ReportOptions
        {
            Fonts = fonts,
            Images = images.Find,
            Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["packedBy"] = "Packed at desk 2" },
            DefaultFormat = DefaultFormat,
            MissingGlyphs = missingGlyphs,
        };
    }
}
