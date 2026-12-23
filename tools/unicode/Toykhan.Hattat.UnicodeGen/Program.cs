namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// Generates src/Toykhan.Hattat/Unicode/*.g.cs from the Unicode data files. Run it through generate.sh. Exit codes:
/// 0 done (or, with --check, the files are up to date); 1 a check failed (the files differ, or a data file does not
/// have its pinned digest); 2 the generator could not run (see <see cref="GenerationException"/>).
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return Generator.Run(Options.Parse(args));
        }
        catch (GenerationException exception)
        {
            Console.Error.WriteLine("generate: " + exception.Message);
            return exception.ExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("generate: " + exception.Message);
            return 2;
        }
    }
}
