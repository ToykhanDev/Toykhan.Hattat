using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.PaginatorRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// The division of a flow into pages: where a page ends, which sections are kept together, which headers are printed again, and what
/// is told when a section does not fit. The sections of these tests have heights that are written down in cells (<see cref="PaginatorRig.Cell"/>), so
/// that each page of a test is worked out by hand: a page of the examples is 10 cells high unless the test says another height.
/// </summary>
public sealed class PaginatorTests
{
    private const long Fit = ReportUnits.FitTolerance;

    private static long U(double mm) => ReportUnits.Of(Length.Mm(mm));

    // ---- the acceptance layout and the list ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_acceptance_layout_has_five_pages()
    {
        var template = AcceptanceSample.Template();
        var flow = AcceptanceSample.Flow(template);

        var run = Divide(flow, template, Acceptance.Height, Acceptance.Content, Acceptance.Band, Acceptance.Band);

        // The form of A; the list header, the shelf and three rows (the next shelf does not fit with its first row); the list header again, two
        // shelves and the note; the form of B (it does not fit under the note); the list of B.
        OrdinalAssert.Equal(["GH1", "GH2 GH3 D x3", "GH2* GH3 D x2 GH3 D GF2", "GH1", "GH2 GH3 D x2 GF2"], run.Lines);
        OrdinalAssert.Equal(["0", "1 2 3 4 5", "1* 6 7 8 9 10 11", "12", "13 14 15 16 17"], Acceptance.Places(run));
        Assert.Equal(AcceptanceSample.PageStarts, run.Starts);
        Assert.Empty(run.Warnings);
        Assert.All(run.Pages, page => Assert.Null(page.ReportHeader));
        Assert.All(run.Pages, page => Assert.Equal(0, page.PageHeaderTop));
        Assert.Equal([0, 0, 3, 6, 6], run.Pages.Select(page => page.HeaderRow));
        Assert.Equal([0, 2, 5, 6, 7], run.Pages.Select(page => page.FooterRow));
    }

    [Fact]
    public void The_sections_of_a_page_stand_one_under_the_other_below_the_page_header()
    {
        var template = AcceptanceSample.Template();
        var run = Divide(AcceptanceSample.Flow(template), template, Acceptance.Height, Acceptance.Content, Acceptance.Band, Acceptance.Band);

        foreach (var page in run.Pages)
        {
            var top = Acceptance.Band;
            foreach (var placed in page.Body)
            {
                Assert.Equal(top, placed.Top);
                top += placed.Layout.Height;
            }

            Assert.True(ReportUnits.Fits(top, Acceptance.Content - Acceptance.Band), "the body stays above the page footer");
        }

        // The header that is printed again is the block of the header and the layout that it had.
        var first = run.Pages[1].Body[0];
        var again = run.Pages[2].Body[0];
        Assert.False(first.Repeated);
        Assert.True(again.Repeated);
        Assert.Same(first.Block, again.Block);
        Assert.Same(first.Layout, again.Layout);
    }

    [Fact]
    public void The_list_has_one_and_two_pages()
    {
        // A4 with margins of 5 mm: a content area of 287 mm and no page header. A form that is a page high (287 mm), a list header that starts a page
        // and is printed again (10.1 mm), a header of the shelf (7.6 mm), a row of 17 mm and the footer of the order (39 mm): 5 rows are a page of
        // list, 20 rows are two (15 rows, and 5 with the footer).
        var rig = new PaginatorRig(
            3,
            Header(1, U(287)),
            Header(2, U(10.1), start: true, repeat: true),
            Header(3, U(7.6)),
            Detail(U(17)),
            Footer(1, U(39)));
        var content = ReportUnits.Of(PageSize.A4.Height) - (2 * U(5));
        string[] One = ["GH1", "GH2 GH3 D x5 GF1"];
        string[] Two = ["GH1", "GH2 GH3 D x15", "GH2* D x5 GF1"];
        var cases = new (int[] Documents, string[][] Pages)[]
        {
            ([5], [One[0..2]]),
            ([20], [Two]),
            ([5, 5], [One, One]),
            ([5, 20], [One, Two]),
            ([20, 5], [Two, One]),
            ([20, 20], [Two, Two]),
        };

        foreach (var (documents, pages) in cases)
        {
            var flow = Orders(rig, documents);
            var run = rig.Paginate(flow, content);

            OrdinalAssert.Equal(pages.SelectMany(lines => lines), run.Lines);
            Assert.Empty(run.Warnings);
            Assert.Equal(documents.Sum(rows => rows > 5 ? 3 : 2), run.Pages.Count);
        }
    }

    // One document for each number of rows: a form, a list (one shelf), its rows and its footer.
    private static ReportFlow Orders(PaginatorRig rig, params int[] documents)
    {
        var flow = rig.Flow(documents.Sum());
        var row = 0;
        foreach (var rows in documents)
        {
            flow.Open(1, row, row + rows - 1).Open(2, row, row + rows - 1).Open(3, row, row + rows - 1);
            for (var i = 0; i < rows; i++)
            {
                flow.Detail(row + i);
            }

            flow.Close(3).Close(2).Close(1);
            row += rows;
        }

        return flow.Done();
    }

