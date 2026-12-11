using Xunit;
using ConnStringDoctor;

namespace ConnStringDoctor.Tests;

public class ConnectionStringConverterTests
{
    [Fact]
    public void Parse_ValidString_ReturnsParts()
    {
        var cs = "Server=myServer;Database=myDb;";
        var info = ConnectionStringConverter.Parse(cs);
        Assert.Equal("myServer", info.OriginalParts["Server"]);
        Assert.Equal("myDb", info.OriginalParts["Database"]);
    }

    [Fact]
    public void TryParse_ValidString_ReturnsTrue()
    {
        var cs = "Server=myServer;";
        bool success = ConnectionStringConverter.TryParse(cs, out var info);
        Assert.True(success);
        Assert.NotNull(info);
    }

    [Fact]
    public void Convert_SqlServerToPostgres_ConvertsSuccessfully()
    {
        var converter = new ConnectionStringConverter();
        var info = new ConnectionStringConverter.ConnectionStringInfo
        {
            Provider = "sqlserver",
            OriginalParts = new Dictionary<string, string> { { "Server", "myHost" }, { "Database", "myDb" } }
        };

        var result = converter.Convert(info, "postgres");

        Assert.Contains("Host=myHost", result.ConnectionString);
        Assert.Contains("Database=myDb", result.ConnectionString);
    }

