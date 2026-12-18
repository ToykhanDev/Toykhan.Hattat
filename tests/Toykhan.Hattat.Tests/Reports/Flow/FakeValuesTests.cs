using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class FakeValuesTests
{
    private static readonly StaticTextElement Fixed = new()
    {
        Text = "Orders",
        Width = Length.Mm(50),
        Height = Length.Mm(5),
        Style = new TextStyle { FontFamily = "Test", Size = 10 },
    };

    private static readonly ColumnElement Title = new()
    {
        Column = "title",
        Width = Length.Mm(50),
        Height = Length.Mm(5),
        Style = new TextStyle { FontFamily = "Test", Size = 10 },
    };

    private static readonly ImageElement Cover = new() { Width = Length.Mm(10), Height = Length.Mm(10), Column = "cover" };

    [Fact]
    public void A_text_that_is_told_is_given_and_one_that_is_not_is_the_path_and_the_row_or_the_text_of_a_static_element()
    {
        var values = new FakeValues();
        values.Texts["Sections[3].Elements[0]"] = "Atlas";

        OrdinalAssert.Equal(["Atlas"], [values.GetText(Title, "Sections[3].Elements[0]", 4, 4, 4)]);
        OrdinalAssert.Equal(["Sections[3].Elements[1]@4"], [values.GetText(Title, "Sections[3].Elements[1]", 4, 4, 4)]);
        OrdinalAssert.Equal(["Orders"], [values.GetText(Fixed, "Sections[1].Elements[0]", -1, 0, -1)]);
    }

    [Fact]
    public void A_function_gives_the_text_of_the_elements_that_are_not_told_and_its_null_is_the_default()
    {
        var values = new FakeValues { TextFor = ask => ask.Element is ColumnElement column ? $"{column.Column}#{ask.ValueRow}" : null };

        OrdinalAssert.Equal(["title#7"], [values.GetText(Title, "p", 7, 0, 9)]);
        OrdinalAssert.Equal(["Orders"], [values.GetText(Fixed, "q", 7, 0, 9)]);
    }

    [Fact]
    public void A_page_number_is_not_asked_for()
    {
        var values = new FakeValues();
        var page = new PageNumberElement { Width = Length.Mm(10), Height = Length.Mm(5), Style = new TextStyle { FontFamily = "Test", Size = 10 } };

        Assert.Throws<InvalidOperationException>(() => values.GetText(page, "Sections[6].Elements[1]", 0, 0, 0));
        Assert.Empty(values.TextAsks);
    }

    [Fact]
    public void The_key_of_an_image_is_what_is_told_or_the_key_of_the_element_or_nothing()
    {
        var values = new FakeValues();
        values.Keys["a"] = "cover-01";
        values.Keys["b"] = null;
        var fixedKey = Cover with { Key = "cover-09", Column = null };

        OrdinalAssert.Equal(["cover-01"], [values.GetImageKey(Cover, "a", 0)]);
        Assert.Null(values.GetImageKey(fixedKey, "b", 0));
        OrdinalAssert.Equal(["cover-09"], [values.GetImageKey(fixedKey, "c", 0)]);
        Assert.Null(values.GetImageKey(Cover, "d", 0));
    }

    [Fact]
    public void A_function_gives_the_key_of_the_elements_that_are_not_told_and_what_is_told_is_before_it()
    {
        var values = new FakeValues { KeyFor = ask => ask.ValueRow < 0 ? null : $"cover-{ask.ValueRow}" };
        values.Keys["a"] = "told";

        OrdinalAssert.Equal(["told"], [values.GetImageKey(Cover, "a", 3)]);
        OrdinalAssert.Equal(["cover-3"], [values.GetImageKey(Cover, "b", 3)]);
        Assert.Null(values.GetImageKey(Cover, "c", -1));
        OrdinalAssert.Equal(["cover-09"], [values.GetImageKey(Cover with { Key = "cover-09" }, "d", -1)]);
    }

    [Fact]
    public void What_was_asked_is_kept_in_the_order_in_which_it_came_with_the_row_and_the_range()
    {
        var values = new FakeValues();

        values.GetText(Title, "Sections[3].Elements[0]", 4, 4, 4);
        values.GetImageKey(Cover, "Sections[3].Elements[3]", 4);
        values.GetText(Fixed, "Sections[1].Elements[0]", -1, 0, -1);

        OrdinalAssert.Equal(
            [
                "text Sections[3].Elements[0] row 4 of 4..4",
                "image Sections[3].Elements[3] row 4",
                "text Sections[1].Elements[0] row -1 of 0..-1",
            ],
            values.Asked());
        Assert.Equal(2, values.TextAsks.Count);
        Assert.Single(values.KeyAsks);
    }
}
