using System.Globalization;
using System.Text.RegularExpressions;

namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// Reads the eleven Unicode data files and works out the value of each property for every code point from 0 to
/// 0x10FFFF. The "@missing" lines of a file apply first, in file order (a later line overrides an earlier one), and the
/// lines that list code points override them (UAX #44, section 4.2.8). Whatever the generator does not expect is an
/// error: a value it does not know, two lines for the same code point, a code point that gets no value where the file
/// is meant to give one to every code point, a file of another Unicode version. Nothing is guessed.
/// </summary>
internal static partial class UnicodeDataBuilder
{
    public const string Version = "17.0.0";

    public const int CodePointCount = 0x110000;

    private const string AliasesFile = "PropertyValueAliases.txt";

    /// <summary>The data files the generator reads, by file name.</summary>
    public static readonly string[] InputFiles =
    [
        "DerivedBidiClass.txt", "BidiBrackets.txt", "BidiMirroring.txt", "LineBreak.txt", "EastAsianWidth.txt", "Scripts.txt",
        "ScriptExtensions.txt", AliasesFile, "DerivedGeneralCategory.txt", "emoji-data.txt", "DerivedCoreProperties.txt",
    ];

    // The members of the small enums, in the order in which they are declared. The classes of Bidi_Class and the widths of
    // East_Asian_Width are compared with PropertyValueAliases.txt, so that a value the file adds is noticed.
    private static readonly string[] BidiClasses =
    [
        "L", "R", "AL", "EN", "ES", "ET", "AN", "CS", "NSM", "BN", "B", "S", "WS", "ON", "LRE", "LRO", "RLE", "RLO", "PDF", "LRI", "RLI",
        "FSI", "PDI",
    ];

    private static readonly string[] EastAsianWidths = ["N", "A", "H", "W", "F", "Na"];

    private static readonly string[] BracketTypes = ["None", "Open", "Close"];

    private static readonly string[] IndicConjunctBreaks = ["None", "Linker", "Consonant", "Extend"];

    // Hrkt (Katakana_Or_Hiragana) is a value of the property that no code point has in Scripts.txt: it is for the
    // scripts of whole texts, so it gets no member.
    private const string KatakanaOrHiragana = "Hrkt";

