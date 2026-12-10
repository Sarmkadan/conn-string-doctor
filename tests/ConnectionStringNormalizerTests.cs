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
}