    // ---- the margins of a fit --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_full_page_section_is_one_page_for_every_paper_and_margin()
    {
        // A section as high as the content area of the page, which a designer works out in millimetres, is a page. The content area is the page
        // less the margins, each turned into units on its own; so the section and the area are not the same number for about half of the pairs (by
        // 1 unit), and if the section is written to 1/64 of a point (1,024 units) they are not by up to 512 more. All are far less than the margin
        // of a fit.
        (string Name, decimal Height)[] papers =
        [
            ("A3", 420m), ("A3 landscape", 297m), ("A4", 297m), ("A4 landscape", 210m),
            ("A5", 210m), ("A5 landscape", 148m), ("Letter", 279.4m), ("Letter landscape", 215.9m),
        ];
        var rig = new PaginatorRig(1, Header(1, 0));
        var flow = rig.Flow(1).Open(1, 0, 0).Detail(0).Close(1).Done();
        Assert.Empty(FlowOf.Problems(flow, rig.Template));
        var pairs = 0;
        var differ = 0;

        foreach (var (name, height) in papers)
        {
            for (var tenths = 50; tenths <= 250; tenths++)
            {
                var margin = tenths / 10m;
                var content = U((double)height) - (2 * U((double)margin));
                var designed = U((double)(height - (2 * margin)));
                differ += designed == content ? 0 : 1;
                foreach (var section in new[] { designed, ((designed + 512) / 1024) * 1024, ((designed + 1023) / 1024) * 1024, content })
                {
                    var run = rig.Paginate(flow, content, height: _ => section, check: false);

                    Assert.True(
                        run.Pages.Count == 1 && run.Warnings.Count == 0,
                        $"{name}, margin {margin} mm: {run.Pages.Count} page(s), {run.Warnings.Count} warning(s)");
                }

                pairs++;
            }
        }

        Assert.Equal(papers.Length * 201, pairs);
        Assert.True(differ > pairs / 4, "the pairs that the test is for are many");
    }

    [Fact]
    public void A_full_page_section_with_unequal_margins_is_one_page_and_one_more_millimetre_is_not()
    {
        var rig = new PaginatorRig(1, Header(1, 0));
        var flow = rig.Flow(1).Open(1, 0, 0).Detail(0).Close(1).Done();

        for (var top = 50; top <= 250; top += 9)
        {
            for (var bottom = 50; bottom <= 250; bottom += 13)
            {
                var content = U(297) - U(top / 10.0) - U(bottom / 10.0);
                var designed = U(297 - (top / 10.0) - (bottom / 10.0));

                Assert.Single(rig.Paginate(flow, content, height: _ => designed, check: false).Pages);
                var taller = rig.Paginate(flow, content, height: _ => designed + U(0.2), check: false);
                OrdinalAssert.Equal(["Sections[0] 1"], Told(taller, ReportWarningKind.SectionTooTall));
            }
        }
    }

    [Fact]
    public void Rows_that_divide_the_body_fill_it()
    {
        // Rows of 3 to 12 mm (0.1 mm steps) that divide the body exactly are as many as the body holds, one page; one more is a second page with that
        // row alone. The body is a page of a paper in either direction less margins in tenths of a millimetre, and the rows are put one under the
        // other by whole units, each turned into units alone, so the rows (up to 136) are a sum of rounded numbers.
        var rig = new PaginatorRig(0, Detail(0));
        var flows = new Dictionary<int, ReportFlow>();
        ReportFlow Of(int rows) => flows.TryGetValue(rows, out var flow) ? flow : flows[rows] = rig.Rows(rows);
        var cases = 0;

        foreach (var page in new[] { 4200, 2970, 2100, 1480, 2794, 2159 })
        {
            for (var top = 50; top <= 250; top += 5)
            {
                for (var bottom = 50; bottom <= 250; bottom += 5)
                {
                    var body = page - top - bottom;
                    var content = U(page / 10.0) - U(top / 10.0) - U(bottom / 10.0);
                    for (var line = 30; line <= 120; line++)
                    {
                        if (body % line != 0)
                        {
                            continue;
                        }

                        var rows = body / line;
                        var one = U(line / 10.0);
                        var fits = rig.Paginate(Of(rows), content, height: _ => one, check: false);
                        var over = rig.Paginate(Of(rows + 1), content, height: _ => one, check: false);
                        cases++;

                        Assert.True(
                            fits.Pages.Count == 1 && fits.Warnings.Count == 0,
                            $"{rows} rows of {line / 10.0} mm in {body / 10.0} mm: {fits.Pages.Count} page(s)");
                        Assert.True(
                            over.Pages.Count == 2 && over.Pages[0].Body.Count == rows && over.Pages[1].Body.Count == 1,
                            $"{rows + 1} rows of {line / 10.0} mm in {body / 10.0} mm: {string.Join(", ", over.Pages.Select(p => p.Body.Count))}");
                    }
                }
            }
        }

        Assert.True(cases > 10_000, "the rows that divide a body are many");
    }

