# Performance Benchmarks & Allocation Report

> **Measured Environment:** BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251), AMD Ryzen 7 9800X3D 4.70GHz, 1 CPU, 8 logical and 8 physical cores, .NET SDK 10.0.403, .NET 10.0.14 (10.0.1426.52326), X64 RyuJIT x86-64-v4 (`ShortRun`: `IterationCount=3`, `LaunchCount=1`, `WarmupCount=3`).

---

## 1. Measured Identifier Benchmarks

Measured results from `EventBenchmarks` (`benchmarks/EricksonLopez.Events.Benchmarks/Program.cs`), gated against `benchmarks/results/baseline.json`:

| Method | Mean | Error | StdDev | Median | P95 | Op/s | Ratio | Allocated |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `EventId_TryFormat_ZeroAlloc` | **1.518 ns** | 0.3782 ns | 0.0207 ns | 1.527 ns | 1.533 ns | 658,598,915.3 | 0.02 | **0 B** |
| `EventId_New` (UUIDv7) | **78.747 ns** | 16.4701 ns | 0.9028 ns | 78.482 ns | 79.625 ns | 12,698,916.0 | 1.00 | **0 B** |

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
