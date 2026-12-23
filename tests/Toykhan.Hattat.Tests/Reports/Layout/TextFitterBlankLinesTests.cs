using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Reports.Layout.LayoutRig;

namespace Toykhan.Hattat.Tests.Reports.Layout;

/// <summary>
/// The lines at the end of a text that are blank (empty, white space, or only characters that print nothing, such as a zero width space):
/// when they are all that a box leaves out, nothing that can be seen is lost, so there is no ellipsis and no
/// <see cref="ReportWarningKind.TextCut"/>. It holds for the three limits (a box that cannot grow, the most lines of the element, and the room
/// of the body for a box that grows) and does not depend on the line end or on the direction of the text. A line that is lost and has a
/// visible character, and a line that is wider than its box, are cut as ever. A line of the text of these tests is 12 pt high, and a box of
/// 4.5 mm holds one of them.
/// </summary>
public sealed class TextFitterBlankLinesTests
{
    private const long Line = LineUnits;
    private const string Where = "Sections[3].Elements[1]";
    private const double OneLine = 4.5;
    private const double TwoLines = 8.5;

    // An Arabic word (marhaba) and another (shukran), written with escapes that the source keeps as they are.
    private const string Hello = "\U00000645\U00000631\U0000062D\U00000628\U00000627";
    private const string Thanks = "\U00000634\U00000643\U00000631\U00000627";

    // Whether a line of the layout ends with the mark of a cut: the fragment of the mark has no text of the source.
    private static bool HasEllipsis(TextLayout layout) => layout.LayoutLines.Any(line => line.Fragments.Any(fragment => fragment.TextLength == 0));

