namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Appends to a log file that the test hosts of the other target frameworks may be writing to at the same time.
/// </summary>
/// <remarks>
/// The tests of the two target frameworks may run at the same time and write to the one file; on Windows (and wherever a file that another
/// process holds is refused) the open fails for a moment, and the test is not to fail for that. The append is tried again a number of times.
/// </remarks>
internal static class SharedLog
{
    private const int Attempts = 60;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    /// <summary>Appends <paramref name="text"/> to the file, trying up to 60 times, 50 ms apart; the last error reaches the caller.</summary>
    public static void Append(string path, string text) => Append(path, text, Attempts, Pause);

    /// <summary>
    /// Appends <paramref name="text"/> to the file, trying again after an <see cref="IOException"/> until <paramref name="attempts"/> are used,
    /// sleeping <paramref name="pause"/> between two attempts. Returns the number of the attempt that wrote (1 when the first did).
    /// </summary>
    internal static int Append(string path, string text, int attempts, TimeSpan pause) => Append(path, text, attempts, () => Thread.Sleep(pause));

    /// <summary>
    /// The same, with the waiting left to the caller: <paramref name="wait"/> runs once after each failed attempt that another one follows. A test
    /// lets go of the file from there, so what it sees does not depend on how long anything takes.
    /// </summary>
    internal static int Append(string path, string text, int attempts, Action wait)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.AppendAllText(path, text);
                return attempt;
            }
            catch (IOException) when (attempt < attempts)
            {
                wait();
            }
        }
    }
}
