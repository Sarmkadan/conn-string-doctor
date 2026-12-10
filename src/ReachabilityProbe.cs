using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ConnStringDoctor;

/// <summary>
/// Provides functionality to probe the reachability of a database server with timeout, retry, and cancellation support.
/// </summary>
public sealed class ReachabilityProbe : IDisposable
{
    private readonly ConnectionStringInfo _connectionStringInfo;
    private readonly TimeSpan _connectTimeout;
    private readonly int _maxAttempts;
    private readonly TimeSpan _backoffBaseDelay;
    private readonly Random _random = Random.Shared;
    private bool _disposed;

    /// <summary>
    /// Invokes the diagnostic log callback if it's not null.
    /// </summary>
    private void LogDiagnostic(string messageTemplate, params object?[] args)
    {
        DiagnosticLog?.Invoke(messageTemplate, args);
    }

    /// <summary>
    /// Gets the connection string information being probed.
    /// </summary>
    public ConnectionStringInfo ConnectionStringInfo => _connectionStringInfo;

    /// <summary>
    /// Gets the TCP connection timeout for each attempt.
    /// </summary>
    public TimeSpan ConnectTimeout => _connectTimeout;

    /// <summary>
    /// Gets the maximum number of retry attempts.
    /// </summary>
    public int MaxAttempts => _maxAttempts;

