using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="ConnectionStringComparator"/> asynchronous comparison.
/// </summary>
public class ConnectionStringComparatorTests
{
    [Fact]
    public async Task CompareAsync_AlreadyCancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ConnectionStringComparator.CompareAsync("Server=a;Database=x;", "Server=b;Database=x;", cts.Token));
    }

    [Fact]
    public async Task CompareAsync_DifferentServers_MatchesSynchronousComparison()
    {
        const string left = "Server=a;Database=x;";
        const string right = "Server=b;Database=x;";

        var expected = ConnectionStringComparator.CompareSemantically(left, right);
        var actual = await ConnectionStringComparator.CompareAsync(left, right);

        Assert.Equal(expected.DifferentValues.Count, actual.DifferentValues.Count);
        Assert.Equal(expected.KeysOnlyInA, actual.KeysOnlyInA);
        Assert.Equal(expected.KeysOnlyInB, actual.KeysOnlyInB);
        Assert.Equal(expected.SemanticallyEqualKeys, actual.SemanticallyEqualKeys);
        Assert.True(actual.HasDifferences);
    }
}
