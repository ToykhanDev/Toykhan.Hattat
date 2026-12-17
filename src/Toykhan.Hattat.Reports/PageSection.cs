namespace Toykhan.Hattat.Reports;

/// <summary>A section as it is put on one page: what the drawing of the page needs of it, with everything that can say a warning done.</summary>
/// <param name="Layout">The section as it is printed.</param>
/// <param name="Top">The top of the section, in units from the top of the content area.</param>
/// <param name="Images">The pictures of the elements, by their place in the section, or null if the section has none; a place that is null draws
/// nothing.</param>
/// <param name="Numbers">The page numbers of the elements, by their place in the section, as they are fitted in their boxes, or null if the section
/// has none.</param>
internal sealed record PageSection(LaidOutSection Layout, long Top, DocumentImage?[]? Images, PlacedText[]? Numbers);
