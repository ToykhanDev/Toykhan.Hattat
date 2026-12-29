using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>
/// Checks a template before any row is read, and finds all that is wrong with it, not only the first: an error is not a reason to skip a check
/// that does not depend on it (a margin below 0 does not hide an element that is too wide, a size of 0 does not hide the place). The errors are in
/// the order of the template (the page, the groups, the sorting, then each section followed by its elements), so the same template has the same
/// errors in the same order.
/// </summary>
internal static class TemplateValidator
{
    private const int MaxGroups = 3;

    // The units of the report are 1/65,536 of a point, whole numbers; a length is rounded down to them (ReportUnits). A part that lies outside
    // what it is in by 0.1 mm or less is in: a form that is designed to the edge of a page is not refused for the rounding of its measures.
    private const long FitTolerance = ReportUnits.FitTolerance;

    // The most points that the overshoot of an element is measured as: what a length in units holds (ReportUnits.Limit), so that the sum of two
    // lengths that are far out does not leave the range that a length has.
    private const double MostPoints = (double)ReportUnits.Limit / ReportUnits.PerPoint;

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

    private static long Units(Length length) => ReportUnits.Of(length);

    // A width, a height or a length is above 0 in the units of the engine, not only in points: one that is above 0 and less than a unit is 0 units
    // (a layout that is made from it is refused, and there is nothing to print). A thickness may be 0, and is not told with this.
    private static bool IsAbove0(Length length) => Units(length) > 0;

    // How far a part passes the edge that it is inside of, in units rounded down (a part that is inside has a number that is 0 or below). The
    // distance is found in points and made a number of units once, so that the margin of 0.1 mm is applied to the distance itself: a part that is
    // 0.1 mm out is in, whatever the rounding of the two measures it is made of.
    private static long Passes(double points) => Units(Length.Pt(Math.Clamp(points, -MostPoints, MostPoints)));

    // The text of an error that a library call gave: its own message, without what the runtime adds to it (the name of the parameter and the value,
    // which are written in the language of the machine).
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
        private readonly Dictionary<TextStyle, IReadOnlyList<string>> _styles = [];

        // A page of a document that is thrown away, which the dashes of the patterns are tried on, so that the check refuses what the drawing would.
        private Page? _trial;

        // The width and the height of the content area of the page in points, or null when the page and the margins do not make one. They are
        // found apart: a side that is wrong does not hide the other.
        private double? _contentWidth;
        private double? _contentHeight;

        public IReadOnlyList<ReportTemplateError> Errors => _errors;

        private Page Trial => _trial ??= new Document(new DocumentOptions { Fonts = fonts }).AddPage(PageSize.A4, Length.Zero);

        public void Check()
        {
            CheckPage();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            CheckKeys(template.Groups, "Groups", ReportPaths.Group, MaxGroups, keys);
            CheckKeys(template.Sorting, "Sorting", ReportPaths.Sorting, int.MaxValue, keys);
            CheckSections();
        }

        private void Add(string path, string message) => _errors.Add(new ReportTemplateError(path, message));

        // The conditions of Document.AddPage, which a page of the report would be refused for: a size that was not made, a margin below 0, and
        // margins that take all of a side. The errors come in the order of the fields of the template; the width and the height are checked apart.
        private void CheckPage()
        {
            var size = template.PageSize;
            var widthIsRight = IsAbove0(size.Width);
            var heightIsRight = IsAbove0(size.Height);
            if (!widthIsRight || !heightIsRight)
            {
                Add("PageSize", "The page size has no width or no height.");
            }

            if (template.MarginLeft.Points < 0)
            {
                Add("MarginLeft", "A margin is not below 0.");
            }

            if (template.MarginTop.Points < 0)
            {
                Add("MarginTop", "A margin is not below 0.");
            }

            _contentWidth = CheckFarMargin(
                "MarginRight",
                template.MarginLeft,
                template.MarginRight,
                widthIsRight ? size.Width.Points : null,
                "The left and the right margin together must be less than the width of the page.");
            _contentHeight = CheckFarMargin(
                "MarginBottom",
                template.MarginTop,
                template.MarginBottom,
                heightIsRight ? size.Height.Points : null,
                "The top and the bottom margin together must be less than the height of the page.");
        }

        // The right (or the bottom) margin: it is not below 0, and with the left (the top) margin it leaves some of the page. A margin below 0 is
        // its own error and is not counted in what the margins take (it is no less than 0 when it is put right), so a margin that fills the page by
        // itself is told whatever the other is. Returns what is left in points, or null when it cannot be told (a side of the page is wrong, which
        // has its own error) or there is none.
        private double? CheckFarMargin(string name, Length near, Length far, double? extent, string message)
        {
            if (far.Points < 0)
            {
                Add(name, "A margin is not below 0.");
            }

            if (extent is not { } page)
            {
                return null;
            }

            var taken = Math.Max(near.Points, 0) + Math.Max(far.Points, 0);
            if (taken >= page)
            {
                Add(name, message);
                return null;
            }

            return page - taken;
        }

