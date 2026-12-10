#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ConnStringDoctor;

/// <summary>
/// Diagnostic check that detects duplicate keys (case-insensitive) in connection strings and reports which value wins.
/// </summary>
/// <remarks>
/// <para>
/// Works on <see cref="ConnectionStringInfo.RawPairs"/>, which keeps every occurrence in source order, so repeated
/// keys are seen even though the parser overwrites its own fields. Aliases of one field (for example
/// <c>Server</c> and <c>Data Source</c>) count as duplicates of each other. Every value is reported in order,
/// and the last one is the one that is used.
/// </para>
/// <para>
/// Values of password-like keys are never included in the message or warnings; they are replaced by a mask.
/// Infos that were not produced by <see cref="ConnectionStringParser"/> have no raw pairs and are not checked.
/// </para>
/// <para>Severity: each duplicated key is reported as a <see cref="Severity.Warning"/>.</para>
/// <example>Pooling set twice, with the last value winning (warning):
/// <code>Server=localhost;Database=app;Pooling=true;Pooling=false</code>
/// </example>
/// </remarks>
internal sealed class DuplicateKeyCheck : IDiagnosticCheck
{
    private const string SecretMask = "****";

    /// <summary>
    /// Maps each keyword that names a field to the field's canonical name, matching the parser's aliases.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> FieldByAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Server"] = "Server",
        ["Host"] = "Server",
        ["Hostname"] = "Server",
        ["Data Source"] = "Server",
        ["Address"] = "Server",
        ["Addr"] = "Server",
        ["Network Address"] = "Server",
        ["Database"] = "Database",
        ["DbName"] = "Database",
        ["Db"] = "Database",
        ["Initial Catalog"] = "Database",
        ["User ID"] = "User ID",
        ["Uid"] = "User ID",
        ["User"] = "User ID",
        ["Username"] = "User ID",
        ["User Name"] = "User ID",
        ["Password"] = "Password",
        ["Passwd"] = "Password",
        ["Pwd"] = "Password"
    };

    /// <inheritdoc />
    public string Name => "DuplicateKeys";

    /// <inheritdoc />
    public string Description => "Detects duplicate keys in connection strings and reports which value wins";

    /// <inheritdoc />
    public Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new DiagnosticResult(Name);

        // Check for duplicate keys (case-insensitive, aliases of one field included)
        var duplicateKeys = FindDuplicateKeys(info.RawPairs);

        if (duplicateKeys.Count > 0)
        {
            var message = new System.Text.StringBuilder();
            message.Append($"Found {duplicateKeys.Count} duplicate key(s): ");

            foreach (var (key, occurrences) in duplicateKeys)
            {
                bool secret = occurrences.Any(o => IsPasswordLike(o.Key));
                string keys = string.Join(", ", occurrences.Select(o => o.Key).Distinct(StringComparer.Ordinal));
                string values = string.Join(", ", occurrences.Select(o => secret ? SecretMask : $"'{o.Value}'"));

                message.Append($"'{key}' set {occurrences.Count} times ");
                message.Append($"(keys: {keys}; values: {values}; last value wins); ");
            }

            result.SetMessage(message.ToString());
            result.SetDetails("Connection string contains duplicate keys. Only the last occurrence is used by most parsers.");

            // Add warning for each duplicate key
            foreach (var (key, occurrences) in duplicateKeys)
            {
                result.AddWarning($"Duplicate key '{key}' found {occurrences.Count} times in connection string");
            }
        }

        return Task.FromResult(result);
    }

    /// <summary>
    /// Groups the raw pairs by field (aliases share a group, keys compare case-insensitively) and keeps the groups
    /// that occur more than once. Each group lists its occurrences in source order.
    /// </summary>
    private static Dictionary<string, List<KeyValuePair<string, string>>> FindDuplicateKeys(IReadOnlyList<KeyValuePair<string, string>> rawPairs)
    {
        var groups = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in rawPairs)
        {
            string group = FieldByAlias.TryGetValue(pair.Key, out var field) ? field : pair.Key;
            if (!groups.TryGetValue(group, out var occurrences))
            {
                occurrences = new List<KeyValuePair<string, string>>();
                groups[group] = occurrences;
            }
            occurrences.Add(pair);
        }

        return groups
            .Where(g => g.Value.Count > 1)
            .ToDictionary(g => g.Key, g => g.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns whether a key holds a secret, so its values must not be printed.
    /// </summary>
    private static bool IsPasswordLike(string key) =>
        key.Contains("passw", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("pwd", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("token", StringComparison.OrdinalIgnoreCase);
}
