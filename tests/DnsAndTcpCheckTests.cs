using System.Net;
using System.Net.Sockets;
using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="DnsAndTcpCheck"/>. Network access is limited to loopback and to a name under
/// the reserved <c>.invalid</c> TLD, so the tests do not depend on external connectivity.
/// </summary>
public class DnsAndTcpCheckTests
{
    private static DiagnosticResult Run(ConnectionStringInfo info, TimeSpan? connectTimeout = null)
    {
        var check = new DnsAndTcpCheck(connectTimeout);
        return check.RunAsync(info, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static int GetClosedLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public void ListeningLoopbackPort_IsSuccess()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var info = new ConnectionStringInfo
            {
                Provider = DbProvider.SqlServer,
                Server = "127.0.0.1",
                Port = port,
            };

            var result = Run(info);

            Assert.True(result.IsSuccess);
            Assert.Empty(result.Errors);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void ClosedLoopbackPort_ReportsSingleTcpConnectionError()
    {
        int port = GetClosedLoopbackPort();
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.SqlServer,
            Server = "127.0.0.1",
            Port = port,
        };

        var result = Run(info);

        Assert.Single(result.Errors);
        Assert.Contains("TCP connection failed", result.Errors[0]);
        Assert.Equal(Severity.Error, result.ResultSeverity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingServer_ReportsServerNotSpecifiedError(string? server)
    {
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.SqlServer,
            Server = server,
            Port = 1433,
        };

        var result = Run(info);

        Assert.Single(result.Errors);
        Assert.Equal("Server/host is not specified.", result.Errors[0]);
        Assert.Equal(Severity.Error, result.ResultSeverity);
    }

    [Fact]
    public void SqliteProvider_IsSuccessWithoutNetworkAccess()
    {
        // The host is unresolvable; the check must not attempt DNS for file-based SQLite.
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.Sqlite,
            Server = "nonexistent.invalid",
        };

        var result = Run(info);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void UnresolvableHost_ReportsDnsFailureError()
    {
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.SqlServer,
            Server = "nonexistent.invalid",
            Port = 1433,
        };

        var result = Run(info);

        Assert.Single(result.Errors);
        Assert.StartsWith("DNS resolution failed", result.Errors[0]);
        Assert.Equal(Severity.Error, result.ResultSeverity);
    }

    [Fact]
    public void UnknownProviderWithoutPort_WarnsAboutMissingPortAndSkipsTcp()
    {
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.Unknown,
            Server = "127.0.0.1",
        };

        var result = Run(info);

        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.Contains("No port specified", result.Warnings[0]);
        Assert.Equal(Severity.Warning, result.ResultSeverity);
    }

    [Fact]
    public void SqlServerWithoutPort_UsesDefaultPortAndDoesNotSkipTcp()
    {
        // Port 1433 is not listened on by the test, so the connect either succeeds (if a server runs locally)
        // or fails with a TCP error. Either way the default port is used and the "no port" warning is not raised.
        Assert.Equal(1433, ConnectionStringParser.DefaultPort(DbProvider.SqlServer));

        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.SqlServer,
            Server = "127.0.0.1",
        };

        var result = Run(info);

        Assert.DoesNotContain(result.Warnings, w => w.Contains("No port specified", StringComparison.Ordinal));
        Assert.True(result.Errors.Count <= 1);
        Assert.All(result.Errors, e => Assert.StartsWith("TCP connection failed", e, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreCancelledToken_ThrowsOperationCanceledException()
    {
        var info = new ConnectionStringInfo
        {
            Provider = DbProvider.SqlServer,
            Server = "127.0.0.1",
            Port = GetClosedLoopbackPort(),
        };
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var check = new DnsAndTcpCheck();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.RunAsync(info, cts.Token));
    }
}
