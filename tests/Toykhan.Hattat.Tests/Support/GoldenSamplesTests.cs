namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// What the samples of the golden files are made of, where the files do not say it themselves. A golden file keeps what the code gives for a sample; it does not know why the sample was chosen, and a sample whose text is
/// changed (to another theme, say) may stop being the case that it was chosen for, with every golden file written again and every test green. These tests keep the cases.
/// </summary>
public class GoldenSamplesTests
{
    // The samples of the text layout that are cut with an ellipsis, with the way that each is cut. A cut after a whole word leaves the text before the mark as it was in the line; a cut inside a word does not: what is kept
    // of the word is shaped with the mark after it, in the form that a letter has at the end of a word (Arabic) and with the pairs that are parted by the cut (the digits of a number are one word, and so are the letters).
    // The golden files keep a cut of each way, on every system, only if the samples are cut so.
    private static readonly (string Name, bool InsideAWord)[] CutSamples = [("ellipsis", false), ("ellipsis-rtl", true), ("no-wrap", true)];

    [Fact]
    public void The_samples_of_the_text_layout_that_are_cut_are_cut_inside_a_word_in_two_and_after_a_whole_word_in_one()
    {
        using var fonts = TestCollections.LatinArabicCjk();
        var samples = GoldenTextLayout.LayOut(fonts);

        // No other sample is cut.
        OrdinalAssert.Equal(CutSamples.Select(sample => sample.Name).Order(StringComparer.Ordinal), samples.Where(sample => sample.Layout.IsTruncated).Select(sample => sample.Name).Order(StringComparer.Ordinal));
        foreach (var (name, insideAWord) in CutSamples)
        {
            var (_, text, layout) = samples.Single(sample => sample.Name == name);
            var end = KeptEnd(layout, Assert.Single(CutLines(layout)));

            Assert.True(
                InsideAWord(text, end) == insideAWord,
                $"The sample {name} is cut after \"{text[..end]}\" and before \"{text[end..]}\", and the golden file is to keep a cut {(insideAWord ? "inside a word" : "after a whole word")}: change the width of the sample or its text.");
        }
    }

    [Fact]
    public void The_box_of_the_sample_document_that_is_cut_is_cut_inside_a_word()
    {
        using var fonts = TestFonts.Collection();
        var (_, regions) = SampleDocument.BuildWithRegions(fonts);
        var layout = regions.Single(region => region.Name == "ellipsis").Layout!;

        Assert.True(layout.IsTruncated);
        var end = KeptEnd(layout, Assert.Single(CutLines(layout)));
        Assert.True(
            InsideAWord(layout.Text, end),
            $"The box that is cut is cut after \"{layout.Text[..end]}\" and before \"{layout.Text[end..]}\"; the golden display list and the golden image are to keep a cut inside a word: change the text of the box (SampleDocument.LongEnglish).");
    }

    // The font of the test has five ideographs that the tests may draw: the four that it has besides are those of the words of the first drafts, which no file may have (see SampleDataTests). A text that has the
    // same ideograph twice side by side is one in which the glyphs of the two cannot be told apart, nor can their places be swapped or their order be told from another, as long as the glyphs alone are looked at: so
    // the texts that are made of them use all five and never the same one twice in a row.
    [Fact]
    public void The_chinese_texts_use_the_five_ideographs_of_the_font_and_never_the_same_one_twice_in_a_row()
    {
        int[] ideographs = [0x4E0A, 0x4E2D, 0x5355, 0x6587, 0x7269];
        foreach (var text in new[] { TestText.Chinese, TestText.CjkParagraph })
        {
            Assert.Equal(ideographs, text.Where(char.IsLetter).Distinct().Select(character => (int)character).Order());
            for (var i = 0; i + 1 < text.Length; i++)
            {
                Assert.True(text[i] != text[i + 1], $"\"{text}\" has the same ideograph twice in a row, at {i}.");
            }
        }
    }

    // The lines of a layout that are cut: the ones that have the mark, which is a fragment that has no text of the source.
    private static IEnumerable<int> CutLines(TextLayout layout) =>
        Enumerable.Range(0, layout.LineCount).Where(line => layout.LayoutLines[line].Fragments.Any(fragment => fragment.TextLength == 0));

    // Where the text that is kept of a line ends, in the text of the layout (the logical end, which is at the left of a line that goes from right to left).
    private static int KeptEnd(TextLayout layout, int line) => layout.Lines[line].TextStart + layout.Lines[line].TextLength;

    // Whether the end of the text that is kept is between two characters of a word (or of a number): a letter or a digit on both sides of it.
    private static bool InsideAWord(string text, int end) => end > 0 && end < text.Length && char.IsLetterOrDigit(text[end - 1]) && char.IsLetterOrDigit(text[end]);
}
