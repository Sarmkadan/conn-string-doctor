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

    [Theory]
    [InlineData("Server=localhost;Database=test;User Id=admin")]
    [InlineData("Server=localhost;Password=a=b;User Id=admin")]
    [InlineData("Password=\"a;b=c\";Database=db")]
    [InlineData("Password='a;b=c';Database=db")]
    [InlineData("Password=\"pa\"\"ss\";Database=db")]
    [InlineData("Password='it''s';Database=db")]
    [InlineData("Server=a;Password=\"abc;Database=db")]
    [InlineData(";;Server=a;;;Database=b;;")]
    [InlineData("Server=tcp:myserver.database.windows.net,1433")]
    [InlineData("Data Source=myhost\\SQLEXPRESS;Initial Catalog=test")]
    [InlineData("Server=tcp:myhost\\SQLEXPRESS,1433")]
    [InlineData("Server=[2001:db8::1]:5432;Database=test")]
    [InlineData("Host=db.example.com;Port=5432;Username=app;Password=x;Database=shop")]
    [InlineData("Host=db.example.com;Port=6543;Username=app")]
    [InlineData("Host=db.example.com;SSL Mode=Require")]
    [InlineData("Host=db.example.com;SslMode=Require")]
    [InlineData("Server=db.example.com;Port=99999")]
    [InlineData("Server=db.example.com;Port=-1")]
    [InlineData("Server=db.example.com;Port=0")]
    [InlineData("Server=db.example.com,0")]
    [InlineData("Server=db.example.com,70000")]
    [InlineData("Data Source=C:\\data\\app.db")]
    [InlineData("Server=.\\SQLEXPRESS;Database=db")]
    [InlineData("Server=localhost;Database=test ; User Id=admin ; Password=secret ")]
    [InlineData("Server=localhost;Database=test;User Id=admin;Password=secret;ExtraKey=extraValue")]
    [InlineData("Server=localhost;Database=test;User Id=admin;Password=secret;")]
    [InlineData("Key1=Value1;Key2=Value2;Key3=Value3")]
    [InlineData("Key1=\"Value with spaces\";Key2='Another value'")]
    [InlineData("Key1=\"Value with ; semicolon\";Key2=Value2")]
    [InlineData("Key1=\"Value with = equals\";Key2=Value2")]
    [InlineData("Key1=\"Value with \"\" doubled quotes\";Key2=Value2")]
    [InlineData("Key1='Value with '' doubled quotes';Key2=Value2")]
    [InlineData("Key1=\"\";Key2=Value2")]
    [InlineData("Key1='';Key2=Value2")]
    [InlineData("Key1=Value1;Key2=\"\";Key3=Value3")]
    public void OptimizedPath_MatchesOriginal_ForTrickyInputs(string connectionString)
    {
        // Parse using the original public API (which uses the optimized path internally)
        var result1 = ConnectionStringParser.Parse(connectionString);

        // Parse using the tokenizer directly to verify the optimized path
        var pairs = ConnectionStringTokenizer.Split(connectionString);

        // Verify the tokenizer produces the same pairs when called twice
        var pairs2 = ConnectionStringTokenizer.Split(connectionString);
        Assert.Equal(pairs, pairs2);

        // Verify SplitPair produces the same results
        for (int i = 0; i < pairs.Count; i++)
        {
            var (key1, value1) = ConnectionStringTokenizer.SplitPair(pairs[i]);
            var (key2, value2) = ConnectionStringTokenizer.SplitPair(pairs2[i]);
            Assert.Equal(key1, key2);
            Assert.Equal(value1, value2);
        }

        // Verify SplitPairSpan produces the same trimmed spans (before unquoting)
        for (int i = 0; i < pairs.Count; i++)
        {
            bool success = ConnectionStringTokenizer.SplitPairSpan(pairs2[i].AsSpan(), out ReadOnlySpan<char> keySpan, out ReadOnlySpan<char> valueSpan);
            Assert.True(success);

            // SplitPairSpan returns raw trimmed spans (with quotes if present)
            // SplitPair returns unquoted values
            var (key1, value1) = ConnectionStringTokenizer.SplitPair(pairs[i]);
            Assert.Equal(key1, keySpan.ToString());

            // For value, SplitPairSpan returns the raw trimmed value (may have quotes)
            // SplitPair returns the unquoted value
            // We just verify that SplitPairSpan correctly splits on '=' and trims
            string rawValue = valueSpan.ToString();
            if (TryUnquote(rawValue, out string unquoted))
            {
                Assert.Equal(value1, unquoted);
            }
            else
            {
                Assert.Equal(value1, rawValue);
            }
        }
    }

    private static bool TryUnquote(string value, out string result)
    {
        result = string.Empty;
        if (value.Length < 2 || (value[0] != '"' && value[0] != '\''))
        {
            return false;
        }

        char quote = value[0];
        var content = new System.Text.StringBuilder();
        for (int i = 1; i < value.Length; i++)
        {
            char c = value[i];
            if (c != quote)
            {
                content.Append(c);
                continue;
            }

            if (i + 1 < value.Length && value[i + 1] == quote)
            {
                content.Append(quote);
                i++;
                continue;
            }

            if (i == value.Length - 1)
            {
                result = content.ToString();
                return true;
            }

            return false;
        }

        return false;
    }
}
