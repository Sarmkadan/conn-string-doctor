#nullable enable
using System.Data.Common;
using System.Globalization;
using System.Text;

namespace ConnStringDoctor;

/// <summary>
/// Provides functionality to normalize connection strings by:
/// - Converting keys to canonical forms via alias mapping
/// - Sorting keys alphabetically
/// - Applying consistent spacing
/// - Optionally redacting sensitive information
/// </summary>
public static class ConnectionStringNormalizer
{
    // Canonical key mappings (alias -> canonical)
    private static readonly IReadOnlyDictionary<string, string> _canonicalMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Server/Host aliases
        {"server", "Server"},
        {"data source", "Server"},
        {"address", "Server"},
        {"addr", "Server"},
        {"network address", "Server"},

        // Database aliases
        {"initial catalog", "Database"},
        {"database", "Database"},
        {"db", "Database"},

        // User aliases
        {"user id", "User ID"},
        {"uid", "User ID"},
        {"user", "User ID"},
        {"username", "User ID"},

        // Password aliases
        {"password", "Password"},
        {"pwd", "Password"},

        // Port
        {"port", "Port"},

        // Encryption/SSL
        {"encrypt", "Encrypt"},
        {"ssl mode", "Encrypt"},
        {"sslmode", "Encrypt"},
        {"trust server certificate", "Trust Server Certificate"},

        // Pooling
        {"pooling", "Pooling"},
        {"pool size", "Max Pool Size"},
        {"max pool size", "Max Pool Size"},
        {"min pool size", "Min Pool Size"},

        // Timeout
        {"connect timeout", "Connect Timeout"},
        {"connection timeout", "Connect Timeout"},
        {"timeout", "Connect Timeout"},
        {"command timeout", "Command Timeout"},
        {"default command timeout", "Default Command Timeout"},

        // Authentication
        {"integrated security", "Integrated Security"},
        {"trusted_connection", "Integrated Security"},

        // Other common keywords
        {"multiple active result sets", "Multiple Active Result Sets"},
        {"application intent", "Application Intent"},
        {"application name", "Application Name"},
        {"workstation id", "Workstation ID"},
        {"packet size", "Packet Size"}
    };

    // Sensitive key patterns for redaction
    private static readonly string[] _sensitivePatterns = new[]
    {
        "password",
        "pwd",
        "secret",
        "token",
        "key"
    };

    /// <summary>
    /// Normalizes a connection string with canonical key names, sorted keys, and consistent spacing.
    /// </summary>
    /// <param name="connectionString">The connection string to normalize</param>
    /// <param name="redact">Whether to redact sensitive information</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns>The normalized connection string</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="connectionString"/> is null</exception>
    /// <exception cref="ArgumentException">Thrown if <paramref name="connectionString"/> is empty or whitespace-only, or cannot be parsed</exception>
    /// <exception cref="OperationCanceledException">Thrown when cancellation was requested.</exception>
    public static string Normalize(string connectionString, bool redact = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("Connection string must not be empty or whitespace-only.", nameof(connectionString));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Parse the connection string using the existing parser
        if (!ConnectionStringParser.TryParse(connectionString, out var parsed, out var parseError, cancellationToken))
        {
            throw new ArgumentException(parseError, nameof(connectionString));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Pre-calculate the number of parts to avoid resizing
        int partCount = 0;
        if (!string.IsNullOrEmpty(parsed.Server)) partCount++;
        if (!string.IsNullOrEmpty(parsed.Database)) partCount++;
        if (!string.IsNullOrEmpty(parsed.User)) partCount++;
        if (!string.IsNullOrEmpty(parsed.Password)) partCount++;
        partCount += parsed.Properties.Count;

        // Use a pre-sized array to hold key-value pairs for sorting
        var parts = new (string Key, string Value)[partCount];
        int index = 0;

        // Add Server (with port if present)
        if (!string.IsNullOrEmpty(parsed.Server))
        {
            string serverValue = parsed.Server;
            if (parsed.Port.HasValue)
            {
                serverValue += $",{parsed.Port}";
            }
            parts[index++] = ("Server", serverValue);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Add Database
        if (!string.IsNullOrEmpty(parsed.Database))
        {
            parts[index++] = ("Database", parsed.Database);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Add User ID
        if (!string.IsNullOrEmpty(parsed.User))
        {
            parts[index++] = ("User ID", parsed.User);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Add Password (may be redacted)
        if (!string.IsNullOrEmpty(parsed.Password))
        {
            parts[index++] = ("Password", redact ? "***REDACTED***" : parsed.Password);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Add other properties with canonical keys
        foreach (var prop in parsed.Properties)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string canonicalKey = GetCanonicalKey(prop.Key);
            string value = redact && IsSensitiveKey(canonicalKey) ? "***REDACTED***" : prop.Value ?? string.Empty;
            parts[index++] = (canonicalKey, value);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Sort keys alphabetically using Array.Sort with ordinal ignore case comparer
        Array.Sort(parts, 0, index, Comparer<(string Key, string Value)>.Create((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase)));

        cancellationToken.ThrowIfCancellationRequested();

        // Build the normalized connection string with a single pre-sized StringBuilder
        // Estimate capacity: average key=value; is ~20 chars, plus some overhead
        var sb = new StringBuilder(index * 24);
        for (int i = 0; i < index; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sb.Append(parts[i].Key).Append('=').Append(parts[i].Value).Append(';');
        }

        return sb.ToString();
    }

    /// <summary>
    /// Gets the canonical key name for a given key (handles aliases).
    /// </summary>
    private static string GetCanonicalKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return key ?? string.Empty;
        }

        string normalizedKey = key.Trim().ToLowerInvariant();

        if (_canonicalMappings.TryGetValue(normalizedKey, out var canonical))
        {
            return canonical;
        }

        // If no mapping found, return the key as-is (but capitalize first letter of each word)
        return CapitalizeKeywords(key);
    }

    /// <summary>
    /// Capitalizes keywords in a connection string key (e.g., "user id" -> "User ID").
    /// </summary>
    private static string CapitalizeKeywords(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return key ?? string.Empty;
        }

        // Split by spaces and capitalize each word
        var parts = key.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
            {
                parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i][1..].ToLowerInvariant();
            }
        }

        return string.Join(" ", parts);
    }

    /// <summary>
    /// Checks if a key is sensitive and should be redacted.
    /// </summary>
    private static bool IsSensitiveKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        string normalized = key.ToLowerInvariant();
        foreach (var pattern in _sensitivePatterns)
        {
            if (normalized.Contains(pattern))
            {
                return true;
            }
        }
        return false;
    }
}