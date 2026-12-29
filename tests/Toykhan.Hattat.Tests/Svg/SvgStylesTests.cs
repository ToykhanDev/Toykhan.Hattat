using System.Globalization;
using Toykhan.Hattat.Svg;
using Toykhan.Hattat.Tests.Support;
using static Toykhan.Hattat.Tests.Svg.SvgTrees;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>The cascade and the values of the styles of SVG, and what is reported as not supported.</summary>
public class SvgStylesTests
{
    private const string Path = "<path d=\"M0 0 H1 V1\"";
    private const string Outline = "M0,0 L1,0 L1,1";
    private const string Line = " width=1 cap=Butt join=Miter miter=4 dash=[] offset=0";

    private static string Style(string sheet) => $"<style>{sheet}</style>";

    private static SvgShape Shape(string content) => Assert.IsType<SvgShape>(Assert.Single(Body(content).Root.Children));

    private static string Fill(string content) => Paint(Shape(content).Fill);

    // The five sources of a declaration from the weakest to the strongest, each with a colour of its own.
    private static (string Sheet, string Attributes) Source(int level, string colour) => level switch
    {
        0 => (string.Empty, $" fill=\"{colour}\""),
        1 => ($"path{{fill:{colour}}}", string.Empty),
        2 => ($".c{{fill:{colour}}}", string.Empty),
        3 => ($"#i{{fill:{colour}}}", string.Empty),
        _ => (string.Empty, $" style=\"fill:{colour}\""),
    };

