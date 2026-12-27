```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 10.0.405
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun  : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Runtime=.NET 10.0  

```
| Method                      | Job       | Toolchain | IterationCount | LaunchCount | WarmupCount | Mean         | Error       | StdDev     | Median       | Min          | Max          | P50          | P90          | P95          | Op/s          | P99         | P99.9       | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |---------- |---------- |--------------- |------------ |------------ |-------------:|------------:|-----------:|-------------:|-------------:|-------------:|-------------:|-------------:|-------------:|--------------:|------------:|------------:|------:|--------:|-------:|----------:|------------:|
| EventId_New                 | .NET 10.0 | net10.0   | Default        | Default     | Default     |   770.994 ns |   3.5793 ns |  3.1730 ns |   769.754 ns |   768.585 ns |   779.373 ns |   769.754 ns |   774.787 ns |   776.506 ns |   1,297,026.6 |   778.80 ns |   779.32 ns | 1.000 |    0.01 |      - |         - |          NA |
| EventId_TryFormat_ZeroAlloc | .NET 10.0 | net10.0   | Default        | Default     | Default     |     3.189 ns |   0.0202 ns |  0.0179 ns |     3.181 ns |     3.174 ns |     3.222 ns |     3.181 ns |     3.221 ns |     3.222 ns | 313,583,339.7 |     3.22 ns |     3.22 ns | 0.004 |    0.00 |      - |         - |          NA |
| Envelope_Create             | .NET 10.0 | net10.0   | Default        | Default     | Default     |    33.863 ns |   0.3950 ns |  0.3501 ns |    33.819 ns |    33.481 ns |    34.654 ns |    33.819 ns |    34.301 ns |    34.426 ns |  29,530,876.2 |    34.61 ns |    34.65 ns | 0.044 |    0.00 | 0.0048 |      80 B |          NA |
| Envelope_Serialize_Json     | .NET 10.0 | net10.0   | Default        | Default     | Default     |   976.396 ns |   7.5738 ns |  6.3244 ns |   977.160 ns |   967.014 ns |   988.803 ns |   977.160 ns |   982.351 ns |   985.188 ns |   1,024,174.8 |   988.08 ns |   988.73 ns | 1.266 |    0.01 | 0.0610 |    1048 B |          NA |
| Envelope_Deserialize_Json   | .NET 10.0 | net10.0   | Default        | Default     | Default     | 2,792.916 ns |  10.5465 ns |  9.3492 ns | 2,791.302 ns | 2,777.000 ns | 2,809.319 ns | 2,791.302 ns | 2,806.701 ns | 2,808.629 ns |     358,048.7 | 2,809.18 ns | 2,809.31 ns | 3.623 |    0.02 | 0.1297 |    2216 B |          NA |
| Event_Publish_InMemory      | .NET 10.0 | net10.0   | Default        | Default     | Default     |   485.390 ns |   4.1204 ns |  3.6526 ns |   484.199 ns |   481.166 ns |   493.966 ns |   484.199 ns |   489.787 ns |   491.381 ns |   2,060,200.0 |   493.45 ns |   493.91 ns | 0.630 |    0.01 | 0.0324 |     552 B |          NA |
|                             |           |           |                |             |             |              |             |            |              |              |              |              |              |              |               |             |             |       |         |        |           |             |
| EventId_New                 | ShortRun  | Default   | 3              | 1           | 3           |   779.010 ns |  77.3378 ns |  4.2391 ns |   776.724 ns |   776.404 ns |   783.901 ns |   776.724 ns |   782.466 ns |   783.183 ns |   1,283,681.3 |   783.76 ns |   783.89 ns | 1.000 |    0.01 |      - |         - |          NA |
| EventId_TryFormat_ZeroAlloc | ShortRun  | Default   | 3              | 1           | 3           |     3.313 ns |   1.0981 ns |  0.0602 ns |     3.285 ns |     3.272 ns |     3.382 ns |     3.285 ns |     3.363 ns |     3.373 ns | 301,811,059.6 |     3.38 ns |     3.38 ns | 0.004 |    0.00 |      - |         - |          NA |
| Envelope_Create             | ShortRun  | Default   | 3              | 1           | 3           |    36.973 ns |   5.2235 ns |  0.2863 ns |    36.963 ns |    36.692 ns |    37.264 ns |    36.963 ns |    37.204 ns |    37.234 ns |  27,046,901.7 |    37.26 ns |    37.26 ns | 0.047 |    0.00 | 0.0048 |      80 B |          NA |
| Envelope_Serialize_Json     | ShortRun  | Default   | 3              | 1           | 3           |   999.330 ns | 169.0802 ns |  9.2679 ns |   997.059 ns |   991.408 ns | 1,009.522 ns |   997.059 ns | 1,007.029 ns | 1,008.275 ns |   1,000,670.9 | 1,009.27 ns | 1,009.50 ns | 1.283 |    0.01 | 0.0610 |    1048 B |          NA |
| Envelope_Deserialize_Json   | ShortRun  | Default   | 3              | 1           | 3           | 2,912.176 ns | 997.6919 ns | 54.6869 ns | 2,883.680 ns | 2,877.623 ns | 2,975.226 ns | 2,883.680 ns | 2,956.917 ns | 2,966.072 ns |     343,385.8 | 2,973.40 ns | 2,975.04 ns | 3.738 |    0.06 | 0.1297 |    2216 B |          NA |
| Event_Publish_InMemory      | ShortRun  | Default   | 3              | 1           | 3           |   501.760 ns |  30.8766 ns |  1.6924 ns |   502.171 ns |   499.900 ns |   503.209 ns |   502.171 ns |   503.001 ns |   503.105 ns |   1,992,985.1 |   503.19 ns |   503.21 ns | 0.644 |    0.00 | 0.0324 |     552 B |          NA |
