namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// The command line. All paths default to places below the repository root: the data files to artifacts/ucd/17.0.0,
/// the pin file to tools/unicode/ucd-17.0.0.sha256 and the output to src/Toykhan.Hattat/Unicode. generate.sh passes the
/// root; the other paths exist for tools/tests/unicode.test.sh, which runs the generator on copies of the data.
/// </summary>
internal sealed record Options(bool Check, string? Root, string? UcdDirectory, string? PinsFile, string? OutputDirectory)
{
    public const string Usage = "usage: generate.sh [--check] [--ucd <directory>] [--pins <file>] [--out <directory>]";

    public static Options Parse(IReadOnlyList<string> arguments)
    {
        var options = new Options(false, null, null, null, null);
        for (var i = 0; i < arguments.Count; i++)
        {
            switch (arguments[i])
            {
                case "--check":
                    options = options with { Check = true };
                    break;
                case "--root":
                    options = options with { Root = Value(arguments, ref i) };
                    break;
                case "--ucd":
                    options = options with { UcdDirectory = Value(arguments, ref i) };
                    break;
                case "--pins":
                    options = options with { PinsFile = Value(arguments, ref i) };
                    break;
                case "--out":
                    options = options with { OutputDirectory = Value(arguments, ref i) };
                    break;
                default:
                    throw GenerationException.CannotRun(Usage);
            }
        }

        return options;
    }

    private static string Value(IReadOnlyList<string> arguments, ref int index)
    {
        if (index + 1 >= arguments.Count)
        {
            throw GenerationException.CannotRun(Usage);
        }

        index++;
        return arguments[index];
    }
}
