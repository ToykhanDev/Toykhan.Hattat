using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The texts of the repository are invented, because it is public (CONTRIBUTING.md). The examples, the documents and the tests share one invented theme, a bookshop
/// (Hattat Books) with its books and its orders, and name no real company, person or place. Two things keep it so. A book is known by its ISBN, and a number that
/// passes the check digit of one may be that of a real book, whose publisher is a real company: no file has such a number, so a number of that form in a sample text
/// is one that cannot be on the register. And no file has a word of the theme that the first drafts of the samples had (a shipping company, with its cargo, its
/// containers and its ports) or the name of a place that they named, whether the file writes the word with its letters or with escapes (the letters of Arabic and of
/// Chinese are escapes in many a test).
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

    // A word of the theme stands by itself: what is before it and after it is not a letter or a digit. An underscore is neither, so that the name of a test or of a constant, which is words that are joined by
    // underscores, has the word that it has (a name that is Port_of_call has the word port, and one that is InContainer, which has letters beside it, has none).
    private static readonly Regex Theme = new(
        @"(?<![\p{L}\p{N}])(?<word>" + string.Join("|", WordsOfTheTheme.Select(word => Regex.Escape(word).Replace(@"\ ", @"\s+", StringComparison.Ordinal))) + @")(?:s|es)?(?![\p{L}\p{N}])"
        + "|(?<part>" + string.Join("|", PartsOfTheTheme.Select(Regex.Escape)) + ")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A character as a file of C# or JSON may write it: a backslash and a lower case u and four hexadecimal digits, or a backslash and a capital U and eight (a character that is not in the first plane of Unicode).
    private static readonly Regex Escape = new(@"\\u(?<code>[0-9A-Fa-f]{4})|\\U(?<code>[0-9A-Fa-f]{8})", RegexOptions.CultureInvariant);

    // The quote, the plus and the quote that stand between two literals of C# that are joined ("978-" + "1-" + "2"): a file may write a number in parts, which a pattern of digits does not see as one number.
    private static readonly Regex GlueOfLiterals = new(@"""\s*\+\s*""", RegexOptions.CultureInvariant);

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

    // The file that is at the root of the repository and of no other folder: a list of files that has it is a list of the files of the repository.
    private const string RootMarker = "Toykhan.Hattat.slnx";

    // What a build or a run of the tests makes is not a file of the repository (.gitignore names the same folders; the results of the tests of the Alpine job are in test-results at the root).
    private static readonly string[] FoldersOfWhatIsMade = ["bin", "obj", ".git", ".vs", ".idea", ".vscode", "node_modules", "artifacts", "TestResults", "test-results"];

    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> Files = new(() => ReadTextFiles(RepositoryRoot(), TrackedFiles(RepositoryRoot())));

    // ---- the number of a book ---------------------------------------------------------------------------------------------

    // The numbers that the tests of the check digit work with are made when the tests run, and none is written in this file: a number that passes the check digit of an ISBN may be that of a real book, whose
    // publisher is a real company, and no file of the repository has one. Each is made of digits that a generator with a fixed seed gives (the same in every run) and of the check digit that the definition
    // asks for (see Complete).
    [Fact]
    public void The_check_digit_of_an_isbn_is_worked_out_and_a_number_is_taken_for_one_only_if_it_passes()
    {
        var thirteenDigits = Complete("978" + InventedDigits(9, 1));
        var tenDigits = Complete(InventedDigits(9, 2));
        var withXDigits = Enumerable.Range(3, 100).Select(number => Complete(InventedDigits(9, number))).First(number => number.EndsWith('X')); // the tenth digit is 10 here
        var thirteen = Hyphenated(thirteenDigits);
        var ten = Hyphenated(tenDigits);

        Assert.True(PassesCheckDigit(thirteen));
        Assert.True(PassesCheckDigit(thirteenDigits));
        Assert.True(PassesCheckDigit(ten));
        Assert.True(PassesCheckDigit(tenDigits));
        Assert.True(PassesCheckDigit(Hyphenated(withXDigits)));
        Assert.True(PassesCheckDigit(withXDigits));

        // The last digit is not the check digit: of the digits that can stand last (and X, for ten digits) only the one that was worked out passes.
        foreach (var digits in new[] { thirteenDigits, tenDigits, withXDigits })
        {
            foreach (var last in CharactersAt(digits.Length, digits.Length - 1).Where(last => last != digits[^1]))
            {
                Assert.False(PassesCheckDigit(Hyphenated(digits[..^1] + last)), $"The number that ends in {last} passes, as one that ends in {digits[^1]} does.");
            }
        }

        Assert.Single(IsbnsIn($"The book {thirteen} is on the shelf."));
        Assert.Single(IsbnsIn($"ISBN {ten}"));
        Assert.Single(IsbnsIn($"ISBN {Hyphenated(withXDigits)}"));
        var both = IsbnsIn($"ISBN-10: {ten}, and {thirteen}").ToList();
        Assert.Equal(2, both.Count);
        Assert.Single(both, number => number.StartsWith("ISBN", StringComparison.Ordinal));
        Assert.Empty(IsbnsIn($"{WithAnotherLastDigit(thirteen)} and ISBN {WithAnotherLastDigit(ten)}")); // a check digit that is wrong: the number cannot be on the register
        Assert.Empty(IsbnsIn(tenDigits + " is ten digits that are not given as an ISBN"));
        Assert.Empty(IsbnsIn("Order 481 has 24.300 pages and 2147483647 is the largest int."));
        Assert.Empty(IsbnsIn(thirteenDigits + "0 is fourteen digits"));
        Assert.Empty(IsbnsIn("the digits e" + thirteenDigits + "f are in the middle of a hash")); // a number that stands by itself is the number of a book
        Assert.Single(IsbnsIn("(" + thirteen + ")"));
    }

    // What the definition of the check digits makes true of any number, and not of a number that a test is given: of the digits that can stand last one passes; a number of which one digit is changed does not;
    // and one of which two digits that stand side by side are swapped does not either, but for an ISBN-13 where the two are 5 apart (the weights of the places are 1 and 3, so a swap moves the weighted
    // sum by twice the difference, which for 5 is a multiple of 10).
    [Fact]
    public void The_check_digit_of_an_isbn_is_the_one_that_the_definition_gives_and_catches_what_it_should()
    {
        for (var number = 0; number < 300; number++)
        {
            foreach (var body in new[] { "978" + InventedDigits(9, number), InventedDigits(9, number) })
            {
                Assert.Single(CharactersAt(body.Length + 1, body.Length), last => PassesCheckDigit(body + last));

                var valid = Complete(body);
                for (var place = 0; place < valid.Length; place++)
                {
                    foreach (var other in CharactersAt(valid.Length, place).Where(other => other != valid[place]))
                    {
                        Assert.False(PassesCheckDigit(valid[..place] + other + valid[(place + 1)..]), $"A number of which the digit at {place} was changed to {other} passes.");
                    }
                }

                // A swap that puts the X that ends a number of ten digits in front of its end is not a number that can be written.
                for (var place = 0; place + 1 < valid.Length && valid[place + 1] != 'X'; place++)
                {
                    var swapped = valid[..place] + valid[place + 1] + valid[place] + valid[(place + 2)..];
                    var notCaught = valid[place] == valid[place + 1] || (valid.Length == 13 && Math.Abs(valid[place] - valid[place + 1]) == 5);

                    Assert.Equal(notCaught, PassesCheckDigit(swapped));
                }
            }
        }
    }

    // A number that a file writes in parts is a number of the file: "978-" + "1-" + "..." is one number for the compiler, but the digits that stand between quotes and plus signs are not one number for a pattern of digits.
    [Fact]
    public void A_number_that_a_file_writes_as_literals_that_a_plus_joins_is_seen_whole()
    {
        var number = Hyphenated(Complete("979" + InventedDigits(9, 4)));
        string[] parts = [number[..4], number[4..9], number[9..]];
        var onOneLine = "var number = \"" + string.Join("\" + \"", parts) + "\";";
        var overLines = "var number = \"" + string.Join("\"\n            + \"", parts) + "\";";

        Assert.Empty(IsbnsIn(onOneLine));
        Assert.Equal(number, Assert.Single(IsbnsIn(Glued(onOneLine))));
        Assert.Equal(number, Assert.Single(IsbnsIn(Glued(overLines))));
        Assert.Equal(number, Assert.Single(IsbnsIn(Glued($"The book {number}."))));
        Assert.Empty(IsbnsIn(Glued("var text = \"a\" + \"b\" + \"c\";"))); // literals that are joined and are not a number are what they were
    }

    [Fact]
    public void No_text_file_of_the_repository_has_a_number_that_passes_the_check_digit_of_an_isbn()
    {
        var found = new List<string>();
        foreach (var (path, text) in Files.Value)
        {
            var whole = IsbnsIn(text).ToHashSet(StringComparer.Ordinal);
            found.AddRange(whole.Select(number => $"{path}: {number}"));
            found.AddRange(IsbnsIn(Glued(text)).Where(number => !whole.Contains(number)).Select(number => $"{path}: {number} (written in parts)"));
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
            "Port_of_call", "A_container_in_a_list", "Cargo_manifest_is_drawn", "MERSIN_PORT", "the_tide", "_quay_", // words that are joined by underscores are words
            "ميناء", "للتجارة", "ناشر النور", "الشحنة", "جدة", "货物", "上海",
        ];
        foreach (var text in seen)
        {
            Assert.Matches(Theme, text);
        }

        string[] notSeen =
        [
            "support", "an import", "ScriptIdentity", "portable", "reporter", "InContainer", "tidewater", "transport", "carton", "manifestation", "airport", "report_card", // letters beside it, or an underscore beside them
            "Hello, world", "Hattat Books", "Book Corner", "مكتبة الخطاط", "中文", "geminate",
        ];
        foreach (var text in notSeen)
        {
            Assert.DoesNotMatch(Theme, text);
        }
    }

    [Fact]
    public void A_word_that_a_file_writes_with_escapes_is_a_word_of_the_file_and_the_place_is_the_line_that_has_it()
    {
        // The escapes are made here from the letters of the words, so that this file does not have a word of the theme written in either of the two ways.
        (string Written, string Word)[] cases =
        [
            ("النور", "النور"), ("تجارة", "تجار"), ("جدة", "جدة"), ("ميناء", "ميناء"), ("شحنة", "شحن"), ("海", "海"), ("上海", "海"),
            ("Mersin", "mersin"), ("Jeddah", "jeddah"), ("cargo", "cargo"),
        ];
        foreach (var (written, word) in cases)
        {
            foreach (var wide in new[] { false, true })
            {
                foreach (var lowerCase in new[] { false, true })
                {
                    var line = "    [InlineData(\"" + Escaped(written, wide, lowerCase) + "\")]";
                    var place = Assert.Single(PlacesOf("first\nsecond\n" + line + "\nfourth"));
                    Assert.Equal(3, place.Line);
                    Assert.Equal(word, place.Word);
                    Assert.True(place.Escaped, $"The word {word} is written with escapes in the line {line}.");
                }
            }
        }

        // A word of which only some letters are escapes is one all the same.
        Assert.Equal("mersin", Assert.Single(PlacesOf("Mer" + Escaped("sin", false, false))).Word);
        Assert.Equal("mersin", Assert.Single(PlacesOf(Escaped("M", false, true) + "ersin")).Word);

        // A word that is in a line as it is and again with escapes is one place; two words of the theme in a line are two.
        Assert.Single(PlacesOf("Mersin " + Escaped("Mersin", false, false)));
        OrdinalAssert.Equal(["jeddah", "mersin"], PlacesOf("Mersin " + Escaped("Jeddah", false, false)).Select(place => place.Word).Order(StringComparer.Ordinal));
        Assert.False(Assert.Single(PlacesOf("Mersin")).Escaped);

        // The words that the samples have now are not words of the theme, written either way; and what is not a character that a text can have, or is not whole, stays as it is.
        string[] notWords =
        [
            Escaped("كتاب النثر للقراءة", false, false), Escaped("قائمة الإصدارات الكلاسيكية في المكتبة", false, true), Escaped("文物单上", true, false), Escaped("Book Corner", false, false),
            "\\u" + "D800", "\\u" + "D83D" + "\\u" + "DE00", "\\U" + "0001F600", "\\U" + "00110000", "\\u" + "00", "\\u" + "0001" + "pot",
            "Mer" + "\\u" + "0000" + "sin", "a" + "\\u" + "0020" + "b", "\\" + "u" + "12G4",
        ];
        foreach (var text in notWords)
        {
            Assert.Empty(PlacesOf(text));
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
    public void The_files_are_those_that_git_lists_when_it_does_and_those_of_the_folders_that_a_build_does_not_make_when_it_does_not()
    {
        var root = NewFolder();
        try
        {
            Write(root, RootMarker, "<Solution />\n");
            Write(root, "README.md", "A text.\n");
            Write(root, "docs/guide.md", "A guide.\n");
            Write(root, "notes/draft.txt", "A note that is not in the repository.\n");
            Write(root, "bin/made.txt", "What a build made.\n");
            Write(root, "src/obj/kept.txt", "A file in a folder that is called obj, which git is told of.\n");
            Write(root, "out/hello.txt", "What the sample program wrote, in the folder at the root.\n");
            Write(root, "src/out/code.txt", "A folder that is called out but is not at the root.\n");
            File.WriteAllBytes(Path.Combine(root, "image.bin"), [1, 0, 2]); // not text: it has a NUL

            // Git cannot say: the files of the folders, but for the folders that a build makes and what is not text.
            OrdinalAssert.Equal(
                new[] { RootMarker, "README.md", "docs/guide.md", "notes/draft.txt", "src/out/code.txt" }.Order(StringComparer.Ordinal),
                ReadTextFiles(root, tracked: null).Select(file => file.Path));

            // Git says: only those that it lists (and that are there, and are text), wherever they are, and not the note, which it does not know.
            var tracked = new HashSet<string>([RootMarker, "README.md", "docs/guide.md", "src/obj/kept.txt", "image.bin", "gone.txt"], StringComparer.Ordinal);
            var listed = ReadTextFiles(root, tracked);
            OrdinalAssert.Equal(
                new[] { RootMarker, "README.md", "docs/guide.md", "src/obj/kept.txt" }.Order(StringComparer.Ordinal),
                listed.Select(file => file.Path));
            Assert.Equal("A guide.\n", listed.Single(file => file.Path == "docs/guide.md").Text);
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Git_is_run_in_the_folder_that_it_is_given_whatever_variables_of_a_repository_the_run_of_the_tests_has()
    {
        var saved = VariablesOfARepository.ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name), StringComparer.Ordinal);
        try
        {
            foreach (var name in VariablesOfARepository)
            {
                Environment.SetEnvironmentVariable(name, "somewhere");
            }

            var start = GitIn("folder", "ls-files", "-z");

            Assert.All(VariablesOfARepository, name => Assert.False(start.Environment.ContainsKey(name), $"{name} is left in the environment of git."));
            OrdinalAssert.Equal(["ls-files", "-z"], start.ArgumentList);
            Assert.Equal("folder", start.WorkingDirectory);
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [Fact]
    public void A_folder_that_is_not_a_checkout_has_no_list_of_tracked_files()
    {
        var root = NewFolder();
        try
        {
            // Git is not installed, or does not read the folder, or reads that of a repository that is not this one: all the same, there is no list.
            Write(root, RootMarker, "<Solution />\n");

            Assert.Null(TrackedFiles(root));
        }
        finally
        {
            Delete(root);
        }
    }

    [RequiresGitFact]
    public void The_tracked_files_of_a_checkout_are_the_files_that_git_lists_and_not_a_file_that_it_does_not_know()
    {
        var root = NewFolder();
        try
        {
            Write(root, RootMarker, "<Solution />\n");
            Write(root, "README.md", "A text.\n");
            Write(root, "bin/kept.txt", "A file in a folder that a build makes, which git is told of.\n");
            Write(root, "notes.txt", "A note that git is not told of.\n");
            Git(root, "init", "--quiet");
            Git(root, "add", "--", RootMarker, "README.md", "bin/kept.txt");

            var tracked = TrackedFiles(root);

            Assert.NotNull(tracked);
            OrdinalAssert.Equal(new[] { RootMarker, "README.md", "bin/kept.txt" }.Order(StringComparer.Ordinal), tracked.Order(StringComparer.Ordinal));
            OrdinalAssert.Equal(
                new[] { RootMarker, "README.md", "bin/kept.txt" }.Order(StringComparer.Ordinal),
                ReadTextFiles(root, tracked).Select(file => file.Path));
        }
        finally
        {
            Delete(root);
        }
    }

    [Fact]
    public void Each_file_that_may_have_a_word_for_another_meaning_has_it()
    {
        foreach (var (path, word) in OtherMeanings)
        {
            var file = Files.Value.SingleOrDefault(candidate => candidate.Path == path);
            Assert.True(file.Path is not null, $"{path} is not a text file of the repository: take it out of the list of the files that have a word for another meaning.");
            Assert.True(
                PlacesOf(file.Text).Any(place => place.Word == word),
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

            foreach (var place in PlacesOf(text))
            {
                if (OtherMeanings.Any(other => other.Path == path && other.Word == place.Word))
                {
                    continue;
                }

                found.Add($"{path}:{place.Line}: {place.Text}{(place.Escaped ? " (written with escapes)" : string.Empty)}");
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

    // The characters that a number of ten or of thirteen digits may have at a place: the digits, and X as well at the last place of ten (where it stands for 10).
    private static string CharactersAt(int length, int place) => length == 10 && place == 9 ? "0123456789X" : "0123456789";

    // The number that has the body (nine digits for an ISBN-10, twelve for an ISBN-13) and its check digit, found as the definition has it: the weighted sum of all of the digits (the weights are 1 and 3 in turn
    // for thirteen, and 10 down to 1 for ten) is a multiple of 10 for thirteen and of 11 for ten. The digit that makes it so is found by trying those that can stand last, and not by the formula of
    // PassesCheckDigit, so that the one is not the mistake of the other.
    private static string Complete(string body)
    {
        if (body.Length is not (9 or 12))
        {
            throw new ArgumentException("The body of an ISBN has nine or twelve digits.", nameof(body));
        }

        var thirteen = body.Length == 12;
        foreach (var last in CharactersAt(body.Length + 1, body.Length))
        {
            var sum = last == 'X' ? 10 : last - '0'; // the weight of the last place is 1, for ten and for thirteen digits
            for (var i = 0; i < body.Length; i++)
            {
                sum += (body[i] - '0') * (thirteen ? (i % 2 == 0 ? 1 : 3) : 10 - i);
            }

            if (sum % (thirteen ? 10 : 11) == 0)
            {
                return body + last;
            }
        }

        throw new InvalidOperationException($"No digit is the check digit of {body}.");
    }

    // The number with hyphens where a book has them (thirteen digits: groups of 3, 1, 3, 5 and 1; ten: 1, 3, 5 and 1). Where the groups end is no matter for the check digit.
    private static string Hyphenated(string digits) =>
        digits.Length == 13
            ? $"{digits[..3]}-{digits[3]}-{digits[4..7]}-{digits[7..12]}-{digits[12]}"
            : $"{digits[0]}-{digits[1..4]}-{digits[4..9]}-{digits[9]}";

    // The number with a last digit other than its own: one that does not pass the check.
    private static string WithAnotherLastDigit(string number) => number[..^1] + (number[^1] == '0' ? '1' : '0');

    // Digits that are the same in every run: the group of a length that a generator of the congruential kind gives for the number, which is its seed. They are not the digits of any number that a person gave.
    private static string InventedDigits(int length, int number)
    {
        var state = unchecked(((uint)number * 2_654_435_761u) + 1u);
        var digits = new char[length];
        for (var i = 0; i < length; i++)
        {
            state = unchecked((state * 1_664_525u) + 1_013_904_223u);
            digits[i] = (char)('0' + (int)((state >> 16) % 10u));
        }

        return new string(digits);
    }

    // The text of a file of C# with the literals that a plus joins made one ("978-" + "1-" + "2" is "978-1-2"): the quote, the plus and the quote between two literals are left out. A number that a file writes in
    // parts is whole in this text. It is for a number that a person writes so, to pass the check or by chance; a number that is hidden better (a name between the parts, a number that the code makes) is not seen.
    private static string Glued(string text) => GlueOfLiterals.Replace(text, string.Empty);

    // A place of a text that has a word of the theme: the number of its line, the word (in lower case, as the part of a text that it is of a script without spaces is its own word), the text of the file that is
    // the word, and whether the file writes it with escapes.
    private sealed record Place(int Line, string Word, string Text, bool Escaped);

    // The places of a text that have a word of the theme, each line looked at twice: as it is, and with its escapes put back to the characters that they stand for, as a compiler or a JSON reader reads it (a word
    // that is written with escapes is a word of the file, though a pattern of letters does not see it). A line that has a word in both is one place for that word.
    private static IReadOnlyList<Place> PlacesOf(string text)
    {
        var places = new List<Place>();
        foreach (Match match in Theme.Matches(text))
        {
            places.Add(new Place(text.AsSpan(0, match.Index).Count('\n') + 1, WordOf(match), match.Value, Escaped: false));
        }

        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains('\\', StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in Theme.Matches(Unescaped(lines[i])))
            {
                var word = WordOf(match);
                if (!places.Any(place => place.Line == i + 1 && place.Word == word))
                {
                    places.Add(new Place(i + 1, word, match.Value, Escaped: true));
                }
            }
        }

        return places;
    }

    // The text with each escape put back to the character that it stands for; an escape that is not a character that a text can have (beyond U+10FFFF) is left as it is, and two of a pair of surrogates give
    // the character that they are the two halves of.
    private static string Unescaped(string text) => Escape.Replace(text, match =>
    {
        var code = int.Parse(match.Groups["code"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return code switch
        {
            <= 0xFFFF => ((char)code).ToString(),
            <= 0x10FFFF => char.ConvertFromUtf32(code),
            _ => match.Value,
        };
    });

    // A text as a file of C# or JSON may have it, each character as an escape: a short one (a backslash, a lower case u, four digits) or a long one (a backslash, a capital U, eight digits), with the digits in
    // upper or in lower case. It is made from the letters, so that a test of this file has no word of the theme written with escapes.
    private static string Escaped(string text, bool wide, bool lowerCase) =>
        string.Concat(text.Select(character =>
        {
            var digits = ((int)character).ToString(wide ? "X8" : "X4", CultureInfo.InvariantCulture);
            return (wide ? "\\U" : "\\u") + (lowerCase ? digits.ToLowerInvariant() : digits);
        }));

    // The word of the theme that a match is, in lower case (the part of a text that it is of a script without spaces is its own word).
    private static string WordOf(Match match) => (match.Groups["word"].Success ? match.Groups["word"].Value : match.Groups["part"].Value).ToLowerInvariant();

    // The files of the repository that are text, with their text, as paths from the root of the repository with /, in order. A file is text if it has no NUL: the fonts, the images and the like are not.
    // They are the files that git tracks, when git can say (a note that is not in the repository, the folder of an editor or the file that stands for .git in a worktree are not files of the repository, and a
    // file that is tracked in a folder that a build makes is), and otherwise the files of the folders of the root but for the folders that .gitignore names, which are not entered: git may not be where the tests
    // run (the image of the Alpine job has none) and a checkout that belongs to another user is not one that git will read.
    private static IReadOnlyList<(string Path, string Text)> ReadTextFiles(string root, IReadOnlySet<string>? tracked)
    {
        var files = new List<(string Path, string Text)>();

        void Add(string file)
        {
            var bytes = File.ReadAllBytes(file);
            if (Array.IndexOf(bytes, (byte)0) < 0)
            {
                files.Add((Path.GetRelativePath(root, file).Replace('\\', '/'), Encoding.UTF8.GetString(bytes)));
            }
        }

        void Visit(string directory)
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                Add(file);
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

        if (tracked is null)
        {
            Visit(root);
        }
        else
        {
            foreach (var path in tracked)
            {
                var file = Path.Combine(root, path);
                if (File.Exists(file))
                {
                    Add(file);
                }
            }
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return files;
    }

    // The paths that git lists as tracked in the folder, as paths from it with /, or null if git cannot say: it is not installed, or it does not read the folder (a checkout that belongs to another user), or the
    // folder is not a checkout, or is a folder of another repository, whose list has not the file that is at the root of this one.
    private static HashSet<string>? TrackedFiles(string root)
    {
        try
        {
            using var process = Process.Start(GitIn(root, "ls-files", "-z"));
            if (process is null)
            {
                return null;
            }

            // Both pipes are read at once, so that what git writes to one cannot hold it up while the other is read.
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            Task.WaitAll(output, errors);
            if (process.ExitCode != 0)
            {
                return null;
            }

            var paths = output.Result.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            return paths.Contains(RootMarker) ? paths : null;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    // The variables that tell git where a repository is. A run of the tests that a hook or a script of git starts may have them, and git would then work on that repository and not on the folder that it is run in
    // (where it would, for one, make a repository of the repository that is being worked on).
    private static readonly string[] VariablesOfARepository =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE", "GIT_PREFIX",
    ];

    // Git to be run in a folder with some arguments, and not told by the variables of the run of the tests where a repository is.
    private static ProcessStartInfo GitIn(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var variable in VariablesOfARepository)
        {
            start.Environment.Remove(variable);
        }

        return start;
    }

    // Runs git in a folder that this file made, and fails if git does not end well.
    private static void Git(string folder, params string[] arguments)
    {
        using var process = Process.Start(GitIn(folder, arguments))!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WaitAll(output, errors);
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} ended with {process.ExitCode}: {errors.Result}");
    }

    // Deletes a folder that this file made. The objects that git makes in it are files that cannot be written, which Windows does not let go.
    private static void Delete(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hattat-sample-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Write(string root, string path, string text)
    {
        var file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, new UTF8Encoding(false));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, RootMarker)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The folder of the repository was not found above the test assembly.");
    }
}
