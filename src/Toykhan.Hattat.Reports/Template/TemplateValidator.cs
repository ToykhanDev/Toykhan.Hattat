using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// Checks a template before any row is read, and finds all that is wrong with it, not only the first. The errors are in the order of the template
/// (the page,
/// the groups, the sorting, then each section followed by its elements), so the same template has the same errors in the same order.
/// </summary>
internal static class TemplateValidator
{
    private const int MaxGroups = 3;

    // The units of the report are 1/65,536 of a point, whole numbers; a length is rounded down to them. A part that lies outside what it is in by 0.1
    // mm or less
    // is in: a form that is designed to the edge of a page is not refused for the rounding of its measures.
    private const double UnitsPerPoint = 65_536;
    private const long FitTolerance = 18_577;

    /// <summary>Finds the errors of a template.</summary>
    /// <param name="template">The template.</param>
    /// <param name="fonts">The fonts that the styles of the texts are tried with; the collection is frozen by it, as by any layout.</param>
    /// <returns>The errors, empty when the template is right.</returns>
    internal static IReadOnlyList<ReportTemplateError> Validate(ReportTemplate template, FontCollection fonts)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(fonts);
        var run = new Run(template, fonts);
        run.Check();
        return run.Errors;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static long Units(Length length) => (long)Math.Floor(length.Points * UnitsPerPoint);

    // The text of an error that a library call gave: its own message, without what the runtime adds to it (the name of the parameter and the value,
    // which are
    // written in the language of the machine).
    private static string Plain(string message)
    {
        var end = message.Length;
        foreach (var mark in new[] { "\r", "\n", " (Parameter '" })
        {
            var at = message.IndexOf(mark, StringComparison.Ordinal);
            if (at >= 0 && at < end)
            {
                end = at;
            }
        }

        return message[..end];
    }

    private sealed class Run(ReportTemplate template, FontCollection fonts)
    {
        private readonly List<ReportTemplateError> _errors = [];

        // The result of the trial of a style, which is made once for each style.
        private readonly Dictionary<TextStyle, string?> _styles = [];

        // The width of the content area of the page in units, or null when the page and the margins do not make one.
        private long? _contentWidth;

        public IReadOnlyList<ReportTemplateError> Errors => _errors;

        public void Check()
        {
            CheckPage();
            CheckKeys(template.Groups, "Groups", MaxGroups);
            CheckKeys(template.Sorting, "Sorting", int.MaxValue);
            CheckColumnsUsedOnce();
            CheckSections();
        }

        private void Add(string path, string message) => _errors.Add(new ReportTemplateError(path, message));

        // The conditions of Document.AddPage, which a page of the report would be refused for: a size that was not made, a margin below 0, and
        // margins that take all of a side.
        private void CheckPage()
        {
            var size = template.PageSize;
            var sizeIsRight = size.Width.Points > 0 && size.Height.Points > 0;
            if (!sizeIsRight)
            {
                Add("PageSize", "The page size has no width or no height.");
            }

            var marginsAreRight = true;
            foreach (var (name, margin) in new[] { ("MarginLeft", template.MarginLeft), ("MarginTop", template.MarginTop), ("MarginRight",
                template.MarginRight), ("MarginBottom", template.MarginBottom) })
            {
                if (margin.Points < 0)
                {
                    Add(name, "A margin is not below 0.");
                    marginsAreRight = false;
                }
            }

            if (!sizeIsRight || !marginsAreRight)
            {
                return;
            }

            var contentIsRight = true;
            if (template.MarginLeft.Points + template.MarginRight.Points >= size.Width.Points)
            {
                Add("MarginRight", "The left and the right margin together must be less than the width of the page.");
                contentIsRight = false;
            }

            if (template.MarginTop.Points + template.MarginBottom.Points >= size.Height.Points)
            {
                Add("MarginBottom", "The top and the bottom margin together must be less than the height of the page.");
                contentIsRight = false;
            }

            if (contentIsRight)
            {
                _contentWidth = Units(Length.Pt(size.Width.Points - template.MarginLeft.Points - template.MarginRight.Points));
            }
        }

        // The height of the content area in units, or null when there is none.
        private long? ContentHeight()
        {
            var size = template.PageSize;
            var marginsAreRight = template.MarginTop.Points >= 0 && template.MarginBottom.Points >= 0;
            if (!(size.Height.Points > 0) || !marginsAreRight || template.MarginTop.Points + template.MarginBottom.Points >= size.Height.Points)
            {
                return null;
            }

            return Units(Length.Pt(size.Height.Points - template.MarginTop.Points - template.MarginBottom.Points));
        }

