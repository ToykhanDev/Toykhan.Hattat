using SkiaSharp;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// What the reader of the page sees where a rule runs through several sections. The side edges of the rules here are not on whole pixels, and neither
/// are the heights at which the sections meet, so a rule that is drawn in pieces shows it: a row of pixels that is half the end of one piece and half
/// the beginning of the next is paler than the rest, and a row that is covered twice is darker. The rule must have the pixels of one line.
/// </summary>
public sealed partial class ReportDrawingTests
{
    // A section height that is a whole number of units (a multiple of 1/8 pt), so that a page with one tall line and a page with a line in each of
    // three sections have their edges at the same places.
    private const double Rung = 40.125;

    // The colours of the pixels of one column of the page image, from the top of the page to the bottom.
    private static List<SKColor> PixelsOfColumn(SKBitmap bitmap, int column) =>
        Enumerable.Range(0, bitmap.Height).Select(row => bitmap.GetPixel(column, row)).ToList();

    private static SKBitmap Image(ReportResult result, int dpi) =>
        SKBitmap.Decode(result.Document.RenderPage(0, dpi)) ?? throw new InvalidOperationException("The PNG could not be decoded.");

    // How far a place of the page, in points, is into its pixel: 0.5 is the middle of a pixel, and 0 or near 1 is on the edge of one.
    private static double IntoPixel(double points, int dpi)
    {
        var pixels = points * dpi / 72.0;
        return pixels - Math.Floor(pixels);
    }

    // The left margin of the pages of the tests, in points: the left edge of a rule on the page is this and its X.
    private const double MarginPt = 20;

    // X and thickness of a rule, in points from the left margin. At 96 and at 150 dpi the left edge, the right edge and the two places where the
    // sections meet are each between a tenth and nine tenths into a pixel.
    public static TheoryData<int, double, double> RuleGeometries => new()
    {
        { 150, 12.37, 0.8 },
        { 96, 12.37, 0.8 },
        { 150, 12.37, 1.1 },
        { 96, 12.37, 1.1 },
        { 150, 14.62, 0.75 },
        { 96, 14.62, 0.75 },
        { 150, 10.3, 2.2 },
        { 96, 10.3, 2.2 },
    };

    [Theory]
    [MemberData(nameof(RuleGeometries))]
    public void A_rule_of_three_sections_has_the_same_pixels_in_every_row_along_it_and_the_pixels_of_one_line(int dpi, double x, double thickness)
    {
        using var fonts = TestFonts.Collection();

        // The page has to be a hard case: the side edges of the rule and the places where the sections meet are in the middle of pixels.
        Assert.InRange(IntoPixel(MarginPt + x, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + x + thickness, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + Rung, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + (2 * Rung), dpi), 0.1, 0.9);

        var table = Render(fonts, Template(Section(ReportSectionKind.Detail, Rung, Rule(Rung, x, thickness, Black))), Rows(3));
        var single = Render(fonts, Template(Section(ReportSectionKind.Detail, 3 * Rung, Rule(3 * Rung, x, thickness, Black))), Rows(1));
        using var shown = Image(table, dpi);
        using var reference = Image(single, dpi);

        // The first row of pixels that the rule covers all of, and the last: the rows at the two ends are covered in part by the ends of the rule.
        var first = (int)Math.Ceiling(MarginPt * dpi / 72.0);
        var last = (int)Math.Floor((MarginPt + (3 * Rung)) * dpi / 72.0) - 1;
        var columns = new[] { x, x + (thickness / 2), x + thickness }
            .Select(edge => (int)Math.Floor((MarginPt + edge) * dpi / 72.0))
            .Distinct()
            .ToList();
        foreach (var column in columns)
        {
            var along = PixelsOfColumn(shown, column).Skip(first).Take(last - first + 1).ToList();
            Assert.Single(along.Distinct());
            Assert.Equal(PixelsOfColumn(reference, column), PixelsOfColumn(shown, column));
        }
    }

