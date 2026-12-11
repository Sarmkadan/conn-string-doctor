#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Controls when <see cref="ConnectionStringBuilderEx"/> wraps a value in double quotes.
/// </summary>
public enum ConnectionStringQuotingPolicy
{
    /// <summary>
    /// Quotes a value only when it needs it: it contains <c>;</c>, <c>=</c>, a quote character,
    /// or leading/trailing whitespace. This is the default.
    /// </summary>
    Auto,

    /// <summary>
    /// Quotes every value, even when no quoting is required.
    /// </summary>
    Always,

    /// <summary>
    /// Never quotes a value. <c>Build</c> throws <see cref="InvalidOperationException"/> when a value
    /// cannot be written unquoted, i.e. it contains <c>;</c>, a quote character, or leading/trailing whitespace.
    /// </summary>
    Never
}
