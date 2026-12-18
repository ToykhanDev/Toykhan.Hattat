using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using Toykhan.Hattat.Tests.Support;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Unicode;

/// <summary>
/// Fixed points of the Unicode 17.0.0 property tables. Every expected value was read from the data file that decides
/// it (DerivedBidiClass.txt with its @missing lines, BidiBrackets.txt, BidiMirroring.txt, LineBreak.txt, Scripts.txt,
/// ScriptExtensions.txt, DerivedGeneralCategory.txt, EastAsianWidth.txt, emoji-data.txt, DerivedCoreProperties.txt),
/// not from the generated tables. Expected enum values are written as member names so that the names are locked too.
/// </summary>
[Collection(LinearTime.CollectionName)]
public class UnicodePropertiesTests
{
    private const int LastCodePoint = 0x10FFFF;

    private static T Member<T>(string name) where T : struct, Enum
    {
        Assert.True(Enum.IsDefined(typeof(T), name), $"{typeof(T).Name} has no member named {name}.");
        return Enum.Parse<T>(name);
    }

    [Fact]
    public void Unicode_version_is_17_0_0() => Assert.Equal("17.0.0", UnicodeProperties.UnicodeVersion);

    // ---- Bidi_Class -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x0041, "L")]
    [InlineData(0x05D0, "R")]
    [InlineData(0x0627, "AL")]
    [InlineData(0x0031, "EN")]
    [InlineData(0x002B, "ES")]
    [InlineData(0x0023, "ET")]
    [InlineData(0x0661, "AN")]
    [InlineData(0x002C, "CS")]
    [InlineData(0x0301, "NSM")]
    [InlineData(0x00AD, "BN")]
    [InlineData(0x000A, "B")]
    [InlineData(0x0009, "S")]
    [InlineData(0x0020, "WS")]
    [InlineData(0x0021, "ON")]
    [InlineData(0x202A, "LRE")]
    [InlineData(0x202D, "LRO")]
    [InlineData(0x202B, "RLE")]
    [InlineData(0x202E, "RLO")]
    [InlineData(0x202C, "PDF")]
    [InlineData(0x2066, "LRI")]
    [InlineData(0x2067, "RLI")]
    [InlineData(0x2068, "FSI")]
    [InlineData(0x2069, "PDI")]
    public void Bidi_class_of_assigned_characters(int codePoint, string expected) =>
        Assert.Equal(Member<BidiClass>(expected), UnicodeProperties.GetBidiClass(codePoint));

    // DerivedBidiClass.txt: unassigned code points in blocks reserved for right-to-left scripts are R or AL, in the
    // Currency Symbols block ET, noncharacters and unassigned default-ignorable code points BN, all others L.
    [Theory]
    [InlineData(0x0378, "L")]
    [InlineData(0xE000, "L")]
    [InlineData(0xD800, "L")]
    [InlineData(0x0590, "R")]
    [InlineData(0x05FF, "R")]
    [InlineData(0x070E, "AL")]
    [InlineData(0x20CF, "ET")]
    [InlineData(0x10FFF, "R")]
    [InlineData(0x1EFFF, "R")]
    [InlineData(0xFDD0, "BN")]
    [InlineData(0xFFFF, "BN")]
    [InlineData(0x1FFFE, "BN")]
    [InlineData(0xE0080, "BN")]
    [InlineData(0x10FFFF, "BN")]
    public void Unassigned_code_points_follow_the_missing_rules_of_the_bidi_data(int codePoint, string expected) =>
        Assert.Equal(Member<BidiClass>(expected), UnicodeProperties.GetBidiClass(codePoint));

    // ---- Bidi_Paired_Bracket_Type, Bidi_Paired_Bracket, Bidi_Mirroring_Glyph --------------------------------------

    [Theory]
    [InlineData(0x0028, "Open", 0x0029)]
    [InlineData(0x0029, "Close", 0x0028)]
    [InlineData(0x005B, "Open", 0x005D)]
    [InlineData(0x005D, "Close", 0x005B)]
    [InlineData(0x007B, "Open", 0x007D)]
    [InlineData(0xFF08, "Open", 0xFF09)]
    [InlineData(0xFF09, "Close", 0xFF08)]
    [InlineData(0xFF62, "Open", 0xFF63)]
    [InlineData(0x2329, "Open", 0x232A)]
    [InlineData(0x232A, "Close", 0x2329)]
    [InlineData(0x3008, "Open", 0x3009)]
    [InlineData(0x3009, "Close", 0x3008)]
    public void Paired_brackets_know_their_partner(int codePoint, string type, int partner)
    {
        Assert.Equal(Member<BracketType>(type), UnicodeProperties.GetBracketType(codePoint, out var paired));
        Assert.Equal(partner, paired);
    }

    // The canonically equivalent angle brackets are separate entries here; merging them is the caller's job.
    [Fact]
    public void Canonically_equivalent_brackets_are_not_merged()
    {
        UnicodeProperties.GetBracketType(0x2329, out var pairOfLegacy);
        UnicodeProperties.GetBracketType(0x3008, out var pairOfCjk);
        Assert.NotEqual(pairOfLegacy, pairOfCjk);
    }

