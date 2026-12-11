#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Fluent builder for <see cref="DiagnosticSuite"/>.
/// </summary>
/// <remarks>
/// <para>Check identity is <see cref="IDiagnosticCheck.Name"/>, compared case-insensitively. Adding two checks with the same name is rejected
/// when the second one is added, so a suite never contains duplicates.</para>
/// <para><see cref="ExcludeCheck"/> is applied at <see cref="Build"/> time, so it can be called before or after the matching check is added.
/// Excluding a name that no check uses has no effect.</para>
/// <example>
/// <code>
/// var suite = new DiagnosticSuiteBuilder()
///     .AddCheck&lt;PoolConfigCheck&gt;()
///     .AddCheck&lt;TimeoutSanityCheck&gt;()
///     .ExcludeCheck("Pool Config")
///     .WithMinimumSeverity(Severity.Warning)
///     .Build();
/// </code>
/// </example>
/// </remarks>
internal sealed class DiagnosticSuiteBuilder
{
    private readonly List<IDiagnosticCheck> _checks = new();
    private readonly HashSet<string> _checkNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _excludedNames = new(StringComparer.OrdinalIgnoreCase);
    private Severity _minimumSeverity = Severity.Info;

    /// <summary>
    /// Creates a new check of type <typeparamref name="T"/> with its parameterless constructor and adds it to the suite.
    /// </summary>
    /// <typeparam name="T">The check type to instantiate.</typeparam>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when a check with the same <see cref="IDiagnosticCheck.Name"/> was already added.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the new check's <see cref="IDiagnosticCheck.Name"/> is null or empty.</exception>
    public DiagnosticSuiteBuilder AddCheck<T>() where T : IDiagnosticCheck, new()
    {
        return AddCheck(new T());
    }

    /// <summary>
    /// Adds an existing check instance to the suite. Checks run in the order they were added.
    /// </summary>
    /// <param name="check">The check to add.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="check"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when a check with the same <see cref="IDiagnosticCheck.Name"/> was already added.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="IDiagnosticCheck.Name"/> is null or empty.</exception>
    public DiagnosticSuiteBuilder AddCheck(IDiagnosticCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);

        if (!_checkNames.Add(check.Name))
        {
            throw new ArgumentException($"A check named '{check.Name}' has already been added.", nameof(check));
        }

        _checks.Add(check);
        return this;
    }

    /// <summary>
    /// Removes the check with the given name from the suite when it is built. Names are compared case-insensitively.
    /// </summary>
    /// <param name="id">The <see cref="IDiagnosticCheck.Name"/> of the check to exclude.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is null, empty or whitespace.</exception>
    public DiagnosticSuiteBuilder ExcludeCheck(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        _excludedNames.Add(id);
        return this;
    }

    /// <summary>
    /// Sets the lowest result severity that the built suite returns. Results below it are dropped. The default is <see cref="Severity.Info"/>, which keeps every result.
    /// </summary>
    /// <param name="severity">The minimum severity to keep.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="severity"/> is not a defined <see cref="Severity"/> value.</exception>
    public DiagnosticSuiteBuilder WithMinimumSeverity(Severity severity)
    {
        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "Value is not a defined Severity.");
        }

        _minimumSeverity = severity;
        return this;
    }

    /// <summary>
    /// Creates a suite from the checks added so far, omitting excluded names. Later changes to the builder do not affect suites already built.
    /// </summary>
    /// <returns>A new <see cref="DiagnosticSuite"/>. It is empty when no checks remain after exclusions.</returns>
    public DiagnosticSuite Build()
    {
        var checks = _checks
            .Where(check => !_excludedNames.Contains(check.Name))
            .ToList();

        return new DiagnosticSuite(checks, _minimumSeverity);
    }
}