    [Fact]
    public void A_section_may_pass_the_room_that_is_left_by_a_tenth_of_a_millimetre_and_no_more()
    {
        var rig = new PaginatorRig(0, Detail(0));
        var flow = rig.Rows(2);
        var body = Cells(10);

        // The first row leaves 3 cells; the second goes under it if it needs no more than that and the margin of a fit, and on the next page if it
        // needs one unit more.
        var fills = rig.Paginate(flow, body, height: block => ReferenceEquals(block, flow.Body[0]) ? Cells(7) : Cells(3) + Fit);
        var passes = rig.Paginate(flow, body, height: block => ReferenceEquals(block, flow.Body[0]) ? Cells(7) : Cells(3) + Fit + 1);

        OrdinalAssert.Equal(["D x2"], fills.Lines);
        OrdinalAssert.Equal(["D", "D"], passes.Lines);
        Assert.Empty(fills.Warnings);
        Assert.Empty(passes.Warnings);
    }

    // ---- where a page ends ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_header_is_not_left_at_the_end_of_a_page()
    {
        // The second group starts at 8 of 10 cells, where its header (2) would fit and its first row (3) would not.
        var rig = new PaginatorRig(1, Header(1, Cells(2)), Detail(Cells(3)));
        var flow = rig.Flow(4).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Open(1, 2, 3).Detail(2).Detail(3).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 D x2", "GH1 D x2"], run.Lines);
        Assert.Equal([0, 3], run.Starts);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void Headers_that_stand_together_are_kept_with_the_first_section_after_them()
    {
        // Two headers (2 and 2) and a row (3) are a chain of 7: they do not fit in the 4 that are left, and fit a page alone.
        var rig = new PaginatorRig(2, Header(1, Cells(2)), Header(2, Cells(2)), Detail(Cells(3)));
        var flow = rig.Flow(3)
            .Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1)
            .Open(1, 1, 2).Open(2, 1, 2).Detail(1).Detail(2).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        // 7 on the first page; the second chain (7) needs more than 3, so it goes to the next page, and its second row (3) is with it.
        OrdinalAssert.Equal(["GH1 GH2 D", "GH1 GH2 D x2"], run.Lines);
    }

    [Fact]
    public void A_chain_is_cut_by_a_section_that_starts_a_page()
    {
        // The header of the second level starts a page: the header of the first level before it is a chain of its own (and is left at the end of its
        // page, as the page that follows starts a new group).
        var rig = new PaginatorRig(2, Header(1, Cells(3)), Header(2, Cells(2), start: true), Detail(Cells(2)));
        var flow = rig.Flow(3).Open(1, 0, 2).Open(2, 0, 2).Detail(0).Detail(1).Detail(2).Close(2).Close(1).Done();

        OrdinalAssert.Equal(["GH1", "GH2 D x3"], rig.Paginate(flow, Cells(10)).Lines);

        // A row that starts a page cuts the chain of the header before it as well.
        var rows = new PaginatorRig(1, Header(1, Cells(3)), Detail(Cells(2), start: true));
        var rowFlow = rows.Flow(3).Open(1, 0, 2).Detail(0).Detail(1).Detail(2).Close(1).Done();

        OrdinalAssert.Equal(["GH1", "D", "D", "D"], rows.Paginate(rowFlow, Cells(10)).Lines);
    }

