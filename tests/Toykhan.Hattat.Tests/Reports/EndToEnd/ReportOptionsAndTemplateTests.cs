using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.EndToEnd;

/// <summary>
/// Two things that docs/reports.md says of a whole report: the fonts of the options are frozen by the check of the template, and the order of the
/// sections of a template does not change the output.
/// </summary>
[Collection(NativeObjects.CollectionName)]
public sealed class ReportOptionsAndTemplateTests
{
    [Fact]
    public void The_fonts_of_the_options_are_frozen_when_the_template_is_checked_and_a_font_cannot_be_added_after_it()
    {
        using var open = TestFonts.Collection();

        // The collection can be changed before the report is made, and cannot be after the check of the template has used it.
        open.Add(TestFonts.Bytes("NotoSans-Regular.ttf"));
        Report.Render(BookshopOrder.Template(), BookshopOrder.Short(), BookshopOrder.Options(open));

        Assert.Throws<InvalidOperationException>(() => open.Add(TestFonts.Bytes("NotoSans-Regular.ttf")));
        Assert.Throws<InvalidOperationException>(() => open.SetFallback(TestCollections.LatinFamily));
    }

    [Fact]
    public void The_order_of_the_sections_of_a_template_does_not_change_the_output()
    {
        using var fonts = TestFonts.Collection();
        var template = BookshopOrder.Template();
        var reversed = template with { Sections = [.. template.Sections.Reverse()] };

        var inOrder = Drawn.Pdf(Report.Render(template, BookshopOrder.Both(), BookshopOrder.Options(fonts)));
        var turned = Drawn.Pdf(Report.Render(reversed, BookshopOrder.Both(), BookshopOrder.Options(fonts)));

        Assert.NotEmpty(inOrder);
        Assert.True(inOrder.AsSpan().SequenceEqual(turned), "the file of a template whose sections are in another order is another file");
    }
}
