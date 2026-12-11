using Xunit;

namespace ConnStringDoctor.Tests;

public class ConvertCommandRunnerTests
{
    private const string SqlServerConnectionString = "Server=db.local;Database=orders;User Id=app;Password=s3cret";

    [Fact]
    public void SqlServerToPostgres_DetectedSource_WritesHostAndUsernameAndReturnsZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = ConvertCommandRunner.Run(SqlServerConnectionString, "postgres", null, false, null, stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.Contains("Host=db.local", stdout.ToString());
        Assert.Contains("Username=app", stdout.ToString());
        Assert.Equal(string.Empty, stderr.ToString());
    }

    [Fact]
    public void UnmappedKey_ConvertedWithWarning_WritesWarningToStderrAndReturnsOne()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = ConvertCommandRunner.Run(
            "Server=db.local;Database=orders;Failover Partner=standby.local",
            "postgres",
            null,
            false,
            null,
            stdout,
            stderr);

        Assert.Equal(1, exitCode);
        Assert.Contains("Host=db.local", stdout.ToString());
        Assert.Contains("warning: ", stderr.ToString());
        Assert.Contains("failover partner", stderr.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UndetectableSourceWithoutFrom_WritesErrorAndReturnsTwo()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = ConvertCommandRunner.Run("Foo=bar;Baz=qux", "postgres", null, false, null, stdout, stderr);

        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, stdout.ToString());
        Assert.Contains("--from", stderr.ToString());
    }

    [Fact]
    public void RedactEnabled_PasswordIsHiddenFromStdout()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = ConvertCommandRunner.Run(SqlServerConnectionString, "postgres", null, true, null, stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("s3cret", stdout.ToString());
        Assert.Contains("host=db.local", stdout.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
