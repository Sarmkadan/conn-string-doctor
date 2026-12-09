#nullable enable

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace ConnStringDoctor;

/// <summary>
/// Diagnostic check that validates pooling related settings in a connection string.
/// </summary>
/// <remarks>
/// <para>
/// Not registered in the CLI check list (<c>Program.cs</c>). The CLI runs <see cref="PoolConfigAnalyzer"/>
/// for pooling diagnostics, so <c>diagnose</c> does not show the findings below. This check is used directly
/// and in tests.
/// </para>
/// <para>Detects:</para>
/// <list type="bullet">
/// <item><description><c>Pooling=false</c> or <c>Pooling=0</c> (warning).</description></item>
/// <item><description>Max Pool Size at or below 0 (error), above 500 (warning), or above 4096 (warning, "absurdly high").</description></item>
/// <item><description>Min Pool Size below 0 (error) or above 4096 (warning).</description></item>
/// <item><description>Min Pool Size greater than Max Pool Size (error).</description></item>
/// <item><description>A missing Max Pool Size (warning, default 100), a missing Connect Timeout (warning), or a Connect Timeout above 30 seconds (warning).</description></item>
/// </list>
/// <para>Severity: Error for invalid values (Max or Min out of range, Min greater than Max). Warning for everything else.</para>
/// <example>Max Pool Size of 0 (error):
/// <code>Server=localhost;Database=app;Max Pool Size=0</code>
/// </example>
/// <example>Min Pool Size greater than Max Pool Size (error):
/// <code>Server=localhost;Database=app;Min Pool Size=50;Max Pool Size=10</code>
/// </example>
/// <example>Max Pool Size above 500 (warning):
/// <code>Server=localhost;Database=app;Max Pool Size=800;Connect Timeout=30</code>
/// </example>
/// </remarks>
internal sealed class PoolConfigCheck : IDiagnosticCheck
{
    /// <summary>
    /// Gets the name of the diagnostic check.
    /// </summary>
    public string Name => "Pooling";

    /// <summary>
    /// Gets the description of the diagnostic check.
    /// </summary>
    public string Description => "Validates pooling related settings in connection strings";

    /// <summary>
    /// Runs the diagnostic check asynchronously on the provided <see cref="ConnectionStringInfo"/>.
    /// </summary>
    /// <param name="info">The parsed connection string information to evaluate.</param>
    /// <param name="ct">A cancellation token that can be used to cancel the operation.</param>
    /// <returns>
    /// A <see cref="Task{DiagnosticResult}"/> that resolves to a <see cref="DiagnosticResult"/>
    /// containing any warnings or errors identified during the check.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is <c>null</c>.</exception>
    public Task<DiagnosticResult> RunAsync(ConnectionStringInfo info, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new DiagnosticResult(Name);

        // Helper to get a property value under any of the provider-specific synonyms (case-insensitive)
        bool TryGet(out string? value, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (info.Properties.TryGetValue(key, out value))
                {
                    return true;
                }
            }

            value = null;
            return false;
        }

        static bool TryParseInt(string? text, out int parsed) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);

        // 1. Pooling = false -> warning
        if (TryGet(out var poolingValue, "Pooling"))
        {
            if (bool.TryParse(poolingValue, out var poolingBool))
            {
                if (!poolingBool)
                {
                    result.AddWarning("Pooling is disabled.");
                }
            }
            else if (poolingValue == "0")
            {
                result.AddWarning("Pooling is disabled (value '0').");
            }
        }

        // 2. MaxPoolSize handling
        int? maxPoolSize = null;
        if (TryGet(out var maxPoolSizeStr, "Max Pool Size", "Maximum Pool Size") && TryParseInt(maxPoolSizeStr, out var maxParsed))
        {
            maxPoolSize = maxParsed;

            // Validate MaxPoolSize
            if (maxParsed <= 0)
            {
                result.AddError("Max Pool Size must be greater than zero.");
            }
            else if (maxParsed > 4096)
            {
                result.AddWarning($"Max Pool Size is {maxParsed}, which is absurdly high (maximum allowed is 4096).");
            }
            else if (maxParsed > 500)
            {
                result.AddWarning($"Max Pool Size is {maxParsed}, which exceeds the recommended maximum of 500.");
            }
        }
        else
        {
            // MaxPoolSize not specified -> info about default (treated as warning level)
            result.AddWarning("Max Pool Size not specified; default is 100.");
        }

        // 3. MinPoolSize handling
        int? minPoolSize = null;
        if (TryGet(out var minPoolSizeStr, "Min Pool Size", "Minimum Pool Size") && TryParseInt(minPoolSizeStr, out var minParsed))
        {
            minPoolSize = minParsed;

            // Validate MinPoolSize (0 is valid and is the provider default)
            if (minParsed < 0)
            {
                result.AddError("Min Pool Size must not be negative.");
            }
            else if (minParsed > 4096)
            {
                result.AddWarning($"Min Pool Size is {minParsed}, which is absurdly high (maximum allowed is 4096).");
            }
        }

        // 4. MinPoolSize > MaxPoolSize -> error (fail)
        if (minPoolSize.HasValue && maxPoolSize.HasValue && minPoolSize.Value > maxPoolSize.Value)
        {
            result.AddError($"Min Pool Size ({minPoolSize.Value}) is greater than Max Pool Size ({maxPoolSize.Value}).");
        }

        // 5. Connect Timeout handling
        if (TryGet(out var timeoutStr, "Connect Timeout", "Connection Timeout", "Timeout") && TryParseInt(timeoutStr, out var timeout))
        {
            if (timeout > 30)
            {
                result.AddWarning($"Connect Timeout is {timeout} seconds, which may mask network problems.");
            }
        }
        else
        {
            // No Connect Timeout specified -> recommendation
            result.AddWarning("Connect Timeout not specified; consider setting it explicitly.");
        }

        return Task.FromResult(result);
    }
}
