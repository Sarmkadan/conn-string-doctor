#nullable enable
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ConnStringDoctor;

/// <summary>
/// Static parser for connection strings that extracts provider information and key-value pairs.
/// </summary>
public static class ConnectionStringParser
{
    private enum FieldKind
    {
        Server,
        Database,
        User,
        Password,
        Port
    }

    private static readonly Dictionary<string, FieldKind> _keywordFieldKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["server"] = FieldKind.Server,
        ["host"] = FieldKind.Server,
        ["hostname"] = FieldKind.Server,
        ["data source"] = FieldKind.Server,
        ["address"] = FieldKind.Server,
        ["addr"] = FieldKind.Server,
        ["network address"] = FieldKind.Server,
        ["initial catalog"] = FieldKind.Database,
        ["database"] = FieldKind.Database,
        ["dbname"] = FieldKind.Database,
        ["db"] = FieldKind.Database,
        ["user id"] = FieldKind.User,
        ["uid"] = FieldKind.User,
        ["user"] = FieldKind.User,
        ["user name"] = FieldKind.User,
        ["username"] = FieldKind.User,
        ["password"] = FieldKind.Password,
        ["passwd"] = FieldKind.Password,
        ["pwd"] = FieldKind.Password,
        ["port"] = FieldKind.Port
    };

    private const int MaxConnectionStringLength = 8192;
    private const int MaxKeyValuePairCount = 256;

    /// <summary>
    /// Parses a connection string and returns structured information.
    /// </summary>
    /// <param name="connectionString">The connection string to parse (e.g., "Server=localhost;Database=test;User Id=admin")</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns>Structured connection string information</returns>
    /// <exception cref="ArgumentException">Thrown when the connection string is null, empty, exceeds maximum length, or contains too many key-value pairs.</exception>
    /// <exception cref="OperationCanceledException">Thrown when cancellation was requested.</exception>
    public static ConnectionStringInfo Parse(string connectionString)
    {
        return Parse(connectionString, CancellationToken.None);
    }

    /// <summary>
    /// Parses a connection string and returns structured information.
    /// </summary>
    /// <param name="connectionString">The connection string to parse (e.g., "Server=localhost;Database=test;User Id=admin")</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns>Structured connection string information</returns>
    /// <exception cref="ArgumentException">Thrown when the connection string is null, empty, exceeds maximum length, or contains too many key-value pairs.</exception>
    /// <exception cref="OperationCanceledException">Thrown when cancellation was requested.</exception>
    public static ConnectionStringInfo Parse(string connectionString, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryParse(connectionString, out var result, out var error, cancellationToken))
        {
            throw new ArgumentException(error, nameof(connectionString));
        }

        return result;
    }

    /// <summary>
    /// Attempts to parse a connection string without throwing.
    /// </summary>
    /// <param name="connectionString">The connection string to parse (e.g., "Server=localhost;Database=test;User Id=admin")</param>
    /// <param name="result">The parsed information when parsing succeeds; otherwise <c>null</c>.</param>
    /// <param name="error">An empty string when parsing succeeds; otherwise a description of why the connection string was rejected.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns><c>true</c> if the connection string was parsed; otherwise <c>false</c>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when cancellation was requested.</exception>
    public static bool TryParse(
        string connectionString,
        [NotNullWhen(true)] out ConnectionStringInfo? result,
        out string error)
    {
        return TryParse(connectionString, out result, out error, CancellationToken.None);
    }

    /// <summary>
    /// Attempts to parse a connection string without throwing.
    /// </summary>
    /// <param name="connectionString">The connection string to parse (e.g., "Server=localhost;Database=test;User Id=admin")</param>
    /// <param name="result">The parsed information when parsing succeeds; otherwise <c>null</c>.</param>
    /// <param name="error">An empty string when parsing succeeds; otherwise a description of why the connection string was rejected.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns><c>true</c> if the connection string was parsed; otherwise <c>false</c>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when cancellation was requested.</exception>
    public static bool TryParse(
        string connectionString,
        [NotNullWhen(true)] out ConnectionStringInfo? result,
        out string error,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            result = null;
            error = "Connection string cannot be null or empty";
            return false;
        }

        if (connectionString.Length > MaxConnectionStringLength)
        {
            result = null;
            error = $"Connection string exceeds maximum length of {MaxConnectionStringLength} characters.";
            return false;
        }

        var pairs = ConnectionStringTokenizer.Split(connectionString);
        if (pairs.Count > MaxKeyValuePairCount)
        {
            result = null;
            error = $"Connection string exceeds maximum of {MaxKeyValuePairCount} key-value pairs.";
            return false;
        }

        var info = new ConnectionStringInfo();

        foreach (var pair in pairs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (key, value) = ConnectionStringTokenizer.SplitPair(pair);
            if (string.IsNullOrWhiteSpace(key) || value == null)
            {
                continue;
            }

            info.AddRawPair(key, value);
            ProcessKeyValue(info, key, value);
        }

        DetermineProvider(info, connectionString);
        result = info;
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Processes a key-value pair and adds it to the result.
    /// </summary>
    private static void ProcessKeyValue(ConnectionStringInfo result, string key, string value)
    {
        // Normalize key
        string normalizedKey = NormalizeKey(key);

        if (!_keywordFieldKinds.TryGetValue(normalizedKey, out FieldKind fieldKind))
        {
            result.Properties[key] = value;
            return;
        }

        switch (fieldKind)
        {
            case FieldKind.Server:
                result.Server = ConnectionStringTokenizer.ExtractHostAndPort(value, out int? port);
                if (port.HasValue)
                {
                    if (IsValidPort(port.Value))
                    {
                        result.Port = port.Value;
                    }
                    else
                    {
                        result.Properties[key] = value;
                    }
                }

                string? instanceName = ConnectionStringTokenizer.ExtractInstanceName(value);
                if (instanceName is not null)
                {
                    result.Properties["Instance Name"] = instanceName;
                }
                break;
            case FieldKind.Database:
                result.Database = value;
                break;
            case FieldKind.User:
                result.User = value;
                break;
            case FieldKind.Password:
                result.Password = value;
                break;
            case FieldKind.Port:
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int explicitPort) &&
                    IsValidPort(explicitPort))
                {
                    result.Port = explicitPort;
                }
                else
                {
                    result.Properties[key] = value;
                }
                break;
        }
    }

    /// <summary>
    /// Returns whether a port number is a usable TCP port (1 to 65535).
    /// </summary>
    private static bool IsValidPort(int port) => port is >= 1 and <= 65535;

    /// <summary>
    /// Normalizes key names to standard forms.
    /// </summary>
    private static string NormalizeKey(string key)
    {
        return key.Trim();
    }

    /// <summary>
    /// Determines the database provider based on available information.
    /// </summary>
    private static void DetermineProvider(ConnectionStringInfo result, string connectionString)
    {
        bool hasServer = !string.IsNullOrEmpty(result.Server);
        bool hasDatabase = !string.IsNullOrEmpty(result.Database);
        // Keys as written, so "Host" is seen even though it is aliased to Server.
        var rawKeys = GetNormalizedKeys(connectionString);

        // Check for Sqlite by file extension
        if (hasServer && (result.Server!.EndsWith(".db", StringComparison.OrdinalIgnoreCase) ||
                          result.Server.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase) ||
                          result.Server.EndsWith(".db3", StringComparison.OrdinalIgnoreCase)))
        {
            result.Provider = DbProvider.Sqlite;
            return;
        }

        // Check for PostgreSql by default port or keywords
        if (hasServer && result.Port == 5432)
        {
            result.Provider = DbProvider.PostgreSql;
            return;
        }

        if (hasServer && result.Properties.Keys.Any(k => k.Contains("postgre", StringComparison.OrdinalIgnoreCase)))
        {
            result.Provider = DbProvider.PostgreSql;
            return;
        }

        // Check for MySql by default port or keywords
        if (hasServer && result.Port == 3306)
        {
            result.Provider = DbProvider.MySql;
            return;
        }

        // Npgsql-style "Host" with "Username" or "SSL Mode" (any port, so a non-default port still counts)
        if (hasServer && rawKeys.Contains("host") && (rawKeys.Contains("username") || rawKeys.Contains("sslmode")))
        {
            result.Provider = DbProvider.PostgreSql;
            return;
        }

        if (result.Properties.Keys.Any(k => k.Contains("mysql", StringComparison.OrdinalIgnoreCase)))
        {
            result.Provider = DbProvider.MySql;
            return;
        }

        // Default to SqlServer when server or database information is present:
        // the recognized keywords ("Server", "Initial Catalog", ...) are SQL Server syntax.
        if (hasServer || hasDatabase)
        {
            result.Provider = DbProvider.SqlServer;
            return;
        }

        result.Provider = DbProvider.Unknown;
    }

    /// <summary>
    /// Collects the keys as written in the connection string, lower-cased with spaces removed,
    /// so that "SSL Mode", "SslMode" and "sslmode" compare equal.
    /// </summary>
    private static HashSet<string> GetNormalizedKeys(string connectionString)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in ConnectionStringTokenizer.Split(connectionString))
        {
            var (key, _) = ConnectionStringTokenizer.SplitPair(pair);
            if (!string.IsNullOrEmpty(key))
            {
                keys.Add(key.Replace(" ", string.Empty));
            }
        }

        return keys;
    }

    /// <summary>
    /// Gets the default port for a given database provider.
    /// Thin facade over <see cref="ProviderRegistry.DefaultPort"/>, the single source of truth
    /// for per-provider default ports.
    /// </summary>
    /// <param name="provider">The database provider.</param>
    /// <returns>The default port, or 0 for an unknown or file-based provider.</returns>
    public static int DefaultPort(DbProvider provider) => ProviderRegistry.DefaultPort(provider);
}