    [Fact]
    public void Convert_UnmappedKeys_PopulatedWhenNotMapped()
    {
        var converter = new ConnectionStringConverter();
        var info = new ConnectionStringConverter.ConnectionStringInfo
        {
            Provider = "sqlserver",
            OriginalParts = new Dictionary<string, string> { { "UnknownKey", "Value" } }
        };

        var result = converter.Convert(info, "postgres");

        Assert.NotEmpty(result.UnmappedKeys);
        Assert.Equal("UnknownKey", result.UnmappedKeys[0]);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Convert_NullSource_ThrowsArgumentNullException()
    {
        var converter = new ConnectionStringConverter();
        Assert.Throws<ArgumentNullException>(() => converter.Convert(null!, "postgres"));
    }

    [Fact]
    public void Convert_NullOrEmptyTargetProvider_ThrowsArgumentException()
    {
        var converter = new ConnectionStringConverter();
        var info = new ConnectionStringConverter.ConnectionStringInfo();
        Assert.Throws<ArgumentException>(() => converter.Convert(info, null!));
        Assert.Throws<ArgumentException>(() => converter.Convert(info, ""));
    }

    [Fact]
    public void ConversionResult_WithNullParameters_HandlesGracefully()
    {
        var result = new ConversionResult(null!, null!, null!);

        Assert.Equal(string.Empty, result.ConnectionString);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_SqlServerSameDialectAlias_PassesThroughWithoutUnmappedKeys()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost;Pwd=secret", "mssql");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Server"]);
        Assert.Equal("secret", parts["Pwd"]);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("mssql", "Server=localhost;Database=testdb", "postgres", "Host", "localhost")]
    [InlineData("npgsql", "Host=localhost;Database=testdb", "sqlserver", "Server", "localhost")]
    [InlineData("mariadb", "Server=localhost;Database=testdb", "postgresql", "Host", "localhost")]
    public void Convert_ProviderAliases_ResolveToDialect(string provider, string connectionString, string target, string expectedKey, string expectedValue)
    {
        var result = ConvertFrom(provider, connectionString, target);

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal(expectedValue, parts[expectedKey]);
        Assert.Equal("testdb", parts["Database"]);
        Assert.Empty(result.UnmappedKeys);
    }

    [Fact]
    public void Convert_SqlServerToMySql_MapsKeysCorrectly()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost;Database=testdb;User ID=admin;Password=secret;Port=3306", "mysql");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Server"]);
        Assert.Equal("testdb", parts["Database"]);
        Assert.Equal("admin", parts["Uid"]);
        Assert.Equal("secret", parts["Password"]);
        Assert.Equal("3306", parts["Port"]);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_MySqlToSqlServer_JoinsPortIntoServer()
    {
        var result = ConvertFrom("mysql", "Server=localhost;Database=testdb;Uid=admin;Password=secret;Port=3306", "sqlserver");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost,3306", parts["Server"]);
        Assert.Equal("admin", parts["User ID"]);
        Assert.False(parts.ContainsKey("Port"));
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_SqliteToGeneric_PassesThrough()
    {
        var result = ConvertFrom("sqlite", "Data Source=/path/to/db;Mode=ReadWrite", "generic");

        Assert.Equal("Data Source=/path/to/db;Mode=ReadWrite", result.ConnectionString);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_WithUnknownKey_ReportsUnmappedAndWarning()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost;Database=testdb;Mode=ReadWrite", "postgres");

        Assert.Single(result.UnmappedKeys);
        Assert.Equal("Mode", result.UnmappedKeys[0], ignoreCase: true);
        Assert.Single(result.Warnings);
        Assert.Contains("Mode", result.Warnings[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Convert_WithCommonKeywords_UsesAliasMappings()
    {
        var result = ConvertFrom("sqlserver", "Data Source=localhost;Initial Catalog=testdb;User=admin;Pwd=secret", "postgres");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Host"]);
        Assert.Equal("testdb", parts["Database"]);
        Assert.Equal("admin", parts["Username"]);
        Assert.Equal("secret", parts["Password"]);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_SqlServerPortInServer_SplitsIntoHostAndPortForPostgres()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost,5432;Database=test;User ID=admin;Password=secret", "postgres");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Host"]);
        Assert.Equal("5432", parts["Port"]);
        Assert.False(parts.ContainsKey("Server"));
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_SqlServerPortInServer_SplitsIntoServerAndPortForMySql()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost,5432;Database=test", "mysql");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Server"]);
        Assert.Equal("5432", parts["Port"]);
    }

    [Fact]
    public void Convert_PostgresHostAndPort_JoinsIntoServerForSqlServer()
    {
        var result = ConvertFrom("postgres", "Host=db.example.com;Port=5433;Database=app", "sqlserver");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("db.example.com,5433", parts["Server"]);
        Assert.False(parts.ContainsKey("Port"));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_IPv6HostAndPort_BracketsHostForSqlServer()
    {
        var result = ConvertFrom("postgres", "Host=::1;Port=1433", "sqlserver");

        Assert.Equal("[::1],1433", PartsOf(result.ConnectionString)["Server"]);
    }

    [Fact]
    public void Convert_SqlServerInstanceName_DropsInstanceWithWarning()
    {
        var result = ConvertFrom("sqlserver", @"Server=dbhost\SQLEXPRESS;Database=test", "postgres");

        Assert.Equal("dbhost", PartsOf(result.ConnectionString)["Host"]);
        Assert.Single(result.Warnings);
        Assert.Contains("SQLEXPRESS", result.Warnings[0]);
    }

    [Fact]
    public void Convert_SqlServerPortConflictsWithPortKey_KeepsExplicitPortAndWarns()
    {
        var result = ConvertFrom("sqlserver", "Server=localhost,5432;Port=1433", "postgres");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("localhost", parts["Host"]);
        Assert.Equal("1433", parts["Port"]);
        Assert.Single(result.Warnings);
    }

    [Theory]
    [InlineData("Encrypt=False", "Disable")]
    [InlineData("Encrypt=True", "VerifyFull")]
    [InlineData("Encrypt=True;Trust Server Certificate=False", "VerifyFull")]
    [InlineData("Encrypt=True;Trust Server Certificate=True", "Require")]
    [InlineData("Encrypt=Optional", "Prefer")]
    [InlineData("Encrypt=Strict", "VerifyFull")]
    [InlineData("Trust Server Certificate=True", "Require")]
    public void Convert_SqlServerEncryptToPostgres_TranslatesSslMode(string encryption, string expectedSslMode)
    {
        var result = ConvertFrom("sqlserver", $"Server=localhost;{encryption}", "postgres");

        Assert.Equal(expectedSslMode, PartsOf(result.ConnectionString)["SSL Mode"]);
    }

    [Theory]
    [InlineData("disable", "False", null)]
    [InlineData("prefer", "Optional", null)]
    [InlineData("require", "True", "True")]
    [InlineData("verifyfull", "True", null)]
    public void Convert_PostgresSslModeToSqlServer_TranslatesEncrypt(string sslMode, string expectedEncrypt, string? expectedTrust)
    {
        var result = ConvertFrom("postgres", $"Host=localhost;SSL Mode={sslMode}", "sqlserver");

        var parts = PartsOf(result.ConnectionString);
        Assert.Equal(expectedEncrypt, parts["Encrypt"]);
        Assert.Equal(expectedTrust, parts.TryGetValue("Trust Server Certificate", out var trust) ? trust : null);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Encrypt=False", "SslMode", "None")]
    [InlineData("Encrypt=Optional", "SslMode", "Preferred")]
    [InlineData("Encrypt=True", "SslMode", "VerifyFull")]
    [InlineData("Encrypt=True;Trust Server Certificate=True", "SslMode", "Required")]
    public void Convert_SqlServerEncryptToMySql_TranslatesSslMode(string encryption, string expectedKey, string expectedValue)
    {
        var result = ConvertFrom("sqlserver", $"Server=localhost;{encryption}", "mysql");

        Assert.Equal(expectedValue, PartsOf(result.ConnectionString)[expectedKey]);
    }

    [Theory]
    [InlineData("None", "Encrypt", "False")]
    [InlineData("Preferred", "Encrypt", "Optional")]
    [InlineData("Required", "Encrypt", "True")]
    [InlineData("VerifyFull", "Encrypt", "True")]
    public void Convert_MySqlSslModeToSqlServer_TranslatesEncrypt(string sslMode, string expectedKey, string expectedValue)
    {
        var result = ConvertFrom("mysql", $"Server=localhost;SslMode={sslMode}", "sqlserver");

        Assert.Equal(expectedValue, PartsOf(result.ConnectionString)[expectedKey]);
    }

    [Theory]
    [InlineData("postgres", "SSL Mode=Disable", "mysql", "SslMode", "None")]
    [InlineData("postgres", "SSL Mode=Prefer", "mysql", "SslMode", "Preferred")]
    [InlineData("postgres", "SSL Mode=Require", "mysql", "SslMode", "Required")]
    [InlineData("postgres", "SSL Mode=VerifyCA", "mysql", "SslMode", "VerifyCA")]
    [InlineData("postgres", "SSL Mode=VerifyFull", "mysql", "SslMode", "VerifyFull")]
    [InlineData("mysql", "SslMode=None", "postgres", "SSL Mode", "Disable")]
    [InlineData("mysql", "SslMode=Preferred", "postgres", "SSL Mode", "Prefer")]
    [InlineData("mysql", "SslMode=Required", "postgres", "SSL Mode", "Require")]
    [InlineData("mysql", "SslMode=VerifyCA", "postgres", "SSL Mode", "VerifyCA")]
    [InlineData("mysql", "SslMode=VerifyFull", "postgres", "SSL Mode", "VerifyFull")]
    public void Convert_PostgresAndMySqlSslMode_TranslatesBothDirections(string provider, string connectionString, string target, string expectedKey, string expectedValue)
    {
        var result = ConvertFrom(provider, $"Host=localhost;{connectionString}", target);

        Assert.Equal(expectedValue, PartsOf(result.ConnectionString)[expectedKey]);
        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_PostgresToMySqlAndBack_PreservesSettings()
    {
        const string original = "Host=db.example.com;Port=5432;Database=app;Username=svc;Password=p@ss;Timeout=15;" +
                                "Maximum Pool Size=50;Minimum Pool Size=2;Application Name=billing;SSL Mode=VerifyFull";

        var mysql = ConvertFrom("postgres", original, "mysql");

        Assert.Empty(mysql.UnmappedKeys);
        Assert.Empty(mysql.Warnings);
        var mysqlParts = PartsOf(mysql.ConnectionString);
        Assert.Equal("db.example.com", mysqlParts["Server"]);
        Assert.Equal("5432", mysqlParts["Port"]);
        Assert.Equal("app", mysqlParts["Database"]);
        Assert.Equal("svc", mysqlParts["Uid"]);
        Assert.Equal("p@ss", mysqlParts["Password"]);
        Assert.Equal("15", mysqlParts["Connect Timeout"]);
        Assert.Equal("50", mysqlParts["Maximum Pool Size"]);
        Assert.Equal("2", mysqlParts["Minimum Pool Size"]);
        Assert.Equal("billing", mysqlParts["Application Name"]);
        Assert.Equal("VerifyFull", mysqlParts["SslMode"]);

        var back = ConvertFrom("mysql", mysql.ConnectionString, "postgres");

        Assert.Empty(back.UnmappedKeys);
        Assert.Empty(back.Warnings);
        var backParts = PartsOf(back.ConnectionString);
        Assert.Equal("db.example.com", backParts["Host"]);
        Assert.Equal("5432", backParts["Port"]);
        Assert.Equal("app", backParts["Database"]);
        Assert.Equal("svc", backParts["Username"]);
        Assert.Equal("p@ss", backParts["Password"]);
        Assert.Equal("15", backParts["Timeout"]);
        Assert.Equal("50", backParts["Maximum Pool Size"]);
        Assert.Equal("2", backParts["Minimum Pool Size"]);
        Assert.Equal("billing", backParts["Application Name"]);
        Assert.Equal("VerifyFull", backParts["SSL Mode"]);
    }

    [Fact]
    public void Convert_SqlServerAliasKeys_AreNotReportedAsUnmapped()
    {
        var result = ConvertFrom(
            "sqlserver",
            "Data Source=db;Initial Catalog=app;Uid=svc;Pwd=secret;Connection Timeout=10;Max Pool Size=20;Min Pool Size=2;Application Name=api",
            "postgres");

        Assert.Empty(result.UnmappedKeys);
        Assert.Empty(result.Warnings);
        var parts = PartsOf(result.ConnectionString);
        Assert.Equal("db", parts["Host"]);
        Assert.Equal("app", parts["Database"]);
        Assert.Equal("svc", parts["Username"]);
        Assert.Equal("secret", parts["Password"]);
        Assert.Equal("10", parts["Timeout"]);
        Assert.Equal("20", parts["Maximum Pool Size"]);
        Assert.Equal("2", parts["Minimum Pool Size"]);
        Assert.Equal("api", parts["Application Name"]);
    }

    [Fact]
    public void Convert_MySqlAddressAndAddrAliases_AreNotReportedAsUnmapped()
    {
        var result = ConvertFrom("mysql", "Addr=db;Database=app;Pwd=x;Timeout=10", "postgres");

        Assert.Empty(result.UnmappedKeys);
        Assert.Equal("db", PartsOf(result.ConnectionString)["Host"]);

        var viaAddress = ConvertFrom("mysql", "Address=db;Database=app", "postgres");

        Assert.Empty(viaAddress.UnmappedKeys);
        Assert.Equal("db", PartsOf(viaAddress.ConnectionString)["Host"]);
    }

    [Theory]
    [InlineData("sqlserver", "Server=h;Encrypt=False", "postgres")]
    [InlineData("sqlserver", "Server=h;Encrypt=Strict", "mysql")]
    [InlineData("postgres", "Host=h;SSL Mode=Allow", "mysql")]
    [InlineData("postgres", "Host=h;SSL Mode=VerifyCA", "sqlserver")]
    [InlineData("mysql", "Server=h;SslMode=VerifyCA", "sqlserver")]
    [InlineData("sqlserver", @"Server=h\SQLEXPRESS", "mysql")]
    public void Convert_LossyTranslation_AddsWarning(string provider, string connectionString, string target)
    {
        var result = ConvertFrom(provider, connectionString, target);

        Assert.NotEmpty(result.Warnings);
    }

    [Theory]
    [InlineData("sqlserver", "Server=h;Encrypt=True;Trust Server Certificate=True", "postgres")]
    [InlineData("postgres", "Host=h;SSL Mode=VerifyFull", "mysql")]
    [InlineData("mysql", "Server=h;SslMode=Required", "postgres")]
    public void Convert_ExactTranslation_AddsNoWarning(string provider, string connectionString, string target)
    {
        var result = ConvertFrom(provider, connectionString, target);

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Convert_UnrecognisedEncryptValue_OmitsTlsWithWarning()
    {
        var result = ConvertFrom("sqlserver", "Server=h;Encrypt=maybe", "postgres");

        var parts = PartsOf(result.ConnectionString);
        Assert.False(parts.ContainsKey("SSL Mode"));
        Assert.Empty(result.UnmappedKeys);
        Assert.Single(result.Warnings);
    }

    private static ConversionResult ConvertFrom(string provider, string connectionString, string target)
    {
        var info = ConnectionStringConverter.Parse(connectionString);
        info.Provider = provider;
        return new ConnectionStringConverter().Convert(info, target);
    }

    private static Dictionary<string, string> PartsOf(string connectionString)
    {
        return new Dictionary<string, string>(ConnectionStringConverter.Parse(connectionString).OriginalParts, StringComparer.OrdinalIgnoreCase);
    }
}
