using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;

namespace ConnStringDoctor;

/// <summary>
/// Provides conversion of connection strings between provider dialects (SQL Server, PostgreSQL, MySQL, SQLite).
/// </summary>
public sealed class ConnectionStringConverter
{
    /// <summary>
    /// Represents the parsed parts of a connection string together with its source provider name.
    /// </summary>
    public sealed class ConnectionStringInfo
    {
        /// <summary>
        /// Gets or sets the source provider name (e.g. "sqlserver", "postgres").
        /// </summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the original key/value pairs of the connection string.
        /// </summary>
        public IReadOnlyDictionary<string, string> OriginalParts { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parses a connection string into its key/value parts using ADO.NET quoting rules.
    /// The provider is left empty; set <see cref="ConnectionStringInfo.Provider"/> before converting.
    /// </summary>
    /// <param name="connectionString">The connection string to parse; may be null or empty.</param>
    /// <returns>The parsed connection string information.</returns>
    public static ConnectionStringInfo Parse(string connectionString)
    {
        var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new ConnectionStringInfo { Provider = string.Empty, OriginalParts = parts.AsReadOnly() };
        }

        try
        {
            var builder = new DbConnectionStringBuilder
            {
                ConnectionString = connectionString
            };

            foreach (string key in builder.Keys.Cast<string>())
            {
                parts[key] = builder[key]?.ToString() ?? string.Empty;
            }
        }
        catch (ArgumentException)
        {
            // Not parseable under strict ADO.NET rules; fall back to a plain split.
            ParseSegments(connectionString, parts);
        }

        return new ConnectionStringInfo { Provider = string.Empty, OriginalParts = parts.AsReadOnly() };
    }

    /// <summary>
    /// Attempts to parse a connection string into its key/value parts using ADO.NET quoting rules.
    /// The provider is left empty; set <see cref="ConnectionStringInfo.Provider"/> before converting.
    /// </summary>
    /// <param name="connectionString">The connection string to parse; may be null or empty.</param>
    /// <param name="info">
    /// When this method returns, contains the parsed connection string information if parsing succeeded,
    /// or <c>null</c> if parsing failed.
    /// </param>
    /// <returns><c>true</c> if the connection string was successfully parsed; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string connectionString, out ConnectionStringInfo? info)
    {
        try
        {
            info = Parse(connectionString);
            return true;
        }
        catch
        {
            info = null;
            return false;
        }
    }

    private static void ParseSegments(string connectionString, Dictionary<string, string> parts)
    {
        foreach (var segment in connectionString.Split(';'))
        {
            var trimmed = segment.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var equalIndex = trimmed.IndexOf('=');
            if (equalIndex > 0)
            {
                var key = trimmed[..equalIndex].Trim();
                var value = trimmed[(equalIndex + 1)..].Trim();
                parts[key] = value;
            }
        }
    }

    /// <summary>
    /// Connection string settings that are translated between SQL Server, PostgreSQL and MySQL by value, not by key name alone.
    /// </summary>
    private enum Setting
    {
        Host,
        Port,
        Database,
        Username,
        Password,
        ConnectTimeout,
        MaxPoolSize,
        MinPoolSize,
        ApplicationName
    }

    private enum Dialect
    {
        SqlServer,
        Postgres,
        MySql
    }

    /// <summary>
    /// The TLS intent shared by all dialects. Each dialect spells these values differently.
    /// </summary>
    private enum TlsMode
    {
        Disabled,
        Preferred,
        Required,
        VerifyCA,
        VerifyFull
    }

