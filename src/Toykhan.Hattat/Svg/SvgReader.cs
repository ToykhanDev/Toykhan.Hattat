using System.Globalization;
using System.Text;
using System.Xml;

namespace Toykhan.Hattat.Svg;

/// <summary>
/// An element of an SVG file as it was read: its name, the attributes that are used, its child elements and, for a style sheet, its text.
/// </summary>
internal sealed class SvgElement(string name)
{
    public string Name { get; } = name;

    public Dictionary<string, string>? Attributes { get; set; }

    public List<SvgElement> Children { get; } = [];

    public StringBuilder? Text { get; set; }

    public string? this[string attribute] => Attributes is not null && Attributes.TryGetValue(attribute, out var value) ? value : null;
}

/// <summary>
/// Reads an SVG file into a drawing of shapes and groups, with the styles applied and the transforms composed. The file is not trusted: nothing
/// outside it is opened (a document type is passed over, and a reference to an entity fails the reading), its size, the depth and number of its
/// elements, the commands of its paths and the dashes of its lines are limited, and what is refused is refused with
/// <see cref="HattatImageException"/>.
/// </summary>
internal static class SvgReader
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const int MaxDepth = 64;
    private const int MaxElements = 50_000;

    /// <summary>Refuses options that no file can be read with, before anything is read.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="SvgOptions.MaxBytes"/> is not above 0.</exception>
    public static void Check(SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxBytes, "The largest size of an SVG must be greater than 0.");
        }
    }

    public static SvgDrawing Read(byte[] bytes, SvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        Check(options);
        if (bytes.Length > options.MaxBytes)
        {
            throw new HattatImageException(string.Create(CultureInfo.InvariantCulture, $"The SVG is larger than {options.MaxBytes} bytes."));
        }

        if (bytes is [0x1F, 0x8B, ..])
        {
            throw new HattatImageException("The SVG is compressed (svgz), which is not supported: decompress it first.");
        }

        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var sheets = new List<SvgElement>();
        var root = Parse(bytes, ids, sheets);
        return new SvgBuilder(new SvgReport(options.ThrowOnUnsupported)).Drawing(root, ids, sheets);
    }

    // The tree of the elements of SVG. Elements of other namespaces are left out with all they hold, but count to the limits.
    private static SvgElement Parse(byte[] bytes, Dictionary<string, string> ids, List<SvgElement> sheets)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        var line = 0;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            SvgElement? root = null;
            var rootNamespace = string.Empty;

            // The open elements; null for one that is left out.
            var open = new Stack<SvgElement?>();
            var count = 0;
            while (reader.Read())
            {
                line = (reader as IXmlLineInfo)?.LineNumber ?? 0;
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (reader.Depth >= MaxDepth)
                        {
                            throw new HattatImageException($"The elements of the SVG are more than {MaxDepth} deep.");
                        }

                        if (++count > MaxElements)
                        {
                            throw new HattatImageException("The SVG has more than 50,000 elements.");
                        }

                        SvgElement? element = null;
                        var empty = reader.IsEmptyElement;
                        if (root is null)
                        {
                            rootNamespace = reader.NamespaceURI;
                            if (reader.LocalName != "svg" || rootNamespace is not ("" or SvgNamespace))
                            {
                                throw new HattatImageException("The file is not an SVG: its root element is not svg.");
                            }

                            element = root = Element(reader, ids);
                        }
                        else if (open.Peek() is { } parent && (reader.NamespaceURI == SvgNamespace || reader.NamespaceURI == rootNamespace))
                        {
                            element = Element(reader, ids);
                            parent.Children.Add(element);
                            if (element.Name == "style")
                            {
                                sheets.Add(element);
                            }
                        }

                        if (!empty)
                        {
                            open.Push(element);
                        }

                        break;
                    case XmlNodeType.EndElement:
                        open.Pop();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                        if (open.Count > 0 && open.Peek() is { Name: "style" } style)
                        {
                            (style.Text ??= new StringBuilder()).Append(reader.Value);
                        }

                        break;
                }
            }

            // A reader that does not fail has read a root element.
            return root!;
        }
        catch (Exception exception) when (exception is XmlException or ArgumentException or NotSupportedException or InvalidOperationException
            or FormatException or ArithmeticException or IndexOutOfRangeException)
        {
            // The message of the XML reader may name parts of the file, so it is not passed on.
            var at = exception is XmlException xml ? xml.LineNumber : line;
            throw new HattatImageException(string.Create(
                CultureInfo.InvariantCulture, $"The SVG cannot be read as XML (line {at}): it is not well-formed or refers to an entity."));
        }
    }

    // The element where the reader is, with its attributes that have no namespace.
    private static SvgElement Element(XmlReader reader, Dictionary<string, string> ids)
    {
        var element = new SvgElement(reader.LocalName);
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length == 0 && IsUsed(reader.LocalName))
            {
                (element.Attributes ??= new Dictionary<string, string>(StringComparer.Ordinal))[reader.LocalName] = reader.Value;
            }
        }

        reader.MoveToElement();
        if (element["id"] is { } id)
        {
            ids.TryAdd(id, element.Name);
        }

        return element;
    }

    private static bool IsUsed(string attribute) => attribute is
        "id" or "class" or "style" or "transform" or "d" or "points" or "x" or "y" or "width" or "height" or "cx" or "cy" or "r" or "rx" or "ry"
        or "x1" or "y1" or "x2" or "y2" or "viewBox" or "preserveAspectRatio" or "pathLength" or "media" or "type"
        or "fill" or "fill-rule" or "fill-opacity" or "stroke" or "stroke-width" or "stroke-linecap" or "stroke-linejoin" or "stroke-miterlimit"
        or "stroke-dasharray" or "stroke-dashoffset" or "stroke-opacity" or "color" or "visibility" or "display" or "opacity"
        or "clip-path" or "mask" or "filter" or "marker" or "marker-start" or "marker-mid" or "marker-end" or "mix-blend-mode" or "vector-effect"
        or "paint-order" or "transform-origin" or "requiredExtensions" or "systemLanguage" or "requiredFeatures";
}
