using Toykhan.Hattat.Tests.Documents;
using Toykhan.Hattat.Tests.Output;

// A startup hook of .NET (DOTNET_STARTUP_HOOKS) is a type of this name in no namespace, with a method Initialize that runs before the entry point of
// the process. A test that needs a process of its own (another time zone, or no globalization data) starts the test assembly with it; the process
// does its work here and ends. Nothing happens in a test run: the runner does not name a hook.
internal static class StartupHook
{
    public const string TimeZoneVariable = "HATTAT_TEST_TIME_ZONE_CHILD";

    public const string InvariantAddressVariable = "HATTAT_TEST_INVARIANT_ADDRESS_CHILD";

    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable(InvariantAddressVariable) == "1")
        {
            LinkAddressTests.WriteWithoutGlobalization(Console.Out);
            Console.Out.Flush();
            Environment.Exit(0);
        }

        if (Environment.GetEnvironmentVariable(TimeZoneVariable) == "1")
        {
            PdfInformationTests.WriteForTimeZone(Console.Out);
            Console.Out.Flush();
            Environment.Exit(0);
        }
    }
}
