```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.19GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 10.0.404
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  ShortRun  : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4


```
| Method                        | Job       | Runtime   | IterationCount | LaunchCount | WarmupCount | Mean         | Error        | StdDev      | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------------ |---------- |---------- |--------------- |------------ |------------ |-------------:|-------------:|------------:|------:|--------:|-------:|----------:|------------:|
| Publish_1Handler              | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |     314.8 ns |      4.29 ns |     4.01 ns |     ? |       ? | 0.0072 |     624 B |           ? |
| Publish_5Handlers             | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |     557.3 ns |      2.95 ns |     2.76 ns |     ? |       ? | 0.0067 |     624 B |           ? |
| Publish_10Handlers            | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |     913.0 ns |      3.56 ns |     3.16 ns |     ? |       ? | 0.0067 |     624 B |           ? |
| Publish_50Handlers            | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |   3,626.8 ns |      4.82 ns |     4.03 ns |     ? |       ? | 0.0038 |     624 B |           ? |
| Publish_100Events_Sequential  | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |  31,549.3 ns |     98.63 ns |    87.43 ns |     ? |       ? | 0.7324 |   62400 B |           ? |
| Publish_1000Events_Sequential | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     | 350,151.1 ns |  1,148.90 ns | 1,074.69 ns |     ? |       ? | 7.3242 |  624002 B |           ? |
| Publish_1Handler              | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_5Handlers             | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_10Handlers            | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_50Handlers            | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_100Events_Sequential  | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_1000Events_Sequential | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_1Handler              | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_5Handlers             | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_10Handlers            | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_50Handlers            | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_100Events_Sequential  | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_1000Events_Sequential | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |          NA |     ? |       ? |     NA |        NA |           ? |
| Publish_1Handler              | ShortRun  | .NET 10.0 | 3              | 1           | 3           |     316.9 ns |     49.52 ns |     2.71 ns |     ? |       ? | 0.0072 |     624 B |           ? |
| Publish_5Handlers             | ShortRun  | .NET 10.0 | 3              | 1           | 3           |     560.8 ns |      5.75 ns |     0.32 ns |     ? |       ? | 0.0067 |     624 B |           ? |
| Publish_10Handlers            | ShortRun  | .NET 10.0 | 3              | 1           | 3           |     922.9 ns |     55.94 ns |     3.07 ns |     ? |       ? | 0.0067 |     624 B |           ? |
| Publish_50Handlers            | ShortRun  | .NET 10.0 | 3              | 1           | 3           |   3,631.9 ns |    277.73 ns |    15.22 ns |     ? |       ? | 0.0038 |     624 B |           ? |
| Publish_100Events_Sequential  | ShortRun  | .NET 10.0 | 3              | 1           | 3           |  32,097.8 ns |    420.40 ns |    23.04 ns |     ? |       ? | 0.7324 |   62400 B |           ? |
| Publish_1000Events_Sequential | ShortRun  | .NET 10.0 | 3              | 1           | 3           | 325,314.6 ns | 19,118.45 ns | 1,047.95 ns |     ? |       ? | 7.3242 |  624002 B |           ? |

Benchmarks with issues:
  DispatchScenariosBenchmarks.Publish_1Handler: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_5Handlers: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_10Handlers: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_50Handlers: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_100Events_Sequential: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_1000Events_Sequential: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  DispatchScenariosBenchmarks.Publish_1Handler: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  DispatchScenariosBenchmarks.Publish_5Handlers: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  DispatchScenariosBenchmarks.Publish_10Handlers: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  DispatchScenariosBenchmarks.Publish_50Handlers: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  DispatchScenariosBenchmarks.Publish_100Events_Sequential: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  DispatchScenariosBenchmarks.Publish_1000Events_Sequential: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