    private static readonly (string Short, UnicodeCategory Category)[] GeneralCategories =
    [
        ("Lu", UnicodeCategory.UppercaseLetter), ("Ll", UnicodeCategory.LowercaseLetter), ("Lt", UnicodeCategory.TitlecaseLetter),
        ("Lm", UnicodeCategory.ModifierLetter), ("Lo", UnicodeCategory.OtherLetter),
        ("Mn", UnicodeCategory.NonSpacingMark), ("Mc", UnicodeCategory.SpacingCombiningMark), ("Me", UnicodeCategory.EnclosingMark),
        ("Nd", UnicodeCategory.DecimalDigitNumber), ("Nl", UnicodeCategory.LetterNumber), ("No", UnicodeCategory.OtherNumber),
        ("Zs", UnicodeCategory.SpaceSeparator), ("Zl", UnicodeCategory.LineSeparator), ("Zp", UnicodeCategory.ParagraphSeparator),
        ("Cc", UnicodeCategory.Control), ("Cf", UnicodeCategory.Format), ("Cs", UnicodeCategory.Surrogate),
        ("Co", UnicodeCategory.PrivateUse), ("Cn", UnicodeCategory.OtherNotAssigned),
        ("Pc", UnicodeCategory.ConnectorPunctuation), ("Pd", UnicodeCategory.DashPunctuation), ("Ps", UnicodeCategory.OpenPunctuation),
        ("Pe", UnicodeCategory.ClosePunctuation), ("Pi", UnicodeCategory.InitialQuotePunctuation),
        ("Pf", UnicodeCategory.FinalQuotePunctuation), ("Po", UnicodeCategory.OtherPunctuation),
        ("Sm", UnicodeCategory.MathSymbol), ("Sc", UnicodeCategory.CurrencySymbol), ("Sk", UnicodeCategory.ModifierSymbol),
        ("So", UnicodeCategory.OtherSymbol),
    ];

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    [GeneratedRegex("^[A-Z][a-z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex ScriptCode();

    /// <summary>Builds the data from the text of the files named in <see cref="InputFiles"/>.</summary>
    public static UnicodeData Build(IReadOnlyDictionary<string, string> texts)
    {
        var aliasesLines = texts[AliasesFile].Split('\n');
        CheckVersion(AliasesFile, aliasesLines);
        var aliases = ValueAliases.Parse(AliasesFile, texts[AliasesFile]);

        var files = new Dictionary<string, UcdFile>(StringComparer.Ordinal);
        foreach (var name in InputFiles)
        {
            if (name == AliasesFile)
            {
                continue;
            }

            var file = UcdFile.Parse(name, texts[name]);
            CheckVersion(name, file.Lines);
            files[name] = file;
        }

        var (script, scriptCodes, scriptMap) = BuildScript(files["Scripts.txt"], aliases);
        var (extensionSet, extensionSets) = BuildScriptExtensions(files["ScriptExtensions.txt"], scriptMap, scriptCodes.Length);
        var (bracketType, bracketPairs) = BuildBrackets(files["BidiBrackets.txt"]);

        return new UnicodeData
        {
            BidiClass = BuildBidiClass(files["DerivedBidiClass.txt"], aliases),
            BracketType = new EnumTable(
                "BracketType", "The Bidi_Paired_Bracket_Type property: whether a character is an opening or a closing paired bracket.",
                BracketTypes, bracketType),
            LineBreak = BuildLineBreak(files["LineBreak.txt"], aliases),
            Script = script,
            EastAsianWidth = BuildEastAsianWidth(files["EastAsianWidth.txt"], aliases),
            IndicConjunctBreak = BuildIndicConjunctBreak(files["DerivedCoreProperties.txt"]),
            ScriptCodes = scriptCodes,
            GeneralCategory = BuildGeneralCategory(files["DerivedGeneralCategory.txt"]),
            ExtendedPictographic = BuildExtendedPictographic(files["emoji-data.txt"]),
            BracketPairs = bracketPairs,
            MirrorPairs = BuildMirrors(files["BidiMirroring.txt"]),
            ScriptExtensionSet = extensionSet,
            ScriptExtensionSets = extensionSets,
        };
    }

    // ---- the version ---------------------------------------------------------------------------------------------

    private static void CheckVersion(string name, string[] lines)
    {
        if (name == "emoji-data.txt")
        {
            // The name of this file does not carry the version; the header does: "# Version: 17.0".
            var header = lines.Take(30).Select(line => line.TrimEnd('\r'));
            if (!header.Contains("# Version: 17.0", StringComparer.Ordinal))
            {
                throw GenerationException.CannotRun($"{name} is not a file of Unicode 17.0: its header lacks the line '# Version: 17.0'");
            }

            return;
        }

        var expected = $"# {Path.GetFileNameWithoutExtension(name)}-{Version}.txt";
        var first = lines[0].TrimEnd('\r');
        if (!string.Equals(first, expected, StringComparison.Ordinal))
        {
            throw GenerationException.CannotRun($"{name} is not a file of Unicode {Version}: its first line is '{first}', not '{expected}'");
        }
    }

    // ---- values of one property per code point -------------------------------------------------------------------

    /// <summary>Maps the names of a property's values, as the files write them, to the numbers of the enum's members.</summary>
    private sealed class ValueMap
    {
        private readonly string property;
        private readonly Dictionary<string, int> ordinals = new(StringComparer.Ordinal);
        private readonly IReadOnlyDictionary<string, string>? names;

        public ValueMap(string property, IReadOnlyList<string> members, IReadOnlyDictionary<string, string>? names)
        {
            this.property = property;
            this.names = names;
            for (var i = 0; i < members.Count; i++)
            {
                ordinals.Add(members[i], i);
            }
        }

        public int Get(string file, int line, string text)
        {
            var member = names is not null && names.TryGetValue(text, out var resolved) ? resolved : text;
            if (!ordinals.TryGetValue(member, out var ordinal))
            {
                throw GenerationException.CannotRun($"{file} line {line}: unknown {property} value '{text}'");
            }

            return ordinal;
        }
    }

    /// <summary>
    /// Gives every code point its value: the "@missing" lines first, then the data lines. <paramref name="select"/>
    /// returns the text of the value of the property the line is about, or null for a line about another property
    /// (some files carry several). Two data lines must not cover the same code point. A code point that is left without
    /// a value gets <paramref name="defaultValue"/>, or is an error if there is none.
    /// </summary>
    private static int[] Assign(UcdFile file, Func<string[], string?> select, ValueMap map, int? defaultValue)
    {
        var values = new int[CodePointCount];
        Array.Fill(values, -1);

        foreach (var line in file.Missing)
        {
            var text = select(line.Fields);
            if (text is not null)
            {
                Array.Fill(values, map.Get(file.Name, line.Number, text), line.First, line.Last - line.First + 1);
            }
        }

        var listed = new bool[CodePointCount];
        foreach (var line in file.Entries)
        {
            var text = select(line.Fields);
            if (text is null)
            {
                continue;
            }

            var value = map.Get(file.Name, line.Number, text);
            for (var codePoint = line.First; codePoint <= line.Last; codePoint++)
            {
                if (listed[codePoint])
                {
                    throw GenerationException.CannotRun($"{file.Name} line {line.Number}: U+{codePoint:X4} is already given by an earlier line");
                }

                listed[codePoint] = true;
                values[codePoint] = value;
            }
        }

        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            if (values[codePoint] >= 0)
            {
                continue;
            }

            if (defaultValue is not { } fallback)
            {
                throw GenerationException.CannotRun($"{file.Name}: U+{codePoint:X4} gets no value from any line of the file");
            }

            values[codePoint] = fallback;
        }

        return values;
    }

    private static string? FirstField(string[] fields) => fields[0];

    private static void RequireSameValues(string property, IEnumerable<string> known, IEnumerable<string> inTheFile)
    {
        var expected = known.Order(StringComparer.Ordinal).ToArray();
        var actual = inTheFile.Order(StringComparer.Ordinal).ToArray();
        if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
        {
            throw GenerationException.CannotRun(
                $"{AliasesFile}: the values of {property} are {string.Join(' ', actual)}, but the generator knows {string.Join(' ', expected)}");
        }
    }

    private static void RequireEveryValueUsed(string file, string property, IReadOnlyList<string> members, int[] values)
    {
        var used = new bool[members.Count];
        foreach (var value in values)
        {
            used[value] = true;
        }

        for (var i = 0; i < used.Length; i++)
        {
            if (!used[i])
            {
                throw GenerationException.CannotRun($"{file}: no code point has the {property} value {members[i]}");
            }
        }
    }

    // ---- Bidi_Class, Line_Break, East_Asian_Width ----------------------------------------------------------------

    private static EnumTable BuildBidiClass(UcdFile file, ValueAliases aliases)
    {
        RequireSameValues("Bidi_Class", BidiClasses, aliases.ShortNames("bc"));
        var map = new ValueMap("Bidi_Class", BidiClasses, aliases.NamesToShort("bc"));
        var values = Assign(file, FirstField, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "Bidi_Class", BidiClasses, values);
        return new EnumTable("BidiClass", "The Bidi_Class property: the bidirectional character types of UAX #9.", BidiClasses, values);
    }

    private static EnumTable BuildLineBreak(UcdFile file, ValueAliases aliases)
    {
        // Every class of the property is a member, with the short name of PropertyValueAliases.txt, in alphabetical order.
        var members = aliases.ShortNames("lb").Order(StringComparer.Ordinal).ToArray();
        foreach (var member in members)
        {
            RequireIdentifier(member, "Line_Break");
        }

        var map = new ValueMap("Line_Break", members, aliases.NamesToShort("lb"));
        var values = Assign(file, FirstField, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "Line_Break", members, values);
        return new EnumTable(
            "LineBreakClass", "The Line_Break property: the line breaking classes of UAX #14, as LineBreak.txt gives them, unresolved.", members, values);
    }

    private static EnumTable BuildEastAsianWidth(UcdFile file, ValueAliases aliases)
    {
        RequireSameValues("East_Asian_Width", EastAsianWidths, aliases.ShortNames("ea"));
        var map = new ValueMap("East_Asian_Width", EastAsianWidths, aliases.NamesToShort("ea"));
        var values = Assign(file, FirstField, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "East_Asian_Width", EastAsianWidths, values);
        return new EnumTable("EastAsianWidth", "The East_Asian_Width property (UAX #11).", EastAsianWidths, values);
    }

    private static void RequireIdentifier(string name, string property)
    {
        if (!Identifier().IsMatch(name))
        {
            throw GenerationException.CannotRun($"{AliasesFile}: the {property} value '{name}' cannot be a member name");
        }
    }

    // ---- Script, Script_Extensions -------------------------------------------------------------------------------

    private static (EnumTable Table, string[] Codes, ValueMap Map) BuildScript(UcdFile file, ValueAliases aliases)
    {
        // Unknown, Common and Inherited come first; the other scripts follow in the alphabetical order of their names.
        var rows = aliases.Values("sc")
            .Where(row => row[0] != KatakanaOrHiragana)
            .OrderBy(row => row[0] switch { "Zzzz" => 0, "Zyyy" => 1, "Zinh" => 2, _ => 3 })
            .ThenBy(row => row[1], StringComparer.Ordinal)
            .ToArray();

        var members = new string[rows.Length];
        var codes = new string[rows.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < rows.Length; i++)
        {
            codes[i] = rows[i][0];
            members[i] = rows[i][1].Replace("_", string.Empty, StringComparison.Ordinal);
            if (!ScriptCode().IsMatch(codes[i]))
            {
                throw GenerationException.CannotRun($"{AliasesFile}: '{codes[i]}' is not an ISO 15924 code of one capital and three small letters");
            }

            RequireIdentifier(members[i], "Script");
            if (!seen.Add(members[i]))
            {
                throw GenerationException.CannotRun($"{AliasesFile}: two scripts are called {members[i]} once their underscores are left out");
            }
        }

        var map = new ValueMap("Script", codes, aliases.NamesToShort("sc"));
        var values = Assign(file, FirstField, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "Script", codes, values);

        var table = new EnumTable(
            "UnicodeScript",
            "The Script property (UAX #24). Common is for characters used by several scripts, Inherited for combining marks that take the script of " +
            "their base, and Unknown for code points that no script owns.",
            members, values);
        return (table, codes, map);
    }

    private static (int[] SetOfCodePoint, IReadOnlyList<int[]> Sets) BuildScriptExtensions(UcdFile file, ValueMap scripts, int scriptCount)
    {
        RequireMissing(file, "<script>");

        var setOfCodePoint = new int[CodePointCount];
        var listed = new bool[CodePointCount];
        var sets = new List<int[]>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in file.Entries)
        {
            var names = line.Fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0)
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: the line names no script");
            }

