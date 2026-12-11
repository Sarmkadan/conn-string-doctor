#nullable enable

using System.Text;

namespace ConnStringDoctor;

/// <summary>
/// Fluent builder that writes ADO.NET style connection strings ("key=value;key=value") which
/// <see cref="ConnectionStringParser"/> reads back to the same key/value pairs.
/// </summary>
/// <remarks>
/// <example>
/// <code>
/// var connectionString = new ConnectionStringBuilderEx()
///     .Set("Server", "db1")
///     .Set("Password", "p;w=\"x\"")
///     .WithQuotingPolicy(ConnectionStringQuotingPolicy.Auto)
///     .Build();
/// </code>
/// </example>
/// </remarks>
public sealed class ConnectionStringBuilderEx
{
    private readonly List<KeyValuePair<string, string>> _pairs = new();
    private ConnectionStringQuotingPolicy _quotingPolicy = ConnectionStringQuotingPolicy.Auto;

    /// <summary>
    /// Sets a key to a value. An existing pair with the same key (case-insensitive) keeps its position and has its value replaced; otherwise the pair is appended.
    /// </summary>
    /// <param name="key">The key name. Leading and trailing whitespace is trimmed. Must not be empty or whitespace, and must not contain <c>;</c>, <c>=</c>, or quote characters.</param>
    /// <param name="value">The value, written as given. May be empty. Quoting is applied by <see cref="Build"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown if <paramref name="key"/> is null, empty, whitespace, or contains <c>;</c>, <c>=</c>, or a quote character.</exception>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="value"/> is null.</exception>
    public ConnectionStringBuilderEx Set(string key, string value)
    {
        string normalizedKey = NormalizeKey(key);
        ArgumentNullException.ThrowIfNull(value);

        int index = IndexOfKey(normalizedKey);
        var pair = new KeyValuePair<string, string>(normalizedKey, value);
        if (index >= 0)
        {
            _pairs[index] = pair;
        }
        else
        {
            _pairs.Add(pair);
        }

        return this;
    }

    /// <summary>
    /// Removes every pair whose key matches (case-insensitive, trimmed). Does nothing if no such key exists.
    /// </summary>
    /// <param name="key">The key name to remove.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown if <paramref name="key"/> is null, empty, or whitespace.</exception>
    public ConnectionStringBuilderEx Remove(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        string normalizedKey = key.Trim();
        _pairs.RemoveAll(pair => string.Equals(pair.Key, normalizedKey, StringComparison.OrdinalIgnoreCase));
        return this;
    }

    /// <summary>
    /// Sets the policy that <see cref="Build"/> uses to decide when to wrap values in double quotes.
    /// The policy applies to the next call to <see cref="Build"/>, so it may be changed after values are set.
    /// </summary>
    /// <param name="policy">The quoting policy. Defaults to <see cref="ConnectionStringQuotingPolicy.Auto"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="policy"/> is not a defined <see cref="ConnectionStringQuotingPolicy"/> value.</exception>
    public ConnectionStringBuilderEx WithQuotingPolicy(ConnectionStringQuotingPolicy policy)
    {
        if (!Enum.IsDefined(policy))
        {
            throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown quoting policy.");
        }

        _quotingPolicy = policy;
        return this;
    }

    /// <summary>
    /// Renders the pairs in insertion order as <c>key=value</c> segments separated by <c>;</c>, with no trailing separator.
    /// Values are quoted according to the current quoting policy; a quoted value wraps the text in double quotes and doubles any embedded double quote.
    /// </summary>
    /// <returns>The connection string, or an empty string if no pairs were set.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the policy is <see cref="ConnectionStringQuotingPolicy.Never"/> and a value cannot be written unquoted.</exception>
    public string Build()
    {
        var sb = new StringBuilder();
        foreach (var pair in _pairs)
        {
            if (sb.Length > 0)
            {
                sb.Append(';');
            }

            sb.Append(pair.Key).Append('=').Append(FormatValue(pair.Key, pair.Value));
        }

        return sb.ToString();
    }

    private int IndexOfKey(string normalizedKey)
    {
        for (int i = 0; i < _pairs.Count; i++)
        {
            if (string.Equals(_pairs[i].Key, normalizedKey, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private string FormatValue(string key, string value)
    {
        switch (_quotingPolicy)
        {
            case ConnectionStringQuotingPolicy.Always:
                return Quote(value);
            case ConnectionStringQuotingPolicy.Never:
                if (RequiresQuoting(value))
                {
                    throw new InvalidOperationException(
                        $"Value for key '{key}' contains ';', a quote character, or leading/trailing whitespace and cannot be written unquoted. Use ConnectionStringQuotingPolicy.Auto or Always.");
                }

                return value;
            default:
                return NeedsQuoting(value) ? Quote(value) : value;
        }
    }

    /// <summary>
    /// Returns whether a value must be quoted for the parser to read it back: it contains a
    /// quote character, <c>;</c> or <c>=</c>, or has leading/trailing whitespace the parser would trim.
    /// </summary>
    private static bool NeedsQuoting(string value) =>
        value.Contains('=') || RequiresQuoting(value);

    /// <summary>
    /// Returns whether a value cannot be written unquoted at all: it contains <c>;</c> or a quote
    /// character, or has leading/trailing whitespace.
    /// </summary>
    private static bool RequiresQuoting(string value) =>
        value.Contains(';') ||
        value.Contains('"') ||
        value.Contains('\'') ||
        (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])));

    private static string Quote(string value) =>
        "\"" + value.Replace("\"", "\"\"") + "\"";

    private static string NormalizeKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        string trimmed = key.Trim();
        if (trimmed.IndexOfAny([';', '=', '"', '\'']) >= 0)
        {
            throw new ArgumentException("Key must not contain ';', '=', or quote characters.", nameof(key));
        }

        return trimmed;
    }
}
