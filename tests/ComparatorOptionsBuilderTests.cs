using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="ComparatorOptionsBuilder"/> and option-aware <see cref="ConnectionStringComparator"/> comparison.
/// </summary>
public class ComparatorOptionsBuilderTests
{
	[Fact]
	public void CompareSemantically_ChainedIgnoreAndCaseInsensitive_ReportsNoDifferences()
	{
		const string left = "Server=DB1;Database=App;User Id=svc;Application Name=worker-a;";
		const string right = "Server=db1;Database=app;User Id=svc;Application Name=worker-b;";

		var options = ConnectionStringComparator.Configure()
			.IgnoreKey("Application Name")
			.CaseInsensitiveValues()
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
		Assert.Empty(result.KeysOnlyInA);
		Assert.Empty(result.KeysOnlyInB);
	}

	[Fact]
	public void CompareSemantically_WithoutCaseInsensitiveValues_ReportsServerDifference()
	{
		const string left = "Server=DB1;Database=App;";
		const string right = "Server=db1;Database=App;";

		var options = ConnectionStringComparator.Configure().IgnoreKey("Application Name").Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.True(result.HasDifferences);
		Assert.Contains(result.DifferentValues, pair => pair.KeyA.Key == "server");
	}

	[Fact]
	public void CompareSemantically_IgnoreKeyUsingAlias_IgnoresDifferingServer()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Data Source=db2;Database=app;";

		var options = ConnectionStringComparator.Configure().IgnoreKey("Data Source").Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
	}

	[Fact]
	public void CompareSemantically_IgnoreKeysVariadic_IgnoresEachListedKey()
	{
		const string left = "Server=db1;Database=app;Pool Size=10;Application Name=a;";
		const string right = "Server=db2;Database=other;Pool Size=20;Application Name=b;";

		var options = ConnectionStringComparator.Configure()
			.IgnoreKeys("Server", "Database")
			.IgnoreKeys("Pool Size", "Application Name")
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
	}

	[Fact]
	public void CompareSemantically_TreatMissingAsDefaultMatchingValue_ReportsSemanticallyEqualKey()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Server=db1;Database=app;Encrypt=True;";

		var options = ConnectionStringComparator.Configure()
			.TreatMissingAsDefault("Encrypt", "True")
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
		Assert.Contains("encrypt", result.SemanticallyEqualKeys, StringComparer.OrdinalIgnoreCase);
	}

	[Fact]
	public void CompareSemantically_TreatMissingAsDefaultDifferentValue_ReportsDifferentValue()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Server=db1;Database=app;Encrypt=False;";

		var options = ConnectionStringComparator.Configure()
			.TreatMissingAsDefault("Encrypt", "True")
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.True(result.HasDifferences);
		Assert.Empty(result.KeysOnlyInA);
		Assert.Empty(result.KeysOnlyInB);
		Assert.Contains(result.DifferentValues, pair => string.Equals(pair.KeyA.Key, "encrypt", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void CompareSemantically_IgnoredKeyWithDefault_IgnoreWinsOverDefault()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Server=db1;Database=app;Encrypt=False;";

		var options = ConnectionStringComparator.Configure()
			.TreatMissingAsDefault("Encrypt", "True")
			.IgnoreKey("Encrypt")
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
	}

	[Fact]
	public void CompareSemantically_RepeatedTreatMissingAsDefault_LastDefaultWins()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Server=db1;Database=app;Encrypt=False;";

		var options = ConnectionStringComparator.Configure()
			.TreatMissingAsDefault("Encrypt", "True")
			.TreatMissingAsDefault("Encrypt", "False")
			.Build();

		var result = ConnectionStringComparator.CompareSemantically(left, right, options);

		Assert.False(result.HasDifferences);
	}

	[Fact]
	public void Build_CalledTwiceWithFurtherChanges_EarlierOptionsAreUnaffected()
	{
		const string left = "Server=db1;Database=app;";
		const string right = "Server=db2;Database=app;";

		var builder = ConnectionStringComparator.Configure().IgnoreKey("Server");
		var first = builder.Build();
		builder.IgnoreKey("Database").CaseInsensitiveValues();
		var second = builder.Build();

		Assert.False(ConnectionStringComparator.CompareSemantically(left, right, first).HasDifferences);
		Assert.Single(first.IgnoredKeys);
		Assert.False(first.CaseInsensitiveValues);
		Assert.Equal(2, second.IgnoredKeys.Count);
		Assert.True(second.CaseInsensitiveValues);
	}

	[Fact]
	public void CompareSemantically_EmptyBuilder_MatchesPlainComparison()
	{
		const string left = "Server=db1;Database=app;User Id=svc;";
		const string right = "Server=db2;Database=app;Pooling=false;";

		var plain = ConnectionStringComparator.CompareSemantically(left, right);
		var configured = ConnectionStringComparator.CompareSemantically(left, right, ConnectionStringComparator.Configure().Build());

		Assert.Equal(plain.DifferentValues.Count, configured.DifferentValues.Count);
		Assert.Equal(plain.KeysOnlyInA, configured.KeysOnlyInA);
		Assert.Equal(plain.KeysOnlyInB, configured.KeysOnlyInB);
		Assert.Equal(plain.SemanticallyEqualKeys, configured.SemanticallyEqualKeys);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Server=db1")]
	[InlineData("Server;Database")]
	public void IgnoreKey_InvalidKeyName_ThrowsArgumentException(string key)
	{
		Assert.ThrowsAny<ArgumentException>(() => ConnectionStringComparator.Configure().IgnoreKey(key));
	}

	[Fact]
	public void IgnoreKey_NullKey_ThrowsArgumentException()
	{
		Assert.ThrowsAny<ArgumentException>(() => ConnectionStringComparator.Configure().IgnoreKey(null!));
	}

	[Fact]
	public void IgnoreKeys_NullArray_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.Configure().IgnoreKeys(null!));
	}

	[Fact]
	public void TreatMissingAsDefault_NullDefault_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.Configure().TreatMissingAsDefault("Encrypt", null!));
	}

	[Fact]
	public void CompareSemantically_NullOptions_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() =>
			ConnectionStringComparator.CompareSemantically("Server=a", "Server=b", null!));
	}
}
