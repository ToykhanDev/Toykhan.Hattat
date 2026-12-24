using System.Globalization;
using System.Text;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The invented document that the golden files of the drawings use: one A5 page with a 10 mm margin that has the logo of a bookshop that does not
/// exist, written here by hand, four times: whole, in grey and faded, covering a square that cuts it off, and stretched to a wide box. The logo has
/// books on a shelf (one of them turned), an open book, a sun, a dashed arc, a faded group, a ribbon and a frame with a hole, and nothing but what
/// the library draws.
/// </summary>
internal static class SvgSample
{
    public const string Logo = """
        <svg xmlns="http://www.w3.org/2000/svg" width="240" height="120" viewBox="0 0 240 120">
          <title>The logo of an invented bookshop</title>
          <defs>
            <style type="text/css">.spine{stroke:#3B2A1A;stroke-width:2;stroke-linejoin:round} #shelf{fill:#8A5A2B}</style>
          </defs>
          <rect id="shelf" x="10" y="96" width="220" height="10" rx="4"/>
          <g>
            <rect class="spine" x="30" y="30" width="22" height="66" fill="#A83232"/>
            <rect class="spine" x="54" y="40" width="18" height="56" fill="#2F6B4F"/>
            <rect class="spine" x="74" y="24" width="26" height="72" fill="#274B7A"/>
            <rect class="spine" x="108" y="34" width="18" height="62" fill="#C9912D" transform="rotate(12 117 96)"/>
          </g>
          <path d="M150 88C165 74 185 74 190 86C195 74 215 74 230 88V40C215 28 196 28 190 40C184 28 165 28 150 40Z"
                fill="#F4EAD7" stroke="#3B2A1A" stroke-width="3"/>
          <circle cx="190" cy="16" r="9" fill="#E0A92E"/>
          <path d="M20 60a40 40 0 0 1 40-40" fill="none" stroke="#3B2A1A" stroke-width="2" stroke-dasharray="6 3" stroke-linecap="round"/>
          <g opacity="0.5">
            <ellipse cx="70" cy="112" rx="40" ry="5" fill="#777777"/>
            <ellipse cx="130" cy="112" rx="40" ry="5" fill="#777777"/>
          </g>
          <polygon points="196,56 204,56 204,74 200,70 196,74" fill="#A83232"/>
          <path d="M120 6h20v18h-20z M125 11h10v8h-10z" fill="#274B7A" fill-rule="evenodd"/>
        </svg>
        """;

    /// <summary>The same dashed line across a view box of 1000 x 1000, <paramref name="lines"/> times over.</summary>
    public static string WideDashes(int lines, int width, string cap, string dashes, int length = 1000)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"<path d=\"M0 500H{length}\" stroke=\"#000000\" stroke-width=\"{width}\" stroke-linecap=\"{cap}\" stroke-dasharray=\"{dashes}\"/>");
        return string.Concat(Enumerable.Repeat(line, lines));
    }

    /// <summary>The drawing of the logo.</summary>
    public static DocumentImage Load()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Logo));
        return DocumentImage.LoadSvg(stream);
    }

    /// <summary>Builds the document, and tells where the drawings are (the regions have no text).</summary>
    public static (Document Document, IReadOnlyList<SampleRegion> Regions) Build(FontCollection fonts)
    {
        var regions = new List<SampleRegion>();
        var document = new Document(new DocumentOptions { Fonts = fonts });
        var page = document.AddPage(PageSize.A5, Length.Mm(10));
        var logo = Load();

        Place(page, regions, "drawing", new ImageBox { Width = Length.Mm(120), Height = Length.Mm(60), Image = logo });
        Place(page, regions, "drawing-grey-faded", new ImageBox
        {
            Y = Length.Mm(65), Width = Length.Mm(60), Height = Length.Mm(36), Image = logo, Grayscale = true, Opacity = 0.6,
        });
        Place(page, regions, "drawing-cover", new ImageBox
        {
            X = Length.Mm(72), Y = Length.Mm(65), Width = Length.Mm(36), Height = Length.Mm(36), Image = logo, Fit = ImageFit.Cover,
        });
        Place(page, regions, "drawing-stretch", new ImageBox
        {
            Y = Length.Mm(110), Width = Length.Mm(120), Height = Length.Mm(30), Image = logo, Fit = ImageFit.Stretch,
        });
        return (document, regions);
    }

    // A drawing in a box; the region is the box, in points from the top left corner of the page.
    private static void Place(Page page, List<SampleRegion> regions, string name, ImageBox box)
    {
        page.AddImage(box);
        var margin = Length.Mm(10).Points;
        regions.Add(new SampleRegion(0, name, margin + box.X.Points, margin + box.Y.Points, box.Width.Points, box.Height.Points, null));
    }
}