    /// <summary>
    /// Source key spellings (case-insensitive) for each setting. Shared by all dialects, so an alias such as
    /// <c>Pwd</c> or <c>Connection Timeout</c> is resolved whichever provider the string came from.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Setting> SettingAliases = new Dictionary<string, Setting>(StringComparer.OrdinalIgnoreCase)
    {
        ["Server"] = Setting.Host,
        ["Data Source"] = Setting.Host,
        ["Host"] = Setting.Host,
        ["Address"] = Setting.Host,
        ["Addr"] = Setting.Host,
        ["Port"] = Setting.Port,
        ["Database"] = Setting.Database,
        ["Initial Catalog"] = Setting.Database,
        ["User ID"] = Setting.Username,
        ["User"] = Setting.Username,
        ["User Name"] = Setting.Username,
        ["Username"] = Setting.Username,
        ["Uid"] = Setting.Username,
        ["Password"] = Setting.Password,
        ["Pwd"] = Setting.Password,
        ["Connect Timeout"] = Setting.ConnectTimeout,
        ["Connection Timeout"] = Setting.ConnectTimeout,
        ["Timeout"] = Setting.ConnectTimeout,
        ["Max Pool Size"] = Setting.MaxPoolSize,
        ["Maximum Pool Size"] = Setting.MaxPoolSize,
        ["Min Pool Size"] = Setting.MinPoolSize,
        ["Minimum Pool Size"] = Setting.MinPoolSize,
        ["Application Name"] = Setting.ApplicationName
    };

    /// <summary>
    /// The key each setting is written under, per target dialect. SQL Server has no port keyword, so its port is
    /// joined into the server value instead.
    /// </summary>
    private static readonly IReadOnlyDictionary<Dialect, IReadOnlyDictionary<Setting, string>> TargetKeys = new Dictionary<Dialect, IReadOnlyDictionary<Setting, string>>
    {
        [Dialect.SqlServer] = new Dictionary<Setting, string>
        {
            [Setting.Host] = "Server",
            [Setting.Database] = "Database",
            [Setting.Username] = "User ID",
            [Setting.Password] = "Password",
            [Setting.ConnectTimeout] = "Connect Timeout",
            [Setting.MaxPoolSize] = "Max Pool Size",
            [Setting.MinPoolSize] = "Min Pool Size",
            [Setting.ApplicationName] = "Application Name"
        },
        [Dialect.Postgres] = new Dictionary<Setting, string>
        {
            [Setting.Host] = "Host",
            [Setting.Port] = "Port",
            [Setting.Database] = "Database",
            [Setting.Username] = "Username",
            [Setting.Password] = "Password",
            [Setting.ConnectTimeout] = "Timeout",
            [Setting.MaxPoolSize] = "Maximum Pool Size",
            [Setting.MinPoolSize] = "Minimum Pool Size",
            [Setting.ApplicationName] = "Application Name"
        },
        [Dialect.MySql] = new Dictionary<Setting, string>
        {
            [Setting.Host] = "Server",
            [Setting.Port] = "Port",
            [Setting.Database] = "Database",
            [Setting.Username] = "Uid",
            [Setting.Password] = "Password",
            [Setting.ConnectTimeout] = "Connect Timeout",
            [Setting.MaxPoolSize] = "Maximum Pool Size",
            [Setting.MinPoolSize] = "Minimum Pool Size",
            [Setting.ApplicationName] = "Application Name"
        }
    };

    private static readonly IReadOnlyDictionary<string, string> SqliteToGeneric = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Data Source"] = "Data Source",
        ["Mode"] = "Mode"
    };

