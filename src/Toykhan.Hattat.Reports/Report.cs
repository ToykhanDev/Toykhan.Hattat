namespace Toykhan.Hattat.Reports;

/// <summary>Makes a document from a template and rows of data.</summary>
public static class Report
{
    /// <summary>
    /// Makes the document of a report. The template is checked first, and all that is wrong with it is reported at once; no row is read before that.
    /// </summary>
    /// <param name="template">The design of the report.</param>
    /// <param name="data">The rows.</param>
    /// <param name="options">The fonts and the other options.</param>
    /// <param name="cancellationToken">Stops the report; it is looked at between rows and between pages.</param>
    /// <returns>The document and the warnings.</returns>
    /// <exception cref="ArgumentNullException">An argument is null, or <see cref="ReportOptions.Fonts"/>, <see cref="ReportOptions.Parameters"/> or
    /// <see cref="ReportOptions.DefaultFormat"/> is.</exception>
    /// <exception cref="ArgumentException">The default format is not a right format, <see cref="ReportOptions.MissingGlyphs"/> is not one of the
    /// defined values, or a text of the information of the document (<see cref="ReportOptions.Title"/> and the fields like it) has a surrogate that
    /// has no pair.</exception>
    /// <exception cref="ReportTemplateException">The template is not right. It tells every error.</exception>
    /// <exception cref="ReportDataException">A row does not have a value for each column, or a value cannot be worked with.</exception>
    /// <exception cref="HattatFontException">A text has a character that no font has, and <see cref="ReportOptions.MissingGlyphs"/> is
    /// <see cref="MissingGlyphBehavior.ThrowException"/>.</exception>
    /// <exception cref="HattatImageException">The lines of an SVG drawing have too many dashes in the box of an image element, or the drawing is too
    /// much work to draw in it: too many shapes lie over each other, or too many of their edges cross the same rows. The message begins with the path
    /// of the element.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static ReportResult Render(ReportTemplate template, ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        _ = options.Fonts ?? throw new ArgumentNullException(nameof(options), "The options have no font collection.");
        _ = options.Parameters ?? throw new ArgumentNullException(nameof(options), "The options have no parameters (an empty dictionary is meant).");
        var defaultFormat = options.DefaultFormat ?? throw new ArgumentNullException(nameof(options), "The options have no default format.");
        if (options.MissingGlyphs is not (MissingGlyphBehavior.WarnAndUsePlaceholder
            or MissingGlyphBehavior.ThrowException
            or MissingGlyphBehavior.UsePlaceholderSilently))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MissingGlyphs,
                "The behavior for missing characters is not one of the defined values.");
        }

        if (ReportFormatRules.Problems(defaultFormat) is { Count: > 0 } problems)
        {
            throw new ArgumentException($"The default format of the options is not right: {string.Join(" ", problems)}", nameof(options));
        }

        var errors = TemplateValidator.Validate(template, options.Fonts);
        if (errors.Count > 0)
        {
            throw new ReportTemplateException(errors);
        }

        return ReportRenderer.Render(template, data, options, cancellationToken);
    }
}