    // Characters that mirror but are not paired brackets, and characters that are neither: no partner (-1).
    [Theory]
    [InlineData(0x0041)]
    [InlineData(0x003C)]
    [InlineData(0x00AB)]
    [InlineData(0x0000)]
    [InlineData(0x10FFFF)]
    public void Other_characters_have_no_bracket_type_and_no_partner(int codePoint)
    {
        Assert.Equal(BracketType.None, UnicodeProperties.GetBracketType(codePoint, out var paired));
        Assert.Equal(-1, paired);
    }

    [Theory]
    [InlineData(0x0028, 0x0029)]
    [InlineData(0x0029, 0x0028)]
    [InlineData(0x003C, 0x003E)]
    [InlineData(0x003E, 0x003C)]
    [InlineData(0x005B, 0x005D)]
    [InlineData(0x00AB, 0x00BB)]
    [InlineData(0x00BB, 0x00AB)]
    [InlineData(0x2208, 0x220B)]
    [InlineData(0x2209, 0x220C)] // a [BEST FIT] entry of the file
    [InlineData(0x22A3, 0x22A2)]
    [InlineData(0x2329, 0x232A)]
    [InlineData(0xFF08, 0xFF09)]
    [InlineData(0xFF09, 0xFF08)]
    public void Mirror_is_the_code_point_with_the_mirrored_glyph(int codePoint, int expected) =>
        Assert.Equal(expected, UnicodeProperties.GetMirror(codePoint));

    // U+2140 is Bidi_Mirrored but has no mirror character; it is listed only in the trailer of BidiMirroring.txt.
    [Theory]
    [InlineData(0x0041)]
    [InlineData(0x0000)]
    [InlineData(0x2140)]
    [InlineData(0xD800)]
    [InlineData(0x10FFFF)]
    public void Mirror_of_a_character_without_a_mirror_is_the_character_itself(int codePoint) =>
        Assert.Equal(codePoint, UnicodeProperties.GetMirror(codePoint));

    [Fact]
    public void Brackets_and_mirrors_are_complete_and_symmetric()
    {
        int open = 0, close = 0, mirrored = 0;
        for (var cp = 0; cp <= LastCodePoint; cp++)
        {
            var type = UnicodeProperties.GetBracketType(cp, out var paired);
            if (type != BracketType.None)
            {
                // A bracket pair is two brackets of opposite type that name each other, and each is the other's mirror.
                var partnerType = UnicodeProperties.GetBracketType(paired, out var back);
                Assert.Equal(cp, back);
                Assert.Equal(type == BracketType.Open ? BracketType.Close : BracketType.Open, partnerType);
                Assert.Equal(paired, UnicodeProperties.GetMirror(cp));
                if (type == BracketType.Open)
                {
                    open++;
                }
                else
                {
                    close++;
                }
            }

            var mirror = UnicodeProperties.GetMirror(cp);
            if (mirror != cp)
            {
                mirrored++;
                Assert.Equal(cp, UnicodeProperties.GetMirror(mirror));
            }
        }

        // BidiBrackets.txt lists 64 pairs; BidiMirroring.txt lists 428 mappings.
        Assert.Equal(64, open);
        Assert.Equal(64, close);
        Assert.Equal(428, mirrored);
    }

    // ---- Line_Break -----------------------------------------------------------------------------------------------

    // One character of every Line_Break class of LineBreak.txt (49 classes).
    [Theory]
    [InlineData(0x00A7, "AI")]
    [InlineData(0x1B05, "AK")]
    [InlineData(0x0041, "AL")]
    [InlineData(0x0627, "AL")]
    [InlineData(0x11003, "AP")]
    [InlineData(0x1B50, "AS")]
    [InlineData(0x2014, "B2")]
    [InlineData(0x0009, "BA")]
    [InlineData(0x00B4, "BB")]
    [InlineData(0x000B, "BK")]
    [InlineData(0xFFFC, "CB")]
    [InlineData(0x3041, "CJ")]
    [InlineData(0x3001, "CL")]
    [InlineData(0x0301, "CM")]
    [InlineData(0x0029, "CP")]
    [InlineData(0x000D, "CR")]
    [InlineData(0x261D, "EB")]
    [InlineData(0x1F3FB, "EM")]
    [InlineData(0x0021, "EX")]
    [InlineData(0x00A0, "GL")]
    [InlineData(0xAC00, "H2")]
    [InlineData(0xAC01, "H3")]
    [InlineData(0x058A, "HH")]
    [InlineData(0x05D0, "HL")]
    [InlineData(0x002D, "HY")]
    [InlineData(0x4E2D, "ID")]
    [InlineData(0x2024, "IN")]
    [InlineData(0x002C, "IS")]
    [InlineData(0x1100, "JL")]
    [InlineData(0x11A8, "JT")]
    [InlineData(0x1160, "JV")]
    [InlineData(0x000A, "LF")]
    [InlineData(0x0085, "NL")]
    [InlineData(0x203C, "NS")]
    [InlineData(0x0031, "NU")]
    [InlineData(0x0028, "OP")]
    [InlineData(0x0025, "PO")]
    [InlineData(0x0024, "PR")]
    [InlineData(0x0022, "QU")]
    [InlineData(0x1F1E6, "RI")]
    [InlineData(0x0E01, "SA")]
    [InlineData(0xD800, "SG")]
    [InlineData(0x0020, "SP")]
    [InlineData(0x002F, "SY")]
    [InlineData(0x1BF2, "VF")]
    [InlineData(0x1B44, "VI")]
    [InlineData(0x2060, "WJ")]
    [InlineData(0x0378, "XX")]
    [InlineData(0x200B, "ZW")]
    [InlineData(0x200D, "ZWJ")]
    public void Line_break_class_of_one_character_per_class(int codePoint, string expected) =>
        Assert.Equal(Member<LineBreakClass>(expected), UnicodeProperties.GetLineBreakClass(codePoint));

