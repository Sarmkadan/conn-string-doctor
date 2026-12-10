#nullable enable

namespace ConnStringDoctor;

internal interface IDiagnosticCheck
{
    /// <summary>
    /// Gets the name of the diagnostic check.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the name is null or empty.</exception>
    string Name { get; }

    /// <summary>
    /// Gets the description of the diagnostic check.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the description is null or empty.</exception>
    string Description { get; }

    /// <summary>
    /// Runs the diagnostic check asynchronously.
    /// </summary>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that resolves to a <see cref="DiagnosticResult"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is <c>null</c>.</exception>
    Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct);

    /// <summary>
    /// Runs the diagnostic check synchronously.
    /// </summary>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A <see cref="DiagnosticResult"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is <c>null</c>.</exception>
    DiagnosticResult Run(ConnectionStringInfo info, CancellationToken ct = default)
    {
        return RunAsync(info, ct).GetAwaiter().GetResult();
    }
}
