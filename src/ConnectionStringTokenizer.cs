using System.Globalization;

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
        var current = new System.Text.StringBuilder();
        char? openQuote = null;

        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];

            if (openQuote is char quote)
            {
                if (c == quote)
                {
                    // A doubled quote inside a quoted value is an escaped quote, not the closing one.
                    if (i + 1 < raw.Length && raw[i + 1] == quote)
                    {
                        current.Append(c).Append(c);
                        i++;
                        continue;
                    }

                    openQuote = null;
                }

                current.Append(c);
                continue;
            }

            if (c == '"' || c == '\'')
            {
                openQuote = c;
                current.Append(c);
                continue;
            }

            if (c == ';')
            {
                AddIfNotEmpty(pairs, current);
                continue;
            }

            current.Append(c);
        }

        AddIfNotEmpty(pairs, current);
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

        int equalsIndex = pair.IndexOf('=');
        if (equalsIndex < 0)
        {
            return (null, null);
        }

        string key = pair[..equalsIndex].Trim();
        string value = pair[(equalsIndex + 1)..].Trim();

        if (TryUnquote(value, out string unquoted))
        {
            value = unquoted;
        }

        return (key, value);
    }

    /// <summary>
    /// Extracts host and port from a value formatted as "host,port", "host:port", or "[ipv6]:port".
    /// </summary>
    /// <param name="value">The raw server/host value.</param>
    /// <param name="port">When this method returns, contains the parsed port, or null if none was present.</param>
    /// <returns>The extracted host name, with any port suffix removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static string ExtractHostAndPort(string value, out int? port)
    {
        ArgumentNullException.ThrowIfNull(value);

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

    /// <summary>
    /// Unquotes a value that is exactly one quoted literal (opening quote, content, closing quote at the end).
    /// </summary>
    private static bool TryUnquote(string value, out string result)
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

    private static void AddIfNotEmpty(List<string> pairs, System.Text.StringBuilder current)
    {
        var value = current.ToString().Trim();
        if (!string.IsNullOrEmpty(value))
        {
            pairs.Add(value);
        }
        current.Clear();
    }
}
