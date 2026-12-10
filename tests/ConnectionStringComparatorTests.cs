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

    [Fact]
    public void Compare_RedactTrue_OutputNeverContainsPasswords()
    {
        const string passwordA = "Alpha-Secret-7731";
        const string passwordB = "Bravo-Secret-9148";
        string left = $"Server=db1;Database=app;User Id=svc;Password={passwordA};";
        string right = $"Server=db2;Database=app;User Id=svc;Password={passwordB};";

        var report = ConnectionStringComparator.Compare(left, right, redact: true, showAll: true);

        Assert.DoesNotContain(passwordA, report);
        Assert.DoesNotContain(passwordB, report);
    }

    [Fact]
    public void CompareSemantically_DifferentPasswords_HasDifferencesAndListsPassword()
    {
        string left = "Server=db1;Database=app;Password=Alpha-Secret-7731";
        string right = "Server=db1;Database=app;Password=Bravo-Secret-9148";

        var result = ConnectionStringComparator.CompareSemantically(left, right);

        Assert.True(result.HasDifferences);
        Assert.False(result.AreSemanticallyEquivalent);
        var diff = Assert.Single(result.DifferentValues);
        Assert.Equal("password", diff.KeyA.Key, ignoreCase: true);
        Assert.DoesNotContain("Alpha-Secret-7731", diff.KeyA.Value);
        Assert.DoesNotContain("Bravo-Secret-9148", diff.KeyB.Value);
    }

    [Fact]
    public void Compare_DifferentPasswords_ReportsPasswordAsDifferent()
    {
        string left = "Server=db1;Database=app;Password=Alpha-Secret-7731";
        string right = "Server=db1;Database=app;Password=Bravo-Secret-9148";

        var report = ConnectionStringComparator.Compare(left, right);

        Assert.Contains("✗ password (values differ)", report);
    }

    [Fact]
    public void Compare_IdenticalStringsShowAll_ListsEveryKey()
    {
        const string connection = "Server=db1;Database=app;User Id=svc;Password=Alpha-Secret-7731";

        var report = ConnectionStringComparator.Compare(connection, connection, redact: true, showAll: true);

        Assert.Contains("✓ server = db1", report);
        Assert.Contains("✓ database = app", report);
        Assert.Contains("✓ user id = ***REDACTED***", report);
        Assert.Contains("✓ password = ***REDACTED***", report);
    }

    [Fact]
    public void Compare_RedactFalse_ShowsRealPasswords()
    {
        const string passwordA = "Alpha-Secret-7731";
        const string passwordB = "Bravo-Secret-9148";
        string left = $"Server=db1;Database=app;Password={passwordA}";
        string right = $"Server=db1;Database=app;Password={passwordB}";

        var report = ConnectionStringComparator.Compare(left, right, redact: false);

        Assert.Contains(passwordA, report);
        Assert.Contains(passwordB, report);
    }
}
