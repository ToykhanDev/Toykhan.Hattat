using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// Reads the Unicode data files and refuses any file that does not have the SHA-256 digest recorded for it in the pin
/// file. The digest is computed over the very bytes that are then parsed, so the file cannot change in between, and
/// there is no option to skip the check: the generator does not trust that fetch.sh has run.
/// </summary>
internal static partial class PinnedFiles
{
    [GeneratedRegex("^[0-9a-f]{64}  [A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PinLine();

    /// <summary>The digests of the pin file: file name to lower case hex digest.</summary>
    public static Dictionary<string, string> LoadPins(string pinFile)
    {
        var name = Path.GetFileName(pinFile);
        if (!File.Exists(pinFile))
        {
            throw GenerationException.CheckFailed($"cannot read {name}: the file does not exist ({pinFile})");
        }

        var pins = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = File.ReadAllText(pinFile, new UTF8Encoding(false, true)).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            // A line that is not a pin is an error, so that a damaged pin file cannot lose a pin without notice.
            if (!PinLine().IsMatch(line))
            {
                throw GenerationException.CheckFailed($"{name} line {i + 1} is not '<SHA-256 digest>  <file name>'");
            }

            var digest = line[..64];
            var file = line[66..];
            if (!pins.TryAdd(file, digest))
            {
                throw GenerationException.CheckFailed($"{name} pins {file} more than once");
            }
        }

        return pins;
    }

    /// <summary>
    /// The text of each file, in the order of the names. Every pin is looked up before any file is read; a file that
    /// is missing stops the run with exit code 2, a file with another digest than its pin with exit code 1.
    /// </summary>
    public static Dictionary<string, string> ReadVerified(string directory, string pinFile, IReadOnlyList<string> names)
    {
        var pins = LoadPins(pinFile);
        foreach (var name in names)
        {
            if (!pins.ContainsKey(name))
            {
                throw GenerationException.CheckFailed($"no SHA-256 digest is pinned for {name} in {Path.GetFileName(pinFile)}");
            }
        }

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path))
            {
                throw GenerationException.CannotRun($"{name} is missing from {directory}; run: bash tools/unicode/fetch.sh");
            }

            var bytes = File.ReadAllBytes(path);
            var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(digest, pins[name], StringComparison.Ordinal))
            {
                throw GenerationException.CheckFailed(
                    $"{name} does not match its pinned digest (pinned {pins[name]}, found {digest}); run: bash tools/unicode/fetch.sh");
            }

            try
            {
                texts[name] = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw GenerationException.CannotRun($"{name} is not UTF-8 text");
            }
        }

        return texts;
    }
}
