using System.Collections;
using System.Reflection;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Template;

public class ReportTemplateTests
{
    // Rows that explode when they are read, and know it.
    private sealed class ExplodingRows : IEnumerable<IReadOnlyList<object?>>
    {
        public bool Read { get; private set; }

        public IEnumerator<IReadOnlyList<object?>> GetEnumerator()
        {
            Read = true;
            throw new InvalidOperationException("The rows were read.");
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static ReportData NoRows() => new(["shelf", "title", "price", "published"], []);

    // ---- the lists of a template are its own --------------------------------------------------------------------------------

    [Fact]
    public void A_template_does_not_see_later_changes_of_the_lists()
    {
        using var fonts = TestFonts.Collection();
        var original = TemplateSamples.Valid();
        var groups = new List<ReportSortKey>(original.Groups);
        var sorting = new List<ReportSortKey>(original.Sorting);
        var sections = new List<ReportSection>(original.Sections);
        var elements = new List<ReportElement>(original.Sections[TemplateSamples.Detail].Elements);
        var section = original.Sections[TemplateSamples.Detail] with { Elements = elements };
        sections[TemplateSamples.Detail] = section;
        var template = original with { Groups = groups, Sorting = sorting, Sections = sections };

        groups.Clear();
        sorting.Add(new ReportSortKey("price"));
        elements.Clear();
        sections.RemoveAt(0);
        sections.Add(null!);

        Assert.Single(template.Groups);
        Assert.Single(template.Sorting);
        Assert.Equal(7, template.Sections.Count);
        Assert.Equal(6, template.Sections[TemplateSamples.Detail].Elements.Count);
        Assert.Equal(6, section.Elements.Count);
        Assert.Empty(TemplateValidator.Validate(template, fonts));
    }

    [Fact]
    public void Two_templates_that_are_made_apart_from_the_same_content_are_not_equal_and_a_template_is_equal_to_the_copy_that_changes_nothing()
    {
        var one = TemplateSamples.Valid();
        var other = TemplateSamples.Valid();

        // The lists are compared as objects and each template has a copy of its own, so the same content is not the same template.
        Assert.False(one == other);
        Assert.False(one.Equals(other));
        Assert.True(one == one with { });
        Assert.True(one == one with { MarginLeft = one.MarginLeft });
        Assert.False(one == one with { MarginLeft = Length.Mm(1) });
    }

    [Fact]
    public void The_lists_of_a_template_cannot_be_changed_through_their_interfaces()
    {
        var template = TemplateSamples.Valid();

        Assert.Throws<NotSupportedException>(() => ((IList<ReportSortKey>)template.Groups).Add(new ReportSortKey("x")));
        Assert.Throws<NotSupportedException>(() => ((IList<ReportSortKey>)template.Sorting).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ReportSection>)template.Sections).RemoveAt(0));
        Assert.Throws<NotSupportedException>(() => ((IList<ReportElement>)template.Sections[TemplateSamples.Detail].Elements).Clear());
    }

    [Fact]
    public void A_template_that_is_changed_with_a_list_keeps_a_copy_of_that_list_too()
    {
        var elements = new List<ReportElement> { TemplateSamples.Column("title") };
        var section = TemplateSamples.Section(ReportSectionKind.Detail, 0, 5) with { Elements = elements };
        var template = new ReportTemplate { PageSize = PageSize.A4, Sections = [section] };
        var edited = template with { Sections = [section with { Height = Length.Mm(9) }] };

        elements.Add(TemplateSamples.Column("price"));

        Assert.Single(template.Sections[0].Elements);
        Assert.Single(edited.Sections[0].Elements);
    }

