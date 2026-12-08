namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// A problem that stops the generator. The message is for the person who runs it and the exit code for scripts:
/// 1 means a check failed (an input does not have its pinned digest, or the generated files differ from the files on
/// disk); 2 means the generator could not do its work (a file is missing or cannot be read, the data is not what the
/// generator expects, an option is wrong).
/// </summary>
internal sealed class GenerationException : Exception
{
    private GenerationException(int exitCode, string message)
        : base(message)
    {
        ExitCode = exitCode;
    }

    public int ExitCode { get; }

    public static GenerationException CheckFailed(string message) => new(1, message);

    public static GenerationException CannotRun(string message) => new(2, message);
}
