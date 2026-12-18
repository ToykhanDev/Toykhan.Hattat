using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

// The lines at the end of a text that are blank are not a cut, in a report that is rendered whole: no ellipsis is drawn and no warning is given for
// them, and a text that has a visible line after its blank lines is cut as ever.
public sealed partial class ReportDrawingTests
{
    [Fact]
    public void A_text_that_ends_with_blank_lines_is_drawn_without_an_ellipsis_and_a_text_that_loses_a_visible_line_is_cut_and_told()
    {
        using var fonts = TestFonts.Collection();
        var template = Template(Section(ReportSectionKind.Detail, 40, Cell("title")));
        var data = new ReportData(["title"], [["Raf 12\n\n \n"], ["Raf 13\n\nRaf 14"], ["Raf 15\n\n"]]);

        var result = Render(fonts, template, data);

        // The box of a title holds one line. The first and the third text lose blank lines only, and the second loses a line that has text.
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal("Sections[0].Elements[0]", warning.Path);
        Assert.Equal(1, warning.Count);
        OrdinalAssert.Equal(["Raf 12", "Raf 13", Ellipsis, "Raf 15"], Drawn.Texts(Drawn.Lists(result)[0]));
    }
}
