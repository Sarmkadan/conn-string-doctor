using Xunit;

namespace ConnStringDoctor.Tests;

/// <summary>
/// xUnit tests for <see cref="DiagnosticResultMarkdownRenderer"/> and <see cref="DiagnosticResultHtmlRenderer"/>.
/// </summary>
public class DiagnosticResultRendererTests
{
    [Fact]
    public void Markdown_WhenWarningContainsSpecialCharacters_EscapesOnceWithoutDoubleEncoding()
    {
        var results = new[] { DiagnosticResult.Warning("SpecialCheck", "a|b <c> & d") };

        var markdown = DiagnosticResultMarkdownRenderer.Render(results);

        Assert.Contains("| 1 | a&#124;b &lt;c&gt; &amp; d |", markdown);
        Assert.DoesNotContain("&amp;#124;", markdown);
        Assert.DoesNotContain("&amp;lt;", markdown);
    }

    [Fact]
    public void Markdown_WhenErrorIsMultiLine_KeepsTableRowOnOneLine()
    {
        var result = new DiagnosticResult("TlsCheck");
        result.AddError("first line\nsecond line");

        var markdown = DiagnosticResultMarkdownRenderer.Render(new[] { result });
        var lines = markdown.Split('\n');

        Assert.Contains("| 1 | first line<br/>second line |", markdown);
        Assert.DoesNotContain(lines, line => line.StartsWith("second line", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Html_WhenErrorResult_UsesSeverityErrorClass()
    {
        var results = new[] { DiagnosticResult.Error("FailingCheck", "boom") };

        var html = DiagnosticResultHtmlRenderer.Render(results);

        Assert.Contains("<span class=\"severity-error\">(Error)</span>", html);
        Assert.DoesNotContain("<span class=\"severity-info\">(Error)</span>", html);
    }

    [Fact]
    public void Html_WhenWarningResult_UsesSeverityWarningClass()
    {
        var results = new[] { DiagnosticResult.Warning("WarnCheck", "careful") };

        var html = DiagnosticResultHtmlRenderer.Render(results);

        Assert.Contains("<span class=\"severity-warning\">(Warning)</span>", html);
    }

    [Fact]
    public void Html_WhenMessageContainsHtmlCharacters_EncodesThem()
    {
        var results = new[] { DiagnosticResult.Warning("XssCheck", "<script>alert('x')</script> & \"q\"") };

        var html = DiagnosticResultHtmlRenderer.Render(results);

        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("&amp;", html);
        Assert.Contains("&quot;q&quot;", html);
    }

    [Fact]
    public void Markdown_WhenIncludeSuccessFalse_OmitsPassingChecks()
    {
        var results = new[] { PassingResult(), DiagnosticResult.Warning("FailingCheck", "w") };

        var withoutSuccess = DiagnosticResultMarkdownRenderer.Render(results, includeSuccess: false);
        var withSuccess = DiagnosticResultMarkdownRenderer.Render(results, includeSuccess: true);

        Assert.DoesNotContain("PassingProbeCheck", withoutSuccess);
        Assert.DoesNotContain("## Successful Checks", withoutSuccess);
        Assert.Contains("FailingCheck", withoutSuccess);
        Assert.Contains("PassingProbeCheck", withSuccess);
    }

    [Fact]
    public void Html_WhenIncludeSuccessFalse_OmitsPassingChecks()
    {
        var results = new[] { PassingResult(), DiagnosticResult.Warning("FailingCheck", "w") };

        var withoutSuccess = DiagnosticResultHtmlRenderer.Render(results, includeSuccess: false);
        var withSuccess = DiagnosticResultHtmlRenderer.Render(results, includeSuccess: true);

        Assert.DoesNotContain("PassingProbeCheck", withoutSuccess);
        Assert.DoesNotContain("<h2>Successful Checks</h2>", withoutSuccess);
        Assert.Contains("FailingCheck", withoutSuccess);
        Assert.Contains("PassingProbeCheck", withSuccess);
    }

    private static DiagnosticResult PassingResult()
    {
        var result = new DiagnosticResult("PassingProbeCheck");
        result.SetMessage("all good");
        return result;
    }
}
