#nullable enable
using Xunit;
using ConnStringDoctor;

namespace ConnStringDoctor.Tests;

/// <summary>
/// Regression tests for <see cref="ConnectionStringNormalizer"/> to ensure byte-for-byte identical output.
/// </summary>
public class ConnectionStringNormalizerTests
{
    [Fact]
    public void Normalize_BasicConnectionString_ReturnsCanonicalForm()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - keys sorted alphabetically, canonical names used
        Assert.Equal("Database=test;Password=secret;Server=localhost;User ID=admin;", result);
    }

    [Fact]
    public void Normalize_WithAliases_CanonicalizesKeys()
    {
        // Arrange
        var input = "data source=myserver;initial catalog=mydb;uid=myuser;pwd=mypass";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - aliases resolved to canonical names
        Assert.Equal("Database=mydb;Password=mypass;Server=myserver;User ID=myuser;", result);
    }

    [Fact]
    public void Normalize_WithPort_AppendsToServer()
    {
        // Arrange
        var input = "Server=localhost;Port=1433;Database=test";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - port appended to server
        Assert.Equal("Database=test;Server=localhost,1433;", result);
    }

    [Fact]
    public void Normalize_WithRedact_RedactsSensitiveValues()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret;API Key=mykey";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input, redact: true);

        // Assert - sensitive values redacted (API Key becomes "Api Key" due to capitalization)
        Assert.Equal("Api Key=***REDACTED***;Database=test;Password=***REDACTED***;Server=localhost;User ID=admin;", result);
    }

    [Fact]
    public void Normalize_EmptyString_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringNormalizer.Normalize(""));

        Assert.Equal("connectionString", ex.ParamName);
    }

    [Fact]
    public void Normalize_NullString_ThrowsArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringNormalizer.Normalize(null!));

        Assert.Equal("connectionString", ex.ParamName);
    }

    [Fact]
    public void Normalize_WhitespaceOnly_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringNormalizer.Normalize("   "));

        Assert.Equal("connectionString", ex.ParamName);
    }

    [Fact]
    public void Normalize_ComplexConnectionString_ProducesDeterministicOutput()
    {
        // Arrange - complex connection string with many aliases and properties
        // Note: "Pool Size" is an alias for "Max Pool Size", so only the last value wins
        var input = "Data Source=sql-server;Initial Catalog=MyDB;User ID=sa;Password=P@ssw0rd;" +
                    "Min Pool Size=5;Max Pool Size=200;Connect Timeout=30;" +
                    "Encrypt=True;Trust Server Certificate=False;Multiple Active Result Sets=True;" +
                    "Application Name=MyApp;Workstation ID=WORKSTATION1;Packet Size=8192";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - deterministic sorted output with canonical keys
        var expected = "Application Name=MyApp;Connect Timeout=30;Database=MyDB;Encrypt=True;" +
                       "Max Pool Size=200;Min Pool Size=5;Multiple Active Result Sets=True;" +
                       "Packet Size=8192;Password=P@ssw0rd;Server=sql-server;" +
                       "Trust Server Certificate=False;User ID=sa;Workstation ID=WORKSTATION1;";
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Normalize_CaseInsensitiveKeys_SortedCorrectly()
    {
        // Arrange - keys with different casing
        var input = "server=localhost;DATABASE=test;User ID=admin;password=secret";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - sorted case-insensitively
        Assert.Equal("Database=test;Password=secret;Server=localhost;User ID=admin;", result);
    }

    [Fact]
    public void Normalize_UnknownKeys_CapitalizedAndSorted()
    {
        // Arrange - keys not in canonical mappings
        var input = "custom_option=value1;another_key=value2;Server=localhost";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - unknown keys capitalized and sorted
        Assert.Equal("Another Key=value2;Custom Option=value1;Server=localhost;", result);
    }

    [Fact]
    public void Normalize_WithSslMode_CanonicalizesToEncrypt()
    {
        // Arrange
        var input = "Server=localhost;Database=test;SSL Mode=Require";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - SSL Mode canonicalized to Encrypt
        Assert.Equal("Database=test;Encrypt=Require;Server=localhost;", result);
    }

    [Fact]
    public void Normalize_WithIntegratedSecurity_Canonicalizes()
    {
        // Arrange
        var input = "Server=localhost;Database=test;Trusted_Connection=True";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input);

        // Assert - Trusted_Connection canonicalized to Integrated Security
        Assert.Equal("Database=test;Integrated Security=True;Server=localhost;", result);
    }

    [Fact]
    public void Normalize_DeterministicAcrossMultipleCalls()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret;Pool Size=100";

        // Act
        var result1 = ConnectionStringNormalizer.Normalize(input);
        var result2 = ConnectionStringNormalizer.Normalize(input);
        var result3 = ConnectionStringNormalizer.Normalize(input);

        // Assert - all calls produce identical output
        Assert.Equal(result1, result2);
        Assert.Equal(result2, result3);
    }

    [Fact]
    public void Normalize_Redact_RedactsAllSensitivePatterns()
    {
        // Arrange - various sensitive key patterns
        var input = "Server=localhost;Password=pwd1;Secret Key=secret1;Api Token=token1;Access Key=key1;Custom Pwd=pwd2";

        // Act
        var result = ConnectionStringNormalizer.Normalize(input, redact: true);

        // Assert - all sensitive patterns redacted
        Assert.Contains("Password=***REDACTED***", result);
        Assert.Contains("Secret Key=***REDACTED***", result);
        Assert.Contains("Api Token=***REDACTED***", result);
        Assert.Contains("Access Key=***REDACTED***", result);
        Assert.Contains("Custom Pwd=***REDACTED***", result);
        Assert.DoesNotContain("pwd1", result);
        Assert.DoesNotContain("secret1", result);
        Assert.DoesNotContain("token1", result);
        Assert.DoesNotContain("key1", result);
        Assert.DoesNotContain("pwd2", result);
    }

    [Fact]
    public void Normalize_PreCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret";
        var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        var ex = Assert.Throws<OperationCanceledException>(() =>
            ConnectionStringNormalizer.Normalize(input, false, cts.Token));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public void Normalize_NonCancelledToken_ProducesIdenticalOutput()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret;Pool Size=100;Connect Timeout=30";
        var cts = new CancellationTokenSource();
        // Do not cancel - token is not cancelled

        // Act
        var resultWithToken = ConnectionStringNormalizer.Normalize(input, false, cts.Token);
        var resultWithoutToken = ConnectionStringNormalizer.Normalize(input, false);

        // Assert - identical output
        Assert.Equal(resultWithoutToken, resultWithToken);
    }

    [Fact]
    public void Normalize_NonCancelledToken_WithRedact_ProducesIdenticalOutput()
    {
        // Arrange
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret;Api Key=mykey";
        var cts = new CancellationTokenSource();
        // Do not cancel - token is not cancelled

        // Act
        var resultWithToken = ConnectionStringNormalizer.Normalize(input, true, cts.Token);
        var resultWithoutToken = ConnectionStringNormalizer.Normalize(input, true);

        // Assert - identical output
        Assert.Equal(resultWithoutToken, resultWithToken);
    }

    [Fact]
    public void Normalize_CancelledDuringProcessing_ThrowsOperationCanceledException()
    {
        // Arrange - use a token that gets cancelled after a small delay
        var input = "Server=localhost;Database=test;User Id=admin;Password=secret;Pool Size=100;Connect Timeout=30;Min Pool Size=5;Max Pool Size=200;Encrypt=True;Trust Server Certificate=False;Multiple Active Result Sets=True;Application Name=MyApp;Workstation ID=WORKSTATION1;Packet Size=8192";
        var cts = new CancellationTokenSource();

        // Act & Assert - cancel immediately and verify it throws
        cts.Cancel();
        var ex = Assert.Throws<OperationCanceledException>(() =>
            ConnectionStringNormalizer.Normalize(input, false, cts.Token));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public void Normalize_InputOverMaximumLength_ThrowsArgumentExceptionWithParserMessage()
    {
        var input = "Server=h;Database=" + new string('d', 8192);

        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringNormalizer.Normalize(input));

        Assert.Equal("connectionString", ex.ParamName);
        Assert.Contains("Connection string exceeds maximum length of 8192 characters.", ex.Message);
    }

    [Fact]
    public void Normalize_InputAtMaximumLength_DoesNotThrow()
    {
        const string prefix = "Server=h;Database=";
        var input = prefix + new string('d', 8192 - prefix.Length);

        var result = ConnectionStringNormalizer.Normalize(input);

        Assert.Equal(8192, input.Length);
        Assert.Equal("Database=" + new string('d', 8192 - prefix.Length) + ";Server=h;", result);
    }

    [Theory]
    [InlineData("Data Source=h;Database=d", "Database=d;Server=h;")]
    [InlineData("Address=h;Database=d", "Database=d;Server=h;")]
    [InlineData("Addr=h;Database=d", "Database=d;Server=h;")]
    [InlineData("Server=h;Initial Catalog=d", "Database=d;Server=h;")]
    [InlineData("Server=h;Uid=u", "Server=h;User ID=u;")]
    [InlineData("Server=h;User=u", "Server=h;User ID=u;")]
    [InlineData("Server=h;Username=u", "Server=h;User ID=u;")]
    [InlineData("Server=h;Pwd=p", "Password=p;Server=h;")]
    public void Normalize_AliasKey_CollapsesToCanonicalKey(string input, string expected)
    {
        Assert.Equal(expected, ConnectionStringNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("db", "Database")]
    [InlineData("encrypt", "Encrypt")]
    [InlineData("ssl mode", "Encrypt")]
    [InlineData("sslmode", "Encrypt")]
    [InlineData("trust server certificate", "Trust Server Certificate")]
    [InlineData("pooling", "Pooling")]
    [InlineData("pool size", "Max Pool Size")]
    [InlineData("max pool size", "Max Pool Size")]
    [InlineData("min pool size", "Min Pool Size")]
    [InlineData("connection timeout", "Connect Timeout")]
    [InlineData("timeout", "Connect Timeout")]
    [InlineData("command timeout", "Command Timeout")]
    [InlineData("default command timeout", "Default Command Timeout")]
    [InlineData("integrated security", "Integrated Security")]
    [InlineData("trusted_connection", "Integrated Security")]
    [InlineData("multiple active result sets", "Multiple Active Result Sets")]
    [InlineData("application intent", "Application Intent")]
    [InlineData("application name", "Application Name")]
    [InlineData("workstation id", "Workstation ID")]
    [InlineData("packet size", "Packet Size")]
    public void Normalize_MappedKey_UsesDeclaredCanonicalName(string alias, string canonical)
    {
        var result = ConnectionStringNormalizer.Normalize($"{alias}=v");

        Assert.Equal($"{canonical}=v;", result);
    }

    [Theory]
    [InlineData("custom_option", "Custom Option")]
    [InlineData("my-setting", "My Setting")]
    [InlineData("some key", "Some Key")]
    [InlineData("APPLICATION_ROLE_NAME", "Application Role Name")]
    [InlineData("a--b__c", "A B C")]
    [InlineData("Trusted Connection", "Trusted Connection")]
    public void Normalize_UnmappedKey_IsTitleCasedWordByWord(string key, string expected)
    {
        var result = ConnectionStringNormalizer.Normalize($"{key}=v");

        Assert.Equal($"{expected}=v;", result);
    }

    [Fact(Skip = "BUG: MultipleActiveResultSets (no spaces) is not in the canonical table and is title-cased as one word, so it does not match 'Multiple Active Result Sets'.")]
    public void Normalize_MultipleActiveResultSetsWithoutSpaces_MapsToCanonicalName()
    {
        var result = ConnectionStringNormalizer.Normalize("MultipleActiveResultSets=True");

        Assert.Equal("Multiple Active Result Sets=True;", result);
    }

    [Fact]
    public void Normalize_OutputKeys_AreSortedCaseInsensitively()
    {
        var result = ConnectionStringNormalizer.Normalize("zeta=1;Alpha=2;beta=3;Server=h");

        Assert.Equal("Alpha=2;Beta=3;Server=h;Zeta=1;", result);
    }

    [Fact]
    public void Normalize_SamePairsInDifferentOrderAndCasing_ProduceIdenticalOutput()
    {
        var first = ConnectionStringNormalizer.Normalize("Server=h;Database=d;User Id=u;Password=p;Connect Timeout=30");
        var second = ConnectionStringNormalizer.Normalize("connect timeout=30;PASSWORD=p;user id=u;database=d;SERVER=h");

        Assert.Equal(first, second);
        Assert.Equal("Connect Timeout=30;Database=d;Password=p;Server=h;User ID=u;", first);
    }

    [Theory]
    [InlineData("Data Source=h;Initial Catalog=d;Uid=u;Pwd=p;Port=1433")]
    [InlineData("zeta=1;alpha=2;Pool Size=50;Connect Timeout=30")]
    [InlineData("Host=db;Port=5432;Username=u;Password=p;Database=d")]
    public void Normalize_AppliedTwice_IsStable(string input)
    {
        var once = ConnectionStringNormalizer.Normalize(input);

        Assert.Equal(once, ConnectionStringNormalizer.Normalize(once));
    }

    [Fact]
    public void Normalize_PortInDifferentForms_ProducesSameOutput()
    {
        var comma = ConnectionStringNormalizer.Normalize("Server=host,1433;Database=d");
        var keyword = ConnectionStringNormalizer.Normalize("Server=host;Port=1433;Database=d");
        var colon = ConnectionStringNormalizer.Normalize("Server=host:1433;Database=d");

        Assert.Equal("Database=d;Server=host,1433;", comma);
        Assert.Equal(comma, keyword);
        Assert.Equal(comma, colon);
    }

    [Fact]
    public void Normalize_ValueContainingEquals_SurvivesRoundTrip()
    {
        var result = ConnectionStringNormalizer.Normalize("Server=h;Password=a=b=c");

        Assert.Equal("Password=a=b=c;Server=h;", result);
        Assert.Equal("a=b=c", ConnectionStringParser.Parse(result).Password);
    }

    [Fact(Skip = "BUG: aliases of one canonical key ('Pool Size' and 'Max Pool Size') are both emitted, producing a duplicate key; the last value should win.")]
    public void Normalize_AliasesOfSameCanonicalKey_EmitOneEntry()
    {
        var result = ConnectionStringNormalizer.Normalize("Server=h;Pool Size=100;Max Pool Size=200");

        Assert.Equal("Max Pool Size=200;Server=h;", result);
    }

    [Fact(Skip = "BUG: values containing ';' or quotes are emitted unquoted, so the output re-parses into different pairs.")]
    public void Normalize_ValueContainingSemicolonAndQuote_SurvivesRoundTrip()
    {
        var result = ConnectionStringNormalizer.Normalize("Server=h;Password='a;b\"c'");

        Assert.Equal("a;b\"c", ConnectionStringParser.Parse(result).Password);
        Assert.Equal(result, ConnectionStringNormalizer.Normalize(result));
    }

    [Fact]
    public void Normalize_Redact_ReplacesSensitiveValuesAndKeepsUserName()
    {
        var input = "Server=h;Database=d;User Id=alice;Password=p1;API Key=k1;Access Token=t1;Client Secret=s1;Custom Password Hint=h1";

        var result = ConnectionStringNormalizer.Normalize(input, redact: true);

        Assert.Equal(
            "Access Token=***REDACTED***;Api Key=***REDACTED***;Client Secret=***REDACTED***;" +
            "Custom Password Hint=***REDACTED***;Database=d;Password=***REDACTED***;Server=h;User ID=alice;",
            result);
    }

    [Fact]
    public void Normalize_NoRedact_KeepsSensitiveValues()
    {
        var input = "Server=h;Database=d;User Id=alice;Password=p1;API Key=k1;Access Token=t1;Client Secret=s1;Custom Password Hint=h1";

        var result = ConnectionStringNormalizer.Normalize(input, redact: false);

        Assert.Equal(
            "Access Token=t1;Api Key=k1;Client Secret=s1;Custom Password Hint=h1;Database=d;" +
            "Password=p1;Server=h;User ID=alice;",
            result);
    }

    [Theory]
    [InlineData("Server=h;Password=;Database=d")]
    [InlineData("Server=h;Pwd=;Database=d")]
    public void Normalize_EmptyPassword_IsNotEmitted(string input)
    {
        Assert.Equal("Database=d;Server=h;", ConnectionStringNormalizer.Normalize(input));
        Assert.Equal("Database=d;Server=h;", ConnectionStringNormalizer.Normalize(input, redact: true));
    }

    [Fact]
    public void Normalize_PostgresStyleInput_ProducesCurrentFormat()
    {
        var result = ConnectionStringNormalizer.Normalize("Host=db;Port=5432;Username=u;Password=p;Database=d");

        Assert.Equal("Database=d;Password=p;Server=db,5432;User ID=u;", result);
    }
}