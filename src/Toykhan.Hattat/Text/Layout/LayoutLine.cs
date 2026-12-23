using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// A part of a line that is of one item (one font, one script, one direction level) and has one direction level: the glyphs of
/// some of its clusters, and where they stand. A line is a row of these, in the order that they are seen, left to right.
/// </summary>
/// <param name="Run">
/// The glyphs, in visual order. A fragment that is a whole item has the run of the item; one that is a part of an item has a
/// part of its run (<see cref="GlyphRun.Slice"/>); one at a place where the text had to be shaped again has the run of that
/// shaping. The positions in the run start at 0 at the start of the fragment.
/// </param>
/// <param name="XFixed">
/// Where the fragment starts, in 1/64 of a point from the left edge of the width the line was made for. The alignment is part of
/// it, and it is negative where spaces that end a right-to-left line hang over the left edge.
/// </param>
/// <param name="AdvanceFixed">The width of the fragment in 1/64 of a point: the sum of the advances of its clusters.</param>
/// <param name="TextStart">The index of the first code unit of the text of the fragment, counted from the start of the paragraph.</param>
/// <param name="TextLength">The number of code units of the text of the fragment.</param>
/// <param name="Level">
/// The direction level of the characters of the fragment (the levels of rule L1: the spaces that end the line have the level of
/// the paragraph). Odd is right to left.
/// </param>
internal sealed record LineFragment(GlyphRun Run, int XFixed, int AdvanceFixed, int TextStart, int TextLength, sbyte Level);

/// <summary>One line of a paragraph, as <see cref="LineBuilder"/> makes it.</summary>
/// <param name="Fragments">The parts of the line in visual order, from left to right. An empty paragraph has a line without fragments.</param>
/// <param name="TextStart">The index of the first code unit of the line, counted from the start of the paragraph.</param>
/// <param name="TextLength">The number of code units of the line: its text, the spaces that end it and the character that ends the paragraph if the line has it.</param>
/// <param name="WidthFixed">The width of the line in 1/64 of a point without the spaces that end it: from the first letter to the last.</param>
/// <param name="TrailingWhitespaceFixed">The width of the spaces that end the line, in 1/64 of a point; they are not part of <paramref name="WidthFixed"/> and hang over the edge.</param>
/// <param name="EndsWithMandatoryBreak">
/// Whether the text breaks here whatever the width (the break after the line is mandatory: the end of the paragraph, or a line
/// feed). A line that ends where the width made it end does not.
/// </param>
internal sealed record LayoutLine(
    IReadOnlyList<LineFragment> Fragments,
    int TextStart,
    int TextLength,
    int WidthFixed,
    int TrailingWhitespaceFixed,
    bool EndsWithMandatoryBreak);
