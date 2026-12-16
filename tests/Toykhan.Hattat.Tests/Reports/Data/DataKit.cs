using System.Globalization;
using System.Numerics;
using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Template;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Reports.Data;

/// <summary>
/// What the tests of the data side share: the options of a report that has no fonts (the data side reads none), a template that has only the keys
/// of its groups and of its sorting, and the rows put in order, read from a table that is written in the test.
/// </summary>
internal static class DataKit
{
    // A collection that has no font and is never read: the options need one, and the data side does not lay out a text.
    private static readonly FontCollection NoFonts = new();

    internal static ReportOptions Options(CultureInfo? culture = null, IComparer<string>? comparer = null) =>
        new() { Fonts = NoFonts, Culture = culture, TextComparer = comparer };

    internal static ReportTemplate Keys(string[] groups, string[] sorting, params ReportSection[] sections) => new()
    {
        PageSize = PageSize.A4,
        Groups = groups.Select(column => new ReportSortKey(column)).ToArray(),
        Sorting = sorting.Select(column => new ReportSortKey(column)).ToArray(),
        Sections = sections,
    };

    // A comparer of texts that answers as the test says.
    internal sealed class Answers(Func<string, string, int> answer) : IComparer<string>
    {
        public int Compare(string? x, string? y) => answer(x!, y!);
    }

    internal static ReportData Table(string[] columns, params object?[][] rows) => new(columns, rows);

    internal static SortedRows Read(
        ReportData data,
        ReportTemplate template,
        ReportOptions? options = null,
        WarningCollector? warnings = null,
        CancellationToken token = default) =>
        SortedRows.Read(data, template, options ?? Options(), warnings ?? new WarningCollector(), token);

    // The values of a column in the rows that are put in order, as texts that tell the type too, so that "1" and 1 are two things.
    internal static IReadOnlyList<string> Column(SortedRows rows, string column) =>
        Enumerable.Range(0, rows.Count).Select(row => Show(rows.Value(row, column))).ToArray();

    internal static string Show(object? value) => value switch
    {
        null => "null",
        string text => "'" + text + "'",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture) + ":" + value.GetType().Name,
        _ => value + ":" + value.GetType().Name,
    };

    // The warnings as lines: kind, place, name, count.
    internal static IReadOnlyList<string> Lines(WarningCollector warnings) => warnings.ToList()
        .Select(warning => string.Create(CultureInfo.InvariantCulture, $"{warning.Kind} {warning.Path} {warning.Name ?? "-"} x{warning.Count}"))
        .ToArray();

    // One text against another, by code units.
    internal static void Is(string expected, string? actual) => OrdinalAssert.Equal([expected], [actual]);

    // The section of a kind and a level that has no element: what the flow needs to be built.
    internal static ReportSection Section(ReportSectionKind kind, int level = 0, bool print = true) =>
        TemplateSamples.Section(kind, level, 10) with { Print = print };

    /// <summary>
    /// A value of any kind that a cell can have, from a small set for each kind, so that equal values of two types come up (a 1 that is an int, a
    /// long, a decimal, a double, a float and a half; a text that two comparers tell apart or not).
    /// </summary>
    internal static object? Mixed(Random random)
    {
        // A small set of values for each kind, so that equal values of two types come up.
        var small = random.Next(0, 6);
        return random.Next(0, 22) switch
        {
            0 => null,
            1 => DBNull.Value,
            2 => random.Next(0, 2) == 0,
            3 => small,
            4 => (long)small,
            5 => (decimal)small / 2,
            6 => small / 2.0,
            7 => (float)small / 2,
            8 => (Half)(small / 2.0),
            9 => double.NaN,
            10 => random.Next(0, 2) == 0 ? double.PositiveInfinity : double.NegativeInfinity,
            11 => new DateTime(2026, 12, 1 + small, small, 0, 0, (DateTimeKind)random.Next(0, 3)),
            12 => new DateTimeOffset(2026, 12, 1 + small, small, 0, 0, TimeSpan.FromHours(random.Next(-8, 9))),
            13 => new DateOnly(2026, 12, 1 + small),
            14 => new[] { "a", "A", "b", "B", string.Empty, " ", "\U000000e1" }[small],
            15 => (char)('a' + small),
            16 => (DayOfWeek)small,
            17 => BigInteger.Pow(10, 30 + small),
            18 => random.Next(0, 2) == 0 ? 1e29 * (small + 1) : -1e29 * (small + 1),
            19 => small * 0.1 + small * 0.2,
            20 => (Int128)small,
            _ => Guid.Empty,
        };
    }
}
