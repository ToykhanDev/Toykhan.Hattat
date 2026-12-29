using System.Globalization;
using System.Text;
using Toykhan.Hattat.Fonts;
using Toykhan.Hattat.Text.Layout;
using Toykhan.Hattat.Text.Shaping;

namespace Toykhan.Hattat.Documents;

/// <summary>
/// Writes display lists as text that is the same for the same lists on every system: this is what the golden file of the
/// display list holds, so that a difference of layout on one system shows up as a difference of text. The text is ASCII and its line
/// end is a line feed. It starts with the line <c>display-list v1</c>; then each page has a line (<c>page 1 width=… height=…</c>) and one
/// line for each of its items:
/// <list type="bullet">
/// <item><description><c>rect x= y= width= height= fill= stroke= strokeWidth=</c></description></item>
/// <item><description><c>line x1= y1= x2= y2= thickness= color=</c>, and <c>dash= gap=</c> after it for a line that is not
/// solid.</description></item>
/// <item><description>
/// <c>glyphs x= y= color= family="…" size= dir=ltr|rtl ids=[…] gx=[…] gy=[…] clusters=[…] text="…"</c>: the run starts at x on the baseline y; the
/// family is the name that the font of the run has; the size, the positions of the glyphs (gx, from the start of the run; gy, up is
/// positive) and the other numbers are in 1/64 of a point, with the numbers of the glyphs in the order in which they are seen; the
/// clusters are positions in the UTF-8 bytes of the text, and the text is that of the run as the file has it (see <see cref="RunText"/>): the
/// text of the source, so a tab is a tab and a control character is itself, and U+0000, which the file does not have, is not in it (the shaper
/// is given a space for the tab and the zero width space for a control character, and its text is not written here); it is written as a string of
/// JSON.
/// </description></item>
/// <item><description>
/// <c>image x= y= width= height= pixels=&lt;w&gt;x&lt;h&gt; gray=0|1 sha256=&lt;hex&gt;</c>: the place and the size are those that the picture is
/// drawn at (1/64 of a point); the pixels are those of the image with the turn that its file asks for applied; <c>gray</c> is 1 for a picture that is
/// drawn in grey; and the hash (SHA-256, in lower case) is that of the bytes of the file, which tells one picture from another without the pixels in
/// the text. A picture that is faded has <c>alpha=</c> after it (1 to 254).
/// </description></item>
/// <item><description>
/// <c>path fill= rule=nonzero|evenodd stroke= width= cap=butt|round|square join=miter|round|bevel miter= dashes=[…] offset= d="…"</c>: the numbers
/// from width to offset are those of the stroke, and a path without one has none of them; miter is the miter limit as it is (the shortest text that
/// reads back as the number), and in <c>d</c> the outline is <c>M x y</c>, <c>L x y</c>, <c>C x y x y x y</c> and <c>Z</c>.
/// </description></item>
/// <item><description>
/// <c>group clip=x,y,width,height alpha=</c>, without <c>clip=</c> for a group that cuts nothing off; the lines of its items follow it, and then a
/// line <c>end</c>.
/// </description></item>
/// <item><description><c>link x= y= width= height= uri="…"</c>, the address written as a string of JSON.</description></item>
/// </list>
/// The numbers are integers (1/64 of a point), colours are <c>#RRGGBBAA</c>, and no number is written with the rules of a culture.
/// </summary>
internal static class DisplayListWriter
{
    private const string Header = "display-list v1";

    /// <summary>Writes the display lists, one after the other, page 1 first.</summary>
    /// <param name="pages">The display lists of the pages of a document.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    public static string Write(IReadOnlyList<DisplayList> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var text = new StringBuilder(Header).Append('\n');
        var families = new Dictionary<FontFace, string>(ReferenceEqualityComparer.Instance);
        for (var p = 0; p < pages.Count; p++)
        {
            var page = pages[p];
            text.Append("page ").Append(N(p + 1)).Append(" width=").Append(N(page.WidthFixed)).Append(" height=").Append(N(page.HeightFixed)).Append('\n');
            WriteItems(text, page.Items, families);
        }

