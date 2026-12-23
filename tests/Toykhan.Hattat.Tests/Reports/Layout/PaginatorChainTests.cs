using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.PaginatorRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// The chains of a report whose detail is not printed: the headers that go in, one detail, and the footers that go out are kept together, and a
/// section that breaks that order starts a chain of its own. The rows of such a report are in the data and not on the page, so the groups of
/// each level follow each other with nothing between their headers and footers. The pages of every test are worked out by hand.
/// </summary>
public sealed class PaginatorChainTests
{
    private static long U(double mm) => ReportUnits.Of(Length.Mm(mm));

    // ---- the list starts on the first page -------------------------------------------------------------------------------------------------

    // A body of 277 mm, a report header of 40 mm, a header of 10 mm for each group, a report footer of 10 mm, and no detail. The first page has
    // 237 mm for the headers (23 of them, as the 24th passes the room by 3 mm), the next pages 277 mm (27 of them). With 23 groups the last header
    // and the report footer are 20 mm and do not fit the 17 mm that the 22 headers leave, so they go to the next page together; if the report footer
    // were a chain of its own, the 23 headers would fill the first page and the footer would be alone on the second. With 50 groups the first page
    // has 23, the second the next 26 (the 27th header and the report footer are 20 mm, and the 17 mm that are left do not hold them), and the third
    // the last header with the report footer.
    [Theory]
    [InlineData(23, new[] { "RH GH1 x22", "GH1 RF" })]
    [InlineData(24, new[] { "RH GH1 x23", "GH1 RF" })]
    [InlineData(25, new[] { "RH GH1 x23", "GH1 x2 RF" })]
    [InlineData(26, new[] { "RH GH1 x23", "GH1 x3 RF" })]
    [InlineData(27, new[] { "RH GH1 x23", "GH1 x4 RF" })]
    [InlineData(28, new[] { "RH GH1 x23", "GH1 x5 RF" })]
    [InlineData(50, new[] { "RH GH1 x23", "GH1 x26", "GH1 RF" })]
    public void The_list_starts_on_the_first_page_when_the_rows_are_not_printed(int groups, string[] expected)
    {
        var rig = new PaginatorRig(1, ReportHeader(U(40)), Header(1, U(10)), Detail(U(5), print: false), ReportFooter(U(10)));
        var flow = rig.Flow(groups).ReportHeader();
        for (var row = 0; row < groups; row++)
        {
            flow.Open(1, row, row).Detail(row).Close(1);
        }

        var run = rig.Paginate(flow.ReportFooter().Done(), U(277));

        // The last header is in a chain with the report footer, and the headers before it are chains of their own: they do not go to the next page
        // together, which would leave the report header alone on the first page.
        OrdinalAssert.Equal(expected, run.Lines);
        Assert.Empty(run.Warnings);
    }

