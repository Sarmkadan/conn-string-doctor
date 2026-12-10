using System.Data.Common;
using System.Text;

namespace ConnStringDoctor;

/// <summary>
/// Provides comparison functionality for connection strings.
/// </summary>
/// <remarks>
/// Both inputs are normalized to a canonical form before keys are compared, so different spellings of the
/// same setting (for example <c>Server</c> and <c>Data Source</c>) are treated as the same key.
/// <example>
/// <code>
/// var report = ConnectionStringComparator.Compare(
///     "Server=db1;Database=app;User Id=svc",
///     "Data Source=db2;Initial Catalog=app;User ID=svc");
/// Console.WriteLine(report);
/// </code>
/// </example>
/// </remarks>
public static class ConnectionStringComparator
{
	// Replacement shown for sensitive values when redaction is enabled.
	private const string RedactedValue = "***REDACTED***";

	private static readonly RedactionOptions MaskOptions = new() { Mask = RedactedValue };

	/// <summary>
	/// Compares two connection strings semantically by normalizing both inputs first.
	/// </summary>
	/// <param name="connectionStringA">First connection string to compare</param>
	/// <param name="connectionStringB">Second connection string to compare</param>
	/// <param name="redact">Whether to redact sensitive information</param>
	/// <param name="showAll">Whether to show all keys including matching ones</param>
	/// <returns>A detailed comparison report</returns>
	/// <remarks>
	/// <example>
	/// <code>
	/// string report = ConnectionStringComparator.Compare(
	///     "Server=db1;Database=app",
	///     "Data Source=db1;Initial Catalog=app",
	///     redact: true,
	///     showAll: false);
	/// // report ends with "No differences found (use --show-all to see all keys)"
	/// </code>
	/// </example>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown if either connection string is null</exception>
	/// <exception cref="ArgumentException">Thrown if either connection string is empty</exception>
	/// <exception cref="ArgumentException">Thrown if either connection string cannot be parsed</exception>
	public static string Compare(string connectionStringA, string connectionStringB, bool redact = true, bool showAll = false)
	{
		ArgumentException.ThrowIfNullOrEmpty(connectionStringA, nameof(connectionStringA));
		ArgumentException.ThrowIfNullOrEmpty(connectionStringB, nameof(connectionStringB));

		// Normalize each side once in unmasked form; it feeds the comparison. The masked form is only needed for display.
		var unmaskedA = ConnectionStringNormalizer.Normalize(connectionStringA);
		var normalizedA = redact ? ConnectionStringNormalizer.Normalize(connectionStringA, redact: true) : unmaskedA;
		var unmaskedB = ConnectionStringNormalizer.Normalize(connectionStringB);
		var normalizedB = redact ? ConnectionStringNormalizer.Normalize(connectionStringB, redact: true) : unmaskedB;

		// Parse both connection strings for metadata
		if (!ConnectionStringParser.TryParse(connectionStringA, out var infoA, out var errorA))
		{
			throw new ArgumentException(errorA, nameof(connectionStringA));
		}

		if (!ConnectionStringParser.TryParse(connectionStringB, out var infoB, out var errorB))
		{
			throw new ArgumentException(errorB, nameof(connectionStringB));
		}

		// Compare unmasked values so that different secrets are still reported as different; masking happens when formatting.
		var dictA = ParseToDictionary(unmaskedA);
		var dictB = ParseToDictionary(unmaskedB);

		// Union of keys, pre-sized for disjoint inputs. A's spelling wins for keys present in both, as before.
		var allKeys = new List<string>(dictA.Count + dictB.Count);
		allKeys.AddRange(dictA.Keys);
		foreach (var key in dictB.Keys)
		{
			if (!dictA.ContainsKey(key))
			{
				allKeys.Add(key);
			}
		}
		allKeys.Sort(StringComparer.OrdinalIgnoreCase);

		var builder = new StringBuilder();
		builder.AppendLine("=== Connection String Comparison ===");
		builder.AppendLine();

		// Header with basic info
		builder.AppendLine("Connection String A:");
		builder.AppendLine($" Original: {Truncate(redact ? ConnectionStringRedactor.Redact(connectionStringA, MaskOptions) : connectionStringA, 80)}");
		builder.AppendLine($" Normalized: {Truncate(normalizedA, 80)}");
		builder.AppendLine($" Provider: {infoA.Provider}");
		builder.AppendLine($" Server: {infoA.Server}{(infoA.Port.HasValue ? $":{infoA.Port}" : "")}");
		builder.AppendLine($" Database: {infoA.Database}");
		builder.AppendLine($" User: {infoA.User}");
		builder.AppendLine();

		builder.AppendLine("Connection String B:");
		builder.AppendLine($" Original: {Truncate(redact ? ConnectionStringRedactor.Redact(connectionStringB, MaskOptions) : connectionStringB, 80)}");
		builder.AppendLine($" Normalized: {Truncate(normalizedB, 80)}");
		builder.AppendLine($" Provider: {infoB.Provider}");
		builder.AppendLine($" Server: {infoB.Server}{(infoB.Port.HasValue ? $":{infoB.Port}" : "")}");
		builder.AppendLine($" Database: {infoB.Database}");
		builder.AppendLine($" User: {infoB.User}");
		builder.AppendLine();

		builder.AppendLine("=== Semantic Comparison ===");
		builder.AppendLine();

		bool hasDifferences = false;

		foreach (var key in allKeys)
		{
			// One lookup per dictionary; a missing key yields null from TryGetValue.
			bool inA = dictA.TryGetValue(key, out var valueA);
			bool inB = dictB.TryGetValue(key, out var valueB);

			if (!showAll && !inA && !inB)
			{
				continue;
			}

			bool differs = inA != inB || valueA != valueB;
			if (!hasDifferences && differs)
			{
				hasDifferences = true;
			}

			// Identical keys are only reported with showAll, so skip the sensitivity check for them.
			if (!differs && !showAll)
			{
				continue;
			}

			// Sensitivity is decided once per key rather than for every value formatted.
			bool mask = redact && IsSensitiveKey(key);

			if (inA && inB)
			{
				// Key exists in both
				if (valueA == valueB)
				{
					builder.AppendLine($"✓ {key} = {FormatValue(MaskIf(mask, valueA))}");
				}
				else
				{
					builder.AppendLine(mask ? $"✗ {key} (values differ)" : $"✗ {key}");
					builder.AppendLine($" A: {FormatValue(MaskIf(mask, valueA))}");
					builder.AppendLine($" B: {FormatValue(MaskIf(mask, valueB))}");
				}
			}
			else if (inA)
			{
				// Only in A
				builder.AppendLine($"⊖ {key} (only in A)");
				builder.AppendLine($" A: {FormatValue(MaskIf(mask, valueA))}");
				builder.AppendLine(" B: <not present>");
			}
			else
			{
				// Only in B
				builder.AppendLine($"⊕ {key} (only in B)");
				builder.AppendLine(" A: <not present>");
				builder.AppendLine($" B: {FormatValue(MaskIf(mask, valueB))}");
			}
		}

		if (!hasDifferences && !showAll)
		{
			builder.AppendLine("No differences found (use --show-all to see all keys)");
		}

		return builder.ToString();
	}

