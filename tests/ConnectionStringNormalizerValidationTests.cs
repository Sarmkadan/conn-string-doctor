#nullable enable
using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for argument validation in <see cref="ConnectionStringNormalizer"/>.
/// </summary>
public class ConnectionStringNormalizerValidationTests
{
    [Fact]
    public void Normalize_NullWithRedact_ThrowsArgumentNullExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => ConnectionStringNormalizer.Normalize(null!, redact: true));

        Assert.Equal("connectionString", ex.ParamName);
    }

    [Theory]
    [InlineData("\t")]
    [InlineData("\r\n")]
    [InlineData(" \t \n ")]
    public void Normalize_WhitespaceOnlyVariants_ThrowsArgumentExceptionWithClearMessage(string input)
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringNormalizer.Normalize(input));

        Assert.Equal("connectionString", ex.ParamName);
        Assert.Contains("empty or whitespace-only", ex.Message);
    }

    [Fact]
    public void Normalize_EmptyWithRedact_ThrowsArgumentExceptionWithParamName()
    {
        var ex = Assert.Throws<ArgumentException>(() => ConnectionStringNormalizer.Normalize(string.Empty, redact: true));

        Assert.Equal("connectionString", ex.ParamName);
    }
}
