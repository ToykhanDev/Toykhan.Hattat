using System.Reflection;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Locks the rule of <see cref="OrdinalAssert"/>: a test compares collections of strings with <see cref="OrdinalAssert.Equal"/>, and strings (or spans, or blocks of memory, of
/// characters) with <c>Assert.Contains</c>, <c>Assert.DoesNotContain</c>, <c>Assert.StartsWith</c> and <c>Assert.EndsWith</c> only with <see cref="StringComparison.Ordinal"/>.
/// The calls are read from the IL of the tests (<see cref="IlCalls"/>), so that the overload that the compiler chose is known, not guessed from the source.
/// </summary>
public class AssertOverloadsTests
{
    private const string Remedy =
        "Which overload of Assert.Equal a call gets depends on the static types of its arguments, and some compare strings by the current culture, which " +
        "takes strings that differ only in a character that the culture ignores (U+0000, a control character, the zero width space, the soft hyphen, a mark " +
        "of direction, the combining accent of a decomposed letter) for equal; so do Assert.Contains, Assert.StartsWith and Assert.EndsWith on two strings, on two " +
        "spans of characters and on two blocks of memory of characters, and Assert.DoesNotContain takes a text for one that does not have the string when a " +
        "combining accent follows it. Compare collections of strings with OrdinalAssert.Equal, and write StringComparison.Ordinal as the last argument of those four.";

    [Fact]
    public void Text_is_compared_by_code_unit_in_every_test()
    {
        var types = typeof(AssertOverloadsTests).Assembly.GetTypes().Where(type => !IsPartOf(type, typeof(Named)));

        var calls = CallsNamedByTheRule(types);

        Assert.True(calls.Count == 0, $"{calls.Count} call(s) of Assert leave the comparison of strings to xUnit. {Remedy}{Environment.NewLine}{string.Join(Environment.NewLine, calls)}");
    }

    [Fact]
    public void The_scan_finds_the_calls_that_the_rule_names_and_leaves_the_others()
    {
        var named = CallsNamedByTheRule([typeof(Named)]);
        var notNamed = CallsNamedByTheRule([typeof(NotNamed)]);

        OrdinalAssert.Equal(
            [
                "Named.Contains calls Xunit.Assert.Contains(System.String, System.String)",
                "Named.ContainsOfArraySpans calls Xunit.Assert.Contains(System.Span<System.Char>, System.Span<System.Char>)",
                "Named.ContainsOfSpans calls Xunit.Assert.Contains(System.ReadOnlySpan<System.Char>, System.ReadOnlySpan<System.Char>)",
                "Named.DoesNotContain calls Xunit.Assert.DoesNotContain(System.String, System.String)",
                "Named.DoesNotContainOfMemory calls Xunit.Assert.DoesNotContain(System.ReadOnlyMemory<System.Char>, System.ReadOnlyMemory<System.Char>)",
                "Named.EndsWith calls Xunit.Assert.EndsWith(System.String, System.String)",
                "Named.EndsWithOfMemory calls Xunit.Assert.EndsWith(System.ReadOnlyMemory<System.Char>, System.ReadOnlyMemory<System.Char>)",
                "Named.EqualOfArrays calls Xunit.Assert.Equal<System.String[]>(System.String[], System.String[])",
                "Named.EqualOfLists calls Xunit.Assert.Equal<System.Collections.Generic.IReadOnlyList<System.String>>(System.Collections.Generic.IReadOnlyList<System.String>, System.Collections.Generic.IReadOnlyList<System.String>)",
                "Named.EqualOfObjects calls Xunit.Assert.Equal<System.Object>(System.Object, System.Object)",
                "Named.EqualOfTuples calls Xunit.Assert.Equal<System.Collections.Generic.IReadOnlyList<System.ValueTuple<System.String, System.Int32>>>(System.Collections.Generic.IReadOnlyList<System.ValueTuple<System.String, System.Int32>>, System.Collections.Generic.IReadOnlyList<System.ValueTuple<System.String, System.Int32>>)",
                "Named.EqualWithAnArray calls Xunit.Assert.Equal<System.String>(System.ReadOnlySpan<System.String>, System.String[])",
                "Named.EqualWithAnEnumerable calls Xunit.Assert.Equal<System.String>(System.Collections.Generic.IEnumerable<System.String>, System.Collections.Generic.IEnumerable<System.String>)",
                "Named.StartsWith calls Xunit.Assert.StartsWith(System.String, System.String)",
                "Named.StartsWithOfSpans calls Xunit.Assert.StartsWith(System.ReadOnlySpan<System.Char>, System.ReadOnlySpan<System.Char>)",
            ],
            named.Select(call => call.Replace("Toykhan.Hattat.Tests.Support.AssertOverloadsTests+", string.Empty, StringComparison.Ordinal)).ToList());
        Assert.Empty(notNamed);
    }

    // The overloads of xUnit 2.9.3, found by their parameters, against the rule.
    [Fact]
    public void The_rule_names_the_overloads_that_take_strings_in_a_collection_and_those_that_take_two_texts_without_a_comparison()
    {
        var named = new[]
        {
            Find("Equal", [typeof(string)], typeof(IEnumerable<string>), typeof(IEnumerable<string>)),
            Find("Equal", [typeof(IReadOnlyList<string>)], typeof(IReadOnlyList<string>), typeof(IReadOnlyList<string>)),
            Find("Equal", [typeof(List<string>)], typeof(List<string>), typeof(List<string>)),
            Find("Equal", [typeof(IEnumerable<string>)], typeof(IEnumerable<string>), typeof(IEnumerable<string>)),
            Find("Equal", [typeof(IOrderedEnumerable<string>)], typeof(IOrderedEnumerable<string>), typeof(IOrderedEnumerable<string>)),
            Find("Equal", [typeof(string)], typeof(ReadOnlySpan<string>), typeof(string[])),
            Find("Equal", [typeof(string[])], typeof(string[]), typeof(string[])),
            Find("Equal", [typeof(string[][])], typeof(string[][]), typeof(string[][])),
            Find("Equal", [typeof(object)], typeof(object), typeof(object)),
            Find("Equal", [typeof(object)], typeof(IEnumerable<object>), typeof(IEnumerable<object>)),
            Find("Equal", [typeof((string, int))], typeof(IEnumerable<(string, int)>), typeof(IEnumerable<(string, int)>)),
            Find("Equal", [typeof(Dictionary<string, string>)], typeof(Dictionary<string, string>), typeof(Dictionary<string, string>)),
            Find("Contains", [], typeof(string), typeof(string)),
            Find("DoesNotContain", [], typeof(string), typeof(string)),
            Find("StartsWith", [], typeof(string), typeof(string)),
            Find("EndsWith", [], typeof(string), typeof(string)),
        }.Concat(TextOverloads(withComparison: false)).ToArray();
        var notNamed = new[]
        {
            Find("Equal", [], typeof(string), typeof(string)),
            Find("Equal", [typeof(string)], typeof(string), typeof(string), typeof(IEqualityComparer<string>)),
            Find("Equal", [typeof(string)], typeof(IEnumerable<string>), typeof(IEnumerable<string>), typeof(IEqualityComparer<string>)),
            Find("Equal", [typeof(int)], typeof(IEnumerable<int>), typeof(IEnumerable<int>)),
            Find("Equal", [typeof(int)], typeof(int[]), typeof(int[])),
            Find("Equal", [typeof(IReadOnlyList<int>)], typeof(IReadOnlyList<int>), typeof(IReadOnlyList<int>)),
            Find("Equal", [typeof((int, int))], typeof(IEnumerable<(int, int)>), typeof(IEnumerable<(int, int)>)),
            Find("Equal", [typeof(KeyValuePair<int, int>)], typeof(KeyValuePair<int, int>), typeof(KeyValuePair<int, int>)),
            Find("Contains", [], typeof(string), typeof(string), typeof(StringComparison)),
            Find("StartsWith", [], typeof(string), typeof(string), typeof(StringComparison)),
            Find("EndsWith", [], typeof(string), typeof(string), typeof(StringComparison)),
            Find("DoesNotContain", [], typeof(string), typeof(string), typeof(StringComparison)),
            Find("Contains", [typeof(string)], typeof(string), typeof(IEnumerable<string>)),
            Find("DoesNotContain", [typeof(string)], typeof(string), typeof(IEnumerable<string>)),

            // The overloads with a type argument compare element by element, and a character is the same character in every culture: char is no text for them.
            Find("Contains", [typeof(char)], typeof(ReadOnlySpan<char>), typeof(ReadOnlySpan<char>)),
            Find("DoesNotContain", [typeof(char)], typeof(Span<char>), typeof(Span<char>)),
            Find("Contains", [typeof(char)], typeof(ReadOnlyMemory<char>), typeof(ReadOnlyMemory<char>)),
            Find("DoesNotContain", [typeof(char)], typeof(Memory<char>), typeof(Memory<char>)),
        }.Concat(TextOverloads(withComparison: true)).ToArray();

        // The overloads that take spans and memory are found by their parameters (eight for each of the four names: two spans, or two blocks of memory, of characters, each read-only
        // or not). xUnit 2.9.3 says of the ones without a comparison that they use the current culture, and of the others that they use the given comparison.
        // A version of xUnit that has another overload without a comparison (and without a type argument) for one of the four names fails here until the rule names it.
        var withoutAComparison = typeof(Assert).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name is "Contains" or "DoesNotContain" or "StartsWith" or "EndsWith" && !method.IsGenericMethodDefinition && method.GetParameters().Length == 2);
        Assert.All(withoutAComparison, overload => Assert.True(IsNamedByTheRule(overload), $"{Describe(overload)} is not named by the rule"));
        Assert.All(named, overload => Assert.True(IsNamedByTheRule(overload), $"{Describe(overload)} is not named by the rule"));
        Assert.All(notNamed, overload => Assert.False(IsNamedByTheRule(overload), $"{Describe(overload)} is named by the rule"));
    }

    [Fact]
    public void A_run_where_the_culture_compares_by_code_unit_is_named_by_the_canary_and_not_taken_for_a_change_of_xUnit()
    {
        // The comparison by code unit is what the globalization-invariant mode makes of the comparison by the culture.
        var lacks = WhatTheRunLacksForTheCanary(StringComparison.Ordinal);

        Assert.NotNull(lacks);
        Assert.Contains("globalization-invariant mode", lacks, StringComparison.Ordinal);
        Assert.Contains("does not mean that xUnit has changed", lacks, StringComparison.Ordinal);
        Assert.Contains("(yes)", lacks, StringComparison.Ordinal);
    }

    // What the rule is for, run (xUnit 2.9.3 on .NET 10 with ICU: the comparison by the culture ignores U+0001). These calls take two strings that differ in
    // a control character for equal. The overloads of Assert.Equal on a list, an array or an ordered enumerable were found to tell them apart, but that
    // is a matter of the types of the arguments and of xUnit's version, which the tests do not depend on: the rule names them too. If xUnit tells
    // all of these apart one day, this test fails, and OrdinalAssert and the rule can be looked at again.
    [Fact]
    public void Some_overloads_of_Assert_take_a_control_character_for_nothing()
    {
        // The canary can only show what xUnit does with the comparison by the culture where that comparison ignores a control character; where it does not, there is
        // nothing to show, and a message that says that xUnit has changed would be a wrong one.
        var lacks = WhatTheRunLacksForTheCanary(StringComparison.CurrentCulture);
        Assert.True(lacks is null, lacks);

        var takenForEqual = new (string Overload, Exception? Thrown)[]
        {
            ("Equal(IEnumerable<string>, IEnumerable<string>)", Record.Exception(() => Named.EqualWithAnEnumerable(["ab"], new List<string> { "a\u0001b" }.Select(text => text)))),
            ("Equal(ReadOnlySpan<string>, string[])", Record.Exception(() => Named.EqualWithAnArray(["a\u0001b"]))),
            ("Equal(object, object)", Record.Exception(() => Named.EqualOfObjects("ab", "a\u0001b"))),
            ("Contains(string, string)", Record.Exception(() => Named.Contains("xa\u0001bx"))),
            ("StartsWith(string, string)", Record.Exception(() => Named.StartsWith("a\u0001bc"))),
            ("EndsWith(string, string)", Record.Exception(() => Named.EndsWith("ab\u0001c"))),
            ("DoesNotContain(string, string), the text has the string and a combining accent", Record.Exception(() => Named.DoesNotContain("ab\U00000301"))),
            ("Contains(ReadOnlySpan<char>, ReadOnlySpan<char>)", Record.Exception(() => Named.ContainsOfSpans("xa\u0001bx"))),
            ("Contains(Span<char>, Span<char>)", Record.Exception(() => Named.ContainsOfArraySpans("xa\u0001bx".ToCharArray()))),
            ("StartsWith(ReadOnlySpan<char>, ReadOnlySpan<char>)", Record.Exception(() => Named.StartsWithOfSpans("a\u0001bc"))),
            ("EndsWith(ReadOnlyMemory<char>, ReadOnlyMemory<char>)", Record.Exception(() => Named.EndsWithOfMemory("ab\u0001c"))),
            ("DoesNotContain(ReadOnlyMemory<char>, ReadOnlyMemory<char>), the text has the string and a combining accent", Record.Exception(() => Named.DoesNotContainOfMemory("ab\U00000301"))),
        };
        var toldApart = new (string Overload, Exception? Thrown)[]
        {
            ("Equal(string, string)", Record.Exception(() => NotNamed.Equal("ab", "a\u0001b"))),
            ("Equal(IEnumerable<string>, IEnumerable<string>, comparer)", Record.Exception(() => NotNamed.EqualWithTheComparerOfTheTest(["ab"], new List<string> { "a\u0001b" }))),
            ("Contains(string, IEnumerable<string>)", Record.Exception(() => NotNamed.ContainsInACollection(["a\u0001b"]))),
            ("Contains(string, string, Ordinal)", Record.Exception(() => NotNamed.Contains("xa\u0001bx"))),
            ("StartsWith(string, string, Ordinal)", Record.Exception(() => NotNamed.StartsWith("a\u0001bc"))),
            ("EndsWith(string, string, Ordinal)", Record.Exception(() => NotNamed.EndsWith("ab\u0001c"))),
            ("DoesNotContain(string, string, Ordinal), the text has the string and a combining accent", Record.Exception(() => NotNamed.DoesNotContain("ab\U00000301"))),
            ("Contains(ReadOnlySpan<char>, ReadOnlySpan<char>, Ordinal)", Record.Exception(() => NotNamed.ContainsOfSpans("xa\u0001bx"))),
            ("Contains<char>(ReadOnlySpan<char>, ReadOnlySpan<char>), element by element", Record.Exception(() => NotNamed.ContainsOfSpansByElement("xa\u0001bx"))),
            ("StartsWith(ReadOnlySpan<char>, ReadOnlySpan<char>, Ordinal)", Record.Exception(() => NotNamed.StartsWithOfSpans("a\u0001bc"))),
            ("EndsWith(ReadOnlyMemory<char>, ReadOnlyMemory<char>, Ordinal)", Record.Exception(() => NotNamed.EndsWithOfMemory("ab\u0001c"))),
            ("DoesNotContain(ReadOnlyMemory<char>, ReadOnlyMemory<char>, Ordinal), the text has the string and a combining accent", Record.Exception(() => NotNamed.DoesNotContainOfMemory("ab\U00000301"))),
        };

        var nowTellApart = takenForEqual.Where(seen => seen.Thrown is not null).Select(seen => seen.Overload).ToList();
        var nowTakenForEqual = toldApart.Where(seen => seen.Thrown is null).Select(seen => seen.Overload).ToList();

        Assert.True(nowTellApart.Count == 0, $"xUnit now tells apart strings that differ in U+0001 where it took them for equal: {string.Join("; ", nowTellApart)}. OrdinalAssert and the rule can be looked at again.");
        Assert.True(nowTakenForEqual.Count == 0, $"xUnit now takes for equal strings that differ in U+0001 where it told them apart: {string.Join("; ", nowTakenForEqual)}. The rule has to name these as well.");
    }

    // The comparison by the culture is what the canary above needs: that of ICU, which takes a control character for nothing and does not find "ab" in "ab" and a combining accent.
    // In the globalization-invariant mode (DOTNET_SYSTEM_GLOBALIZATION_INVARIANT, or an image such as Alpine's without icu-libs) the culture compares by code unit, like StringComparison.Ordinal.
    // Null if the comparison given is as the canary needs it, and otherwise what it lacks, in words that name the cause.
    private static string? WhatTheRunLacksForTheCanary(StringComparison culture)
    {
        var ignoresAControlCharacter = string.Equals("ab", "a\u0001b", culture);
        var keepsAnAccentWithItsLetter = "ab\u0301".IndexOf("ab", culture) < 0;
        return ignoresAControlCharacter && keepsAnAccentWithItsLetter
            ? null
            : "The comparison by the current culture is not that of ICU in this run: " +
              $"it takes 'ab' and 'a' with U+0001 for different strings ({(ignoresAControlCharacter ? "no" : "yes")}), and " +
              $"it finds 'ab' in 'ab' with a combining accent ({(keepsAnAccentWithItsLetter ? "no" : "yes")}). " +
              "That is how the globalization-invariant mode compares, or a machine without ICU. This test shows what xUnit does where the culture ignores such a character, " +
              "so here it has nothing to show, and that does not mean that xUnit has changed. Run with ICU and without the globalization-invariant mode " +
              "(on Alpine: install icu-libs and icu-data-full, and set DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false), as TurkishCultureTests also says.";
    }

    private static IReadOnlyList<string> CallsNamedByTheRule(IEnumerable<Type> types) =>
        types
            .SelectMany(IlCalls.MethodsOf)
            .SelectMany(method => IlCalls.CallsOf(method).Where(IsNamedByTheRule).Select(callee => $"{Readable(method)} calls {Describe(callee)}"))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    // Whether the method is an overload of Assert that takes two collections that hold strings, or two texts (strings, or spans or blocks of memory of characters), and
    // compares them as xUnit decides. The overloads that are given an equality comparer or a StringComparison are the choice of the test, and the others are named whether or
    // not they were found to compare by the culture (see the test above): the rule does not depend on what xUnit does for a shape of arguments. The overloads that have a type
    // argument (Contains<char> of two spans) compare element by element, which is by code unit, and are not named.
    private static bool IsNamedByTheRule(MethodBase callee)
    {
        if (callee.DeclaringType != typeof(Assert))
        {
            return false;
        }

        var parameters = callee.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
        return callee.Name switch
        {
            "Equal" when parameters.Length == 2 => parameters[0] != typeof(string) && HoldsText(parameters[0]),
            "Contains" or "DoesNotContain" or "StartsWith" or "EndsWith" when parameters.Length == 2 && !callee.IsGenericMethod => parameters.All(IsText),
            _ => false,
        };
    }

    // A text that Assert.Contains and its three kin take: a string, or a span or a block of memory of characters, read-only or not.
    private static bool IsText(Type type) =>
        type == typeof(string) || type == typeof(Span<char>) || type == typeof(ReadOnlySpan<char>) || type == typeof(Memory<char>) || type == typeof(ReadOnlyMemory<char>);

    // The overloads of Contains, DoesNotContain, StartsWith and EndsWith that take two spans or two blocks of memory of characters (without or with a StringComparison), of xUnit 2.9.3.
    private static IEnumerable<MethodInfo> TextOverloads(bool withComparison)
    {
        Type[][] families = [[typeof(Span<char>), typeof(ReadOnlySpan<char>)], [typeof(Memory<char>), typeof(ReadOnlyMemory<char>)]];
        foreach (var name in new[] { "Contains", "DoesNotContain", "StartsWith", "EndsWith" })
        {
            foreach (var family in families)
            {
                foreach (var first in family)
                {
                    foreach (var second in family)
                    {
                        yield return withComparison ? Find(name, [], first, second, typeof(StringComparison)) : Find(name, [], first, second);
                    }
                }
            }
        }
    }

    // Whether strings are reached by going through the type: it is a string, or an object (which may be one), or it holds some, as a collection, an
    // array or a span, as an item of a tuple or a pair, whatever the depth. A type parameter may be any of them.
    private static bool HoldsText(Type type) =>
        type == typeof(string) || type == typeof(object) || type.IsGenericParameter
        || (ElementOf(type) is { } element && HoldsText(element))
        || (IsTupleOrPair(type) && type.GetGenericArguments().Any(HoldsText));

    private static bool IsTupleOrPair(Type type) =>
        type.IsGenericType
        && type.GetGenericTypeDefinition() is var definition
        && (definition == typeof(KeyValuePair<,>) || definition.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal) || definition.FullName.StartsWith("System.Tuple`", StringComparison.Ordinal));

    private static Type? ElementOf(Type type)
    {
        if (type.IsArray)
        {
            return type.GetElementType();
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition && (definition == typeof(ReadOnlySpan<>) || definition == typeof(Span<>)))
        {
            return type.GetGenericArguments()[0];
        }

        return type.GetInterfaces().Append(type)
            .Where(each => each.IsGenericType && each.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(each => each.GetGenericArguments()[0])
            .FirstOrDefault();
    }

    private static bool IsPartOf(Type type, Type outer)
    {
        for (var each = type; each is not null; each = each.DeclaringType)
        {
            if (each == outer)
            {
                return true;
            }
        }

        return false;
    }

    // The one overload of Assert with this name and these parameters, once its type arguments are given. An overload with a constraint that the
    // type arguments do not meet is not a candidate.
    private static MethodInfo Find(string name, Type[] typeArguments, params Type[] parameters)
    {
        var found = new List<MethodInfo>();
        foreach (var method in typeof(Assert).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method => method.Name == name))
        {
            if (method.IsGenericMethodDefinition != (typeArguments.Length > 0) || (typeArguments.Length > 0 && method.GetGenericArguments().Length != typeArguments.Length))
            {
                continue;
            }

            MethodInfo constructed;
            try
            {
                constructed = typeArguments.Length > 0 ? method.MakeGenericMethod(typeArguments) : method;
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (constructed.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters))
            {
                found.Add(constructed);
            }
        }

        return Assert.Single(found);
    }

    private static string Describe(MethodBase method)
    {
        var arguments = method.IsGenericMethod ? $"<{string.Join(", ", method.GetGenericArguments().Select(NameOf))}>" : string.Empty;
        return $"{method.DeclaringType!.FullName}.{method.Name}{arguments}({string.Join(", ", method.GetParameters().Select(parameter => NameOf(parameter.ParameterType)))})";
    }

    private static string NameOf(Type type) =>
        type.IsGenericType
            ? $"{type.FullName![..type.FullName!.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>"
            : type.FullName ?? type.Name;

    // The test that the IL belongs to, as it was written: the compiler moves the body of a lambda into a method of a class of its own and the body of an
    // async method into a state machine, and names both with the name of the method in angle brackets.
    private static string Readable(MethodBase method)
    {
        var owner = method.DeclaringType!;
        while (owner.Name.StartsWith('<') && owner.DeclaringType is not null)
        {
            owner = owner.DeclaringType;
        }

        var name = method.Name;
        if (!name.StartsWith('<') && method.DeclaringType!.Name.StartsWith('<') && !method.DeclaringType.Name.StartsWith("<>", StringComparison.Ordinal))
        {
            name = method.DeclaringType.Name;
        }

        if (name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) > 1)
        {
            name = name[1..name.IndexOf('>', StringComparison.Ordinal)];
        }

        return $"{owner.FullName}.{name}";
    }

    // The calls that the scan has to find. The test above runs some of them, to show what xUnit does with them; nothing else does.
    private static class Named
    {
        public static void EqualOfLists(IReadOnlyList<string> expected, IReadOnlyList<string> actual) => Assert.Equal(expected, actual);

        public static void EqualOfArrays(string[] expected, string[] actual) => Assert.Equal(expected, actual);

        public static void EqualOfTuples(IReadOnlyList<(string, int)> expected, IReadOnlyList<(string, int)> actual) => Assert.Equal(expected, actual);

        public static void EqualWithAnArray(string[] actual) => Assert.Equal(["ab"], actual);

        public static void EqualWithAnEnumerable(IEnumerable<string> expected, IEnumerable<string> actual) => Assert.Equal(expected, actual);

        public static void EqualOfObjects(object expected, object actual) => Assert.Equal(expected, actual);

        public static void Contains(string text) => Assert.Contains("ab", text);

        public static void DoesNotContain(string text) => Assert.DoesNotContain("ab", text);

        public static void StartsWith(string text) => Assert.StartsWith("ab", text);

        public static void EndsWith(string text) => Assert.EndsWith("bc", text);

        public static void ContainsOfSpans(string text) => Assert.Contains("ab".AsSpan(), text.AsSpan());

        public static void ContainsOfArraySpans(char[] text) => Assert.Contains("ab".ToCharArray().AsSpan(), text.AsSpan());

        public static void DoesNotContainOfMemory(string text) => Assert.DoesNotContain("ab".AsMemory(), text.AsMemory());

        public static void StartsWithOfSpans(string text) => Assert.StartsWith("ab".AsSpan(), text.AsSpan());

        public static void EndsWithOfMemory(string text) => Assert.EndsWith("bc".AsMemory(), text.AsMemory());
    }

    // The calls that the scan has to leave: they compare a string with a string, or are given the comparison, or hold no strings.
    private static class NotNamed
    {
        public static void Equal(string expected, string actual) => Assert.Equal(expected, actual);

        public static void EqualOfNumbers(IReadOnlyList<int> expected, IReadOnlyList<int> actual) => Assert.Equal(expected, actual);

        public static void EqualOfNumberPairs(IReadOnlyList<(int, int)> expected, IReadOnlyList<(int, int)> actual) => Assert.Equal(expected, actual);

        public static void EqualWithTheComparerOfTheTest(IEnumerable<string> expected, IEnumerable<string> actual) => Assert.Equal(expected, actual, StringComparer.Ordinal);

        public static void ContainsInACollection(IEnumerable<string> texts) => Assert.Contains("ab", texts);

        public static void Contains(string text) => Assert.Contains("ab", text, StringComparison.Ordinal);

        public static void DoesNotContain(string text) => Assert.DoesNotContain("ab", text, StringComparison.Ordinal);

        public static void StartsWith(string text) => Assert.StartsWith("ab", text, StringComparison.Ordinal);

        public static void EndsWith(string text) => Assert.EndsWith("bc", text, StringComparison.Ordinal);

        public static void ContainsOfSpans(string text) => Assert.Contains("ab".AsSpan(), text.AsSpan(), StringComparison.Ordinal);

        public static void ContainsOfSpansByElement(string text) => Assert.Contains<char>("ab".AsSpan(), text.AsSpan());

        public static void DoesNotContainOfMemory(string text) => Assert.DoesNotContain("ab".AsMemory(), text.AsMemory(), StringComparison.Ordinal);

        public static void StartsWithOfSpans(string text) => Assert.StartsWith("ab".AsSpan(), text.AsSpan(), StringComparison.Ordinal);

        public static void EndsWithOfMemory(string text) => Assert.EndsWith("bc".AsMemory(), text.AsMemory(), StringComparison.Ordinal);
    }
}
