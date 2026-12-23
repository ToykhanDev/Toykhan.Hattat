namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// A property whose values are an enum of the library: the enum's members in order, and the value (the number of a
/// member) of every code point from 0 to 0x10FFFF.
/// </summary>
internal sealed record EnumTable(string TypeName, string Summary, string[] Members, int[] Values);

/// <summary>Everything the generator writes into the library, as read from the Unicode data files.</summary>
internal sealed class UnicodeData
{
    public required EnumTable BidiClass { get; init; }

    public required EnumTable BracketType { get; init; }

    public required EnumTable LineBreak { get; init; }

    /// <summary>Members are the names of the enum, starting with Unknown, Common and Inherited.</summary>
    public required EnumTable Script { get; init; }

    public required EnumTable EastAsianWidth { get; init; }

    public required EnumTable IndicConjunctBreak { get; init; }

    /// <summary>The ISO 15924 code of each member of <see cref="Script"/>, in the order of its members.</summary>
    public required string[] ScriptCodes { get; init; }

    /// <summary>The value of System.Globalization.UnicodeCategory for each code point.</summary>
    public required int[] GeneralCategory { get; init; }

    /// <summary>1 for a code point with the Extended_Pictographic property, else 0.</summary>
    public required int[] ExtendedPictographic { get; init; }

    /// <summary>Opening and closing brackets as (code point, paired bracket), sorted by code point.</summary>
    public required (int CodePoint, int Paired)[] BracketPairs { get; init; }

    /// <summary>Characters with a mirror image character as (code point, mirror), sorted by code point.</summary>
    public required (int CodePoint, int Mirror)[] MirrorPairs { get; init; }

    /// <summary>For each code point the number of its script extensions set (1 and up), or 0 if the file has none.</summary>
    public required int[] ScriptExtensionSet { get; init; }

    /// <summary>The script extensions sets in the order of their numbers (set n is element n - 1), as script numbers.</summary>
    public required IReadOnlyList<int[]> ScriptExtensionSets { get; init; }
}