    [Theory]
    [InlineData(150)]
    [InlineData(96)]
    public void A_page_where_black_lines_cross_a_rule_of_three_sections_is_the_page_where_the_rule_is_one_line_drawn_before_them(int dpi)
    {
        using var fonts = TestFonts.Collection();
        const double x = 12.37;
        const double thickness = 4.75;
        Assert.InRange(IntoPixel(MarginPt + x, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + Rung, dpi), 0.1, 0.9);

        // Each row has a grey line down its whole height and a black line of 1 pt across the foot of it, over the grey one. The page that it is
        // compared with has the grey line once, and the black lines after it.
        var table = Render(fonts, Template(
            Section(ReportSectionKind.Detail, Rung, Rule(Rung, x, thickness, PaleGrey), Bar(Rung - 1, 1, x: 0, length: 100))), Rows(3));
        var single = Render(fonts, Template(Section(
            ReportSectionKind.Detail,
            3 * Rung,
            Rule(3 * Rung, x, thickness, PaleGrey),
            Bar(Rung - 1, 1, x: 0, length: 100),
            Bar((2 * Rung) - 1, 1, x: 0, length: 100),
            Bar((3 * Rung) - 1, 1, x: 0, length: 100))), Rows(1));

        using var shown = Image(table, dpi);
        using var reference = Image(single, dpi);

        Assert.Equal(reference.Bytes, shown.Bytes);
    }

    // ---- a black line in two parts, or a border, that ends at the edge of a rule ------------------------------------------------------------

    // The rule of these tables is this far from the left margin, in points, and the rows are 300 pt wide: the edges of the rule are in the middle of
    // pixels at 96 and at 150 dpi, so the pixel that a black part ends in is the pixel that the rule begins in (or the other way round).
    private const double EdgeX = 72.37;
    private const double EdgeWidth = 300;

    // A page of these tables is only as large as what is on it. Across: the margins of 20 pt and the 300 pt of a row. Down: the top margin, which
    // is a TallRow (see Tall), eight rows of a TallRow each and the bottom margin of 20 pt. The places on the page are the
    // same from its left and its top, where its pixels begin, as on a larger one, and there is a quarter as much to draw and to compare.
    private static readonly PageSize EdgePage = new(Length.Pt(20 + EdgeWidth + 20), Length.Pt(TallRow + (8 * TallRow) + 20));

    // The layouts of a row: the grey rule and the two black parts of the line along its foot (halves), or the two cells that have a border (cells),
    // with the rule first or between them, and a number that ends at the rule before all of it. A part ends where the rule begins, and the other
    // begins where it ends.
    public static TheoryData<string, double, int> EdgeLayouts
    {
        get
        {
            var data = new TheoryData<string, double, int>();
            string[] layouts =
            [
                "halves, rule first",
                "halves, rule between",
                "number and halves, rule first",
                "cells, rule first",
                "cells, rule between",
            ];
            foreach (var layout in layouts)
            {
                foreach (var thickness in new[] { 0.5, 0.75, 1.5 })
                {
                    data.Add(layout, thickness, 96);
                    data.Add(layout, thickness, 150);
                }
            }

            return data;
        }
    }

    // What a row has when its top is at the given place in its section: in the order of the template of the layout.
    private static List<ReportElement> EdgeRow(string layout, double thickness, double top, ReportElement? number, double gap = 0)
    {
        var right = EdgeX + thickness;
        var rule = Rule(TallRow, EdgeX, thickness, Grey, y: top);
        var cells = layout.StartsWith("cells", StringComparison.Ordinal);
        ReportElement before = cells
            ? Frame(0, top, EdgeX - gap, TallRow, Black, thickness)
            : Bar(top + TallRow - thickness, thickness, 0, EdgeX - gap);
        ReportElement after = cells
            ? Frame(right + gap, top, EdgeWidth - right - gap, TallRow, Black, thickness)
            : Bar(top + TallRow - thickness, thickness, right + gap, EdgeWidth - right - gap);
        List<ReportElement> row = layout.EndsWith("between", StringComparison.Ordinal) ? [before, rule, after] : [rule, before, after];
        if (number is not null)
        {
            row.Insert(0, number);
        }

        return row;
    }