    /// <summary>
    /// Optional callback for structured diagnostics.
    /// </summary>
    public Action<string, object?[]>? DiagnosticLog { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReachabilityProbe"/> class.
    /// </summary>
    /// <param name="connectionStringInfo">The connection string information to probe.</param>
    /// <param name="connectTimeout">The TCP connection timeout for each attempt. If not specified, defaults to 5 seconds.</param>
    /// <param name="maxAttempts">The maximum number of retry attempts. If not specified, defaults to 3.</param>
    /// <param name="backoffBaseDelay">The base delay before the first retry; it doubles after each further attempt, capped at 10 seconds. Must not be negative. If not specified, defaults to 1 second.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="connectionStringInfo"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxAttempts"/> is less than 1 or <paramref name="backoffBaseDelay"/> is negative.</exception>
    public ReachabilityProbe(
        ConnectionStringInfo connectionStringInfo,
        TimeSpan? connectTimeout = null,
        int maxAttempts = 3,
        TimeSpan? backoffBaseDelay = null)
    {
        ArgumentNullException.ThrowIfNull(connectionStringInfo);

        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), "Max attempts must be at least 1.");
        }

        if (backoffBaseDelay is { } baseDelay && baseDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(backoffBaseDelay), "Backoff base delay must not be negative.");
        }

        _connectionStringInfo = connectionStringInfo;
        _connectTimeout = connectTimeout ?? GetDefaultConnectTimeout(connectionStringInfo);
        _maxAttempts = maxAttempts;
        _backoffBaseDelay = backoffBaseDelay ?? TimeSpan.FromSeconds(1);
    }

    /// <summary>
    /// Probes the reachability of the server with the specified cancellation token.
    /// </summary>
    /// <param name="ct">The cancellation token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the probe operation and contains the result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="ct"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the probe has been disposed.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled before or during the probe, including during retry backoff.</exception>
    public async Task<ReachabilityProbeResult> ProbeAsync(CancellationToken ct = default)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(ReachabilityProbe));
        }

        ct.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var attemptTimes = new List<TimeSpan>(_maxAttempts);
        ProbeStatus status = ProbeStatus.OtherFailure;
        Exception? exception = null;
        string? details = null;

        try
        {
            (status, details) = await ProbeCoreAsync(ct, attemptTimes).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            // Map specific socket errors to appropriate status
            if (ex is SocketException socketEx && socketEx.SocketErrorCode == SocketError.ConnectionRefused)
            {
                status = ProbeStatus.ConnectionRefused;
            }
            else if (ex is SocketException socketEx2 &&
                     (socketEx2.SocketErrorCode == SocketError.HostNotFound ||
                      socketEx2.SocketErrorCode == SocketError.TryAgain))
            {
                status = ProbeStatus.DnsFailure;
            }
            else
            {
                status = ProbeStatus.OtherFailure;
            }
            exception = ex;
            details = ex.Message;
        }
        catch (Exception ex)
        {
            status = ProbeStatus.OtherFailure;
            exception = ex;
            details = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
        }

        return new ReachabilityProbeResult(
            status,
            stopwatch.Elapsed,
            attemptTimes,
            exception,
            details);
    }

    private async Task<(ProbeStatus Status, string? Details)> ProbeCoreAsync(
        CancellationToken ct,
        List<TimeSpan> attemptTimes)
    {
        // SQLite is file based; there is nothing to resolve or connect to.
        if (_connectionStringInfo.Provider == DbProvider.Sqlite)
        {
            return (ProbeStatus.Reachable, null);
        }

        if (string.IsNullOrWhiteSpace(_connectionStringInfo.Server))
        {
            return (ProbeStatus.DnsFailure, null);
        }

        int port = _connectionStringInfo.Port ?? ConnectionStringParser.DefaultPort(_connectionStringInfo.Provider);
        if (port <= 0)
        {
            return (ProbeStatus.OtherFailure, null);
        }

        ProbeStatus attemptStatus = ProbeStatus.Timeout;
        string? attemptDetails = null;

        // Perform up to MaxAttempts probes with exponential backoff and jitter
        for (int attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            var attemptStopwatch = Stopwatch.StartNew();
            (attemptStatus, attemptDetails) = await ProbeSingleAttemptAsync(attempt, ct).ConfigureAwait(false);
            attemptStopwatch.Stop();
            attemptTimes.Add(attemptStopwatch.Elapsed);

            if (attemptStatus == ProbeStatus.Reachable)
            {
                return (ProbeStatus.Reachable, null);
            }

            // Only timeouts are transient; DNS failures, refused connections and other failures are deterministic
            if (attemptStatus != ProbeStatus.Timeout)
            {
                return (attemptStatus, attemptDetails);
            }

            // Don't wait after the last attempt
            if (attempt < _maxAttempts)
            {
                await ApplyBackoffAsync(attempt, ct).ConfigureAwait(false);
            }
        }

        // All attempts timed out; report the status of the last attempt
        return (attemptStatus, attemptDetails);
    }

    private async Task<(ProbeStatus Status, string? Details)> ProbeSingleAttemptAsync(int attemptNumber, CancellationToken ct)
    {
        try
        {
            // DNS resolution
            var dnsStopwatch = Stopwatch.StartNew();
            LogDiagnostic("DNS resolution start for {Host}", _connectionStringInfo.Server);
            IPAddress[] addresses;
            try
            {
                addresses = await Dns.GetHostAddressesAsync(_connectionStringInfo.Server ?? string.Empty, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogDiagnostic("DNS resolution failed for {Host}: {ExceptionType}: {Message}",
                    _connectionStringInfo.Server, ex.GetType().Name, ex.Message);
                return (ProbeStatus.DnsFailure, $"DNS resolution failed: {ex.GetType().Name}: {ex.Message}");
            }
            dnsStopwatch.Stop();
            LogDiagnostic("DNS resolution finished for {Host}: {ElapsedMs} ms, {AddressCount} addresses resolved",
                _connectionStringInfo.Server, dnsStopwatch.ElapsedMilliseconds, addresses.Length);

            if (addresses.Length == 0)
            {
                LogDiagnostic("DNS resolution returned no addresses for {Host}", _connectionStringInfo.Server);
                return (ProbeStatus.DnsFailure, "DNS resolution returned no addresses");
            }

            // TCP connection with timeout
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_connectTimeout);

            int port = _connectionStringInfo.Port ?? ConnectionStringParser.DefaultPort(_connectionStringInfo.Provider);
            var endpoint = $"{_connectionStringInfo.Server}:{port}";

            LogDiagnostic("TCP connect attempt to {Endpoint} with timeout {TimeoutMs} ms",
                endpoint, _connectTimeout.TotalMilliseconds);

            try
            {
                var connectStopwatch = Stopwatch.StartNew();
                await client.ConnectAsync(_connectionStringInfo.Server, port, timeoutCts.Token).ConfigureAwait(false);
                connectStopwatch.Stop();
                LogDiagnostic("TCP connect to {Endpoint} succeeded after {ElapsedMs} ms",
                    endpoint, connectStopwatch.ElapsedMilliseconds);
                return (ProbeStatus.Reachable, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                LogDiagnostic("TCP connect to {Endpoint} timed out after {TimeoutMs} ms",
                    endpoint, _connectTimeout.TotalMilliseconds);
                return (ProbeStatus.Timeout, $"TCP connect timed out after {_connectTimeout.TotalMilliseconds} ms");
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
            {
                LogDiagnostic("TCP connect to {Endpoint} failed: Connection refused", endpoint);
                return (ProbeStatus.ConnectionRefused, $"TCP connect failed: {ex.SocketErrorCode}");
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                LogDiagnostic("TCP connect to {Endpoint} failed: {SocketError}", endpoint, ex.SocketErrorCode);
                return (ProbeStatus.Timeout, $"TCP connect failed: {ex.SocketErrorCode}");
            }
            catch (SocketException ex)
            {
                LogDiagnostic("TCP connect to {Endpoint} failed: {SocketError}", endpoint, ex.SocketErrorCode);
                return (ProbeStatus.OtherFailure, $"TCP connect failed: {ex.SocketErrorCode}");
            }
            catch (Exception ex)
            {
                LogDiagnostic("TCP connect to {Endpoint} failed: {ExceptionType}: {Message}",
                    endpoint, ex.GetType().Name, ex.Message);
                return (ProbeStatus.OtherFailure, $"TCP connect failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogDiagnostic("Probe attempt cancelled");
            throw;
        }
    }

    private async Task ApplyBackoffAsync(int attemptNumber, CancellationToken ct)
    {
        // Exponential backoff with jitter
        // Base delay: backoffBaseDelay * 2^(attempt-1) (1s by default)
        // Add jitter: random value between 0 and base delay
        // Cap at reasonable maximum
        int baseDelayMs = Math.Min((int)(_backoffBaseDelay.TotalMilliseconds * Math.Pow(2, attemptNumber - 1)), 10000);
        int jitterMs = _random.Next(0, baseDelayMs);
        int totalDelayMs = baseDelayMs + jitterMs;

        await Task.Delay(totalDelayMs, ct).ConfigureAwait(false);
    }

    private static TimeSpan GetDefaultConnectTimeout(ConnectionStringInfo info)
    {
        // Try to get timeout from connection string properties
        if (info.Properties.TryGetValue("Connect Timeout", out var timeoutValue) &&
            int.TryParse(timeoutValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var timeoutSeconds) &&
            timeoutSeconds > 0)
        {
            return TimeSpan.FromSeconds(timeoutSeconds);
        }

        if (info.Properties.TryGetValue("Connection Timeout", out var connectionTimeoutValue) &&
            int.TryParse(connectionTimeoutValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var connectionTimeoutSeconds) &&
            connectionTimeoutSeconds > 0)
        {
            return TimeSpan.FromSeconds(connectionTimeoutSeconds);
        }

        // Default to 5 seconds
        return TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            // No unmanaged resources to clean up in this class
            _disposed = true;
        }
    }
}