    private static PlacedText Fit(LayoutRig rig, ReportTextElement element, string text, bool canGrow, long share = 0) =>
        rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow), Where, shift: 0, share);

    private static void AssertNotCut(LayoutRig rig, TextLayout layout, int lines)
    {
        Assert.Equal(lines, layout.LineCount);
        Assert.False(HasEllipsis(layout), "no ellipsis");
        Assert.False(layout.IsTruncated);
        Assert.Empty(rig.Warnings.ToList());
    }

    private static void AssertCutOnce(LayoutRig rig, TextLayout layout, int lines)
    {
        Assert.Equal(lines, layout.LineCount);
        Assert.True(HasEllipsis(layout), "an ellipsis");
        Assert.True(layout.IsTruncated);
        var warning = Assert.Single(rig.Warnings.ToList());
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal(Where, warning.Path);
        Assert.Equal(1, warning.Count);
    }

    // ---- a box that cannot grow -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\v")]
    [InlineData("\f")]
    [InlineData("\U00000085")]
    [InlineData("\U00002028")]
    [InlineData("\U00002029")]
    public void Line_ends_after_the_last_line_that_is_printed_are_not_a_cut_whatever_the_line_end_is(string end)
    {
        using var rig = new LayoutRig();
        var text = "Raf 12" + end + end;

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        AssertNotCut(rig, layout, 1);
        Assert.StartsWith("Raf 12", LineText(layout, 0), StringComparison.Ordinal);
        Assert.Equal(0, placed.Growth);
    }

    [Theory]
    [InlineData("Raf 12\n   ")]
    [InlineData("Raf 12\n \t ")]
    [InlineData("Raf 12 \n  \n")]
    [InlineData("Raf 12\r\n\U000000A0\U00003000")]
    [InlineData("Raf 12\n\n\n\n\n")]
    public void A_line_end_and_spaces_after_the_last_printed_line_are_blank_lines_and_not_a_cut(string text)
    {
        using var rig = new LayoutRig();

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Theory]
    [InlineData("Raf 12\n\nRaf 13")]
    [InlineData("Raf 12\n\nRaf 13\n\n")]
    [InlineData("Raf 12\n\n \n  Raf 13")]
    [InlineData("Raf 12\n\n\n\nRaf 13\n \n")]
    [InlineData("Raf 12\n.")]
    public void A_visible_character_in_the_lines_that_are_lost_is_a_cut_also_with_blank_lines_before_or_after_it(string text)
    {
        using var rig = new LayoutRig();

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    // The characters that print nothing: the soft hyphen, the Arabic letter mark, the Mongolian vowel separator, the zero width and the direction
    // marks, the embeddings and the isolates of the bidirectional algorithm, the word joiner and the invisible operators, and the byte order mark.
    // A line that has only these and white space has no ink on the page, so it is as blank as an empty line.
    public static TheoryData<string> Invisible()
    {
        var data = new TheoryData<string>();
        foreach (var (first, last) in new[]
        {
            (0x00AD, 0x00AD), (0x061C, 0x061C), (0x180E, 0x180E), (0x200B, 0x200F),
            (0x202A, 0x202E), (0x2060, 0x2064), (0x2066, 0x206F), (0xFEFF, 0xFEFF),
        })
        {
            for (var code = first; code <= last; code++)
            {
                data.Add(char.ConvertFromUtf32(code));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Invisible))]
    public void A_lost_line_of_characters_that_print_nothing_is_a_blank_line_and_not_a_cut_in_a_box_that_cannot_grow(string invisible)
    {
        using var rig = new LayoutRig();
        var text = "Raf 12\n" + invisible + " " + invisible;

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Theory]
    [MemberData(nameof(Invisible))]
    public void A_line_of_characters_that_print_nothing_is_not_a_cut_for_the_most_lines_and_for_the_room_of_the_body(string invisible)
    {
        using var rig = new LayoutRig();
        var byMost = "A\nB\n" + invisible;
        var byRoom = "A\n" + invisible;

        var most = rig.Fitter.Place(
            rig.Fitter.Measure(Label(byMost, 0, OneLine, maxLines: 2), byMost, canGrow: true), Where, shift: 0, share: 100 * Line);
        AssertNotCut(rig, Assert.IsType<TextLayout>(most.Layout), 2);

        var room = rig.Fitter.Place(rig.Fitter.Measure(Label(byRoom, 0, OneLine), byRoom, canGrow: true), Where, shift: 0, share: 0);
        AssertNotCut(rig, Assert.IsType<TextLayout>(room.Layout), 1);
    }

    [Theory]
    [MemberData(nameof(Invisible))]
    public void A_visible_character_after_characters_that_print_nothing_is_a_cut(string invisible)
    {
        using var rig = new LayoutRig();
        var text = "Raf 12\n" + invisible + "\n" + invisible + ".";

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Theory]
    [InlineData("\U00000600")]
    [InlineData("\U000006DD")]
    [InlineData("\U00002065")]
    [InlineData("\U0000FFFE")]
    public void A_character_that_is_not_in_the_list_of_those_that_print_nothing_is_a_visible_one(string character)
    {
        // The Arabic number signs are drawn; the others are not assigned or are not text: the list is not widened by a guess.
        using var rig = new LayoutRig();
        var text = "Raf 12\n" + character;

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Fact]
    public void The_last_line_that_is_lost_cuts_the_text_when_the_line_before_it_is_blank_and_printed()
    {
        // The blank line is the second of the two that the box holds: it is kept, and the ellipsis is at its end, as it ever was.
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\nRaf 13";

        var placed = Fit(rig, Label(text, 0, TwoLines, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
    }

    [Fact]
    public void A_line_that_is_too_wide_is_cut_as_before_whatever_blank_lines_come_after_it()
    {
        using var rig = new LayoutRig();
        const string text = "a line that is much too wide for the box of thirty millimetres\n\n\n";

        var placed = Fit(rig, Label(text, 0, OneLine, widthMm: 30, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Fact]
    public void A_line_that_is_too_wide_and_lines_that_are_lost_with_text_in_them_are_one_cut()
    {
        using var rig = new LayoutRig();
        const string text = "a line that is much too wide for the box of thirty millimetres\n\nRaf 13";

        var placed = Fit(rig, Label(text, 0, OneLine, widthMm: 30, grows: false), text, canGrow: false);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Theory]
    [InlineData("\n\n\n", 3)]
    [InlineData("\n", 1)]
    [InlineData("   ", 1)]
    [InlineData("  \n \t\n", 2)]
    public void A_text_of_blank_lines_only_has_nothing_to_cut_in_a_box_of_one_line(string text, int lines)
    {
        using var rig = new LayoutRig();

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false), text, canGrow: false);

        var natural = rig.Fitter.Measure(Label(text, 0, OneLine, grows: false), text, canGrow: false);
        Assert.Equal(lines, Assert.IsType<TextLayout>(natural.Layout).LineCount);
        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Fact]
    public void Blank_lines_that_fit_are_printed_and_count_for_the_middle_of_the_box()
    {
        // A box of two lines holds "A" and a blank line, which are centred together; the third line, a blank one, is lost and is not a cut.
        using var rig = new LayoutRig();
        const string text = "A\n\n\n";
        var element = Label(text, 0, TwoLines, grows: false, vertical: VerticalAlign.Middle);

        var placed = Fit(rig, element, text, canGrow: false);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
        Assert.Equal((U(TwoLines) - (2 * Line)) >> 1, placed.Offset);
    }

    // ---- the most lines of the element ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("A\nB\n\n\n")]
    [InlineData("A\nB\n  \n")]
    [InlineData("A\nB\r\n\r\n \r\n")]
    [InlineData("A\nB\n\n \n\n")]
    public void Blank_lines_that_the_most_lines_of_the_element_leaves_out_are_not_a_cut(string text)
    {
        using var rig = new LayoutRig();
        var element = Label(text, 0, OneLine, maxLines: 2);

        var natural = rig.Fitter.Measure(element, text, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
        Assert.Equal(Line, placed.Growth);
    }

    [Theory]
    [InlineData("A\nB\n\nC", 2)]
    [InlineData("A\nB\nC", 2)]
    [InlineData("A\n\n\nB", 2)]
    [InlineData("A\nB\n\n \nC\n\n", 2)]
    [InlineData("A\nB\n.", 2)]
    public void A_visible_character_that_the_most_lines_of_the_element_leaves_out_is_a_cut(string text, int lines)
    {
        using var rig = new LayoutRig();
        var element = Label(text, 0, OneLine, maxLines: 2);

        var natural = rig.Fitter.Measure(element, text, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), lines);
    }

    [Theory]
    [InlineData("A\n\n\n", false)]
    [InlineData("A\n \n\n \n", false)]
    [InlineData("A\nB\n\n", true)]
    [InlineData("A\n\nB", true)]
    public void The_most_lines_of_a_box_that_does_not_grow_does_not_hide_the_lines_that_the_box_leaves_out(string text, bool cut)
    {
        // The most lines is 5 and the box holds one line: the lines that are lost are those after the first.
        using var rig = new LayoutRig();

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false, maxLines: 5), text, canGrow: false);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        if (cut)
        {
            AssertCutOnce(rig, layout, 1);
        }
        else
        {
            AssertNotCut(rig, layout, 1);
        }
    }

    [Fact]
    public void Lines_left_out_by_the_most_lines_and_by_the_room_together_are_a_cut_only_when_one_of_them_is_visible()
    {
        using var rig = new LayoutRig();
        const string blank = "A\n\n\n\n";
        const string visible = "A\n\n\nB\n";

        // The room is one line: two lines are printed, one blank line is left out by the room and one by the most lines (3).
        var uncut = rig.Fitter.Place(
            rig.Fitter.Measure(Label(blank, 0, OneLine, maxLines: 3), blank, canGrow: true), Where, shift: 0, share: Line);
        AssertNotCut(rig, Assert.IsType<TextLayout>(uncut.Layout), 2);
        Assert.Equal(Line, uncut.Growth);

        var cut = rig.Fitter.Place(
            rig.Fitter.Measure(Label(visible, 0, OneLine, maxLines: 3), visible, canGrow: true), Where, shift: 0, share: Line);
        AssertCutOnce(rig, Assert.IsType<TextLayout>(cut.Layout), 2);
    }

    [Fact]
    public void A_page_number_that_has_the_most_lines_is_cut_for_a_visible_character_only()
    {
        // A page number does not grow, and a cut that its most lines makes is looked at as the cut of any other text is.
        using var rig = new LayoutRig();
        var number = Number(maxLines: 1);

        var uncut = rig.Fitter.PlaceFixed(number, Where, "3 / 12\n\n\n");
        var cut = rig.Fitter.PlaceFixed(number, Where, "3 / 12\n\n4");

        AssertCutOnce(rig, Assert.IsType<TextLayout>(cut.Layout), 1);
        Assert.False(HasEllipsis(Assert.IsType<TextLayout>(uncut.Layout)));
        Assert.Equal(1, Assert.IsType<TextLayout>(uncut.Layout).LineCount);
    }

    // ---- the room of the body for a box that grows -----------------------------------------------------------------------------------------

    [Fact]
    public void A_box_that_grows_prints_blank_lines_that_fit_with_their_height_and_without_a_cut()
    {
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\n\n\n";
        var element = Label(text, 0, OneLine);

        var natural = rig.Fitter.Measure(element, text, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 4);
        Assert.Equal(3 * Line, placed.Growth);
        Assert.Same(natural.Layout, placed.Layout);
    }

    [Theory]
    [InlineData(0L, 1, 0L)]
    [InlineData(Line, 2, Line)]
    [InlineData(2 * Line, 3, 2 * Line)]
    [InlineData(3 * Line, 4, 3 * Line)]
    public void Blank_lines_that_the_room_of_the_body_does_not_hold_are_not_a_cut(long share, int printed, long growth)
    {
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\n\n\n";
        var element = Label(text, 0, OneLine);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), printed);
        Assert.Equal(growth, placed.Growth);
    }

    [Theory]
    [InlineData(0L, 1)]
    [InlineData(Line, 2)]
    [InlineData(2 * Line, 3)]
    public void A_visible_last_line_that_the_room_of_the_body_does_not_hold_is_a_cut_with_blank_lines_before_it(long share, int printed)
    {
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\n\nRaf 13";
        var element = Label(text, 0, OneLine);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), printed);
    }

    [Fact]
    public void A_slide_that_leaves_no_room_leaves_the_blank_lines_out_as_well_and_says_nothing()
    {
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\n\n";

        var placed = rig.Fitter.Place(rig.Fitter.Measure(Label(text, 0, OneLine), text, canGrow: true), Where, shift: 5 * Line, share: 2 * Line);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
        Assert.Equal(0, placed.Growth);
    }

    [Fact]
    public void The_lines_that_are_printed_are_those_that_the_room_holds_whether_or_not_the_rest_is_blank()
    {
        // The same room: what is printed does not depend on what is lost, only whether it is a cut does.
        using var rig = new LayoutRig();
        const string blank = "Raf 12\n\n\n\n\n";
        const string visible = "Raf 12\n\n\n\nRaf 13";

        var one = rig.Fitter.Place(rig.Fitter.Measure(Label(blank, 0, OneLine), blank, canGrow: true), Where, shift: 0, share: 2 * Line);
        var other = rig.Fitter.Place(rig.Fitter.Measure(Label(visible, 0, OneLine), visible, canGrow: true), Where, shift: 0, share: 2 * Line);

        Assert.Equal(3, Assert.IsType<TextLayout>(one.Layout).LineCount);
        Assert.Equal(3, Assert.IsType<TextLayout>(other.Layout).LineCount);
        Assert.Equal(one.Growth, other.Growth);
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }

    [Fact]
    public void The_lines_of_a_text_that_has_lost_blank_lines_are_those_of_the_text_laid_out_without_them()
    {
        using var rig = new LayoutRig();
        const string text = "Raf 12\n\nRaf 13\n  \n\n";
        const string kept = "Raf 12\n\nRaf 13\n";
        var element = Label(text, 0, OneLine);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: 2 * Line);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        var reference = TextLayout.Create(kept, element.Style, rig.Fonts, new TextLayoutOptions
        {
            MaxWidth = ReportUnits.ToLength(ReportUnits.Of(element.Width)),
            Wrap = true,
            Ellipsis = true,
        });
        Assert.Equal(3, layout.LineCount);
        Assert.Equal(
            reference.Lines.Select(line => (line.TextStart, line.TextLength, line.Width, line.Height)),
            layout.Lines.Select(line => (line.TextStart, line.TextLength, line.Width, line.Height)));
        Assert.Equal(reference.LayoutLines.Select(line => line.Fragments.Count), layout.LayoutLines.Select(line => line.Fragments.Count));
    }

    [Fact]
    public void A_text_that_is_wrapped_and_cut_in_the_middle_of_a_paragraph_is_cut_for_the_words_that_are_lost()
    {
        using var rig = new LayoutRig();
        const string text = "one two three four five six seven eight nine ten eleven twelve\n\n";
        var element = Label(text, 0, OneLine, widthMm: 25);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: Line);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
    }

    [Fact]
    public void Blank_lines_after_a_paragraph_that_is_wrapped_are_not_a_cut_whether_the_room_holds_them_or_not()
    {
        using var rig = new LayoutRig();
        const string text = "one two three four five six seven eight nine ten eleven twelve\n\n\n";
        var element = Label(text, 0, OneLine, widthMm: 25);
        var lines = Assert.IsType<TextLayout>(rig.Fitter.Measure(element, text, canGrow: true).Layout).LineCount;
        var words = lines - 2;

        Assert.True(words >= 4, "the paragraph is wrapped");
        var all = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: 100 * Line);
        AssertNotCut(rig, Assert.IsType<TextLayout>(all.Layout), lines);

        var oneBlank = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: words * Line);
        AssertNotCut(rig, Assert.IsType<TextLayout>(oneBlank.Layout), words + 1);
        Assert.Equal(words * Line, oneBlank.Growth);

        var none = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: (words - 1) * Line);
        AssertNotCut(rig, Assert.IsType<TextLayout>(none.Layout), words);
    }

    [Fact]
    public void A_paragraph_that_is_wrapped_into_the_most_lines_and_is_followed_by_blank_lines_is_not_cut_in_a_box_that_grows()
    {
        // The paragraph is wrapped in two lines, which are all that the element allows; what the most lines leaves out is the three line ends.
        using var rig = new LayoutRig();
        const string text = "one two three four five six seven eight nine ten\n\n\n";
        var element = Label(text, 0, OneLine, widthMm: 40, maxLines: 2);
        var paragraph = text.TrimEnd('\n');
        var wrapped = rig.Fitter.Measure(Label(paragraph, 0, OneLine, widthMm: 40), paragraph, canGrow: true);
        Assert.Equal(2, Assert.IsType<TextLayout>(wrapped.Layout).LineCount);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: 100 * Line);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
    }

    [Fact]
    public void A_paragraph_that_is_wrapped_into_more_lines_than_the_most_is_cut_for_the_words_that_are_left_out()
    {
        using var rig = new LayoutRig();
        const string text = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen\n\n";
        var element = Label(text, 0, OneLine, widthMm: 40, maxLines: 2);

        var placed = rig.Fitter.Place(rig.Fitter.Measure(element, text, canGrow: true), Where, shift: 0, share: 100 * Line);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 2);
    }

    [Fact]
    public void A_line_that_is_too_wide_for_a_box_that_cannot_grow_is_cut_once_when_the_lines_that_are_lost_are_blank()
    {
        // The box holds two lines and the most lines is two. The first line is wider than the box and is cut with an ellipsis, the second is not,
        // and what the box and the most lines leave out is blank: one cut, and only the first line ends with a mark of it.
        using var rig = new LayoutRig();
        const string text = "a line that is much too wide for the box of thirty millimetres\nB\n\n";
        var element = Label(text, 0, TwoLines, widthMm: 30, grows: false, maxLines: 2);

        var placed = Fit(rig, element, text, canGrow: false);

        var layout = Assert.IsType<TextLayout>(placed.Layout);
        Assert.Equal(2, layout.LineCount);
        Assert.True(layout.IsTruncated);
        Assert.True(layout.LayoutLines[0].Fragments.Any(fragment => fragment.TextLength == 0), "the first line ends with an ellipsis");
        Assert.False(layout.LayoutLines[1].Fragments.Any(fragment => fragment.TextLength == 0), "the second line does not");
        var warning = Assert.Single(rig.Warnings.ToList());
        Assert.Equal(ReportWarningKind.TextCut, warning.Kind);
        Assert.Equal(1, warning.Count);
    }

    [Fact]
    public void The_text_that_the_most_lines_leaves_out_is_not_looked_at_for_a_character_that_no_font_has()
    {
        // The line after the last that is allowed is laid out to see where it starts, and a character of it that no font has is not an error that
        // the report says (it is not printed).
        using var rig = new LayoutRig(TestFonts.LatinOnlyCollection(), MissingGlyphBehavior.ThrowException);
        const string text = "one\n\U00004E0A";
        var element = Label(text, 0, OneLine, maxLines: 1);

        var natural = rig.Fitter.Measure(element, text, canGrow: true);
        var placed = rig.Fitter.Place(natural, Where, shift: 0, share: 100 * Line);

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    // ---- the direction of the text --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(TextDirection.Auto)]
    [InlineData(TextDirection.RightToLeft)]
    [InlineData(TextDirection.LeftToRight)]
    public void A_text_in_arabic_followed_by_blank_lines_is_not_cut_and_one_followed_by_text_is(TextDirection direction)
    {
        using var rig = new LayoutRig();
        const string blank = Hello + "\n\n  \n";
        const string visible = Hello + "\n\n" + Thanks;

        var uncut = Fit(rig, Label(blank, 0, OneLine, grows: false, direction: direction), blank, canGrow: false);
        AssertNotCut(rig, Assert.IsType<TextLayout>(uncut.Layout), 1);

        var cut = Fit(rig, Label(visible, 0, OneLine, grows: false, direction: direction), visible, canGrow: false);
        AssertCutOnce(rig, Assert.IsType<TextLayout>(cut.Layout), 1);
    }

    [Theory]
    [InlineData("\n", TextDirection.RightToLeft)]
    [InlineData("\r\n", TextDirection.RightToLeft)]
    [InlineData("\U00002029", TextDirection.RightToLeft)]
    [InlineData("\r\n", TextDirection.LeftToRight)]
    public void The_line_end_and_the_direction_make_no_difference_to_what_a_text_with_blank_lines_is(string end, TextDirection direction)
    {
        using var rig = new LayoutRig();
        var text = "Raf 12" + end + end + end;

        var placed = Fit(rig, Label(text, 0, OneLine, grows: false, direction: direction), text, canGrow: false);

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    // ---- the number of a page, and a section ----------------------------------------------------------------------------------------------

    private static PageNumberElement Number(int? maxLines = null) => new()
    {
        Width = Length.Mm(30),
        Height = Length.Mm(5),
        Style = Style(),
        Align = TextAlign.Right,
        VerticalAlign = VerticalAlign.Middle,
        MaxLines = maxLines,
        CanGrow = true,
    };

    [Fact]
    public void The_text_of_a_page_number_with_blank_lines_at_its_end_is_not_cut()
    {
        using var rig = new LayoutRig();

        var placed = rig.Fitter.PlaceFixed(Number(), Where, "3 / 12\n\n \n");

        AssertNotCut(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
        Assert.Equal((U(5) - Line) >> 1, placed.Offset);
    }

    [Fact]
    public void The_text_of_a_page_number_with_text_after_blank_lines_is_cut_once()
    {
        using var rig = new LayoutRig();

        var placed = rig.Fitter.PlaceFixed(Number(), Where, "3 / 12\n\n4 / 12");

        AssertCutOnce(rig, Assert.IsType<TextLayout>(placed.Layout), 1);
    }

    [Fact]
    public void A_section_grows_by_the_blank_lines_that_the_body_holds_and_says_nothing_of_those_that_it_does_not()
    {
        using var rig = new LayoutRig();
        var text = "Raf 12\n\n\n";
        ReportSection Make() => Section(20, Label(text, 0, OneLine));

        var roomy = rig.Lay(Make(), bodyMm: 10_000);
        var tight = rig.Lay(Make(), bodyMm: 20);

        Assert.Equal(U(20) + (2 * Line), roomy.Height);
        Assert.Equal(U(20), tight.Height);
        Assert.Equal(3, Assert.IsType<TextLayout>(roomy.Elements[0].Text).LineCount);
        Assert.Equal(1, Assert.IsType<TextLayout>(tight.Elements[0].Text).LineCount);
        Assert.Empty(rig.Warnings.ToList());
    }

    [Fact]
    public void A_section_whose_text_has_a_visible_last_line_that_the_body_does_not_hold_is_cut_once()
    {
        using var rig = new LayoutRig();
        var section = Section(20, Label("Raf 12\n\n\nRaf 13", 0, OneLine));

        var tight = rig.Lay(section, bodyMm: 20);

        Assert.True(HasEllipsis(Assert.IsType<TextLayout>(tight.Elements[0].Text)));
        Assert.Equal(1, Assert.Single(rig.Warnings.ToList()).Count);
    }
}
