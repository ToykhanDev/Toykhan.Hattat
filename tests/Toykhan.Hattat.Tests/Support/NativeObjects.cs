using System.Collections;
using System.Reflection;
using System.Runtime;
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

    /// <summary>The memory of the region in which the collector does not run while the work is measured: more than any path of the library takes (a few megabytes).</summary>
    public const long RegionBytes = 64 * 1024 * 1024;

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
    /// The measurement fails if the collector could not be held back for the whole of the work (see <see cref="RegionBytes"/>): a count
    /// that a collection may have changed would be a green that proves nothing.
    /// </summary>
    public static (IReadOnlyDictionary<string, int> Before, IReadOnlyDictionary<string, int> After) Measure(Action work)
    {
        work();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var before = Count();
        IReadOnlyDictionary<string, int>? after = null;
        Uninterrupted(() =>
        {
            work();
            after = Count();
        });
        return (before, after!);
    }

    /// <summary>
    /// How many objects the work left for the finalizer: those that had one and were neither disposed nor alive after it. It is for the native
    /// objects that are not in the table of <see cref="Count"/> (paints, paths, path builders). The number has a part that does not come from
    /// the work itself, so it is compared between two pieces of work: one that does a thing once and one that does it many times. The work is run,
    /// measured and protected from a collection as in <see cref="Measure"/>.
    /// </summary>
    public static long LeftForTheFinalizer(Action work)
    {
        work();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Uninterrupted(work);
        GC.Collect();
        return GC.GetGCMemoryInfo(GCKind.FullBlocking).FinalizationPendingCount;
    }

    // Runs the action with no collection of garbage in it, and fails if that could not be kept up to its end.
    private static void Uninterrupted(Action action)
    {
        StopCollections();
        var collections = GC.CollectionCount(0); // after the start: the start itself may collect, to make room
        try
        {
            action();

            // A region ends by itself when the work takes more memory than the region has; the collection that comes then finalizes the objects that
            // the work left behind, and the count would be of what the finalizer left. The work may also have ended the region.
            Assert.True(
                GCSettings.LatencyMode == GCLatencyMode.NoGCRegion,
                $"The region in which the garbage collector does not run ended before the work did (the work took more than {RegionBytes / (1024 * 1024)} MB, or ended the region): a collection may have finalized the objects that it left behind, so the count means nothing.");
            Assert.True(
                GC.CollectionCount(0) == collections,
                "The garbage collector ran while the work did: a collection may have finalized the objects that the work left behind, so the count means nothing.");
        }
        finally
        {
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }
    }

    // Starts a region in which the garbage collector does not run. Where the runtime does not give one (a heap limit that is too small) the measurement
    // fails: the work would be measured without protection, and what that can hide is a leak.
    private static void StopCollections()
    {
        var started = false;
        try
        {
            started = GC.TryStartNoGCRegion(RegionBytes);
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        Assert.True(started, $"The runtime did not give a region of {RegionBytes / (1024 * 1024)} MB in which the garbage collector does not run, so the native objects cannot be counted without a collection changing the count.");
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
