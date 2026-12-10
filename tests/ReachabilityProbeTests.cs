using System.Net;
using System.Net.Sockets;
using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="ReachabilityProbe"/>. Backoff is set to zero so retries do not sleep.
/// </summary>
public class ReachabilityProbeTests
{
    private static ReachabilityProbe CreateProbe(string connectionString, int maxAttempts = 3)
    {
        var info = ConnectionStringParser.Parse(connectionString);
        return new ReachabilityProbe(
            info,
            connectTimeout: TimeSpan.FromSeconds(2),
            maxAttempts: maxAttempts,
            backoffBaseDelay: TimeSpan.Zero);
    }

    [Fact]
    public async Task ListeningPort_OnLoopback_ReturnsReachableWithOneAttempt()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var probe = CreateProbe($"Server=127.0.0.1;Port={port};");

            var result = await probe.ProbeAsync();

            Assert.Equal(ProbeStatus.Reachable, result.Status);
            Assert.True(result.IsSuccess);
            Assert.Single(result.AttemptElapsedTimes);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task ClosedLoopbackPort_ReturnsConnectionRefusedWithoutRetries()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        using var probe = CreateProbe($"Server=127.0.0.1;Port={port};");

        var result = await probe.ProbeAsync();

        Assert.Equal(ProbeStatus.ConnectionRefused, result.Status);
        Assert.Single(result.AttemptElapsedTimes);
        Assert.NotNull(result.Details);
    }

    [Fact]
    public async Task UnknownHost_ReturnsDnsFailureWithoutRetries()
    {
        using var probe = CreateProbe("Server=nonexistent.invalid;Port=1433;");

        var result = await probe.ProbeAsync();

        Assert.Equal(ProbeStatus.DnsFailure, result.Status);
        Assert.Single(result.AttemptElapsedTimes);
        Assert.NotNull(result.Details);
    }

    [Fact]
    public async Task PreCancelledToken_ThrowsOperationCanceledException()
    {
        using var probe = CreateProbe("Server=127.0.0.1;Port=1;");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe.ProbeAsync(cts.Token));
    }

    [Fact]
    public async Task SqliteProvider_ReturnsReachableWithZeroAttempts()
    {
        using var probe = CreateProbe("Data Source=app.db;");

        var result = await probe.ProbeAsync();

        Assert.Equal(ProbeStatus.Reachable, result.Status);
        Assert.Empty(result.AttemptElapsedTimes);
    }
}
