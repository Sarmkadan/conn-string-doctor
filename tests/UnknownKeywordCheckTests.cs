using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="UnknownKeywordCheck"/> diagnostic check.
/// </summary>
public class UnknownKeywordCheckTests
{
    private static DiagnosticResult RunCheck(string connectionString, DbProvider expectedProvider)
    {
        var info = ConnectionStringParser.Parse(connectionString);
        Assert.Equal(expectedProvider, info.Provider);

        var check = new UnknownKeywordCheck();
        return check.RunAsync(info, CancellationToken.None).Result;
    }

    [Fact]
    public void TypoInConnectTimeout_ReportsWithSuggestion()
    {
        var result = RunCheck("Server=localhost;Database=app;Conect Timeout=30", DbProvider.SqlServer);

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Contains("'Conect Timeout' -> 'connect timeout'", result.Message);
        Assert.Contains("Did you mean 'connect timeout'?", result.Warnings[0]);
    }

    [Fact]
    public void UnknownKeyWithoutCloseMatch_ReportsWithoutSuggestion()
    {
        var result = RunCheck("Server=localhost;Database=app;FooBarBaz=1", DbProvider.SqlServer);

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Contains("'FooBarBaz'", result.Message);
        Assert.DoesNotContain("->", result.Message);
        Assert.Contains("No close match found in known keywords.", result.Warnings[0]);
    }

    [Fact]
    public void SslModeWithSpace_OnPostgreSql_NotFlagged()
    {
        var result = RunCheck("Host=localhost;Database=app;Username=app;SSL Mode=Require", DbProvider.PostgreSql);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Server=localhost;Database=app;TrustServerCertificate=true")]
    [InlineData("Server=localhost;Database=app;Trust Server Certificate=true")]
    public void TrustServerCertificate_SpacedOrUnspaced_OnSqlServer_NotFlagged(string connectionString)
    {
        var result = RunCheck(connectionString, DbProvider.SqlServer);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void UnknownProvider_Succeeds()
    {
        var result = RunCheck("Foo=bar;Baz=1", DbProvider.Unknown);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Errors);
    }
}
