using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Svg.SvgTrees;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>The shapes, groups and sizes that an SVG file is read into. The expected numbers are worked out by hand from the rules of SVG.</summary>
public class SvgReaderTests
{
    private const string Box = "M1,2 L4,2 L4,6 L1,6 Z";
    private const string Black = " fill=#000000 stroke=none";

    private static void Draws(string content, params string[] expected) => OrdinalAssert.Equal(expected, Lines(Body(content)));

    private static void Warns(string content, params string[] features) => OrdinalAssert.Equal(features, Features(Body(content)));

    [Theory]
    [InlineData("<rect x=\"1\" y=\"2\" width=\"3\" height=\"4\"/>", Box)]
    [InlineData("<path d=\"M1 2 H4 V6 H1 Z\"/>", Box)]
    [InlineData("<polygon points=\"1,2 4,2 4,6 1,6\"/>", Box)]
    [InlineData("<polyline points=\"1 2,4 2 , 4 6\"/>", "M1,2 L4,2 L4,6")]
    [InlineData("<polyline points=\"  1-2  4-6 \"/>", "M1,-2 L4,-6")]
    [InlineData("<path d=\"M0 0 C1 2 3 4 5 6 Q1 1 2 2 A1 1 0 0 1 2 2\"/>", "M0,0 C1,2 3,4 5,6 C2.3333,2.6667 1.3333,1.3333 2,2")]
    public void Each_element_gives_its_outline(string content, string outline) => Draws(content, outline + Black);

    [Fact]
    public void A_percentage_of_the_radius_down_is_a_part_of_the_height()
    {
        var shape = Assert.IsType<SvgShape>(Assert.Single(
            Body("<rect width=\"40\" height=\"40\" ry=\"10%\"/>", "viewBox=\"0 0 100 200\"").Root.Children));

        // 10% of 200 is 20, which is also the radius across: the two corners of a side fill it.
        Assert.Equal(new SvgPoint(20, 0), shape.Points[0]);
    }

    [Fact]
    public void A_line_is_stroked_and_never_filled()
    {
        Draws(
            "<line x1=\"1\" y1=\"2\" x2=\"3\" y2=\"4\" fill=\"red\" stroke=\"blue\"/>",
            "M1,2 L3,4 fill=none stroke=#0000FF width=1 cap=Butt join=Miter miter=4 dash=[] offset=0");
        Draws("<line x1=\"1\" y1=\"2\" x2=\"3\" y2=\"4\"/>");
    }

    [Fact]
    public void A_circle_is_four_curves_from_its_right_end()
    {
        var shape = Assert.IsType<SvgShape>(Assert.Single(Body("<circle cx=\"10\" cy=\"20\" r=\"5\"/>").Root.Children));
        var path = new SvgPath();
        path.AddEllipse(10, 20, 5, 5);
        OrdinalAssert.Equal(
            [string.Join(' ', path.Points.Select(p => $"{Number(p.X)},{Number(p.Y)}"))],
            [string.Join(' ', shape.Points.Select(p => $"{Number(p.X)},{Number(p.Y)}"))]);
        Assert.Equal(path.Verbs, shape.Verbs);
    }

    [Theory]
    [InlineData("<ellipse cx=\"10\" cy=\"20\" rx=\"4\" ry=\"2\"/>", 14, 20)]
    [InlineData("<ellipse cx=\"10\" cy=\"20\" rx=\"4\"/>", 14, 20)]
    [InlineData("<ellipse cx=\"10\" cy=\"20\" rx=\"auto\" ry=\"3\"/>", 13, 20)]
    public void An_ellipse_takes_a_radius_that_is_not_given_from_the_other(string content, double right, double centre)
    {
        var shape = Assert.IsType<SvgShape>(Assert.Single(Body(content).Root.Children));

        Assert.Equal(new SvgPoint(right, centre), shape.Points[0]);
        Assert.Equal(6, shape.Verbs.Count);
    }

    [Theory]
    [InlineData("<rect width=\"10\" height=\"10\" rx=\"2\"/>")]
    [InlineData("<rect width=\"10\" height=\"10\" ry=\"2\"/>")]
    [InlineData("<rect width=\"10\" height=\"10\" rx=\"2\" ry=\"2\"/>")]
    [InlineData("<rect width=\"10\" height=\"10\" rx=\"auto\" ry=\"2\"/>")]
    public void A_rounded_rectangle_has_curves_at_its_corners(string content) => Draws(
        content,
        "M2,0 L8,0 C9.1046,0 10,0.8954 10,2 L10,8 C10,9.1046 9.1046,10 8,10 L2,10 C0.8954,10 0,9.1046 0,8 L0,2 C0,0.8954 0.8954,0 2,0 Z" + Black);

