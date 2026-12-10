using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for argument validation and self-comparison handling in <see cref="ConnectionStringComparator"/>.
/// </summary>
public class ConnectionStringComparatorValidationTests
{
    private const string Valid = "Server=a;Database=x;";
    private const string Other = "Server=b;Database=x;";

    [Fact]
    public void Compare_NullFirst_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.Compare(null!, Valid));

        Assert.Equal("connectionStringA", ex.ParamName);
    }

    [Fact]
    public void Compare_NullSecond_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.Compare(Valid, null!));

        Assert.Equal("connectionStringB", ex.ParamName);
    }

    [Fact]
    public void Compare_EmptyFirst_ThrowsArgumentExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringComparator.Compare(string.Empty, Valid));

        Assert.Equal("connectionStringA", ex.ParamName);
    }

    [Fact]
    public void Compare_EmptySecond_ThrowsArgumentExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringComparator.Compare(Valid, string.Empty));

        Assert.Equal("connectionStringB", ex.ParamName);
    }

    [Fact]
    public void CompareSemantically_NullFirst_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.CompareSemantically(null!, Valid));

        Assert.Equal("connectionStringA", ex.ParamName);
    }

    [Fact]
    public void CompareSemantically_NullSecond_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringComparator.CompareSemantically(Valid, null!));

        Assert.Equal("connectionStringB", ex.ParamName);
    }

    [Fact]
    public void CompareSemantically_EmptyFirst_ThrowsArgumentExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringComparator.CompareSemantically(string.Empty, Valid));

        Assert.Equal("connectionStringA", ex.ParamName);
    }

    [Fact]
    public async Task CompareAsync_NullLeft_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = await Assert.ThrowsAsync<ArgumentNullException>(() => ConnectionStringComparator.CompareAsync(null!, Valid));

        Assert.Equal("left", ex.ParamName);
    }

    [Fact]
    public async Task CompareAsync_NullRight_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = await Assert.ThrowsAsync<ArgumentNullException>(() => ConnectionStringComparator.CompareAsync(Valid, null!));

        Assert.Equal("right", ex.ParamName);
    }

    [Fact]
    public async Task CompareAsync_EmptyRight_ThrowsArgumentExceptionWithParamName()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => ConnectionStringComparator.CompareAsync(Valid, string.Empty));

        Assert.Equal("right", ex.ParamName);
    }

    [Fact]
    public void Compare_SameReference_ReportsNoDifferences()
    {
        var output = ConnectionStringComparator.Compare(Valid, Valid, showAll: false);

        Assert.Contains("No differences found", output);
        Assert.DoesNotContain("(only in", output);
        Assert.DoesNotContain("✗", output);
    }

    [Fact]
    public void Compare_SameReferenceWithShowAll_ListsEveryKey()
    {
        var output = ConnectionStringComparator.Compare(Valid, Valid, showAll: true);

        Assert.Contains("✓ database = x", output);
        Assert.DoesNotContain("✗", output);
        Assert.DoesNotContain("(only in", output);
    }

    [Fact]
    public void CompareSemantically_SameReference_ReturnsEmptyDiff()
    {
        var result = ConnectionStringComparator.CompareSemantically(Valid, Valid);

        Assert.Empty(result.SemanticallyEqualKeys);
        Assert.Empty(result.DifferentValues);
        Assert.Empty(result.KeysOnlyInA);
        Assert.Empty(result.KeysOnlyInB);
        Assert.False(result.HasDifferences);
        Assert.True(result.AreSemanticallyEquivalent);
    }

    [Fact]
    public async Task CompareAsync_SameReference_ReturnsEmptyDiff()
    {
        var result = await ConnectionStringComparator.CompareAsync(Valid, Valid);

        Assert.Empty(result.SemanticallyEqualKeys);
        Assert.Empty(result.DifferentValues);
        Assert.Empty(result.KeysOnlyInA);
        Assert.Empty(result.KeysOnlyInB);
        Assert.False(result.HasDifferences);
    }

    [Fact]
    public void CompareSemantically_EqualButDistinctInstances_StillReportsDifferences()
    {
        var left = new string(Other.ToCharArray());
        var right = new string(Valid.ToCharArray());

        var result = ConnectionStringComparator.CompareSemantically(left, right);

        Assert.True(result.HasDifferences);
        Assert.Contains("Server", result.DifferentValues.Select(d => d.KeyA.Key), StringComparer.OrdinalIgnoreCase);
    }
}
