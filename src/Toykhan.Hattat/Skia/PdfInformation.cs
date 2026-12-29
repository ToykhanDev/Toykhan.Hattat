using System.Globalization;
using System.Text;
using SkiaSharp;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// The information of a document that its PDF has: the texts and the creation date of <see cref="DocumentOptions"/>, read once, when the document is
/// made. Skia writes it as a dictionary of its own, the first object of the file, at the start of the first page.
/// </summary>
/// <remarks>
/// <b>The date is written again.</b> Skia takes the time that it is given in UTC, and adds to it an offset that it makes from the time zone of the
/// machine (the whole hours between two clock readings, so that half an hour is lost, and the sign or the size can be wrong across midnight). So the
/// value of the field is written over, before the first page is out of the buffer, with one of the same length that says the time in UTC: the places
/// of the objects of the file do not move.
/// </remarks>
internal sealed record PdfInformation
{
    // The value after "/CreationDate (D:": the date and time (14 digits), then the offset from UTC.
    private const string Utc = "+00'00'";
    private const int DateLength = 21;

    private PdfInformation()
    {
    }

    private string? Title { get; init; }

    private string? Author { get; init; }

    private string? Subject { get; init; }

    private string? Keywords { get; init; }

    private string? Creator { get; init; }

    private DateTime? Created { get; init; }

    /// <summary>The information of the options, or null when none of its fields is given (a text that is null or empty is not given).</summary>
    /// <exception cref="ArgumentException">A text has a surrogate that has no pair.</exception>
    public static PdfInformation? From(DocumentOptions options)
    {
        var information = new PdfInformation
        {
            Title = Given(options.Title, nameof(DocumentOptions.Title)),
            Author = Given(options.Author, nameof(DocumentOptions.Author)),
            Subject = Given(options.Subject, nameof(DocumentOptions.Subject)),
            Keywords = Given(options.Keywords, nameof(DocumentOptions.Keywords)),
            Creator = Given(options.Creator, nameof(DocumentOptions.Creator)),
            Created = options.Created?.UtcDateTime,
        };
        return information == new PdfInformation() ? null : information;
    }

    /// <summary>The metadata that the PDF document of Skia is made with: the default, with the fields that are given.</summary>
    public SKDocumentPdfMetadata Metadata()
    {
        var metadata = SKDocumentPdfMetadata.Default;
        metadata.Title = Title;
        metadata.Author = Author;
        metadata.Subject = Subject;
        metadata.Keywords = Keywords;
        metadata.Creator = Creator;
        metadata.Creation = Created;
        return metadata;
    }

    /// <summary>
    /// Writes the date over in the buffer that holds the start of the file, after the first page has been made and before any of it is let go.
    /// Nothing is done when no date is given. A failure of a write of the buffer is thrown first, as it is the reason for what the buffer lacks.
    /// </summary>
    /// <exception cref="InvalidOperationException">The field of the date is not where, or not as long as, the writer of Skia has it.</exception>
    public void WriteDate(SkiaPdfBuffer buffer)
    {
        if (Created is not { } created)
        {
            return;
        }

        buffer.ThrowIfFailed();
        WriteDate(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), created);
    }

    /// <summary>
    /// Writes <paramref name="created"/> (a time in UTC) over the value of the creation date of the information dictionary at the start of a PDF.
    /// Only the first object is looked in: the bytes of a picture or of a text further on can hold the same pattern. A text of the dictionary cannot
    /// (Skia escapes its parentheses and its line ends, or writes it in hexadecimal).
    /// </summary>
    /// <exception cref="InvalidOperationException">The field is not there or its value is not of the expected length; nothing is changed.</exception>
    internal static void WriteDate(Span<byte> start, DateTime created)
    {
        var key = "/CreationDate (D:"u8;
        var end = start.IndexOf("\nendobj"u8);
        var at = end < 0 ? -1 : start[..end].IndexOf(key);
        var value = at < 0 ? default : start[(at + key.Length)..end];
        if (value.IndexOf((byte)')') != DateLength)
        {
            throw new InvalidOperationException(
                "The creation date cannot be written: the drawing backend has not written its field as it is expected.");
        }

        // The invariant culture has the Gregorian calendar; the seconds are those that the time is in (the format does not round).
        Encoding.ASCII.GetBytes(created.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + Utc, value);
    }

    private static string? Given(string? text, string name)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
            {
                continue;
            }

            if (!char.IsSurrogatePair(text, i))
            {
                throw new ArgumentException($"The {name} of the document has a surrogate that has no pair, which is not text.", "options");
            }

            i++;
        }

        return text;
    }
}
