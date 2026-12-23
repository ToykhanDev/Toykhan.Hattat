using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// Locks the rule behind <see cref="RequiresPopplerFactAttribute"/>: the reference poppler tests are reported as
/// skipped everywhere except where HATTAT_REQUIRE_POPPLER=1 says the reference build is installed.
/// </summary>
public class RequiresPopplerFactTests
{
    private const string Variable = "HATTAT_REQUIRE_POPPLER";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("true")]
    public void Skips_the_test_unless_the_variable_is_1(string? value)
    {
        Assert.NotNull(SkipReasonWith(value));
    }

    [Fact]
    public void Runs_the_test_when_the_variable_is_1()
    {
        Assert.Null(SkipReasonWith("1"));
    }

    [Fact]
    public void The_skip_reason_says_how_to_run_the_test()
    {
        Assert.Contains("HATTAT_REQUIRE_POPPLER=1", SkipReasonWith(null), StringComparison.Ordinal);
    }

    // The attribute reads the variable when the test is discovered, before any test runs, and no test
    // reads it while running, so changing it here does not disturb other tests.
    private static string? SkipReasonWith(string? value)
    {
        var saved = Environment.GetEnvironmentVariable(Variable);
        try
        {
            Environment.SetEnvironmentVariable(Variable, value);
            return new RequiresPopplerFactAttribute().Skip;
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, saved);
        }
    }
}
