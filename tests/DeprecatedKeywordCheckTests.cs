using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="DeprecatedKeywordCheck"/>.
/// </summary>
public class DeprecatedKeywordCheckTests
{
    private static DiagnosticResult RunCheck(DbProvider provider, params (string Key, string Value)[] properties)
    {
        var info = new ConnectionStringInfo { Provider = provider };
        foreach (var (key, value) in properties)
        {
            info.Properties[key] = value;
        }

        var check = new DeprecatedKeywordCheck();
        return check.RunAsync(info, CancellationToken.None).GetAwaiter().GetResult();
    }

    [Theory]
    [InlineData(DbProvider.SqlServer, "Asynchronous Processing", "Remove this keyword. For read-only workloads, use 'Application Intent=ReadOnly' instead.")]
    [InlineData(DbProvider.SqlServer, "Connection Reset", "Remove this keyword. Connection reset behavior is handled by the driver.")]
    [InlineData(DbProvider.SqlServer, "Network Library", "Remove this keyword. Modern .NET uses TCP/IP by default.")]
    [InlineData(DbProvider.SqlServer, "Persist Security Info", "Set to 'false' for security. Sensitive information should not persist in connection strings.")]
    [InlineData(DbProvider.SqlServer, "Packet Size", "Remove this keyword. Use default packet size (8192 bytes).")]
    [InlineData(DbProvider.PostgreSql, "Protocol", "Remove this keyword. Modern PostgreSQL drivers use the latest protocol version.")]
    [InlineData(DbProvider.MySql, "Compress", "Remove this keyword. Compression is handled automatically by modern MySQL connectors.")]
    [InlineData(DbProvider.MySql, "Use Compression", "Remove this keyword. Compression is enabled by default in modern connectors.")]
    public void DeprecatedKeyword_ReportedWithReplacementInDetails(DbProvider provider, string key, string replacement)
    {
        var result = RunCheck(provider, (key, "value"));

        Assert.Single(result.Warnings);
        Assert.Contains($"Deprecated keyword '{key}' found in connection string", result.Warnings[0]);
        Assert.Equal(Severity.Warning, result.ResultSeverity);
        Assert.NotNull(result.Details);
        Assert.Contains($"'{key}' = 'value'", result.Details);
        Assert.Contains($"Replacement: {replacement}", result.Details);
    }

    [Fact]
    public void DeprecatedKeyword_MatchesKeyCaseInsensitively()
    {
        var result = RunCheck(DbProvider.SqlServer, ("network library", "dbmssocn"));

        Assert.Single(result.Warnings);
        Assert.NotNull(result.Details);
        Assert.Contains("Replacement: Remove this keyword. Modern .NET uses TCP/IP by default.", result.Details);
    }

    [Fact]
    public void SqlServerKeyword_NotReportedForPostgreSql()
    {
        var result = RunCheck(DbProvider.PostgreSql, ("Network Library", "dbmssocn"));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
        Assert.Null(result.Details);
    }

    [Fact]
    public void UnknownProvider_IsSuccess()
    {
        var result = RunCheck(DbProvider.Unknown, ("Network Library", "dbmssocn"), ("Protocol", "3.0"));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Null(result.Details);
    }
}
