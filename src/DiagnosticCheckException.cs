#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Signals a structured failure from a diagnostic check. <see cref="DiagnosticRunner"/> reports it
/// as an error result carrying <see cref="ErrorCode"/> instead of the generic <c>CHECK_FAILED</c> code.
/// </summary>
internal sealed class DiagnosticCheckException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticCheckException"/> class.
    /// </summary>
    /// <param name="errorCode">Machine-readable error code. Must not be null, empty or whitespace.</param>
    /// <param name="message">Human-readable description of the failure.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="errorCode"/> is null, empty or whitespace.</exception>
    public DiagnosticCheckException(string errorCode, string message)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Gets the machine-readable error code reported in the diagnostic result.
    /// </summary>
    public string ErrorCode { get; }
}
