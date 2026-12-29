namespace Toykhan.Hattat.Reports;

/// <summary>
/// Collects the warnings of a report. A warning is told once for a kind, a place and a name, with the number of times that it happened, and the list
/// has them in the order in which each was first met. The one that adds says what happened and where, and the message is made here, in one place, so
/// that it never has the value of a row in it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a warning is.</b> The kind, the path (the element or the section of the template, as <see cref="ReportPaths"/> writes it) and the name
/// (the column, the parameter or the key that it is about, or null) tell it apart; paths and names are told apart by their UTF-16 code units. A
/// column that the data does not have, or a parameter that is not given, is one warning for the name however many elements use it: the path is that
/// of the one that met it first. <see cref="ReportWarning.Count"/> is the number of times that <see cref="Add"/> was called for the warning, and it
/// stops at <see cref="int.MaxValue"/>. What a call is, is for the caller to say (<see cref="IReportValues"/> has it): a block of the flow is asked
/// for once however many pages it is printed on, so a header that is repeated on three pages does not add three; the page header and the page footer
/// are asked for on every page, so each page adds one; a value that is not a number adds once for a path and a range; a key of the groups or of
/// the sorting that names a column the data does not have adds once; and an image that is not found adds once for each time that
/// <see cref="ImageResolver.Find"/> is called. This object only counts the calls that it is given.
/// </para>
/// <para>An object is for one report and one thread.</para>
/// </remarks>
internal sealed class WarningCollector
{
    // A warning is told apart by its kind, its path and its name; a column or a parameter that is missing has no path to tell it apart by.
    private readonly Dictionary<(ReportWarningKind Kind, string Path, string? Name, bool IsColumn), int> _places = [];
    private readonly List<Entry> _entries = [];

    private sealed class Entry(ReportWarningKind kind, string path, string? name, bool nameIsColumn)
    {
        internal ReportWarningKind Kind { get; } = kind;

        internal string Path { get; } = path;

        internal string? Name { get; } = name;

        internal bool NameIsColumn { get; } = nameIsColumn;

        internal int Count { get; set; }
    }

    /// <summary>Tells a warning, one time more.</summary>
    /// <param name="kind">What the warning is.</param>
    /// <param name="path">The place in the template that it is about (<see cref="ReportPaths"/>): an element, a section, or a key of the groups or of
    /// the sorting. For a missing column and a missing parameter, the place that met it; only the first place that does is kept.</param>
    /// <param name="name">The column, the parameter or the key that it is about. It has to be given for <see cref="ReportWarningKind.MissingColumn"/>
    /// and <see cref="ReportWarningKind.MissingParameter"/>; it may be null for the others.</param>
    /// <param name="nameIsColumn">Whether the name is the column that a key is read from, and not a key; only the messages of
    /// <see cref="ReportWarningKind.MissingImage"/> and <see cref="ReportWarningKind.ImagePartNotDrawn"/> tell the two apart.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null, or the name is null for a kind that needs it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not one of the kinds.</exception>
    internal void Add(ReportWarningKind kind, string path, string? name, bool nameIsColumn = false)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of a warning is not one of the kinds.");
        }

        ArgumentNullException.ThrowIfNull(path);
        var byName = kind is ReportWarningKind.MissingColumn or ReportWarningKind.MissingParameter;
        if (byName && name is null)
        {
            throw new ArgumentNullException(nameof(name), "A missing column and a missing parameter have a name.");
        }

        var key = (kind, byName ? string.Empty : path, name, nameIsColumn);
        if (!_places.TryGetValue(key, out var place))
        {
            place = _entries.Count;
            _places.Add(key, place);
            _entries.Add(new Entry(kind, path, name, nameIsColumn));
        }

        var entry = _entries[place];
        if (entry.Count < int.MaxValue)
        {
            entry.Count++;
        }
    }

    /// <summary>
    /// The warnings as they are now: one for each kind, place and name, in the order in which each was first told. A list that is not changed by what
    /// is added after.
    /// </summary>
    /// <returns>The warnings.</returns>
    internal IReadOnlyList<ReportWarning> ToList() => Array.AsReadOnly(
        _entries.Select(entry => new ReportWarning(
            entry.Kind, entry.Path, entry.Name, entry.Count, MessageOf(entry.Kind, entry.Name, entry.NameIsColumn))).ToArray());

    // The text of a warning: from the kind and the name only, so that no value of a row is in it.
    private static string MessageOf(ReportWarningKind kind, string? name, bool nameIsColumn) => kind switch
    {
        ReportWarningKind.MissingColumn => $"The data has no column \"{name}\"; its value is empty.",
        ReportWarningKind.MissingParameter => $"The parameters have no parameter \"{name}\"; its value is empty.",
        ReportWarningKind.NotANumber when name is null => "A value that is summed is not a number; it is left out of the sum.",
        ReportWarningKind.NotANumber => $"A value of the column \"{name}\" is not a number; it is left out of the sum.",
        ReportWarningKind.MissingImage when name is null => "No image was found; nothing is drawn.",
        ReportWarningKind.MissingImage when nameIsColumn => $"No image was found for a key of the column \"{name}\"; nothing is drawn.",
        ReportWarningKind.MissingImage => $"No image was found for \"{name}\"; nothing is drawn.",
        ReportWarningKind.ImagePartNotDrawn when name is null =>
            "An image has parts that are not drawn, or not as the file says; the warnings of the document say which.",
        ReportWarningKind.ImagePartNotDrawn when nameIsColumn =>
            $"An image of the column \"{name}\" has parts that are not drawn, or not as the file says; the warnings of the document say which.",
        ReportWarningKind.ImagePartNotDrawn =>
            $"The image \"{name}\" has parts that are not drawn, or not as the file says; the warnings of the document say which.",
        ReportWarningKind.TextCut => "A text is cut with an ellipsis, because it is wider than its box or has more lines than may be printed.",
        ReportWarningKind.SectionTooTall =>
            "A section is higher than the body of a page; it is printed anyway and may go beyond the body of the page.",
        _ => "A header that is to be repeated does not fit on a page with what follows it; it is left out of the page.",
    };
}
