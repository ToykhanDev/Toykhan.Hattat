using System.Globalization;
using Toykhan.Hattat.Reports;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// <see cref="IReportValues"/> that a test fills by hand, and that remembers what it was asked. The layout is tried with it without the data side:
/// the text of an element is what the test says for its path, and the questions of the layout (the row of the values and the range of the rows, for
/// each element) are read back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Answers.</b> For a text: what <see cref="Texts"/> has for the path of the element; else what <see cref="TextFor"/> gives, if it gives a text;
/// else the text of a static element as it is; else the path itself with the row, <c>Sections[3].Elements[0]@4</c>, which is the same every time and
/// shows which row the layout asked for. A <see cref="PageNumberElement"/> is an <see cref="InvalidOperationException"/>, as it is for the real
/// values. For an image key: what <see cref="Keys"/> has for the path (null is an answer), else what <see cref="KeyFor"/> gives, if it gives a key,
/// else the key of the element, else null.
/// </para>
/// <para>
/// Every question is kept in <see cref="TextAsks"/> and <see cref="KeyAsks"/>, each in the order in which it came, and <see cref="Asked"/> writes all
/// of them as lines, in the order in which they came.
/// </para>
/// </remarks>
internal sealed class FakeValues : IReportValues
{
    /// <summary>A question for a text.</summary>
    internal sealed record TextAsk(ReportTextElement Element, string Path, int ValueRow, int FirstRow, int LastRow);

    /// <summary>A question for the key of an image.</summary>
    internal sealed record KeyAsk(ImageElement Element, string Path, int ValueRow);

    /// <summary>The text of an element by its path.</summary>
    internal Dictionary<string, string> Texts { get; } = new(StringComparer.Ordinal);

    /// <summary>The key of the image of an element by its path; null is an answer too (an image that is not to be printed).</summary>
    internal Dictionary<string, string?> Keys { get; } = new(StringComparer.Ordinal);

    /// <summary>What gives a text for the elements that <see cref="Texts"/> has not got; null (or a null answer) for none.</summary>
    internal Func<TextAsk, string?>? TextFor { get; set; }

    /// <summary>What gives a key for the elements that <see cref="Keys"/> has not got, by the row; null (or a null answer) for none.</summary>
    internal Func<KeyAsk, string?>? KeyFor { get; set; }

    /// <summary>The questions for texts, in order.</summary>
    internal List<TextAsk> TextAsks { get; } = [];

    /// <summary>The questions for keys, in order.</summary>
    internal List<KeyAsk> KeyAsks { get; } = [];

    private readonly List<string> _log = [];

    /// <inheritdoc />
    public string GetText(ReportTextElement element, string path, int valueRow, int firstRow, int lastRow)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(path);
        if (element is PageNumberElement)
        {
            throw new InvalidOperationException("The text of a page number is made when the pages are counted.");
        }

        var ask = new TextAsk(element, path, valueRow, firstRow, lastRow);
        TextAsks.Add(ask);
        _log.Add(string.Create(CultureInfo.InvariantCulture, $"text {path} row {valueRow} of {firstRow}..{lastRow}"));
        if (Texts.TryGetValue(path, out var told))
        {
            return told;
        }

        if (TextFor?.Invoke(ask) is { } made)
        {
            return made;
        }

        return element is StaticTextElement fixedText ? fixedText.Text : string.Create(CultureInfo.InvariantCulture, $"{path}@{valueRow}");
    }

    /// <inheritdoc />
    public string? GetImageKey(ImageElement element, string path, int valueRow)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(path);
        KeyAsks.Add(new KeyAsk(element, path, valueRow));
        _log.Add(string.Create(CultureInfo.InvariantCulture, $"image {path} row {valueRow}"));
        if (Keys.TryGetValue(path, out var told))
        {
            return told;
        }

        return KeyFor?.Invoke(new KeyAsk(element, path, valueRow)) ?? element.Key;
    }

    /// <summary>
    /// What was asked, a line for each question in the order in which they came: <c>text Sections[3].Elements[0] row 4 of 4..4</c> and <c>image
    /// Sections[3].Elements[3] row 4</c>.
    /// </summary>
    internal IReadOnlyList<string> Asked() => _log.ToArray();
}
