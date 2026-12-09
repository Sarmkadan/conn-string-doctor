using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ConnStringDoctor;

/// <summary>
/// Diagnostic check that verifies DNS resolution and TCP reachability of the host.
/// </summary>
/// <remarks>
/// <para>
/// Performs network I/O: it resolves <c>Server</c> and opens a TCP connection to the server and port.
/// The check is skipped for SQLite, which is file based.
/// </para>
/// <para>Detects:</para>
/// <list type="bullet">
/// <item><description>No Server/host in the connection string.</description></item>
/// <item><description>A DNS lookup that fails or returns no addresses.</description></item>
/// <item><description>A TCP connect that is refused, unreachable, or exceeds the connect timeout (default 5 seconds).</description></item>
/// <item><description>A DNS lookup slower than 1 second.</description></item>
/// </list>
/// <para>
/// Severity: a missing host, DNS failure, or TCP failure is an <see cref="Severity.Error"/>.
/// A slow DNS lookup is a <see cref="Severity.Warning"/>.
/// </para>
/// <example>DNS failure (error):
/// <code>Server=nonexistent.invalid;Database=app</code>
/// </example>
/// <example>TCP connection refused on a closed port (error):
/// <code>Server=localhost;Port=1;Database=app</code>
/// </example>
/// <example>Server missing (error):
/// <code>Database=app</code>
/// </example>
/// </remarks>
internal sealed class DnsAndTcpCheck : IDiagnosticCheck
{
    private readonly TimeSpan _connectTimeout;

    /// <summary>
    /// Initializes a new instance of the <see cref="DnsAndTcpCheck"/> class.
    /// </summary>
    /// <param name="connectTimeout">TCP connection timeout. If not specified, defaults to 5 seconds.</param>
    public DnsAndTcpCheck(TimeSpan? connectTimeout = null)
    {
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
    }

    /// <summary>Gets the name of the diagnostic check.</summary>
    public string Name => "Reachability";

    /// <summary>Gets the description of the diagnostic check.</summary>
    public string Description => "Verifies DNS resolution and TCP reachability of the host";

    /// <inheritdoc />
    public async Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new DiagnosticResult(Name);

        // SQLite is file based; there is nothing to resolve or connect to.
        if (info.Provider == DbProvider.Sqlite)
        {
            return result;
        }

        if (string.IsNullOrWhiteSpace(info.Server))
        {
            return DiagnosticResult.Error(Name, "Server/host is not specified.");
        }

        // DNS resolution with timing
        var dnsStopwatch = Stopwatch.StartNew();
        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(info.Server, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return DiagnosticResult.Error(Name, $"DNS resolution failed: {ex.Message}");
        }
        dnsStopwatch.Stop();

        if (addresses.Length == 0)
        {
            return DiagnosticResult.Error(Name, $"DNS resolution returned no addresses for '{info.Server}'.");
        }

        if (dnsStopwatch.Elapsed > TimeSpan.FromSeconds(1))
        {
            result.AddWarning(string.Create(CultureInfo.InvariantCulture, $"DNS resolution took {dnsStopwatch.Elapsed.TotalSeconds:F2}s."));
        }

        // Determine port
        int port = info.Port ?? ConnectionStringParser.DefaultPort(info.Provider);
        if (port <= 0)
        {
            return DiagnosticResult.Warning(Name, "No port specified and no default port is known for the provider; skipping TCP check.");
        }

        // TCP connection with timeout
        using var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_connectTimeout);

        try
        {
            await client.ConnectAsync(info.Server, port, timeoutCts.Token).ConfigureAwait(false);
            // Connection succeeded - nothing to report
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            result.AddError($"Connection timed out after {_connectTimeout.TotalSeconds:F0} seconds. Check firewall, VPN, and port settings.");
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            result.AddError($"TCP connection failed: {ex.Message}. Check firewall, VPN, and port settings.");
        }

        return result;
    }
}
