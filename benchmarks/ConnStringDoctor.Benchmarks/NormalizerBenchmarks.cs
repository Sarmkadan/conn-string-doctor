using System.Text;
using BenchmarkDotNet.Attributes;

namespace ConnStringDoctor.Benchmarks;

/// <summary>
/// Measures <see cref="ConnectionStringNormalizer.Normalize(string, bool)"/> on connection
/// strings of increasing size (5, 20 and 100 key/value pairs).
/// </summary>
[MemoryDiagnoser]
public class NormalizerBenchmarks
{
    // Realistic keys, including aliases the normalizer canonicalizes (e.g. "pool size",
    // "Application Intent"). Keys are unique after alias resolution so no pair overwrites another.
    private static readonly (string Key, string Value)[] BaseParts =
    {
        ("Server", "bench-db.internal"),
        ("Database", "orders"),
        ("User ID", "app_user"),
        ("Connect Timeout", "15"),
        ("Encrypt", "True"),
        ("Pool Size", "100"),
        ("Min Pool Size", "5"),
        ("Application Name", "conn-string-doctor-bench"),
        ("Multiple Active Result Sets", "False"),
        ("Packet Size", "8192"),
        ("Application Intent", "ReadOnly"),
        ("Trust Server Certificate", "True"),
        ("Pooling", "True"),
        ("Command Timeout", "30"),
        ("Workstation ID", "bench-host"),
        ("Integrated Security", "False"),
        ("Load Balance Timeout", "60"),
        ("Retry Count", "3"),
        ("Persist Security Info", "False"),
        ("Connection Reset", "True"),
    };

    private string _shortConnectionString = string.Empty;
    private string _mediumConnectionString = string.Empty;
    private string _longConnectionString = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _shortConnectionString = BuildConnectionString(5);
        _mediumConnectionString = BuildConnectionString(20);
        _longConnectionString = BuildConnectionString(100);
    }

    [Benchmark(Baseline = true, Description = "Normalize short (5 keys)")]
    public string Normalize_Short() => ConnectionStringNormalizer.Normalize(_shortConnectionString);

    [Benchmark(Description = "Normalize medium (20 keys)")]
    public string Normalize_Medium() => ConnectionStringNormalizer.Normalize(_mediumConnectionString);

    [Benchmark(Description = "Normalize long (100 keys)")]
    public string Normalize_Long() => ConnectionStringNormalizer.Normalize(_longConnectionString);

    /// <summary>
    /// Builds a connection string with exactly <paramref name="keyCount"/> unique pairs:
    /// the realistic base pairs first, then synthetic "Custom Option NNN" pairs for padding.
    /// </summary>
    private static string BuildConnectionString(int keyCount)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < keyCount; i++)
        {
            var (key, value) = i < BaseParts.Length
                ? BaseParts[i]
                : ($"Custom Option {i:D3}", $"value-{i:D3}");

            sb.Append(key).Append('=').Append(value).Append(';');
        }

        return sb.ToString();
    }
}
