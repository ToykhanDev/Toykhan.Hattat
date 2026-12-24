using System.Globalization;

namespace Toykhan.Hattat.Reports;

/// <summary>What <see cref="ReportRenderer.Plan"/> found: the flow of the sections, the pages that it is divided into, and the warnings so
/// far.</summary>
/// <param name="Flow">The sections that are printed, in order.</param>
/// <param name="Pages">The pages: at least one.</param>
/// <param name="Warnings">The warnings that the reading and the division into pages told.</param>
internal sealed record ReportPlan(ReportFlow Flow, IReadOnlyList<ReportPage> Pages, IReadOnlyList<ReportWarning> Warnings);

/// <summary>
/// Makes a document from a template that has been checked: puts the rows in order, makes the flow of the sections, lays each section out, divides the
/// flow into pages and draws the pages. It is where the parts meet; each of them is in a class of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order of work.</b> The rows are read and put in order first (a template that is wrong has been refused before, so it reads none), then the flow
/// is made, then each block is laid out as the division into pages asks for it, and last the pages are drawn. The token is looked at between rows,
/// between layouts and chains, and between pages. Nothing is returned if the work stops: the document is made here and is not given out before it is
/// done.
/// </para>
/// <para>
/// <b>Page header and footer.</b> They are as high as they are designed and do not grow, so the division into pages reserves their height without
/// laying them out. Each is laid out once for each page, for the first row and for the last row of the page, and with the range of the whole report
/// for a sum or a count. A header or a footer that is not printed takes no room, and its values are not asked.
/// </para>
/// <para>
/// <b>Positions.</b> A position is added up in units (the top of the section on the page and the top of the element in the section) and made a
/// <see cref="Length"/> once, here. A length is never made first and added after, which would add the rounding of each part.
/// </para>
/// <para>
/// <b>Images.</b> The key of an image is asked and resolved once for each block, when the block is laid out. A header that is printed again uses what
/// it was given the first time; the page header and the page footer are laid out on every page, and ask on every page.
/// </para>
/// </remarks>
internal sealed class ReportRenderer
{
    private readonly ReportTemplate _template;
    private readonly ReportData _data;
    private readonly ReportOptions _options;
    private readonly CancellationToken _token;
    private readonly WarningCollector _warnings = new();
    private readonly Dictionary<LaidOutSection, DocumentImage?[]> _images = new(ReferenceEqualityComparer.Instance);

    private SortedRows? _rows;
    private ReportValues? _values;
    private ImageResolver? _resolver;
    private SectionLayouter? _layouter;
    private ReportFlow? _flow;
    private IReadOnlyList<ReportPage>? _pages;
    private long _contentHeight;
    private long _bodyHeight;
    private int _pageHeader = -1;
    private int _pageFooter = -1;

    private ReportRenderer(ReportTemplate template, ReportData data, ReportOptions options, CancellationToken token)
    {
        _template = template;
        _data = data;
        _options = options;
        _token = token;
    }

    /// <summary>Makes the document of a report whose template is right, and its warnings.</summary>
    /// <exception cref="ReportDataException">A row does not have a value for each column, or a value cannot be worked with.</exception>
    /// <exception cref="HattatFontException">A text has a character that no font has, and the options say that this is an error.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled.</exception>
    internal static ReportResult Render(ReportTemplate template, ReportData data, ReportOptions options, CancellationToken token)
    {
        var renderer = new ReportRenderer(template, data, options, token);
        renderer.Paginate();
        var document = renderer.Draw();
        return new ReportResult(document, renderer._warnings.ToList());
    }

    /// <summary>The flow and the pages of a report, without the drawing: the part of the work where the two sides that were made apart
    /// meet.</summary>
    /// <exception cref="ReportDataException">A row does not have a value for each column, or a value cannot be worked with.</exception>
    /// <exception cref="HattatFontException">A text has a character that no font has, and the options say that this is an error.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled.</exception>
    internal static ReportPlan Plan(ReportTemplate template, ReportData data, ReportOptions options, CancellationToken token)
    {
        var renderer = new ReportRenderer(template, data, options, token);
        renderer.Paginate();
        return new ReportPlan(renderer._flow!, renderer._pages!, renderer._warnings.ToList());
    }

