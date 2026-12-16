using System.Globalization;
using System.Text;

namespace Toykhan.Hattat.Reports;

/// <summary>An error of a template: where it is, and what is wrong.</summary>
/// <param name="Path">The place in the template: <c>PageSize</c>, <c>MarginLeft</c>, <c>Groups</c> (more keys than the most), <c>Groups[0]</c>,
/// <c>Sorting[1]</c>, <c>Sections[2]</c> or <c>Sections[2].Elements[5]</c>.</param>
/// <param name="Message">What is wrong, in English. It has no value of any row in it.</param>
public sealed record ReportTemplateError(string Path, string Message);

/// <summary>
/// The template of a report is not right. The exception has all the errors of the template, in the order of the template, found before any row was
/// read.
/// </summary>
public sealed class ReportTemplateException : Exception
{
    // How many errors the message tells; all of them are in Errors.
    private const int ErrorsInMessage = 5;

    internal ReportTemplateException(IReadOnlyList<ReportTemplateError> errors)
        : base(MessageOf(errors))
    {
        Errors = Array.AsReadOnly(errors.ToArray());
    }

    /// <summary>All the errors, in the order of the template. The same template gives the same errors in the same order.</summary>
    public IReadOnlyList<ReportTemplateError> Errors { get; }

    private static string MessageOf(IReadOnlyList<ReportTemplateError> errors)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"The report template has {errors.Count} error(s).");
        for (var i = 0; i < Math.Min(errors.Count, ErrorsInMessage); i++)
        {
            text.Append(CultureInfo.InvariantCulture, $" {errors[i].Path}: {errors[i].Message}");
        }

        if (errors.Count > ErrorsInMessage)
        {
            text.Append(CultureInfo.InvariantCulture, $" (and {errors.Count - ErrorsInMessage} more; see Errors)");
        }

        return text.ToString();
    }
}