	/// <summary>
	/// Compares two connection strings semantically and returns a structured result.
	/// </summary>
	/// <param name="connectionStringA">First connection string to compare</param>
	/// <param name="connectionStringB">Second connection string to compare</param>
	/// <param name="redact">Whether to redact sensitive information</param>
	/// <returns>A ComparisonResult containing three buckets of differences</returns>
	/// <remarks>
	/// When both arguments are the same string instance, the returned result is an empty diff:
	/// no differing, missing, or semantically-equal keys are reported, and <see cref="ComparisonResult.HasDifferences"/> is false.
	/// <example>
	/// <code>
	/// ComparisonResult result = ConnectionStringComparator.CompareSemantically(
	///     "Server=db1;Database=app;User Id=svc",
	///     "Data Source=db2;Initial Catalog=app;User ID=svc");
	/// // result.DifferentValues: server (db1 vs db2)
	/// // result.SemanticallyEqualKeys: database, user id
	/// </code>
	/// </example>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown if either connection string is null</exception>
	/// <exception cref="ArgumentException">Thrown if either connection string is empty</exception>
	public static ComparisonResult CompareSemantically(string connectionStringA, string connectionStringB, bool redact = true)
	{
		ArgumentException.ThrowIfNullOrEmpty(connectionStringA, nameof(connectionStringA));
		ArgumentException.ThrowIfNullOrEmpty(connectionStringB, nameof(connectionStringB));

		// Self-comparison: identical references yield an empty diff.
		if (ReferenceEquals(connectionStringA, connectionStringB))
		{
			return new ComparisonResult();
		}

		// Normalize both connection strings to canonical form; masking is applied to the reported values only
		var normalizedA = ConnectionStringNormalizer.Normalize(connectionStringA);
		var normalizedB = ConnectionStringNormalizer.Normalize(connectionStringB);

		// Parse normalized strings to dictionaries for comparison
		return BuildSemanticResult(ParseToDictionary(normalizedA), ParseToDictionary(normalizedB), redact);
	}

