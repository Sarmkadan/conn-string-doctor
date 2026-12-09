using BenchmarkDotNet.Running;

// Runs every [Benchmark] class in this assembly. Examples:
//   dotnet run -c Release -- --filter "*Normalizer*"
//   dotnet run -c Release -- --job dry --filter "*"
BenchmarkSwitcher.FromAssembly(typeof(ConnStringDoctor.Benchmarks.NormalizerBenchmarks).Assembly).Run(args);
