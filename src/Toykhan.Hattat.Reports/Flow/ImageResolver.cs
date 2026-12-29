namespace Toykhan.Hattat.Reports;

/// <summary>
/// Finds the image for the key of an image element: asks the function of the application for it, once for a key, and tells what is not found. It is
/// what the drawing has between <see cref="IReportValues.GetImageKey"/> and the page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Once for a key.</b> The function is called with a key once, in the order of the first asks (keys are the same when their UTF-16 code units
/// are), and what it gave is kept, an image that is not found too: the same key in another row, on another page and in another element is the same
/// <see cref="DocumentImage"/> object (so the file has it once), or the same absence. What the function throws comes out as it is, and nothing is
/// kept for the key.
/// </para>
/// <para>
/// <b>Not found.</b> Each call of <see cref="Find"/> with a key that finds no image is a <see cref="ReportWarningKind.MissingImage"/>
/// (<see cref="WarningCollector"/> counts them). The drawing calls it once for each element of each block of the flow, as the block is laid
/// out: a header that is repeated on a page is not a block, it uses the answer of the call that its group header had, so it adds nothing. An image
/// in the page header or the page footer is asked for on every page, as the other values of them are (<see cref="IReportValues"/>), so it adds one
/// on every page that it is printed on. The name of the warning is the key if the element has one, and the column of the element if the key comes
/// from a column. The value of a row that is the key of a column is never in a warning. Without a function every key is not found. A key that is
/// null or empty is not asked for and is no warning: it is an image that is not to be printed.
/// </para>
/// <para>
/// <b>Parts not drawn.</b> An image that is found and has <see cref="DocumentImage.Warnings"/> (an SVG drawing with something that is not drawn, or
/// is drawn in a simpler way) is a <see cref="ReportWarningKind.ImagePartNotDrawn"/> at each call, named and counted as a missing image is. What
/// the warnings say is not copied into the report: the document has it when the image is put on a page. What is only found when a drawing is
/// put into its box (a line that the box stretches unevenly) is in the warnings of the document alone.
/// </para>
/// <para>An object is for one report and one thread.</para>
/// </remarks>
internal sealed class ImageResolver
{
    private readonly Func<string, DocumentImage?>? _images;
    private readonly WarningCollector _warnings;
    private readonly Dictionary<string, DocumentImage?> _found = new(StringComparer.Ordinal);

    /// <summary>Makes the resolver of a report.</summary>
    /// <param name="images">The function of the application, or null for none.</param>
    /// <param name="warnings">The collector that the warnings are added to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="warnings"/> is null.</exception>
    internal ImageResolver(Func<string, DocumentImage?>? images, WarningCollector warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        _images = images;
        _warnings = warnings;
    }

    /// <summary>Finds the image for a key.</summary>
    /// <param name="key">The key (from <see cref="IReportValues.GetImageKey"/>): null or empty if there is none.</param>
    /// <param name="element">The element that is printed.</param>
    /// <param name="path">The path of the element (<see cref="ReportPaths.Element"/>), for the warning.</param>
    /// <returns>The image, or null if there is none to print.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="path"/> is null.</exception>
    internal DocumentImage? Find(string? key, ImageElement element, string path)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        if (!_found.TryGetValue(key, out var image))
        {
            image = _images?.Invoke(key);
            _found.Add(key, image);
        }

        if (image is null || image.Warnings.Count > 0)
        {
            // The name is the key only when the element has it; a key that a row gave is not written anywhere, and the column is named instead.
            var fromColumn = string.IsNullOrEmpty(element.Key);
            var kind = image is null ? ReportWarningKind.MissingImage : ReportWarningKind.ImagePartNotDrawn;
            _warnings.Add(kind, path, fromColumn ? element.Column : key, nameIsColumn: fromColumn);
        }

        return image;
    }
}
