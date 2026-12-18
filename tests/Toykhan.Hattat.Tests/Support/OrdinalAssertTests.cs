using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The tests of <see cref="OrdinalAssert"/>. What they show first is that xUnit (2.9.3) does not do what the helper does: its assertions on
/// collections of strings other than arrays take two strings as equal where a comparison by the culture finds no difference, and the helper takes
/// them as different.
/// </summary>
public class OrdinalAssertTests
{
    [Fact]
    public void Equal_accepts_the_same_strings_in_any_kind_of_collection()
    {
        string?[] array = ["one", "tw\u0001o", null, "", "\U00000627\U00000644"];
        IReadOnlyList<string?> readOnly = new List<string?>(array);

        OrdinalAssert.Equal(array, array);
        OrdinalAssert.Equal(array, array.ToList());
        OrdinalAssert.Equal(array, array.Select(text => text));
        OrdinalAssert.Equal(readOnly, array);
        OrdinalAssert.Equal(array.OrderBy(text => text, StringComparer.Ordinal), array.OrderBy(text => text, StringComparer.Ordinal));
        OrdinalAssert.Equal(["one", "tw\u0001o", null, "", "\U00000627\U00000644"], readOnly);
        OrdinalAssert.Equal([], Array.Empty<string>());
        OrdinalAssert.Equal(null, null);
    }

    // Each pair is one that a comparison by the culture counts as equal (the xUnit assertion on collections of strings does it), and that is not equal
    // for a test of what a library writes: a character that is not drawn is a difference. In order: a control character, the NUL, the zero width space,
    // the zero width joiner, the soft hyphen, the right-to-left mark, and a letter with an accent written as one character and as the letter and its
    // combining accent.
    [Theory]
    [InlineData("ab", "a\u0001b")]
    [InlineData("ab", "a\u0000b")]
    [InlineData("ab", "a\U0000200Bb")]
    [InlineData("ab", "a\U0000200Db")]
    [InlineData("ab", "a\U000000ADb")]
    [InlineData("ab", "a\U0000200Fb")]
    [InlineData("\U000000E9", "e\U00000301")]
    public void Equal_tells_apart_strings_that_a_comparison_by_the_culture_counts_as_equal(string one, string other)
    {
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal([one], new List<string> { other }));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal(new List<string> { other }, [one]));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["same", one], new[] { "same", other }));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["same", one], new[] { "same", other }.Select(text => text)));
    }

    [Fact]
    public void Equal_names_the_index_of_the_string_and_the_code_points_where_it_differs()
    {
        var failure = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["same", "ab"], new[] { "same", "a\u0001b" }));

        Assert.Contains("index 1", failure.Message, StringComparison.Ordinal);
        Assert.Contains("\"ab\"", failure.Message, StringComparison.Ordinal);
        Assert.Contains("\"a\\u0001b\"", failure.Message, StringComparison.Ordinal);
        Assert.Contains("expected U+0062", failure.Message, StringComparison.Ordinal);
        Assert.Contains("actual U+0001", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Equal_names_a_character_outside_the_Basic_Multilingual_Plane_by_its_one_code_point()
    {
        var failure = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["a\U0001F600"], new[] { "a\U0001F601" }));

        Assert.Contains("expected U+1F600", failure.Message, StringComparison.Ordinal);
        Assert.Contains("actual U+1F601", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("D83D", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Equal_names_the_end_of_a_string_that_is_shorter()
    {
        var failure = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["abc"], new[] { "ab" }));

        Assert.Contains("expected U+0063", failure.Message, StringComparison.Ordinal);
        Assert.Contains("actual the end of the string", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Equal_reports_collections_of_different_lengths()
    {
        var shorter = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["a", "b", "c"], new[] { "a", "b" }));
        var longer = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["a", "b"], new[] { "a", "b", "c" }));
        var empty = Assert.Throws<XunitException>(() => OrdinalAssert.Equal([], new[] { "a" }));

        Assert.Contains("expected 3, actual 2", shorter.Message, StringComparison.Ordinal);
        Assert.Contains("expected 2, actual 3", longer.Message, StringComparison.Ordinal);
        Assert.Contains("expected 0, actual 1", empty.Message, StringComparison.Ordinal);
        Assert.Contains("[\"a\", \"b\", \"c\"]", shorter.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Equal_tells_a_null_string_from_an_empty_one_and_a_null_collection_from_an_empty_one()
    {
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal([null], [""]));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal([""], [null]));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal(null, []));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal([], null));
        Assert.Throws<XunitException>(() => OrdinalAssert.Equal(null, [null]));
    }

    [Fact]
    public void Equal_writes_what_the_eye_cannot_tell_as_a_code_point_and_leaves_letters_as_they_are()
    {
        var failure = Assert.Throws<XunitException>(() => OrdinalAssert.Equal(["\U00000627\U00000644 \U00004E2D e\U00000301 \U0000200B\"\\"], new[] { "x" }));

        // The Arabic and the Chinese letters stay as they are; the combining accent and the zero width space are written as code points; the quote
        // and the backslash are escaped.
        Assert.Contains("\"\U00000627\U00000644 \U00004E2D e\\u0301 \\u200B\\\"\\\\\"", failure.Message, StringComparison.Ordinal);
    }
}