    [Theory]
    [InlineData("Groups")]
    [InlineData("Sorting")]
    [InlineData("Sections")]
    [InlineData("Elements")]
    public void A_list_that_is_null_is_refused(string list)
    {
        var exception = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = list switch
            {
                "Groups" => new ReportTemplate { PageSize = PageSize.A4, Sections = [], Groups = null! },
                "Sorting" => new ReportTemplate { PageSize = PageSize.A4, Sections = [], Sorting = null! },
                "Sections" => new ReportTemplate { PageSize = PageSize.A4, Sections = null! },
                _ => (object)new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Mm(5), Elements = null! },
            };
        });

        Assert.True(string.Equals(list, exception.ParamName, StringComparison.Ordinal), $"The parameter is '{exception.ParamName}'.");
    }

    [Fact]
    public void A_template_that_has_nothing_but_a_page_size_and_sections_has_no_groups_and_no_margins()
    {
        var template = new ReportTemplate { PageSize = PageSize.A4, Sections = [] };

        Assert.Empty(template.Groups);
        Assert.Empty(template.Sorting);
        Assert.Equal(Length.Zero, template.MarginLeft);
        Assert.Equal(Length.Zero, template.MarginTop);
        Assert.Equal(Length.Zero, template.MarginRight);
        Assert.Equal(Length.Zero, template.MarginBottom);
        Assert.Empty(new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Mm(5) }.Elements);
    }

    // ---- the defaults of the types ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_defaults_are_those_that_the_documents_of_the_types_say()
    {
        var section = new ReportSection { Kind = ReportSectionKind.Detail, Height = Length.Mm(5) };
        var text = new StaticTextElement { Text = string.Empty, Width = Length.Mm(10), Height = Length.Mm(5), Style = TemplateSamples.Style() };
        var line = new LineElement { Length = Length.Mm(10), Thickness = Length.Mm(0.2) };
        var rectangle = new RectangleElement { Width = Length.Mm(10), Height = Length.Mm(5) };
        var image = new ImageElement { Width = Length.Mm(10), Height = Length.Mm(5), Key = "cover" };

        Assert.True(section.Print);
        Assert.False(section.StartOnNewPage);
        Assert.False(section.RepeatOnEveryPage);
        Assert.Equal(0, section.GroupLevel);
        Assert.Equal(TextAlign.Start, text.Align);
        Assert.Equal(TextDirection.Auto, text.Direction);
        Assert.Equal(VerticalAlign.Top, text.VerticalAlign);
        Assert.Equal(Color.Transparent, text.Background);
        Assert.False(text.CanGrow);
        Assert.Null(text.MaxLines);
        Assert.Equal(Length.Zero, text.X);
        Assert.Equal(Length.Zero, text.Y);
        Assert.Equal(LineOrientation.Horizontal, line.Orientation);
        Assert.Equal(Color.Black, line.Color);
        Assert.False(line.StretchToSection);
        Assert.Equal(Color.Transparent, rectangle.Fill);
        Assert.Equal(Color.Transparent, rectangle.Stroke);
        Assert.Equal(Length.Zero, rectangle.StrokeWidth);
        Assert.False(rectangle.StretchToSection);
        Assert.Equal(ImageAlign.Center, image.Align);
        Assert.False(image.Grayscale);
        Assert.Equal("{page} / {pages}", new PageNumberElement { Width = Length.Mm(10), Height = Length.Mm(5),
            Style = TemplateSamples.Style() }.Pattern, StringComparer.Ordinal);
        Assert.Null(new ReportFormat().Decimals);
        Assert.Null(new ReportFormat().UseGrouping);
        Assert.Null(new ReportFormat().DatePattern);
        Assert.False(new ReportSortKey("shelf").Descending);
    }

    [Fact]
    public void The_defaults_of_the_options_are_usable_as_they_are()
    {
        using var fonts = TestFonts.Collection();

        var options = new ReportOptions { Fonts = fonts };

        Assert.Same(fonts, options.Fonts);
        Assert.Null(options.Culture);
        Assert.Empty(options.Parameters);
        Assert.False(options.Parameters.ContainsKey("anything"));
        Assert.Null(options.Images);
        Assert.Null(options.Formatter);
        Assert.Null(options.TextComparer);
        Assert.NotNull(options.DefaultFormat);
        Assert.Null(options.DefaultFormat.Decimals);
        Assert.Equal(MissingGlyphBehavior.WarnAndUsePlaceholder, options.MissingGlyphs);
    }

    [Fact]
    public void The_parameters_are_not_copied()
    {
        using var fonts = TestFonts.Collection();
        var parameters = new Dictionary<string, object?> { ["printedBy"] = "the shop" };

        var options = new ReportOptions { Fonts = fonts, Parameters = parameters };
        parameters["printedBy"] = "the warehouse";

        Assert.Same(parameters, options.Parameters);
        Assert.Equal("the warehouse", options.Parameters["printedBy"] as string, StringComparer.Ordinal);
    }

    [Fact]
    public void An_element_cannot_be_derived_from_by_code_outside_of_the_library_except_through_a_copy()
    {
        foreach (var type in new[] { typeof(ReportElement), typeof(ReportTextElement) })
        {
            var constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var parameterless = constructors.Single(constructor => constructor.GetParameters().Length == 0);

            // private protected: of the assembly, and of the types that derive.
            Assert.True(parameterless.IsFamilyAndAssembly, $"{type.Name}: the constructor without parameters is not private protected.");
            Assert.DoesNotContain(constructors, constructor => constructor.IsPublic);
        }
    }

    // ---- the data ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_data_keeps_a_copy_of_the_names_of_the_columns()
    {
        var names = new[] { "shelf", "title" };

        var data = new ReportData(names, []);
        names[0] = "changed";

        OrdinalAssert.Equal(["shelf", "title"], data.Columns);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)data.Columns).Add("x"));
    }

    [Fact]
    public void The_data_has_no_column_and_no_row_when_it_is_made_of_nothing()
    {
        var data = new ReportData([], []);

        Assert.Empty(data.Columns);
        Assert.Empty(data.Rows);
    }

    [Fact]
    public void The_rows_are_not_read_when_the_data_is_made()
    {
        var rows = new ExplodingRows();

        var data = new ReportData(["shelf"], rows);

        Assert.False(rows.Read);
        Assert.Same(rows, data.Rows);
    }

    [Fact]
    public void A_name_of_a_column_that_is_null_or_empty_is_refused()
    {
        var empty = Assert.Throws<ArgumentException>(() => new ReportData(["shelf", string.Empty], []));
        var none = Assert.Throws<ArgumentException>(() => new ReportData(["shelf", null!], []));

        Assert.Contains("column 1", empty.Message, StringComparison.Ordinal);
        Assert.Contains("column 1", none.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_of_a_column_that_is_used_twice_is_refused_and_named()
    {
        var exception = Assert.Throws<ArgumentException>(() => new ReportData(["shelf", "title", "shelf"], []));

        Assert.Contains("column 2", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'shelf'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_names_of_columns_are_told_apart_by_their_code_units()
    {
        // The case of letters, and a letter with its accent and the same letter with the accent after it, are different names; no culture says that
        // they are the same.
        var accentAfter = "e" + (char)0x0301;
        var accentIn = ((char)0xE9).ToString();

        var data = new ReportData(["Title", "title", accentAfter, accentIn, "I", ((char)0x131).ToString()], []);

        Assert.Equal(6, data.Columns.Count);
    }

    [Fact]
    public void The_names_and_the_rows_of_the_data_are_not_null()
    {
        Assert.Throws<ArgumentNullException>(() => new ReportData(null!, []));
        Assert.Throws<ArgumentNullException>(() => new ReportData(["shelf"], null!));
    }

    // ---- Report.Render -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_arguments_of_a_report_are_not_null()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid();
        var options = new ReportOptions { Fonts = fonts };

        Assert.Equal("template", Assert.Throws<ArgumentNullException>(() => Report.Render(null!, NoRows(), options)).ParamName,
            StringComparer.Ordinal);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => Report.Render(template, null!, options)).ParamName, StringComparer.Ordinal);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => Report.Render(template, NoRows(), null!)).ParamName,
            StringComparer.Ordinal);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => Report.Render(template, NoRows(),
            new ReportOptions { Fonts = null! })).ParamName, StringComparer.Ordinal);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => Report.Render(template, NoRows(),
            options with { Parameters = null! })).ParamName, StringComparer.Ordinal);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => Report.Render(template, NoRows(),
            options with { DefaultFormat = null! })).ParamName, StringComparer.Ordinal);
    }

    [Fact]
    public void An_option_that_is_not_right_is_an_argument_error()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid();
        var options = new ReportOptions { Fonts = fonts };

        Assert.IsAssignableFrom<ArgumentException>(Record.Exception(() => Report.Render(template, NoRows(),
            options with { MissingGlyphs = (MissingGlyphBehavior)99 })));
        var decimals = Assert.Throws<ArgumentException>(() => Report.Render(template, NoRows(),
            options with { DefaultFormat = new ReportFormat { Decimals = 11 } }));
        var pattern = Assert.Throws<ArgumentException>(() => Report.Render(template, NoRows(),
            options with { DefaultFormat = new ReportFormat { DatePattern = "%" } }));
        Assert.Contains("Decimals", decimals.Message, StringComparison.Ordinal);
        Assert.Contains("DatePattern", pattern.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_format_that_is_wrong_in_two_ways_tells_both()
    {
        using var fonts = TestFonts.Collection();
        var options = new ReportOptions { Fonts = fonts, DefaultFormat = new ReportFormat { Decimals = 11, DatePattern = "%" } };

        var exception = Assert.Throws<ArgumentException>(() => Report.Render(TemplateSamples.Valid(), NoRows(), options));

        Assert.Contains("Decimals", exception.Message, StringComparison.Ordinal);
        Assert.Contains("DatePattern", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_options_are_looked_at_before_the_template()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with { MarginLeft = Length.Mm(-1) };

        var exception = Record.Exception(() => Report.Render(template, NoRows(), new ReportOptions { Fonts = fonts,
            MissingGlyphs = (MissingGlyphBehavior)99 }));

        Assert.IsNotType<ReportTemplateException>(exception);
        Assert.IsAssignableFrom<ArgumentException>(exception);
    }

    [Fact]
    public void Rows_are_not_read_when_the_template_is_invalid()
    {
        using var fonts = TestFonts.Collection();
        var rows = new ExplodingRows();
        var data = new ReportData(["shelf", "title", "price", "published"], rows);
        var template = TemplateSamples.Valid() with { MarginLeft = Length.Mm(-1) };

        var exception = Assert.Throws<ReportTemplateException>(() => Report.Render(template, data, new ReportOptions { Fonts = fonts }));

        Assert.False(rows.Read);
        OrdinalAssert.Equal(["MarginLeft"], exception.Errors.Select(e => e.Path));
    }

    [Fact]
    public void A_template_that_is_not_right_is_reported_whole()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with { PageSize = default, MarginLeft = Length.Mm(-1), MarginTop = Length.Mm(-1),
            MarginRight = Length.Mm(-1), MarginBottom = Length.Mm(-1) };
        template = template with { Groups = [null!], Sorting = [null!] };

        var exception = Assert.Throws<ReportTemplateException>(() => Report.Render(template, NoRows(), new ReportOptions { Fonts = fonts }));

        OrdinalAssert.Equal(["PageSize", "MarginLeft", "MarginTop", "MarginRight", "MarginBottom", "Groups[0]", "Sorting[0]"],
            exception.Errors.Select(e => e.Path));
        Assert.Throws<NotSupportedException>(() => ((IList<ReportTemplateError>)exception.Errors).Add(new ReportTemplateError("x", "y")));
    }

    [Fact]
    public void The_message_of_the_exception_has_the_number_of_errors_and_the_first_of_them()
    {
        using var fonts = TestFonts.Collection();
        var template = TemplateSamples.Valid() with { PageSize = default, MarginLeft = Length.Mm(-1), MarginTop = Length.Mm(-1),
            MarginRight = Length.Mm(-1), MarginBottom = Length.Mm(-1) };
        template = template with { Groups = [null!], Sorting = [null!] };

        var message = Assert.Throws<ReportTemplateException>(() => Report.Render(template, NoRows(), new ReportOptions { Fonts = fonts })).Message;

        Assert.Contains("7 error(s)", message, StringComparison.Ordinal);
        Assert.Contains("PageSize: ", message, StringComparison.Ordinal);
        Assert.Contains("MarginBottom: ", message, StringComparison.Ordinal);
        Assert.Contains("(and 2 more; see Errors)", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Sorting[0]", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_template_that_is_right_goes_on_to_the_making_of_the_report()
    {
        using var fonts = TestFonts.Collection();

        // The template is right, so the report is made: a document, with the one page that a report with no row has.
        var result = Report.Render(TemplateSamples.Valid(), NoRows(), new ReportOptions { Fonts = fonts });

        Assert.Single(result.Document.Pages);
    }

    [Fact]
    public void The_fonts_of_the_options_are_the_fonts_that_the_template_is_checked_with()
    {
        using var fonts = TestCollections.Of("NotoSans-Bold.ttf");
        var template = TemplateSamples.EditElement<ColumnElement>(
            TemplateSamples.Valid(),
            TemplateSamples.Detail,
            0,
            e => e with { Style = TemplateSamples.Style() with { FontFamily = "Some Other Family" } });

        var exception = Assert.Throws<ReportTemplateException>(() => Report.Render(template, NoRows(), new ReportOptions { Fonts = fonts }));

        Assert.Contains(exception.Errors, error => string.Equals(error.Path, "Sections[3].Elements[0]", StringComparison.Ordinal));
    }

    // ---- the other types -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_exception_of_the_data_has_the_row_and_the_column()
    {
        var one = new ReportDataException("A row is short.", 4, "price");
        var other = new ReportDataException("The data has a problem.", null, null);

        Assert.Equal(4, one.RowIndex);
        Assert.Equal("price", one.Column, StringComparer.Ordinal);
        Assert.Equal("A row is short.", one.Message, StringComparer.Ordinal);
        Assert.Null(other.RowIndex);
        Assert.Null(other.Column);
    }

    [Fact]
    public void A_result_has_the_document_and_the_warnings_that_it_was_made_with()
    {
        using var fonts = TestFonts.Collection();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var warnings = new[] { new ReportWarning(ReportWarningKind.MissingColumn, "Sections[3].Elements[0]", "title", 2,
            "The column is not in the data.") };

        var result = new ReportResult(document, warnings);

        Assert.Same(document, result.Document);
        Assert.Same(warnings, result.Warnings);
        Assert.Equal(new ReportWarning(ReportWarningKind.MissingColumn, "Sections[3].Elements[0]", "title", 2, "The column is not in the data."),
            result.Warnings[0]);
    }
}
