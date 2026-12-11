using System;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace ConnStringDoctor;

/// <summary>
/// Diagnostic check that inspects TLS handshake and certificate validation for database connections.
/// </summary>
/// <remarks>
/// <para>
/// Performs network I/O: it opens a TCP connection to <c>Server</c>, then runs a TLS 1.2/1.3 handshake.
/// The port is <c>Port</c> if given, otherwise the provider default (SQL Server 1433, PostgreSQL 5432, MySQL 3306).
/// Certificate revocation is not checked. The check is skipped for SQLite (reported as Info).
/// </para>
/// <para>Detects:</para>
/// <list type="bullet">
/// <item><description><c>Encrypt=false</c>, so TLS inspection is skipped (warning).</description></item>
/// <item><description>No Server, or no port with no provider default (error).</description></item>
/// <item><description>A TCP connection failure, a TLS handshake timeout (default 10 seconds), or an authentication failure (error).</description></item>
/// <item><description>A certificate that is expired or not yet valid (error).</description></item>
/// <item><description>A certificate that expires within 30 days, a hostname mismatch, an incomplete chain, or a validation policy error (warning).</description></item>
/// <item><description>A NULL cipher suite (warning).</description></item>
/// </list>
/// <para>Severity: connection, handshake, and expired-certificate problems are <see cref="Severity.Error"/>. Configuration and certificate-quality findings are <see cref="Severity.Warning"/>.</para>
/// <example>Encryption explicitly disabled (warning, no network I/O):
/// <code>Server=sql01.example.com;Database=app;Encrypt=false</code>
/// </example>
/// <example>Server presents an expired certificate (error). <c>expired.badssl.com</c> is a public test host:
/// <code>Server=expired.badssl.com;Port=443;Database=app</code>
/// </example>
/// <example>Nothing listens on the port, so the TCP connection is refused (error):
/// <code>Server=localhost;Port=1;Database=app</code>
/// </example>
/// </remarks>
internal sealed class TlsInspector : IDiagnosticCheck
{
    private readonly TimeSpan _connectTimeout;
    private readonly TimeSpan _handshakeTimeout;

    // PostgreSQL SSLRequest: Int32 length 8, Int32 code 80877103 (0x04D2162F), both big-endian
    private static readonly byte[] PostgresSslRequest = { 0x00, 0x00, 0x00, 0x08, 0x04, 0xD2, 0x16, 0x2F };

    /// <summary>
    /// Initializes a new instance of the <see cref="TlsInspector"/> class.
    /// </summary>
    /// <param name="connectTimeout">TCP connection timeout. If not specified, defaults to 5 seconds.</param>
    /// <param name="handshakeTimeout">TLS handshake timeout. If not specified, defaults to 10 seconds.</param>
    public TlsInspector(TimeSpan? connectTimeout = null, TimeSpan? handshakeTimeout = null)
    {
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
        _handshakeTimeout = handshakeTimeout ?? TimeSpan.FromSeconds(10);
    }

    /// <inheritdoc />
    public string Name => "TlsHandshake";

    /// <inheritdoc />
    public string Description => "Inspects TLS handshake, certificate validity, and configuration compatibility";

    /// <inheritdoc />
    public async Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new DiagnosticResult(Name);

        // SQLite is file based; there is nothing to connect to via TLS
        if (info.Provider == DbProvider.Sqlite)
        {
            return DiagnosticResult.Info(Name, "SQLite is file-based; TLS inspection not applicable.");
        }

        if (string.IsNullOrWhiteSpace(info.Server))
        {
            return DiagnosticResult.Error(Name, "Server/host is not specified.");
        }

        // Determine port - default to standard TLS ports based on provider
        int port = info.Port ?? GetDefaultTlsPort(info.Provider);
        if (port <= 0)
        {
            return DiagnosticResult.Error(Name, "No port specified and no default TLS port is known for the provider.");
        }

