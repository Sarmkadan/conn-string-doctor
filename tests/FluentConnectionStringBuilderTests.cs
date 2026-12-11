using Xunit;

namespace ConnStringDoctor.Tests;

public class FluentConnectionStringBuilderTests
{
    // ---------- SQL Server ----------

    [Fact]
    public void SqlServer_HostAndPortWithCredentials_EmitsExactString()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("localhost", 1433)
            .WithDatabase("db")
            .WithCredentials("u", "p")
            .Build();

        Assert.Equal("Server=localhost,1433;Database=db;User Id=u;Password=p;Encrypt=True;TrustServerCertificate=False", result);
    }

    [Fact]
    public void SqlServer_HostWithoutPort_EmitsServerWithoutComma()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("localhost")
            .Build();

        Assert.StartsWith("Server=localhost;", result);
        Assert.DoesNotContain("Server=localhost,", result);
    }

    [Fact]
    public void SqlServer_AllTypedSettings_EmitsExactStringInFixedOrder()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h", 1433)
            .WithDatabase("d")
            .WithCredentials("u", "p")
            .WithSsl(false)
            .WithPooling(1, 10)
            .WithTimeout(30)
            .WithOption("Application Name", "App")
            .Build();

        Assert.Equal(
            "Server=h,1433;Database=d;User Id=u;Password=p;Encrypt=False;Pooling=True;Min Pool Size=1;Max Pool Size=10;Connection Timeout=30;Application Name=App",
            result);
    }

    [Fact]
    public void SqlServer_WithIntegratedSecurity_EmitsIntegratedSecurityTrue()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithDatabase("d")
            .WithIntegratedSecurity()
            .Build();

        Assert.Equal("Server=h;Database=d;Integrated Security=True;Encrypt=True;TrustServerCertificate=False", result);
    }

    [Fact]
    public void SqlServer_CredentialsAfterIntegratedSecurity_ReplacesIntegratedSecurity()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithIntegratedSecurity()
            .WithCredentials("u", "p")
            .Build();

        Assert.DoesNotContain("Integrated Security", result);
        Assert.Contains("User Id=u;Password=p", result);
    }

    [Fact]
    public void SqlServer_IntegratedSecurityAfterCredentials_ClearsCredentials()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithCredentials("u", "p")
            .WithIntegratedSecurity()
            .Build();

        Assert.Contains("Integrated Security=True", result);
        Assert.DoesNotContain("User Id", result);
        Assert.DoesNotContain("Password", result);
    }

    [Fact]
    public void SqlServer_SslDefault_EmitsEncryptTrue()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").Build();

        Assert.Contains(";Encrypt=True;TrustServerCertificate=False", result);
    }

    [Fact]
    public void SqlServer_SslFalse_EmitsEncryptFalseOnly()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithSsl(false).Build();

        Assert.Contains(";Encrypt=False", result);
        Assert.DoesNotContain("TrustServerCertificate", result);
    }

    [Fact]
    public void SqlServer_PoolingMinMax_EmitsPoolingKeywords()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithPooling(5, 50).Build();

        Assert.Contains(";Pooling=True;Min Pool Size=5;Max Pool Size=50", result);
    }

    [Fact]
    public void SqlServer_PoolingMinEqualsMax_IsAccepted()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithPooling(0, 0).Build();

        Assert.Contains(";Pooling=True;Min Pool Size=0;Max Pool Size=0", result);
    }

    [Fact]
    public void SqlServer_TimeoutPositive_EmitsConnectionTimeout()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithTimeout(1).Build();

        Assert.Contains(";Connection Timeout=1", result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void SqlServer_NonPositiveTimeout_ThrowsArgumentException(int seconds)
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithTimeout(seconds));
    }

    [Fact]
    public void SqlServer_NegativeMinPool_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithPooling(-1, 10));
    }

    [Fact]
    public void SqlServer_MinGreaterThanMax_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithPooling(100, 50));
    }

    [Fact]
    public void SqlServer_NegativeMaxWithZeroMin_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithPooling(0, -1));
    }

    [Fact(Skip = "BUG: host needing quotes with a port is emitted as Server=\"srv;x\",1433 (quote closes before the port) instead of Server=\"srv;x,1433\"")]
    public void SqlServer_HostWithSemicolonAndPort_EmitsQuotedHostAndPortInsideQuotes()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("srv;x", 1433)
            .Build();

        Assert.StartsWith("Server=\"srv;x,1433\";", result);
    }

    // ---------- PostgreSQL ----------

    [Fact]
    public void PostgreSql_HostAndPortWithCredentials_EmitsExactString()
    {
        var result = FluentConnectionStringBuilder.For("postgresql")
            .WithHost("localhost", 5432)
            .WithDatabase("db")
            .WithCredentials("u", "p")
            .Build();

        Assert.Equal("Host=localhost;Port=5432;Database=db;Username=u;Password=p;SSL Mode=Require", result);
    }

    [Fact]
    public void PostgreSql_HostWithoutPort_OmitsPortKey()
    {
        var result = FluentConnectionStringBuilder.For("postgresql").WithHost("localhost").Build();

        Assert.Equal("Host=localhost;SSL Mode=Require", result);
    }

    [Fact]
    public void PostgreSql_AllTypedSettings_EmitsExactStringInFixedOrder()
    {
        var result = FluentConnectionStringBuilder.For("postgresql")
            .WithHost("h", 5432)
            .WithDatabase("d")
            .WithCredentials("u", "p")
            .WithSsl(false)
            .WithPooling(1, 10)
            .WithTimeout(30)
            .WithOption("Application Name", "App")
            .Build();

        Assert.Equal(
            "Host=h;Port=5432;Database=d;Username=u;Password=p;SSL Mode=Disable;Minimum Pool Size=1;Maximum Pool Size=10;Timeout=30;Application Name=App",
            result);
    }

    [Fact]
    public void PostgreSql_WithIntegratedSecurity_EmitsLowercaseTrue()
    {
        var result = FluentConnectionStringBuilder.For("postgresql")
            .WithHost("h")
            .WithDatabase("d")
            .WithIntegratedSecurity()
            .Build();

        Assert.Equal("Host=h;Database=d;Integrated Security=true;SSL Mode=Require", result);
    }

    [Fact]
    public void PostgreSql_SslTrueAndFalse_EmitSslModeRequireAndDisable()
    {
        var required = FluentConnectionStringBuilder.For("postgresql").WithHost("h").WithSsl(true).Build();
        var disabled = FluentConnectionStringBuilder.For("postgresql").WithHost("h").WithSsl(false).Build();

        Assert.Contains(";SSL Mode=Require", required);
        Assert.Contains(";SSL Mode=Disable", disabled);
    }

    [Fact]
    public void PostgreSql_PoolingMinMax_EmitsMinimumAndMaximumPoolSize()
    {
        var result = FluentConnectionStringBuilder.For("postgresql").WithHost("h").WithPooling(2, 20).Build();

        Assert.Contains(";Minimum Pool Size=2;Maximum Pool Size=20", result);
    }

    [Fact]
    public void PostgreSql_WithTimeout_EmitsTimeoutKeyNotConnectionTimeout()
    {
        var result = FluentConnectionStringBuilder.For("postgresql").WithHost("h").WithTimeout(15).Build();

        Assert.Contains(";Timeout=15", result);
        Assert.DoesNotContain("Connection Timeout", result);
    }

    // ---------- MySQL ----------

    [Fact]
    public void MySql_HostAndPortWithCredentials_EmitsExactString()
    {
        var result = FluentConnectionStringBuilder.For("mysql")
            .WithHost("localhost", 3306)
            .WithDatabase("db")
            .WithCredentials("u", "p")
            .Build();

        Assert.Equal("Server=localhost;Port=3306;Database=db;Uid=u;Pwd=p;SslMode=Required", result);
    }

    [Fact]
    public void MySql_AllTypedSettings_EmitsExactStringInFixedOrder()
    {
        var result = FluentConnectionStringBuilder.For("mysql")
            .WithHost("h", 3306)
            .WithDatabase("d")
            .WithCredentials("u", "p")
            .WithSsl(false)
            .WithPooling(1, 10)
            .WithTimeout(30)
            .WithOption("Application Name", "App")
            .Build();

        Assert.Equal(
            "Server=h;Port=3306;Database=d;Uid=u;Pwd=p;SslMode=None;Pooling=true;Minimum Pool Size=1;Maximum Pool Size=10;Connection Timeout=30;Application Name=App",
            result);
    }

    [Fact]
    public void MySql_WithIntegratedSecurity_EmitsIntegratedSecurityWithoutSpace()
    {
        var result = FluentConnectionStringBuilder.For("mysql")
            .WithHost("h")
            .WithDatabase("d")
            .WithIntegratedSecurity()
            .Build();

        Assert.Equal("Server=h;Database=d;IntegratedSecurity=true;SslMode=Required", result);
    }

    [Fact]
    public void MySql_SslTrueAndFalse_EmitSslModeRequiredAndNone()
    {
        var required = FluentConnectionStringBuilder.For("mysql").WithHost("h").WithSsl(true).Build();
        var disabled = FluentConnectionStringBuilder.For("mysql").WithHost("h").WithSsl(false).Build();

        Assert.Contains(";SslMode=Required", required);
        Assert.Contains(";SslMode=None", disabled);
    }

    [Fact]
    public void MySql_PoolingMinMax_EmitsPoolingTrueAndPoolSizes()
    {
        var result = FluentConnectionStringBuilder.For("mysql").WithHost("h").WithPooling(3, 30).Build();

        Assert.Contains(";Pooling=true;Minimum Pool Size=3;Maximum Pool Size=30", result);
    }

    // ---------- SQLite ----------

    [Fact]
    public void Sqlite_DatabasePathOnly_EmitsDataSource()
    {
        var result = FluentConnectionStringBuilder.For("sqlite").WithDatabase("/data/app.db").Build();

        Assert.Equal("Data Source=/data/app.db", result);
    }

    [Fact]
    public void Sqlite_TimeoutWithDatabase_EmitsDefaultTimeout()
    {
        var result = FluentConnectionStringBuilder.For("sqlite").WithDatabase("app.db").WithTimeout(30).Build();

        Assert.Equal("Data Source=app.db;Default Timeout=30", result);
    }

    [Fact]
    public void Sqlite_TimeoutOnlyWithoutDatabase_EmitsDefaultTimeout()
    {
        var result = FluentConnectionStringBuilder.For("sqlite").WithTimeout(30).Build();

        Assert.Equal("Default Timeout=30", result);
    }

    [Fact]
    public void Sqlite_NoDatabaseNoOptions_ThrowsInvalidOperationException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlite");

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void Sqlite_IntegratedSecurityOnly_ThrowsInvalidOperationException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlite").WithIntegratedSecurity();

        Assert.Throws<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void Sqlite_IntegratedSecurityWithDatabase_IsSilentlyDropped()
    {
        var result = FluentConnectionStringBuilder.For("sqlite")
            .WithDatabase("app.db")
            .WithIntegratedSecurity()
            .Build();

        Assert.Equal("Data Source=app.db", result);
    }

    [Fact]
    public void Sqlite_HostPortAndCredentials_AreSilentlyDropped()
    {
        var result = FluentConnectionStringBuilder.For("sqlite")
            .WithHost("h", 1433)
            .WithDatabase("app.db")
            .WithCredentials("u", "p")
            .Build();

        Assert.Equal("Data Source=app.db", result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sqlite_SslSetting_EmitsNoSslKeyword(bool required)
    {
        var result = FluentConnectionStringBuilder.For("sqlite")
            .WithDatabase("app.db")
            .WithSsl(required)
            .Build();

        Assert.Equal("Data Source=app.db", result);
    }

    [Fact]
    public void Sqlite_PoolingSetting_EmitsNoPoolingKeyword()
    {
        var result = FluentConnectionStringBuilder.For("sqlite")
            .WithDatabase("app.db")
            .WithPooling(1, 5)
            .Build();

        Assert.Equal("Data Source=app.db", result);
    }

    // ---------- Generic ----------

    [Fact]
    public void Generic_HostPortCredentialsAndDefaultSsl_EmitsLowercaseKeys()
    {
        var result = FluentConnectionStringBuilder.For("customdb")
            .WithHost("localhost", 9999)
            .WithDatabase("mydb")
            .WithCredentials("user", "pass")
            .Build();

        Assert.Equal("host=localhost;port=9999;database=mydb;user=user;password=pass;ssl=true", result);
    }

    [Fact]
    public void Generic_AllTypedSettings_EmitsExactStringInFixedOrder()
    {
        var result = FluentConnectionStringBuilder.For("customdb")
            .WithHost("h", 1)
            .WithDatabase("d")
            .WithCredentials("u", "p")
            .WithSsl(false)
            .WithPooling(1, 10)
            .WithTimeout(30)
            .WithOption("Application Name", "App")
            .Build();

        Assert.Equal(
            "host=h;port=1;database=d;user=u;password=p;ssl=false;pooling_min=1;pooling_max=10;timeout=30;Application Name=App",
            result);
    }

    [Fact]
    public void Generic_WithIntegratedSecurity_EmitsIntegratedSecurityKey()
    {
        var result = FluentConnectionStringBuilder.For("customdb")
            .WithHost("h")
            .WithDatabase("d")
            .WithIntegratedSecurity()
            .Build();

        Assert.Equal("host=h;database=d;integrated_security=true;ssl=true", result);
    }

    [Fact]
    public void Generic_PoolingSetting_EmitsPoolingMinAndMaxKeys()
    {
        var result = FluentConnectionStringBuilder.For("customdb").WithHost("h").WithPooling(2, 8).Build();

        Assert.Contains(";pooling_min=2;pooling_max=8", result);
    }

    [Fact]
    public void Generic_NoHostOrDatabase_EmitsOnlySsl()
    {
        var result = FluentConnectionStringBuilder.For("customdb").Build();

        Assert.Equal("ssl=true", result);
    }

    // ---------- Provider name handling ----------

    [Theory]
    [InlineData("SQLSERVER")]
    [InlineData("sqlclient")]
    [InlineData("  sqlserver  ")]
    public void ProviderName_SqlServerAliasesAndCase_UseSqlServerSyntax(string provider)
    {
        var result = FluentConnectionStringBuilder.For(provider).WithHost("h").WithSsl(false).Build();

        Assert.Equal("Server=h;Encrypt=False", result);
    }

    [Theory]
    [InlineData("npgsql")]
    [InlineData("PostgreSQL")]
    public void ProviderName_PostgreSqlAliases_UsePostgreSqlSyntax(string provider)
    {
        var result = FluentConnectionStringBuilder.For(provider).WithHost("h").WithSsl(false).Build();

        Assert.Equal("Host=h;SSL Mode=Disable", result);
    }

    [Theory]
    [InlineData("mysql.data")]
    [InlineData("MySQL")]
    public void ProviderName_MySqlAliases_UseMySqlSyntax(string provider)
    {
        var result = FluentConnectionStringBuilder.For(provider).WithHost("h").WithSsl(false).Build();

        Assert.Equal("Server=h;SslMode=None", result);
    }

    [Theory]
    [InlineData("sqlitepclraw")]
    [InlineData("SQLite")]
    public void ProviderName_SqliteAliases_UseSqliteSyntax(string provider)
    {
        var result = FluentConnectionStringBuilder.For(provider).WithDatabase("app.db").Build();

        Assert.Equal("Data Source=app.db", result);
    }

    // ---------- Typed setters and WithOption ----------

    [Fact(Skip = "BUG: WithOption does not override a key set by a typed method; the connection string gets Database twice")]
    public void WithOption_OverridesKeySetByTypedMethod_WhenKeyMatches()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithDatabase("typed")
            .WithOption("Database", "option")
            .Build();

        Assert.Equal("Server=h;Database=option;Encrypt=True;TrustServerCertificate=False", result);
    }

    [Fact]
    public void WithOption_SameKeyExactCasing_LastValueWins()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithOption("Application Name", "First")
            .WithOption("Application Name", "Second")
            .Build();

        Assert.Contains(";Application Name=Second", result);
        Assert.DoesNotContain("First", result);
        Assert.Equal(1, CountOccurrences(result, "Application Name="));
    }

    [Fact(Skip = "BUG: WithOption keys are case-sensitive; differently-cased duplicates are both emitted instead of updating the first")]
    public void WithOption_SameKeyDifferentCasing_UpdatesSingleEntry()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithOption("application name", "First")
            .WithOption("Application Name", "Second")
            .Build();

        Assert.Equal(1, CountOccurrences(result, "application name=", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("First", result);
    }

    [Fact(Skip = "BUG: WithOption accepts keys containing ';' or '=' and emits them unescaped, which corrupts the connection string")]
    public void WithOption_KeyContainingSeparator_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithOption("App;Name", "x"));
        Assert.Throws<ArgumentException>(() => builder.WithOption("App=Name", "x"));
    }

    [Fact]
    public void WithOption_ValueWithSingleQuote_IsQuoted()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithOption("Application Name", "it's")
            .Build();

        Assert.Contains(";Application Name=\"it's\"", result);
    }

    [Fact]
    public void WithOption_ValueWithSurroundingWhitespace_IsTrimmedBeforeEmit()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithOption("Application Name", "  App  ")
            .Build();

        Assert.Contains(";Application Name=App", result);
    }

    [Fact]
    public void WithOption_ValueContainingEquals_IsQuoted()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("h")
            .WithOption("Attach DB Filename", "a=b")
            .Build();

        Assert.Contains(";Attach DB Filename=\"a=b\"", result);
    }

    [Fact]
    public void WithOption_EmptyKeyOrValue_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithOption("", "v"));
        Assert.Throws<ArgumentException>(() => builder.WithOption("k", ""));
        Assert.Throws<ArgumentException>(() => builder.WithOption("k", "   "));
    }

    // ---------- Escape (exercised through Build) ----------

    [Fact]
    public void Escape_ValueWithSemicolon_IsDoubleQuoted()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithDatabase("a;b").Build();

        Assert.Contains("Database=\"a;b\"", result);
    }

    [Fact]
    public void Escape_ValueWithEquals_IsDoubleQuoted()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithDatabase("a=b").Build();

        Assert.Contains("Database=\"a=b\"", result);
    }

    [Fact]
    public void Escape_ValueWithSingleQuote_IsDoubleQuotedWithoutDoubling()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithDatabase("it's").Build();

        Assert.Contains("Database=\"it's\"", result);
    }

    [Fact]
    public void Escape_ValueWithDoubleQuotes_AreDoubledInsideQuotes()
    {
        var result = FluentConnectionStringBuilder.For("sqlserver").WithHost("h").WithDatabase("say \"hi\"").Build();

        Assert.Contains("Database=\"say \"\"hi\"\"\"", result);
    }

    [Fact]
    public void Escape_ValueWithLeadingAndTrailingSpaces_IsDoubleQuoted()
    {
        // WithDatabase trims its input, so this path is reached through a captured state.
        var state = new FluentConnectionStringBuilderState
        {
            Provider = "sqlserver",
            Host = "h",
            Database = " a ",
        };

        var result = FluentConnectionStringBuilder.FromState(state).Build();

        Assert.Contains("Database=\" a \"", result);
    }

    [Fact]
    public void Escape_NullPassword_EmitsEmptyValue()
    {
        var state = new FluentConnectionStringBuilderState
        {
            Provider = "sqlserver",
            Host = "h",
            User = "u",
            Password = null,
        };

        var result = FluentConnectionStringBuilder.FromState(state).Build();

        Assert.Contains(";User Id=u;Password=;", result);
    }

    [Fact]
    public void Escape_EmptyOptionValueFromState_EmitsEmptyValue()
    {
        var state = new FluentConnectionStringBuilderState
        {
            Provider = "sqlserver",
            Host = "h",
            Options = new Dictionary<string, string> { ["Flag"] = string.Empty },
        };

        var result = FluentConnectionStringBuilder.FromState(state).Build();

        Assert.EndsWith(";Flag=", result);
    }

    [Fact]
    public void Escape_NullDatabaseFromState_OmitsDatabaseKey()
    {
        var state = new FluentConnectionStringBuilderState { Provider = "sqlserver", Host = "h", Database = null };

        var result = FluentConnectionStringBuilder.FromState(state).Build();

        Assert.DoesNotContain("Database=", result);
    }

    // ---------- Round trip through ConnectionStringParser ----------

    [Fact]
    public void RoundTrip_SqlServer_ParsesBackToSameValues()
    {
        var connectionString = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("db.local", 1433)
            .WithDatabase("appdb")
            .WithCredentials("svc_user", "Plain-Pw123")
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal("db.local", info.Server);
        Assert.Equal(1433, info.Port);
        Assert.Equal("appdb", info.Database);
        Assert.Equal("svc_user", info.User);
        Assert.Equal("Plain-Pw123", info.Password);
    }

    [Fact]
    public void RoundTrip_PostgreSql_ParsesBackToSameValues()
    {
        var connectionString = FluentConnectionStringBuilder.For("postgresql")
            .WithHost("db.local", 5432)
            .WithDatabase("appdb")
            .WithCredentials("svc_user", "Plain-Pw123")
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal("db.local", info.Server);
        Assert.Equal(5432, info.Port);
        Assert.Equal("appdb", info.Database);
        Assert.Equal("svc_user", info.User);
        Assert.Equal("Plain-Pw123", info.Password);
    }

    [Fact]
    public void RoundTrip_MySql_ParsesBackToSameValues()
    {
        var connectionString = FluentConnectionStringBuilder.For("mysql")
            .WithHost("db.local", 3306)
            .WithDatabase("appdb")
            .WithCredentials("svc_user", "Plain-Pw123")
            .Build();

        var info = ConnectionStringParser.Parse(connectionString);

        Assert.Equal("db.local", info.Server);
        Assert.Equal(3306, info.Port);
        Assert.Equal("appdb", info.Database);
        Assert.Equal("svc_user", info.User);
        Assert.Equal("Plain-Pw123", info.Password);
    }

    // ---------- Argument validation on typed setters ----------

    [Fact]
    public void WithHost_NullOrWhitespace_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver");

        Assert.Throws<ArgumentException>(() => builder.WithHost(null!));
        Assert.Throws<ArgumentException>(() => builder.WithHost("  "));
    }

    [Fact]
    public void For_NullOrWhitespaceProvider_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => FluentConnectionStringBuilder.For(null!));
        Assert.Throws<ArgumentException>(() => FluentConnectionStringBuilder.For("   "));
    }

    [Fact]
    public void WithCredentials_WhitespacePassword_ThrowsArgumentException()
    {
        var builder = FluentConnectionStringBuilder.For("sqlserver").WithHost("h");

        Assert.Throws<ArgumentException>(() => builder.WithCredentials("u", " "));
    }

    [Fact]
    public void CaptureState_ThenFromState_BuildsIdenticalConnectionString()
    {
        var original = FluentConnectionStringBuilder.For("sqlserver")
            .WithHost("localhost", 1433)
            .WithDatabase("testdb")
            .WithCredentials("user", "pass")
            .WithTimeout(30)
            .WithPooling(5, 50)
            .WithOption("CustomOption", "CustomValue");

        var restored = FluentConnectionStringBuilder.FromState(original.CaptureState());

        Assert.Equal(original.Build(), restored.Build());
    }

    private static int CountOccurrences(string text, string value, StringComparison comparison = StringComparison.Ordinal)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, comparison)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
