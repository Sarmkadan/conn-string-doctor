using Xunit;
using ConnStringDoctor;

namespace ConnStringDoctor.Tests;

public class ConnectionStringTokenizerTests
{
    [Fact]
    public void Split_NamedInstanceWithBackslash_KeepsBackslashLiteral()
    {
        var pairs = ConnectionStringTokenizer.Split(@"Server=.\SQLEXPRESS;Database=db");

        Assert.Equal(new[] { @"Server=.\SQLEXPRESS", "Database=db" }, pairs);
        var (key, value) = ConnectionStringTokenizer.SplitPair(pairs[0]);
        Assert.Equal("Server", key);
        Assert.Equal(@".\SQLEXPRESS", value);
    }

    [Fact]
    public void Parse_NamedInstanceWithBackslash_StripsInstanceFromServer()
    {
        var info = ConnectionStringParser.Parse(@"Server=.\SQLEXPRESS;Database=db");

        Assert.Equal(".", info.Server);
        Assert.Equal("SQLEXPRESS", info.Properties["Instance Name"]);
    }

    [Fact]
    public void SplitPair_WindowsFilePath_KeepsBackslashesAndDetectsSqlite()
    {
        const string raw = @"Data Source=C:\data\app.db";
        var (key, value) = ConnectionStringTokenizer.SplitPair(ConnectionStringTokenizer.Split(raw)[0]);

        Assert.Equal("Data Source", key);
        Assert.Equal(@"C:\data\app.db", value);

        var info = ConnectionStringParser.Parse(raw);
        Assert.Equal(@"C:\data\app.db", info.Server);
        Assert.Equal(DbProvider.Sqlite, info.Provider);
    }

    [Theory]
    [InlineData("Password=\"a;b=c\";Database=db", "a;b=c")]
    [InlineData("Password='a;b=c';Database=db", "a;b=c")]
    public void Split_QuotedValueWithSemicolonAndEquals_KeepsValueWhole(string raw, string expectedValue)
    {
        var pairs = ConnectionStringTokenizer.Split(raw);

        Assert.Equal(2, pairs.Count);
        Assert.Equal(expectedValue, ConnectionStringTokenizer.SplitPair(pairs[0]).Value);
        Assert.Equal("db", ConnectionStringTokenizer.SplitPair(pairs[1]).Value);
    }

    [Fact]
    public void SplitPair_DoubledDoubleQuote_UnescapesToSingleQuote()
    {
        var (key, value) = ConnectionStringTokenizer.SplitPair("Password=\"pa\"\"ss\"");

        Assert.Equal("Password", key);
        Assert.Equal("pa\"ss", value);
    }

    [Fact]
    public void SplitPair_DoubledSingleQuote_UnescapesToSingleQuote()
    {
        var (_, value) = ConnectionStringTokenizer.SplitPair("Password='it''s'");

        Assert.Equal("it's", value);
    }

    [Fact]
    public void Split_UnterminatedQuote_TreatsRestOfInputAsOneSegment()
    {
        const string raw = "Server=a;Password=\"abc;Database=db";
        var pairs = ConnectionStringTokenizer.Split(raw);

        Assert.Equal(new[] { "Server=a", "Password=\"abc;Database=db" }, pairs);

        var (_, value) = ConnectionStringTokenizer.SplitPair(pairs[1]);
        Assert.Equal("\"abc;Database=db", value);
    }

    [Fact]
    public void Split_EmptySegments_AreDropped()
    {
        var pairs = ConnectionStringTokenizer.Split(";;Server=a;;;Database=b;;");

        Assert.Equal(new[] { "Server=a", "Database=b" }, pairs);
    }

    [Fact]
    public void RoundTrip_FluentBuilderPasswordWithQuoteAndSemicolon_ParsesBackToOriginal()
    {
        const string password = "pa\"ss;wo=rd";
        string connectionString = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("db.example.internal")
            .WithDatabase("appdb")
            .WithCredentials("svc_user", password)
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal(password, info.Password);
        Assert.Equal("appdb", info.Database);
        Assert.Equal("svc_user", info.User);
    }
}