    public static TheoryData<int, int> Pairs()
    {
        var pairs = new TheoryData<int, int>();
        for (var weak = 0; weak < 5; weak++)
        {
            for (var strong = weak + 1; strong < 5; strong++)
            {
                pairs.Add(weak, strong);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_stronger_source_wins_over_a_weaker_one(int weak, int strong)
    {
        var (first, second) = (Source(weak, "#111111"), Source(strong, "#222222"));

        // The stronger source comes first in the sheet and the weaker one last, so that the order of the file does not decide.
        var content = Style(second.Sheet + first.Sheet) + Path + " id=\"i\" class=\"c\"" + first.Attributes + second.Attributes + "/>";

        Assert.Equal("#222222", Fill(content), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("path{fill:#111111}path{fill:#222222}")]
    [InlineData(".c{fill:#111111}.c{fill:#222222}")]
    [InlineData("#i{fill:#111111}#i{fill:#222222}")]
    [InlineData(".d{fill:#111111}.c{fill:#222222}")]
    [InlineData(".c{fill:#111111}.d{fill:#222222}")]
    [InlineData(".c{fill:#111111;stroke:none}.d,.c{fill:#222222}")]
    [InlineData(".c,.d{fill:#111111}.c{stroke:none}.d{fill:#222222}")]
    public void Of_two_rules_of_one_level_the_later_wins(string sheet) =>
        Assert.Equal("#222222", Fill(Style(sheet) + Path + " id=\"i\" class=\" c  d \"/>"), StringComparer.Ordinal);

    [Fact]
    public void The_later_of_two_declarations_of_one_block_wins() =>
        Assert.Equal("#222222", Fill(Path + " style=\"fill:#111111;fill:#222222\"/>"), StringComparer.Ordinal);

    [Fact]
    public void The_rules_of_one_selector_add_up()
    {
        var shape = Shape(Style(".c{fill:#111111}.c{stroke:#222222}.c{stroke-width:3}") + Path + " class=\"c\"/>");

        Assert.Equal("#111111", Paint(shape.Fill), StringComparer.Ordinal);
        Assert.Equal("#222222", Paint(shape.StrokeColor), StringComparer.Ordinal);
        Assert.Equal(3, shape.Stroke!.Width);
    }

    [Fact]
    public void Selectors_of_elements_classes_and_ids_are_those_of_the_case_of_the_file()
    {
        var content = Style("PATH{fill:red}.C{fill:red}#I{fill:red}") + Path + " id=\"i\" class=\"c\"/>";

        Assert.Equal("#000000", Fill(content), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("<defs><style>.c{fill:#111111}</style></defs>")]
    [InlineData("<defs><g><style type=\"text/css\"><![CDATA[.c{fill:#111111}]]></style></g></defs>")]
    [InlineData("<style><![CDATA[<!-- .c{fill:#111111} -->]]></style>")]
    [InlineData("<g display=\"none\"><style>.c{fill:#111111}</style></g>")]
    [InlineData("<style>/* { */ .c /* } */ { fill /* ; */ : #111111 /* ; */ }</style>")]
    [InlineData("<style>.d{font-family:\"}{;/*\";fill:blue}.c{fill:#111111}</style>")]
    [InlineData("<style>.c{fill:#111111</style>")]
    [InlineData("<style>} .c{fill:#111111}</style>")]
    [InlineData("<style>.c{fill:#1<!-- x -->11111}</style>")]
    public void A_style_sheet_is_read_wherever_it_is(string sheet) =>
        Assert.Equal("#111111", Fill(sheet + Path + " class=\"c\"/>"), StringComparer.Ordinal);

    [Fact]
    public void A_style_sheet_after_the_shapes_applies_to_them() =>
        Assert.Equal("#111111", Fill(Path + " class=\"c\"/>" + Style(".c{fill:#111111}")), StringComparer.Ordinal);

    [Fact]
    public void A_style_sheet_of_another_type_is_not_read()
    {
        Assert.Equal("#000000", Fill("<style type=\"text/x-other\">path{fill:red}</style>" + Path + "/>"), StringComparer.Ordinal);
        Assert.Equal("#FF0000", Fill("<style media=\"all\">path{fill:red}</style>" + Path + "/>"), StringComparer.Ordinal);
    }

    [Fact]
    public void A_style_sheet_for_another_medium_is_reported()
    {
        var drawing = Body("<style media=\"print\">path{fill:red}</style>" + Path + "/>");

        OrdinalAssert.Equal(["style media"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
    }

    [Theory]
    [InlineData("g > path", "child selector")]
    [InlineData("g>path", "child selector")]
    [InlineData("g path", "descendant selector")]
    [InlineData("g + path", "sibling selector")]
    [InlineData("g~path", "sibling selector")]
    [InlineData("path:hover", "pseudo-class selector")]
    [InlineData(":root", "pseudo-class selector")]
    [InlineData("path[d]", "attribute selector")]
    [InlineData("*", "universal selector")]
    [InlineData("path.c", "compound selector")]
    [InlineData(".c.d", "compound selector")]
    [InlineData("path#i", "compound selector")]
    [InlineData("path\\41", "selector")]
    [InlineData(".", "selector")]
    public void Another_selector_is_reported_and_its_rule_left_out(string selector, string feature)
    {
        var drawing = Body(Style($"{selector}{{fill:red}}") + Path + " id=\"i\" class=\"c d\"/>");

        OrdinalAssert.Equal([feature], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
    }

    [Fact]
    public void The_other_selectors_of_a_list_still_apply()
    {
        var drawing = Body(Style("g > path, .c, path:not(.x,.y) {fill:red}") + Path + " class=\"c\"/>");

        OrdinalAssert.Equal(["child selector", "pseudo-class selector"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#FF0000 stroke=none"], Lines(drawing));
    }

    [Theory]
    [InlineData("@media print { path { fill: red } }", "@media")]
    [InlineData("@import url(\"other.css\");", "@import")]
    [InlineData("@import \"a;{b.css\";", "@import")]
    [InlineData("@font-face { font-family: x; src: url(x) }", "@font-face")]
    [InlineData("@charset \"utf-8\";", "@charset")]
    [InlineData("@supports (x:y) { @media print { path{fill:red} } }", "@supports")]
    public void An_at_rule_is_reported_and_left_out_with_its_block(string rule, string feature)
    {
        var drawing = Body(Style(rule + " path{stroke:blue}") + Path + "/>");

        OrdinalAssert.Equal([feature], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=#0000FF" + Line], Lines(drawing));
    }

    [Theory]
    [InlineData("<style>.c{fill:red !important;stroke:blue}</style>", " class=\"c\"")]
    [InlineData("<style>.c{fill:red ! IMPORTANT ;stroke:blue}</style>", " class=\"c\"")]
    [InlineData("", " style=\"fill:red!important;stroke:blue\"")]
    public void An_important_declaration_is_left_out_and_reported(string sheet, string attributes)
    {
        var drawing = Body(sheet + Path + attributes + "/>");

        OrdinalAssert.Equal(["!important"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=#0000FF" + Line], Lines(drawing));
    }

    [Fact]
    public void Paints_and_strokes_are_inherited_and_opacity_is_not()
    {
        var content = "<g fill=\"#111111\" fill-rule=\"evenodd\" fill-opacity=\"0.5\" stroke=\"#222222\" stroke-width=\"3\" stroke-linecap=\"round\" "
            + "stroke-linejoin=\"bevel\" stroke-miterlimit=\"7\" stroke-dasharray=\"1 2\" stroke-dashoffset=\"4\" stroke-opacity=\"0.5\">"
            + "<g><path d=\"M0 0 H1 V1\"/></g></g>";

        OrdinalAssert.Equal(
            ["M0,0 L1,0 L1,1 fill=#11111180 evenodd stroke=#22222280 width=3 cap=Round join=Bevel miter=7 dash=[1 2] offset=4"],
            Lines(Body(content)));
        OrdinalAssert.Equal(
            ["group alpha=128", "  M0,0 L1,0 L1,1 fill=#000000 stroke=none", "end"],
            Lines(Body("<g opacity=\".5\"><g><path d=\"M0 0 H1 V1\"/></g></g>")));
    }

    [Fact]
    public void Visibility_is_inherited_and_a_child_can_be_visible_again()
    {
        var content = "<g visibility=\"hidden\"><path d=\"M0 0 H1 V1\"/><path d=\"M1 1 H2 V2\" visibility=\"visible\"/>"
            + "<g style=\"visibility:collapse\"><path d=\"M2 2 H3 V3\"/></g></g>";

        OrdinalAssert.Equal(["M1,1 L2,1 L2,2 fill=#000000 stroke=none"], Lines(Body(content)));
    }

    [Theory]
    [InlineData(" display=\"none\"")]
    [InlineData(" style=\"display:none\"")]
    [InlineData(" class=\"c\"")]
    [InlineData(" style=\"DISPLAY : NONE\"")]
    public void What_is_not_displayed_is_left_out_with_all_it_holds_and_is_not_reported(string attributes)
    {
        var content = Style(".c{display:none}") + $"<g{attributes} clip-path=\"url(#x)\"><path d=\"M0 0 H1 V1\" display=\"inline\"/><text>a</text>"
            + "<path d=\"M0 0 H1 V1\" fill=\"url(#x)\" filter=\"url(#y)\"/></g>";
        var drawing = Body(content);

        Assert.Empty(drawing.Root.Children);
        Assert.Empty(drawing.Warnings);
    }

    [Fact]
    public void Inherit_takes_the_value_of_the_parent_over_a_weaker_source()
    {
        var content = Style(".c{fill:red}") + "<g fill=\"#111111\">" + Path + " class=\"c\" style=\"fill:inherit\"/></g>";
        Assert.Equal("#111111", Fill(content), StringComparer.Ordinal);
        Assert.Equal("#111111", Fill("<g fill=\"#111111\">" + Path + " fill=\"inherit\"/></g>"), StringComparer.Ordinal);
        OrdinalAssert.Equal(
            ["group alpha=128", "  group alpha=128", "    " + Outline + " fill=#000000 stroke=none", "  end", "end"],
            Lines(Body("<g opacity=\".5\"><g opacity=\"inherit\">" + Path + "/></g></g>")));
    }

    [Theory]
    [InlineData("<g color=\"#111111\"><path d=\"M0 0 H1 V1\" fill=\"currentColor\"/></g>", "#111111")]
    [InlineData("<g color=\"#111111\" fill=\"currentColor\"><path d=\"M0 0 H1 V1\" color=\"#222222\"/></g>", "#222222")]
    [InlineData("<g style=\"color:#111111\"><path d=\"M0 0 H1 V1\" style=\"fill:CURRENTCOLOR;color:inherit\"/></g>", "#111111")]
    [InlineData("<g color=\"#111111\"><path d=\"M0 0 H1 V1\" fill=\"currentColor\" color=\"currentColor\"/></g>", "#111111")]
    [InlineData("<path d=\"M0 0 H1 V1\" fill=\"currentColor\"/>", "#000000")]
    public void The_current_colour_is_the_colour_of_the_element(string content, string colour) =>
        Assert.Equal(colour, Fill(content), StringComparer.Ordinal);

    [Fact]
    public void The_current_colour_of_a_stroke_takes_its_alpha() =>
        Assert.Equal("#11111180", Paint(Shape(Path + " color=\"#11111180\" stroke=\"currentColor\"/>").StrokeColor), StringComparer.Ordinal);

    [Theory]
    [InlineData("red", "#FF0000")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("#abcd", "#AABBCCDD")]
    [InlineData("#a1b2c3", "#A1B2C3")]
    [InlineData("#a1b2c380", "#A1B2C380")]
    [InlineData("rgb(1, 2, 3)", "#010203")]
    [InlineData("rgba(1,2,3,0.5)", "#01020380")]
    [InlineData("  RED  ", "#FF0000")]
    public void A_paint_is_a_colour(string value, string colour) => Assert.Equal(colour, Fill(Path + $" fill=\"{value}\"/>"), StringComparer.Ordinal);

    [Theory]
    [InlineData("<linearGradient id=\"x\"/>", "linearGradient")]
    [InlineData("<radialGradient id=\"x\"/>", "radialGradient")]
    [InlineData("<pattern id=\"x\"/>", "pattern")]
    [InlineData("", "paint server")]
    public void A_paint_server_is_not_drawn_and_is_named_by_its_element(string definition, string feature)
    {
        var drawing = Body("<defs>" + definition + "</defs>" + Path + " fill=\"url(#x) red\" stroke=\"blue\"/>");

        OrdinalAssert.Equal([feature], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=none stroke=#0000FF" + Line], Lines(drawing));
    }

    [Theory]
    [InlineData("url(#x)")]
    [InlineData("url( '#x' )")]
    [InlineData("URL(\"#x\")")]
    public void The_forms_of_a_reference_name_the_element(string value)
    {
        var drawing = Body("<defs><linearGradient id=\"x\"/></defs><g fill='" + value.Replace('\'', '"') + "'>" + Path + "/></g>");

        OrdinalAssert.Equal(["linearGradient"], Features(drawing));
        Assert.Empty(drawing.Root.Children);
    }

    [Theory]
    [InlineData("url(other.svg#x)", "paint server")]
    [InlineData("url(#x", "fill value")]
    public void A_reference_elsewhere_or_broken_is_not_a_colour(string value, string feature)
    {
        var drawing = Body("<defs><linearGradient id=\"x\"/></defs>" + Path + $" fill=\"{value}\" stroke=\"red\"/>");

        OrdinalAssert.Equal([feature], Features(drawing));
    }

    [Theory]
    [InlineData("fill", "bogus")]
    [InlineData("stroke", "hsl(1,2%,3%)")]
    [InlineData("fill-rule", "odd")]
    [InlineData("fill-opacity", "x")]
    [InlineData("stroke-opacity", "1 2")]
    [InlineData("opacity", "half")]
    [InlineData("stroke-width", "-1")]
    [InlineData("stroke-width", "wide")]
    [InlineData("stroke-linecap", "flat")]
    [InlineData("stroke-linejoin", "arcs")]
    [InlineData("stroke-miterlimit", "0.5")]
    [InlineData("stroke-miterlimit", "x")]
    [InlineData("stroke-dasharray", "1 -2")]
    [InlineData("stroke-dasharray", "1,,2")]
    [InlineData("stroke-dasharray", "1 x")]
    [InlineData("stroke-dashoffset", "x")]
    [InlineData("color", "currentish")]
    [InlineData("visibility", "shown")]
    public void A_value_that_cannot_be_read_is_reported_and_does_not_count(string property, string value)
    {
        var asStyle = Body("<g fill=\"#111111\" stroke=\"#222222\">" + Path + $" style=\"{property}:{value}\"/></g>");

        OrdinalAssert.Equal([property + " value"], Features(asStyle));
        OrdinalAssert.Equal([Outline + " fill=#111111 stroke=#222222" + Line], Lines(asStyle));
    }

    [Fact]
    public void A_declaration_that_cannot_be_read_leaves_the_weaker_one()
    {
        var drawing = Body(Style(".c{fill:#111111}.c{fill:bogus}") + Path + " class=\"c\" style=\"fill:nope\"/>");

        OrdinalAssert.Equal(["fill value"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#111111 stroke=none"], Lines(drawing));
    }

    [Theory]
    [InlineData("stroke-width:1em", "em unit")]
    [InlineData("stroke-dashoffset:2ex", "ex unit")]
    [InlineData("stroke-dasharray:1 2vw", "vw unit")]
    public void A_unit_that_is_not_known_in_a_property_is_reported_once(string declaration, string feature)
    {
        OrdinalAssert.Equal([feature], Features(Body(Path + $" style=\"{declaration}\"/>")));
    }

    [Theory]
    [InlineData("fill red")]
    [InlineData("fill{:red}")]
    public void A_declaration_without_a_name_and_a_value_is_reported(string declaration)
    {
        OrdinalAssert.Equal(["style value"], Features(Body(Path + $" style=\"{declaration}\"/>")));
    }

    [Theory]
    [InlineData("none", "")]
    [InlineData("0", "")]
    [InlineData("0 0 0", "")]
    [InlineData("4", "4 4")]
    [InlineData("1 2 3", "1 2 3 1 2 3")]
    [InlineData(" 1,2 ,3 , 4 ", "1 2 3 4")]
    [InlineData("1px 6pt", "1 8")]
    public void A_dash_list_is_doubled_when_odd_and_solid_when_it_sums_to_nothing(string value, string dashes)
    {
        var stroke = Shape(Path + $" stroke=\"red\" stroke-dasharray=\"{value}\"/>").Stroke!;

        OrdinalAssert.Equal([dashes], [string.Join(' ', stroke.Dashes.Select(Number))]);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("4.5", 4.5)]
    [InlineData("10000", 10_000)]
    [InlineData("1e300", 10_000)]
    public void A_miter_limit_is_from_1_to_10000(string value, double expected)
    {
        Assert.Equal(expected, Shape(Path + $" stroke=\"red\" stroke-miterlimit=\"{value}\"/>").Stroke!.MiterLimit);
    }

    [Theory]
    [InlineData("<linearGradient/>", "linearGradient")]
    [InlineData("<radialGradient/>", "radialGradient")]
    [InlineData("<pattern/>", "pattern")]
    [InlineData("<clipPath/>", "clipPath")]
    [InlineData("<mask/>", "mask")]
    [InlineData("<filter/>", "filter")]
    [InlineData("<marker/>", "marker")]
    [InlineData("<symbol><path d=\"M0 0 H1 V1\"/></symbol>", "symbol")]
    [InlineData("<use href=\"#x\"/>", "use")]
    [InlineData("<text x=\"1\"><tspan>a</tspan></text>", "text")]
    [InlineData("<image href=\"x.png\"/>", "image")]
    [InlineData("<switch><path d=\"M0 0 H1 V1\"/></switch>", "switch")]
    [InlineData("<a><path d=\"M0 0 H1 V1\"/></a>", "a")]
    [InlineData("<script>alert(1)</script>", "script")]
    [InlineData("<foreignObject><path d=\"M0 0 H1 V1\"/></foreignObject>", "foreignObject")]
    [InlineData("<svg><path d=\"M0 0 H1 V1\"/></svg>", "svg")]
    [InlineData("<animate/>", "animate")]
    [InlineData("<animateTransform/>", "animateTransform")]
    [InlineData("<animateMotion/>", "animateMotion")]
    [InlineData("<set/>", "set")]
    [InlineData("<solidColor/>", "solidColor")]
    public void An_unsupported_element_is_not_drawn_with_what_it_holds_and_is_reported(string content, string feature)
    {
        var drawing = Body(content + content);

        Assert.Empty(drawing.Root.Children);
        OrdinalAssert.Equal([$"The SVG feature '{feature}' is not supported and is not drawn."], Messages(drawing));
        Assert.Equal(HattatWarningKind.SvgFeatureNotSupported, drawing.Warnings[0].Kind);
    }

    [Fact]
    public void An_animation_in_a_shape_is_reported_and_the_shape_is_drawn()
    {
        var drawing = Body(Path + "><title>t</title><desc>d</desc><animate/><path d=\"M5 5 H6 V6\"/></path>");

        OrdinalAssert.Equal(["animate", "path"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
    }

    public static TheoryData<string, string> Unsupported => new()
    {
        { "clip-path", "url(#x)" },
        { "mask", "url(#x)" },
        { "filter", "blur(1px)" },
        { "marker", "url(#x)" },
        { "marker-start", "url(#x)" },
        { "marker-mid", "url(#x)" },
        { "marker-end", "url(#x)" },
        { "mix-blend-mode", "multiply" },
        { "vector-effect", "non-scaling-stroke" },
        { "paint-order", "stroke" },
        { "paint-order", "stroke markers fill" },
        { "transform-origin", "50% 50%" },
    };

    [Theory]
    [MemberData(nameof(Unsupported))]
    public void An_unsupported_attribute_or_property_is_reported_and_the_shape_drawn(string name, string value)
    {
        foreach (var content in new[]
        {
            Path + $" {name}=\"{value}\"/>",
            Path + $" style=\"{name}:{value}\"/>",
            Style($".c{{{name}:{value}}}") + Path + " class=\"c\"/>",
        })
        {
            var drawing = Body(content);

            OrdinalAssert.Equal([name], Features(drawing));
            OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
        }
    }

    public static TheoryData<string, string> UnsupportedProperties => new()
    {
        { "rotate", "45deg" },
        { "scale", "2" },
        { "scale", "0" },
        { "translate", "1px 2px" },
        { "offset-path", "path('M0 0H1')" },
        { "zoom", "2" },
        { "clip", "rect(0,0,0,0)" },
        { "mask-image", "url(#m)" },
        { "mask-border", "url(x) 1" },
        { "backdrop-filter", "blur(1px)" },
        { "-webkit-mask", "url(#m)" },
        { "-webkit-mask-image", "url(#m)" },
        { "-webkit-clip-path", "url(#m)" },
        { "-webkit-filter", "blur(1px)" },
        { "-webkit-transform", "scale(2)" },
        { "offset", "path('M0 0H1')" },
        { "-webkit-mask-box-image", "url(#m)" },
    };

    [Theory]
    [MemberData(nameof(UnsupportedProperties))]
    public void An_unsupported_property_of_CSS_is_reported_and_the_shape_drawn(string name, string value)
    {
        foreach (var content in new[]
        {
            Path + $" style=\"{name}:{value}\"/>",
            Style($".c{{{name}:{value}}}") + Path + " class=\"c\"/>",
        })
        {
            var drawing = Body(content);

            OrdinalAssert.Equal([name], Features(drawing));
            OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
        }
    }

    [Theory]
    [InlineData("<style>rect{width:20px;height:20px;fill:red}</style><rect/>", "width in CSS|height in CSS")]
    [InlineData("<style>.c{r:20px}</style><circle class=\"c\" r=\"5\"/>", "r in CSS")]
    [InlineData("<circle cx=\"30\" cy=\"30\" style=\"r:20px;fill:red\"/>", "r in CSS")]
    [InlineData("<style>rect{x:10px;y:10px;width:40px;height:40px}</style><rect/>", "x in CSS|y in CSS|width in CSS|height in CSS")]
    [InlineData("<path style=\"d:path('M0 0H1V1')\"/>", "d in CSS")]
    [InlineData("<rect width=\"40\" height=\"40\" style=\"rx:20px\"/>", "rx in CSS")]
    [InlineData("<rect width=\"40\" height=\"40\" ry=\"2\" style=\"ry:3px\"/>", "ry in CSS")]
    [InlineData("<rect width=\"40\" height=\"40\" ry=\"2\" style=\"rx:0\"/>", "rx in CSS")]
    [InlineData("<ellipse style=\"cx:1px;cy:1px;rx:2px;ry:2px\"/>", "cx in CSS|cy in CSS|rx in CSS|ry in CSS")]
    [InlineData("<rect width=\"50%\" height=\"4\" style=\"width:50px\"/>", "width in CSS")]
    [InlineData("<rect x=\"5\" width=\"4\" height=\"4\" style=\"x:0\"/>", "x in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" style=\"WIDTH:1em\"/>", "width in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" style=\"width:auto\"/>", "width in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" style=\"height:INHERIT\"/>", "height in CSS")]
    [InlineData("<rect x=\"5\" y=\"5\" width=\"4\" height=\"4\" style=\"x:unset;y:initial\"/>", "x in CSS|y in CSS")]
    [InlineData("<circle r=\"5\" style=\"r:initial\"/>", "r in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"2\" style=\"rx:auto\"/>", "rx in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"2\" ry=\"3\" style=\"ry:unset\"/>", "ry in CSS")]
    // The other radius that CSS gives too does not say what a radius follows, and a percentage of the width is not one of the height.
    [InlineData("<rect width=\"40\" height=\"40\" rx=\"30\" ry=\"30\" style=\"rx:auto;ry:auto\"/>", "rx in CSS|ry in CSS")]
    [InlineData("<ellipse cx=\"50\" cy=\"50\" rx=\"30\" ry=\"30\" style=\"rx:initial;ry:unset\"/>", "rx in CSS|ry in CSS")]
    [InlineData("<style>rect{ry:2px}</style><rect width=\"4\" height=\"4\" rx=\"2\" ry=\"2\" style=\"rx:auto\"/>", "rx in CSS")]
    [InlineData("<ellipse rx=\"10%\" ry=\"10%\" style=\"rx:auto\"/>", "rx in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"10%\" ry=\"10\" style=\"ry:auto\"/>", "ry in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"10%\" ry=\"10\" style=\"rx:auto\"/>", "rx in CSS")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"10\" ry=\"10%\" style=\"rx:auto\"/>", "rx in CSS")]
    // "inherit" takes the value of the parent, which is not looked up: it is said for every element but the root.
    [InlineData("<rect style=\"width:inherit;height:inherit;fill:red\"/>", "width in CSS|height in CSS")]
    [InlineData("<g style=\"x:30px\"><rect width=\"40\" height=\"40\" style=\"x:inherit\"/></g>", "x in CSS")]
    [InlineData("<circle r=\"0\" style=\"r:inherit\"/>", "r in CSS")]
    [InlineData("<path style=\"d:inherit\"/>", "d in CSS")]
    [InlineData("<path d=\"M0 0H1V1\" style=\"d:none\"/>", "d in CSS")]
    [InlineData("<path d=\"M0 0H1V1\" style=\"d:initial\"/>", "d in CSS")]
    // A keyword that a property does not have is not a declaration: the weaker one of the sheet stays.
    [InlineData("<style>rect{x:5px}.a{x:auto}</style><rect class=\"a\" width=\"4\" height=\"4\"/>", "x in CSS")]
    [InlineData("<style>rect{width:5px}.a{width:none}</style><rect class=\"a\" width=\"4\" height=\"4\"/>", "width in CSS")]
    public void Geometry_that_CSS_gives_is_reported(string content, string features)
    {
        OrdinalAssert.Equal(features.Split('|'), Features(Body(content)));
        Assert.Throws<HattatImageException>(() => Body(content, "viewBox=\"0 0 100 100\"", new SvgOptions { ThrowOnUnsupported = true }));
    }

    [Theory]
    [InlineData("<rect x=\"1\" y=\"2\" width=\"10\" height=\"10\" style=\"x:1px;y:2;width:10px;height:7.5pt\"/>")]
    [InlineData("<rect width=\"50%\" height=\"4\" style=\"width:50%\"/>")]
    [InlineData("<rect width=\"4\" height=\"4\" style=\"x:0;y:0px;rx:auto;ry:0\"/>")]
    [InlineData("<rect style=\"width:auto;height:initial;x:initial;y:unset;rx:initial;ry:auto\"/>")]
    [InlineData("<rect width=\"0\" height=\"auto\" style=\"width:auto;height:unset\"/>")]
    [InlineData("<circle r=\"0\" style=\"r:initial;cx:unset\"/>")]
    [InlineData("<rect width=\"4\" height=\"4\" rx=\"2\" ry=\"2\" style=\"rx:auto\"/>")]
    [InlineData("<rect x=\"5\" width=\"4\" height=\"4\" style=\"x:auto\"/>")]
    [InlineData("<circle r=\"5\" style=\"r:none\"/>")]
    [InlineData("<path style=\"d:initial\"/>")]
    [InlineData("<path d=\"none\" style=\"d:none\"/>")]
    [InlineData("<path d=\"M0 0H1V1\" style=\"d:auto\"/>")]
    [InlineData("<rect width=\"4\" height=\"4\" style=\"r:3px;cx:3px;d:path('M0 0')\"/>")]
    [InlineData("<path d=\"M0 0H1V1\" style=\"width:3px;x:2px;r:4px\"/>")]
    [InlineData("<g style=\"width:3px;x:2px\"><line x2=\"1\"/></g>")]
    [InlineData("<defs><rect style=\"width:3px\"/></defs>")]
    public void Geometry_of_CSS_that_changes_nothing_is_not_reported(string content) => Assert.Empty(Body(content).Warnings);

    [Theory]
    [InlineData("style=\"width:40px;height:40px\"", "width in CSS|height in CSS")]
    [InlineData("width=\"40\" height=\"40\" style=\"width:30px\"", "width in CSS")]
    [InlineData("width=\"100%\" style=\"height:0\"", "height in CSS")]
    public void A_size_that_CSS_gives_to_the_root_is_reported(string root, string features) =>
        OrdinalAssert.Equal(features.Split('|'), Features(Body(string.Empty, root)));

    [Theory]
    [InlineData("width=\"40\" height=\"40\" style=\"width:40px;height:30pt\"")]
    [InlineData("width=\"40\" style=\"width:100%;height:auto;max-width:100%\"")]
    [InlineData("style=\"width:100%;height:100%;x:3px\"")]
    [InlineData("width=\"40\" height=\"40\" style=\"width:auto;height:inherit\"")]
    [InlineData("width=\"40\" height=\"40\" style=\"width:initial;height:unset\"")]
    public void A_size_of_the_root_that_CSS_does_not_change_is_not_reported(string root) => Assert.Empty(Body(string.Empty, root).Warnings);

    [Theory]
    [InlineData("requiredExtensions", "urn:x")]
    [InlineData("systemLanguage", "xx")]
    [InlineData("requiredFeatures", "")]
    public void A_condition_on_an_element_is_reported_and_the_element_drawn(string name, string value)
    {
        foreach (var content in new[] { Path + $" {name}=\"{value}\"/>", $"<g {name}=\"{value}\">" + Path + "/></g>" })
        {
            var drawing = Body(content);

            OrdinalAssert.Equal([name], Features(drawing));
            OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
        }
    }

    [Theory]
    [InlineData("/* c */fill:#111111")]
    [InlineData("fill/**/:#111111")]
    [InlineData("fill:#111111/*x*/")]
    [InlineData("stroke:none;/* fill:red; */fill:#111111;/* not closed")]
    public void A_comment_in_a_style_attribute_is_passed_over(string style)
    {
        var content = Path + $" style=\"{style}\"/>";

        Assert.Equal("#111111", Fill(content), StringComparer.Ordinal);
        Assert.Empty(Body(content).Warnings);
    }

    [Fact]
    public void A_collapsed_shape_is_not_drawn()
    {
        var drawing = Body(Path + " visibility=\"collapse\"/>");

        Assert.Empty(drawing.Root.Children);
        Assert.Empty(drawing.Warnings);
    }

    [Theory]
    [InlineData("foo")]
    [InlineData("block none")]
    [InlineData("")]
    public void A_display_word_that_CSS_does_not_have_is_reported_and_the_shape_drawn(string word)
    {
        var drawing = Body(Path + $" style=\"display:{word}\"/>");

        OrdinalAssert.Equal(["display value"], Features(drawing));
        Assert.Single(drawing.Root.Children);
    }

    [Theory]
    [InlineData("foo")]
    [InlineData("block none")]
    [InlineData("")]
    [InlineData("var(--x)")]
    public void A_display_word_that_CSS_does_not_have_leaves_the_none_of_the_attribute_and_is_reported(string word)
    {
        var content = Path + $" display=\"none\" style=\"display:{word}\"/>";

        var drawing = Body(content);

        Assert.Empty(drawing.Root.Children);
        OrdinalAssert.Equal(["display value"], Features(drawing));
        Assert.Throws<HattatImageException>(() => Body(content, options: new SvgOptions { ThrowOnUnsupported = true }));
    }

    // Of an element that is not shown nothing but the unread word of "display" matters: a browser that knows the word would show it.
    [Theory]
    [InlineData("<style>.h{display:none}</style><path class=\"h\" d=\"M0 0H1V1\" style=\"display:var(--x)\" clip-path=\"url(#c)\"/>")]
    [InlineData("<g display=\"none\" style=\"display:foo;width:3px\" requiredExtensions=\"urn:x\"><text>a</text></g>")]
    [InlineData("<text display=\"none\" style=\"display:foo\">a</text>")]
    public void A_display_word_that_cannot_be_read_is_all_that_is_reported_of_what_is_not_shown(string content)
    {
        var drawing = Body(content);

        Assert.Empty(drawing.Root.Children);
        OrdinalAssert.Equal(["display value"], Features(drawing));
    }

    [Fact]
    public void A_display_word_that_cannot_be_read_on_a_root_that_is_not_shown_is_reported()
    {
        var drawing = Body(Path + "/>", "viewBox=\"0 0 100 100\" display=\"none\" style=\"display:foo\"");

        Assert.Empty(drawing.Root.Children);
        OrdinalAssert.Equal(["display value"], Features(drawing));
    }

    [Fact]
    public void A_display_word_that_CSS_does_not_have_leaves_the_none_of_an_earlier_rule()
    {
        var drawing = Body(Style(".a{display:none}.a{display:bogus}") + Path + " class=\"a\"/>");

        OrdinalAssert.Equal(["display value"], Features(drawing));
        Assert.Empty(drawing.Root.Children);
    }

    [Theory]
    [InlineData("inline")]
    [InlineData("BLOCK")]
    [InlineData("inline-block")]
    [InlineData("contents")]
    [InlineData("flex")]
    [InlineData("table-cell")]
    [InlineData("list-item")]
    [InlineData("-webkit-box")]
    [InlineData("inline flow-root")]
    [InlineData("initial")]
    [InlineData("unset")]
    [InlineData("revert")]
    public void A_display_word_of_CSS_shows_the_element_over_a_weaker_none(string word)
    {
        var drawing = Body(Path + $" display=\"none\" style=\"display:{word}\"/>");

        Assert.Single(drawing.Root.Children);
        Assert.Empty(drawing.Warnings);
    }

    [Fact]
    public void A_transform_property_of_a_style_is_reported()
    {
        var drawing = Body(Path + " style=\"transform:scale(2)\"/>");

        OrdinalAssert.Equal(["transform"], Features(drawing));
        OrdinalAssert.Equal([Outline + " fill=#000000 stroke=none"], Lines(drawing));
    }

    [Theory]
    [InlineData("clip-path:none;mask:none;filter:none;marker:none;marker-start:none;marker-mid:none;marker-end:none")]
    [InlineData("mix-blend-mode:normal;vector-effect:none;transform:none;clip-path:inherit;filter:initial")]
    [InlineData("offset:normal")]
    [InlineData("paint-order:normal")]
    [InlineData("paint-order:fill")]
    [InlineData("paint-order:fill stroke markers")]
    [InlineData("paint-order:markers")]
    [InlineData("transform-origin:0 0")]
    [InlineData("transform-origin:0px 0px")]
    [InlineData("font-family:sans-serif;font-size:4px;-inkscape-font-specification:x;text-anchor:middle;line-height:1.2;enable-background:new")]
    [InlineData("rotate:none;scale:none;translate:none;zoom:normal;clip:auto;mask-image:none;offset-path:none;backdrop-filter:none")]
    [InlineData("rotate:0deg;scale:1;translate:0px;zoom:1;mask-border:none;-webkit-mask:none;-webkit-transform:none;-webkit-filter:none")]
    [InlineData("rotate:0;scale:1 1;translate:0 0;zoom:100%;scale:100%")]
    [InlineData("shape-rendering:crispEdges;isolation:auto;--shade:red;clip-rule:evenodd;letter-spacing:0px;overflow:visible")]
    public void A_default_value_and_a_property_that_does_not_draw_are_not_reported(string style) =>
        Assert.Empty(Body(Path + $" style=\"{style}\"/>").Warnings);

    [Fact]
    public void A_path_length_is_reported_when_the_line_is_dashed()
    {
        Assert.Empty(Body(Path + " pathLength=\"10\" stroke=\"red\"/>").Warnings);
        OrdinalAssert.Equal(["pathLength"], Features(Body(Path + " pathLength=\"10\" stroke=\"red\" stroke-dasharray=\"1\"/>")));
    }

    [Theory]
    [InlineData("skewX(10)")]
    [InlineData("scale(2 3)")]
    [InlineData("matrix(1 1 0 1 0 0)")]
    public void A_stroke_in_an_uneven_shape_is_reported(string transform)
    {
        var drawing = Body($"<g transform=\"{transform}\">" + Path + " stroke=\"red\"/></g>");

        OrdinalAssert.Equal(
            ["The SVG feature 'stroke in a skewed or unevenly scaled shape' is not supported: the stroke is drawn with one width all along."],
            Messages(drawing));
        Assert.Single(drawing.Root.Children);
    }

    [Theory]
    [InlineData("rotate(30)")]
    [InlineData("scale(-2 2)")]
    [InlineData("translate(3 4) scale(5)")]
    public void A_stroke_in_an_evenly_scaled_shape_is_not_reported(string transform) =>
        Assert.Empty(Body(Path + $" stroke=\"red\" transform=\"{transform}\"/>").Warnings);

    [Fact]
    public void A_fill_in_an_uneven_shape_is_not_reported() => Assert.Empty(Body(Path + " transform=\"skewX(10)\"/>").Warnings);

    [Fact]
    public void Each_feature_is_reported_once_and_in_the_order_of_the_file()
    {
        var drawing = Body("<text/><use/><text/>" + Path + " filter=\"url(#a)\"/>" + Path + " filter=\"url(#b)\"/><use/>");

        OrdinalAssert.Equal(["text", "use", "filter"], Features(drawing));
    }

    [Fact]
    public void A_name_from_the_file_is_cut_to_40_characters()
    {
        var name = new string('n', 100);
        var drawing = Body($"<{name}/><rect width=\"1{name}\" height=\"1\"/>");

        OrdinalAssert.Equal([new string('n', 40), new string('n', 40) + " unit"], Features(drawing));
    }

    [Fact]
    public void A_drawing_has_at_most_100_warnings_and_one_for_the_rest()
    {
        var drawing = Body(string.Concat(Enumerable.Range(0, 150).Select(i => "<e" + i.ToString(CultureInfo.InvariantCulture) + "/>")));

        Assert.Equal(101, drawing.Warnings.Count);
        Assert.Equal("e99", Features(drawing)[99], StringComparer.Ordinal);
        Assert.Equal("More SVG features are not supported and are not drawn.", drawing.Warnings[100].Message, StringComparer.Ordinal);
    }

    [Fact]
    public void Exactly_100_features_have_no_warning_for_the_rest()
    {
        var drawing = Body(string.Concat(Enumerable.Range(0, 100).Select(i => "<e" + i.ToString(CultureInfo.InvariantCulture) + "/>")));

        Assert.Equal(100, drawing.Warnings.Count);
        Assert.Equal("e99", Features(drawing)[99], StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("<text/>", "The SVG feature 'text' is not supported and is not drawn.")]
    [InlineData("<style>a b{}</style>", "The SVG feature 'descendant selector' is not supported and is not drawn.")]
    [InlineData("<path d=\"M0 0 H1 V1\" stroke=\"red\" transform=\"skewX(1)\"/>",
        "The SVG feature 'stroke in a skewed or unevenly scaled shape' is not supported: the stroke is drawn with one width all along.")]
    public void With_the_option_the_first_unsupported_feature_fails_the_reading(string content, string message)
    {
        var file = $"<svg xmlns=\"{SvgTrees.Namespace}\">{content}<use/></svg>";

        var exception = Assert.Throws<HattatImageException>(() => Read(file, new SvgOptions { ThrowOnUnsupported = true }));

        Assert.Equal(message, exception.Message, StringComparer.Ordinal);
    }

    [Fact]
    public void With_the_option_a_drawing_that_is_supported_is_read()
    {
        var drawing = Read($"<svg xmlns=\"{SvgTrees.Namespace}\">{Path}/></svg>", new SvgOptions { ThrowOnUnsupported = true });

        Assert.Single(drawing.Root.Children);
    }

    [Fact]
    public void A_name_of_a_message_shows_no_control_or_format_characters()
    {
        var report = new SvgReport(false);

        report.Unsupported("a\r\n\u200Eb\u2028c");

        var expected = "The SVG feature 'a\uFFFD\uFFFD\uFFFDb\uFFFDc' is not supported and is not drawn.";
        Assert.Equal(expected, report.Warnings[0].Message, StringComparer.Ordinal);
    }

    [Fact]
    public void A_name_is_not_cut_in_the_middle_of_a_character()
    {
        var report = new SvgReport(false);

        report.Unsupported(new string('a', 39) + "\U0001F4D6z");

        var expected = $"The SVG feature '{new string('a', 39)}' is not supported and is not drawn.";
        Assert.Equal(expected, report.Warnings[0].Message, StringComparer.Ordinal);
    }

    [Fact]
    public void The_culture_of_the_thread_does_not_change_the_styles()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            var drawing = Body(
                Path + " style=\"FILL:RED;FILL-OPACITY:0.5;STROKE:BLUE;STROKE-LINEJOIN:MITER;stroke-width:1.5IN\" visibility=\"VISIBLE\"/>",
                "viewBox=\"0 0 1.5 1.5\" WIDTH=\"1\"");

            OrdinalAssert.Equal(
                [Outline + " fill=#FF000080 stroke=#0000FF width=144 cap=Butt join=Miter miter=4 dash=[] offset=0"],
                Lines(drawing));
            Assert.Empty(drawing.Warnings);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
