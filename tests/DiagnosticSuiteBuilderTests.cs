#nullable enable

using Xunit;

namespace ConnStringDoctor.Tests;

public sealed class DiagnosticSuiteBuilderTests
{
    [Fact]
    public void Build_NoChecks_ReturnsEmptySuite()
    {
        var suite = new DiagnosticSuiteBuilder().Build();

        Assert.Empty(suite.Checks);
    }

    [Fact]
    public void AddCheck_Instance_IncludedInBuiltSuite()
    {
        var check = new StubCheck("Stub");

        var suite = new DiagnosticSuiteBuilder().AddCheck(check).Build();

        Assert.Same(check, Assert.Single(suite.Checks));
    }

    [Fact]
    public void AddCheckT_GenericType_BuildCreatesInstanceOfThatType()
    {
        var suite = new DiagnosticSuiteBuilder().AddCheck<GenericStubCheck>().Build();

        Assert.IsType<GenericStubCheck>(Assert.Single(suite.Checks));
    }

    [Fact]
    public void AddCheck_ChecksAddedInOrder_BuildPreservesOrder()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Second"))
            .AddCheck(new StubCheck("First"))
            .AddCheck<GenericStubCheck>()
            .Build();

        Assert.Equal(new[] { "Second", "First", "Generic" }, suite.Checks.Select(c => c.Name));
    }

    [Fact]
    public void AddCheck_NullInstance_ThrowsArgumentNullException()
    {
        var builder = new DiagnosticSuiteBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.AddCheck(null!));
    }

    [Fact]
    public void AddCheck_DuplicateName_ThrowsArgumentException()
    {
        var builder = new DiagnosticSuiteBuilder().AddCheck(new StubCheck("Stub"));

        var ex = Assert.Throws<ArgumentException>(() => builder.AddCheck(new StubCheck("Stub")));

        Assert.Contains("Stub", ex.Message);
    }

    [Fact]
    public void AddCheck_DuplicateNameDifferentCase_ThrowsArgumentException()
    {
        var builder = new DiagnosticSuiteBuilder().AddCheck(new StubCheck("Pool Config"));

        Assert.Throws<ArgumentException>(() => builder.AddCheck(new StubCheck("POOL CONFIG")));
    }

    [Fact]
    public void AddCheckT_SameTypeAddedTwice_ThrowsArgumentException()
    {
        var builder = new DiagnosticSuiteBuilder().AddCheck<GenericStubCheck>();

        Assert.Throws<ArgumentException>(() => builder.AddCheck<GenericStubCheck>());
    }

    [Fact]
    public void AddCheck_DuplicateRejected_SuiteKeepsOnlyFirstCheck()
    {
        var first = new StubCheck("Stub");
        var builder = new DiagnosticSuiteBuilder().AddCheck(first);

        Assert.Throws<ArgumentException>(() => builder.AddCheck(new StubCheck("Stub")));

        Assert.Same(first, Assert.Single(builder.Build().Checks));
    }

    [Fact]
    public void ExcludeCheck_NameAddedBefore_OmittedFromBuild()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Keep"))
            .AddCheck(new StubCheck("Drop"))
            .ExcludeCheck("Drop")
            .Build();

        Assert.Equal(new[] { "Keep" }, suite.Checks.Select(c => c.Name));
    }

    [Fact]
    public void ExcludeCheck_NameAddedAfter_OmittedFromBuild()
    {
        var suite = new DiagnosticSuiteBuilder()
            .ExcludeCheck("Drop")
            .AddCheck(new StubCheck("Drop"))
            .Build();

        Assert.Empty(suite.Checks);
    }

    [Fact]
    public void ExcludeCheck_DifferentCase_OmittedFromBuild()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck<GenericStubCheck>()
            .ExcludeCheck("GENERIC")
            .Build();

        Assert.Empty(suite.Checks);
    }

    [Fact]
    public void ExcludeCheck_UnknownName_DoesNotThrow()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Stub"))
            .ExcludeCheck("Missing")
            .Build();

        Assert.Single(suite.Checks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ExcludeCheck_NullEmptyOrWhitespace_ThrowsArgumentException(string? id)
    {
        var builder = new DiagnosticSuiteBuilder();

        Assert.ThrowsAny<ArgumentException>(() => builder.ExcludeCheck(id!));
    }

    [Fact]
    public void WithMinimumSeverity_Warning_RunDropsInfoResults()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Info", _ => DiagnosticResult.Info("Info", "ok")))
            .AddCheck(new StubCheck("Warn", _ => DiagnosticResult.Warning("Warn", "finding")))
            .AddCheck(new StubCheck("Fail", _ => DiagnosticResult.Error("Fail", "finding")))
            .WithMinimumSeverity(Severity.Warning)
            .Build();

        var results = suite.Run(Parse());

        Assert.Equal(new[] { "Warn", "Fail" }, results.Select(r => r.Name));
    }

    [Fact]
    public async Task RunAsync_WithMinimumSeverityError_ReturnsOnlyErrors()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Warn", _ => DiagnosticResult.Warning("Warn", "finding")))
            .AddCheck(new StubCheck("Fail", _ => DiagnosticResult.Error("Fail", "finding")))
            .WithMinimumSeverity(Severity.Error)
            .Build();

        var results = await suite.RunAsync(Parse());

        Assert.Equal(new[] { "Fail" }, results.Select(r => r.Name));
    }

    [Fact]
    public void Build_DefaultMinimumSeverity_KeepsInfoResults()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Info", _ => DiagnosticResult.Info("Info", "ok")))
            .Build();

        Assert.Equal(Severity.Info, suite.MinimumSeverity);
        Assert.Single(suite.Run(Parse()));
    }

    [Fact]
    public void WithMinimumSeverity_UndefinedValue_ThrowsArgumentOutOfRangeException()
    {
        var builder = new DiagnosticSuiteBuilder();

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithMinimumSeverity((Severity)99));
    }

    [Fact]
    public void Run_CheckThrows_ErrorResultKeptWhenSeverityFilterIsError()
    {
        var suite = new DiagnosticSuiteBuilder()
            .AddCheck(new StubCheck("Throwing", _ => throw new InvalidOperationException("boom")))
            .WithMinimumSeverity(Severity.Error)
            .Build();

        var result = Assert.Single(suite.Run(Parse()));

        Assert.Equal(Severity.Error, result.ResultSeverity);
    }

    [Fact]
    public void Build_CalledAgainAfterAddingCheck_EarlierSuiteIsUnchanged()
    {
        var builder = new DiagnosticSuiteBuilder().AddCheck(new StubCheck("First"));
        var earlier = builder.Build();

        builder.AddCheck(new StubCheck("Second")).WithMinimumSeverity(Severity.Error);

        Assert.Single(earlier.Checks);
        Assert.Equal(Severity.Info, earlier.MinimumSeverity);
        Assert.Equal(2, builder.Build().Checks.Count);
    }

    private static ConnectionStringInfo Parse() =>
        ConnectionStringParser.Parse("Server=localhost;Database=app;");

    private class StubCheck : IDiagnosticCheck
    {
        private readonly Func<ConnectionStringInfo, DiagnosticResult> _run;

        public StubCheck(string name, Func<ConnectionStringInfo, DiagnosticResult>? run = null)
        {
            Name = name;
            _run = run ?? (_ => DiagnosticResult.Info(name, "ok"));
        }

        public string Name { get; }

        public string Description => "Test stub";

        public Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct) =>
            Task.FromResult(_run(info));
    }

    private sealed class GenericStubCheck : IDiagnosticCheck
    {
        public string Name => "Generic";

        public string Description => "Test stub";

        public Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct) =>
            Task.FromResult(DiagnosticResult.Info(Name, "ok"));
    }
}
