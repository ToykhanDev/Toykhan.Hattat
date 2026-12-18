using Xunit;

namespace Toykhan.Hattat.Tests.Documents;

public class PageSizeTests
{
    [Fact]
    public void A4_is_210_by_297_millimetres()
    {
        Assert.Equal(210d, PageSize.A4.Width.Millimetres, 9);
        Assert.Equal(297d, PageSize.A4.Height.Millimetres, 9);
    }

    [Fact]
    public void Other_ISO_sizes_have_the_standard_dimensions()
    {
        Assert.Equal(297d, PageSize.A3.Width.Millimetres, 9);
        Assert.Equal(420d, PageSize.A3.Height.Millimetres, 9);
        Assert.Equal(148d, PageSize.A5.Width.Millimetres, 9);
        Assert.Equal(210d, PageSize.A5.Height.Millimetres, 9);
    }

    [Fact]
    public void North_American_sizes_are_given_in_inches()
    {
        Assert.Equal(8.5d * 72d, PageSize.Letter.Width.Points, 9);
        Assert.Equal(11d * 72d, PageSize.Letter.Height.Points, 9);
        Assert.Equal(8.5d * 72d, PageSize.Legal.Width.Points, 9);
        Assert.Equal(14d * 72d, PageSize.Legal.Height.Points, 9);
    }

    [Fact]
    public void Landscape_puts_the_longer_side_in_the_width()
    {
        var landscape = PageSize.A4.Landscape();

        Assert.Equal(297d, landscape.Width.Millimetres, 9);
        Assert.Equal(210d, landscape.Height.Millimetres, 9);
    }

    [Fact]
    public void Portrait_puts_the_longer_side_in_the_height()
    {
        var portrait = PageSize.A4.Landscape().Portrait();

        Assert.Equal(PageSize.A4, portrait);
        Assert.Equal(PageSize.A4, PageSize.A4.Portrait());
    }

    [Fact]
    public void Landscape_is_idempotent()
    {
        Assert.Equal(PageSize.A4.Landscape(), PageSize.A4.Landscape().Landscape());
    }

    [Fact]
    public void A_square_page_stays_the_same()
    {
        var square = new PageSize(Length.Pt(300), Length.Pt(300));

        Assert.Equal(square, square.Landscape());
        Assert.Equal(square, square.Portrait());
    }

    [Fact]
    public void Constructor_keeps_the_given_sides()
    {
        var size = new PageSize(Length.Pt(100), Length.Pt(200));

        Assert.Equal(Length.Pt(100), size.Width);
        Assert.Equal(Length.Pt(200), size.Height);
    }

    [Fact]
    public void Constructor_accepts_the_largest_side()
    {
        var size = new PageSize(Length.Pt(14400), Length.Pt(14400));

        Assert.Equal(14400d, size.Width.Points);
    }

    [Fact]
    public void Equality_compares_both_sides()
    {
        var a = new PageSize(Length.Pt(100), Length.Pt(200));

        Assert.True(a == new PageSize(Length.Pt(100), Length.Pt(200)));
        Assert.True(a != new PageSize(Length.Pt(200), Length.Pt(100)));
        Assert.Equal(a.GetHashCode(), new PageSize(Length.Pt(100), Length.Pt(200)).GetHashCode());
        Assert.False(a.Equals((object)"100x200"));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-1, 100)]
    [InlineData(100, -1)]
    [InlineData(14401, 100)]
    [InlineData(100, 14401)]
    public void Constructor_rejects_sides_outside_the_range(double width, double height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageSize(Length.Pt(width), Length.Pt(height)));
    }

    [Fact]
    public void Default_page_size_is_not_a_valid_page()
    {
        // default(PageSize) has zero sides; it equals itself but no constructor produces it.
        Assert.Equal(default, default(PageSize));
        Assert.NotEqual(PageSize.A4, default);
    }
}
