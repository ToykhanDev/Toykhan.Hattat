using System.Reflection;
using System.Reflection.Emit;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Reads the calls of the code of a type from its IL: what a method calls, as a rule about the structure of the code can be checked from it.</summary>
internal static class IlCalls
{
    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode))
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(opCode => opCode.Value);

    /// <summary>
    /// The methods that the type and the types nested in it call (the state machine of an async method is such a type), as
    /// "Namespace.Type.Method".
    /// </summary>
    public static IReadOnlySet<string> CalledBy(Type type)
    {
        var calls = new HashSet<string>(StringComparer.Ordinal);
        foreach (var each in WithNested(type))
        {
            foreach (var method in MethodsOf(each))
            {
                foreach (var callee in CallsOf(method))
                {
                    if (callee.DeclaringType is { } declaring)
                    {
                        calls.Add($"{declaring.FullName}.{callee.Name}");
                    }
                }
            }
        }

        return calls;
    }

    /// <summary>
    /// The methods and constructors that a method calls (the instructions call, callvirt and newobj), as the compiler resolved them: the call of
    /// a generic method names the method with its type arguments. The instructions are read one after the other, each with the size of its
    /// operand, so that a byte of an operand is never taken for an instruction. A token that names no method is skipped.
    /// </summary>
    public static IEnumerable<MethodBase> CallsOf(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        var position = 0;
        while (position < il.Length)
        {
            var first = il[position++];
            var opCode = first == 0xFE ? OpCodesByValue[(short)(0xFE00 | il[position++])] : OpCodesByValue[first];
            var operand = position;
            position += opCode.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, operand)),
                _ => 4,
            };
            if (opCode != OpCodes.Call && opCode != OpCodes.Callvirt && opCode != OpCodes.Newobj)
            {
                continue;
            }

            MethodBase? callee = null;
            try
            {
                callee = method.Module.ResolveMethod(
                    BitConverter.ToInt32(il, operand),
                    method.DeclaringType?.GetGenericArguments(),
                    method.IsGenericMethod ? method.GetGenericArguments() : null);
            }
            catch (Exception ex) when (ex is ArgumentException or BadImageFormatException)
            {
            }

            if (callee is not null)
            {
                yield return callee;
            }
        }
    }

    /// <summary>The methods and constructors that the type declares itself, of every visibility.</summary>
    public static IEnumerable<MethodBase> MethodsOf(Type type) =>
        type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OfType<MethodBase>();

    private static IEnumerable<Type> WithNested(Type type)
    {
        yield return type;
        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested))
        {
            yield return nested;
        }
    }
}
