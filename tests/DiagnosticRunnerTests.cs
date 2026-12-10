#nullable enable

using Microsoft.Extensions.Logging;
using Xunit;

namespace ConnStringDoctor.Tests;

public sealed class DiagnosticRunnerTests
{
    private const string SecretPassword = "S3cret-Pa55w0rd!";

    [Fact]
    public async Task RunAsync_CleanCheck_LogsStartAndCompletionAtDebug()
    {
        var logger = new CapturingLogger();
        var runner = new DiagnosticRunner(logger);

        var result = await runner.RunAsync(new StubCheck("Stub", _ => DiagnosticResult.Info("Stub", "ok")), Parse(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Collection(
            logger.Events,
            started =>
            {
                Assert.Equal(LogLevel.Debug, started.Level);
                Assert.Equal(1001, started.EventId.Id);
                Assert.Contains("Stub", started.Message);
            },
            completed =>
            {
                Assert.Equal(LogLevel.Debug, completed.Level);
                Assert.Equal(1002, completed.EventId.Id);
                Assert.Matches(@"completed in \d+\.\d ms", completed.Message);
            });
    }

    [Fact]
    public async Task RunAsync_CheckReportsWarning_LogsInformationWithNameSeverityAndCount()
    {
        var logger = new CapturingLogger();
        var runner = new DiagnosticRunner(logger);

        var check = new StubCheck("Stub", _ => DiagnosticResult.Warning("Stub", "deprecated keyword"));

        await runner.RunAsync(check, Parse(), CancellationToken.None);

        var finding = Assert.Single(logger.Events, e => e.Level == LogLevel.Information);
        Assert.Equal(1003, finding.EventId.Id);
        Assert.Contains("Stub", finding.Message);
        Assert.Contains("Warning", finding.Message);
        Assert.Contains("count 1", finding.Message);
    }

    [Fact]
    public async Task RunAsync_CheckThrows_LogsErrorWithExceptionTypeAndReturnsErrorResult()
    {
        var logger = new CapturingLogger();
        var runner = new DiagnosticRunner(logger);

        var check = new StubCheck("Stub", _ => throw new InvalidOperationException("boom"));

        var result = await runner.RunAsync(check, Parse(), CancellationToken.None);

        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Equal("CHECK_FAILED: check 'Stub' failed: boom", Assert.Single(result.Errors));

        var error = Assert.Single(logger.Events, e => e.Level == LogLevel.Error);
        Assert.Equal(1004, error.EventId.Id);
        Assert.Contains("Stub", error.Message);
        Assert.Contains(nameof(InvalidOperationException), error.Message);
        Assert.DoesNotContain("boom", error.Message);
    }

    [Fact]
    public async Task RunAsync_CheckThrowsWithPasswordInMessage_ResultMasksPassword()
    {
        var runner = new DiagnosticRunner();

        var check = new StubCheck("Throwing", _ => throw new ArgumentException($"bad value {SecretPassword}"));

        var result = await runner.RunAsync(check, Parse(), CancellationToken.None);

        var error = Assert.Single(result.Errors);
        Assert.DoesNotContain(SecretPassword, error);
        Assert.Contains("bad value ****", error);
    }

    [Fact]
    public async Task RunAsync_CheckThrowsDiagnosticCheckException_ResultUsesItsErrorCode()
    {
        var runner = new DiagnosticRunner();

        var check = new StubCheck("Stub", _ => throw new DiagnosticCheckException("TLS_UNTRUSTED", "certificate not trusted"));

        var result = await runner.RunAsync(check, Parse(), CancellationToken.None);

        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Equal("TLS_UNTRUSTED: check 'Stub' failed: certificate not trusted", Assert.Single(result.Errors));
    }

    [Fact]
    public void RunAll_OneCheckThrows_RunsRemainingChecks()
    {
        var runner = new DiagnosticRunner();
        var checks = new IDiagnosticCheck[]
        {
            new StubCheck("First", _ => DiagnosticResult.Info("First", "ok")),
            new StubCheck("Throwing", _ => throw new InvalidOperationException("boom")),
            new StubCheck("Third", _ => DiagnosticResult.Info("Third", "ok")),
        };

        var results = runner.RunAll(checks, Parse());

        Assert.Equal(new[] { "First", "Throwing", "Third" }, results.Select(r => r.Name));
        Assert.True(results[0].IsSuccess);
        Assert.Equal(Severity.Error, results[1].ResultSeverity);
        Assert.True(results[2].IsSuccess);
    }

    [Fact]
    public async Task RunAllAsync_OneCheckThrows_RunsRemainingChecks()
    {
        var runner = new DiagnosticRunner();
        var checks = new IDiagnosticCheck[]
        {
            new StubCheck("Throwing", _ => throw new InvalidOperationException("boom")),
            new StubCheck("Second", _ => DiagnosticResult.Warning("Second", "deprecated keyword")),
            new StubCheck("Third", _ => DiagnosticResult.Info("Third", "ok")),
        };

        var results = await runner.RunAllAsync(checks, Parse(), CancellationToken.None);

        Assert.Equal(new[] { "Throwing", "Second", "Third" }, results.Select(r => r.Name));
        Assert.Equal(Severity.Error, results[0].ResultSeverity);
        Assert.Equal(Severity.Warning, results[1].ResultSeverity);
        Assert.True(results[2].IsSuccess);
    }

    [Fact]
    public async Task RunAsync_ConnectionStringWithSecret_NeverLogsValues()
    {
        var logger = new CapturingLogger();
        var runner = new DiagnosticRunner(logger);
        var info = Parse();

        // The check echoes the secret in its exception, which must not reach the log.
        var throwing = new StubCheck("Throwing", _ => throw new ArgumentException($"bad value {SecretPassword}"));
        var warning = new StubCheck("Warning", _ => DiagnosticResult.Warning("Warning", $"found {SecretPassword}"));

        await runner.RunAsync(throwing, info, CancellationToken.None);
        await runner.RunAsync(warning, info, CancellationToken.None);

        Assert.All(logger.Events, e => Assert.DoesNotContain(SecretPassword, e.Message));
        Assert.All(logger.Events, e => Assert.Null(e.Exception));
    }

    [Fact]
    public async Task RunAllAsync_MultipleChecks_LogsEachCheckInOrder()
    {
        var logger = new CapturingLogger();
        var runner = new DiagnosticRunner(logger);
        var checks = new IDiagnosticCheck[]
        {
            new StubCheck("First", _ => DiagnosticResult.Info("First", "ok")),
            new StubCheck("Second", _ => DiagnosticResult.Info("Second", "ok")),
        };

        var results = await runner.RunAllAsync(checks, Parse(), CancellationToken.None);

        Assert.Equal(new[] { "First", "Second" }, results.Select(r => r.Name));
        Assert.Equal(4, logger.Events.Count(e => e.EventId.Id is 1001 or 1002));
    }

    [Fact]
    public async Task RunAsync_NoLoggerProvided_RunsWithoutError()
    {
        var runner = new DiagnosticRunner();

        var result = await runner.RunAsync(new StubCheck("Stub", _ => DiagnosticResult.Info("Stub", "ok")), Parse(), CancellationToken.None);

        Assert.Equal("Stub", result.Name);
    }

    [Fact]
    public void Run_CleanCheck_ReturnsResult()
    {
        var runner = new DiagnosticRunner();

        var result = runner.Run(new StubCheck("Stub", _ => DiagnosticResult.Info("Stub", "ok")), Parse());

        Assert.True(result.IsSuccess);
        Assert.Equal("Stub", result.Name);
    }

    [Fact]
    public void Run_CheckReportsWarning_ReturnsWarning()
    {
        var runner = new DiagnosticRunner();

        var check = new StubCheck("Stub", _ => DiagnosticResult.Warning("Stub", "deprecated keyword"));

        var result = runner.Run(check, Parse());

        Assert.False(result.IsSuccess);
        Assert.Single(result.Warnings);
        Assert.Contains("deprecated keyword", result.Warnings[0]);
    }

    [Fact]
    public void Run_CheckThrows_ReturnsErrorResult()
    {
        var runner = new DiagnosticRunner();

        var check = new StubCheck("Stub", _ => throw new InvalidOperationException("boom"));

        var result = runner.Run(check, Parse());

        Assert.Equal(Severity.Error, result.ResultSeverity);
        Assert.Contains("CHECK_FAILED", Assert.Single(result.Errors));
    }

    [Fact]
    public void RunAll_MultipleChecks_ReturnsResultsInOrder()
    {
        var runner = new DiagnosticRunner();
        var checks = new IDiagnosticCheck[]
        {
            new StubCheck("First", _ => DiagnosticResult.Info("First", "ok")),
            new StubCheck("Second", _ => DiagnosticResult.Info("Second", "ok")),
        };

        var results = runner.RunAll(checks, Parse());

        Assert.Equal(new[] { "First", "Second" }, results.Select(r => r.Name));
    }

    [Fact]
    public void RunAll_RespectsCancellationToken()
    {
        var runner = new DiagnosticRunner();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        var checks = new IDiagnosticCheck[]
        {
            new StubCheck("First", _ => DiagnosticResult.Info("First", "ok")),
            new StubCheck("Second", _ => DiagnosticResult.Info("Second", "ok")),
        };

        Assert.Throws<OperationCanceledException>(() => runner.RunAll(checks, Parse(), cts.Token));
    }

    private static ConnectionStringInfo Parse() =>
        ConnectionStringParser.Parse($"Server=localhost;Database=app;Password={SecretPassword}");

    private sealed class StubCheck : IDiagnosticCheck
    {
        private readonly Func<ConnectionStringInfo, DiagnosticResult> _run;

        public StubCheck(string name, Func<ConnectionStringInfo, DiagnosticResult> run)
        {
            Name = name;
            _run = run;
        }

        public string Name { get; }

        public string Description => "Test stub";

        public Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct) =>
            Task.FromResult(_run(info));
    }
}