    // The class is returned as the file gives it: AI, SA, CJ, SG and XX are not resolved here (UAX #14 LB1 is the
    // line breaker's rule).
    [Theory]
    [InlineData(0x00A7, "AI")]
    [InlineData(0x0E01, "SA")]
    [InlineData(0x3041, "CJ")]
    [InlineData(0xDFFF, "SG")]
    [InlineData(0x0378, "XX")]
    public void Line_break_class_is_returned_unresolved(int codePoint, string expected) =>
        Assert.Equal(Member<LineBreakClass>(expected), UnicodeProperties.GetLineBreakClass(codePoint));

    // The brief's rows and the defaults of unassigned code points (LineBreak.txt lists the ID and PR ranges).
    [Theory]
    [InlineData(0x4E2D, "ID")]
    [InlineData(0x1F600, "ID")]
    [InlineData(0x2FFFD, "ID")]
    [InlineData(0x3FFFD, "ID")]
    [InlineData(0x1FFFD, "ID")]
    [InlineData(0x1FAFF, "ID")]
    [InlineData(0x20CF, "PR")]
    [InlineData(0xE000, "XX")]
    [InlineData(0xFFFF, "XX")]
    [InlineData(0x10FFFF, "XX")]
    public void Line_break_class_of_ideographs_emoji_and_unassigned_code_points(int codePoint, string expected) =>
        Assert.Equal(Member<LineBreakClass>(expected), UnicodeProperties.GetLineBreakClass(codePoint));

    // ---- Script, Script_Extensions --------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x0041, "Latin")]
    [InlineData(0xFF21, "Latin")]
    [InlineData(0x05D0, "Hebrew")]
    [InlineData(0x0627, "Arabic")]
    [InlineData(0x0020, "Common")]
    [InlineData(0x0640, "Common")]
    [InlineData(0x3001, "Common")]
    [InlineData(0x1F600, "Common")]
    [InlineData(0x0301, "Inherited")]
    [InlineData(0x4E2D, "Han")]
    [InlineData(0x0E01, "Thai")]
    [InlineData(0x0915, "Devanagari")]
    [InlineData(0x3042, "Hiragana")]
    [InlineData(0x30A2, "Katakana")]
    [InlineData(0xAC00, "Hangul")]
    [InlineData(0x0378, "Unknown")]
    [InlineData(0xE000, "Unknown")]
    [InlineData(0xD800, "Unknown")]
    [InlineData(0x10FFFF, "Unknown")]
    public void Script_of_fixed_points(int codePoint, string expected) =>
        Assert.Equal(Member<UnicodeScript>(expected), UnicodeProperties.GetScript(codePoint));

    private static string[] ExtensionNames(int codePoint)
    {
        var names = new List<string>();
        foreach (var script in UnicodeProperties.GetScriptExtensions(codePoint))
        {
            names.Add(script.ToString());
        }

        return names.ToArray();
    }

