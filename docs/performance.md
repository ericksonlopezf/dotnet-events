# Performance Benchmarks & Allocation Report

> **Measured Environment:** BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon), AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores, .NET SDK 10.0.405, .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT x86-64-v3 (`Default` job; `ShortRun` also captured in `benchmarks/results/results/*-report-github.md`).

---

## 1. Measured Benchmarks & CI Regression Budgets

Measured results from `benchmarks/results/results/*-report-github.md` (`benchmarks/results/baseline.json` stores CI regression threshold budgets such as `25 ns` / `150 ns` enforced by `scripts/verify-benchmark-gate.ps1`):

| Method | Suite | Mean (`.NET 10.0` Default) | Mean (`ShortRun`) | Error | Gen0 | Allocated |
|---|---|---:|---:|---:|---:|---:|
| `EventId_TryFormat_ZeroAlloc` | `EventBenchmarks` | **3.189 ns** | **3.313 ns** | 0.0202 ns | — | **0 B** |
| `EventId_New` (UUIDv7) | `EventBenchmarks` | **770.994 ns** | 779.010 ns | 3.5793 ns | — | **0 B** |
| `Envelope_Create` | `EventBenchmarks` | **33.863 ns** | 36.973 ns | 0.3950 ns | 0.0048 | 80 B |
| `Envelope_Serialize_Json` | `EventBenchmarks` | **976.396 ns** | 999.330 ns | 7.5738 ns | 0.0610 | 1,048 B |
| `Envelope_Deserialize_Json` | `EventBenchmarks` | **2,792.916 ns** | 2,912.176 ns | 10.5465 ns | 0.1297 | 2,216 B |
| `Event_Publish_InMemory` | `EventBenchmarks` | **485.390 ns** | 501.760 ns | 4.1204 ns | 0.0324 | 552 B |
| `StaticRegistry_GetDescriptor_Cached` | `RegistryBenchmarks` | **9.029 ns** | 9.265 ns | 0.0539 ns | — | **0 B** |
| `Registry_TryGetDescriptor_ByType_N100` | `RegistryBenchmarks` | **3.987 ns** | 4.007 ns | 0.0169 ns | — | **0 B** |
| `Registry_TryGetDescriptor_ByEventType_N100` | `RegistryBenchmarks` | **25.653 ns** | 25.687 ns | 0.1081 ns | — | **0 B** |
| `EventBus_Sequential_1Handler` | `EventBusBenchmarks` | **622.2 ns** | 680.9 ns | 5.69 ns | 0.0534 | 896 B |
| `EventBus_Sequential_5Handlers` | `EventBusBenchmarks` | **1,029.1 ns** | 1,093.0 ns | 12.68 ns | 0.0725 | 1,224 B |
| `EventBus_Parallel_5Handlers` | `EventBusBenchmarks` | **1,781.2 ns** | 1,667.6 ns | 18.68 ns | 0.1373 | 2,312 B |
| `EventBus_WithMiddleware_1Handler` | `EventBusBenchmarks` | **706.6 ns** | 829.8 ns | 6.31 ns | 0.0534 | 896 B |
| `Publish_1Handler` | `DispatchScenariosBenchmarks` | **393.1 ns** | 472.7 ns | 2.72 ns | 0.0329 | 552 B |
| `Publish_50Handlers` | `DispatchScenariosBenchmarks` | **4,947.0 ns** | 5,204.6 ns | 17.86 ns | 0.0305 | 552 B |

---

## 2. Benchmark Suites & Regression Gate

The `benchmarks/EricksonLopez.Events.Benchmarks` project defines 4 BenchmarkDotNet suites evaluated against `benchmarks/results/baseline.json` via `scripts/verify-benchmark-gate.ps1`:

1. **`EventBenchmarks`**: `EventId_New`, `EventId_TryFormat_ZeroAlloc`, `Envelope_Create`, `Envelope_Serialize_Json`, `Envelope_Deserialize_Json`, `Event_Publish_InMemory`.
2. **`RegistryBenchmarks`**: `StaticRegistry_GetDescriptor_Cached`, `Registry_TryGetDescriptor_ByType_N1`, `Registry_TryGetDescriptor_ByType_N10`, `Registry_TryGetDescriptor_ByType_N100`, `Registry_TryGetDescriptor_ByEventType_N100`.
3. **`DispatchScenariosBenchmarks`**: `Publish_1Handler`, `Publish_5Handlers`, `Publish_10Handlers`, `Publish_50Handlers`, `Publish_100Events_Sequential`, `Publish_1000Events_Sequential`.
4. **`EventBusBenchmarks`**: `EventBus_Sequential_1Handler`, `EventBus_Sequential_5Handlers`, `EventBus_Parallel_5Handlers`, `EventBus_WithMiddleware_1Handler`.

---

## 3. Zero-Allocation Engineering Mechanics

| Operation | Mechanism | Allocation Profile |
|---|---|---|
| `EventId.TryFormat` / `TryParse(ReadOnlySpan<char>)` | `ISpanFormattable`, `IUtf8SpanFormattable`, and `ISpanParsable<T>` into `stackalloc` buffers | **0 B** heap allocation |
| `EventId.New()` / `CorrelationId.New()` | Lock-free monotonic RFC 9562 UUIDv7 `readonly record struct` wrapping `Guid.CreateVersion7` | **0 B** heap allocation |
| `StaticEventTypeRegistry.GetDescriptor<T>()` | Generic `Cache<TEvent>` + `FrozenDictionary` | **0 B** on steady-state lookup |
| `EventMetadata.CustomHeaders` | `FrozenDictionary<string, string>` with `StringComparer.OrdinalIgnoreCase` | O(1) lookup, immutable post-build |
| `EventEnvelope.Create` | Single immutable `sealed record` wrapping payload (`EventMetadata.Empty` reused) | Single envelope object allocation |
| `EventBus.PublishAsync` (`readonly record struct`) | Precompiled `HandlerInvoker<TEvent>` avoiding payload boxing + `ValueTask` synchronous completion | Zero payload boxing |

Reproduce locally via:

```bash
dotnet run -c Release --project benchmarks/EricksonLopez.Events.Benchmarks -- --filter "*"
```
