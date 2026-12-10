#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Fluent builder for <see cref="ComparatorOptions"/>. Obtain an instance from <see cref="ConnectionStringComparator.Configure"/>.
/// </summary>
/// <remarks>
/// <example>
/// <code>
/// var options = ConnectionStringComparator.Configure()
///     .IgnoreKeys("Application Name", "Pooling")
///     .CaseInsensitiveValues()
///     .TreatMissingAsDefault("Encrypt", "False")
///     .Build();
/// </code>
/// </example>
/// </remarks>
public sealed class ComparatorOptionsBuilder
{
	private readonly HashSet<string> _ignoredKeys = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, string> _missingKeyDefaults = new(StringComparer.OrdinalIgnoreCase);
	private bool _caseInsensitiveValues;

	internal ComparatorOptionsBuilder()
	{
	}

	/// <summary>
	/// Excludes a key from the comparison. The key is matched after normalization, so <c>Data Source</c> and <c>Server</c> are the same key.
	/// </summary>
	/// <param name="key">The key name to ignore; must not be empty or whitespace and must not contain <c>=</c> or <c>;</c>.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="key"/> is null, empty, whitespace, or not a valid key name.</exception>
	public ComparatorOptionsBuilder IgnoreKey(string key)
	{
		_ignoredKeys.Add(ConnectionStringComparator.CanonicalKey(key));
		return this;
	}

	/// <summary>
	/// Excludes several keys from the comparison. Each key is handled as in <see cref="IgnoreKey(string)"/>.
	/// </summary>
	/// <param name="keys">The key names to ignore. An empty array has no effect.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="keys"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown if any element is null, empty, whitespace, or not a valid key name.</exception>
	public ComparatorOptionsBuilder IgnoreKeys(params string[] keys)
	{
		ArgumentNullException.ThrowIfNull(keys);

		foreach (var key in keys)
		{
			IgnoreKey(key);
		}

		return this;
	}

	/// <summary>
	/// Compares values case-insensitively, so <c>Server=DB1</c> and <c>Server=db1</c> are treated as equal values.
	/// Keys are always matched case-insensitively.
	/// </summary>
	/// <returns>This builder, for chaining.</returns>
	public ComparatorOptionsBuilder CaseInsensitiveValues()
	{
		_caseInsensitiveValues = true;
		return this;
	}

	/// <summary>
	/// Treats a key that is absent from one connection string as if it were present with <paramref name="defaultValue"/>.
	/// Calling this again for the same key replaces the earlier default.
	/// </summary>
	/// <param name="key">The key name; validated as in <see cref="IgnoreKey(string)"/>.</param>
	/// <param name="defaultValue">The value assumed for the missing side. An empty string is allowed.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="key"/> is null, empty, whitespace, or not a valid key name.</exception>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="defaultValue"/> is null.</exception>
	public ComparatorOptionsBuilder TreatMissingAsDefault(string key, string defaultValue)
	{
		ArgumentNullException.ThrowIfNull(defaultValue);
		_missingKeyDefaults[ConnectionStringComparator.CanonicalKey(key)] = defaultValue;
		return this;
	}

	/// <summary>
	/// Creates the options from the settings collected so far. Later calls to the builder do not affect options already built.
	/// </summary>
	/// <returns>An immutable <see cref="ComparatorOptions"/> instance.</returns>
	public ComparatorOptions Build()
	{
		return new ComparatorOptions(
			new HashSet<string>(_ignoredKeys, StringComparer.OrdinalIgnoreCase),
			_caseInsensitiveValues,
			new Dictionary<string, string>(_missingKeyDefaults, StringComparer.OrdinalIgnoreCase));
	}
}