        return text.ToString();
    }

    private static void WriteItems(StringBuilder text, IReadOnlyList<DisplayItem> items, Dictionary<FontFace, string> families)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case RectItem rect:
                    text.Append("rect x=").Append(N(rect.XFixed)).Append(" y=").Append(N(rect.YFixed))
                        .Append(" width=").Append(N(rect.WidthFixed)).Append(" height=").Append(N(rect.HeightFixed))
                        .Append(" fill=").Append(Hex(rect.Fill)).Append(" stroke=").Append(Hex(rect.Stroke))
                        .Append(" strokeWidth=").Append(N(rect.StrokeWidthFixed)).Append('\n');
                    break;
                case LineItem line:
                    text.Append("line x1=").Append(N(line.X1Fixed)).Append(" y1=").Append(N(line.Y1Fixed))
                        .Append(" x2=").Append(N(line.X2Fixed)).Append(" y2=").Append(N(line.Y2Fixed))
                        .Append(" thickness=").Append(N(line.ThicknessFixed)).Append(" color=").Append(Hex(line.Color));
                    if (line.DashFixed != 0 || line.GapFixed != 0)
                    {
                        text.Append(" dash=").Append(N(line.DashFixed)).Append(" gap=").Append(N(line.GapFixed));
                    }

                    text.Append('\n');
                    break;
                case GlyphRunItem glyphs:
                    WriteGlyphs(text, glyphs, families);
                    break;
                case ImageItem image:
                    text.Append("image x=").Append(N(image.XFixed)).Append(" y=").Append(N(image.YFixed))
                        .Append(" width=").Append(N(image.WidthFixed)).Append(" height=").Append(N(image.HeightFixed))
                        .Append(" pixels=").Append(N(image.Image.PixelWidth)).Append('x').Append(N(image.Image.PixelHeight))
                        .Append(" gray=").Append(image.Grayscale ? '1' : '0')
                        .Append(" sha256=").Append(Convert.ToHexString(image.Image.Sha256).ToLowerInvariant());
                    if (image.Alpha < 255)
                    {
                        text.Append(" alpha=").Append(N(image.Alpha));
                    }

                    text.Append('\n');
                    break;
                case PathItem path:
                    WritePath(text, path);
                    break;
                case GroupItem group:
                    text.Append("group");
                    if (group.ClipXFixed is { } clipX)
                    {
                        text.Append(" clip=").Append(N(clipX)).Append(',').Append(N(group.ClipYFixed))
                            .Append(',').Append(N(group.ClipWidthFixed)).Append(',').Append(N(group.ClipHeightFixed));
                    }

                    text.Append(" alpha=").Append(N(group.Alpha)).Append('\n');
                    WriteItems(text, group.Items, families);
                    text.Append("end\n");
                    break;
                case LinkItem link:
                    text.Append("link x=").Append(N(link.XFixed)).Append(" y=").Append(N(link.YFixed))
                        .Append(" width=").Append(N(link.WidthFixed)).Append(" height=").Append(N(link.HeightFixed))
                        .Append(" uri=\"").Append(Escape(link.Address)).Append("\"\n");
                    break;
                default:
                    throw new InvalidOperationException($"The display item {item.GetType().Name} is not known to the writer.");
            }
        }
    }

    private static void WritePath(StringBuilder text, PathItem item)
    {
        text.Append("path fill=").Append(Hex(item.Fill)).Append(" rule=").Append(item.EvenOdd ? "evenodd" : "nonzero")
            .Append(" stroke=").Append(Hex(item.StrokeColor));
        if (item.Stroke is { } stroke)
        {
            var cap = stroke.Cap switch { StrokeCap.Round => "round", StrokeCap.Square => "square", _ => "butt" };
            var join = stroke.Join switch { StrokeJoin.Round => "round", StrokeJoin.Bevel => "bevel", _ => "miter" };
            text.Append(" width=").Append(N(stroke.WidthFixed)).Append(" cap=").Append(cap).Append(" join=").Append(join)
                .Append(" miter=").Append(stroke.MiterLimit.ToString("R", CultureInfo.InvariantCulture)).Append(" dashes=");
            List(text, stroke.DashesFixed, length => N(length));
            text.Append(" offset=").Append(N(stroke.DashOffsetFixed));
        }

        text.Append(" d=\"");
        var at = 0;
        for (var i = 0; i < item.Shape.Verbs.Count; i++)
        {
            var (letter, coordinates) = item.Shape.Verbs[i] switch
            {
                PathVerb.Move => ('M', 2),
                PathVerb.Line => ('L', 2),
                PathVerb.Cubic => ('C', 6),
                _ => ('Z', 0),
            };
            if (i > 0)
            {
                text.Append(' ');
            }

            text.Append(letter);
            for (var end = at + coordinates; at < end; at++)
            {
                text.Append(' ').Append(N(item.Shape.Points[at]));
            }
        }

        text.Append("\"\n");
    }

    private static void WriteGlyphs(StringBuilder text, GlyphRunItem item, Dictionary<FontFace, string> families)
    {
        var run = item.Run;
        if (!families.TryGetValue(run.Face, out var family))
        {
            family = FontMetadataReader.Read(run.Face).Family;
            families.Add(run.Face, family);
        }

        text.Append("glyphs x=").Append(N(item.XFixed)).Append(" y=").Append(N(item.BaselineYFixed)).Append(" color=").Append(Hex(item.Color));
        text.Append(" family=\"").Append(Escape(family));
        text.Append("\" size=").Append(N(Points(run.SizePt))).Append(" dir=").Append(run.Direction == RunDirection.RightToLeft ? "rtl" : "ltr");
        text.Append(" ids=");
        List(text, run.GlyphIds, id => N(id));
        text.Append(" gx=");
        List(text, run.X, x => N(Points(x)));
        text.Append(" gy=");
        List(text, run.Y, y => N(Points(y)));
        text.Append(" clusters=");
        List(text, run.Clusters, cluster => N(cluster));
        text.Append(" text=\"").Append(Escape(Encoding.UTF8.GetString(run.Utf8Text))).Append("\"\n");
    }

    private static void List<T>(StringBuilder text, IReadOnlyList<T> values, Func<T, string> format)
    {
        text.Append('[');
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0)
            {
                text.Append(',');
            }

            text.Append(format(values[i]));
        }

        text.Append(']');
    }

    /// <summary>
    /// A string of JSON without its quotes: the characters of ASCII as they are except the quote, the backslash and the control characters
    /// (and the delete character), and every other UTF-16 code unit as \uXXXX in lower case (a character above U+FFFF as the two of its pair).
    /// </summary>
    internal static string Escape(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    text.Append("\\\"");
                    break;
                case '\\':
                    text.Append("\\\\");
                    break;
                case '\n':
                    text.Append("\\n");
                    break;
                case '\r':
                    text.Append("\\r");
                    break;
                case '\t':
                    text.Append("\\t");
                    break;
                case '\b':
                    text.Append("\\b");
                    break;
                case '\f':
                    text.Append("\\f");
                    break;
                default:
                    if (c < ' ' || c > '~')
                    {
                        text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        text.Append(c);
                    }

                    break;
            }
        }

        return text.ToString();
    }

    // A length in points as 1/64 of a point, to the nearest (a half goes away from zero); a number that an int cannot hold stops at the largest or the smallest.
    private static int Points(double points) =>
        (int)Math.Clamp(Math.Round(points * Fixed.One, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string N(uint value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Hex(Color color) =>
        string.Create(CultureInfo.InvariantCulture, $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}{color.Alpha:X2}");
}