            var set = names.Select(name => scripts.Get(file.Name, line.Number, name)).ToArray();
            if (set.Distinct().Count() != set.Length)
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: a script is named twice");
            }

            var key = string.Join(',', set);
            if (!numbers.TryGetValue(key, out var number))
            {
                sets.Add(set);
                number = sets.Count;
                numbers.Add(key, number);
            }

            for (var codePoint = line.First; codePoint <= line.Last; codePoint++)
            {
                if (listed[codePoint])
                {
                    throw GenerationException.CannotRun($"{file.Name} line {line.Number}: U+{codePoint:X4} is already given by an earlier line");
                }

                listed[codePoint] = true;
                setOfCodePoint[codePoint] = number;
            }
        }

        if (sets.Count > 255 || scriptCount > 256)
        {
            throw GenerationException.CannotRun($"{file.Name}: there are too many script extension sets or scripts for tables of bytes");
        }

        return (setOfCodePoint, sets);
    }

    // The "@missing" lines of a file that is a map from code points to values by exception only: every one must say what
    // the generator assumes, which is that a code point that is not listed has no entry.
    private static void RequireMissing(UcdFile file, string expected)
    {
        foreach (var line in file.Missing)
        {
            if (!string.Equals(line.Fields[0], expected, StringComparison.Ordinal))
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: the @missing value is '{line.Fields[0]}', not '{expected}'");
            }
        }
    }

    // ---- General_Category, Extended_Pictographic, Indic_Conjunct_Break -------------------------------------------

    private static int[] BuildGeneralCategory(UcdFile file)
    {
        var shortNames = GeneralCategories.Select(entry => entry.Short).ToArray();
        var map = new ValueMap("General_Category", shortNames, null);

        // Every code point is listed in this file, unassigned ones as Cn: a gap is an error.
        var ordinals = Assign(file, FirstField, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "General_Category", shortNames, ordinals);

        // The table holds the numbers of System.Globalization.UnicodeCategory, which is how the library returns them.
        return ordinals.Select(ordinal => (int)GeneralCategories[ordinal].Category).ToArray();
    }

    private static int[] BuildExtendedPictographic(UcdFile file)
    {
        // emoji-data.txt lists code points with a property; the ones it does not list do not have it.
        var map = new ValueMap("Extended_Pictographic", ["No", "Yes"], null);
        var values = Assign(file, fields => fields[0] == "Extended_Pictographic" ? "Yes" : null, map, defaultValue: 0);
        if (!values.Contains(1))
        {
            throw GenerationException.CannotRun($"{file.Name}: no code point has the property Extended_Pictographic");
        }

        return values;
    }

    private static EnumTable BuildIndicConjunctBreak(UcdFile file)
    {
        // DerivedCoreProperties.txt holds many properties; the lines of this one read "code point ; InCB ; value".
        var map = new ValueMap("Indic_Conjunct_Break", IndicConjunctBreaks, null);
        var values = Assign(file, fields => fields.Length >= 2 && fields[0] == "InCB" ? fields[1] : null, map, defaultValue: null);
        RequireEveryValueUsed(file.Name, "Indic_Conjunct_Break", IndicConjunctBreaks, values);
        return new EnumTable(
            "IndicConjunctBreak", "The Indic_Conjunct_Break property (UAX #44), as UAX #29 uses it for grapheme clusters of Indic scripts.",
            IndicConjunctBreaks, values);
    }

    // ---- Bidi_Paired_Bracket, Bidi_Mirroring_Glyph ---------------------------------------------------------------

    private static (int[] Types, (int CodePoint, int Paired)[] Pairs) BuildBrackets(UcdFile file)
    {
        var types = new int[CodePointCount];
        var paired = new SortedDictionary<int, int>();
        foreach (var line in file.Entries)
        {
            var partner = line.Fields.Length >= 2 ? UcdFile.ParseCodePoint(line.Fields[0]) : -1;
            if (line.First != line.Last || partner < 0)
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: expected 'code point; paired bracket; type'");
            }

            var kind = line.Fields[1];
            if (kind == "n")
            {
                continue;
            }

            if (kind is not ("o" or "c"))
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: unknown Bidi_Paired_Bracket_Type value '{kind}'");
            }

            if (!paired.TryAdd(line.First, partner))
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: U+{line.First:X4} is already given by an earlier line");
            }

            types[line.First] = kind == "o" ? 1 : 2;
        }

        // A bracket pair is two characters that name each other, one opening and one closing.
        foreach (var (codePoint, partner) in paired)
        {
            if (!paired.TryGetValue(partner, out var back) || back != codePoint || types[partner] == types[codePoint])
            {
                throw GenerationException.CannotRun(
                    $"{file.Name}: U+{codePoint:X4} and U+{partner:X4} are not an opening and a closing bracket that name each other");
            }
        }

        return (types, paired.Select(pair => (pair.Key, pair.Value)).ToArray());
    }

    private static (int CodePoint, int Mirror)[] BuildMirrors(UcdFile file)
    {
        RequireMissing(file, "<none>");

        var mirrors = new SortedDictionary<int, int>();
        foreach (var line in file.Entries)
        {
            var mirror = UcdFile.ParseCodePoint(line.Fields[0]);
            if (line.First != line.Last || mirror < 0)
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: expected 'code point; mirror image'");
            }

            if (!mirrors.TryAdd(line.First, mirror))
            {
                throw GenerationException.CannotRun($"{file.Name} line {line.Number}: U+{line.First:X4} is already given by an earlier line");
            }
        }

        return mirrors.Select(pair => (pair.Key, pair.Value)).ToArray();
    }
}