    [Theory]
    [InlineData("<rect width=\"0\" height=\"4\"/>")]
    [InlineData("<rect width=\"4\"/>")]
    [InlineData("<circle cx=\"5\" cy=\"5\"/>")]
    [InlineData("<ellipse/>")]
    [InlineData("<path/>")]
    [InlineData("<path d=\"\"/>")]
    [InlineData("<path d=\"none\"/>")]
    [InlineData("<polyline points=\"\"/>")]
    [InlineData("<polygon/>")]
    public void A_shape_without_a_size_is_not_drawn_and_not_reported(string content)
    {
        Draws(content);
        Warns(content);
    }

    [Theory]
    [InlineData("<rect width=\"-1\" height=\"4\"/>", "width value")]
    [InlineData("<rect width=\"4\" height=\"-1\"/>", "height value")]
    [InlineData("<rect width=\"4\" height=\"four\"/>", "height value")]
    [InlineData("<circle r=\"-1\"/>", "r value")]
    [InlineData("<ellipse rx=\"-1\"/>", "rx value")]
    [InlineData("<rect x=\"1 2\" width=\"0\" height=\"1\"/>", "x value")]
    [InlineData("<path d=\"X\"/>", "d value")]
    [InlineData("<polyline points=\"1\"/>", "points value")]
    public void A_value_that_cannot_be_read_is_reported(string content, string feature)
    {
        Draws(content);
        Warns(content, feature);
    }

    [Theory]
    [InlineData("<path d=\"M1 2 L3 4 L5\"/>", "M1,2 L3,4", "d value")]
    [InlineData("<polyline points=\"1,2 3,4 5\"/>", "M1,2 L3,4", "points value")]
    [InlineData("<polyline points=\"1,2 3,4,\"/>", "M1,2 L3,4", "points value")]
    [InlineData("<polyline points=\"1,2 3,4 x\"/>", "M1,2 L3,4", "points value")]
    public void A_broken_list_is_drawn_to_where_it_breaks_and_is_reported(string content, string outline, string feature)
    {
        Draws(content, outline + Black);
        Warns(content, feature);
    }

    [Fact]
    public void The_transforms_of_groups_and_shapes_are_composed()
    {
        Draws(
            "<g transform=\"translate(10 20)\"><g transform=\"scale(2)\"><path d=\"M0 0 H1 V1\" transform=\"translate(1 1)\"/></g></g>",
            "M0,0 L1,0 L1,1" + Black + " m=[2 0 0 2 12 22]");
        Draws("<path d=\"M0 0 H1 V1\" transform=\"none\"/>", "M0,0 L1,0 L1,1" + Black);
    }

    [Fact]
    public void A_broken_transform_is_left_out_and_reported()
    {
        Draws("<path d=\"M0 0 H1 V1\" transform=\"scale(2) oops\"/>", "M0,0 L1,0 L1,1" + Black);
        Warns("<g transform=\"translate(1px)\"><path d=\"M0 0 H1 V1\"/></g>", "transform value");
    }

    [Theory]
    [InlineData("scale(0)")]
    [InlineData("scale(1 0)")]
    [InlineData("matrix(1 2 2 4 0 0)")]
    public void A_transform_that_flattens_the_plane_draws_nothing(string transform)
    {
        Draws($"<rect width=\"4\" height=\"4\" stroke=\"red\" transform=\"{transform}\"/>");
        Draws($"<g transform=\"{transform}\" opacity=\".5\"><rect width=\"4\" height=\"4\"/></g>");
    }

    [Fact]
    public void A_shape_whose_points_are_not_finite_after_its_transform_is_not_drawn()
    {
        Draws("<rect x=\"1e200\" width=\"1e200\" height=\"1\" transform=\"scale(1e200)\"/>");
        Draws("<g transform=\"scale(1e200)\"><g transform=\"scale(1e200)\"><rect width=\"1\" height=\"1\"/></g></g>");
    }

