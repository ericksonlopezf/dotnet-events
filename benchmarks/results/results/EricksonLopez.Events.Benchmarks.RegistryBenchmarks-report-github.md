```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 10.0.405
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun  : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Runtime=.NET 10.0  

```
| Method                                     | Job       | Toolchain | IterationCount | LaunchCount | WarmupCount | Mean      | Error     | StdDev    | Median    | Min       | Max       | P50       | P90       | P95       | Op/s          | P99      | P99.9    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------------------------- |---------- |---------- |--------------- |------------ |------------ |----------:|----------:|----------:|----------:|----------:|----------:|----------:|----------:|----------:|--------------:|---------:|---------:|------:|--------:|----------:|------------:|
| StaticRegistry_GetDescriptor_Cached        | .NET 10.0 | net10.0   | Default        | Default     | Default     |  9.029 ns | 0.0539 ns | 0.0504 ns |  9.003 ns |  8.990 ns |  9.147 ns |  9.003 ns |  9.093 ns |  9.112 ns | 110,759,021.1 |  9.14 ns |  9.15 ns |  1.00 |    0.01 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N1        | .NET 10.0 | net10.0   | Default        | Default     | Default     |  4.768 ns | 0.0187 ns | 0.0166 ns |  4.762 ns |  4.748 ns |  4.808 ns |  4.762 ns |  4.787 ns |  4.796 ns | 209,745,763.3 |  4.81 ns |  4.81 ns |  0.53 |    0.00 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N10       | .NET 10.0 | net10.0   | Default        | Default     | Default     |  3.971 ns | 0.0108 ns | 0.0096 ns |  3.969 ns |  3.951 ns |  3.987 ns |  3.969 ns |  3.982 ns |  3.984 ns | 251,849,334.3 |  3.99 ns |  3.99 ns |  0.44 |    0.00 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N100      | .NET 10.0 | net10.0   | Default        | Default     | Default     |  3.987 ns | 0.0169 ns | 0.0141 ns |  3.983 ns |  3.971 ns |  4.021 ns |  3.983 ns |  4.005 ns |  4.013 ns | 250,834,804.2 |  4.02 ns |  4.02 ns |  0.44 |    0.00 |         - |          NA |
| Registry_TryGetDescriptor_ByEventType_N100 | .NET 10.0 | net10.0   | Default        | Default     | Default     | 25.653 ns | 0.1081 ns | 0.0958 ns | 25.602 ns | 25.545 ns | 25.842 ns | 25.602 ns | 25.767 ns | 25.798 ns |  38,982,262.6 | 25.83 ns | 25.84 ns |  2.84 |    0.02 |         - |          NA |
|                                            |           |           |                |             |             |           |           |           |           |           |           |           |           |           |               |          |          |       |         |           |             |
| StaticRegistry_GetDescriptor_Cached        | ShortRun  | Default   | 3              | 1           | 3           |  9.265 ns | 4.6876 ns | 0.2569 ns |  9.286 ns |  8.998 ns |  9.510 ns |  9.286 ns |  9.466 ns |  9.488 ns | 107,934,348.2 |  9.51 ns |  9.51 ns |  1.00 |    0.03 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N1        | ShortRun  | Default   | 3              | 1           | 3           |  4.000 ns | 0.3810 ns | 0.0209 ns |  3.993 ns |  3.983 ns |  4.023 ns |  3.993 ns |  4.017 ns |  4.020 ns | 250,029,177.2 |  4.02 ns |  4.02 ns |  0.43 |    0.01 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N10       | ShortRun  | Default   | 3              | 1           | 3           |  3.986 ns | 0.0691 ns | 0.0038 ns |  3.987 ns |  3.982 ns |  3.990 ns |  3.987 ns |  3.989 ns |  3.990 ns | 250,849,315.2 |  3.99 ns |  3.99 ns |  0.43 |    0.01 |         - |          NA |
| Registry_TryGetDescriptor_ByType_N100      | ShortRun  | Default   | 3              | 1           | 3           |  4.007 ns | 0.3931 ns | 0.0215 ns |  3.998 ns |  3.991 ns |  4.031 ns |  3.998 ns |  4.025 ns |  4.028 ns | 249,573,879.6 |  4.03 ns |  4.03 ns |  0.43 |    0.01 |         - |          NA |
| Registry_TryGetDescriptor_ByEventType_N100 | ShortRun  | Default   | 3              | 1           | 3           | 25.687 ns | 0.1397 ns | 0.0077 ns | 25.686 ns | 25.681 ns | 25.696 ns | 25.686 ns | 25.694 ns | 25.695 ns |  38,929,573.3 | 25.70 ns | 25.70 ns |  2.77 |    0.07 |         - |          NA |
