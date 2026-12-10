using System.Globalization;
using System.Runtime.CompilerServices;

namespace ConnStringDoctor;

/// <summary>
/// Shared low-level tokenizer for ADO.NET style connection strings ("key=value;key=value"),
/// handling quoted values. Used by <see cref="IConnectionStringProvider"/>
/// implementations so the splitting/quoting rules live in exactly one place.
/// Backslashes are literal, as in ADO.NET; a quote inside a quoted value is escaped by doubling it.
/// </summary>
public static class ConnectionStringTokenizer
{
    /// <summary>
    /// Splits a connection string into trimmed "key=value" segments on semicolons that are not
    /// inside a single- or double-quoted value. Backslashes are kept as-is; doubled quotes inside a
    /// quoted value are kept doubled here and unescaped by <see cref="SplitPair"/>.
    /// </summary>
    /// <param name="raw">The raw connection string to split.</param>
    /// <returns>The list of non-empty "key=value" segments, in source order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="raw"/> is null.</exception>
    public static List<string> Split(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        var pairs = new List<string>();
        var span = raw.AsSpan();
        int start = 0;
        char? openQuote = null;

        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];

            if (openQuote is char quote)
            {
                if (c == quote)
                {
                    // A doubled quote inside a quoted value is an escaped quote, not the closing one.
                    if (i + 1 < span.Length && span[i + 1] == quote)
                    {
                        i++;
                        continue;
                    }

                    openQuote = null;
                }
                continue;
            }

            if (c == '"' || c == '\'')
            {
                openQuote = c;
                continue;
            }