        // The column of a key is named once in the groups and the sorting together; the second naming is the error, in the place of that key.
        private void CheckKeys(IReadOnlyList<ReportSortKey> keys, string name, Func<int, string> pathOf, int most, HashSet<string> seen)
        {
            if (keys.Count > most)
            {
                Add(name, $"There are {keys.Count} keys and the most is {most}.");
            }

            for (var i = 0; i < keys.Count; i++)
            {
                var path = pathOf(i);
                if (keys[i] is null)
                {
                    Add(path, "The key is null.");
                }
                else if (string.IsNullOrEmpty(keys[i].Column))
                {
                    Add(path, "The name of the column is empty.");
                }
                else if (!seen.Add(keys[i].Column))
                {
                    Add(path, "The column is already a key of the groups or the sorting.");
                }
            }
        }

        private void CheckSections()
        {
            var sections = template.Sections;
            var firstOf = new Dictionary<(ReportSectionKind, int), int>();
            var bandError = FindPageBandError();
            for (var i = 0; i < sections.Count; i++)
            {
                var path = ReportPaths.Section(i);
                var section = sections[i];
                if (section is null)
                {
                    Add(path, "The section is null.");
                    continue;
                }

                CheckSection(section, path, i, firstOf);
                if (i == bandError)
                {
                    Add(
                        path,
                        "The page header and the page footer are not shorter than the content area together, so there is no room for the body.");
                }

                for (var j = 0; j < section.Elements.Count; j++)
                {
                    CheckElement(section, section.Elements[j], ReportPaths.Element(i, j));
                }
            }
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
            else if (section.GroupLevel < 0 || section.GroupLevel > MaxGroups)
            {
                // The kind is not known, so what the level has to be is not; but no kind has a level that is below 0 or above the most groups.
                Add(path, $"The group level of a section is from 0 to {Number(MaxGroups)}.");
            }

            if (kindIsDefined && levelIsRight && !firstOf.TryAdd((section.Kind, section.GroupLevel), index))
            {
                Add(path, $"A section of this kind and level is already {ReportPaths.Section(firstOf[(section.Kind, section.GroupLevel)])}.");
            }

            if (!IsAbove0(section.Height))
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

        // The page header and the page footer that are printed have to leave a body: they are shorter than the content area together, by more than
        // the margin of 0.1 mm (a body of that height is no body: every section goes on a page of its own). Returns the place of the section that
        // the error belongs to (the footer, or the header when there is no footer), so that it comes in the order of the sections, or -1.
        private int FindPageBandError()
        {
            if (_contentHeight is not { } contentHeight)
            {
                return -1;
            }

            long total = 0;
            var last = -1;
            foreach (var kind in new[] { ReportSectionKind.PageHeader, ReportSectionKind.PageFooter })
            {
                for (var i = 0; i < template.Sections.Count; i++)
                {
                    var section = template.Sections[i];
                    if (section is { Print: true } && section.Kind == kind && IsAbove0(section.Height))
                    {
                        total += Units(section.Height);
                        last = i;
                        break;
                    }
                }
            }

            return last >= 0 && total + FitTolerance >= Units(Length.Pt(contentHeight)) ? last : -1;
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
            var widthIsRight = IsAbove0(text.Width);
            var heightIsRight = IsAbove0(text.Height);
            if (!widthIsRight || !heightIsRight)
            {
                Add(path, "The width and the height of the text are not above 0.");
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
            CheckPlace(section, text, path, text.Width, widthIsRight, text.Height, heightIsRight);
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

            // The column does not depend on the function being right: an empty name is wrong whatever is counted with it.
            if (aggregate.Function == AggregateFunction.Sum && string.IsNullOrEmpty(aggregate.Column))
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
            if (format is null)
            {
                return;
            }

            foreach (var problem in ReportFormatRules.Problems(format))
            {
                Add(path, problem);
            }
        }

        // A style is tried with an empty text, once for each style: the layout refuses a size, a weight or a line height that is outside what is
        // allowed, and it says that a family is not registered, which is an error here even when the fallback chain would draw the text. The other
        // things that a layout says about fonts are not errors.
        private void CheckStyle(TextStyle? style, string path)
        {
            if (style is null)
            {
                Add(path, "The element has no text style.");
                return;
            }

            if (!_styles.TryGetValue(style, out var problems))
            {
                problems = TryStyle(style);
                _styles.Add(style, problems);
            }

            foreach (var problem in problems)
            {
                Add(path, problem);
            }
        }

        // The layout says the first value that it refuses and stops, and it does not look for the family then. So a style that it refuses is tried
        // again with each of its values alone (the others are the defaults of a style), and the family alone: what is wrong with each is told. A
        // family that is empty is told after the values, whatever they are: the layout takes no family for the family of the fallback chain, and
        // a template says which font its text is set in, but that does not make a size, a weight or a line height right.
        private IReadOnlyList<string> TryStyle(TextStyle style)
        {
            var hasFamily = !string.IsNullOrWhiteSpace(style.FontFamily);
            if (hasFamily)
            {
                var (isValueProblem, problem) = Try(style);
                if (problem is null)
                {
                    return [];
                }

                if (!isValueProblem)
                {
                    return [problem];
                }
            }

            // A family that is null is tried as an empty one: the layout refuses a null family before it looks at a value, so each try would
            // stop on the family and tell it again, and hide what is wrong with the size, the weight and the line height.
            var plain = style with { FontFamily = style.FontFamily ?? string.Empty, Size = 10, Weight = 400, LineHeight = null };
            var problems = new List<string>();
            var alones = new[]
            {
                plain with { Size = style.Size },
                plain with { Weight = style.Weight },
                plain with { LineHeight = style.LineHeight },
            };
            foreach (var alone in alones)
            {
                if (Try(alone) is (true, { } value))
                {
                    problems.Add(value);
                }
            }

            if (!hasFamily)
            {
                problems.Add("The text style is not right: it has no font family.");
            }
            else if (Try(plain).Problem is { } family)
            {
                problems.Add(family);
            }

            return problems;
        }

        // Tries a style: the text of what is wrong with it, and whether it is a value of the style (a size, a weight, a line height) that is wrong.
        private (bool IsValueProblem, string? Problem) Try(TextStyle style)
        {
            try
            {
                var layout = TextLayout.Create(string.Empty, style, fonts);
                foreach (var warning in layout.Warnings)
                {
                    if (warning.Kind == HattatWarningKind.FontFamilyNotFound)
                    {
                        var name = MessageText.Name(style.FontFamily);
                        return (false, $"The font family '{name}' of the text style is not registered in the fonts of the report.");
                    }
                }

                return (false, null);
            }
            catch (ArgumentException exception)
            {
                return (true, $"The text style is not right: {Plain(exception.Message)}");
            }
            catch (HattatFontException exception)
            {
                return (false, $"The font of the text style cannot be used: {exception.Message}");
            }
        }

        private void CheckLine(ReportSection section, LineElement line, string path)
        {
            var orientationIsRight = Enum.IsDefined(line.Orientation);
            if (!orientationIsRight)
            {
                Add(path, "The orientation of the line is not one of the defined values.");
            }

            var lengthIsRight = IsAbove0(line.Length);
            if (!lengthIsRight)
            {
                Add(path, "The length of the line is not above 0.");
            }

            var thicknessIsRight = line.Thickness.Points >= 0;
            if (!thicknessIsRight)
            {
                Add(path, "The thickness of the line is below 0.");
            }

            if (line.StretchToSection && line.Orientation == LineOrientation.Horizontal)
            {
                Add(path, "A horizontal line cannot be stretched to the section.");
            }

            if (line.Pattern is null)
            {
                Add(path, "The pattern of the line is null; a solid line is meant by LinePattern.Solid.");
            }
            else if (orientationIsRight && lengthIsRight && thicknessIsRight)
            {
                CheckLineDashes(line, line.Pattern, path);
            }

            // The length is the width of a horizontal line and the height of a vertical one, and the thickness is the other; when the orientation is
            // not one of the defined values the line has no size to place, only where it begins.
            var horizontal = line.Orientation == LineOrientation.Horizontal;
            CheckPlace(
                section,
                line,
                path,
                horizontal ? line.Length : line.Thickness,
                orientationIsRight && (horizontal ? lengthIsRight : thicknessIsRight),
                horizontal ? line.Thickness : line.Length,
                orientationIsRight && (horizontal ? thicknessIsRight : lengthIsRight));
        }

        private void CheckRectangle(ReportSection section, RectangleElement rectangle, string path)
        {
            var widthIsRight = IsAbove0(rectangle.Width);
            var heightIsRight = IsAbove0(rectangle.Height);
            if (!widthIsRight || !heightIsRight)
            {
                Add(path, "The width and the height of the rectangle are not above 0.");
            }

            if (rectangle.StrokeWidth.Points < 0)
            {
                Add(path, "The width of the outline is below 0.");
            }

            if (rectangle.StrokePattern is null)
            {
                Add(path, "The pattern of the outline is null; a solid outline is meant by LinePattern.Solid.");
            }
            else if (widthIsRight && rectangle.StrokeWidth.Points >= 0)
            {
                CheckOutlineDashes(rectangle, rectangle.StrokePattern, path);
            }

            CheckPlace(section, rectangle, path, rectangle.Width, widthIsRight, rectangle.Height, heightIsRight);
        }

        // A horizontal line is tried at its length, and a vertical one at the height of the page: it can grow with its section, and is cut there when
        // it is drawn. The same numbers go to the page as when the report is drawn, but for where a vertical line starts, which the data decides: the
        // rounding of its two ends to 1/64 pt can make it 1/64 pt longer than that height, so it is tried that much longer.
        private void CheckLineDashes(LineElement line, LinePattern pattern, string path)
        {
            if (pattern == LinePattern.Solid)
            {
                return;
            }

            var horizontal = line.Orientation == LineOrientation.Horizontal;
            var from = horizontal ? ReportUnits.ToLength(Units(line.X)) : Length.Zero;
            var to = ReportUnits.ToLength(
                horizontal ? Units(line.X) + Units(line.Length) : ReportUnits.PatternCut(template.PageSize) + (ReportUnits.PerPoint / 64));
            var thickness = ReportUnits.ToLength(Units(line.Thickness));
            TryDashes(
                () => Trial.AddLine(
                    from, Length.Zero, horizontal ? to : from, horizontal ? Length.Zero : to, thickness, line.Color, pattern),
                "line",
                !horizontal,
                path);
        }

        // The top and bottom sides are tried at the width of the rectangle and the other two at the height of the page, which they can reach when the
        // section grows: the rectangle that is tried is as much higher as its two corners are.
        private void CheckOutlineDashes(RectangleElement rectangle, LinePattern pattern, string path)
        {
            if (pattern == LinePattern.Solid)
            {
                return;
            }

            var stroke = Units(rectangle.StrokeWidth);
            var tried = new Rectangle
            {
                Width = ReportUnits.ToLength(Units(rectangle.Width)),
                Height = ReportUnits.ToLength(ReportUnits.PatternCut(template.PageSize) + (2 * stroke)),
                Stroke = rectangle.Stroke,
                StrokeWidth = ReportUnits.ToLength(stroke),
                StrokePattern = pattern,
            };
            TryDashes(() => Trial.AddRectangle(tried), "outline", true, path);
        }

        // The page refuses a line or a side that would be made of too many dashes; nothing else of what is tried can be refused.
        private void TryDashes(Action draw, string what, bool longest, string path)
        {
            try
            {
                draw();
            }
            catch (ArgumentException exception)
            {
                var note = longest ? " A vertical line or side is tried at the height of the page." : string.Empty;
                Add(path, $"The pattern of the {what} makes too many dashes: {Plain(exception.Message)}{note}");
            }
        }

        private void CheckImage(ReportSection section, ImageElement image, string path)
        {
            var widthIsRight = IsAbove0(image.Width);
            var heightIsRight = IsAbove0(image.Height);
            if (!widthIsRight || !heightIsRight)
            {
                Add(path, "The width and the height of the image are not above 0.");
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

            if (!Enum.IsDefined(image.Fit))
            {
                Add(path, "The fit of the image is not one of the defined values.");
            }

            if (!(image.Opacity is >= 0 and <= 1))
            {
                Add(path, "The opacity of the image is not a number from 0 to 1.");
            }

            CheckPlace(section, image, path, image.Width, widthIsRight, image.Height, heightIsRight);
        }

        // The part lies inside the content area and inside the section, with a margin of 0.1 mm on each side. The two directions are checked apart.
        // Where the part begins (its X and its Y) is told whatever its size is, and whatever the orientation of a line is: a part that begins left
        // of the content area, above the section, or past the far edge of either is outside whatever it is made into. The far edge of a part is
        // told only when its size is right (a part that has none is taken as a point), and the height of the section and the width of the content
        // area are right (a section or a page that is wrong is its own error).
        private void CheckPlace(ReportSection section, ReportElement element, string path, Length width, bool widthIsRight, Length height,
            bool heightIsRight)
        {
            var x = element.X.Points;
            var y = element.Y.Points;
            var extentX = widthIsRight ? width.Points : 0;
            var extentY = heightIsRight ? height.Points : 0;
            if (Passes(-x) > FitTolerance || (_contentWidth is { } contentWidth && Passes(x + extentX - contentWidth) > FitTolerance))
            {
                Add(path, "The element is not inside the width of the content area.");
            }

            if (Passes(-y) > FitTolerance
                || (IsAbove0(section.Height) && Passes(y + extentY - section.Height.Points) > FitTolerance))
            {
                Add(path, "The element is not inside the height of the section.");
            }
        }
    }
}
