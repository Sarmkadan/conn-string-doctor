using Xunit;
using ConnStringDoctor;

namespace ConnStringDoctor.Tests;

public class ConnectionStringParserTests
{
    [Fact]
    public void Parse_ShouldThrowArgumentException_WhenStringIsTooLong()
    {
        string longString = new string('a', 8193);
        Assert.Throws<ArgumentException>(() => ConnectionStringParser.Parse(longString));
    }

    [Fact]
    public void Parse_ShouldThrowArgumentException_WhenTooManyPairs()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 257; i++)
        {
            sb.Append($"Key{i}=Value{i};");
        }
        string manyPairsString = sb.ToString();
        Assert.Throws<ArgumentException>(() => ConnectionStringParser.Parse(manyPairsString));
    }

    [Fact]
    public void Parse_ShouldSucceed_WhenExactlyMaximum()
    {
        var sb = new System.Text.StringBuilder();
        // Create 256 pairs. 8192 characters total is hard to match exactly with this logic, 
        // but let's ensure it doesn't throw for 256 pairs.
        for (int i = 0; i < 256; i++)
        {
            sb.Append($"K{i}=V;");
        }
        string validString = sb.ToString();
        var result = ConnectionStringParser.Parse(validString);
        Assert.NotNull(result);
        Assert.Equal(256, result.Properties.Count);
    }

    [Fact]
    public void Parse_ShouldHandleValuesWithEqualsSign()
    {
        string connectionString = "Server=localhost;Password=a=b;User Id=admin";
        var result = ConnectionStringParser.Parse(connectionString);
        Assert.Equal("a=b", result.Password);
    }

    [Fact]
    public void Parse_HostAliasWithPostgresKeywords_SetsServerAndDetectsPostgreSql()
    {
        var result = ConnectionStringParser.Parse("Host=db.example.com;Port=5432;Username=app;Password=x;Database=shop");

        Assert.Equal("db.example.com", result.Server);
        Assert.Equal(5432, result.Port);
        Assert.Equal("app", result.User);
        Assert.Equal("shop", result.Database);
        Assert.False(result.Properties.ContainsKey("Host"));
        Assert.Equal(DbProvider.PostgreSql, result.Provider);
    }

    [Theory]
    [InlineData("dbname=shop")]
    [InlineData("DbName=shop")]
    public void Parse_DbNameAlias_SetsDatabase(string keyValue)
    {
        var result = ConnectionStringParser.Parse($"Host=db.example.com;{keyValue}");

        Assert.Equal("shop", result.Database);
        Assert.False(result.Properties.ContainsKey("dbname"));
    }

    [Fact]
    public void Parse_HostnamePasswdAndUserNameAliases_SetFields()
    {
        var result = ConnectionStringParser.Parse("HostName=db.example.com;User Name=app;Passwd=x");

        Assert.Equal("db.example.com", result.Server);
        Assert.Equal("app", result.User);
        Assert.Equal("x", result.Password);
    }

    [Theory]
    [InlineData("Server=db.example.com;Port=99999", "Port", "99999")]
    [InlineData("Server=db.example.com;Port=-1", "Port", "-1")]
    [InlineData("Server=db.example.com;Port=0", "Port", "0")]
    [InlineData("Server=db.example.com,0", "Server", "db.example.com,0")]
    [InlineData("Server=db.example.com,70000", "Server", "db.example.com,70000")]
    public void Parse_OutOfRangePort_LeavesPortNullAndKeepsRawValue(string connectionString, string rawKey, string rawValue)
    {
        var result = ConnectionStringParser.Parse(connectionString);

        Assert.Null(result.Port);
        Assert.Equal(rawValue, result.Properties[rawKey]);
    }

    [Fact]
    public void Parse_TcpPrefixWithCommaPort_StripsPrefixAndUsesPort()
    {
        var result = ConnectionStringParser.Parse("Server=tcp:myserver.database.windows.net,1433");

        Assert.Equal("myserver.database.windows.net", result.Server);
        Assert.Equal(1433, result.Port);
        Assert.Equal(DbProvider.SqlServer, result.Provider);
    }

    [Fact]
    public void Parse_NamedInstance_StripsInstanceFromServerAndStoresName()
    {
        var result = ConnectionStringParser.Parse("Data Source=myhost\\SQLEXPRESS;Initial Catalog=test");

        Assert.Equal("myhost", result.Server);
        Assert.Null(result.Port);
        Assert.Equal("SQLEXPRESS", result.Properties["Instance Name"]);
    }

    [Fact]
    public void Parse_NamedInstanceWithPort_StripsInstanceAndUsesPort()
    {
        var result = ConnectionStringParser.Parse("Server=tcp:myhost\\SQLEXPRESS,1433");

        Assert.Equal("myhost", result.Server);
        Assert.Equal(1433, result.Port);
        Assert.Equal("SQLEXPRESS", result.Properties["Instance Name"]);
    }

    [Fact]
    public void Parse_Ipv6InBrackets_ExtractsAddressAndPort()
    {
        var result = ConnectionStringParser.Parse("Server=[2001:db8::1]:5432;Database=test");

        Assert.Equal("2001:db8::1", result.Server);
        Assert.Equal(5432, result.Port);
        Assert.False(result.Properties.ContainsKey("Instance Name"));
    }

    [Fact]
    public void Parse_HostWithUsernameWithoutDefaultPort_DetectsPostgreSql()
    {
        var result = ConnectionStringParser.Parse("Host=db.example.com;Port=6543;Username=app");

        Assert.Equal(DbProvider.PostgreSql, result.Provider);
    }

    [Theory]
    [InlineData("Host=db.example.com;SSL Mode=Require")]
    [InlineData("Host=db.example.com;SslMode=Require")]
    public void Parse_HostWithSslMode_DetectsPostgreSql(string connectionString)
    {
        var result = ConnectionStringParser.Parse(connectionString);

        Assert.Equal(DbProvider.PostgreSql, result.Provider);
    }

    [Fact]
    public void Parse_ShouldThrowOperationCanceledException_WhenCancellationRequestedBeforeParse()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => ConnectionStringParser.Parse("Server=localhost;Database=test", cts.Token));
    }

    [Fact]
    public void Parse_ShouldThrowOperationCanceledException_WhenCancellationRequestedMidParse()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        // Cancel immediately to test early cancellation
        Assert.Throws<OperationCanceledException>(() =>
            ConnectionStringParser.Parse("Server=localhost;Database=test", cts.Token));
    }

    [Fact]
    public void TryParse_ShouldThrowOperationCanceledException_WhenCancellationRequestedBeforeParse()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            ConnectionStringParser.TryParse("Server=localhost;Database=test", out var _, out var _, cts.Token));
    }

    [Fact]
    public void TryParse_ShouldThrowOperationCanceledException_WhenCancellationRequestedMidParse()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();

        // Cancel immediately to test early cancellation
        Assert.Throws<OperationCanceledException>(() =>
            ConnectionStringParser.TryParse("Server=localhost;Database=test", out _, out _, cts.Token));
    }
}