	/// <summary>
	/// Starts a fluent configuration of <see cref="ComparatorOptions"/> for use with <see cref="CompareSemantically(string, string, ComparatorOptions, bool)"/>.
	/// </summary>
	/// <returns>A new <see cref="ComparatorOptionsBuilder"/> with no rules set.</returns>
	public static ComparatorOptionsBuilder Configure()
	{
		return new ComparatorOptionsBuilder();
	}

	/// <summary>
	/// Compares two connection strings semantically, applying the rules in <paramref name="options"/>.
	/// </summary>
	/// <param name="connectionStringA">First connection string to compare</param>
	/// <param name="connectionStringB">Second connection string to compare</param>
	/// <param name="options">Rules for ignored keys, value case sensitivity and missing-key defaults</param>
	/// <param name="redact">Whether sensitive values in the result are replaced by the mask</param>
	/// <returns>A ComparisonResult containing three buckets of differences</returns>
	/// <remarks>
	/// Ignored keys are removed from both sides before comparison. Missing-key defaults are added to both sides before
	/// ignored keys are removed, so an ignored key never reports a difference even if it has a default.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="options"/> is null</exception>
	/// <exception cref="ArgumentException">Thrown if either connection string is empty or cannot be parsed</exception>
	public static ComparisonResult CompareSemantically(string connectionStringA, string connectionStringB, ComparatorOptions options, bool redact = true)
	{
		ArgumentException.ThrowIfNullOrEmpty(connectionStringA, nameof(connectionStringA));
		ArgumentException.ThrowIfNullOrEmpty(connectionStringB, nameof(connectionStringB));
		ArgumentNullException.ThrowIfNull(options);

		// Self-comparison: identical references yield an empty diff.
		if (ReferenceEquals(connectionStringA, connectionStringB))
		{
			return new ComparisonResult();
		}

		var dictA = ApplyOptions(ParseToDictionary(ConnectionStringNormalizer.Normalize(connectionStringA)), options);
		var dictB = ApplyOptions(ParseToDictionary(ConnectionStringNormalizer.Normalize(connectionStringB)), options);

		var valueComparer = options.CaseInsensitiveValues ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
		return BuildSemanticResult(dictA, dictB, redact, valueComparer);
	}

