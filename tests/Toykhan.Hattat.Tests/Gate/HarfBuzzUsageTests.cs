using System.Reflection;
using System.Reflection.Emit;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>Rules about how HarfBuzzSharp may be used, checked in the code of the library and in the code of the tests.</summary>
public class HarfBuzzUsageTests
{
    // HarfBuzzSharp's Blob.FromStream copies the stream into an array and gives HarfBuzz the address of that array inside a "fixed"
    // block that ends when the method returns. HarfBuzz reads a blob when it needs it, which is later, and by then nothing keeps
    // the array in place or alive: a collection of the garbage collector leaves HarfBuzz reading freed memory, and the process
    // ends with a segmentation fault. A blob is made from a pinned array that is released with the blob (as FontFace.Load does)
    // or with MemoryMode.Duplicate, which makes HarfBuzz copy the bytes at once.
    [Fact]
    public void No_code_makes_a_blob_with_Blob_FromStream()
    {
        var callers = new[] { typeof(FontFace).Assembly, typeof(HarfBuzzUsageTests).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .OfType<MethodBase>()
            .Where(CallsBlobFromStream)
            .Select(method => $"{method.DeclaringType!.FullName}.{method.Name}")
            .ToList();

        // The one that is there to be found: if the search finds nothing, it is the search that is broken.
        Assert.Contains($"{typeof(HarfBuzzUsageTests).FullName}.{nameof(CallsBlobFromStreamForTheSearchToFind)}", callers);

        var others = callers.Where(caller => !caller.EndsWith(nameof(CallsBlobFromStreamForTheSearchToFind), StringComparison.Ordinal)).ToList();
        Assert.True(others.Count == 0, $"HarfBuzzSharp's Blob.FromStream is called by: {string.Join(", ", others)}.");
    }

    // Never called: the search has to find this call.
    private static HarfBuzzSharp.Blob CallsBlobFromStreamForTheSearchToFind() => HarfBuzzSharp.Blob.FromStream(Stream.Null);

    // Whether the body of the method has a call to Blob.FromStream. The tokens of the calls are read from the IL; a byte that looks
    // like a call and does not resolve to a method is skipped.
    private static bool CallsBlobFromStream(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return false;
        }

        for (var i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != OpCodes.Call.Value && il[i] != OpCodes.Callvirt.Value)
            {
                continue;
            }

            try
            {
                var callee = method.Module.ResolveMethod(
                    BitConverter.ToInt32(il, i + 1),
                    method.DeclaringType?.GetGenericArguments(),
                    method.IsGenericMethod ? method.GetGenericArguments() : null);
                if (callee?.DeclaringType == typeof(HarfBuzzSharp.Blob) && callee.Name == nameof(HarfBuzzSharp.Blob.FromStream))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or BadImageFormatException)
            {
            }
        }

        return false;
    }
}
