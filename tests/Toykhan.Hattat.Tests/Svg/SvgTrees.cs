using System.Globalization;
using System.Text;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Svg;

namespace Toykhan.Hattat.Tests.Svg;

/// <summary>Reads drawings for the tests of the reader, and writes their trees and warnings as lines of text.</summary>
internal static class SvgTrees
{
    public const string Namespace = "http://www.w3.org/2000/svg";

    public static SvgDrawing Read(string svg, SvgOptions? options = null) =>
        SvgReader.Read(Encoding.UTF8.GetBytes(svg), options ?? new SvgOptions());

    /// <summary>A drawing of 100 by 100 units with the given content.</summary>
    public static SvgDrawing Body(string content, string root = "viewBox=\"0 0 100 100\"", SvgOptions? options = null) =>
        Read($"<svg xmlns=\"{Namespace}\" {root}>{content}</svg>", options);

    /// <summary>The parts of the root, a line for each, those of a group indented and closed with "end".</summary>
    public static string[] Lines(SvgDrawing drawing)
    {
        var lines = new List<string>();
        foreach (var child in drawing.Root.Children)
        {
            Add(lines, child, string.Empty);
        }

        return [.. lines];
    }

    public static string[] Messages(SvgDrawing drawing) => [.. drawing.Warnings.Select(warning => warning.Message)];

    /// <summary>The features that the warnings name, the text between the first and the last quote.</summary>
    public static string[] Features(SvgDrawing drawing) =>
    [
        .. drawing.Warnings.Select(warning =>
        {
            var message = warning.Message;
            var from = message.IndexOf('\'', StringComparison.Ordinal);
            return from < 0 ? message : message[(from + 1)..message.LastIndexOf('\'')];
        }),
    ];

    public static string Number(double value) => (Math.Round(value, 4) + 0.0).ToString("0.####", CultureInfo.InvariantCulture);

    public static string Paint(Color color) => color.Alpha == 0 ? "none" : color.ToString();

    /// <summary>The verbs and points of a shape, as "M1,2 L3,4 C5,6 7,8 9,10 Z".</summary>
    public static string Outline(SvgShape shape)
    {
        var text = new StringBuilder();
        var next = 0;
        foreach (var verb in shape.Verbs)
        {
            var (letter, count) = verb switch
            {
                PathVerb.Move => ('M', 1),
                PathVerb.Line => ('L', 1),
                PathVerb.Cubic => ('C', 3),
                _ => ('Z', 0),
            };
            text.Append(text.Length > 0 ? " " : string.Empty).Append(letter);
            for (var i = 0; i < count; i++)
            {
                var point = shape.Points[next++];
                text.Append(i == 0 ? string.Empty : " ").Append(Number(point.X)).Append(',').Append(Number(point.Y));
            }
        }

        Assert.Equal(shape.Points.Count, next);
        return text.ToString();
    }

    private static void Add(List<string> lines, SvgNode node, string indent)
    {
        if (node is SvgGroup group)
        {
            lines.Add($"{indent}group alpha={group.Alpha.ToString(CultureInfo.InvariantCulture)}");
            foreach (var child in group.Children)
            {
                Add(lines, child, indent + "  ");
            }

            lines.Add($"{indent}end");
            return;
        }

        var shape = (SvgShape)node;
        var line = new StringBuilder(indent).Append(Outline(shape)).Append(" fill=").Append(Paint(shape.Fill));
        if (shape.EvenOdd)
        {
            line.Append(" evenodd");
        }

        line.Append(" stroke=").Append(Paint(shape.StrokeColor));
        if (shape.Stroke is { } stroke)
        {
            line.Append(" width=").Append(Number(stroke.Width)).Append(" cap=").Append(stroke.Cap).Append(" join=").Append(stroke.Join)
                .Append(" miter=").Append(Number(stroke.MiterLimit)).Append(" dash=[").Append(string.Join(' ', stroke.Dashes.Select(Number)))
                .Append("] offset=").Append(Number(stroke.DashOffset));
        }

        var m = shape.Transform;
        if (m != SvgMatrix.Identity)
        {
            line.Append(" m=[").Append(string.Join(' ', new[] { m.A, m.B, m.C, m.D, m.E, m.F }.Select(Number))).Append(']');
        }

        lines.Add(line.ToString());
    }
}