    [Fact]
    public void Script_extensions_of_the_ideographic_comma_are_the_east_asian_scripts()
    {
        // ScriptExtensions.txt: 3001 ; Bopo Hang Hani Hira Kana Mong Yiii
        var names = ExtensionNames(0x3001);
        Assert.Contains("Han", names);
        Assert.Contains("Hiragana", names);
        Assert.Contains("Katakana", names);
        OrdinalAssert.Equal(
            new[] { "Bopomofo", "Hangul", "Han", "Hiragana", "Katakana", "Mongolian", "Yi" }.Order(StringComparer.Ordinal),
            names.Order(StringComparer.Ordinal));
        Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x3001));
    }

    [Fact]
    public void Script_extensions_of_the_tatweel_include_arabic()
    {
        // ScriptExtensions.txt: 0640 ; Adlm Arab Mand Mani Ougr Phlp Rohg Sogd Syrc
        var names = ExtensionNames(0x0640);
        Assert.Equal(9, names.Length);
        Assert.Contains("Arabic", names);
        Assert.Contains("Syriac", names);
        Assert.Contains("OldUyghur", names);
        Assert.DoesNotContain("Common", names);
    }

    [Theory]
    [InlineData(0x0041, "Latin")]
    [InlineData(0x05D0, "Hebrew")]
    [InlineData(0x0020, "Common")]
    [InlineData(0x0378, "Unknown")]
    [InlineData(0x10FFFF, "Unknown")]
    public void Script_extensions_without_an_entry_are_the_script_itself(int codePoint, string expected) =>
        OrdinalAssert.Equal(new[] { expected }, ExtensionNames(codePoint));

    [Fact]
    public void Script_extensions_of_a_devanagari_stress_sign_name_the_scripts_that_share_it()
    {
        // ScriptExtensions.txt: 0951 ; Beng Deva Gran Gujr Guru Knda Latn Mlym Nand Newa Orya Shrd Taml Telu Tirh
        var names = ExtensionNames(0x0951);
        Assert.Equal(15, names.Length);
        Assert.Contains("Devanagari", names);
        Assert.Contains("Latin", names);
    }

    // ---- General_Category -----------------------------------------------------------------------------------------

    // One character of every general category (30), named with System.Globalization.UnicodeCategory.
    [Theory]
    [InlineData(0x0041, "UppercaseLetter")]
    [InlineData(0x0061, "LowercaseLetter")]
    [InlineData(0x01C5, "TitlecaseLetter")]
    [InlineData(0x02B0, "ModifierLetter")]
    [InlineData(0x05D0, "OtherLetter")]
    [InlineData(0x0301, "NonSpacingMark")]
    [InlineData(0x0903, "SpacingCombiningMark")]
    [InlineData(0x20DD, "EnclosingMark")]
    [InlineData(0x0031, "DecimalDigitNumber")]
    [InlineData(0x2160, "LetterNumber")]
    [InlineData(0x00B2, "OtherNumber")]
    [InlineData(0x0020, "SpaceSeparator")]
    [InlineData(0x2028, "LineSeparator")]
    [InlineData(0x2029, "ParagraphSeparator")]
    [InlineData(0x000A, "Control")]
    [InlineData(0x00AD, "Format")]
    [InlineData(0xD800, "Surrogate")]
    [InlineData(0xDFFF, "Surrogate")]
    [InlineData(0xE000, "PrivateUse")]
    [InlineData(0xF0000, "PrivateUse")]
    [InlineData(0x10FFFD, "PrivateUse")]
    [InlineData(0x005F, "ConnectorPunctuation")]
    [InlineData(0x002D, "DashPunctuation")]
    [InlineData(0x0028, "OpenPunctuation")]
    [InlineData(0x0029, "ClosePunctuation")]
    [InlineData(0x00AB, "InitialQuotePunctuation")]
    [InlineData(0x00BB, "FinalQuotePunctuation")]
    [InlineData(0x0021, "OtherPunctuation")]
    [InlineData(0x002B, "MathSymbol")]
    [InlineData(0x0024, "CurrencySymbol")]
    [InlineData(0x005E, "ModifierSymbol")]
    [InlineData(0x00A9, "OtherSymbol")]
    [InlineData(0x0378, "OtherNotAssigned")]
    [InlineData(0x10FFFF, "OtherNotAssigned")]
    public void General_category_of_one_character_per_category(int codePoint, string expected)
    {
        Assert.True(Enum.IsDefined(typeof(UnicodeCategory), expected));
        Assert.Equal(Enum.Parse<UnicodeCategory>(expected), UnicodeProperties.GetGeneralCategory(codePoint));
    }

    // ---- East_Asian_Width -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x0000, "N")]
    [InlineData(0x00A1, "A")]
    [InlineData(0xFF61, "H")]
    [InlineData(0x4E2D, "W")]
    [InlineData(0xFF21, "F")]
    [InlineData(0x0041, "Na")]
    [InlineData(0x0378, "N")]
    [InlineData(0xE000, "A")]
    [InlineData(0x10FFFD, "A")]
    [InlineData(0x2FFFD, "W")]
    [InlineData(0x3FFFD, "W")]
    [InlineData(0x10FFFF, "N")]
    public void East_asian_width_of_fixed_points(int codePoint, string expected) =>
        Assert.Equal(Member<EastAsianWidth>(expected), UnicodeProperties.GetEastAsianWidth(codePoint));

    // ---- Extended_Pictographic ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x1F600, true)]
    [InlineData(0x1F004, true)]
    [InlineData(0x00A9, true)]
    [InlineData(0x3030, true)]
    [InlineData(0x1FFFD, true)]  // unassigned, but emoji-data.txt lists the range 1FC00..1FFFD
    [InlineData(0x1FAFF, true)]  // unassigned, but emoji-data.txt lists the range 1FAF9..1FAFF
    [InlineData(0x0041, false)]
    [InlineData(0x0023, false)]  // Emoji, but not Extended_Pictographic
    [InlineData(0x1F1E6, false)] // regional indicator
    [InlineData(0x1F3FB, false)] // emoji modifier
    [InlineData(0x1F000, false)]
    [InlineData(0x2140, false)]
    [InlineData(0x0378, false)]
    public void Extended_pictographic_of_fixed_points(int codePoint, bool expected) =>
        Assert.Equal(expected, UnicodeProperties.IsExtendedPictographic(codePoint));

    // ---- Indic_Conjunct_Break -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x0915, "Consonant")]
    [InlineData(0x094D, "Linker")]
    [InlineData(0x0300, "Extend")]
    [InlineData(0x200D, "Extend")]
    [InlineData(0x0041, "None")]
    [InlineData(0x0020, "None")]
    public void Indic_conjunct_break_of_fixed_points(int codePoint, string expected) =>
        Assert.Equal(Member<IndicConjunctBreak>(expected), UnicodeProperties.GetIndicConjunctBreak(codePoint));

    // ---- Range checks ---------------------------------------------------------------------------------------------

    public static TheoryData<string> QueryNames => new()
    {
        nameof(UnicodeProperties.GetBidiClass),
        nameof(UnicodeProperties.GetBracketType),
        nameof(UnicodeProperties.GetMirror),
        nameof(UnicodeProperties.GetLineBreakClass),
        nameof(UnicodeProperties.GetScript),
        nameof(UnicodeProperties.GetScriptExtensions),
        nameof(UnicodeProperties.GetGeneralCategory),
        nameof(UnicodeProperties.GetEastAsianWidth),
        nameof(UnicodeProperties.IsExtendedPictographic),
        nameof(UnicodeProperties.GetIndicConjunctBreak),
    };

    private static void Query(string name, int codePoint)
    {
        switch (name)
        {
            case nameof(UnicodeProperties.GetBidiClass): _ = UnicodeProperties.GetBidiClass(codePoint); break;
            case nameof(UnicodeProperties.GetBracketType): _ = UnicodeProperties.GetBracketType(codePoint, out _); break;
            case nameof(UnicodeProperties.GetMirror): _ = UnicodeProperties.GetMirror(codePoint); break;
            case nameof(UnicodeProperties.GetLineBreakClass): _ = UnicodeProperties.GetLineBreakClass(codePoint); break;
            case nameof(UnicodeProperties.GetScript): _ = UnicodeProperties.GetScript(codePoint); break;
            case nameof(UnicodeProperties.GetScriptExtensions): _ = UnicodeProperties.GetScriptExtensions(codePoint).Length; break;
            case nameof(UnicodeProperties.GetGeneralCategory): _ = UnicodeProperties.GetGeneralCategory(codePoint); break;
            case nameof(UnicodeProperties.GetEastAsianWidth): _ = UnicodeProperties.GetEastAsianWidth(codePoint); break;
            case nameof(UnicodeProperties.IsExtendedPictographic): _ = UnicodeProperties.IsExtendedPictographic(codePoint); break;
            case nameof(UnicodeProperties.GetIndicConjunctBreak): _ = UnicodeProperties.GetIndicConjunctBreak(codePoint); break;
            default: throw new ArgumentException("Unknown query " + name, nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(QueryNames))]
    public void Every_query_rejects_values_that_are_not_code_points(string query)
    {
        foreach (var bad in new[] { -1, LastCodePoint + 1, int.MinValue, int.MaxValue })
        {
            var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Query(query, bad));
            Assert.Equal("codePoint", exception.ParamName);
        }
    }

    [Theory]
    [MemberData(nameof(QueryNames))]
    public void Every_query_accepts_the_first_and_the_last_code_point_and_the_surrogates(string query)
    {
        foreach (var good in new[] { 0, 0xD7FF, 0xD800, 0xDBFF, 0xDC00, 0xDFFF, 0xE000, LastCodePoint })
        {
            Assert.Null(Record.Exception(() => Query(query, good)));
        }
    }

    // ---- Whole range ----------------------------------------------------------------------------------------------

    // Also run by UnicodeQueriesColdStartTests, from a second copy of this assembly.
    internal static long QueryEverything(int first, int last)
    {
        long checksum = 0;
        for (var cp = first; cp <= last; cp++)
        {
            checksum += (int)UnicodeProperties.GetBidiClass(cp);
            checksum += (int)UnicodeProperties.GetBracketType(cp, out var paired);
            checksum += paired;
            checksum += UnicodeProperties.GetMirror(cp);
            checksum += (int)UnicodeProperties.GetLineBreakClass(cp);
            checksum += (int)UnicodeProperties.GetScript(cp);
            checksum += UnicodeProperties.GetScriptExtensions(cp).Length;
            checksum += (int)UnicodeProperties.GetGeneralCategory(cp);
            checksum += (int)UnicodeProperties.GetEastAsianWidth(cp);
            checksum += UnicodeProperties.IsExtendedPictographic(cp) ? 1 : 0;
            checksum += (int)UnicodeProperties.GetIndicConjunctBreak(cp);
        }

        return checksum;
    }

    // All of 0..0x10FFFF is queried, with no exception. The time is no longer limited to 2 s, which a slow shared build
    // machine does not keep to reliably: 10 times the range may take at most 25 times as long (the range up to the tenth part
    // of the code points is queried first), and a run that is not finished after 20 s fails.
    [Fact]
    public void Every_code_point_can_be_queried()
    {
        var result = LinearTime.AssertLinear(
            "querying code points",
            LastCodePoint + 1,
            count => count,
            count => QueryEverything(0, count - 1));

        Assert.NotEqual(0, result.Small);
        Assert.NotEqual(0, result.Large);
    }

    [Fact]
    public void Query_results_are_well_formed_for_every_code_point()
    {
        var malformed = new List<string>();
        for (var cp = 0; cp <= LastCodePoint; cp++)
        {
            var mirror = UnicodeProperties.GetMirror(cp);
            if (mirror < 0 || mirror > LastCodePoint)
            {
                malformed.Add($"U+{cp:X4}: mirror {mirror}");
            }

            // At most 23 scripts share a character in 17.0.0.
            var extensions = UnicodeProperties.GetScriptExtensions(cp).Length;
            if (extensions < 1 || extensions > 32)
            {
                malformed.Add($"U+{cp:X4}: {extensions} script extensions");
            }

            if (!Enum.IsDefined(UnicodeProperties.GetScript(cp)))
            {
                malformed.Add($"U+{cp:X4}: script {UnicodeProperties.GetScript(cp)}");
            }
        }

        Assert.Empty(malformed.Take(10));
    }

    // 284 characters have a single-script extension set that differs from their script (the combining Greek
    // perispomeni is Inherited but belongs to Greek): such a set is returned as it is, not replaced by the script.
    [Theory]
    [InlineData(0x0342, "Inherited", "Greek")]
    [InlineData(0x0345, "Inherited", "Greek")]
    [InlineData(0x0363, "Inherited", "Latin")]
    public void A_single_script_extension_that_differs_from_the_script_is_returned_as_given(int codePoint, string script, string extension)
    {
        Assert.Equal(Member<UnicodeScript>(script), UnicodeProperties.GetScript(codePoint));
        OrdinalAssert.Equal(new[] { extension }, ExtensionNames(codePoint));
    }

    // The queries as they run once the process has warmed up. That they allocate nothing in code that the JIT has not
    // optimized yet either is locked by UnicodeQueriesColdStartTests and Every_table_is_a_span_of_bytes.
    [Fact]
    public void Queries_do_not_allocate()
    {
        // A complete pass first, so that compilation and type initialization are out of the measurement.
        QueryEverything(0, LastCodePoint);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var checksum = QueryEverything(0, LastCodePoint);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.NotEqual(0, checksum);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void The_tables_are_span_properties_over_static_data_and_hold_no_static_fields()
    {
        // A ReadOnlySpan property over a byte array literal points into the assembly's data section: nothing is
        // allocated when the type loads. A static array field would be allocated (and copied) at type initialization.
        var fields = typeof(UnicodeTables)
            .GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => !f.IsLiteral)
            .Select(f => f.Name)
            .ToArray();
        Assert.Empty(fields);
        Assert.Null(typeof(UnicodeTables).TypeInitializer);
    }

    // A ReadOnlySpan<T> property over an array literal is a plain pointer into the data section only for byte; for any
    // other element type the compiler calls RuntimeHelpers.CreateSpan with a field handle. Code that the JIT has not
    // optimized yet (every method for its first calls, every loop for its first iterations) makes a
    // System.RuntimeFieldInfoStub of 64 bytes for that handle at each call on .NET 8, so a query allocated 64 bytes for
    // every table of 16-bit or 32-bit numbers it read, until the JIT replaced its code: Queries_do_not_allocate failed
    // on .NET 8 and not on .NET 10. So every table is a span of bytes; a number of more than one byte is stored in
    // little-endian order and read with BinaryPrimitives.
    [Fact]
    public void Every_table_is_a_span_of_bytes()
    {
        var tables = typeof(UnicodeTables).GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotEmpty(tables);

        var others = tables
            .Where(table => table.PropertyType != typeof(ReadOnlySpan<byte>))
            .Select(table => $"{table.Name} is a {table.PropertyType}")
            .ToArray();
        Assert.Empty(others);
    }

    // ---- HarfBuzz scripts (ISO 15924 codes) --------------------------------------------------------------------------

    // The ISO 15924 code as HarfBuzz's hb_script_t holds it: four ASCII letters, first one upper case, big-endian.
    [Theory]
    [InlineData("Latin", 0x4C61746Eu)]      // Latn
    [InlineData("Arabic", 0x41726162u)]     // Arab
    [InlineData("Hebrew", 0x48656272u)]     // Hebr
    [InlineData("Han", 0x48616E69u)]        // Hani
    [InlineData("Devanagari", 0x44657661u)] // Deva
    [InlineData("Common", 0x5A797979u)]     // Zyyy
    [InlineData("Inherited", 0x5A696E68u)]  // Zinh
    [InlineData("Unknown", 0x5A7A7A7Au)]    // Zzzz
    public void HarfBuzz_scripts_for_common_scripts(string script, uint expected) =>
        Assert.Equal(expected, UnicodeProperties.ToHarfBuzzScript(Member<UnicodeScript>(script)));

    [Fact]
    public void HarfBuzz_script_of_every_script_is_a_distinct_iso_15924_code()
    {
        var seen = new HashSet<uint>();
        foreach (var script in Enum.GetValues<UnicodeScript>())
        {
            var tag = UnicodeProperties.ToHarfBuzzScript(script);
            var code = new string(new[] { (char)(tag >> 24), (char)((tag >> 16) & 0xFF), (char)((tag >> 8) & 0xFF), (char)(tag & 0xFF) });

            Assert.True(char.IsAsciiLetterUpper(code[0]), $"{script}: {code}");
            Assert.True(char.IsAsciiLetterLower(code[1]) && char.IsAsciiLetterLower(code[2]) && char.IsAsciiLetterLower(code[3]), $"{script}: {code}");
            Assert.True(seen.Add(tag), $"{script}: the code {code} is used twice");
        }
    }

    // HarfBuzz is the consumer of these values; the script constants of HarfBuzzSharp (the HB_SCRIPT_* values of
    // hb-common.h) are an independent source for them. Its list is older than Unicode 17.0.0 and some names differ
    // (CanadianSyllabics for Canadian_Aboriginal), so every constant must have its code among ours, and the ones
    // that have a script of the same name must agree on the value.
    [Fact]
    public void HarfBuzz_scripts_agree_with_the_script_constants_of_HarfBuzzSharp()
    {
        var ours = Enum.GetValues<UnicodeScript>()
            .ToDictionary(script => script.ToString(), UnicodeProperties.ToHarfBuzzScript, StringComparer.OrdinalIgnoreCase);
        var ourTags = ours.Values.ToHashSet();

        var constants = typeof(HarfBuzzSharp.Script)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(HarfBuzzSharp.Script) && field.Name is not ("Invalid" or "MaxValue" or "MaxValueSigned"))
            .ToArray();
        Assert.True(constants.Length >= 100, $"Only {constants.Length} script constants were found in HarfBuzzSharp.");

        var sameName = 0;
        foreach (var field in constants)
        {
            var expected = (uint)(HarfBuzzSharp.Script)field.GetValue(null)!;
            Assert.True(ourTags.Contains(expected), $"HarfBuzz has the script {field.Name} (0x{expected:X8}), UnicodeScript has no script with that code.");
            if (ours.TryGetValue(field.Name, out var tag))
            {
                Assert.Equal(expected, tag);
                sameName++;
            }
        }

        // Nearly every script has the same name in both lists; a rename in either would show up as a drop here.
        Assert.True(sameName >= 130, $"Only {sameName} scripts have the same name in HarfBuzzSharp and in UnicodeScript.");
    }

    [Fact]
    public void HarfBuzz_script_rejects_a_value_that_is_not_a_script()
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => UnicodeProperties.ToHarfBuzzScript((UnicodeScript)255));
        Assert.Equal("script", exception.ParamName);
    }

    // ---- The layout of the tables ---------------------------------------------------------------------------------

    // The numbers of a table of 16-bit or 32-bit numbers, which the tables keep as little-endian bytes (see
    // Every_table_is_a_span_of_bytes). They are read here with BinaryPrimitives, apart from UnicodeProperties.
    private static ushort[] UInt16s(ReadOnlySpan<byte> table)
    {
        Assert.Equal(0, table.Length % sizeof(ushort));
        var numbers = new ushort[table.Length / sizeof(ushort)];
        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = BinaryPrimitives.ReadUInt16LittleEndian(table.Slice(i * sizeof(ushort)));
        }

        return numbers;
    }

    private static int[] Int32s(ReadOnlySpan<byte> table)
    {
        Assert.Equal(0, table.Length % sizeof(int));
        var numbers = new int[table.Length / sizeof(int)];
        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = BinaryPrimitives.ReadInt32LittleEndian(table.Slice(i * sizeof(int)));
        }

        return numbers;
    }

    // A two-stage table: an index of 0x1100 entries (one for each range of 256 code points) that names a block, and
    // blocks of 256 values that are all different, because equal blocks are stored once. The blocks are numbered from 0
    // in the order in which they are first used, without gaps.
    private static void CheckTwoStageLayout(string name, ReadOnlySpan<byte> indexBytes, ReadOnlySpan<byte> blocks)
    {
        var index = UInt16s(indexBytes);
        Assert.True(index.Length == 0x1100, $"{name}: the index has {index.Length} entries, not 0x1100.");
        Assert.True(blocks.Length > 0 && blocks.Length % 256 == 0, $"{name}: the blocks are {blocks.Length} bytes, not a whole number of blocks of 256.");

        var next = 0;
        foreach (var number in index)
        {
            Assert.True(number <= next, $"{name}: block {number} is used before block {next}.");
            if (number == next)
            {
                next++;
            }
        }

        var count = blocks.Length / 256;
        Assert.True(next == count, $"{name}: {count} blocks are stored, {next} are used.");

        for (var first = 0; first < count; first++)
        {
            for (var second = first + 1; second < count; second++)
            {
                Assert.False(blocks.Slice(first * 256, 256).SequenceEqual(blocks.Slice(second * 256, 256)), $"{name}: blocks {first} and {second} are equal.");
            }
        }
    }

    [Fact]
    public void Every_two_stage_table_has_an_index_of_0x1100_entries_and_distinct_blocks()
    {
        CheckTwoStageLayout("BidiClass", UnicodeTables.BidiClassIndex, UnicodeTables.BidiClassBlocks);
        CheckTwoStageLayout("BracketType", UnicodeTables.BracketTypeIndex, UnicodeTables.BracketTypeBlocks);
        CheckTwoStageLayout("LineBreak", UnicodeTables.LineBreakIndex, UnicodeTables.LineBreakBlocks);
        CheckTwoStageLayout("Script", UnicodeTables.ScriptIndex, UnicodeTables.ScriptBlocks);
        CheckTwoStageLayout("ScriptExtension", UnicodeTables.ScriptExtensionIndex, UnicodeTables.ScriptExtensionBlocks);
        CheckTwoStageLayout("GeneralCategory", UnicodeTables.GeneralCategoryIndex, UnicodeTables.GeneralCategoryBlocks);
        CheckTwoStageLayout("EastAsianWidth", UnicodeTables.EastAsianWidthIndex, UnicodeTables.EastAsianWidthBlocks);
        CheckTwoStageLayout("ExtendedPictographic", UnicodeTables.ExtendedPictographicIndex, UnicodeTables.ExtendedPictographicBlocks);
        CheckTwoStageLayout("IndicConjunctBreak", UnicodeTables.IndicConjunctBreakIndex, UnicodeTables.IndicConjunctBreakBlocks);
    }

    // The binary search of GetMirror and GetBracketType needs the pairs sorted by code point, each code point once.
    private static void CheckPairs(string name, ReadOnlySpan<byte> table)
    {
        var pairs = Int32s(table);
        Assert.True(pairs.Length > 0 && pairs.Length % 2 == 0, $"{name}: {pairs.Length} numbers do not make pairs.");
        for (var i = 2; i < pairs.Length; i += 2)
        {
            Assert.True(pairs[i] > pairs[i - 2], $"{name}: U+{pairs[i]:X4} does not come after U+{pairs[i - 2]:X4}.");
        }
    }

    [Fact]
    public void The_pair_tables_are_sorted_by_code_point_without_repeats()
    {
        CheckPairs("BracketPairs", UnicodeTables.BracketPairs);
        CheckPairs("MirrorPairs", UnicodeTables.MirrorPairs);
    }

    // Script_Extensions has its own two-stage table of set numbers (0 for a code point without an entry), and the sets
    // themselves: set n is the part of the values from Starts[n] to Starts[n + 1], and each value is the number of a script.
    [Fact]
    public void Script_extension_sets_and_script_tags_are_consistent_with_the_scripts()
    {
        var scripts = Enum.GetValues<UnicodeScript>().Length;
        var starts = UInt16s(UnicodeTables.ScriptExtensionStarts);
        var values = UnicodeTables.ScriptExtensionValues;

        Assert.Equal(0, starts[0]);
        Assert.Equal(0, starts[1]); // set 0 is empty: it stands for "no entry"
        for (var i = 1; i < starts.Length; i++)
        {
            Assert.True(starts[i] >= starts[i - 1], $"The sets start at {starts[i - 1]} and then at {starts[i]}.");
        }

        Assert.Equal(values.Length, starts[^1]);
        foreach (var value in values)
        {
            Assert.True(value < scripts, $"The set value {value} is not a script.");
        }

        var largestSet = 0;
        foreach (var set in UnicodeTables.ScriptExtensionBlocks)
        {
            largestSet = Math.Max(largestSet, set);
        }

        Assert.Equal(starts.Length - 2, largestSet); // the last set is used, and there is none beyond it

        Assert.Equal(scripts * 4, UnicodeTables.ScriptTags.Length);
        Assert.Equal(scripts, UnicodeTables.ScriptIdentity.Length);
        for (var i = 0; i < scripts; i++)
        {
            Assert.Equal(i, UnicodeTables.ScriptIdentity[i]);
        }
    }

    // ---- The enums ------------------------------------------------------------------------------------------------

    [Fact]
    public void Bidi_classes_are_the_23_classes_in_the_documented_order() =>
        OrdinalAssert.Equal(
            new[] { "L", "R", "AL", "EN", "ES", "ET", "AN", "CS", "NSM", "BN", "B", "S", "WS", "ON", "LRE", "LRO", "RLE", "RLO", "PDF", "LRI", "RLI", "FSI", "PDI" },
            Enum.GetNames<BidiClass>());

    [Fact]
    public void Line_break_classes_are_all_the_49_values_of_the_data_file() =>
        OrdinalAssert.Equal(
            new[]
            {
                "AI", "AK", "AL", "AP", "AS", "B2", "BA", "BB", "BK", "CB", "CJ", "CL", "CM", "CP", "CR", "EB", "EM", "EX", "GL",
                "H2", "H3", "HH", "HL", "HY", "ID", "IN", "IS", "JL", "JT", "JV", "LF", "NL", "NS", "NU", "OP", "PO", "PR", "QU",
                "RI", "SA", "SG", "SP", "SY", "VF", "VI", "WJ", "XX", "ZW", "ZWJ",
            },
            Enum.GetNames<LineBreakClass>().Order(StringComparer.Ordinal));

    [Fact]
    public void Scripts_are_the_174_values_of_Scripts_txt_and_Unknown()
    {
        var names = Enum.GetNames<UnicodeScript>();
        Assert.Equal(175, names.Length);
        Assert.Contains("Common", names);
        Assert.Contains("Inherited", names);
        Assert.Contains("Unknown", names);
        Assert.DoesNotContain("KatakanaOrHiragana", names); // Hrkt never occurs in Scripts.txt
        Assert.DoesNotContain(names, name => name.Contains('_'));
        Assert.Equal(UnicodeScript.Unknown, default(UnicodeScript));
    }

    [Fact]
    public void Small_enums_have_the_documented_members()
    {
        OrdinalAssert.Equal(new[] { "None", "Open", "Close" }, Enum.GetNames<BracketType>());
        OrdinalAssert.Equal(new[] { "N", "A", "H", "W", "F", "Na" }, Enum.GetNames<EastAsianWidth>());
        OrdinalAssert.Equal(new[] { "None", "Linker", "Consonant", "Extend" }, Enum.GetNames<IndicConjunctBreak>());
    }

    [Fact]
    public void Every_property_enum_is_backed_by_a_byte()
    {
        foreach (var type in new[]
        {
            typeof(BidiClass), typeof(LineBreakClass), typeof(UnicodeScript),
            typeof(BracketType), typeof(EastAsianWidth), typeof(IndicConjunctBreak),
        })
        {
            Assert.Equal(typeof(byte), Enum.GetUnderlyingType(type));
        }
    }
}
