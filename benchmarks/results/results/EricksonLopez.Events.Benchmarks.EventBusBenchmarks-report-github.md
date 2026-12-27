```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 10.0.405
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun  : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Runtime=.NET 10.0  

```
| Method                           | Job       | Toolchain | IterationCount | LaunchCount | WarmupCount | Mean       | Error     | StdDev   | Median     | Min        | Max        | P50        | P90        | P95        | Op/s        | P99         | P99.9       | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|--------------------------------- |---------- |---------- |--------------- |------------ |------------ |-----------:|----------:|---------:|-----------:|-----------:|-----------:|-----------:|-----------:|-----------:|------------:|------------:|------------:|------:|--------:|-------:|----------:|------------:|
| EventBus_Sequential_1Handler     | .NET 10.0 | net10.0   | Default        | Default     | Default     |   622.2 ns |   5.69 ns |  5.32 ns |   622.5 ns |   613.7 ns |   629.5 ns |   622.5 ns |   627.7 ns |   628.4 ns | 1,607,194.1 |   629.27 ns |   629.47 ns |  1.00 |    0.01 | 0.0534 |     896 B |        1.00 |
| EventBus_Sequential_5Handlers    | .NET 10.0 | net10.0   | Default        | Default     | Default     | 1,029.1 ns |  12.68 ns | 11.86 ns | 1,025.1 ns | 1,015.1 ns | 1,055.4 ns | 1,025.1 ns | 1,044.3 ns | 1,049.2 ns |   971,744.6 | 1,054.18 ns | 1,055.29 ns |  1.65 |    0.02 | 0.0725 |    1224 B |        1.37 |
| EventBus_Parallel_5Handlers      | .NET 10.0 | net10.0   | Default        | Default     | Default     | 1,781.2 ns |  18.68 ns | 16.56 ns | 1,786.6 ns | 1,738.4 ns | 1,798.0 ns | 1,786.6 ns | 1,796.6 ns | 1,797.3 ns |   561,428.1 | 1,797.83 ns | 1,797.94 ns |  2.86 |    0.04 | 0.1373 |    2312 B |        2.58 |
| EventBus_WithMiddleware_1Handler | .NET 10.0 | net10.0   | Default        | Default     | Default     |   706.6 ns |   6.31 ns |  5.90 ns |   707.6 ns |   697.2 ns |   714.7 ns |   707.6 ns |   713.5 ns |   714.4 ns | 1,415,310.9 |   714.66 ns |   714.73 ns |  1.14 |    0.01 | 0.0534 |     896 B |        1.00 |
|                                  |           |           |                |             |             |            |           |          |            |            |            |            |            |            |             |             |             |       |         |        |           |             |
| EventBus_Sequential_1Handler     | ShortRun  | Default   | 3              | 1           | 3           |   680.9 ns |  34.06 ns |  1.87 ns |   680.5 ns |   679.3 ns |   682.9 ns |   680.5 ns |   682.5 ns |   682.7 ns | 1,468,621.9 |   682.90 ns |   682.94 ns |  1.00 |    0.00 | 0.0534 |     896 B |        1.00 |
| EventBus_Sequential_5Handlers    | ShortRun  | Default   | 3              | 1           | 3           | 1,093.0 ns |  29.30 ns |  1.61 ns | 1,092.3 ns | 1,091.9 ns | 1,094.8 ns | 1,092.3 ns | 1,094.3 ns | 1,094.6 ns |   914,914.3 | 1,094.79 ns | 1,094.84 ns |  1.61 |    0.00 | 0.0725 |    1224 B |        1.37 |
| EventBus_Parallel_5Handlers      | ShortRun  | Default   | 3              | 1           | 3           | 1,667.6 ns |  91.30 ns |  5.00 ns | 1,668.2 ns | 1,662.3 ns | 1,672.3 ns | 1,668.2 ns | 1,671.5 ns | 1,671.9 ns |   599,662.0 | 1,672.21 ns | 1,672.29 ns |  2.45 |    0.01 | 0.1373 |    2312 B |        2.58 |
| EventBus_WithMiddleware_1Handler | ShortRun  | Default   | 3              | 1           | 3           |   829.8 ns | 117.03 ns |  6.41 ns |   826.3 ns |   825.9 ns |   837.2 ns |   826.3 ns |   835.0 ns |   836.1 ns | 1,205,074.9 |   837.01 ns |   837.21 ns |  1.22 |    0.01 | 0.0534 |     896 B |        1.00 |