        // Check if encryption is explicitly disabled
        bool encryptEnabled = IsEncryptionEnabled(info);
        if (!encryptEnabled)
        {
            return DiagnosticResult.Warning(Name, "Encryption is disabled (Encrypt=false or not specified). TLS inspection skipped.");
        }

        // PostgreSQL with SSL Mode=Disable never negotiates TLS, so there is nothing to inspect
        if (info.Provider == DbProvider.PostgreSql && GetPostgresSslMode(info) == "disable")
        {
            return DiagnosticResult.Info(Name, "TLS disabled by SSL Mode (Disable); TLS inspection skipped.");
        }

        // SQL Server (TDS PRELOGIN) and MySQL negotiate TLS inside their protocol, which is not implemented here.
        // A direct TLS handshake is only valid for SQL Server with Encrypt=Strict (TDS 8.0).
        bool inProtocolTls = info.Provider == DbProvider.MySql
            || (info.Provider == DbProvider.SqlServer && !IsStrictEncryption(info));

        // Perform TLS handshake and certificate validation
        try
        {
            var tlsResult = await InspectTlsAsync(info.Server, port, info, ct).ConfigureAwait(false);

            if (inProtocolTls && !tlsResult.HandshakeCompleted)
            {
                return InProtocolTlsNotImplemented(info.Provider, tlsResult.Errors.Count > 0 ? tlsResult.Errors[0] : "no TLS handshake");
            }

            result.SetMessage(tlsResult.Message);
            result.SetDetails(tlsResult.Details);

            // Add any warnings from the TLS inspection
            foreach (var warning in tlsResult.Warnings)
            {
                result.AddWarning(warning);
            }

            // Add any errors from the TLS inspection
            foreach (var error in tlsResult.Errors)
            {
                result.AddError(error);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (inProtocolTls)
            {
                return InProtocolTlsNotImplemented(info.Provider, ex.Message);
            }

            result.AddError($"TLS inspection failed: {ex.Message}");
        }

        return result;
    }

    private DiagnosticResult InProtocolTlsNotImplemented(DbProvider provider, string reason)
    {
        bool isSqlServer = provider == DbProvider.SqlServer;
        string negotiation = isSqlServer
            ? "SQL Server (TDS PRELOGIN)"
            : "MySQL (protocol handshake with CLIENT_SSL)";

        return DiagnosticResult.Warning(
            Name,
            $"In-protocol TLS negotiation for {negotiation} is not implemented; the direct TLS handshake did not complete ({reason}).",
            isSqlServer ? "Use Encrypt=Strict (TDS 8.0) to have TLS inspected directly." : null);
    }

    private static string GetPostgresSslMode(ConnectionStringInfo info)
    {
        if (!info.Properties.TryGetValue("SSL Mode", out var mode) && !info.Properties.TryGetValue("SslMode", out mode))
        {
            return "prefer";
        }

        string? trimmed = mode?.Trim();
        return string.IsNullOrEmpty(trimmed) ? "prefer" : trimmed.ToLowerInvariant();
    }

