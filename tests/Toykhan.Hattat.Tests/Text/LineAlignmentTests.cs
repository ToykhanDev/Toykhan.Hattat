using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Text.Layout;

namespace Toykhan.Hattat.Tests.Text;

/// <summary>
/// LineAlignment moves a line that was made without a width into a width: where text layout aligns a line that LineBuilder
/// did not align (a paragraph that is not wrapped, a line that is cut). What the position must be is worked out here from the
/// rules of the task; and the result is compared with what LineBuilder gives when it is told the width itself.
/// </summary>
public class LineAlignmentTests
{
    private const double Size = 12;

    private static readonly TextAlign[] Alignments = [TextAlign.Start, TextAlign.End, TextAlign.Left, TextAlign.Right, TextAlign.Center];

    private static TextStyle StyleOf() => new() { FontFamily = TestCollections.LatinFamily, Size = Size };

    // The line of the text as LineBuilder makes it for a width (int.MaxValue: for none), and the paragraph it is of.
    private static LayoutLine Line(FontCollection fonts, string text, int width, TextAlign align, out bool rightToLeft)
    {
        var style = StyleOf();
        var paragraph = ShapedParagraph.Shape(text, 0, text.Length, style, TextDirection.Auto, fonts.Matcher, MissingGlyphBehavior.ThrowException, []);
        rightToLeft = (paragraph.Bidi.ParagraphLevel & 1) != 0;
        return Assert.Single(LineBuilder.Build(paragraph, text, style, width, align, fonts.Matcher, MissingGlyphBehavior.ThrowException, []));
    }

    private static (int Start, int Length, int Level, int X, int Advance)[] Positions(LayoutLine line) =>
        line.Fragments.Select(fragment => (fragment.TextStart, fragment.TextLength, (int)fragment.Level, fragment.XFixed, fragment.AdvanceFixed)).ToArray();

    // What a line that is as wide as w, aligned at the edge that the alignment and the direction give, has as the left end of its letters.
    private static long InkLeft(int widthFixed, int lineWidth, TextAlign align, bool rightToLeft)
    {
        var edge = align switch
        {
            TextAlign.Start => rightToLeft ? TextAlign.Right : TextAlign.Left,
            TextAlign.End => rightToLeft ? TextAlign.Left : TextAlign.Right,
            _ => align,
        };
        long free = (long)widthFixed - lineWidth;
        return edge switch
        {
            TextAlign.Right => free,
            TextAlign.Center => (long)Math.Floor(free / 2.0),
            _ => 0,
        };
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("Mersin Port")]
    [InlineData("شركة النور")]
    [InlineData("Consignee شركة النور Trading 123")]
    [InlineData("alpha   ")]
    public void A_line_that_is_moved_is_where_LineBuilder_puts_it_when_it_is_given_the_width(string text)
    {
        using var fonts = TestCollections.LatinArabic();
        foreach (var align in Alignments)
        {
            // The width is more than the line: the line is not wrapped, so that both ways make the one line.
            var plain = Line(fonts, text, int.MaxValue, align, out var rightToLeft);
            foreach (var width in new[] { plain.WidthFixed, plain.WidthFixed + 1, plain.WidthFixed + 1001, 200 * 64, 331 * 64 + 17 })
            {
                var expected = Line(fonts, text, width, align, out _);
                var moved = LineAlignment.Align(plain, width, align, rightToLeft);

                Assert.Equal(Positions(expected), Positions(moved));
                Assert.Equal((expected.TextStart, expected.TextLength, expected.WidthFixed, expected.TrailingWhitespaceFixed, expected.EndsWithMandatoryBreak),
                    (moved.TextStart, moved.TextLength, moved.WidthFixed, moved.TrailingWhitespaceFixed, moved.EndsWithMandatoryBreak));
            }
        }
    }