    // ---- the division into pages ----------------------------------------------------------------------------------------------------

    private void Paginate()
    {
        _rows = SortedRows.Read(_data, _template, _options, _warnings, _token);
        _flow = FlowBuilder.Build(_template, _rows);
        _values = new ReportValues(_rows, _options, _warnings);
        _resolver = new ImageResolver(_options.Images, _warnings);
        _layouter = new SectionLayouter(_values, _options.Fonts, _options.MissingGlyphs, _warnings);

        // Each length that makes up the content area is made units on its own, so that the height is the same as the one that a page of the document
        // has.
        _contentHeight = ReportUnits.Of(_template.PageSize.Height) - ReportUnits.Of(_template.MarginTop) - ReportUnits.Of(_template.MarginBottom);
        _pageHeader = IndexOfPrinted(ReportSectionKind.PageHeader);
        _pageFooter = IndexOfPrinted(ReportSectionKind.PageFooter);
        var headerHeight = HeightOf(_pageHeader);
        var footerHeight = HeightOf(_pageFooter);
        _bodyHeight = Math.Max(0, _contentHeight - headerHeight - footerHeight);

        _pages = Paginator.Paginate(_flow, LayOutBlock, _contentHeight, headerHeight, footerHeight, _warnings, _token);
    }

    private int IndexOfPrinted(ReportSectionKind kind)
    {
        for (var i = 0; i < _template.Sections.Count; i++)
        {
            if (_template.Sections[i].Kind == kind && _template.Sections[i].Print)
            {
                return i;
            }
        }

        return -1;
    }

    private long HeightOf(int sectionIndex) => sectionIndex < 0 ? 0 : ReportUnits.Of(_template.Sections[sectionIndex].Height);

    // Lays a block out and asks for the keys of its images, once: the answer goes with the layout, which the pages share.
    private LaidOutSection LayOutBlock(FlowBlock block)
    {
        var laid = _layouter!.LayOut(block.Section, block.SectionIndex, block.ValueRow, block.FirstRow, block.LastRow, _bodyHeight);
        if (ResolveImages(laid, block.ValueRow) is { } found)
        {
            _images.Add(laid, found);
        }

        return laid;
    }

    // The pictures of the elements of a section, by their place in it, or null if it has none. A place that is null draws nothing.
    private DocumentImage?[]? ResolveImages(LaidOutSection laid, int valueRow)
    {
        DocumentImage?[]? found = null;
        for (var i = 0; i < laid.Elements.Count; i++)
        {
            if (laid.Elements[i].Element is ImageElement image)
            {
                found ??= new DocumentImage?[laid.Elements.Count];
                var path = laid.Elements[i].Path;
                found[i] = _resolver!.Find(_values!.GetImageKey(image, path, valueRow), image, path);
            }
        }

        return found;
    }

    // ---- the drawing ----------------------------------------------------------------------------------------------------------------

    private Document Draw()
    {
        var pages = _pages!;
        var document = new Document(new DocumentOptions
        {
            Fonts = _options.Fonts,
            MissingGlyphs = _options.MissingGlyphs,
            Title = _options.Title,
            Author = _options.Author,
            Subject = _options.Subject,
            Keywords = _options.Keywords,
            Creator = _options.Creator,
            Created = _options.Created,
        });
        var fitter = new TextFitter(_options.Fonts, _options.MissingGlyphs, _warnings);
        var lastRow = _rows!.Count - 1;
        var cut = ReportUnits.PatternCut(_template.PageSize);
        for (var number = 1; number <= pages.Count; number++)
        {
            _token.ThrowIfCancellationRequested();
            var plan = pages[number - 1];
            var page = document.AddPage(
                _template.PageSize,
                _template.MarginLeft,
                _template.MarginTop,
                _template.MarginRight,
                _template.MarginBottom);
            var sections = Arrange(plan, fitter, new PageNumbers(number, pages.Count), lastRow);
            var runs = VerticalRuns.Of(sections);
            for (var i = 0; i < sections.Count; i++)
            {
                Draw(page, sections[i], i, runs, cut);
            }
        }

        return document;
    }

    private readonly record struct PageNumbers(int Page, int Pages);