    [Fact]
    public void A_section_that_starts_a_page_does_not_leave_an_empty_page_before_it()
    {
        // A page that has nothing in it but the headers that are printed again is empty; the first page of a report that has no header is too.
        var rig = new PaginatorRig(0, Detail(Cells(2), start: true));
        var flow = rig.Rows(3);

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["D", "D", "D"], run.Lines);
        Assert.Equal([0, 1, 2], run.Starts);
    }

    [Fact]
    public void A_chain_too_tall_for_a_page_is_placed_one_by_one()
    {
        // Two headers of 6 and a row of 2: 14 do not fit a page of 10 however they are put, so they are placed one by one, and the second header
        // goes to the next page because the first leaves 4. Nothing is cut and nothing is told.
        var rig = new PaginatorRig(2, Header(1, Cells(6)), Header(2, Cells(6)), Detail(Cells(2)));
        var flow = rig.Flow(2)
            .Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1)
            .Open(1, 1, 1).Open(2, 1, 1).Detail(1).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1", "GH2 D", "GH1", "GH2 D"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_chain_that_fits_a_new_page_is_not_cut()
    {
        // The chain of two headers (2 and 2) and a row (2) is 6: the first is in a page of 10, and 4 is what is left for the second. Its two headers
        // would fit there one by one, and its row would be on the next page alone; the chain fits a page of its own, so it goes there whole.
        var rig = new PaginatorRig(2, Header(1, Cells(2)), Header(2, Cells(2)), Detail(Cells(2)));
        var flow = rig.Flow(2)
            .Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1)
            .Open(1, 1, 1).Open(2, 1, 1).Detail(1).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2 D", "GH1 GH2 D"], run.Lines);
    }

    [Fact]
    public void A_chain_that_fits_only_without_the_repeated_headers_is_placed_one_by_one()
    {
        // The second shelf is a header (4) and a row (4): 8 fits a page of 10, but not under the header of the list that is printed again (3). So it
        // is placed one by one, and the header of the shelf stays at the end of a page: the price of the header of the list on every page.
        var rig = new PaginatorRig(2, Header(1, Cells(3), repeat: true), Header(2, Cells(4)), Detail(Cells(4)));
        var flow = rig.Flow(2).Open(1, 0, 1).Open(2, 0, 0).Detail(0).Close(2).Open(2, 1, 1).Detail(1).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2", "GH1* D", "GH1* GH2", "GH1* D"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_header_that_is_left_out_of_the_new_page_does_not_keep_a_footer_from_it()
    {
        // The second row and the footer of the list are 6 together, in a page of 10. The header of the list (6) and the header of the shelf (1)
        // do not fit with the row (4) on a new page, so the list is left out there, and what is left (1 + 6) fits. The chain is then put on a new
        // page whole: a header that is not printed on its page does not count against it, and the footer is not left alone.
        var rig = new PaginatorRig(2, Header(1, Cells(6), repeat: true), Header(2, Cells(1), repeat: true), Detail(Cells(4)), Footer(1, Cells(2)));
        var flow = rig.Flow(2).Open(1, 0, 1).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2", "GH2* D", "GH2* D GF1"], run.Lines);
        OrdinalAssert.Equal([ReportPaths.Section(0) + " 2"], Told(run, ReportWarningKind.RepeatedHeaderDropped));
    }

    [Fact]
    public void A_header_that_is_left_out_of_the_new_page_does_not_cut_the_chain_that_has_a_header_of_its_own()
    {
        // The second shelf is a header (3) and a row (4). The header of the list (7) and of the group (1) do not fit with the shelf on a new page, so
        // the list is left out there, and the shelf and its row fit with the group (1 + 7). So they go to a new page together, and the header of the
        // shelf is not left at the end of a page without its row.
        var rig = new PaginatorRig(
            3,
            Header(1, Cells(7), repeat: true),
            Header(2, Cells(1), repeat: true),
            Header(3, Cells(3)),
            Detail(Cells(1)));
        var flow = rig.Flow(2)
            .Open(1, 0, 1).Open(2, 0, 1).Open(3, 0, 0).Detail(0).Close(3).Open(3, 1, 1).Detail(1).Close(3).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10), height: block => block.Section.Kind == ReportSectionKind.GroupHeader
            ? Cells(block.Section.GroupLevel switch { 1 => 7, 2 => 1, _ => 3 })
            : block.ValueRow == 1 ? Cells(4) : Cells(1));

        OrdinalAssert.Equal(["GH1 GH2", "GH2* GH3 D", "GH2* GH3 D"], run.Lines);
    }

    [Fact]
    public void A_chain_that_does_not_fit_a_new_page_with_the_repeated_headers_starts_where_the_page_has_room()
    {
        // The second shelf is a header (2) and a row (5): 7 do not fit the 2 that are left, and with the header of the list that is printed again
        // (4) they do not fit a new page either. So the header of the shelf stays where it is, and only the row goes to the next page.
        var rig = new PaginatorRig(2, Header(1, Cells(4), repeat: true), Header(2, Cells(2)), Detail(Cells(5)));
        var flow = rig.Flow(3)
            .Open(1, 0, 2).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10), height: block => block.Section.Kind == ReportSectionKind.GroupHeader
            ? Cells(block.Section.GroupLevel == 1 ? 4 : 2)
            : block.ValueRow == 2 ? Cells(5) : Cells(1));

        OrdinalAssert.Equal(["GH1 GH2 D x2 GH2", "GH1* D"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    // ---- footers ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Footers_take_the_last_row_with_them()
    {
        // The footer (3) does not fit under the last row, so the last row goes with it to the next page, under the header of the list again; the
        // footer is never alone under a header that is printed again.
        var rig = new PaginatorRig(1, Header(1, Cells(1), repeat: true), Detail(Cells(3)), Footer(1, Cells(3)));
        var flow = rig.Flow(3).Open(1, 0, 2).Detail(0).Detail(1).Detail(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 D x2", "GH1* D GF1"], run.Lines);
        Assert.Equal([0, 3], run.Starts);
    }

    [Fact]
    public void Footers_of_every_level_and_the_report_footer_take_the_last_row_with_them()
    {
        var rig = new PaginatorRig(
            2,
            Header(1, Cells(1), repeat: true),
            Header(2, Cells(1), repeat: true),
            Detail(Cells(3)),
            Footer(2, Cells(1)),
            Footer(1, Cells(1)),
            ReportFooter(Cells(1)));
        var flow = rig.Flow(2).Open(1, 0, 1).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Close(1).ReportFooter().Done();

        // The headers and the first row are 5; the last row with its three footers is 6, and 5 are left. They go together to the next page, under the
        // headers that are printed again (2), where all fit.
        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2 D", "GH1* GH2* D GF2 GF1 RF"], run.Lines);
    }

    [Fact]
    public void A_header_is_kept_with_its_footer_when_the_rows_are_not_printed()
    {
        // The rows are not printed, so a header is followed by its footer and the two are a chain; the rows give no footer to a chain when they
        // are not the last of their group.
        var rig = new PaginatorRig(1, Header(1, Cells(3)), Detail(Cells(1), print: false), Footer(1, Cells(3)));
        var flow = rig.Flow(2).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GF1"], run.Lines);
    }

    [Fact]
    public void A_header_and_its_footer_that_do_not_fit_what_is_left_go_to_the_next_page_together()
    {
        // The first group takes 6 of the 10; the header of the second (3) would fit the 4 that are left, but not with its footer (3). The two are
        // a chain, so they go together, and the header is not left alone at the foot of the page.
        var rig = new PaginatorRig(1, Header(1, Cells(3)), Detail(Cells(1), print: false), Footer(1, Cells(3)));
        var flow = rig.Flow(4).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Open(1, 2, 3).Detail(2).Detail(3).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GF1", "GH1 GF1"], run.Lines);
    }

    [Fact]
    public void Footers_too_tall_for_the_row_are_placed_one_by_one()
    {
        // The last row (4) and its footer (7) are 11 and a page is 10 high: the row stays on the page where it fits, and the footer goes to the next,
        // where the header of the list is printed again and fits (2 and 7).
        var rig = new PaginatorRig(1, Header(1, Cells(2), repeat: true), Detail(Cells(4)), Footer(1, Cells(7)));
        var flow = rig.Flow(2).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 D x2", "GH1* GF1"], run.Lines);
        Assert.Empty(run.Warnings);

        // A footer of 9 is a page that has no room for the header of the list: the header is left out, and it is told.
        var tall = new PaginatorRig(1, Header(1, Cells(2), repeat: true), Detail(Cells(4)), Footer(1, Cells(9)));
        var tallFlow = tall.Flow(2).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        var tallRun = tall.Paginate(tallFlow, Cells(10));

        OrdinalAssert.Equal(["GH1 D x2", "GF1"], tallRun.Lines);
        OrdinalAssert.Equal(["Sections[0] 1"], Told(tallRun, ReportWarningKind.RepeatedHeaderDropped));
    }

    // ---- headers that are printed again ----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_repeated_header_that_leaves_no_room_is_dropped_from_the_outside()
    {
        // Two headers of 4 that are printed again and a row of 4 are 12 on a page of 10: the outer header is left out of the page, and told; the
        // inner one stays. It is so on every page, and the warning counts them.
        var rig = new PaginatorRig(2, Header(1, Cells(4), repeat: true), Header(2, Cells(4), repeat: true), Detail(Cells(4)));
        var flow = rig.Flow(2).Open(1, 0, 1).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2", "GH2* D", "GH2* D"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 2"], Told(run, ReportWarningKind.RepeatedHeaderDropped));
        Assert.Empty(Told(run, ReportWarningKind.SectionTooTall));
        Assert.Null(run.Warnings[0].Name);
    }

    [Fact]
    public void Every_repeated_header_that_leaves_no_room_is_dropped_from_the_outside_in()
    {
        // The inner header is 7: with a row of 4 it is 11, and the outer header (4) goes first and the inner one is left out too.
        var rig = new PaginatorRig(2, Header(1, Cells(4), repeat: true), Header(2, Cells(7), repeat: true), Detail(Cells(4)));
        var flow = rig.Flow(1).Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1", "GH2", "D"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 2", "Sections[1] 1"], Told(run, ReportWarningKind.RepeatedHeaderDropped));
    }

    [Fact]
    public void A_header_that_is_not_printed_again_is_not_told_when_it_is_left_out()
    {
        var rig = new PaginatorRig(2, Header(1, Cells(4)), Header(2, Cells(7)), Detail(Cells(4)));
        var flow = rig.Flow(1).Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1", "GH2", "D"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void Headers_repeat_for_the_groups_of_the_next_section_only()
    {
        var rig = new PaginatorRig(2, Header(1, Cells(1), repeat: true), Header(2, Cells(1), repeat: true), Detail(Cells(4)));
        var flow = rig.Flow(6)
            .Open(1, 0, 4).Open(2, 0, 1).Detail(0).Detail(1).Close(2).Open(2, 2, 4).Detail(2).Detail(3).Detail(4).Close(2).Close(1)
            .Open(1, 5, 5).Open(2, 5, 5).Detail(5).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        // Page 2 starts with the header of the second list: the header of the first list is not printed again, the header of the order is. Page 3
        // starts with a row, in the second list: it has the headers of both. Page 4 is a new order: it has none.
        OrdinalAssert.Equal(["GH1 GH2 D x2", "GH1* GH2 D x2", "GH1* GH2* D", "GH1 GH2 D"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_footer_has_the_headers_of_its_own_level_and_the_report_footer_has_none()
    {
        var rig = new PaginatorRig(
            2,
            Header(1, Cells(1), repeat: true),
            Header(2, Cells(1), repeat: true),
            Detail(Cells(4)),
            Footer(2, Cells(5)),
            ReportFooter(Cells(6)));
        var flow = rig.Flow(1).Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1).ReportFooter().Done();

        var run = rig.Paginate(flow, Cells(10));

        // The chain is 17, and goes one by one: the footer of the list (5) has the headers of the order and of the list (1 and 1), and the report
        // footer (6) has none, though the list that it follows has.
        OrdinalAssert.Equal(["GH1 GH2 D", "GH1* GH2* GF2", "RF"], run.Lines);
    }

    [Fact]
    public void A_header_that_is_not_printed_neither_takes_room_nor_is_printed_again_nor_starts_a_page()
    {
        // The header of the list is not printed: it has no block, so there is nothing to start a page with, to repeat or to leave out.
        var rig = new PaginatorRig(2, Header(1, Cells(2)), Header(2, Cells(2), start: true, repeat: true, print: false), Detail(Cells(3)));
        var flow = rig.Flow(4)
            .Open(1, 0, 3).Open(2, 0, 0).Detail(0).Close(2).Open(2, 1, 3).Detail(1).Detail(2).Detail(3).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 D x2", "D x2"], run.Lines);
        Assert.Empty(run.Warnings);
    }

    // ---- a section that is higher than a page ----------------------------------------------------------------------------------------------

    [Fact]
    public void A_section_taller_than_the_body_is_printed_with_a_warning()
    {
        // A page is 10: the row of 12 goes to a page of its own (it does not fit the page that has a row), and is printed there with a warning; the
        // next row does not go under it.
        var rig = new PaginatorRig(0, Detail(Cells(3)));
        var flow = rig.Rows(4);
        long[] heights = [Cells(3), Cells(12), Cells(3), Cells(3)];

        var run = rig.Paginate(flow, Cells(10), height: block => heights[IndexOf(flow, block)]);

        OrdinalAssert.Equal(["D", "D", "D x2"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 1"], Told(run, ReportWarningKind.SectionTooTall));
        Assert.Null(run.Warnings[0].Name);
    }

    [Fact]
    public void A_tall_section_at_the_start_stays_on_the_first_page_and_the_pages_are_no_more_than_the_sections()
    {
        // The engine does not go from an empty page to a new one: every section is a page of its own at the most, and the pages are those.
        var rig = new PaginatorRig(0, Detail(Cells(12)));

        var run = rig.Paginate(rig.Rows(3), Cells(10));

        OrdinalAssert.Equal(["D", "D", "D"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 3"], Told(run, ReportWarningKind.SectionTooTall));
    }

    [Fact]
    public void A_section_higher_than_the_body_by_more_than_a_tenth_of_a_millimetre_is_told_and_one_that_is_not_is_not()
    {
        var rig = new PaginatorRig(0, Detail(Cells(10) + Fit));
        var told = new PaginatorRig(0, Detail(Cells(10) + Fit + 1));

        Assert.Empty(rig.Paginate(rig.Rows(1), Cells(10)).Warnings);
        OrdinalAssert.Equal(["Sections[0] 1"], Told(told.Paginate(told.Rows(1), Cells(10)), ReportWarningKind.SectionTooTall));
    }

    [Fact]
    public void A_header_that_starts_a_page_is_printed_with_a_warning_when_it_is_higher_than_the_body_and_its_row_follows()
    {
        var rig = new PaginatorRig(1, Header(1, Cells(11), start: true), Detail(Cells(3)));
        var flow = rig.Flow(2).Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        // The header is a chain of its own and takes the first page; the rows go on to the next.
        OrdinalAssert.Equal(["GH1", "D x2"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 1"], Told(run, ReportWarningKind.SectionTooTall));
    }

    // ---- the report header and nothing to print --------------------------------------------------------------------------------------------

    [Fact]
    public void The_report_header_makes_the_first_page_not_empty()
    {
        // A header that starts a page goes to a new page after the report header, as the first page is not empty; without it, it stays on the first.
        var rig = new PaginatorRig(1, ReportHeader(Cells(2)), Header(1, Cells(3), start: true), Detail(Cells(3)));
        var flow = rig.Flow(2).ReportHeader().Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["RH", "GH1 D x2"], run.Lines);
        Assert.Equal([-1, 0], run.Starts);

        var without = new PaginatorRig(1, ReportHeader(Cells(2), print: false), Header(1, Cells(3), start: true), Detail(Cells(3)));
        var withoutFlow = without.Flow(2).ReportHeader().Open(1, 0, 1).Detail(0).Detail(1).Close(1).Done();

        OrdinalAssert.Equal(["GH1 D x2"], without.Paginate(withoutFlow, Cells(10)).Lines);
    }

    [Fact]
    public void The_report_header_stands_above_the_page_header_and_takes_room_from_the_first_body()
    {
        var rig = new PaginatorRig(0, ReportHeader(Cells(2)), Detail(Cells(3)));
        var flow = rig.Flow(3).ReportHeader().Detail(0).Detail(1).Detail(2).Done();

        // The body is 9 (10 less a page header of 1); the report header and two rows are 8, and the third row goes to the second page.
        var run = rig.Paginate(flow, Cells(10), pageHeader: Cells(1));

        OrdinalAssert.Equal(["RH D x2", "D"], run.Lines);
        var first = run.Pages[0];
        Assert.NotNull(first.ReportHeader);
        Assert.Same(flow.ReportHeader, first.ReportHeader.Block);
        Assert.Equal(0, first.ReportHeader.Top);
        Assert.False(first.ReportHeader.Repeated);
        Assert.Equal(Cells(2), first.PageHeaderTop);
        Assert.Equal([Cells(3), Cells(6)], first.Body.Select(placed => placed.Top));
        Assert.Equal(0, run.Pages[1].PageHeaderTop);
        Assert.Equal([Cells(1)], run.Pages[1].Body.Select(placed => placed.Top));
    }

    [Fact]
    public void A_report_header_taller_than_the_body_is_printed_with_a_warning_and_fills_the_page()
    {
        var rig = new PaginatorRig(0, ReportHeader(Cells(12)), Detail(Cells(3)));
        var flow = rig.Flow(2).ReportHeader().Detail(0).Detail(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        // The page is full, so the first row goes to the next page: nothing is left on the first.
        OrdinalAssert.Equal(["RH", "D x2"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 1"], Told(run, ReportWarningKind.SectionTooTall));
        Assert.Equal([0, 0], run.Pages.Select(page => page.HeaderRow));
        Assert.Equal([0, 1], run.Pages.Select(page => page.FooterRow));
    }

    [Fact]
    public void The_warning_of_a_report_header_that_is_too_tall_names_its_section_wherever_it_is_in_the_template()
    {
        // The template does not put its sections in an order: here the report header is the last, after a detail and a report footer.
        var rig = new PaginatorRig(0, Detail(Cells(3)), ReportFooter(Cells(2)), ReportHeader(Cells(12)));
        var flow = rig.Flow(1).ReportHeader().Detail(0).ReportFooter().Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["RH", "D RF"], run.Lines);
        OrdinalAssert.Equal(["Sections[2] 1"], Told(run, ReportWarningKind.SectionTooTall));
    }

    [Fact]
    public void Nothing_to_print_is_one_page()
    {
        var rig = new PaginatorRig(0, Detail(Cells(3)));

        // No row and no section.
        var empty = rig.Paginate(rig.Flow(0).Done(), Cells(10));

        Assert.Single(empty.Pages);
        Assert.Null(empty.Pages[0].ReportHeader);
        Assert.Empty(empty.Pages[0].Body);
        Assert.Equal(0, empty.Pages[0].PageHeaderTop);
        Assert.Equal(-1, empty.Pages[0].HeaderRow);
        Assert.Equal(-1, empty.Pages[0].FooterRow);
        Assert.Empty(empty.Warnings);

        // Rows that print nothing: the page asks for the first row.
        var silent = new PaginatorRig(0, Detail(Cells(3), print: false));
        var rows = silent.Paginate(silent.Rows(5), Cells(10));

        Assert.Single(rows.Pages);
        Assert.Empty(rows.Pages[0].Body);
        Assert.Equal(0, rows.Pages[0].HeaderRow);
        Assert.Equal(0, rows.Pages[0].FooterRow);
    }

    [Fact]
    public void A_report_that_has_only_its_headers_and_footers_is_printed_without_rows()
    {
        var rig = new PaginatorRig(0, ReportHeader(Cells(2)), Detail(Cells(3)), ReportFooter(Cells(2)));

        var run = rig.Paginate(rig.Flow(0).ReportHeader().ReportFooter().Done(), Cells(10));

        OrdinalAssert.Equal(["RH RF"], run.Lines);
        Assert.Equal(-1, run.Pages[0].HeaderRow);
        Assert.Equal(-1, run.Pages[0].FooterRow);
    }

    [Fact]
    public void A_page_that_has_only_the_report_header_asks_for_its_row()
    {
        var rig = new PaginatorRig(0, ReportHeader(Cells(10)), Detail(Cells(3)));

        var run = rig.Paginate(rig.Flow(2).ReportHeader().Detail(0).Detail(1).Done(), Cells(10));

        OrdinalAssert.Equal(["RH", "D x2"], run.Lines);
        Assert.Equal([0, 0], run.Pages.Select(page => page.HeaderRow));
        Assert.Equal([0, 1], run.Pages.Select(page => page.FooterRow));
    }

    [Fact]
    public void The_rows_of_a_page_are_those_of_its_first_and_last_section_without_the_headers_that_are_printed_again()
    {
        var template = AcceptanceSample.Template();
        var flow = AcceptanceSample.Flow(template);

        var run = Divide(flow, template, Acceptance.Height, Acceptance.Content, Acceptance.Band, Acceptance.Band);

        // Page 3 starts with the header of the shelf S2 (row 3) under the list header that is printed again (row 0), and ends with the note of the
        // list, whose row is the last of the list (5).
        Assert.Equal(3, run.Pages[2].HeaderRow);
        Assert.Equal(5, run.Pages[2].FooterRow);
        Assert.Equal(flow.Body[6].ValueRow, run.Pages[2].HeaderRow);
        Assert.Equal(flow.Body[11].ValueRow, run.Pages[2].FooterRow);
    }

    // ---- the page header and the page footer -----------------------------------------------------------------------------------------------

    [Fact]
    public void The_page_header_and_the_page_footer_take_their_room_from_the_body_of_every_page()
    {
        var rig = new PaginatorRig(0, Detail(Cells(5)));
        var flow = rig.Rows(7);

        // 20 less 3 and 2 is 15: three rows to a page.
        var run = rig.Paginate(flow, Cells(20), Cells(3), Cells(2));

        OrdinalAssert.Equal(["D x3", "D x3", "D"], run.Lines);
        Assert.Equal([Cells(3), Cells(8), Cells(13)], run.Pages[0].Body.Select(placed => placed.Top));
        Assert.Equal([Cells(3)], run.Pages[2].Body.Select(placed => placed.Top));
        Assert.Equal([3, 3, 1], run.Pages.Select(page => page.Body.Count));
    }

    [Fact]
    public void A_page_header_and_a_page_footer_that_leave_no_body_make_every_section_a_page_that_is_told()
    {
        var rig = new PaginatorRig(0, Detail(Cells(1)));

        var run = rig.Paginate(rig.Rows(3), Cells(10), Cells(6), Cells(6));

        OrdinalAssert.Equal(["D", "D", "D"], run.Lines);
        OrdinalAssert.Equal(["Sections[0] 3"], Told(run, ReportWarningKind.SectionTooTall));
    }

    // ---- what is asked of the layout and of the caller -------------------------------------------------------------------------------------

    [Fact]
    public void Each_block_is_laid_out_once_in_the_order_of_the_flow_and_a_repeated_header_has_the_layout_of_the_first()
    {
        var template = AcceptanceSample.Template();
        var flow = AcceptanceSample.Flow(template);

        var run = Divide(flow, template, Acceptance.Height, Acceptance.Content, Acceptance.Band, Acceptance.Band);

        Assert.Equal(flow.Body.Count, run.Asked.Count);
        Assert.All(flow.Body.Select((block, place) => (block, place)), x => Assert.Same(x.block, run.Asked[x.place]));
        var layouts = run.Pages.SelectMany(page => page.Body).GroupBy(placed => placed.Block);
        Assert.All(layouts, group => Assert.Single(group.Select(placed => placed.Layout).Distinct()));

        // The report header is asked for first.
        var rig = new PaginatorRig(0, ReportHeader(Cells(1)), Detail(Cells(1)), ReportFooter(Cells(1)));
        var withHeader = rig.Flow(2).ReportHeader().Detail(0).Detail(1).ReportFooter().Done();
        var again = rig.Paginate(withHeader, Cells(10));

        Assert.Same(withHeader.ReportHeader, again.Asked[0]);
        Assert.Equal(4, again.Asked.Count);
        Assert.Same(withHeader.Body[2], again.Asked[3]);
    }

    [Fact]
    public void Cancelling_stops_the_work()
    {
        var rig = new PaginatorRig(0, Detail(Cells(1)));
        var flow = rig.Rows(20);

        // Before the first block.
        using (var before = new CancellationTokenSource())
        {
            before.Cancel();
            var cancelled = Assert.ThrowsAny<OperationCanceledException>(() => rig.Paginate(flow, Cells(10), token: before.Token));
            Assert.Equal(before.Token, cancelled.CancellationToken);
        }

        // From the layout of a block: no block after it is laid out.
        using var during = new CancellationTokenSource();
        var asked = 0;
        Assert.ThrowsAny<OperationCanceledException>(() => rig.Paginate(
            flow,
            Cells(10),
            token: during.Token,
            onAsked: count =>
            {
                asked = count;
                if (count == 5)
                {
                    during.Cancel();
                }
            }));
        Assert.Equal(5, asked);

        // From the layout of the last block: the pages are not made.
        using var last = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => rig.Paginate(
            flow,
            Cells(10),
            token: last.Token,
            onAsked: count =>
            {
                if (count == flow.Body.Count)
                {
                    last.Cancel();
                }
            }));
    }

    [Fact]
    public void A_call_that_is_not_right_is_refused()
    {
        var flow = new PaginatorRig(0, Detail(Cells(1))).Rows(1);
        var warnings = new WarningCollector();
        static LaidOutSection LayOut(FlowBlock block) => new(block.Section, block.SectionIndex, 1, []);

        Assert.Throws<ArgumentNullException>(() => Paginator.Paginate(null!, LayOut, 10, 0, 0, warnings, default));
        Assert.Throws<ArgumentNullException>(() => Paginator.Paginate(flow, null!, 10, 0, 0, warnings, default));
        Assert.Throws<ArgumentNullException>(() => Paginator.Paginate(flow, LayOut, 10, 0, 0, null!, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paginator.Paginate(flow, LayOut, -1, 0, 0, warnings, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paginator.Paginate(flow, LayOut, 10, -1, 0, warnings, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => Paginator.Paginate(flow, LayOut, 10, 0, -1, warnings, default));
        Assert.Throws<InvalidOperationException>(() => Paginator.Paginate(flow, _ => null!, 10, 0, 0, warnings, default));
    }

    [Fact]
    public void The_same_flow_is_divided_the_same_way_every_time_and_a_thread_does_not_change_it()
    {
        var template = AcceptanceSample.Template();
        var flow = AcceptanceSample.Flow(template);
        var before = CultureInfo.CurrentCulture;
        try
        {
            string[][] lines = new string[3][];
            var cultures = new[] { "tr-TR", "ar-SA", "en-US" };
            for (var i = 0; i < cultures.Length; i++)
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultures[i]);
                lines[i] = Divide(flow, template, Acceptance.Height, Acceptance.Content, Acceptance.Band, Acceptance.Band).Lines;
            }

            OrdinalAssert.Equal(lines[0], lines[1]);
            OrdinalAssert.Equal(lines[0], lines[2]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
