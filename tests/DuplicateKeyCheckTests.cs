using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="DuplicateKeyCheck"/> diagnostic check.
/// </summary>
public class DuplicateKeyCheckTests
{
    private static DiagnosticResult RunCheck(string connectionString)
    {
        var info = ConnectionStringParser.Parse(connectionString);
        var check = new DuplicateKeyCheck();
        return check.RunAsync(info, CancellationToken.None).Result;
    }

    [Fact]
    public void NoDuplicates_WhenKeysAreUnique_IsSuccess()
    {
        var result = RunCheck("Server=localhost;Database=app;User Id=admin;Pooling=true");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void CaseOnlyDuplicate_WhenKeyDiffersOnlyByCase_ReportsBothValues()
    {
        var result = RunCheck("Server=localhost;Pooling=true;pooling=false");

        Assert.Single(result.Warnings);
        Assert.Contains("'Pooling' found 2 times", result.Warnings[0]);
        Assert.Contains("'true'", result.Message);
        Assert.Contains("'false'", result.Message);
        Assert.Contains("last value wins", result.Message);
    }

    [Fact]
    public void AliasDuplicate_WhenServerAndDataSourceBothSet_ReportsAsOneField()
    {
        var result = RunCheck("Server=alpha;Data Source=beta");

        Assert.Single(result.Warnings);
        Assert.Contains("'Server' found 2 times", result.Warnings[0]);
        Assert.Contains("'alpha'", result.Message);
        Assert.Contains("'beta'", result.Message);
        Assert.Equal("beta", ConnectionStringParser.Parse("Server=alpha;Data Source=beta").Server);
    }

    [Fact]
    public void TripleOccurrence_WhenKeyRepeatsThreeTimes_ReportsCountOfThreeInSourceOrder()
    {
        var result = RunCheck("Server=localhost;Timeout=5;timeout=60;Timeout=30");

        Assert.Single(result.Warnings);
        Assert.Contains("'Timeout' found 3 times", result.Warnings[0]);

        int first = result.Message!.IndexOf("'5'", StringComparison.Ordinal);
        int second = result.Message.IndexOf("'60'", StringComparison.Ordinal);
        int third = result.Message.IndexOf("'30'", StringComparison.Ordinal);
        Assert.True(first >= 0 && first < second && second < third);
    }

    [Fact]
    public void DuplicatePassword_WhenPasswordAndPwdBothSet_DoesNotLeakEitherValue()
    {
        var result = RunCheck("Server=localhost;Password=P@ss-One-Secret;Pwd=P@ss-Two-Secret");

        Assert.Single(result.Warnings);
        Assert.Contains("'Password' found 2 times", result.Warnings[0]);
        Assert.Contains("****", result.Message);

        string output = result.Message + " " + string.Join(" ", result.Warnings) + " " + result.Details;
        Assert.DoesNotContain("P@ss-One-Secret", output);
        Assert.DoesNotContain("P@ss-Two-Secret", output);
    }
}
