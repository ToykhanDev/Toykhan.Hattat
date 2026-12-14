using System.Collections;
using System.Reflection;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Counts the native objects of Skia that are alive, by what they are, so that a test can show that work leaves none behind on
/// any path. SkiaSharp keeps a table of its objects that have not been disposed (the table is what hands out the same wrapper twice for one
/// handle); an object that is disposed leaves it at once, and one that is not stays in it until the finalizer has run. That is
/// a detail of SkiaSharp that is not public, so the table is read by reflection and a test fails with a clear message if it is not there.
/// The package version is fixed, so this is not an uncertain thing.
/// </summary>
/// <remarks>
/// The count is of the whole process. The tests that use it are in the collection <see cref="CollectionName"/>, which runs apart from
/// all other tests, and they take their snapshots in <see cref="Measure"/>, where no collection of the garbage collector can
/// finalize an object that was left behind before it is counted.
/// </remarks>
internal static class NativeObjects
{
    public const string CollectionName = "Native objects";

    private static readonly IDictionary Table = FindTable();

    /// <summary>How many objects of each type are alive.</summary>
    public static IReadOnlyDictionary<string, int> Count()
    {
        // The finalizer thread may take an object out of the table (one that an earlier test left behind) while it is read: read again.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (DictionaryEntry entry in Table)
                {
                    var name = ((WeakReference)entry.Value!).Target?.GetType().Name ?? "(collected)";
                    counts[name] = counts.GetValueOrDefault(name) + 1;
                }

                return counts;
            }
            catch (InvalidOperationException) when (attempt < 20)
            {
            }
        }
    }

    /// <summary>
    /// Runs the work, and gives what was alive before it and after it. The work is run once first, to bring up what Skia keeps for
    /// good (the font manager, the default typeface); then the objects are counted, the work is run, and they are counted again,
    /// with no collection of garbage in between (a collection would finalize an object that the work left behind, and hide it).
    /// </summary>
    public static (IReadOnlyDictionary<string, int> Before, IReadOnlyDictionary<string, int> After) Measure(Action work)
    {
        work();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var before = Count();
        var noCollections = TryStopCollections();
        try
        {
            work();
            return (before, Count());
        }
        finally
        {
            if (noCollections && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }
    }

    // A region in which the garbage collector does not run, as large as the work needs (a few megabytes). Where the runtime does not give one (a very small heap limit) the
    // work is measured without it, which can only hide a leak, never make one up.
    private static bool TryStopCollections()
    {
        try
        {
            return GC.TryStartNoGCRegion(64 * 1024 * 1024);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>The types of which there are more alive after than before, with how many more.</summary>
    public static IReadOnlyDictionary<string, int> Left((IReadOnlyDictionary<string, int> Before, IReadOnlyDictionary<string, int> After) measurement) =>
        measurement.After
            .Where(pair => pair.Value > measurement.Before.GetValueOrDefault(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value - measurement.Before.GetValueOrDefault(pair.Key));

    private static IDictionary FindTable()
    {
        var type = typeof(SKObject).Assembly.GetType("SkiaSharp.HandleDictionary");
        var field = type?.GetField("instances", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return field?.GetValue(null) as IDictionary
            ?? throw new InvalidOperationException(
                "SkiaSharp keeps no table of its live objects under the name that these tests look for; the version of the package has changed, and NativeObjects has to follow it.");
    }
}

/// <summary>
/// The collection of the test classes that count the native objects of Skia. xUnit runs a collection with parallelization disabled apart from
/// all other tests, so that no other test makes or disposes an object while one of these counts.
/// </summary>
[CollectionDefinition(NativeObjects.CollectionName, DisableParallelization = true)]
public sealed class NativeObjectsCollection;
