namespace Toykhan.Hattat.Reports;

/// <summary>A report that is made: its document and what it has to say about it.</summary>
public sealed class ReportResult
{
    internal ReportResult(Document document, IReadOnlyList<ReportWarning> warnings)
    {
        Document = document;
        Warnings = warnings;
    }

    /// <summary>The document. It is set up and may be saved (<see cref="Document.SavePdf"/>) from any number of threads.</summary>
    public Document Document { get; }

    /// <summary>
    /// What the report has to say about its data and its template, a warning for each kind and element, in the order in which each was first met;
    /// a column or a parameter that is missing is one warning for its name, with the path of the first place that met it (an element, or a key of
    /// the groups or of the sorting). What the document has to say about fonts and about the parts of SVG drawings that are not drawn is in
    /// <see cref="Document.Warnings"/>.
    /// </summary>
    public IReadOnlyList<ReportWarning> Warnings { get; }
}
