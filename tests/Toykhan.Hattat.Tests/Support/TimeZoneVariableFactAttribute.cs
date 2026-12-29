namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// A test that starts processes with another time zone in the variable TZ. It is reported as skipped on Windows, which does not read the variable,
/// and where the zones are not there (a Linux image without the time zone data), where each process would have the zone UTC.
/// </summary>
public sealed class TimeZoneVariableFactAttribute : FactAttribute
{
    /// <summary>Looks at the system when the test is discovered.</summary>
    public TimeZoneVariableFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Windows does not take the time zone of a process from the variable TZ";
        }
        else if (!Has("Europe/Athens") || !Has("Asia/Kolkata") || !Has("America/St_Johns"))
        {
            Skip = "the time zone data of the system does not have the zones of the test";
        }
    }

    private static bool Has(string zone) => TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _);
}