        private void CheckKeys(IReadOnlyList<ReportSortKey> keys, string name, int most)
        {
            if (keys.Count > most)
            {
                Add(name, $"There are {keys.Count} keys and the most is {most}.");
            }

            for (var i = 0; i < keys.Count; i++)
            {
                var path = $"{name}[{i.ToString(CultureInfo.InvariantCulture)}]";
                if (keys[i] is null)
                {
                    Add(path, "The key is null.");
                }
                else if (string.IsNullOrEmpty(keys[i].Column))
                {
                    Add(path, "The name of the column is empty.");
                }
            }
        }

        // A column is named once in the groups and the sorting together; the second naming is the error.
        private void CheckColumnsUsedOnce()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (list, name) in new[] { (template.Groups, "Groups"), (template.Sorting, "Sorting") })
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var column = list[i]?.Column;
                    if (!string.IsNullOrEmpty(column) && !seen.Add(column))
                    {
                        Add($"{name}[{i.ToString(CultureInfo.InvariantCulture)}]", "The column is already a key of the groups or the sorting.");
                    }
                }
            }
        }

        private void CheckSections()
        {
            var sections = template.Sections;
            var firstOf = new Dictionary<(ReportSectionKind, int), int>();
            for (var i = 0; i < sections.Count; i++)
            {
                var path = $"Sections[{i.ToString(CultureInfo.InvariantCulture)}]";
                var section = sections[i];
                if (section is null)
                {
                    Add(path, "The section is null.");
                    continue;
                }

                CheckSection(section, path, i, firstOf);
                for (var j = 0; j < section.Elements.Count; j++)
                {
                    CheckElement(section, section.Elements[j], $"{path}.Elements[{j.ToString(CultureInfo.InvariantCulture)}]");
                }
            }

            CheckPageBands();
        }

        private void CheckSection(ReportSection section, string path, int index, Dictionary<(ReportSectionKind, int), int> firstOf)
        {
            var kindIsDefined = Enum.IsDefined(section.Kind);
            if (!kindIsDefined)
            {
                Add(path, "The kind of the section is not one of the defined values.");
            }

            var isGroup = section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.GroupFooter;
            var levelIsRight = true;
            if (kindIsDefined)
            {
                var most = Math.Min(template.Groups.Count, MaxGroups);
                if (isGroup && (section.GroupLevel < 1 || section.GroupLevel > most))
                {
                    Add(path, most == 0
                        ? "A group section needs a group, and the template has none."
                        : $"The group level of a group section is from 1 to {Number(most)}, the number of the groups.");
                    levelIsRight = false;
                }
                else if (!isGroup && section.GroupLevel != 0)
                {
                    Add(path, "The group level of a section that is not a group header or a group footer is 0.");
                    levelIsRight = false;
                }
            }

            if (kindIsDefined && levelIsRight && !firstOf.TryAdd((section.Kind, section.GroupLevel), index))
            {
                Add(path, $"A section of this kind and level is already Sections[{Number(firstOf[(section.Kind, section.GroupLevel)])}].");
            }

            if (!(section.Height.Points > 0))
            {
                Add(path, "The height of the section is not above 0.");
            }

            if (section.StartOnNewPage && section.Kind is not (ReportSectionKind.GroupHeader or ReportSectionKind.Detail))
            {
                Add(path, "A new page can be started by a group header and a detail only.");
            }

            if (section.RepeatOnEveryPage && section.Kind != ReportSectionKind.GroupHeader)
            {
                Add(path, "Only a group header can be repeated on every page.");
            }
        }

        // The page header and the page footer that are printed have to leave a body: they are shorter than the content area together.
        private void CheckPageBands()
        {
            var contentHeight = ContentHeight();
            if (contentHeight is not { } content)
            {
                return;
            }

            long total = 0;
            string? last = null;
            foreach (var kind in new[] { ReportSectionKind.PageHeader, ReportSectionKind.PageFooter })
            {
                for (var i = 0; i < template.Sections.Count; i++)
                {
                    var section = template.Sections[i];
                    if (section is { Print: true } && section.Kind == kind && section.Height.Points > 0)
                    {
                        total += Units(section.Height);
                        last = $"Sections[{i.ToString(CultureInfo.InvariantCulture)}]";
                        break;
                    }
                }
            }

            if (last is not null && total >= content)
            {
                Add(last, "The page header and the page footer are not shorter than the content area together, so there is no room for the body.");
            }
        }

        private void CheckElement(ReportSection section, ReportElement? element, string path)
        {
            switch (element)
            {
                case null:
                    Add(path, "The element is null.");
                    return;
                case ReportTextElement text:
                    CheckText(section, text, path);
                    break;
                case LineElement line:
                    CheckLine(section, line, path);
                    break;
                case RectangleElement rectangle:
                    CheckRectangle(section, rectangle, path);
                    break;
                case ImageElement image:
                    CheckImage(section, image, path);
                    break;
                default:
                    Add(path, "The type of the element is not one that this library knows.");
                    return;
            }
        }

        private void CheckText(ReportSection section, ReportTextElement text, string path)
        {
            var sizeIsRight = true;
            if (!(text.Width.Points > 0) || !(text.Height.Points > 0))
            {
                Add(path, "The width and the height of the text are not above 0.");
                sizeIsRight = false;
            }

            if (text.MaxLines is < 1)
            {
                Add(path, "The most lines is not 1 or more.");
            }

            if (!Enum.IsDefined(text.Align))
            {
                Add(path, "The alignment is not one of the defined values.");
            }

            if (!Enum.IsDefined(text.Direction))
            {
                Add(path, "The direction is not one of the defined values.");
            }

            if (!Enum.IsDefined(text.VerticalAlign))
            {
                Add(path, "The vertical alignment is not one of the defined values.");
            }

            var isPageBand = section.Kind is ReportSectionKind.PageHeader or ReportSectionKind.PageFooter;
            if (text.CanGrow && (isPageBand || text is PageNumberElement))
            {
                Add(path, text is PageNumberElement
                    ? "A page number does not grow."
                    : "A text in a page header or a page footer does not grow.");
            }

            CheckStyle(text.Style, path);
            CheckKind(section, text, path);
            if (sizeIsRight)
            {
                CheckPlace(section, text, path, text.Width, text.Height);
            }
        }

        // What each kind of text needs besides what all texts need.
        private void CheckKind(ReportSection section, ReportTextElement text, string path)
        {
            switch (text)
            {
                case StaticTextElement staticText:
                    if (staticText.Text is null)
                    {
                        Add(path, "The text is null; an empty text is meant by an empty string.");
                    }

                    break;
                case ColumnElement column:
                    CheckName(column.Column, "The name of the column is empty.", path);
                    CheckFormat(column.Format, path);
                    break;
                case ParameterElement parameter:
                    CheckName(parameter.Name, "The name of the parameter is empty.", path);
                    CheckFormat(parameter.Format, path);
                    break;
                case AggregateElement aggregate:
                    CheckAggregate(section, aggregate, path);
                    break;
                case PageNumberElement number:
                    CheckName(number.Pattern, "The pattern of the page number is empty.", path);
                    break;
                default:
                    Add(path, "The type of the element is not one that this library knows.");
                    break;
            }
        }

        private void CheckName(string? name, string message, string path)
        {
            if (string.IsNullOrEmpty(name))
            {
                Add(path, message);
            }
        }

        private void CheckAggregate(ReportSection section, AggregateElement aggregate, string path)
        {
            if (section.Kind == ReportSectionKind.Detail)
            {
                Add(path, "An aggregate cannot be in a detail.");
            }

            if (!Enum.IsDefined(aggregate.Function))
            {
                Add(path, "The function of the aggregate is not one of the defined values.");
            }
            else if (aggregate.Function == AggregateFunction.Sum && string.IsNullOrEmpty(aggregate.Column))
            {
                Add(path, "A sum needs the name of a column.");
            }
            else if (aggregate.Column is { Length: 0 })
            {
                Add(path, "The name of the column of the aggregate is empty; a count of the rows has no column.");
            }

            CheckFormat(aggregate.Format, path);
        }

        private void CheckFormat(ReportFormat? format, string path)
        {
            if (format is not null && ReportFormatRules.Problem(format) is { } problem)
            {
                Add(path, problem);
            }
        }

        // A style is tried with an empty text, once for each style: the layout refuses a size or a weight that is outside what is allowed, and it
        // says that a family is
        // not registered, which is an error here even when the fallback chain would draw the text. The other things that a layout says about fonts
        // are not errors.
        private void CheckStyle(TextStyle? style, string path)
        {
            if (style is null)
            {
                Add(path, "The element has no text style.");
                return;
            }

            if (!_styles.TryGetValue(style, out var problem))
            {
                problem = TryStyle(style);
                _styles.Add(style, problem);
            }

            if (problem is not null)
            {
                Add(path, problem);
            }
        }

        private string? TryStyle(TextStyle style)
        {
            // The layout takes no family for the family of the fallback chain; a template says which font its text is set in.
            if (string.IsNullOrWhiteSpace(style.FontFamily))
            {
                return "The text style is not right: it has no font family.";
            }

            try
            {
                var layout = TextLayout.Create(string.Empty, style, fonts);
                foreach (var warning in layout.Warnings)
                {
                    if (warning.Kind == HattatWarningKind.FontFamilyNotFound)
                    {
                        return $"The font family '{style.FontFamily}' of the text style is not registered in the fonts of the report.";
                    }
                }

                return null;
            }
            catch (ArgumentException exception)
            {
                return $"The text style is not right: {Plain(exception.Message)}";
            }
            catch (HattatFontException exception)
            {
                return $"The font of the text style cannot be used: {exception.Message}";
            }
        }

        private void CheckLine(ReportSection section, LineElement line, string path)
        {
            var sizeIsRight = true;
            if (!Enum.IsDefined(line.Orientation))
            {
                Add(path, "The orientation of the line is not one of the defined values.");
                sizeIsRight = false;
            }

            if (!(line.Length.Points > 0))
            {
                Add(path, "The length of the line is not above 0.");
                sizeIsRight = false;
            }

            if (line.Thickness.Points < 0)
            {
                Add(path, "The thickness of the line is below 0.");
                sizeIsRight = false;
            }

            if (line.StretchToSection && line.Orientation == LineOrientation.Horizontal)
            {
                Add(path, "A horizontal line cannot be stretched to the section.");
            }

            if (sizeIsRight)
            {
                var horizontal = line.Orientation == LineOrientation.Horizontal;
                CheckPlace(section, line, path, horizontal ? line.Length : line.Thickness, horizontal ? line.Thickness : line.Length);
            }
        }

        private void CheckRectangle(ReportSection section, RectangleElement rectangle, string path)
        {
            var sizeIsRight = true;
            if (!(rectangle.Width.Points > 0) || !(rectangle.Height.Points > 0))
            {
                Add(path, "The width and the height of the rectangle are not above 0.");
                sizeIsRight = false;
            }

            if (rectangle.StrokeWidth.Points < 0)
            {
                Add(path, "The width of the outline is below 0.");
            }

            if (sizeIsRight)
            {
                CheckPlace(section, rectangle, path, rectangle.Width, rectangle.Height);
            }
        }

        private void CheckImage(ReportSection section, ImageElement image, string path)
        {
            var sizeIsRight = true;
            if (!(image.Width.Points > 0) || !(image.Height.Points > 0))
            {
                Add(path, "The width and the height of the image are not above 0.");
                sizeIsRight = false;
            }

            var hasKey = !string.IsNullOrEmpty(image.Key);
            var hasColumn = !string.IsNullOrEmpty(image.Column);
            if (hasKey == hasColumn)
            {
                Add(path, hasKey
                    ? "The image has a key and a column; one of them is given, not both."
                    : "The image has neither a key nor a column; one of them is given.");
            }

            if (!Enum.IsDefined(image.Align))
            {
                Add(path, "The alignment of the image is not one of the defined values.");
            }

            if (sizeIsRight)
            {
                CheckPlace(section, image, path, image.Width, image.Height);
            }
        }

        // The part lies inside the content area and inside the section, with a margin of 0.1 mm on each side. The vertical place of the elements of a
        // section that has
        // no height is not looked at (the section is the error), and nor is the horizontal place when the page has no content area (the page is).
        private void CheckPlace(ReportSection section, ReportElement element, string path, Length width, Length height)
        {
            var left = Units(element.X);
            var top = Units(element.Y);
            if (_contentWidth is { } contentWidth && (left < -FitTolerance || left + Units(width) > contentWidth + FitTolerance))
            {
                Add(path, "The element is not inside the width of the content area.");
            }

            if (section.Height.Points > 0 && (top < -FitTolerance || top + Units(height) > Units(section.Height) + FitTolerance))
            {
                Add(path, "The element is not inside the height of the section.");
            }
        }
    }
}
