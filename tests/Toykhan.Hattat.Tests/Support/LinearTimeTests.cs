using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// Shows that <see cref="LinearTime"/> tells linear work from quadratic work and from work that does not end, so that the
/// tests built on it can fail.
/// </summary>
public class LinearTimeTests
{
    // Work that touches every item once.
    private static long Linear(int[] items)
    {
        long sum = 0;
        foreach (var item in items)
        {
            sum += item;
        }

        return sum;
    }

    // Work that compares every item with every other.
    private static long Quadratic(int[] items)
    {
        long equal = 0;
        for (var i = 0; i < items.Length; i++)
        {
            for (var j = 0; j < items.Length; j++)
            {
                equal += items[i] == items[j] ? 1 : 0;
            }
        }

        return equal;
    }

    private static int[] Items(int size) => new int[size];

    [Fact]
    public void Linear_work_passes_and_its_results_are_returned()
    {
        var result = LinearTime.AssertLinear("linear", 40_000_000, Items, Linear);

        Assert.Equal(0, result.Small);
        Assert.Equal(0, result.Large);
        Assert.True(result.Ratio <= LinearTime.MaxRatio, $"The ratio was {result.Ratio:F1}.");
    }

    [Fact]
    public void Quadratic_work_fails_with_the_ratio_in_the_message()
    {
        // 2 000 items take a few ms to compare in pairs, 20 000 some 100 times as long.
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear("quadratic", 20_000, Items, Quadratic));

        Assert.Contains("quadratic: 20000 took", failure.Message);
        Assert.Contains("the ratio is", failure.Message);
    }

    [Fact]
    public void Work_that_does_not_end_fails_after_the_hang_limit()
    {
        var failure = Assert.Throws<TrueException>(() => LinearTime.AssertLinear(
            "endless",
            1_000,
            Items,
            items =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(5));
                return items.Length;
            },
            hangLimit: TimeSpan.FromMilliseconds(200)));

        Assert.Contains("was not finished after 0.2 s", failure.Message);
    }

    [Fact]
    public void An_exception_of_the_work_reaches_the_test_as_it_is()
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => LinearTime.AssertLinear<int[], int>(
            "throwing", 1_000, Items, _ => throw new InvalidOperationException("from the work")));

        Assert.Equal("from the work", thrown.Message);
    }
}