    private static bool IsStrictEncryption(ConnectionStringInfo info)
    {
        return info.Properties.TryGetValue("Encrypt", out var value)
            && string.Equals(value?.Trim(), "Strict", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sends the PostgreSQL SSLRequest and reads the one-byte answer.
    /// </summary>
    /// <returns><c>true</c> only when the server answers <c>S</c> and TLS may start; otherwise <c>false</c> with the finding recorded in <paramref name="result"/>.</returns>
    private async Task<bool> NegotiatePostgresSslAsync(
        NetworkStream stream,
        string sslMode,
        TlsInspectionResult result,
        CancellationToken ct)
    {
        await stream.WriteAsync(PostgresSslRequest, ct).ConfigureAwait(false);

        var answer = new byte[1];
        int read = await stream.ReadAsync(answer.AsMemory(), ct).ConfigureAwait(false);
        if (read == 0)
        {
            result.Errors.Add("Server closed the connection without answering SSLRequest.");
            return false;
        }

        switch (answer[0])
        {
            case (byte)'S':
                return true;

            case (byte)'N':
                string message = "Server does not support TLS (SSLRequest answered 'N').";
                if (sslMode is "disable" or "allow" or "prefer")
                {
                    result.Warnings.Add(message);
                }
                else
                {
                    result.Errors.Add(message);
                }

                return false;

            default:
                result.Errors.Add($"Unexpected response to SSLRequest (byte 0x{answer[0]:X2}); expected 'S' or 'N'.");
                return false;
        }
    }

    private async Task<TlsInspectionResult> InspectTlsAsync(
        string host,
        int port,
        ConnectionStringInfo info,
        CancellationToken ct)
    {
        var result = new TlsInspectionResult();

        using var tcpClient = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_connectTimeout);

        // Connect to server
        await tcpClient.ConnectAsync(host, port, timeoutCts.Token).ConfigureAwait(false);

        var networkStream = tcpClient.GetStream();

        // Captured per call (not in a field), so a reused inspector never reports a previous run's policy errors
        SslPolicyErrors? sslPolicyErrors = null;
        using var sslStream = new SslStream(
            networkStream,
            leaveInnerStreamOpen: false,
            userCertificateValidationCallback: (sender, certificate, chain, errors) =>
            {
                // Accept so the handshake completes; the errors are reported after the handshake
                if (errors != SslPolicyErrors.None)
                {
                    sslPolicyErrors = errors;
                }

                return true;
            });

        // Perform TLS handshake
        var sslOptions = new SslClientAuthenticationOptions
        {
            TargetHost = host,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck
        };

        using var handshakeTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        handshakeTimeoutCts.CancelAfter(_handshakeTimeout);

        try
        {
            if (info.Provider == DbProvider.PostgreSql)
            {
                // PostgreSQL does not start TLS on connect; the client asks for it with SSLRequest first
                bool tlsAllowed = await NegotiatePostgresSslAsync(
                    networkStream,
                    GetPostgresSslMode(info),
                    result,
                    handshakeTimeoutCts.Token).ConfigureAwait(false);

                if (!tlsAllowed)
                {
                    return result;
                }
            }

            await sslStream.AuthenticateAsClientAsync(
                sslOptions,
                handshakeTimeoutCts.Token).ConfigureAwait(false);

            result.HandshakeCompleted = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            result.Errors.Add("TLS handshake timed out.");
            return result;
        }
        catch (AuthenticationException ex)
        {
            result.Errors.Add($"TLS authentication failed: {ex.Message}");
            return result;
        }

        // Extract TLS information
        result.Message = $"TLS handshake successful with {sslStream.SslProtocol}";

        // Check cipher suite using NegotiatedCipherSuite (modern API)
        try
        {
            var negotiatedCipherSuite = sslStream.NegotiatedCipherSuite;
            result.Details = $"Negotiated Cipher Suite: {negotiatedCipherSuite}\n";

            // Security level assessment - basic check
            if (negotiatedCipherSuite.ToString().IndexOf("NULL", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                result.Warnings.Add("Using NULL cipher suite (no encryption). This is a critical security issue.");
            }
        }
        catch (Exception ex)
        {
            result.Warnings.Add($"Could not retrieve cipher suite: {ex.Message}");
        }

        // Validate certificate chain - we need to get the chain from the SSL stream
        try
        {
            var remoteCertificate = sslStream.RemoteCertificate;
            if (remoteCertificate != null)
            {
                var cert = new X509Certificate2(remoteCertificate);
                // Build certificate chain for validation
                X509Chain? certChain = null;
                try
                {
                    certChain = new X509Chain();
                    certChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                    certChain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
                    bool chainValid = certChain.Build(cert);

                    ValidateCertificate(cert, host, info, certChain, result);
                }
                finally
                {
                    certChain?.Dispose();
                }
            }
            else
            {
                result.Warnings.Add("No server certificate provided.");
            }
        }
        catch (Exception ex)
        {
            result.Warnings.Add($"Certificate validation error: {ex.Message}");
        }

        // Check for SSL policy errors from validation callback
        if (sslPolicyErrors.HasValue && sslPolicyErrors.Value != SslPolicyErrors.None)
        {
            result.Warnings.Add($"Certificate validation issues detected: {sslPolicyErrors}");
        }

        return result;
    }

    private void ValidateCertificate(
        X509Certificate2 cert,
        string host,
        ConnectionStringInfo info,
        X509Chain? chain,
        TlsInspectionResult result)
    {
        // Check certificate validity period
        DateTime now = DateTime.UtcNow;
        DateTime notBefore = cert.NotBefore;
        DateTime notAfter = cert.NotAfter;

        result.Details += $"Certificate Valid From: {notBefore:yyyy-MM-dd}\n";
        result.Details += $"Certificate Valid Until: {notAfter:yyyy-MM-dd}\n";
        result.Details += $"Certificate Issuer: {cert.Issuer}\n";
        result.Details += $"Certificate Subject: {cert.Subject}\n";

        // Check if certificate is expired
        if (now < notBefore)
        {
            result.Errors.Add("Certificate is not yet valid (before NotBefore date).");
        }
        else if (now > notAfter)
        {
            result.Errors.Add("Certificate has expired.");
        }
        else
        {
            // Calculate days remaining
            TimeSpan validityPeriod = notAfter - now;
            if (validityPeriod.TotalDays < 30)
            {
                result.Warnings.Add($"Certificate expires in {validityPeriod.TotalDays:F0} days. Consider renewing soon.");
            }
        }

        // Check hostname matching
        string certHost = cert.GetNameInfo(X509NameType.DnsName, false);
        if (string.IsNullOrEmpty(certHost) || !certHost.Equals(host, StringComparison.OrdinalIgnoreCase))
        {
            // Try alternative methods to get hostname
            string subjectAltName = cert.GetNameInfo(X509NameType.UpnName, false) ??
                                  cert.GetNameInfo(X509NameType.EmailName, false);

            if (string.IsNullOrEmpty(subjectAltName) || !subjectAltName.Equals(host, StringComparison.OrdinalIgnoreCase))
            {
                result.Warnings.Add("Certificate hostname does not match server hostname. This may cause connection issues.");
            }
        }

        // Check certificate chain
        if (cert.Subject != cert.Issuer)
        {
            result.Details += "Certificate is not self-signed.\n";

            // Validate chain status
            if (chain != null)
            {
                try
                {
                    var chainStatus = chain.Build(new X509Certificate2(cert));
                    if (!chainStatus)
                    {
                        foreach (var status in chain.ChainStatus)
                        {
                            result.Warnings.Add($"Certificate chain issue: {status.StatusInformation}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"Could not validate certificate chain: {ex.Message}");
                }
            }
        }
        else
        {
            result.Details += "Certificate is self-signed.\n";
        }
    }

    // Placeholder for future weak cipher detection
    // Kept for extensibility but simplified to avoid API complexity

    private bool IsEncryptionEnabled(ConnectionStringInfo info)
    {
        // Check Encrypt setting
        if (info.Properties.TryGetValue("Encrypt", out var encryptValue))
        {
            if (string.Equals(encryptValue, "false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        // Default behavior for most providers is to encrypt when connecting to remote servers
        // For SQL Server, default is true for remote connections
        return true;
    }

    private int GetDefaultTlsPort(DbProvider provider)
    {
        return provider switch
        {
            DbProvider.SqlServer => 1433, // SQL Server default port
            DbProvider.PostgreSql => 5432, // PostgreSQL default port
            DbProvider.MySql => 3306, // MySQL default port
            _ => 0 // Unknown provider
        };
    }

    private sealed class TlsInspectionResult
    {
        public string Message { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public bool HandshakeCompleted { get; set; }
        public List<string> Warnings { get; } = new();
        public List<string> Errors { get; } = new();
    }
}