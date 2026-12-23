namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// A test that needs the reference poppler build (see <c>PopplerReaderTests</c>). It is reported as skipped,
/// not as passed, unless the HATTAT_REQUIRE_POPPLER environment variable is 1.
/// </summary>
public sealed class RequiresPopplerFactAttribute : FactAttribute
{
    /// <summary>Reads the environment variable when the test is discovered.</summary>
    public RequiresPopplerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("HATTAT_REQUIRE_POPPLER") != "1")
        {
            Skip = "requires the reference poppler build; set HATTAT_REQUIRE_POPPLER=1";
        }
    }
}
