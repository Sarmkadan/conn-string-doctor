#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// An immutable set of <see cref="IDiagnosticCheck"/> instances, run in order, with results below a minimum severity removed.
/// Create instances with <see cref="DiagnosticSuiteBuilder"/>.
/// </summary>
internal sealed class DiagnosticSuite
{
    private readonly DiagnosticRunner _runner;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticSuite"/> class.
    /// </summary>
    /// <param name="checks">The checks to run, in order. The suite keeps the list it is given.</param>
    /// <param name="minimumSeverity">Results with a lower severity are dropped from <see cref="Run"/> output.</param>
    internal DiagnosticSuite(IReadOnlyList<IDiagnosticCheck> checks, Severity minimumSeverity)
    {
        Checks = checks;
        MinimumSeverity = minimumSeverity;
        _runner = new DiagnosticRunner();
    }

    /// <summary>
    /// Gets the checks in this suite, in the order they run.
    /// </summary>
    public IReadOnlyList<IDiagnosticCheck> Checks { get; }

    /// <summary>
    /// Gets the lowest result severity that <see cref="Run"/> and <see cref="RunAsync"/> return.
    /// </summary>
    public Severity MinimumSeverity { get; }

    /// <summary>
    /// Runs every check synchronously and returns the results at or above <see cref="MinimumSeverity"/>.
    /// </summary>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The filtered results, in check order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled while a check is running.</exception>
    public List<DiagnosticResult> Run(ConnectionStringInfo info, CancellationToken ct = default)
    {
        return Filter(_runner.RunAll(Checks, info, ct));
    }

    /// <summary>
    /// Runs every check asynchronously and returns the results at or above <see cref="MinimumSeverity"/>.
    /// </summary>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that resolves to the filtered results, in check order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled while a check is running.</exception>
    public async Task<List<DiagnosticResult>> RunAsync(ConnectionStringInfo info, CancellationToken ct = default)
    {
        return Filter(await _runner.RunAllAsync(Checks, info, ct));
    }

    private List<DiagnosticResult> Filter(List<DiagnosticResult> results)
    {
        return results.Where(r => r.ResultSeverity >= MinimumSeverity).ToList();
    }
}
