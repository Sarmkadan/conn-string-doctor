#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Immutable rules that change how <see cref="ConnectionStringComparator"/> decides whether two connection strings differ.
/// Instances are created by <see cref="ComparatorOptionsBuilder.Build"/>.
/// </summary>
public sealed class ComparatorOptions
{
	internal ComparatorOptions(
		IReadOnlySet<string> ignoredKeys,
		bool caseInsensitiveValues,
		IReadOnlyDictionary<string, string> missingKeyDefaults)
	{
		IgnoredKeys = ignoredKeys;
		CaseInsensitiveValues = caseInsensitiveValues;
		MissingKeyDefaults = missingKeyDefaults;
	}

	/// <summary>
	/// Gets the canonical key names that are excluded from the comparison on both sides.
	/// Matching is case-insensitive.
	/// </summary>
	public IReadOnlySet<string> IgnoredKeys { get; }

	/// <summary>
	/// Gets a value indicating whether values are compared case-insensitively. Keys are always compared case-insensitively.
	/// </summary>
	public bool CaseInsensitiveValues { get; }

	/// <summary>
	/// Gets the canonical key names mapped to the value assumed when that key is absent from a connection string.
	/// </summary>
	/// <remarks>
	/// A default is applied to both sides before comparison. A key listed in <see cref="IgnoredKeys"/> is excluded even if it has a default.
	/// </remarks>
	public IReadOnlyDictionary<string, string> MissingKeyDefaults { get; }
}
