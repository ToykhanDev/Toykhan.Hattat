using System.Globalization;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class ReportPathsTests
{
    [Fact]
    public void A_path_is_written_as_the_check_of_the_template_writes_it()
    {
        OrdinalAssert.Equal(["Groups[0]"], [ReportPaths.Group(0)]);
        OrdinalAssert.Equal(["Sorting[1]"], [ReportPaths.Sorting(1)]);
        OrdinalAssert.Equal(["Sections[2]"], [ReportPaths.Section(2)]);
        OrdinalAssert.Equal(["Sections[2].Elements[5]"], [ReportPaths.Element(2, 5)]);
        OrdinalAssert.Equal(["Sections[12].Elements[10]"], [ReportPaths.Element(12, 10)]);
    }

    [Fact]
    public void A_path_is_the_same_in_every_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");

            OrdinalAssert.Equal(["Sections[3].Elements[4]"], [ReportPaths.Element(3, 4)]);
            OrdinalAssert.Equal(["Groups[1]"], [ReportPaths.Group(1)]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_path_of_an_element_is_the_path_that_the_check_gives_for_an_error_in_it()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            1,
            element => element with { Width = Length.Mm(500) });

        var errors = TemplateValidator.Validate(template, fonts);

        Assert.Contains(errors, error => error.Path == ReportPaths.Element(TemplateSamples.Detail, 1));
        Assert.DoesNotContain(errors, error => error.Path == ReportPaths.Element(TemplateSamples.Detail, 0));
    }

    [Fact]
    public void The_path_of_a_section_a_group_and_a_sorting_key_are_the_paths_that_the_check_gives()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.EditSection(
            TemplateSamples.Valid(),
            TemplateSamples.GroupFooter,
            section => section with { Height = Length.Pt(0) });
        template = template with
        {
            Groups = [TemplateSamples.Key("shelf"), TemplateSamples.Key(string.Empty)],
            Sorting = [TemplateSamples.Key(string.Empty)],
        };

        var paths = TemplateValidator.Validate(template, fonts).Select(error => error.Path).ToList();

        Assert.Contains(ReportPaths.Section(TemplateSamples.GroupFooter), paths);
        Assert.Contains(ReportPaths.Group(1), paths);
        Assert.Contains(ReportPaths.Sorting(0), paths);
    }
}
