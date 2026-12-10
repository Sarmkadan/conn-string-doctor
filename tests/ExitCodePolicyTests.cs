using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="ExitCodePolicy"/>.
/// </summary>
public class ExitCodePolicyTests
{
    [Fact]
    public void FromResults_OnlyInfo_ReturnsZero()
    {
        var results = new[] { DiagnosticResult.Info("A", "ok") };

        Assert.Equal(0, ExitCodePolicy.FromResults(results, Severity.Warning));
    }

    [Fact]
    public void FromResults_WarningsWithFailOnWarning_ReturnsOne()
    {
        var results = new[] { DiagnosticResult.Warning("A", "meh") };

        Assert.Equal(1, ExitCodePolicy.FromResults(results, Severity.Warning));
    }

    [Fact]
    public void FromResults_WarningsWithFailOnError_ReturnsZero()
    {
        var results = new[] { DiagnosticResult.Warning("A", "meh") };

        Assert.Equal(0, ExitCodePolicy.FromResults(results, Severity.Error));
    }

    [Fact]
    public void FromResults_ErrorsWithFailOnError_ReturnsTwo()
    {
        var results = new[] { DiagnosticResult.Error("A", "broken") };

        Assert.Equal(2, ExitCodePolicy.FromResults(results, Severity.Error));
    }

    [Fact]
    public void FromResults_EmptyResults_ReturnsZero()
    {
        Assert.Equal(0, ExitCodePolicy.FromResults(Array.Empty<DiagnosticResult>(), Severity.Warning));
    }

    [Fact]
    public void FromResults_NullResults_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            ExitCodePolicy.FromResults(null!, Severity.Warning));
    }
}
