#nullable enable

namespace ConnStringDoctor;

/// <summary>
/// Runs the <c>convert</c> command: resolves source and target provider names, converts the connection string
/// and writes the result. Kept separate from <c>Program.cs</c> so the orchestration can be unit tested.
/// </summary>
internal static class ConvertCommandRunner
{
    private const int SuccessExitCode = 0;
    private const int UnmappedKeysExitCode = 1;
    private const int InvalidInputExitCode = 2;

    /// <summary>
    /// Converts <paramref name="connectionString"/> to the dialect of <paramref name="targetProvider"/>.
    /// </summary>
    /// <param name="connectionString">The connection string to convert; must not be null, empty or whitespace.</param>
    /// <param name="targetProvider">The target provider: <c>sqlserver</c>, <c>postgres</c>, <c>mysql</c> or <c>sqlite</c> (case-insensitive).</param>
    /// <param name="sourceProvider">The source provider, using the same names as <paramref name="targetProvider"/>; when null the source is detected from the connection string.</param>
    /// <param name="redact">When true, the converted connection string is passed through <see cref="ConnectionStringRedactor"/> before it is written.</param>
    /// <param name="outputFile">When not null, the converted connection string is written to this file instead of <paramref name="stdout"/>.</param>
    /// <param name="stdout">Receives the converted connection string.</param>
    /// <param name="stderr">Receives error messages, one <c>warning:</c> line per conversion warning, and the output-file confirmation.</param>
    /// <returns>
    /// 0 when every key was mapped, 1 when at least one key had no mapping for the target (the converted string is still written),
    /// or 2 for invalid input (missing or unknown provider, unreadable connection string, or undetectable source).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="stdout"/> or <paramref name="stderr"/> is null.</exception>
    public static int Run(
        string? connectionString,
        string? targetProvider,
        string? sourceProvider,
        bool redact,
        FileInfo? outputFile,
        TextWriter stdout,
        TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            stderr.WriteLine("error: --connection-string must not be empty");
            return InvalidInputExitCode;
        }

        var target = FromCliName(targetProvider);
        if (target is null)
        {
            stderr.WriteLine("error: --to must be one of: sqlserver, postgres, mysql, sqlite");
            return InvalidInputExitCode;
        }

        string? source;
        if (sourceProvider is null)
        {
            source = DetectSource(connectionString, stderr);
            if (source is null)
            {
                return InvalidInputExitCode;
            }
        }
        else
        {
            source = FromCliName(sourceProvider);
            if (source is null)
            {
                stderr.WriteLine("error: --from must be one of: sqlserver, postgres, mysql, sqlite");
                return InvalidInputExitCode;
            }
        }

        var info = ConnectionStringConverter.Parse(connectionString);
        if (info.OriginalParts.Count == 0)
        {
            stderr.WriteLine("error: connection string contains no key/value pairs");
            return InvalidInputExitCode;
        }

        info.Provider = source;

        ConversionResult result;
        try
        {
            result = new ConnectionStringConverter().Convert(info, target);
        }
        catch (ArgumentException ex)
        {
            stderr.WriteLine($"error: {ex.Message}");
            return InvalidInputExitCode;
        }

        var output = redact ? ConnectionStringRedactor.Redact(result.ConnectionString) : result.ConnectionString;

        if (outputFile is not null)
        {
            try
            {
                File.WriteAllText(outputFile.FullName, output);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                stderr.WriteLine($"error: could not write output file: {ex.Message}");
                return InvalidInputExitCode;
            }

            stderr.WriteLine($"Converted connection string written to: {outputFile.FullName}");
        }
        else
        {
            stdout.WriteLine(output);
        }

        foreach (var warning in result.Warnings)
        {
            stderr.WriteLine($"warning: {warning}");
        }

        return result.UnmappedKeys.Count > 0 ? UnmappedKeysExitCode : SuccessExitCode;
    }

    private static string? DetectSource(string connectionString, TextWriter stderr)
    {
        DbProvider detected;
        try
        {
            detected = ConnectionStringParser.Parse(connectionString).Provider;
        }
        catch (ArgumentException ex)
        {
            stderr.WriteLine($"error: could not parse connection string: {ex.Message}");
            return null;
        }

        var source = FromDbProvider(detected);
        if (source is null)
        {
            stderr.WriteLine("error: could not detect the source provider; pass --from (sqlserver, postgres, mysql or sqlite)");
        }

        return source;
    }

    private static string? FromCliName(string? name)
    {
        return name?.Trim().ToLowerInvariant() switch
        {
            "sqlserver" => "sqlserver",
            "postgres" => "postgres",
            "mysql" => "mysql",
            "sqlite" => "sqlite",
            _ => null
        };
    }

    private static string? FromDbProvider(DbProvider provider)
    {
        return provider switch
        {
            DbProvider.SqlServer => "sqlserver",
            DbProvider.PostgreSql => "postgres",
            DbProvider.MySql => "mysql",
            DbProvider.Sqlite => "sqlite",
            _ => null
        };
    }
}