    // The sections of a page in the order in which they are drawn: the report header (the first page), the page header, the body from the top down
    // (what is printed again first), and the page footer. Everything that can say a warning is done here, in that order, so that the drawing of the
    // page, which needs to know the whole page first (see VerticalRuns), says none: the page header and the page footer are laid out for this page,
    // and the page numbers are fitted in their boxes.
    private List<PageSection> Arrange(ReportPage plan, TextFitter fitter, PageNumbers numbers, int lastRow)
    {
        var sections = new List<PageSection>(plan.Body.Count + 3);
        if (plan.ReportHeader is { } reportHeader)
        {
            sections.Add(Arrange(fitter, reportHeader.Layout, reportHeader.Top, numbers, _images.GetValueOrDefault(reportHeader.Layout)));
        }

        if (_pageHeader >= 0)
        {
            // Laid out for this page only: a long report does not keep one for each page.
            var laid = _layouter!.LayOut(_template.Sections[_pageHeader], _pageHeader, plan.HeaderRow, 0, lastRow, _bodyHeight);
            sections.Add(Arrange(fitter, laid, plan.PageHeaderTop, numbers, ResolveImages(laid, plan.HeaderRow)));
        }

        foreach (var placed in plan.Body)
        {
            sections.Add(Arrange(fitter, placed.Layout, placed.Top, numbers, _images.GetValueOrDefault(placed.Layout)));
        }

        if (_pageFooter >= 0)
        {
            var laid = _layouter!.LayOut(_template.Sections[_pageFooter], _pageFooter, plan.FooterRow, 0, lastRow, _bodyHeight);
            sections.Add(Arrange(fitter, laid, _contentHeight - laid.Height, numbers, ResolveImages(laid, plan.FooterRow)));
        }

        return sections;
    }

    private static PageSection Arrange(TextFitter fitter, LaidOutSection laid, long top, PageNumbers numbers, DocumentImage?[]? images)
    {
        PlacedText[]? placed = null;
        for (var i = 0; i < laid.Elements.Count; i++)
        {
            if (laid.Elements[i].Element is PageNumberElement number)
            {
                placed ??= new PlacedText[laid.Elements.Count];
                placed[i] = fitter.PlaceFixed(number, laid.Elements[i].Path, Pattern(number.Pattern, numbers));
            }
        }

        return new PageSection(laid, top, images, placed);
    }

    // Draws the elements of a section in the order of the template. The top of the section is in units from the top of the content area. The
    // lines of the runs of vertical lines (see VerticalRuns) are the one thing that is not where the template puts it: a line is drawn before the
    // element that its run says, and the pieces that it is the line of draw nothing.
    private static void Draw(Page page, PageSection section, int index, VerticalRuns runs, long cut)
    {
        var laid = section.Layout;
        var top = section.Top;
        var images = section.Images;
        for (var i = 0; i <= laid.Elements.Count; i++)
        {
            if (runs.Before(index, i) is { } before)
            {
                foreach (var run in before)
                {
                    DrawRun(page, run, cut);
                }
            }

            if (i == laid.Elements.Count || runs.Absorbs(index, i))
            {
                continue;
            }

            var element = laid.Elements[i];
            var y = top + element.Top;
            switch (element.Element)
            {
                case PageNumberElement number:
                    var placed = section.Numbers![i];
                    DrawText(page, number, element, placed.Layout, y, y + placed.Offset);
                    break;
                case ReportTextElement text:
                    DrawText(page, text, element, element.Text, y, top + element.TextTop);
                    break;
                case LineElement line:
                    DrawLine(page, line, element, y, cut);
                    break;
                case RectangleElement rectangle:
                    // A dashed outline that is higher than the page is cut: its sides end the height of the page below its top, and its bottom side
                    // lies below that, off the page.
                    var stroke = ReportUnits.Of(rectangle.StrokeWidth);
                    var height = rectangle.StrokePattern == LinePattern.Solid
                        ? element.Height
                        : Math.Min(element.Height, cut + stroke);
                    page.AddRectangle(new Rectangle
                    {
                        X = ReportUnits.ToLength(ReportUnits.Of(rectangle.X)),
                        Y = ReportUnits.ToLength(y),
                        Width = ReportUnits.ToLength(ReportUnits.Of(rectangle.Width)),
                        Height = ReportUnits.ToLength(height),
                        Fill = rectangle.Fill,
                        Stroke = rectangle.Stroke,
                        StrokeWidth = ReportUnits.ToLength(stroke),
                        StrokePattern = rectangle.StrokePattern,
                    });
                    break;
                case ImageElement image:
                    if (images?[i] is { } picture)
                    {
                        // A box has a width and a height above 0; a size of the template that is less than a unit is a unit.
                        AddImage(page, element.Path, new ImageBox
                        {
                            X = ReportUnits.ToLength(ReportUnits.Of(image.X)),
                            Y = ReportUnits.ToLength(y),
                            Width = ReportUnits.ToLength(Math.Max(1, ReportUnits.Of(image.Width))),
                            Height = ReportUnits.ToLength(Math.Max(1, element.Height)),
                            Image = picture,
                            Align = image.Align,
                            Grayscale = image.Grayscale,
                            Fit = image.Fit,
                            Opacity = image.Opacity,
                        });
                    }

                    break;
                default:
                    throw new InvalidOperationException("An element of the section is of a kind that is not drawn.");
            }
        }
    }

