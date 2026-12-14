using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// What a box of text that a height cuts costs. The height is that of a few lines and the text may be as long as a book: the box lays out the
/// lines that it prints, as a box that MaxLines cuts does, and finds the height of a line with a layout of one line, not with a layout of all of
/// the text.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class DocumentTimeTests
{
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };

    // Paragraphs of 47 characters each, so that a text of any length is that many paragraphs of a line or two in a box of 200 pt.
    private static string Make(int size) =>
        string.Concat(Enumerable.Repeat("Mersin Port 24.300 kg, AVATAR To fi ffi waffle\n", (size / 47) + 1))[..size];

    private static TextBox BoxOf(string text, Length height) => new() { Width = Length.Pt(200), Height = height, Text = text, Style = Style };

    private static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The work of a layout is in what it allocates (the arrays of the glyphs, the lines and the clusters of each paragraph), and that does not
    // vary with the speed of the machine, which the time of a short run does. The text has about 2,000 paragraphs; the box has room for three lines.
    [Fact]
    public void A_box_that_a_height_cuts_does_not_lay_out_the_text_that_it_cuts_off()
    {
        using var fonts = TestFonts.Collection();
        var text = Make(100_000);
        var height = TextLayout.Create("X", Style, fonts).Lines[0].Height * 3.5;
        var page = new Document(new DocumentOptions { Fonts = fonts }).AddPage(PageSize.A4, Length.Mm(10));
        var box = BoxOf(text, height);
        var options = new TextLayoutOptions { MaxWidth = Length.Pt(200) };

        // Each once before, so that what is made at the first call (tables, code that is compiled) is not counted.
        Assert.Equal(3, page.AddText(box).LineCount);
        Assert.True(TextLayout.Create(text, Style, fonts, options).LineCount > 2_000);

        var whole = Allocated(() => TextLayout.Create(text, Style, fonts, options));
        var cut = Allocated(() => page.AddText(box));

        // What is left to the cut box is to find where the paragraphs of the whole text end (a byte for each character), and its own lines.
        Assert.True(cut * 20 < whole, $"The box that a height cuts allocated {cut:N0} bytes and a layout of all of its text {whole:N0}: not a twentieth of it.");
    }

    [Fact]
    public void The_time_of_a_box_that_a_height_cuts_grows_in_step_with_the_length_of_the_text()
    {
        using var fonts = TestFonts.Collection();
        var height = TextLayout.Create("X", Style, fonts).Lines[0].Height * 3.5;

        int Work(string text)
        {
            var layout = new Document(new DocumentOptions { Fonts = fonts }).AddPage(PageSize.A4, Length.Mm(10)).AddText(BoxOf(text, height));
            Assert.True(layout.IsTruncated);
            return layout.LineCount;
        }

        var result = LinearTime.AssertLinear("a box that a height cuts", 100_000, Make, Work);

        Assert.Equal(3, result.Large);
    }
}
