#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Maps diagnostic results to the exit code of the <c>diagnose</c> command.
/// </summary>
internal static class ExitCodePolicy
{
    /// <summary>
    /// Returns 0 when there are no results or the highest severity is below <paramref name="failOn"/>.
    /// Otherwise returns 1 for a <see cref="Severity.Warning"/> maximum and 2 for a <see cref="Severity.Error"/> maximum.
    /// </summary>
    /// <param name="results">Results to evaluate; an empty sequence yields 0.</param>
    /// <param name="failOn">Lowest severity that makes the exit code non-zero.</param>
    /// <returns>The process exit code, 0, 1 or 2.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="results"/> is null.</exception>
    public static int FromResults(IEnumerable<DiagnosticResult> results, Severity failOn)
    {
        ArgumentNullException.ThrowIfNull(results);

        var highest = results.Select(r => r.ResultSeverity).DefaultIfEmpty(Severity.Info).Max();
        if (highest < failOn)
        {
            return 0;
        }

        return highest switch
        {
            Severity.Warning => 1,
            Severity.Error => 2,
            _ => 0
        };
    }
}
