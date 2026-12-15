using System.Text;
using System.Text.RegularExpressions;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The texts of the repository are invented, because it is public (CONTRIBUTING.md). The examples, the documents and the tests share one invented theme, a bookshop
/// (Hattat Books) with its books and its orders, and name no real company, person or place. Two things keep it so. A book is known by its ISBN, and a number that
/// passes the check digit of one may be that of a real book, whose publisher is a real company: no file has such a number, so a number of that form in a sample text
/// is one that cannot be on the register. And no file has a word of the theme that the first drafts of the samples had (a shipping company, with its cargo, its
/// containers and its ports) or the name of a place that they named.
/// </summary>
public class SampleDataTests
{
    // An ISBN-13 is 13 digits that begin with 978 or 979, which may have a hyphen or a space between them; the last digit is the one that makes the sum of the digits, weighted 1 and 3
    // in turn, a multiple of 10. It stands by itself: a run of digits inside a longer word, such as a hash written in hexadecimal, is not a number that is given as an ISBN.
    private static readonly Regex Isbn13 = new(@"(?<![\p{L}\p{N}])97[89](?:[- ]?[0-9]){10}(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);

    // An ISBN-10 is nine digits and a tenth that may be X (10), whose sum, weighted 1 to 9, is the remainder of a division by 11. Ten digits are a number of many other things (a size, an
    // identifier), so the number has to be given as an ISBN.
    private static readonly Regex Isbn10 = new(@"ISBN(?:-10)?:?[ ]?(?<number>[0-9](?:[- ]?[0-9]){8}[- ]?[0-9X])(?![0-9X])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // Words of the theme of the first drafts, which are English or Turkish words (or the Latin spelling of a name), and are looked for whole, in any case, with or without the ending of a plural: a ship, a
    // container and a port in Turkish, and the cities that the ports were in.
    private static readonly string[] WordsOfTheTheme =
    [
        "bill of lading", "cargo", "consignee", "container", "freight", "manifest", "port", "quay", "shipment", "tide", "trading", "vessel",
        "gemi", "konteyner", "liman",
        "Istanbul", "Jeddah", "Mersin", "Shanghai",
    ];

    // The same in the scripts that are written without a space between all the words, and so are looked for as parts of a text: Istanbul with or without the dot of its capital I (U+0130), then in Arabic
    // trade, the name of a company ("the light"), Jeddah, port, "the container" and shipping, and in Chinese goods, the hold of a ship, the sea and port.
    private static readonly string[] PartsOfTheTheme =
    [
        "stanbul",
        "تجار", "النور", "جدة", "ميناء", "الحاوية", "شحن",
        "货", "舱", "海", "港",
    ];

    private static readonly Regex Theme = new(
        @"(?<![\p{L}\p{N}_])(?<word>" + string.Join("|", WordsOfTheTheme.Select(word => Regex.Escape(word).Replace(@"\ ", @"\s+", StringComparison.Ordinal))) + @")(?:s|es)?(?![\p{L}\p{N}_])"
        + "|(?<part>" + string.Join("|", PartsOfTheTheme.Select(Regex.Escape)) + ")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A file may have one of these words for what it means in another field. A container is what Docker runs an image in (the build on Alpine, and a job of GitHub), and in CommonMark what holds a block: a quote or
    // an item of a list. A manifest is also the list of the images that one name of a Docker image stands for. No other file has them, and no file has another word.
    private static readonly (string Path, string Word)[] OtherMeanings =
    [
        (".github/workflows/ci.yml", "container"),
        ("tools/ci/alpine.Dockerfile", "manifest"),
        ("tools/tests/package.test.sh", "container"),
        ("tests/Toykhan.Hattat.Tests/Docs/DocumentationSamplesTests.cs", "container"),
        ("tests/Toykhan.Hattat.Tests/Support/UcdFiles.cs", "container"),
    ];

    // This file is not looked at for the words: it has all of them. The notes on the design say what the library is for and what it is not for; they are not a sample, and say what a container is of Docker.
    private const string ThisFile = "tests/Toykhan.Hattat.Tests/Support/SampleDataTests.cs";

    private const string DesignNotes = "docs/design/";

    // What a build or a run of the tests makes is not a file of the repository (.gitignore names the same folders; the results of the tests of the Alpine job are in test-results at the root).
    private static readonly string[] FoldersOfWhatIsMade = ["bin", "obj", ".git", ".vs", ".idea", ".vscode", "node_modules", "artifacts", "TestResults", "test-results"];

    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> Files = new(ReadTextFiles);

    // ---- the number of a book ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_check_digit_of_an_isbn_is_worked_out_and_a_number_is_taken_for_one_only_if_it_passes()
    {
        // Two numbers that are used to show how the check digit is worked out (each may be that of a real book), built from parts so that this file does not have one whole.
        var thirteen = "978" + "-0-306-" + "40615-7";
        var ten = "0-306-" + "40615-2";
        var withX = "0-8044-" + "2957-X"; // the tenth digit is 10 here
        var thirteenDigits = thirteen.Replace("-", string.Empty, StringComparison.Ordinal);
        var tenDigits = ten.Replace("-", string.Empty, StringComparison.Ordinal);

        Assert.True(PassesCheckDigit(thirteen));
        Assert.True(PassesCheckDigit(ten));
        Assert.True(PassesCheckDigit(tenDigits));
        Assert.False(PassesCheckDigit("978-0-306-40615-8")); // the last digit is not the check digit
        Assert.False(PassesCheckDigit("0-306-40615-3"));
        Assert.True(PassesCheckDigit(withX));

        Assert.Single(IsbnsIn($"The book {thirteen} is on the shelf."));
        Assert.Single(IsbnsIn($"ISBN {ten}"));
        var both = IsbnsIn($"ISBN-10: {ten}, and {thirteen}").ToList();
        Assert.Equal(2, both.Count);
        Assert.Single(both, number => number.StartsWith("ISBN", StringComparison.Ordinal));
        Assert.Empty(IsbnsIn("978-0-306-40615-8 and ISBN 0-306-40615-3")); // a check digit that is wrong: the number cannot be on the register
        Assert.Empty(IsbnsIn(tenDigits + " is ten digits that are not given as an ISBN"));
        Assert.Empty(IsbnsIn("Order 481 has 24.300 pages and 2147483647 is the largest int."));
        Assert.Empty(IsbnsIn(thirteenDigits + "0 is fourteen digits"));
        Assert.Empty(IsbnsIn("the digits e" + thirteenDigits + "f are in the middle of a hash")); // a number that stands by itself is the number of a book
        Assert.Single(IsbnsIn("(" + thirteen + ")"));
    }

    [Fact]
    public void No_text_file_of_the_repository_has_a_number_that_passes_the_check_digit_of_an_isbn()
    {
        var found = new List<string>();
        foreach (var (path, text) in Files.Value)
        {
            found.AddRange(IsbnsIn(text).Select(number => $"{path}: {number}"));
        }

        Assert.True(found.Count == 0, "A number that may be that of a real book is in: " + string.Join("; ", found));
    }

    // ---- the words of the first drafts --------------------------------------------------------------------------------------

    [Fact]
    public void The_pattern_of_the_theme_sees_a_word_whole_in_any_case_and_a_part_of_a_text_and_nothing_inside_another_word()
    {
        string[] seen =
        [
            "Mersin Port", "the CARGO", "two containers", "a Shipment,", "one bill   of lading", "cargoes", "Trading", "(vessel)", "the tide", "on the quay",
            "konteyner", "Liman", "Istanbul", "İstanbul", "Jeddah", "Shanghai", "freight\n", "a manifest.",
            "ميناء", "للتجارة", "شركة النور", "الشحنة", "جدة", "货物", "上海",
        ];
        foreach (var text in seen)
        {
            Assert.Matches(Theme, text);
        }

        string[] notSeen =
        [
            "support", "an import", "ScriptIdentity", "portable", "reporter", "Port_of_call", "InContainer", "A_container_in_a_list", "tidewater", "transport", "carton", "manifestation",
            "Hello, world", "Hattat Books", "Book Corner", "مكتبة الخطاط", "中文", "geminate",
        ];
        foreach (var text in notSeen)
        {
            Assert.DoesNotMatch(Theme, text);
        }
    }

    [Fact]
    public void The_files_that_are_looked_at_are_the_text_files_of_the_repository_and_not_what_a_build_makes()
    {
        var paths = Files.Value.Select(file => file.Path).ToList();

        Assert.True(paths.Count > 100, $"Only {paths.Count} files were looked at: is {RepositoryRoot()} the folder of the repository?");
        foreach (var path in new[] { "README.md", ThisFile, "tests/Toykhan.Hattat.Tests/golden/lines-v1.json", "tests/Toykhan.Hattat.Tests/assets/fonts/README.md", ".githooks/pre-commit", "docs/design/first-gate.md" })
        {
            Assert.Contains(path, paths);
        }

        Assert.DoesNotContain(paths, path => path.StartsWith("tests/Toykhan.Hattat.Tests/assets/fonts/", StringComparison.Ordinal) && !path.EndsWith(".md", StringComparison.Ordinal) && !path.EndsWith(".txt", StringComparison.Ordinal));
        Assert.DoesNotContain(paths, path => path.EndsWith(".png", StringComparison.Ordinal));
        Assert.DoesNotContain(paths, path => path.Split('/').Any(segment => FoldersOfWhatIsMade.Contains(segment, StringComparer.Ordinal)));
        Assert.DoesNotContain(paths, path => path.StartsWith("out/", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_file_that_may_have_a_word_for_another_meaning_has_it()
    {
        foreach (var (path, word) in OtherMeanings)
        {
            var file = Files.Value.SingleOrDefault(candidate => candidate.Path == path);
            Assert.True(file.Path is not null, $"{path} is not a text file of the repository: take it out of the list of the files that have a word for another meaning.");
            Assert.True(
                WordsOfTheThemeIn(file.Text).Any(found => found == word),
                $"{path} does not have '{word}': take it out of the list of the files that have a word for another meaning.");
        }
    }

    [Fact]
    public void No_text_file_of_the_repository_has_a_word_of_the_first_drafts_or_the_name_of_a_place_that_they_had()
    {
        var found = new List<string>();
        foreach (var (path, text) in Files.Value)
        {
            if (path == ThisFile || path.StartsWith(DesignNotes, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in Theme.Matches(text))
            {
                var word = WordOf(match);
                if (OtherMeanings.Any(other => other.Path == path && other.Word == word))
                {
                    continue;
                }

                var line = text.AsSpan(0, match.Index).Count('\n') + 1;
                found.Add($"{path}:{line}: {match.Value}");
            }
        }

        Assert.True(
            found.Count == 0,
            $"{found.Count} place(s) of the repository have a word of the theme of the first drafts (a shipping company) or the name of a real place; the samples are those of an invented bookshop (CONTRIBUTING.md): "
            + string.Join("; ", found.Take(60)) + (found.Count > 60 ? "; ..." : string.Empty));
    }

    // ---- what the tests above look at --------------------------------------------------------------------------------------

    // The numbers in a text that are an ISBN whose check digit is right.
    private static IEnumerable<string> IsbnsIn(string text)
    {
        foreach (Match match in Isbn13.Matches(text))
        {
            if (PassesCheckDigit(match.Value))
            {
                yield return match.Value;
            }
        }

        foreach (Match match in Isbn10.Matches(text))
        {
            if (PassesCheckDigit(match.Groups["number"].Value))
            {
                yield return match.Value;
            }
        }
    }

    // Whether ten or thirteen digits (a hyphen or a space between them is left out) end in the check digit of an ISBN.
    private static bool PassesCheckDigit(string number)
    {
        var digits = number.Where(character => character is not ('-' or ' ')).ToArray();
        if (digits.Length == 13)
        {
            var sum = 0;
            for (var i = 0; i < 12; i++)
            {
                sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
            }

            return (10 - (sum % 10)) % 10 == digits[12] - '0';
        }

        if (digits.Length == 10)
        {
            var sum = 0;
            for (var i = 0; i < 9; i++)
            {
                sum += (digits[i] - '0') * (i + 1);
            }

            return sum % 11 == (char.ToUpperInvariant(digits[9]) == 'X' ? 10 : digits[9] - '0');
        }

        return false;
    }

    // The word of the theme that a match is, in lower case (the part of a text that it is of a script without spaces is its own word).
    private static string WordOf(Match match) => (match.Groups["word"].Success ? match.Groups["word"].Value : match.Groups["part"].Value).ToLowerInvariant();

    private static IEnumerable<string> WordsOfTheThemeIn(string text) => Theme.Matches(text).Select(WordOf);

    // The files of the repository that are text, with their text, as paths from the root of the repository with /, in order. A file is text if it has no NUL: the fonts, the images and the like are not.
    // This is the set that git has (the tracked files, but for the folders that .gitignore names, which are not entered); a test cannot ask git for it, because git may not be where the tests run (the
    // image of the Alpine job has none) and a checkout that belongs to another user is not one that git will read.
    private static IReadOnlyList<(string Path, string Text)> ReadTextFiles()
    {
        var root = RepositoryRoot();
        var files = new List<(string Path, string Text)>();

        void Visit(string directory)
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                var bytes = File.ReadAllBytes(file);
                if (Array.IndexOf(bytes, (byte)0) < 0)
                {
                    files.Add((relative, Encoding.UTF8.GetString(bytes)));
                }
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(child);
                var isOut = directory == root && name == "out"; // what the sample program writes: the folder at the root only (.gitignore)
                if (!isOut && !FoldersOfWhatIsMade.Contains(name, StringComparer.Ordinal))
                {
                    Visit(child);
                }
            }
        }

        Visit(root);
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return files;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The folder of the repository was not found above the test assembly.");
    }
}