    private static readonly IReadOnlyDictionary<string, string> GenericToSqlite = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Data Source"] = "Data Source",
        ["Mode"] = "Mode"
    };

    /// <summary>
    /// Converts the parsed connection string parts to the dialect of the target provider.
    /// </summary>
    /// <param name="source">The parsed source connection string, including its provider name.</param>
    /// <param name="targetProvider">The target provider name (e.g. "postgres", "mysql", "sqlserver").</param>
    /// <returns>The conversion result with the rewritten connection string, unmapped keys, and warnings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="targetProvider"/> is <c>null</c>, empty, or whitespace.</exception>
    public ConversionResult Convert(ConnectionStringInfo source, string targetProvider)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (string.IsNullOrWhiteSpace(targetProvider))
        {
            throw new ArgumentException("Target provider cannot be null or whitespace.", nameof(targetProvider));
        }

        var target = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var sourceProvider = (source.Provider ?? string.Empty).Trim();
        var targetName = targetProvider.Trim();
        var sourceDialect = DialectOf(sourceProvider);
        var targetDialect = DialectOf(targetName);

        // Same provider or same dialect (e.g. "sqlserver" and "mssql"): pass everything through unchanged.
        if (string.Equals(sourceProvider, targetName, StringComparison.OrdinalIgnoreCase) ||
            (sourceDialect is not null && sourceDialect == targetDialect))
        {
            foreach (var kvp in source.OriginalParts)
            {
                target[kvp.Key] = kvp.Value;
            }

            return new ConversionResult(BuildConnectionString(target), Array.Empty<string>(), Array.Empty<string>());
        }

        if (sourceDialect is Dialect fromDialect && targetDialect is Dialect toDialect)
        {
            return ConvertBetweenDialects(source, fromDialect, toDialect, targetName);
        }

        var unmappedKeys = new List<string>();
        var warnings = new List<string>();

        var mappings = GetMappings(source.Provider ?? string.Empty, targetProvider);

        foreach (var kvp in source.OriginalParts)
        {
            var key = kvp.Key;
            var value = (kvp.Value ?? string.Empty).Trim();

            if (mappings.TryGetValue(key, out var targetKey))
            {
                target[targetKey] = value;
            }
            else
            {
                unmappedKeys.Add(key);
                warnings.Add($"Key '{key}' was not mapped to target provider '{targetProvider}'");
            }
        }

        HandleCommonMappings(source, target);

        var connectionString = BuildConnectionString(target);

        return new ConversionResult(
            connectionString,
            unmappedKeys.AsReadOnly(),
            warnings.AsReadOnly()
        );
    }

    private static Dialect? DialectOf(string provider)
    {
        if (IsSqlServerProvider(provider))
        {
            return Dialect.SqlServer;
        }

        if (IsPostgresProvider(provider))
        {
            return Dialect.Postgres;
        }

        if (IsMySqlProvider(provider))
        {
            return Dialect.MySql;
        }

        return null;
    }

    /// <summary>
    /// Converts between two of the SQL dialects by value. Source keys are resolved through <see cref="SettingAliases"/>,
    /// SQL Server host and port are split or re-joined as <c>host,port</c>, and TLS settings are translated through
    /// <see cref="TlsMode"/>. Any translation that cannot be exact adds a warning to the result.
    /// </summary>
    private static ConversionResult ConvertBetweenDialects(ConnectionStringInfo source, Dialect fromDialect, Dialect toDialect, string targetProvider)
    {
        var unmappedKeys = new List<string>();
        var warnings = new List<string>();

        var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in source.OriginalParts)
        {
            parts[kvp.Key] = (kvp.Value ?? string.Empty).Trim();
        }

        var settings = new Dictionary<Setting, string>();
        var sourceKeys = new Dictionary<Setting, string>();
        foreach (var (key, value) in parts)
        {
            if (IsTlsKey(fromDialect, key))
            {
                continue;
            }

            if (!SettingAliases.TryGetValue(key, out var setting))
            {
                unmappedKeys.Add(key);
                warnings.Add($"Key '{key}' was not mapped to target provider '{targetProvider}'");
                continue;
            }

            if (sourceKeys.TryGetValue(setting, out var earlierKey))
            {
                warnings.Add($"Keys '{earlierKey}' and '{key}' both set {setting}; using '{key}'.");
            }

            settings[setting] = value;
            sourceKeys[setting] = key;
        }

        if (fromDialect == Dialect.SqlServer && settings.TryGetValue(Setting.Host, out var serverValue))
        {
            var host = ConnectionStringTokenizer.ExtractHostAndPort(serverValue, out var embeddedPort);
            var instanceName = ConnectionStringTokenizer.ExtractInstanceName(serverValue);
            if (instanceName is not null)
            {
                warnings.Add($"SQL Server instance '{instanceName}' has no equivalent in '{targetProvider}' and was dropped.");
            }

            if (embeddedPort is int serverPort)
            {
                var portText = serverPort.ToString(CultureInfo.InvariantCulture);
                if (!settings.TryGetValue(Setting.Port, out var explicitPort))
                {
                    settings[Setting.Port] = portText;
                }
                else if (explicitPort != portText)
                {
                    warnings.Add($"Server port {portText} conflicts with Port={explicitPort}; using Port={explicitPort}.");
                }
            }

            settings[Setting.Host] = host;
        }

        if (toDialect == Dialect.SqlServer && settings.TryGetValue(Setting.Port, out var portValue))
        {
            settings.Remove(Setting.Port);
            if (!settings.TryGetValue(Setting.Host, out var hostValue))
            {
                warnings.Add("A port without a host cannot be expressed in SQL Server syntax and was dropped.");
            }
            else if (portValue.Length > 0)
            {
                settings[Setting.Host] = JoinSqlServerAddress(hostValue, portValue);
            }
        }

        var targetKeys = TargetKeys[toDialect];
        var target = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (setting, value) in settings)
        {
            if (targetKeys.TryGetValue(setting, out var targetKey))
            {
                target[targetKey] = value;
            }
        }

        var tlsMode = ReadTls(fromDialect, parts, warnings);
        if (tlsMode is TlsMode mode)
        {
            WriteTls(toDialect, mode, target, warnings);
        }

        return new ConversionResult(BuildConnectionString(target), unmappedKeys.AsReadOnly(), warnings.AsReadOnly());
    }

    /// <summary>
    /// Formats a host and port as a SQL Server server value (<c>host,port</c>), bracketing IPv6 literals.
    /// </summary>
    private static string JoinSqlServerAddress(string host, string port)
    {
        var address = host.Contains(':') && !host.StartsWith('[') ? $"[{host}]" : host;
        return $"{address},{port}";
    }

    private static bool IsTlsKey(Dialect dialect, string key)
    {
        return dialect switch
        {
            Dialect.SqlServer => IsAnyKey(key, "Encrypt", "Trust Server Certificate", "TrustServerCertificate"),
            Dialect.Postgres => IsAnyKey(key, "SSL Mode", "SslMode"),
            _ => IsAnyKey(key, "SslMode")
        };
    }

    private static bool IsAnyKey(string key, params string[] names)
    {
        return names.Any(name => string.Equals(name, key, StringComparison.OrdinalIgnoreCase));
    }

    private static string? FirstValue(IReadOnlyDictionary<string, string> parts, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (parts.TryGetValue(key, out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool IsTruthy(string? value)
    {
        return value is not null && value.Trim().ToLowerInvariant() is "true" or "yes";
    }

    /// <summary>
    /// Reads the TLS intent from the source. Returns <c>null</c> when the source states none or its value is not
    /// recognised; an unrecognised value also adds a warning.
    /// </summary>
    private static TlsMode? ReadTls(Dialect dialect, IReadOnlyDictionary<string, string> parts, List<string> warnings)
    {
        if (dialect == Dialect.SqlServer)
        {
            return ReadSqlServerTls(parts, warnings);
        }

        var value = dialect == Dialect.Postgres
            ? FirstValue(parts, "SSL Mode", "SslMode")
            : FirstValue(parts, "SslMode");
        if (value is null)
        {
            return null;
        }

        var lowered = value.ToLowerInvariant();
        if (dialect == Dialect.Postgres && lowered == "allow")
        {
            warnings.Add("SSL Mode=Allow has no exact equivalent in the target; approximated as Preferred.");
        }

        var mode = (dialect, lowered) switch
        {
            (Dialect.Postgres, "disable") => TlsMode.Disabled,
            (Dialect.Postgres, "allow") or (Dialect.Postgres, "prefer") => TlsMode.Preferred,
            (Dialect.Postgres, "require") => TlsMode.Required,
            (Dialect.Postgres, "verifyca") => TlsMode.VerifyCA,
            (Dialect.Postgres, "verifyfull") => TlsMode.VerifyFull,
            (Dialect.MySql, "none") => TlsMode.Disabled,
            (Dialect.MySql, "preferred") => TlsMode.Preferred,
            (Dialect.MySql, "required") => TlsMode.Required,
            (Dialect.MySql, "verifyca") => TlsMode.VerifyCA,
            (Dialect.MySql, "verifyfull") => TlsMode.VerifyFull,
            _ => (TlsMode?)null
        };

        if (mode is null)
        {
            warnings.Add($"TLS value '{value}' is not recognised; TLS settings were not converted.");
        }

        return mode;
    }

    /// <summary>
    /// Reads SQL Server <c>Encrypt</c> together with <c>Trust Server Certificate</c>. When only the trust flag is present,
    /// <c>Encrypt</c> is taken as True, which is the default in Microsoft.Data.SqlClient.
    /// </summary>
    private static TlsMode? ReadSqlServerTls(IReadOnlyDictionary<string, string> parts, List<string> warnings)
    {
        var encrypt = FirstValue(parts, "Encrypt");
        var trustValue = FirstValue(parts, "Trust Server Certificate", "TrustServerCertificate");
        if (encrypt is null)
        {
            if (trustValue is null)
            {
                return null;
            }

            encrypt = "True";
        }

        var trust = IsTruthy(trustValue);
        switch (encrypt.Trim().ToLowerInvariant())
        {
            case "true":
            case "yes":
            case "mandatory":
                return trust ? TlsMode.Required : TlsMode.VerifyFull;
            case "strict":
                var strictMode = trust ? TlsMode.Required : TlsMode.VerifyFull;
                warnings.Add($"Encrypt=Strict (TDS 8) has no equivalent in the target; approximated as {strictMode}.");
                return strictMode;
            case "optional":
                return TlsMode.Preferred;
            case "false":
            case "no":
                warnings.Add("Encrypt=False still encrypts the SQL Server login handshake, but the converted connection string does not use TLS.");
                return TlsMode.Disabled;
            default:
                warnings.Add($"Encrypt value '{encrypt}' is not recognised; TLS settings were not converted.");
                return null;
        }
    }

    /// <summary>
    /// Writes the TLS intent in the target dialect. SQL Server cannot express <c>VerifyCA</c>, so it is written as
    /// full validation with a warning.
    /// </summary>
    private static void WriteTls(Dialect dialect, TlsMode mode, Dictionary<string, string> target, List<string> warnings)
    {
        switch (dialect)
        {
            case Dialect.SqlServer:
                switch (mode)
                {
                    case TlsMode.Disabled:
                        target["Encrypt"] = "False";
                        break;
                    case TlsMode.Preferred:
                        target["Encrypt"] = "Optional";
                        break;
                    case TlsMode.Required:
                        target["Encrypt"] = "True";
                        target["Trust Server Certificate"] = "True";
                        break;
                    case TlsMode.VerifyCA:
                        target["Encrypt"] = "True";
                        warnings.Add("VerifyCA has no exact SQL Server equivalent; the converted connection string also validates the host name.");
                        break;
                    default:
                        target["Encrypt"] = "True";
                        break;
                }

                break;
            case Dialect.Postgres:
                target["SSL Mode"] = mode switch
                {
                    TlsMode.Disabled => "Disable",
                    TlsMode.Preferred => "Prefer",
                    TlsMode.Required => "Require",
                    TlsMode.VerifyCA => "VerifyCA",
                    _ => "VerifyFull"
                };
                break;
            default:
                target["SslMode"] = mode switch
                {
                    TlsMode.Disabled => "None",
                    TlsMode.Preferred => "Preferred",
                    TlsMode.Required => "Required",
                    TlsMode.VerifyCA => "VerifyCA",
                    _ => "VerifyFull"
                };
                break;
        }
    }

    private static IReadOnlyDictionary<string, string> GetMappings(string sourceProvider, string targetProvider)
    {
        sourceProvider = (sourceProvider ?? string.Empty).Trim();
        targetProvider = (targetProvider ?? string.Empty).Trim();

        if (string.Equals(sourceProvider, targetProvider, StringComparison.OrdinalIgnoreCase))
        {
            return new Dictionary<string, string>();
        }

        if (IsSqliteProvider(sourceProvider) && IsGenericProvider(targetProvider))
        {
            return SqliteToGeneric;
        }

        if (IsGenericProvider(sourceProvider) && IsSqliteProvider(targetProvider))
        {
            return GenericToSqlite;
        }

        return new Dictionary<string, string>();
    }

    private static bool IsSqlServerProvider(string provider)
    {
        return string.Equals(provider, "sqlserver", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "mssql", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "sql server", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPostgresProvider(string provider)
    {
        return string.Equals(provider, "postgres", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "postgresql", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "npgsql", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsMySqlProvider(string provider)
    {
        return string.Equals(provider, "mysql", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "mariadb", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSqliteProvider(string provider)
    {
        return string.Equals(provider, "sqlite", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(provider, "sqlitepclraw", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsGenericProvider(string provider)
    {
        return !IsSqlServerProvider(provider) &&
               !IsPostgresProvider(provider) &&
               !IsMySqlProvider(provider) &&
               !IsSqliteProvider(provider);
    }

    /// <summary>
    /// Applies common fallback mappings for widely shared keywords that provider‑specific mappings did not cover.
    /// </summary>
    /// <param name="source">The original parsed connection string information.</param>
    /// <param name="target">The dictionary that will hold the target connection string parts.</param>
    private static void HandleCommonMappings(ConnectionStringInfo source, Dictionary<string, string> target)
    {
        // Fallbacks for widely shared keywords that the provider-specific mapping did not cover.
        // A fallback is skipped when the target already carries the value under any synonym,
        // so a mapped key (e.g. "Host") is never duplicated as "Server".
        AddFallback(source, target, "Server", "Server", "Data Source", "Host");
        AddFallback(source, target, "Database", "Database", "Initial Catalog");
        AddFallback(source, target, "User ID", "User ID", "User", "Username", "Uid");
        AddFallback(source, target, "Password", "Password", "Pwd");
        AddFallback(source, target, "Port", "Port");
        AddFallback(source, target, "Encrypt", "Encrypt", "SSL Mode", "SslMode", "Trust Server Certificate");
    }

    /// <summary>
    /// Adds a fallback mapping for <paramref name="targetKey"/> if none of the supplied <paramref name="synonyms"/>
    /// are already present in <paramref name="target"/>.
    /// </summary>
    /// <param name="source">The original parsed connection string information.</param>
    /// <param name="target">The dictionary that will hold the target connection string parts.</param>
    /// <param name="targetKey">The key to add to the target dictionary.</param>
    /// <param name="synonyms">Possible source keys that can provide a value for <paramref name="targetKey"/>.</param>
    private static void AddFallback(ConnectionStringInfo source, Dictionary<string, string> target, string targetKey, params string[] synonyms)
    {
        if (target.ContainsKey(targetKey) || synonyms.Any(target.ContainsKey))
        {
            return;
        }

        foreach (var synonym in synonyms)
        {
            if (source.OriginalParts.TryGetValue(synonym, out var value))
            {
                target[targetKey] = value;
                return;
            }
        }
    }

    /// <summary>
    /// Builds a connection string from the supplied parts using <see cref="DbConnectionStringBuilder"/>
    /// to apply standard quoting rules.
    /// </summary>
    /// <param name="parts">The key/value pairs that constitute the connection string.</param>
    /// <returns>A properly formatted connection string.</returns>
    private static string BuildConnectionString(Dictionary<string, string> parts)
    {
        if (parts.Count == 0)
        {
            return string.Empty;
        }

        // DbConnectionStringBuilder applies standard ADO.NET quoting for values
        // containing separators, quotes, or leading/trailing whitespace.
        var builder = new DbConnectionStringBuilder();
        foreach (var kvp in parts.OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder[kvp.Key] = kvp.Value;
        }

        return builder.ConnectionString;
    }
}

/// <summary>
/// Represents the outcome of a connection string conversion.
/// </summary>
public sealed class ConversionResult
{
    /// <summary>Gets the converted connection string.</summary>
    public string ConnectionString { get; }

    /// <summary>Gets the source keys that had no mapping for the target provider.</summary>
    public IReadOnlyList<string> UnmappedKeys { get; }

    /// <summary>Gets the warnings produced during conversion.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConversionResult"/> class.
    /// </summary>
    /// <param name="connectionString">The converted connection string; <c>null</c> is treated as empty.</param>
    /// <param name="unmappedKeys">The keys that could not be mapped; <c>null</c> is treated as empty.</param>
    /// <param name="warnings">The conversion warnings; <c>null</c> is treated as empty.</param>
    public ConversionResult(string connectionString, IReadOnlyList<string> unmappedKeys, IReadOnlyList<string> warnings)
    {
        ConnectionString = connectionString ?? string.Empty;
        UnmappedKeys = unmappedKeys ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
    }
}
