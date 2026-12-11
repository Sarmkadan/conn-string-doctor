using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="ConnectionStringBuilderEx"/>, focused on round-tripping through <see cref="ConnectionStringParser"/>.
/// </summary>
public class ConnectionStringBuilderExTests
{
    [Theory]
    [InlineData("p;w")]
    [InlineData("a=b")]
    [InlineData("say \"hi\"")]
    [InlineData("it's")]
    [InlineData("mix\"of'both;and=signs")]
    [InlineData("  leading and trailing  ")]
    [InlineData("")]
    [InlineData("plain")]
    public void Build_SpecialValueAutoPolicy_RoundTripsThroughParser(string value)
    {
        string connectionString = new ConnectionStringBuilderEx()
            .Set("Server", "db1")
            .Set("Password", value)
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal(value, info.Password);
        Assert.Equal(
            new[] { new KeyValuePair<string, string>("Server", "db1"), new KeyValuePair<string, string>("Password", value) },
            info.RawPairs);
    }

    [Theory]
    [InlineData("p;w")]
    [InlineData("say \"hi\"")]
    [InlineData("it's")]
    [InlineData("mix\"of'both;and=signs")]
    [InlineData("  padded  ")]
    [InlineData("")]
    public void Build_SpecialValueAlwaysPolicy_RoundTripsThroughParser(string value)
    {
        string connectionString = new ConnectionStringBuilderEx()
            .WithQuotingPolicy(ConnectionStringQuotingPolicy.Always)
            .Set("Password", value)
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal(value, info.Password);
    }

    [Fact]
    public void Build_ValueWithSemicolonAndEquals_RoundTripsAllPairsInOrder()
    {
        var builder = new ConnectionStringBuilderEx()
            .Set("Server", "db1,1433")
            .Set("Database", "app")
            .Set("User Id", "svc")
            .Set("Password", "a;b=c\"d'e")
            .Set("Application Name", "worker; v=2");

        var info = ConnectionStringParser.Parse(builder.Build());

        Assert.Equal(
            new[]
            {
                new KeyValuePair<string, string>("Server", "db1,1433"),
                new KeyValuePair<string, string>("Database", "app"),
                new KeyValuePair<string, string>("User Id", "svc"),
                new KeyValuePair<string, string>("Password", "a;b=c\"d'e"),
                new KeyValuePair<string, string>("Application Name", "worker; v=2")
            },
            info.RawPairs);
        Assert.Equal("a;b=c\"d'e", info.Password);
        Assert.Equal(1433, info.Port);
    }

    [Fact]
    public void Build_PlainValuesAutoPolicy_EmitsUnquotedSegments()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .Set("Server", "localhost")
            .Set("Database", "test")
            .Build();

        Assert.Equal("Server=localhost;Database=test", connectionString);
    }

    [Fact]
    public void Build_AlwaysPolicy_QuotesPlainValues()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .WithQuotingPolicy(ConnectionStringQuotingPolicy.Always)
            .Set("Database", "test")
            .Build();

        Assert.Equal("Database=\"test\"", connectionString);
    }

    [Fact]
    public void Build_NeverPolicyWithPlainValue_EmitsUnquotedSegments()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .WithQuotingPolicy(ConnectionStringQuotingPolicy.Never)
            .Set("Server", "localhost")
            .Set("Password", "a=b")
            .Build();

        Assert.Equal("Server=localhost;Password=a=b", connectionString);
        Assert.Equal("a=b", ConnectionStringParser.Parse(connectionString).Password);
    }

    [Theory]
    [InlineData("a;b")]
    [InlineData("a\"b")]
    [InlineData("a'b")]
    [InlineData(" padded")]
    public void Build_NeverPolicyWithUnrepresentableValue_Throws(string value)
    {
        var builder = new ConnectionStringBuilderEx()
            .WithQuotingPolicy(ConnectionStringQuotingPolicy.Never)
            .Set("Password", value);

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void Build_SetSameKeyTwiceDifferentCase_ReplacesValueInPlace()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .Set("Server", "old")
            .Set("Database", "app")
            .Set("SERVER", "new")
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal("SERVER=new;Database=app", connectionString);
        Assert.Equal("new", info.Server);
    }

    [Fact]
    public void Remove_KeyDifferentCase_RemovesPair()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .Set("Server", "db1")
            .Set("Password", "secret")
            .Remove("password")
            .Build();

        Assert.Equal("Server=db1", connectionString);
    }

    [Fact]
    public void Remove_MissingKey_LeavesOtherPairsUnchanged()
    {
        string connectionString = new ConnectionStringBuilderEx()
            .Set("Server", "db1")
            .Remove("Database")
            .Build();

        Assert.Equal("Server=db1", connectionString);
    }

    [Fact]
    public void Build_NoPairs_ReturnsEmptyString()
    {
        Assert.Equal(string.Empty, new ConnectionStringBuilderEx().Build());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad;Key")]
    [InlineData("Bad=Key")]
    [InlineData("Bad\"Key")]
    public void Set_InvalidKey_Throws(string key)
    {
        var builder = new ConnectionStringBuilderEx();

        Assert.ThrowsAny<ArgumentException>(() => builder.Set(key, "value"));
    }

    [Fact]
    public void Set_NullValue_ThrowsArgumentNullException()
    {
        var builder = new ConnectionStringBuilderEx();

        Assert.Throws<ArgumentNullException>(() => builder.Set("Server", null!));
    }

    [Fact]
    public void WithQuotingPolicy_UndefinedValue_ThrowsArgumentOutOfRangeException()
    {
        var builder = new ConnectionStringBuilderEx();

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithQuotingPolicy((ConnectionStringQuotingPolicy)99));
    }
}
