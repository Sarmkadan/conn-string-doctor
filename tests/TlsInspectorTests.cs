using System;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="TlsInspector"/>. The PostgreSQL cases run against a loopback fake server that
/// answers the SSLRequest; no external network access is used.
/// </summary>
public class TlsInspectorTests
{
    private static readonly byte[] ExpectedSslRequest = { 0x00, 0x00, 0x00, 0x08, 0x04, 0xD2, 0x16, 0x2F };

    private static ConnectionStringInfo PostgresInfo(int port, string sslMode)
    {
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.PostgreSql,
            Server = "127.0.0.1",
            Port = port,
        };
        info.Properties["SSL Mode"] = sslMode;
        return info;
    }

    /// <summary>
    /// Accepts one connection, reads the 8-byte SSLRequest, then lets <paramref name="answer"/> respond.
    /// </summary>
    private static async Task<(DiagnosticResult Result, byte[] Request)> RunAgainstFakePostgresAsync(
        string sslMode,
        Func<NetworkStream, Task> answer)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                var stream = client.GetStream();
                byte[] request = new byte[8];
                await stream.ReadExactlyAsync(request).ConfigureAwait(false);
                await answer(stream).ConfigureAwait(false);
                return request;
            });

            var result = await new TlsInspector().RunAsync(PostgresInfo(port, sslMode), CancellationToken.None)
                .ConfigureAwait(false);
            byte[] request = await server.ConfigureAwait(false);
            return (result, request);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task PostgresSslRequestAnsweredN_RequireMode_ReturnsErrorMentioningSslRequest()
    {
        var (result, _) = await RunAgainstFakePostgresAsync("Require", stream =>
        {
            stream.WriteByte((byte)'N');
            return Task.CompletedTask;
        });

        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Contains(result.Errors, e => e.Contains("Server does not support TLS (SSLRequest answered 'N')"));
    }

    [Fact]
    public async Task PostgresSslRequestAnsweredN_PreferMode_ReturnsWarningInsteadOfError()
    {
        var (result, _) = await RunAgainstFakePostgresAsync("Prefer", stream =>
        {
            stream.WriteByte((byte)'N');
            return Task.CompletedTask;
        });

        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, w => w.Contains("SSLRequest answered 'N'"));
    }

    [Fact]
    public async Task PostgresConnection_SendsSslRequestAsFirstEightBytes()
    {
        var (_, request) = await RunAgainstFakePostgresAsync("Require", stream =>
        {
            stream.WriteByte((byte)'N');
            return Task.CompletedTask;
        });

        Assert.Equal(ExpectedSslRequest, request);
    }

    [Fact]
    public async Task PostgresSslRequestAnsweredS_HandshakeSucceedsAndReportsCertificateSubject()
    {
        using var rsa = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = certificateRequest.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(365));

        var (result, request) = await RunAgainstFakePostgresAsync("Require", async stream =>
        {
            stream.WriteByte((byte)'S');
            using var serverSsl = new SslStream(stream, leaveInnerStreamOpen: false);
            await serverSsl.AuthenticateAsServerAsync(certificate).ConfigureAwait(false);
        });

        Assert.Equal(ExpectedSslRequest, request);
        Assert.Empty(result.Errors);
        Assert.Contains("TLS handshake successful", result.Message);
        Assert.Contains("Certificate Subject: CN=localhost", result.Details ?? string.Empty);
    }

    [Fact]
    public async Task PostgresSslModeDisable_DoesNotConnect()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            var result = await new TlsInspector().RunAsync(PostgresInfo(port, "Disable"), CancellationToken.None);

            Assert.Equal(Severity.Info, result.ResultSeverity);
            Assert.Contains("TLS disabled by SSL Mode", result.Message);
            Assert.False(listener.Pending(), "A connection attempt reached the listener.");
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task SqliteProvider_ReturnsInfo()
    {
        var info = new ConnectionStringInfo { Provider = DbProvider.Sqlite, Server = null };

        var result = await new TlsInspector().RunAsync(info, CancellationToken.None);

        Assert.Equal(Severity.Info, result.ResultSeverity);
        Assert.Empty(result.Errors);
    }
}
