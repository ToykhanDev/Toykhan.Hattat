using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Documents;

/// <summary>
/// One thing to draw on a page. The coordinates of every item count from the top left corner of the page (not of the content area:
/// the margin is added), grow to the right and downward, and are whole numbers of 1/64 of a point. A position that a number cannot
/// hold stops at the largest or the smallest number.
/// </summary>
internal abstract record DisplayItem;

/// <summary>
/// The glyphs of one run of a line, drawn with the left end of the run at <paramref name="XFixed"/> on the baseline at
/// <paramref name="BaselineYFixed"/>; the positions of the glyphs inside the run are those of <paramref name="Run"/>. The text of the run
/// (<see cref="GlyphRun.Utf8Text"/>, with the clusters that are places in it) is the text that the file carries for the glyphs: the text of the
/// source that the run stands for, without U+0000, and not the text that the shaper was given (see <see cref="RunText"/>). An item of the ellipsis
/// has the mark, which is in the text of no source.
/// </summary>
internal sealed record GlyphRunItem(GlyphRun Run, int XFixed, int BaselineYFixed, Color Color) : DisplayItem;

/// <summary>A straight line of a thickness between two points, with flat ends. It is visible: its colour is not fully transparent and its thickness is above 0.</summary>
internal sealed record LineItem(int X1Fixed, int Y1Fixed, int X2Fixed, int Y2Fixed, int ThicknessFixed, Color Color) : DisplayItem;

/// <summary>
/// A rectangle. <paramref name="Stroke"/> is drawn inside the rectangle, so the rectangle does not grow with <paramref name="StrokeWidthFixed"/>. The
/// item has something to see: a fill that is not fully transparent, or a stroke that is not fully transparent and has a width above 0. What cannot be seen
/// is not in it: a stroke that cannot be seen is <see cref="Color.Transparent"/> with a width of 0.
/// </summary>
internal sealed record RectItem(int XFixed, int YFixed, int WidthFixed, int HeightFixed, Color Fill, Color Stroke, int StrokeWidthFixed) : DisplayItem;

/// <summary>
/// An image in the box that its position and size give: <paramref name="Image"/> drawn as large as the box, which has the proportions of the image
/// already (the placement in the box that the page was given is done when the item is made). <paramref name="Grayscale"/> says that it is drawn in
/// grey tones.
/// </summary>
internal sealed record ImageItem(DocumentImage Image, int XFixed, int YFixed, int WidthFixed, int HeightFixed, bool Grayscale) : DisplayItem;
