using System.Reflection;
using System.Runtime;
using System.Runtime.Loader;
using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Unicode;

/// <summary>
/// The queries of <see cref="UnicodeProperties"/> allocate nothing in the code that the JIT produces first, which is
/// not optimized, and not only after it has replaced that code. A runtime compiles a method without optimization
/// first, and replaces the code only after 30 calls and some 100 ms; a test that runs in a process where other tests
/// have called the queries thousands of times measures optimized code. Here the library and the test assembly are
/// loaded once more into a context of their own, so that nothing in that copy has been compiled yet.
/// </summary>
public class UnicodeQueriesColdStartTests
{
    // Gives the second copy of the test assembly a second copy of the library to call; everything else, the runtime
    // and xunit included, is the one that the test process has.
    private sealed class FreshCopyContext() : AssemblyLoadContext("fresh copy of Toykhan.Hattat", isCollectible: false)
    {
        protected override Assembly? Load(AssemblyName assemblyName) =>
            assemblyName.Name == typeof(UnicodeProperties).Assembly.GetName().Name
                ? LoadFromAssemblyPath(typeof(UnicodeProperties).Assembly.Location)
                : null;
    }

    [Fact]
    public void Queries_do_not_allocate_while_they_are_still_unoptimized_code()
    {
        var context = new FreshCopyContext();
        var tests = context.LoadFromAssemblyPath(typeof(UnicodePropertiesTests).Assembly.Location);
        var queryEverything = tests
            .GetType(typeof(UnicodePropertiesTests).FullName!, throwOnError: true)!
            .GetMethod(nameof(UnicodePropertiesTests.QueryEverything), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        var query = (Func<int, int, long>)queryEverything.CreateDelegate(typeof(Func<int, int, long>));

        // Between them these take every path of the queries: a letter, a Hebrew letter, a bracket that has a pair and
        // a mirror, a character with a set of script extensions, one with an ideographic comma, an emoji.
        int[] codePoints = [0x0041, 0x05D0, 0x0028, 0x0342, 0x3001, 0x1F600];

        // The first calls compile the queries and everything they call; that, and whatever is allocated once, is
        // outside the measurement. 6 calls here and 18 below are fewer than the 30 after which a runtime looks for
        // optimized code to replace what it has.
        var compiledBefore = JitInfo.GetCompiledMethodCount(currentThread: true);
        foreach (var codePoint in codePoints)
        {
            query(codePoint, codePoint);
        }

        var compiled = JitInfo.GetCompiledMethodCount(currentThread: true) - compiledBefore;

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 3; round++)
        {
            foreach (var codePoint in codePoints)
            {
                query(codePoint, codePoint);
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);

        // The test shows something only if it ran a copy of the library of its own, and code that was compiled while it ran.
        var library = Assert.Single(context.Assemblies, assembly => assembly.GetName().Name == typeof(UnicodeProperties).Assembly.GetName().Name);
        Assert.NotSame(typeof(UnicodeProperties).Assembly, library);
        Assert.True(compiled > 0, "The first queries compiled no method: the library was not cold.");
    }
}