	/// <summary>
	/// Validates a key name and returns its canonical form, the same spelling used as a key in comparison results.
	/// </summary>
	/// <param name="key">The key name, such as <c>Server</c> or <c>Data Source</c></param>
	/// <returns>The canonical key name</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="key"/> is null, empty, whitespace, contains <c>=</c> or <c>;</c>, or does not normalize to a single key</exception>
	internal static string CanonicalKey(string key)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key, nameof(key));
		if (key.IndexOfAny(['=', ';']) >= 0)
		{
			throw new ArgumentException("Key name must not contain '=' or ';'.", nameof(key));
		}

		var keys = ParseToDictionary(ConnectionStringNormalizer.Normalize($"{key.Trim()}=x")).Keys;
		if (keys.Count != 1)
		{
			throw new ArgumentException("Key name does not form a single connection string key.", nameof(key));
		}

		return keys.Single();
	}

	/// <summary>
	/// Adds the configured missing-key defaults to a parsed side, then removes the ignored keys.
	/// </summary>
	/// <param name="dictionary">Parsed key/value pairs of one connection string; modified in place</param>
	/// <param name="options">The rules to apply</param>
	/// <returns>The same dictionary instance, for chaining</returns>
	private static Dictionary<string, string> ApplyOptions(Dictionary<string, string> dictionary, ComparatorOptions options)
	{
		foreach (var (key, defaultValue) in options.MissingKeyDefaults)
		{
			dictionary.TryAdd(key, defaultValue);
		}

		foreach (var key in options.IgnoredKeys)
		{
			dictionary.Remove(key);
		}

		return dictionary;
	}

	/// <summary>
	/// Asynchronously compares two connection strings semantically and returns a structured result.
	/// Both inputs are normalized and parsed concurrently; cancellation is checked between phases.
	/// </summary>
	/// <param name="left">First connection string to compare</param>
	/// <param name="right">Second connection string to compare</param>
	/// <param name="cancellationToken">Token used to cancel the comparison</param>
	/// <returns>A task producing a ComparisonResult containing three buckets of differences</returns>
	/// <remarks>
	/// When both arguments are the same string instance, the result is an empty diff (see <see cref="CompareSemantically(string, string, bool)"/>).
	/// <example>
	/// <code>
	/// using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
	/// ComparisonResult result = await ConnectionStringComparator.CompareAsync(
	///     "Server=db1;Database=app",
	///     "Server=db1;Database=app;Pooling=false",
	///     cts.Token);
	/// bool same = result.AreSemanticallyEquivalent;
	/// </code>
	/// </example>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown (on the returned task) if either connection string is null</exception>
	/// <exception cref="ArgumentException">Thrown (on the returned task) if either connection string is empty</exception>
	/// <exception cref="OperationCanceledException">Thrown if the cancellation token is canceled</exception>
	public static async Task<ComparisonResult> CompareAsync(string left, string right, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(left, nameof(left));
		ArgumentException.ThrowIfNullOrEmpty(right, nameof(right));
		cancellationToken.ThrowIfCancellationRequested();

		// Self-comparison: identical references yield an empty diff.
		if (ReferenceEquals(left, right))
		{
			return new ComparisonResult();
		}

		// Phase 1: normalize and parse both sides concurrently
		var leftTask = Task.Run(() => ParseToDictionary(ConnectionStringNormalizer.Normalize(left)));
		var rightTask = Task.Run(() => ParseToDictionary(ConnectionStringNormalizer.Normalize(right)));
		await Task.WhenAll(leftTask, rightTask).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		// Phase 2: build the comparison from the parsed inputs (always masked)
		return BuildSemanticResult(leftTask.Result, rightTask.Result, redact: true);
	}

	/// <summary>
	/// Builds a structured semantic comparison from two parsed, normalized key/value dictionaries.
	/// </summary>
	/// <param name="dictA">Parsed key/value pairs of the first connection string, unmasked</param>
	/// <param name="dictB">Parsed key/value pairs of the second connection string, unmasked</param>
	/// <param name="redact">Whether sensitive values in <see cref="ComparisonResult.DifferentValues"/> are replaced by the mask</param>
	/// <param name="valueComparer">Comparer deciding whether two values of the same key are equal</param>
	/// <returns>A ComparisonResult containing three buckets of differences</returns>
	private static ComparisonResult BuildSemanticResult(Dictionary<string, string> dictA, Dictionary<string, string> dictB, bool redact, StringComparer? valueComparer = null)
	{
		valueComparer ??= StringComparer.Ordinal;

		var result = new ComparisonResult();

		// Get all unique keys from both dictionaries
		var allKeys = dictA.Keys.Concat(dictB.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

		foreach (var key in allKeys)
		{
			var valueA = dictA.TryGetValue(key, out var v) ? v : null;
			var valueB = dictB.TryGetValue(key, out var v2) ? v2 : null;

			bool inA = dictA.ContainsKey(key);
			bool inB = dictB.ContainsKey(key);

			if (inA && inB)
			{
				// Key exists in both - check if values are equal
				if (valueComparer.Equals(valueA, valueB))
				{
					// Semantically equal - different spelling (canonical form is the same)
					result.SemanticallyEqualKeys.Add(key);
				}
				else
				{
					// Genuinely different values
					result.DifferentValues.Add((new KeyValuePair<string, string>(key, DisplayValue(key, valueA, redact) ?? string.Empty),
						new KeyValuePair<string, string>(key, DisplayValue(key, valueB, redact) ?? string.Empty)));
				}
			}
			else if (inA)
			{
				// Key only in A
				result.KeysOnlyInA.Add(key);
			}
			else
			{
				// Key only in B
				result.KeysOnlyInB.Add(key);
			}
		}

		return result;
	}

	/// <summary>
	/// Parses a connection string to a dictionary without redacting.
	/// </summary>
	/// <param name="connectionString">The connection string to parse</param>
	/// <returns>A dictionary of key-value pairs</returns>
	private static Dictionary<string, string> ParseToDictionary(string connectionString)
	{
		var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return result;
		}

		try
		{
			var builder = new DbConnectionStringBuilder
			{
				ConnectionString = connectionString
			};

			foreach (string key in builder.Keys)
			{
				result[key] = builder[key]?.ToString() ?? string.Empty;
			}
		}
		catch (ArgumentException)
		{
			// If parsing fails, return empty dictionary
		}

		return result;
	}

	/// <summary>
	/// Returns the value to show for a key: the redaction mask when redaction is on and the key is sensitive, otherwise the value.
	/// </summary>
	/// <param name="key">The canonical key name</param>
	/// <param name="value">The unmasked value, or null</param>
	/// <param name="redact">Whether redaction is enabled</param>
	/// <returns>The masked or original value</returns>
	private static string? DisplayValue(string key, string? value, bool redact)
	{
		return redact && value is not null && IsSensitiveKey(key) ? RedactedValue : value;
	}

	/// <summary>
	/// Replaces a value with the redaction mask when the caller has already decided the key is sensitive.
	/// </summary>
	/// <param name="mask">True to replace the value</param>
	/// <param name="value">The unmasked value, or null</param>
	/// <returns>The mask when <paramref name="mask"/> is true and the value is not null; otherwise the value</returns>
	private static string? MaskIf(bool mask, string? value)
	{
		return mask && value is not null ? RedactedValue : value;
	}

	/// <summary>
	/// Determines whether a key holds a secret, using the same rules as <see cref="ConnectionStringRedactor"/>.
	/// </summary>
	/// <param name="key">The canonical key name</param>
	/// <returns>True if the key's value must be masked; otherwise, false</returns>
	private static bool IsSensitiveKey(string key)
	{
		return ConnectionStringRedactor.ContainsSecrets($"{key}=placeholder");
	}

	/// <summary>
	/// Formats a value for display, truncating long values.
	/// </summary>
	/// <param name="value">The value to format</param>
	/// <returns>The formatted value</returns>
	private static string FormatValue(string? value)
	{
		if (value == null)
		{
			return "<null>";
		}

		if (value.Length > 100)
		{
			return $"{value.Substring(0, 97)}... ({value.Length} chars)";
		}

		return value;
	}

	/// <summary>
	/// Truncates a string if it's too long.
	/// </summary>
	/// <param name="value">The string to truncate</param>
	/// <param name="maxLength">The maximum length</param>
	/// <returns>The truncated string</returns>
	private static string Truncate(string value, int maxLength)
	{
		if (value.Length <= maxLength)
		{
			return value;
		}

		return value.Substring(0, maxLength - 3) + "...";
	}
}