    // The core says what is wrong with a drawing, not which element of the template it was: a report with many pictures needs both. Only what the
    // page refuses is named; what a function of the application throws comes out as it is.
    private static void AddImage(Page page, string path, ImageBox box)
    {
        try
        {
            page.AddImage(box);
        }
        catch (HattatImageException exception)
        {
            throw new HattatImageException($"{path}: {exception.Message}", exception);
        }
    }

    // {page} and {pages} are numbers written in decimal digits whatever the culture is; any other brace stays as it is.
    private static string Pattern(string pattern, PageNumbers numbers) => pattern
        .Replace("{pages}", numbers.Pages.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{page}", numbers.Page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    // A text: its background (the box as it is printed, if the background can be seen) first, and then its lines, which lie over it.
    private static void DrawText(Page page, ReportTextElement text, LaidOutElement element, TextLayout? layout, long boxTop, long textTop)
    {
        var x = ReportUnits.ToLength(ReportUnits.Of(text.X));
        if (text.Background.Alpha > 0)
        {
            page.AddRectangle(new Rectangle
            {
                X = x,
                Y = ReportUnits.ToLength(boxTop),
                Width = ReportUnits.ToLength(ReportUnits.Of(text.Width)),
                Height = ReportUnits.ToLength(element.Height),
                Fill = text.Background,
            });
        }

        if (layout is not null)
        {
            page.AddText(layout, x, ReportUnits.ToLength(textTop), text.Style.Color);
        }
    }

    // A line is given to the page by its centre line: a horizontal one is as far from the top of its place as half its thickness, a vertical one from
    // the left.
    private static void DrawLine(Page page, LineElement line, LaidOutElement element, long top, long cut)
    {
        var left = ReportUnits.Of(line.X);
        var thickness = ReportUnits.Of(line.Thickness);
        if (line.Orientation == LineOrientation.Vertical)
        {
            DrawRun(page, new RunLine(left, thickness, line.Color, line.Pattern, top, top + element.Height, 0), cut);
            return;
        }

        var middle = ReportUnits.ToLength(top + (thickness / 2));
        page.AddLine(
            ReportUnits.ToLength(left),
            middle,
            ReportUnits.ToLength(left + ReportUnits.Of(line.Length)),
            middle,
            ReportUnits.ToLength(thickness),
            line.Color,
            line.Pattern);
    }

    // A vertical line, which is a piece of a rule as it is, or the one line of a run of pieces. A line of a pattern that is longer than the page is
    // high is cut: what is below is off the page.
    private static void DrawRun(Page page, RunLine line, long cut)
    {
        var bottom = line.Pattern == LinePattern.Solid ? line.Bottom : Math.Min(line.Bottom, line.Top + cut);
        var centre = ReportUnits.ToLength(line.Left + (line.Thickness / 2));
        page.AddLine(
            centre,
            ReportUnits.ToLength(line.Top),
            centre,
            ReportUnits.ToLength(bottom),
            ReportUnits.ToLength(line.Thickness),
            line.Color,
            line.Pattern);
    }
}