    [Theory]
    [InlineData("abc", false)]
    [InlineData("شركة", true)]
    public void The_letters_start_where_the_alignment_and_the_direction_say(string text, bool rightToLeft)
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, text, int.MaxValue, TextAlign.Start, out var isRightToLeft);
        Assert.Equal(rightToLeft, isRightToLeft);

        const int width = 100 * 64;
        foreach (var align in Alignments)
        {
            var moved = LineAlignment.Align(plain, width, align, rightToLeft);

            // The letters of the line start after the spaces that hang, which are at its left in a right-to-left line; there are none here.
            Assert.Equal(0, plain.TrailingWhitespaceFixed);
            Assert.Equal(InkLeft(width, plain.WidthFixed, align, rightToLeft), moved.Fragments.Min(fragment => (long)fragment.XFixed));
        }
    }

    [Fact]
    public void Hanging_spaces_stay_outside_the_letters()
    {
        using var fonts = TestCollections.LatinArabic();
        const int width = 300 * 64;

        // Left to right: the spaces are at the right of the letters, which start at 0 for the left edge.
        var latin = Line(fonts, "alpha   ", int.MaxValue, TextAlign.Left, out var ltr);
        Assert.False(ltr);
        Assert.True(latin.TrailingWhitespaceFixed > 0);
        Assert.Equal(0, LineAlignment.Align(latin, width, TextAlign.Left, false).Fragments[0].XFixed);
        var right = LineAlignment.Align(latin, width, TextAlign.Right, false);
        Assert.Equal((long)width + latin.TrailingWhitespaceFixed, right.Fragments.Max(fragment => fragment.XFixed + (long)fragment.AdvanceFixed));

        // Right to left: the spaces are at the left, so the first fragment starts before the letters, and before the edge for the left edge.
        var arabic = Line(fonts, "شركة   ", int.MaxValue, TextAlign.Left, out var rtl);
        Assert.True(rtl);
        Assert.True(arabic.TrailingWhitespaceFixed > 0);
        Assert.Equal(-arabic.TrailingWhitespaceFixed, LineAlignment.Align(arabic, width, TextAlign.Left, true).Fragments.Min(fragment => fragment.XFixed));
        var flush = LineAlignment.Align(arabic, width, TextAlign.Right, true);
        Assert.Equal(width, flush.Fragments.Max(fragment => fragment.XFixed + (long)fragment.AdvanceFixed));
    }

    [Fact]
    public void A_line_wider_than_the_width_moves_to_the_left_of_the_edge_it_is_aligned_to_and_rounds_down()
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, "Mersin Port", int.MaxValue, TextAlign.Left, out _);
        var width = plain.WidthFixed - 101; // the line is 101 too wide: the free space is -101

        Assert.Equal(0, LineAlignment.Align(plain, width, TextAlign.Left, false).Fragments[0].XFixed);
        Assert.Equal(-101, LineAlignment.Align(plain, width, TextAlign.Right, false).Fragments[0].XFixed);
        Assert.Equal(-51, LineAlignment.Align(plain, width, TextAlign.Center, false).Fragments[0].XFixed); // -101 / 2 is -50.5: down is -51
        Assert.Equal(-50, LineAlignment.Align(plain, width + 1, TextAlign.Center, false).Fragments[0].XFixed); // -100 / 2
    }

    [Fact]
    public void No_width_moves_nothing_and_gives_the_same_line_back()
    {
        using var fonts = TestCollections.LatinArabic();
        foreach (var text in new[] { "abc", "شركة" })
        {
            var plain = Line(fonts, text, int.MaxValue, TextAlign.Start, out var rightToLeft);
            foreach (var align in Alignments)
            {
                Assert.Same(plain, LineAlignment.Align(plain, int.MaxValue, align, rightToLeft));
            }
        }
    }

    [Fact]
    public void A_line_that_is_not_moved_is_the_same_object()
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, "Mersin", int.MaxValue, TextAlign.Left, out _);

        Assert.Same(plain, LineAlignment.Align(plain, 500 * 64, TextAlign.Left, false));
        Assert.Same(plain, LineAlignment.Align(plain, 500 * 64, TextAlign.Start, false));
        Assert.Same(plain, LineAlignment.Align(plain, plain.WidthFixed, TextAlign.Right, false)); // no space is left
        Assert.Same(plain, LineAlignment.Align(plain, plain.WidthFixed + 1, TextAlign.Center, false)); // half of 1 is 0
    }

    [Fact]
    public void Positions_do_not_overflow()
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, "Mersin Port", int.MaxValue, TextAlign.Left, out _);

        var moved = LineAlignment.Align(plain, int.MaxValue - 1, TextAlign.Right, false);
        Assert.Equal(int.MaxValue - 1 - plain.WidthFixed, moved.Fragments[0].XFixed);

        // Moved twice, the position would be more than an int holds; it stops at the largest number, and at the smallest on the other side.
        Assert.Equal(int.MaxValue, LineAlignment.Align(moved, int.MaxValue - 1, TextAlign.Right, false).Fragments[0].XFixed);
        Assert.Equal(int.MinValue, LineAlignment.Align(plain, int.MinValue, TextAlign.Right, false).Fragments[0].XFixed);
    }

    [Fact]
    public void Only_the_positions_change()
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, "Consignee شركة النور Trading 123", int.MaxValue, TextAlign.Start, out _);

        var moved = LineAlignment.Align(plain, 777 * 64, TextAlign.Center, false);

        Assert.Equal(plain.Fragments.Count, moved.Fragments.Count);
        for (var i = 0; i < plain.Fragments.Count; i++)
        {
            Assert.Same(plain.Fragments[i].Run, moved.Fragments[i].Run);
            Assert.Equal(
                (plain.Fragments[i].TextStart, plain.Fragments[i].TextLength, plain.Fragments[i].Level, plain.Fragments[i].AdvanceFixed),
                (moved.Fragments[i].TextStart, moved.Fragments[i].TextLength, moved.Fragments[i].Level, moved.Fragments[i].AdvanceFixed));
        }

        Assert.NotEqual(plain.Fragments[0].XFixed, moved.Fragments[0].XFixed);
    }

    [Fact]
    public void Invalid_arguments()
    {
        using var fonts = TestCollections.LatinArabic();
        var plain = Line(fonts, "abc", int.MaxValue, TextAlign.Start, out _);

        Assert.Throws<ArgumentNullException>(() => LineAlignment.Align(null!, 100, TextAlign.Start, false));
        Assert.Equal("align", Assert.Throws<ArgumentOutOfRangeException>(() => LineAlignment.Align(plain, 100, (TextAlign)99, false)).ParamName);
        Assert.Equal("align", Assert.Throws<ArgumentOutOfRangeException>(() => LineAlignment.Align(plain, int.MaxValue, (TextAlign)(-1), false)).ParamName);
    }
}