/// <summary>
/// Represents the result of a semantic comparison between two connection strings.
/// </summary>
/// <remarks>
/// Keys are partitioned into four buckets: semantically equal, different values, only in A, and only in B.
/// <example>
/// <code>
/// ComparisonResult result = ConnectionStringComparator.CompareSemantically(
///     "Server=db1;Database=app",
///     "Server=db2;Database=app");
/// if (result.HasDifferences)
/// {
///     foreach (var (a, b) in result.DifferentValues)
///     {
///         Console.WriteLine($"{a.Key}: {a.Value} -&gt; {b.Value}");
///     }
/// }
/// </code>
/// </example>
/// </remarks>
public class ComparisonResult
{
	/// <summary>
	/// Gets the list of keys that are semantically equal but may have different spelling.
	/// These keys have the same canonical form and same value after normalization.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1", "Data Source=db1");
	/// // result.SemanticallyEqualKeys contains "server"
	/// </code>
	/// </example>
	/// </remarks>
	public List<string> SemanticallyEqualKeys { get; } = new List<string>();

	/// <summary>
	/// Gets the list of key-value pairs that have genuinely different values.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1", "Server=db2");
	/// foreach (var (a, b) in result.DifferentValues)
	/// {
	///     Console.WriteLine($"{a.Key}: {a.Value} vs {b.Value}"); // server: db1 vs db2
	/// }
	/// </code>
	/// </example>
	/// </remarks>
	public List<(KeyValuePair<string, string> KeyA, KeyValuePair<string, string> KeyB)> DifferentValues { get; } = new List<(KeyValuePair<string, string>, KeyValuePair<string, string>)>();