    [Fact]
    public void Shapes_and_groups_keep_the_order_of_the_file_and_a_group_without_opacity_is_not_kept()
    {
        Draws(
            "<path d=\"M0 0 H1 V1\"/><g><g><path d=\"M1 1 H2 V2\"/></g></g>"
            + "<g opacity=\".5\"><path d=\"M2 2 H3 V3\"/><g opacity=\".25\"><path d=\"M3 3 H4 V4\"/></g></g>",
            "M0,0 L1,0 L1,1" + Black,
            "M1,1 L2,1 L2,2" + Black,
            "group alpha=128",
            "  M2,2 L3,2 L3,3" + Black,
            "  group alpha=64",
            "    M3,3 L4,3 L4,4" + Black,
            "  end",
            "end");
    }

    [Theory]
    [InlineData("<g opacity=\"0\"><path d=\"M0 0 H1 V1\"/></g>")]
    [InlineData("<g opacity=\".5\"></g>")]
    [InlineData("<g opacity=\".5\"><path d=\"M0 0 H1 V1\" fill=\"none\"/></g>")]
    [InlineData("<g opacity=\".001\"><path d=\"M0 0 H1 V1\"/></g>")]
    [InlineData("<path d=\"M0 0 H1 V1\" opacity=\"0\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill-opacity=\"0\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill=\"transparent\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill=\"#0000\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill=\"none\" stroke=\"red\" stroke-width=\"0\"/>")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill=\"none\" stroke=\"red\" stroke-opacity=\"0\"/>")]
    public void What_cannot_be_seen_is_not_in_the_tree(string content) => Draws(content);

    [Fact]
    public void The_opacity_of_a_shape_with_one_paint_goes_into_the_paint()
    {
        Draws("<path d=\"M0 0 H1 V1\" opacity=\"0.5\" fill-opacity=\"0.5\" fill=\"#ff000080\"/>", "M0,0 L1,0 L1,1 fill=#FF000020 stroke=none");
        Draws(
            "<path d=\"M0 0 H1 V1\" opacity=\"50%\" fill=\"none\" stroke=\"red\"/>",
            "M0,0 L1,0 L1,1 fill=none stroke=#FF000080 width=1 cap=Butt join=Miter miter=4 dash=[] offset=0");
    }

    [Fact]
    public void A_shape_with_two_paints_and_an_opacity_is_a_group()
    {
        Draws(
            "<path d=\"M0 0 H1 V1\" opacity=\".5\" fill=\"red\" stroke=\"blue\" stroke-opacity=\".5\"/>",
            "group alpha=128",
            "  M0,0 L1,0 L1,1 fill=#FF0000 stroke=#0000FF80 width=1 cap=Butt join=Miter miter=4 dash=[] offset=0",
            "end");
        Draws(
            "<path d=\"M0 0 H1 V1\" opacity=\"1\" fill=\"red\" stroke=\"blue\"/>",
            "M0,0 L1,0 L1,1 fill=#FF0000 stroke=#0000FF width=1 cap=Butt join=Miter miter=4 dash=[] offset=0");
    }

    [Fact]
    public void The_opacity_of_the_root_fades_the_drawing()
    {
        var drawing = Body("<path d=\"M0 0 H1 V1\"/>", "viewBox=\"0 0 1 1\" opacity=\".5\"");

        Assert.Equal(128, drawing.Root.Alpha);
        Assert.Single(drawing.Root.Children);
    }

    [Fact]
    public void A_hidden_drawing_is_empty()
    {
        Assert.Empty(Body("<path d=\"M0 0 H1 V1\"/>", "viewBox=\"0 0 1 1\" display=\"none\"").Root.Children);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("10px", 10)]
    [InlineData("10PX", 10)]
    [InlineData("72pt", 96)]
    [InlineData("6pc", 96)]
    [InlineData("25.4mm", 96)]
    [InlineData("2.54cm", 96)]
    [InlineData("1in", 96)]
    [InlineData(" 1.5e1 ", 15)]
    public void The_size_is_that_of_the_width_and_height_in_pixels(string value, double pixels)
    {
        var drawing = Body(string.Empty, $"width=\"{value}\" height=\"{value}\"");

        Assert.Equal(pixels, drawing.Width, 9);
        Assert.Equal(pixels, drawing.Height, 9);
        Assert.Equal(new SvgViewBox(0, 0, drawing.Width, drawing.Height), drawing.ViewBox);
        Assert.Empty(drawing.Warnings);
    }

    [Theory]
    [InlineData("", 300, 150)]
    [InlineData("viewBox=\"0 0 40 20\"", 40, 20)]
    [InlineData("viewBox=\"-5,-5,40,20\"", 40, 20)]
    [InlineData("width=\"100%\" height=\"100%\" viewBox=\"0 0 40 20\"", 40, 20)]
    [InlineData("width=\"80\" viewBox=\"0 0 40 20\"", 80, 40)]
    [InlineData("height=\"80\" viewBox=\"0 0 40 20\"", 160, 80)]
    [InlineData("width=\"80\"", 80, 150)]
    [InlineData("height=\"80\"", 300, 80)]
    [InlineData("width=\"100%\"", 300, 150)]
    public void The_size_that_is_not_given_comes_from_the_view_box_or_is_300_by_150(string root, double width, double height)
    {
        var drawing = Body(string.Empty, root);

        Assert.Equal((width, height), (drawing.Width, drawing.Height));
        Assert.Empty(drawing.Warnings);
    }

    [Fact]
    public void The_view_box_is_kept()
    {
        Assert.Equal(new SvgViewBox(-5, 10, 40, 20), Body(string.Empty, "width=\"1\" height=\"1\" viewBox=\" -5 10 , 40,20 \"").ViewBox);
        Assert.Equal(new SvgViewBox(0, 0, 8, 9), Body(string.Empty, "width=\"8\" height=\"9\"").ViewBox);
    }

    [Theory]
    [InlineData("width=\"10\" height=\"20\" viewBox=\"0 0 0 10\"", 10, 20)]
    [InlineData("width=\"10\" height=\"20\" viewBox=\"0 0 10 0\"", 10, 20)]
    [InlineData("viewBox=\"0 0 0 0\"", 1, 1)]
    [InlineData("width=\"10\" viewBox=\"0 0 0 10\"", 10, 10)]
    [InlineData("width=\"0\" height=\"20\"", 1, 20)]
    [InlineData("width=\"20\" height=\"0\" viewBox=\"0 0 1 1\"", 20, 1)]
    public void A_view_box_or_a_size_of_0_gives_an_empty_drawing(string root, double width, double height)
    {
        var drawing = Body("<rect width=\"5\" height=\"5\"/>", root);

        Assert.Empty(drawing.Root.Children);
        Assert.Equal((width, height), (drawing.Width, drawing.Height));
        Assert.True(drawing.ViewBox is { Width: > 0, Height: > 0 });
    }

    [Theory]
    [InlineData("viewBox=\"0 0 -1 10\"")]
    [InlineData("viewBox=\"0 0 10 -1\"")]
    [InlineData("width=\"-1\" height=\"10\"")]
    [InlineData("width=\"10\" height=\"-1\"")]
    [InlineData("width=\"1e10\" height=\"10\"")]
    [InlineData("viewBox=\"0 0 1e308 1e308\"")]
    [InlineData("width=\"1e9\" viewBox=\"0 0 1 1e9\"")]
    public void A_negative_or_too_large_size_is_refused(string root) =>
        Assert.Throws<HattatImageException>(() => Body(string.Empty, root));

    [Theory]
    [InlineData("width=\"10em\" viewBox=\"0 0 1 1\"", "em unit")]
    [InlineData("height=\"2ex\" viewBox=\"0 0 1 1\"", "ex unit")]
    [InlineData("width=\"ten\" viewBox=\"0 0 1 1\"", "width value")]
    [InlineData("width=\"10 px\" viewBox=\"0 0 1 1\"", "width value")]
    [InlineData("width=\"1e308in\" viewBox=\"0 0 1 1\"", "width value")]
    [InlineData("viewBox=\"0 0 10\"", "viewBox value")]
    [InlineData("viewBox=\"0 0 10 10 10\"", "viewBox value")]
    public void A_size_that_cannot_be_read_is_not_given_and_is_reported(string root, string feature)
    {
        OrdinalAssert.Equal([feature], Features(Body(string.Empty, root)));
    }

    [Theory]
    [InlineData("", false, 1, 1, false)]
    [InlineData("preserveAspectRatio=\"none\"", true, 1, 1, false)]
    [InlineData("preserveAspectRatio=\"xMinYMin meet\"", false, 0, 0, false)]
    [InlineData("preserveAspectRatio=\"xMaxYMin slice\"", false, 2, 0, true)]
    [InlineData("preserveAspectRatio=\"xMidYMax\"", false, 1, 2, false)]
    [InlineData("preserveAspectRatio=\"  defer xMinYMid slice \"", false, 0, 1, true)]
    public void The_alignment_of_the_view_box_is_read(string attribute, bool none, int x, int y, bool slice)
    {
        var drawing = Body(string.Empty, "viewBox=\"0 0 1 1\" " + attribute);

        if (none)
        {
            Assert.True(drawing.Aspect.None);
        }
        else
        {
            Assert.Equal(new SvgAspect(false, (SvgAlignment)x, (SvgAlignment)y, slice), drawing.Aspect);
        }

        Assert.Empty(drawing.Warnings);
    }

    [Theory]
    [InlineData("xMidyMid")]
    [InlineData("xMidYMid meet extra")]
    [InlineData("middle")]
    public void An_alignment_that_cannot_be_read_is_the_default_one_and_is_reported(string value)
    {
        var drawing = Body(string.Empty, $"viewBox=\"0 0 1 1\" preserveAspectRatio=\"{value}\"");

        Assert.Equal(SvgAspect.Default, drawing.Aspect);
        OrdinalAssert.Equal(["preserveAspectRatio value"], Features(drawing));
    }

    [Fact]
    public void Percentages_in_shapes_are_of_the_view_box()
    {
        // The diagonal of 200 by 100 that r and the widths of lines are a part of: sqrt((200^2 + 100^2) / 2) = 158.1139.
        const string Root = "width=\"1\" height=\"1\" viewBox=\"0 0 200 100\"";
        OrdinalAssert.Equal(
            ["M0,0 L200,0 L200,100 L0,100 Z" + Black],
            Lines(Body("<rect width=\"100%\" height=\"100%\"/>", Root)));
        OrdinalAssert.Equal(
            ["M100,50 L150,50 L150,75 L100,75 Z" + Black],
            Lines(Body("<rect x=\"50%\" y=\"50%\" width=\"25%\" height=\"25%\"/>", Root)));
        var circle = Assert.IsType<SvgShape>(Assert.Single(Body("<circle cx=\"50%\" cy=\"50%\" r=\"10%\"/>", Root).Root.Children));
        Assert.Equal(100 + 15.8114, circle.Points[0].X, 4);
        Assert.Equal(50, circle.Points[0].Y, 9);
        var line = Assert.IsType<SvgShape>(Assert.Single(Body(
            "<line x1=\"10%\" y1=\"10%\" x2=\"20%\" y2=\"20%\" stroke=\"red\" stroke-width=\"10%\""
            + " stroke-dasharray=\"1%\" stroke-dashoffset=\"2%\"/>",
            Root).Root.Children));
        Assert.Equal([new SvgPoint(20, 10), new SvgPoint(40, 20)], line.Points);
        Assert.Equal(15.8114, line.Stroke!.Width, 4);
        Assert.Equal(1.5811, line.Stroke.Dashes[0], 4);
        Assert.Equal(3.1623, line.Stroke.DashOffset, 4);
    }

    [Fact]
    public void Lengths_of_shapes_take_units()
    {
        Draws("<rect x=\"72pt\" y=\"1in\" width=\"6pc\" height=\"25.4mm\"/>", "M96,96 L192,96 L192,192 L96,192 Z" + Black);
        Warns("<rect width=\"1em\" height=\"2vw\"/>", "em unit", "vw unit");
    }

    [Fact]
    public void What_does_not_draw_is_passed_over_without_a_warning()
    {
        var drawing = Read(
            $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <svg xmlns="{Namespace}" xmlns:ink="urn:example:editor" xmlns:xlink="http://www.w3.org/1999/xlink" version="1.1" viewBox="0 0 1 1"
                 id="a" class="b" data-kind="logo" ink:version="1" x="0" y="0" xml:space="preserve" enable-background="new 0 0 1 1">
              <?editor keep?>
              <!-- a comment -->
              <title>Bookshop</title>
              <desc><rect width="1" height="1"/></desc>
              <metadata><ink:data><rect width="1" height="1"/></ink:data></metadata>
              <ink:view><rect width="1" height="1"/><text>not ours</text></ink:view>
              <defs><linearGradient id="g"/><rect width="1" height="1"/><clipPath id="c"/><text>hidden</text></defs>
              <path d="M0 0 H1 V1" ink:label="shape" xlink:title="x" shape-rendering="crispEdges"><title>a triangle</title></path>
              stray text
            </svg>
            """);

        OrdinalAssert.Equal(["M0,0 L1,0 L1,1" + Black], Lines(drawing));
        Assert.Empty(drawing.Warnings);
    }

    [Theory]
    [InlineData("<svg width=\"1\" height=\"1\"><path d=\"M0 0 H1 V1\"/></svg>")]
    [InlineData("<s:svg xmlns:s=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"><s:path d=\"M0 0 H1 V1\"/></s:svg>")]
    public void A_root_without_a_namespace_or_with_a_prefix_is_read(string file) =>
        OrdinalAssert.Equal(["M0,0 L1,0 L1,1" + Black], Lines(Read(file)));

    [Fact]
    public void A_root_transform_is_reported_and_left_out()
    {
        var drawing = Body("<path d=\"M0 0 H1 V1\"/>", "viewBox=\"0 0 1 1\" transform=\"scale(2)\"");

        OrdinalAssert.Equal(["M0,0 L1,0 L1,1" + Black], Lines(drawing));
        OrdinalAssert.Equal(["transform on svg"], Features(drawing));
    }

    [Fact]
    public void The_output_of_a_drawing_program_is_neither_black_nor_empty()
    {
        var drawing = Read(
            """
            <?xml version="1.0" encoding="UTF-8" standalone="no"?>
            <!-- Created with an invented drawing program -->
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [
              <!ENTITY unused "never referred to">
            ]>
            <svg
               xmlns="http://www.w3.org/2000/svg"
               xmlns:sodipodi="urn:example:sodipodi"
               xmlns:inkscape="urn:example:inkscape"
               xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"
               width="120mm" height="60mm" viewBox="0 0 120 60" version="1.1" sodipodi:docname="bookshop.svg" inkscape:version="1.3">
              <sodipodi:namedview id="view" pagecolor="#ffffff" inkscape:zoom="2"><inkscape:grid type="xygrid"/></sodipodi:namedview>
              <metadata id="meta"><rdf:RDF><rdf:Description/></rdf:RDF></metadata>
              <defs id="defs1">
                <style type="text/css"><![CDATA[
                  /* shelf colours */
                  .st0{fill:#8B4513;}
                  .st1{fill:none;stroke:#2F4F4F;stroke-width:2;stroke-linejoin:round;}
                ]]></style>
              </defs>
              <g inkscape:label="Layer 1" inkscape:groupmode="layer" id="layer1">
                <rect class="st0" x="10" y="10" width="20" height="40" id="book1" sodipodi:insensitive="true"/>
                <path class="st1" d="M5 52 H115" id="shelf"/>
                <path style="fill:#1a2b3c;fill-opacity:1;stroke:none;-inkscape-font-specification:Sans;font-size:4px;paint-order:fill stroke markers"
                      d="M40 10 h10 v40 h-10 z" id="book2"/>
              </g>
            </svg>
            """);

        Assert.Equal(120 * 96 / 25.4, drawing.Width, 9);
        Assert.Equal(60 * 96 / 25.4, drawing.Height, 9);
        OrdinalAssert.Equal(
            [
                "M10,10 L30,10 L30,50 L10,50 Z fill=#8B4513 stroke=none",
                "M5,52 L115,52 fill=none stroke=#2F4F4F width=2 cap=Butt join=Round miter=4 dash=[] offset=0",
                "M40,10 L50,10 L50,50 L40,50 Z fill=#1A2B3C stroke=none",
            ],
            Lines(drawing));
        Assert.Empty(drawing.Warnings);
    }

    [Fact]
    public void A_file_of_another_encoding_with_a_byte_order_mark_is_read()
    {
        var text = $"<?xml version=\"1.0\" encoding=\"utf-16\"?><svg xmlns=\"{Namespace}\" width=\"1\" height=\"1\"><path d=\"M0 0 H1 V1\"/></svg>";
        var bytes = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(text)).ToArray();

        OrdinalAssert.Equal(["M0,0 L1,0 L1,1" + Black], Lines(SvgReader.Read(bytes, new SvgOptions())));
    }
}
