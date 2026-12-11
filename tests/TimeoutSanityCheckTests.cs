using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="TimeoutSanityCheck"/> boundaries and alias handling.
/// </summary>
public class TimeoutSanityCheckTests
{
    private static DiagnosticResult RunCheck(string connectionString)
    {
        var info = ConnectionStringParser.Parse(connectionString);
        var check = new TimeoutSanityCheck();
        return check.RunAsync(info, CancellationToken.None).GetAwaiter().GetResult();
    }

    [Fact]
    public void RunAsync_NullInfo_ThrowsArgumentNullException()
    {
        var check = new TimeoutSanityCheck();

        Assert.Throws<ArgumentNullException>(() =>
        {
            _ = check.RunAsync(null!, CancellationToken.None);
        });
    }

    [Theory]
    [InlineData("Connect Timeout=-1")]
    [InlineData("Connect Timeout=0")]
    public void ConnectTimeout_NegativeOrZero_ReportsError(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.Single(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Contains("Connect Timeout", result.Errors[0]);
    }

    [Fact]
    public void ConnectTimeout_AtUpperBound_IsClean()
    {
        var result = RunCheck("Server=localhost;Connect Timeout=300;");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ConnectTimeout_JustAboveUpperBound_ReportsWarning()
    {
        var result = RunCheck("Server=localhost;Connect Timeout=301;");

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Contains("Connect Timeout is 301 seconds", result.Warnings[0]);
        Assert.Equal(Severity.Warning, result.ResultSeverity);
    }

    [Theory]
    [InlineData("Command Timeout=-1")]
    [InlineData("Command Timeout=0")]
    [InlineData("CommandTimeout=-1")]
    [InlineData("CommandTimeout=0")]
    public void CommandTimeout_NegativeOrZero_ReportsError(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.Single(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Contains("Command Timeout", result.Errors[0]);
    }

    [Theory]
    [InlineData("Command Timeout=300")]
    [InlineData("CommandTimeout=300")]
    public void CommandTimeout_AtUpperBound_IsClean(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Command Timeout=301")]
    [InlineData("CommandTimeout=301")]
    public void CommandTimeout_JustAboveUpperBound_ReportsWarning(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Contains("Command Timeout is 301 seconds", result.Warnings[0]);
        Assert.Equal(Severity.Warning, result.ResultSeverity);
    }

    [Theory]
    [InlineData("Connection Timeout=0")]
    [InlineData("Timeout=0")]
    public void ConnectTimeoutAliases_AreValidated(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.Single(result.Errors);
        Assert.Contains("Connect Timeout", result.Errors[0]);
    }

    [Fact]
    public void ConnectTimeoutAlias_PrecedenceFollowsOrder_ConnectTimeoutWins()
    {
        // "Connect Timeout" is checked before "Connection Timeout" and "Timeout"; the 600 under the
        // lower-priority aliases must not be reported.
        var result = RunCheck("Server=localhost;Connect Timeout=0;Connection Timeout=600;Timeout=600;");

        Assert.Single(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Contains("Connect Timeout", result.Errors[0]);
    }

    [Fact]
    public void ConnectionTimeoutAlias_TakesPrecedenceOverTimeout()
    {
        var result = RunCheck("Server=localhost;Connection Timeout=0;Timeout=600;");

        Assert.Single(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Connect Timeout=abc")]
    [InlineData("Connection Timeout=abc")]
    [InlineData("Timeout=abc")]
    [InlineData("Command Timeout=abc")]
    [InlineData("CommandTimeout=abc")]
    public void NonNumericTimeout_IsIgnored(string setting)
    {
        var result = RunCheck($"Server=localhost;{setting};");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }
}
