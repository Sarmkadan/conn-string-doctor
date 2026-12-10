#nullable enable

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConnStringDoctor;

/// <summary>
/// Runs <see cref="IDiagnosticCheck"/> instances against a parsed connection string and logs their lifecycle.
/// </summary>
/// <remarks>
/// <para>Log events:</para>
/// <list type="bullet">
/// <item><description>Debug: check started; check completed with elapsed milliseconds.</description></item>
/// <item><description>Information: check reported a finding (warnings or errors), with check name, severity and finding count.</description></item>
/// <item><description>Error: check threw an exception (exception type only); the exception is converted into an error result.</description></item>
/// </list>
/// <para>A check that throws does not stop the run: its exception becomes an <see cref="Severity.Error"/> result whose message starts with the error code
/// (<c>CHECK_FAILED</c>, or the code of a <see cref="DiagnosticCheckException"/>), followed by the check name and the exception message with the password value masked.
/// Cancellation is not converted and still propagates.</para>
/// <para>Connection string values are never logged. Only check names, severities, counts and exception type names appear in log output.</para>
/// </remarks>
internal sealed partial class DiagnosticRunner
{
    private const string CheckFailedErrorCode = "CHECK_FAILED";
    private const string MaskedValue = "****";

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticRunner"/> class.
    /// </summary>
    /// <param name="logger">Optional logger. Defaults to <see cref="NullLogger.Instance"/>.</param>
    public DiagnosticRunner(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Runs a single diagnostic check asynchronously.
    /// </summary>
    /// <param name="check">The check to run.</param>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result produced by the check.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="check"/> or <paramref name="info"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled while the check is running.</exception>
    public async Task<DiagnosticResult> RunAsync(IDiagnosticCheck check, ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(info);

        var checkName = check.Name;
        var started = Stopwatch.GetTimestamp();

        LogCheckStarted(_logger, checkName);

        try
        {
            var result = await check.RunAsync(info, ct);

            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogCheckCompleted(_logger, checkName, elapsedMs);

            if (!result.IsSuccess)
            {
                LogFindingReported(
                    _logger,
                    checkName,
                    result.ResultSeverity,
                    result.Warnings.Count + result.Errors.Count);
            }

            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Log the type only: exception messages may echo connection string input.
            LogCheckFailed(_logger, checkName, ex.GetType().FullName ?? ex.GetType().Name);
            return CreateFailureResult(checkName, info, ex);
        }
    }

    private static DiagnosticResult CreateFailureResult(string checkName, ConnectionStringInfo info, Exception ex)
    {
        var errorCode = ex is DiagnosticCheckException structured ? structured.ErrorCode : CheckFailedErrorCode;
        var message = ex.Message;

        // Exception messages may echo the password; results are rendered to output, so mask it.
        if (!string.IsNullOrEmpty(info.Password))
        {
            message = message.Replace(info.Password, MaskedValue, StringComparison.Ordinal);
        }

        return DiagnosticResult.Error(checkName, $"{errorCode}: check '{checkName}' failed: {message}");
    }

    /// <summary>
    /// Runs a single diagnostic check synchronously.
    /// </summary>
    /// <param name="check">The check to run.</param>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result produced by the check.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="check"/> or <paramref name="info"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled while the check is running.</exception>
    public DiagnosticResult Run(IDiagnosticCheck check, ConnectionStringInfo info, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(info);

        return RunAsync(check, info, ct).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Runs the given diagnostic checks sequentially, in order, asynchronously.
    /// </summary>
    /// <param name="checks">The checks to run.</param>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The results, in the same order as <paramref name="checks"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="checks"/> or <paramref name="info"/> is <c>null</c>.</exception>
    public async Task<List<DiagnosticResult>> RunAllAsync(IEnumerable<IDiagnosticCheck> checks, ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(info);

        var results = new List<DiagnosticResult>();
        foreach (var check in checks)
        {
            results.Add(await RunAsync(check, info, ct));
        }

        return results;
    }

    /// <summary>
    /// Runs the given diagnostic checks sequentially, in order, synchronously.
    /// </summary>
    /// <param name="checks">The checks to run.</param>
    /// <param name="info">Parsed connection string information.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The results, in the same order as <paramref name="checks"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="checks"/> or <paramref name="info"/> is <c>null</c>.</exception>
    public List<DiagnosticResult> RunAll(IEnumerable<IDiagnosticCheck> checks, ConnectionStringInfo info, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(info);

        var results = new List<DiagnosticResult>();
        foreach (var check in checks)
        {
            ct.ThrowIfCancellationRequested();
            results.Add(Run(check, info, ct));
        }

        return results;
    }

    [LoggerMessage(EventId = 1001, Level = LogLevel.Debug, Message = "Diagnostic check {CheckName} started")]
    private static partial void LogCheckStarted(ILogger logger, string checkName);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Debug, Message = "Diagnostic check {CheckName} completed in {ElapsedMs:F1} ms")]
    private static partial void LogCheckCompleted(ILogger logger, string checkName, double elapsedMs);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "Diagnostic check {CheckName} reported a finding: severity {Severity}, count {FindingCount}")]
    private static partial void LogFindingReported(ILogger logger, string checkName, Severity severity, int findingCount);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Error, Message = "Diagnostic check {CheckName} failed with {ExceptionType}")]
    private static partial void LogCheckFailed(ILogger logger, string checkName, string exceptionType);
}
