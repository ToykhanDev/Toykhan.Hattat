using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// What a box of text that a height cuts costs. The height is that of a few lines and the text may be as long as a book, in many paragraphs: the box
/// lays out the paragraphs that hold the lines that it prints, as a box that MaxLines cuts does, and finds the height of a line with a layout of one
/// line, not with a layout of all of the text. The paragraphs after the one that holds its last printed line are neither laid out nor gone through,
/// not even to find where they end, so that what a box costs does not depend on how many paragraphs come after that one. The paragraph that holds the
/// last printed line is laid out whole, all of its lines, of which the box keeps the first ones: a text that is one paragraph, with no line end in
/// it, is laid out whole though the box prints three lines of it, and what such a box costs does depend on the length of the text. To stop at the
/// line and not at the paragraph is a candidate for version 0.2.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class DocumentTimeTests
{
    private static readonly TextStyle Style = new() { FontFamily = TestCollections.LatinFamily, Size = 12 };

    // Paragraphs of 47 characters each, so that a text of any length is that many paragraphs of a line or two in a box of 200 pt.
    private static string Make(int size) =>
        string.Concat(Enumerable.Repeat("Book Corner 24.300 pp, AVATAR To fi ffi waffle\n", (size / 47) + 1))[..size];

    private static TextBox BoxOf(string text, Length height) => new() { Width = Length.Pt(200), Height = height, Text = text, Style = Style };

    private static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The least of three runs, as a run may allocate what the work does not cost, and the next one does not: the page makes room for one more entry
    // now and then, and the shared pool of arrays, which the line breaker rents from for a paragraph of more than 256 code units, lets go of its
    // arrays at a collection of generation 2 when the memory load of the machine is high, so that the run that rents next allocates the array
    // again. The run that none of it touches is the one that counts.
    private static long LeastAllocated(Action work)
    {
        var least = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            least = Math.Min(least, Allocated(work));
        }

        return least;
    }

    // The work of a layout is in what it allocates (the arrays of the glyphs, the lines and the clusters of each paragraph), and that does not
    // vary with the speed of the machine, which the time of a short run does. The text has about 2,000 paragraphs; the box has room for three lines.
    [Fact]
    public void A_box_that_a_height_cuts_does_not_lay_out_the_paragraphs_that_it_cuts_off()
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
        var cut = LeastAllocated(() => page.AddText(box));

        // What is left to the cut box is its own lines: the paragraphs after them are not laid out, and where they end is not looked for.
        Assert.True(cut * 20 < whole, $"The box that a height cuts allocated {cut:N0} bytes at the least of three runs and a layout of all of its text {whole:N0}: not a twentieth of it.");
    }

    // What a box that a height cuts allocates is the same for any number of paragraphs that it cuts off: the same box, in a text of 10,000 characters
    // (about 200 paragraphs) and in one of a million (about 21,000), lays out the same lines, finds where the same paragraphs end, and has nothing to
    // do with the paragraphs after them. The limit of the difference, 4 KB, leaves room for what a run may allocate that is not the box. A box that
    // goes through its text to find where the paragraphs end, as one that broke all of the text into lines for it did (a byte for each character, in
    // each of its two layouts), is 2 MB apart.
    //
    // This is so for the paragraphs after the last printed line, and not for any text: the paragraph that holds the last printed line is laid out
    // whole, all of its lines, and the box keeps the first ones. The paragraphs of Make are of 47 characters each, so that the one that is laid out
    // whole is a line or two; a text of a million characters that has no line end in it is one paragraph, and is laid out whole though the box prints
    // three lines of it (about 350 MB and a second, where Make's text of the same length takes 71 KB and half a millisecond). To stop at the line and
    // not at the paragraph is a candidate for version 0.2.
    [Fact]
    public void A_box_that_a_height_cuts_allocates_the_same_for_any_number_of_paragraphs_that_it_cuts_off()
    {
        using var fonts = TestFonts.Collection();
        var height = TextLayout.Create("X", Style, fonts).Lines[0].Height * 3.5;
        var page = new Document(new DocumentOptions { Fonts = fonts }).AddPage(PageSize.A4, Length.Mm(10));
        var shortBox = BoxOf(Make(10_000), height);
        var longBox = BoxOf(Make(1_000_000), height);

        // Each once before, so that what is made at the first call (tables, code that is compiled) is not counted.
        Assert.Equal(3, page.AddText(shortBox).LineCount);
        Assert.Equal(3, page.AddText(longBox).LineCount);

        var small = LeastAllocated(() => page.AddText(shortBox));
        var large = LeastAllocated(() => page.AddText(longBox));

        Assert.True(
            Math.Abs(large - small) < 4_096,
            $"The box that a height cuts allocated {small:N0} bytes for a text of 10,000 characters and {large:N0} bytes for one of 1,000,000 " +
            "(the least of three runs of each): 4 KB or more apart, so what the box does depends on the length of the text that it cuts off.");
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

    // What a box that a height cuts costs in time does not depend on the number of paragraphs that it cuts off: the same box, in a text of 10,000
    // characters and in one of a million (paragraphs of 47 characters each, as Make makes them), takes as long. The test above lets a time through
    // that grows in step with the text (it is a test of linear time, and so is the one before it, which sees only what is allocated), so a box that
    // goes through all of its text to find where the paragraphs end would pass both if it went through the text with an array that it rents from the
    // shared pool of arrays, as one that broke the whole text into lines for it did (at about 80 ms for a million characters: it allocates nothing
    // after the first call, which the test of the allocation does not count). This is the test of the time of such a box: the limit of the ratio is
    // 5, and the time of the large run is held up to the noise floor of 5 ms for it, so that the box has to take less than 25 ms (it takes about half
    // a millisecond). As in the test of the allocation, it is the paragraphs after the last printed line that the time does not depend on: the
    // paragraph that holds it is laid out whole, so the time of a box does depend on the length of that paragraph (a candidate for version 0.2:
    // to stop at the line).
    [Fact]
    public void The_time_of_a_box_that_a_height_cuts_does_not_depend_on_the_number_of_paragraphs_that_it_cuts_off()
    {
        using var fonts = TestFonts.Collection();
        var height = TextLayout.Create("X", Style, fonts).Lines[0].Height * 3.5;

        int Work(string text)
        {
            var layout = new Document(new DocumentOptions { Fonts = fonts }).AddPage(PageSize.A4, Length.Mm(10)).AddText(BoxOf(text, height));
            Assert.True(layout.IsTruncated);
            return layout.LineCount;
        }

        var result = LinearTime.AssertConstant("a box that a height cuts", 10_000, 1_000_000, Make, Work);

        Assert.Equal(3, result.Small);
        Assert.Equal(3, result.Large);
    }
}
