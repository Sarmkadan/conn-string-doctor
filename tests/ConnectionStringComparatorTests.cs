using System.Text;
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

    [Fact]
    public void Compare_FiftyPlusKeysPerSide_ReportsEveryDifferenceInSortedOrder()
    {
        // Keys are inserted in reverse so the input order differs from the sorted report order.
        var a = new List<string> { "Server=db1", "Database=app" };
        var b = new List<string> { "Server=db1", "Database=app" };
        var expectedBody = new StringBuilder();

        var sharedA = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sharedB = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 59; i >= 0; i--)
        {
            string key = $"setting{i:D2}";
            string valueA = $"value{i:D2}";
            sharedA[key] = valueA;

            if (i % 7 == 3)
            {
                // Only in A
                continue;
            }

            string valueB = i % 5 == 0 ? $"other{i:D2}" : valueA;
            sharedB[key] = valueB;
        }

        for (int i = 3; i >= 0; i--)
        {
            // Only in B; "beta" sorts before "setting", so these lead the report.
            sharedB[$"beta{i:D2}"] = $"extra{i:D2}";
        }

        foreach (var (key, value) in sharedA) a.Add($"{key}={value}");
        foreach (var (key, value) in sharedB) b.Add($"{key}={value}");

        Assert.True(a.Count - 2 > 50, "left side must have more than 50 keys");
        Assert.True(b.Count - 2 > 50, "right side must have more than 50 keys");

        // Build the expected semantic body independently of the comparator, in sorted key order.
        var allKeys = sharedA.Keys.Concat(sharedB.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        foreach (var key in allKeys)
        {
            bool inA = sharedA.TryGetValue(key, out var vA);
            bool inB = sharedB.TryGetValue(key, out var vB);

            if (inA && inB && vA == vB)
            {
                continue;
            }

            if (inA && inB)
            {
                expectedBody.Append($"✗ {key}\n A: {vA}\n B: {vB}\n");
            }
            else if (inA)
            {
                expectedBody.Append($"⊖ {key} (only in A)\n A: {vA}\n B: <not present>\n");
            }
            else
            {
                expectedBody.Append($"⊕ {key} (only in B)\n A: <not present>\n B: {vB}\n");
            }
        }

        var report = ConnectionStringComparator.Compare(string.Join(';', a), string.Join(';', b), redact: false);

        var body = report.Replace("\r\n", "\n").Split("=== Semantic Comparison ===\n\n")[1];
        Assert.Equal(expectedBody.ToString(), body);
    }
}