    // ---- the pairs of a header and a footer ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_last_pair_of_a_header_and_a_footer_goes_with_the_report_footer_to_the_next_page()
    {
        // A pair is 5 and two of them fill the page of 10: the report footer would be alone on the second page. The last pair and the report footer
        // are a chain of 6: it does not fit the room that is left, and fits a page, so they go there together.
        var rig = new PaginatorRig(1, Header(1, Cells(2)), Detail(Cells(1), print: false), Footer(1, Cells(3)), ReportFooter(Cells(1)));
        var flow = rig.Flow(2).Open(1, 0, 0).Detail(0).Close(1).Open(1, 1, 1).Detail(1).Close(1).ReportFooter().Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GF1", "GH1 GF1 RF"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_detail_after_a_footer_starts_a_chain_of_its_own_when_the_rows_are_printed()
    {
        // D GF1 D GF1 of 1 and 2 on pages of 4: a chain is a detail with the footer after it (3), and the second does not fit the 1 that is
        // left, so it goes to the next page whole. If the second detail were in the chain of the first footer, the chain (6) would not fit a
        // page and would be placed one by one, with the second footer alone on the second page.
        var rig = new PaginatorRig(1, Header(1, Cells(1), print: false), Detail(Cells(1)), Footer(1, Cells(2)));
        var flow = rig.Flow(2).Open(1, 0, 0).Detail(0).Close(1).Open(1, 1, 1).Detail(1).Close(1).Done();

        var run = rig.Paginate(flow, Cells(4));

        OrdinalAssert.Equal(["D GF1", "D GF1"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
        Assert.Empty(run.Warnings);
    }

    [Fact]
    public void A_header_after_a_footer_starts_a_chain_of_its_own()
    {
        // Three pairs (2 and 3) on pages of 10: two fill the first page, the third is on the second, and the pairs are not kept together with
        // each other.
        var rig = new PaginatorRig(1, Header(1, Cells(2)), Detail(Cells(1), print: false), Footer(1, Cells(3)));
        var flow = rig.Flow(3).Open(1, 0, 0).Detail(0).Close(1).Open(1, 1, 1).Detail(1).Close(1).Open(1, 2, 2).Detail(2).Close(1).Done();

        OrdinalAssert.Equal(["GH1 GF1 GH1 GF1", "GH1 GF1"], rig.Paginate(flow, Cells(10)).Lines);
    }

    // ---- three levels ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Headers_that_go_in_are_a_chain_and_the_header_of_a_sibling_group_is_not_in_it()
    {
        // GH1 GH2 GH2 GH1 GH2, each 2 high, on pages of 8: the chains are GH1 GH2, GH2, and GH1 GH2. The first two fill 6, and the third (4) does not
        // fit the 2 that are left, so it goes to the next page whole. One by one, the fourth header would have been on the first page alone.
        var rig = new PaginatorRig(2, Header(1, Cells(2)), Header(2, Cells(2)), Detail(Cells(1), print: false));
        var flow = rig.Flow(3)
            .Open(1, 0, 1).Open(2, 0, 0).Detail(0).Close(2).Open(2, 1, 1).Detail(1).Close(2).Close(1)
            .Open(1, 2, 2).Open(2, 2, 2).Detail(2).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(8));

        OrdinalAssert.Equal(["GH1 GH2 x2", "GH1 GH2"], run.Lines);
        Assert.Equal([0, 3], run.Starts);
    }

    [Fact]
    public void Three_levels_of_headers_and_footers_are_chains_of_the_order_in()
    {
        // A group of the first level with two of the second, each with a group of the third level: GH1 GH2 GH3 GF3 GF2 GH2 GH3 GF3 GF2 GF1 RF,
        // each 1 high. The headers go in and the footers go out, so the chains are GH1 GH2 GH3 GF3 GF2 (5) and GH2 GH3 GF3 GF2 GF1 RF (6): on
        // pages of 6 the first leaves 1, so the second goes to the next page whole.
        var rig = new PaginatorRig(
            3,
            Header(1, Cells(1)),
            Header(2, Cells(1)),
            Header(3, Cells(1)),
            Detail(Cells(1), print: false),
            Footer(3, Cells(1)),
            Footer(2, Cells(1)),
            Footer(1, Cells(1)),
            ReportFooter(Cells(1)));
        var flow = rig.Flow(2)
            .Open(1, 0, 1)
            .Open(2, 0, 0).Open(3, 0, 0).Detail(0).Close(3).Close(2)
            .Open(2, 1, 1).Open(3, 1, 1).Detail(1).Close(3).Close(2)
            .Close(1)
            .ReportFooter()
            .Done();

        var run = rig.Paginate(flow, Cells(6));

        OrdinalAssert.Equal(["GH1 GH2 GH3 GF3 GF2", "GH2 GH3 GF3 GF2 GF1 RF"], run.Lines);
        Assert.Equal([0, 5], run.Starts);
    }

    [Fact]
    public void Headers_that_go_in_are_a_chain_when_a_level_is_left_out_between_them()
    {
        // The second level has no header: GH1 GH3 GH1 GH3 of 2 each, on pages of 6. The level of a header only has to grow, so GH1 GH3 is a chain
        // (4), and the second (4) does not fit the 2 that are left and goes to the next page whole. If the level had to grow by one, the headers
        // would be chains of their own and the third would be on the first page.
        var rig = new PaginatorRig(3, Header(1, Cells(2)), Header(3, Cells(2)), Detail(Cells(1), print: false));
        var flow = rig.Flow(2)
            .Open(1, 0, 0).Open(2, 0, 0).Open(3, 0, 0).Detail(0).Close(3).Close(2).Close(1)
            .Open(1, 1, 1).Open(2, 1, 1).Open(3, 1, 1).Detail(1).Close(3).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(6));

        OrdinalAssert.Equal(["GH1 GH3", "GH1 GH3"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
    }

    // ---- footers ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Only_the_last_footer_is_kept_with_the_report_footer()
    {
        // GF1 GF1 GF1 RF of 3, 3, 3 and 2 on pages of 10: the footers of the first level do not fall, so they are chains of their own, and the
        // last is with the report footer (5). Two footers are 6 and the chain does not fit the 4 that are left, so it goes to the next page.
        var rig = new PaginatorRig(1, Header(1, Cells(1), print: false), Detail(Cells(1), print: false), Footer(1, Cells(3)), ReportFooter(Cells(2)));
        var flow = rig.Flow(3)
            .Open(1, 0, 0).Detail(0).Close(1)
            .Open(1, 1, 1).Detail(1).Close(1)
            .Open(1, 2, 2).Detail(2).Close(1)
            .ReportFooter()
            .Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GF1 x2", "GF1 RF"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
    }

    [Fact]
    public void Footers_that_go_out_are_a_chain_and_a_footer_that_goes_in_again_is_not_in_it()
    {
        // GF2 GF1 GF2 GF1, each 2 high, on pages of 6: the chains are GF2 GF1 and GF2 GF1. The second (4) does not fit the 2 that are left, so
        // it goes to the next page whole; one by one, the second GF2 would be on the first page and its GF1 alone on the second.
        var rig = new PaginatorRig(
            2,
            Header(1, Cells(1), print: false),
            Header(2, Cells(1), print: false),
            Detail(Cells(1), print: false),
            Footer(2, Cells(2)),
            Footer(1, Cells(2)));
        var flow = rig.Flow(2)
            .Open(1, 0, 0).Open(2, 0, 0).Detail(0).Close(2).Close(1)
            .Open(1, 1, 1).Open(2, 1, 1).Detail(1).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(6));

        OrdinalAssert.Equal(["GF2 GF1", "GF2 GF1"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
    }

    [Fact]
    public void Footers_that_go_out_are_a_chain_when_a_level_is_left_out_between_them()
    {
        // The second level has no footer: GF3 GF1 GF3 GF1 of 2 each, on pages of 6. The level of a footer only has to fall, so GF3 GF1 is a chain
        // (4), and the second does not fit the 2 that are left and goes to the next page whole. If the level had to fall by one, the footers
        // would be chains of their own and the third would be on the first page.
        var rig = new PaginatorRig(
            3,
            Header(1, Cells(1), print: false),
            Detail(Cells(1), print: false),
            Footer(3, Cells(2)),
            Footer(1, Cells(2)));
        var flow = rig.Flow(2)
            .Open(1, 0, 0).Open(2, 0, 0).Open(3, 0, 0).Detail(0).Close(3).Close(2).Close(1)
            .Open(1, 1, 1).Open(2, 1, 1).Open(3, 1, 1).Detail(1).Close(3).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(6));

        OrdinalAssert.Equal(["GF3 GF1", "GF3 GF1"], run.Lines);
        Assert.Equal([0, 2], run.Starts);
    }

    // ---- the sections that start a page and the headers that are printed again -------------------------------------------------------------

    [Fact]
    public void A_header_that_starts_a_page_cuts_the_chain_when_the_rows_are_not_printed()
    {
        // The headers of the second level start a page: the header of the first level is a chain of its own, left at the end of the first page, and
        // each header of the second level starts a page.
        var rig = new PaginatorRig(2, Header(1, Cells(2)), Header(2, Cells(2), start: true), Detail(Cells(1), print: false));
        var flow = rig.Flow(2).Open(1, 0, 1).Open(2, 0, 0).Detail(0).Close(2).Open(2, 1, 1).Detail(1).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1", "GH2", "GH2"], run.Lines);
        Assert.Equal([0, 1, 2], run.Starts);
    }

    [Fact]
    public void Headers_that_are_printed_again_are_kept_when_the_rows_are_not_printed()
    {
        // The header of the first level (2) is printed again; the headers of the second level are 3 high. A page is 8: the first has the header
        // of the group and two of the next, and the next pages start with the header of the group again.
        var rig = new PaginatorRig(2, Header(1, Cells(2), repeat: true), Header(2, Cells(3)), Detail(Cells(1), print: false));
        var flow = rig.Flow(6)
            .Open(1, 0, 4).Open(2, 0, 0).Detail(0).Close(2).Open(2, 1, 1).Detail(1).Close(2).Open(2, 2, 2).Detail(2).Close(2)
            .Open(2, 3, 3).Detail(3).Close(2).Open(2, 4, 4).Detail(4).Close(2).Close(1)
            .Open(1, 5, 5).Open(2, 5, 5).Detail(5).Close(2).Close(1)
            .Done();

        var run = rig.Paginate(flow, Cells(8));

        // 2 + 3 + 3 on the first page; then 2* + 3 + 3; then 2* + 3 (5), and the next group (2 + 3 = 5, a chain) does not fit the 3 that are left.
        OrdinalAssert.Equal(["GH1 GH2 x2", "GH1* GH2 x2", "GH1* GH2", "GH1 GH2"], run.Lines);
        Assert.Equal([0, 3, 5, 6], run.Starts);
        Assert.Empty(run.Warnings);
    }

    // ---- a chain that is too tall ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_chain_higher_than_a_page_is_placed_one_by_one_when_the_rows_are_not_printed()
    {
        // GH1 GH2 GH3 GF3 of 4 each is 16, and a page is 10: they are placed one by one, two on a page. Nothing is told, as each fits an empty page.
        var rig = new PaginatorRig(
            3,
            Header(1, Cells(4)),
            Header(2, Cells(4)),
            Header(3, Cells(4)),
            Detail(Cells(1), print: false),
            Footer(3, Cells(4)));
        var flow = rig.Flow(1).Open(1, 0, 0).Open(2, 0, 0).Open(3, 0, 0).Detail(0).Close(3).Close(2).Close(1).Done();

        var run = rig.Paginate(flow, Cells(10));

        OrdinalAssert.Equal(["GH1 GH2", "GH3 GF3"], run.Lines);
        Assert.Empty(run.Warnings);
    }
}
