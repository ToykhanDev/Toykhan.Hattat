using System.Reflection;
using System.Reflection.Emit;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>Reads the calls of the code of a type from its IL: what a method calls, as a rule about the structure of the code can be checked from it.</summary>
internal static class IlCalls
{
    /// <summary>
    /// The methods that the type and the types nested in it call (the state machine of an async method is such a type), as
    /// "Namespace.Type.Method". A byte of the IL that looks like a call and does not name a method is skipped.
    /// </summary>
    public static IReadOnlySet<string> CalledBy(Type type)
    {
        var calls = new HashSet<string>(StringComparer.Ordinal);
        foreach (var each in WithNested(type))
        {
            foreach (var method in each.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OfType<MethodBase>())
            {
                AddCalls(method, calls);
            }
        }

        return calls;
    }

    private static IEnumerable<Type> WithNested(Type type)
    {
        yield return type;
        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested))
        {
            yield return nested;
        }
    }

    private static void AddCalls(MethodBase method, HashSet<string> calls)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return;
        }

        for (var i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != OpCodes.Call.Value && il[i] != OpCodes.Callvirt.Value && il[i] != OpCodes.Newobj.Value)
            {
                continue;
            }

            try
            {
                var callee = method.Module.ResolveMethod(
                    BitConverter.ToInt32(il, i + 1),
                    method.DeclaringType?.GetGenericArguments(),
                    method.IsGenericMethod ? method.GetGenericArguments() : null);
                if (callee?.DeclaringType is { } declaring)
                {
                    calls.Add($"{declaring.FullName}.{callee.Name}");
                }
            }
            catch (Exception ex) when (ex is ArgumentException or BadImageFormatException)
            {
            }
        }
    }
}