	/// <summary>
	/// Gets the list of keys that are only present in the first connection string.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1;Database=app", "Server=db1");
	/// // result.KeysOnlyInA contains "database"
	/// </code>
	/// </example>
	/// </remarks>
	public List<string> KeysOnlyInA { get; } = new List<string>();

	/// <summary>
	/// Gets the list of keys that are only present in the second connection string.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1", "Server=db1;Database=app");
	/// // result.KeysOnlyInB contains "database"
	/// </code>
	/// </example>
	/// </remarks>
	public List<string> KeysOnlyInB { get; } = new List<string>();

	/// <summary>
	/// Gets a value indicating whether the connection strings are semantically equivalent.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1", "Data Source=db1");
	/// bool same = result.AreSemanticallyEquivalent; // true
	/// </code>
	/// </example>
	/// </remarks>
	public bool AreSemanticallyEquivalent => DifferentValues.Count == 0 && KeysOnlyInA.Count == 0 && KeysOnlyInB.Count == 0;

	/// <summary>
	/// Gets a value indicating whether there are any differences at all.
	/// </summary>
	/// <remarks>
	/// <example>
	/// <code>
	/// var result = ConnectionStringComparator.CompareSemantically("Server=db1", "Server=db2");
	/// bool changed = result.HasDifferences; // true
	/// </code>
	/// </example>
	/// </remarks>
	public bool HasDifferences => !AreSemanticallyEquivalent;
}