    // A table of rows whose cells end at the edges of the rule must look as a page in which every row is drawn by itself, in the order of its
    // template (the rule of that page is one level short of opaque, so it does not join with the rule of the next row and is not moved after
    // anything): where the rule is first, every black part is over it. A rule that is drawn after the black parts has a grey edge where they
    // end, in every row.
    [Theory]
    [MemberData(nameof(EdgeLayouts))]
    public void A_black_part_or_a_border_that_ends_at_the_edge_of_a_rule_is_not_cut_by_it_in_any_row(string layout, double thickness, int dpi) =>
        AssertEdgeLayout(layout, thickness, dpi, 0);

    // The layouts again where the parts stop short of the rule by a hair, and by up to half a point: a design in millimetres on a grid of a tenth of
    // one comes to a few hundredths of a point short, and the page shows no gap that small. Parts that are within a point of the rule are as much
    // across it as parts that touch it, and the rule is under them in every row.
    public static TheoryData<string, double, int, double> GapLayouts
    {
        get
        {
            var data = new TheoryData<string, double, int, double>();
            // The black halves (VHH and HVH) at every gap, and the bordered cells at a gap that is a few steps and one that is a fifth of a point.
            foreach (var layout in new[] { "halves, rule first", "halves, rule between", "cells, rule first", "cells, rule between" })
            {
                foreach (var thickness in new[] { 0.5, 0.75, 1.5 })
                {
                    foreach (var dpi in new[] { 96, 150 })
                    {
                        foreach (var gap in new[] { 0.0005, 0.003, 0.01, 0.02, 0.2, 0.5 })
                        {
                            if (layout.StartsWith("halves", StringComparison.Ordinal) || gap is 0.003 or 0.2)
                            {
                                data.Add(layout, thickness, dpi, gap);
                            }
                        }
                    }
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(GapLayouts))]
    public void A_black_part_or_a_border_that_stops_short_of_the_edge_of_a_rule_by_less_than_a_point_does_not_cut_it_in_any_row_either(
        string layout,
        double thickness,
        int dpi,
        double gap) => AssertEdgeLayout(layout, thickness, dpi, gap);

    private static void AssertEdgeLayout(string layout, double thickness, int dpi, double gap)
    {
        using var fonts = TestFonts.Collection();
        var numbers = layout.StartsWith("number", StringComparison.Ordinal);
        var data = numbers ? new ReportData(["title"], Numbers.Select(n => (IReadOnlyList<object?>)[n]).ToList()) : Rows(8);
        var column = Cell("title", x: 0, y: 8, width: EdgeX) with { Align = TextAlign.Right };
        var row = EdgeRow(layout, thickness, 0, numbers ? column : null, gap);
        var table = Render(fonts, Tall(Section(ReportSectionKind.Detail, TallRow, [.. row])) with { PageSize = EdgePage }, data);

        var elements = new List<ReportElement>();
        for (var index = 0; index < 8; index++)
        {
            var number = Label(Numbers[index], x: 0, y: (index * TallRow) + 8, width: EdgeX) with { Align = TextAlign.Right };
            elements.AddRange(EdgeRow(layout, thickness, index * TallRow, numbers ? number : null, gap));
        }

        var whole = Section(ReportSectionKind.Detail, 8 * TallRow, [.. elements.Select(Unjoined)]);
        var single = Render(fonts, Tall(whole) with { PageSize = EdgePage }, Rows(1));

        // All of the rows are on the page that is looked at.
        Assert.Single(table.Document.Pages);
        Assert.Single(single.Document.Pages);
        using var shown = PageImage(table, 0, dpi);
        using var reference = PageImage(single, 0, dpi);

        AssertSamePage(reference, shown);
    }

    // The height of a row of a table, in points: 6.3 mm, so that the rows do not begin on whole pixels.
    private const double Row = 17.86;

    private static Color Pale => Color.FromHex("#E8E8E8");

    // The pixels of the page along one row of the image, at the given columns: what the rule and the cells beside it look like in that row.
    private static List<SKColor> PixelsOfRow(SKBitmap bitmap, int row, IEnumerable<int> columns) =>
        columns.Select(column => bitmap.GetPixel(column, row)).ToList();

    // The columns of pixels that the rule, and the cell on each side of it, reach into.
    private static List<int> ColumnsAround(double x, double thickness, int dpi) =>
        Enumerable.Range((int)Math.Floor((MarginPt + x) * dpi / 72.0) - 1, (int)Math.Ceiling(thickness * dpi / 72.0) + 3).ToList();

    // Rows of cells that are filled up to the edges of the rule (or to a distance of 0.2 pt from them), with the rule after the cells in the
    // template. The rule may also be in the page header, over no cells.
    private static ReportTemplate TableOfFilledCells(double x, double thickness, double gap, bool left, bool header)
    {
        var rule = Rule(Row, x, thickness, Black, stretch: true);
        var cells = new List<ReportElement>();
        if (left)
        {
            cells.Add(Box(Pale, 0, 0, x - gap, Row));
        }

        cells.Add(Box(Pale, x + thickness + gap, 0, 60, Row));
        cells.Add(rule);
        var detail = Section(ReportSectionKind.Detail, Row, [.. cells]);
        return header ? Template(Section(ReportSectionKind.PageHeader, Row, rule), detail) : Template(detail);
    }

    // The cells beside the rule: (filled on the left too, distance from the rule, the rule is in the page header as well).
    public static TheoryData<int, double, double, bool, double, bool> RulesBetweenCells
    {
        get
        {
            var data = new TheoryData<int, double, double, bool, double, bool>();
            foreach (var (dpi, x, thickness) in RuleGeometries.Select(row => ((int)row[0], (double)row[1], (double)row[2])))
            {
                (bool, double, bool)[] designs = [(true, 0.0, false), (true, 0.0, true), (false, 0.0, false), (false, 0.0, true), (true, 0.2, false)];
                foreach (var (left, gap, header) in designs)
                {
                    data.Add(dpi, x, thickness, left, gap, header);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(RulesBetweenCells))]
    public void A_rule_between_cells_that_are_filled_up_to_its_edges_looks_the_same_in_every_row_of_the_table(
        int dpi,
        double x,
        double thickness,
        bool left,
        double gap,
        bool header)
    {
        using var fonts = TestFonts.Collection();
        const int rows = 8;
        // A page that is only as large as the margins, the cells beside the rule and the rows with the page header over them.
        var page = new PageSize(Length.Pt(MarginPt + x + thickness + gap + 60 + MarginPt), Length.Pt(MarginPt + ((rows + 1) * Row) + MarginPt));
        var result = Render(fonts, TableOfFilledCells(x, thickness, gap, left, header) with { PageSize = page }, Rows(rows));
        Assert.Single(result.Document.Pages);
        using var shown = Image(result, dpi);
        var columns = ColumnsAround(x, thickness, dpi);
        var first = header ? 1 : 0;

        // The middle of each row of the table, as far from the places where rows meet as can be.
        List<SKColor> Middle(SKBitmap bitmap, int row) =>
            PixelsOfRow(bitmap, (int)Math.Floor((MarginPt + ((row + 0.5) * Row)) * dpi / 72.0), columns);

        // The first row of a table is not a safe measure of the others: when the rule is gone from all of the rows, they are all the same. The
        // measure is the first row of the same table without the page header, which has only the rule of its own row and the cells beside it.
        using var alone = Image(Render(fonts, TableOfFilledCells(x, thickness, gap, left, header: false) with { PageSize = page }, Rows(rows)), dpi);
        var expected = Middle(alone, 0);

        // The rule is there at all: some pixel of the row is the colour of the rule, not that of the cells.
        Assert.Contains(expected, pixel => pixel.Red < 0x60);

        for (var row = first; row < first + rows; row++)
        {
            Assert.True(
                Middle(shown, row).SequenceEqual(expected),
                $"row {row - first}: {string.Join(' ', Middle(shown, row))} and the table without the page header has {string.Join(' ', expected)}");
        }
    }

    // A row of 36 pt, and a top margin of 36 pt: at 96 and at 150 dpi they are whole pixels, so that the rows of a table are equal blocks of pixels.
    private const double TallRow = 36;

    private static List<SKColor> BlockOfRows(SKBitmap bitmap, int top, int height, int width) =>
        Enumerable.Range(top, height).SelectMany(row => Enumerable.Range(0, width).Select(column => bitmap.GetPixel(column, row))).ToList();

    // Rows with the same text over the rule (before the rule in the template, or after it), and the rule, which is not on a pixel and is not black.
    // The page may have the rule in its header too. Each row must look as the first one does: the letters that cross the rule are over it in all of
    // the rows, or under it in all of them.
    [Theory]
    [InlineData(150, true, false)]
    [InlineData(96, true, false)]
    [InlineData(150, true, true)]
    [InlineData(96, true, true)]
    [InlineData(150, false, false)]
    [InlineData(96, false, false)]
    [InlineData(150, false, true)]
    [InlineData(96, false, true)]
    public void A_text_that_crosses_a_rule_is_over_it_in_every_row_or_under_it_in_every_row_as_in_the_first_row(int dpi, bool before, bool header)
    {
        using var fonts = TestFonts.Collection();
        var rule = Rule(TallRow, 12.37, 0.75, Grey, stretch: true);
        var text = Label("Books and shelves", 0, 6, 120, 24);
        var detail = Section(ReportSectionKind.Detail, TallRow, before ? [text, rule] : [rule, text]);
        var template = (header ? Template(Section(ReportSectionKind.PageHeader, TallRow, rule), detail) : Template(detail)) with
        {
            MarginTop = Length.Pt(TallRow),
        };

        var result = Render(fonts, template, Rows(8));
        using var shown = Image(result, dpi);
        var height = (int)(TallRow * dpi / 72.0);
        var top = height;
        var width = (int)((MarginPt + 130) * dpi / 72.0);
        var firstRow = header ? 1 : 0;

        // The first row of a table is not a safe measure of the others when the rule is in the page header: if all of the rows have the letters on
        // the wrong side of it, they are all the same. The measure is the first row of the same table without the page header, in which the rule
        // has no other place to be than the rows, and the letters are over it or under it as the template says.
        var alone = Render(fonts, Template(detail) with { MarginTop = Length.Pt(TallRow) }, Rows(8));
        using var reference = Image(alone, dpi);
        var first = BlockOfRows(reference, top, height, width);

        for (var row = firstRow; row < firstRow + 8; row++)
        {
            var block = BlockOfRows(shown, top + (row * height), height, width);
            var different = Enumerable.Range(0, block.Count).Count(i => !block[i].Equals(first[i]));
            Assert.True(different == 0, $"row {row - firstRow} differs from the first row of the table without a page header in {different} pixels");
        }
    }

    // The rules that a table of filled cells is tried with: wide enough to have pixels that they cover all of, with their side edges and the places
    // where the rows meet in the middle of pixels.
    public static TheoryData<int, double, double> WideRuleGeometries => new()
    {
        { 150, 10.3, 2.2 },
        { 96, 10.3, 2.2 },
        { 150, 12.37, 4.75 },
        { 96, 12.37, 4.75 },
        { 150, 10.9, 3.3 },
        { 96, 10.9, 3.3 },
    };

    // A table of filled cells with the rule between them, as a table has it: the cell on the left, the rule, and the cell on the right. The cells
    // are boxes, or texts with a background.
    private static ReportTemplate TableWithRuleBetween(double x, double thickness, bool texts)
    {
        ReportElement left = texts
            ? Label("A", 0, 0, x, Rung) with { Background = Pale }
            : Box(Pale, 0, 0, x, Rung);
        ReportElement right = texts
            ? Label("B", x + thickness, 0, 60, Rung) with { Background = Pale }
            : Box(Pale, x + thickness, 0, 60, Rung);
        return Template(Section(ReportSectionKind.Detail, Rung, left, Rule(Rung, x, thickness, Black), right));
    }

    [Theory]
    [MemberData(nameof(WideRuleGeometries))]
    public void A_rule_between_filled_cells_has_no_pale_row_where_the_rows_meet(int dpi, double x, double thickness)
    {
        using var fonts = TestFonts.Collection();
        const int rows = 4;
        Assert.InRange(IntoPixel(MarginPt + x, dpi), 0.1, 0.9);
        Assert.InRange(IntoPixel(MarginPt + x + thickness, dpi), 0.1, 0.9);
        foreach (var junction in Enumerable.Range(1, rows - 1))
        {
            Assert.InRange(IntoPixel(MarginPt + (junction * Rung), dpi), 0.1, 0.9);
        }

        // The pixels that the rule covers all of, from side to side, and the pixel rows that it covers all of, from the first row to the last.
        var columns = Enumerable
            .Range((int)Math.Ceiling((MarginPt + x) * dpi / 72.0), 12)
            .Where(column => (column + 1) * 72.0 / dpi <= MarginPt + x + thickness)
            .ToList();
        Assert.NotEmpty(columns);
        var first = (int)Math.Ceiling(MarginPt * dpi / 72.0);
        var last = (int)Math.Floor((MarginPt + (rows * Rung)) * dpi / 72.0) - 1;

        foreach (var texts in new[] { false, true })
        {
            using var shown = Image(Render(fonts, TableWithRuleBetween(x, thickness, texts), Rows(rows)), dpi);
            foreach (var column in columns)
            {
                var along = PixelsOfColumn(shown, column).Skip(first).Take(last - first + 1).ToList();
                Assert.True(along.Distinct().Count() == 1, $"column {column} (cells are texts: {texts}) is not one colour along the table");
                Assert.True(along[0].Red < 0x10, $"column {column} (cells are texts: {texts}) is not the colour of the rule");
            }
        }
    }

    [Theory]
    [MemberData(nameof(WideRuleGeometries))]
    public void A_rule_between_filled_cells_and_the_cells_look_in_every_row_as_they_do_in_the_first(int dpi, double x, double thickness)
    {
        using var fonts = TestFonts.Collection();
        var rule = Enumerable.Range((int)Math.Floor((MarginPt + x) * dpi / 72.0) - 1, (int)Math.Ceiling(thickness * dpi / 72.0) + 3).ToList();

        foreach (var texts in new[] { false, true })
        {
            using var shown = Image(Render(fonts, TableWithRuleBetween(x, thickness, texts), Rows(4)), dpi);

            // The middle of each row, as far from where rows meet as can be. Where the rule and a cell share a pixel, the colour of it is that of
            // the one that is drawn last, which must be the same in every row.
            int Middle(int row) => (int)Math.Floor((MarginPt + ((row + 0.5) * Rung)) * dpi / 72.0);
            var expected = PixelsOfRow(shown, Middle(0), rule);
            for (var row = 1; row < 4; row++)
            {
                Assert.True(PixelsOfRow(shown, Middle(row), rule).SequenceEqual(expected), $"row {row} (cells are texts: {texts}) differs");
            }
        }
    }

    // A text over a rule that is over a background: in every row the rule is over the background and under the letters (the letters are over the
    // rule, which is itself over the cells of its row), so each row must look as the one row of a table that has only one.
    [Theory]
    [InlineData(150)]
    [InlineData(96)]
    public void A_text_that_crosses_a_rule_that_is_over_a_background_is_the_same_in_every_row_as_in_a_table_of_one_row(int dpi)
    {
        using var fonts = TestFonts.Collection();
        var background = Box(Pale, 0, 0, 130, TallRow);
        var rule = Rule(TallRow, 12.37, 0.75, Grey, stretch: true);
        var text = Label("Books and shelves", 0, 6, 120, 24);
        var template = Template(Section(ReportSectionKind.Detail, TallRow, background, rule, text)) with { MarginTop = Length.Pt(TallRow) };

        using var shown = Image(Render(fonts, template, Rows(8)), dpi);
        using var alone = Image(Render(fonts, template, Rows(1)), dpi);
        var height = (int)(TallRow * dpi / 72.0);
        var width = (int)((MarginPt + 130) * dpi / 72.0);
        var one = BlockOfRows(alone, height, height, width);

        for (var row = 0; row < 8; row++)
        {
            var block = BlockOfRows(shown, height + (row * height), height, width);
            var different = Enumerable.Range(0, block.Count).Count(i => !block[i].Equals(one[i]));
            Assert.True(different == 0, $"row {row} differs from the row of a table of one row in {different} pixels");
        }
    }
}