            if (c == ';')
            {
                AddIfNotEmpty(pairs, span, start, i);
                start = i + 1;
            }
        }

        AddIfNotEmpty(pairs, span, start, span.Length);
        return pairs;
    }

    /// <summary>
    /// Splits a single "key=value" segment into its key and value. A value wrapped in matching
    /// quotes is unquoted and its doubled quotes are collapsed to one; a value whose quotes are not
    /// a single complete quoted literal (for example an unterminated quote) is returned unchanged.
    /// </summary>
    /// <param name="pair">The "key=value" segment to split.</param>
    /// <returns>The trimmed key and value, or (null, null) when the segment has no '=' separator.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pair"/> is null.</exception>
    public static (string? Key, string? Value) SplitPair(string pair)
    {
        ArgumentNullException.ThrowIfNull(pair);

        var span = pair.AsSpan();
        int equalsIndex = span.IndexOf('=');
        if (equalsIndex < 0)
        {
            return (null, null);
        }

        var keySpan = span[..equalsIndex].Trim();
        var valueSpan = span[(equalsIndex + 1)..].Trim();

        string key = keySpan.ToString();
        string value;

        if (TryUnquote(valueSpan, out string unquoted))
        {
            value = unquoted;
        }
        else
        {
            value = valueSpan.ToString();
        }

        return (key, value);
    }

    /// <summary>
    /// Splits a single "key=value" segment into its key and value using spans to avoid allocations.
    /// A value wrapped in matching quotes is unquoted and its doubled quotes are collapsed to one;
    /// a value whose quotes are not a single complete quoted literal is returned unchanged.
    /// </summary>
    /// <param name="pair">The "key=value" segment to split.</param>
    /// <param name="key">The trimmed key span.</param>
    /// <param name="value">The trimmed value span.</param>
    /// <returns><c>true</c> if the segment has an '=' separator; otherwise <c>false</c>.</returns>
    public static bool SplitPairSpan(ReadOnlySpan<char> pair, out ReadOnlySpan<char> key, out ReadOnlySpan<char> value)
    {
        int equalsIndex = pair.IndexOf('=');
        if (equalsIndex < 0)
        {
            key = default;
            value = default;
            return false;
        }

        key = pair[..equalsIndex].Trim();
        value = pair[(equalsIndex + 1)..].Trim();
        return true;
    }

    /// <summary>
    /// Extracts the host name from a SQL Server style value, removing a leading protocol prefix
    /// (<c>tcp:</c>, <c>np:</c>, <c>lpc:</c>, <c>admin:</c>), any port suffix, and a <c>\INSTANCE</c> suffix.
    /// </summary>
    /// <param name="value">The raw server/host value.</param>
    /// <param name="port">When this method returns, contains the parsed port, or null if none was present.
    /// The value is not range-checked here.</param>
    /// <returns>The host name used for networking.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static string ExtractHostAndPort(string value, out int? port)
    {
        ArgumentNullException.ThrowIfNull(value);

        string host = ExtractHostAndPortCore(StripProtocolPrefix(value), out port);
        SplitInstance(host, out string hostName, out _);
        return hostName;
    }

    /// <summary>
    /// Extracts the SQL Server instance name from a value of the form <c>host\INSTANCE</c>, optionally
    /// followed by a port or preceded by a protocol prefix.
    /// </summary>
    /// <param name="value">The raw server/host value.</param>
    /// <returns>The instance name, or null when the value names no instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal static string? ExtractInstanceName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        string host = ExtractHostAndPortCore(StripProtocolPrefix(value), out _);
        SplitInstance(host, out _, out string? instanceName);
        return instanceName;
    }

    private static readonly string[] _protocolPrefixes = ["tcp:", "np:", "lpc:", "admin:"];

    /// <summary>
    /// Splits "host\INSTANCE" into the host and the instance name. A value that is not a host followed
    /// by a plain instance name, such as a drive-rooted Windows path ("C:\data\app.db"), is returned unchanged.
    /// </summary>
    private static void SplitInstance(string host, out string hostName, out string? instanceName)
    {
        hostName = host;
        instanceName = null;

        int backslashIndex = host.IndexOf('\\');
        if (backslashIndex <= 0)
        {
            return;
        }

        string candidateHost = host[..backslashIndex];
        string candidateInstance = host[(backslashIndex + 1)..].Trim();
        bool isDriveLetter = candidateHost.Length == 2 && char.IsLetter(candidateHost[0]) && candidateHost[1] == ':';
        bool isPlainName = candidateInstance.Length > 0 && !candidateInstance.Any(c => c is '\\' or '.' or ':' or '/');
        if (isDriveLetter || !isPlainName)
        {
            return;
        }

        hostName = candidateHost;
        instanceName = candidateInstance;
    }

    /// <summary>
    /// Removes a leading SQL Server protocol prefix such as <c>tcp:</c>, if present.
    /// </summary>
    private static string StripProtocolPrefix(string value)
    {
        foreach (var prefix in _protocolPrefixes)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && value.Length > prefix.Length)
            {
                return value[prefix.Length..];
            }
        }

        return value;
    }

    /// <summary>
    /// Splits "host,port", "host:port", or "[ipv6]:port" into host and port, without touching
    /// protocol prefixes or instance names.
    /// </summary>
    private static string ExtractHostAndPortCore(string value, out int? port)
    {
        port = null;

        int commaIndex = value.IndexOf(',');
        if (commaIndex >= 0)
        {
            if (int.TryParse(value[(commaIndex + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int commaPort))
            {
                port = commaPort;
            }
            return value[..commaIndex].Trim();
        }

        if (value.StartsWith('['))
        {
            int closeIndex = value.IndexOf(']');
            if (closeIndex > 0)
            {
                if (closeIndex + 2 < value.Length && value[closeIndex + 1] == ':' &&
                    int.TryParse(value[(closeIndex + 2)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v6Port))
                {
                    port = v6Port;
                }
                return value[1..closeIndex];
            }

            return value;
        }

        int colonIndex = value.IndexOf(':');
        if (colonIndex > 0 && colonIndex < value.Length - 1 && colonIndex == value.LastIndexOf(':') &&
            int.TryParse(value[(colonIndex + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hostPort))
        {
            port = hostPort;
            return value[..colonIndex];
        }

        return value;
    }

    private static void AddIfNotEmpty(List<string> pairs, ReadOnlySpan<char> span, int start, int end)
    {
        var segment = span[start..end].Trim();
        if (!segment.IsEmpty)
        {
            pairs.Add(segment.ToString());
        }
    }

    /// <summary>
    /// Unquotes a value that is exactly one quoted literal (opening quote, content, closing quote at the end).
    /// </summary>
    private static bool TryUnquote(ReadOnlySpan<char> value, out string result)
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

    /// <summary>
    /// Unquotes a value that is exactly one quoted literal (opening quote, content, closing quote at the end).
    /// </summary>
    private static bool TryUnquote(string value, out string result)
    {
        return TryUnquote(value.AsSpan(), out result);
    }
}
