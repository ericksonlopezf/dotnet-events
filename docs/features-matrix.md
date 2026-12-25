# Features & Target Framework Compatibility Matrix

---

## 1. Target Framework Support

| Package | .NET 10.0 LTS (`net10.0`) | .NET Standard 2.0 (`netstandard2.0`) | NativeAOT | Trimming Safe |
|---|:---:|:---:|:---:|:---:|
| `EricksonLopez.Events` | ✅ | ➖ | ✅ | ✅ |
| `EricksonLopez.Events.Contracts` | ✅ | ➖ | ✅ | ✅ |
| `EricksonLopez.Events.CloudEvents` | ✅ | ➖ | ✅ | ✅ |
| `EricksonLopez.Events.Generators` | ➖ (Consumed by `net10.0`) | ✅ | ➖ (Compile-Time) | ➖ (Compile-Time) |
| `EricksonLopez.Events.OpenTelemetry` | ✅ | ➖ | ✅ | ✅ |
| `EricksonLopez.Events.Serialization.SystemTextJson` | ✅ | ➖ | ✅ | ✅ |
| `EricksonLopez.Events.Testing` | ✅ | ➖ | ✅ | ✅ |

---

## 2. Roslyn Diagnostic Rules

| Diagnostic ID | Severity | Category | Description |
|---|---|---|---|
| `ELE001` | Error | DDD.Design | Event types must be immutable (`readonly record struct` or `sealed record` with init-only properties and `readonly` fields) |
| `ELE002` | Error | DDD.Design | Invalid event version in `[EventVersion]` (must be integer $\ge 1$) |
| `ELE003` | Warning | DDD.Design | Empty or whitespace-only event name in `[EventName]` |
| `ELE004` | Warning | DDD.Design | Empty or whitespace-only event source in `[EventSource]` |
| `ELE005` | Warning | DDD.Architecture | Domain event (`IDomainEvent`) leaked in integration event contract |
| `ELE006` | Warning | DDD.Design | Event properties must not expose mutable collections (`List<T>`, `IList<T>`, `IDictionary<K, V>`, `ConcurrentDictionary<K, V>`) |
| `ELE007` | Error | DDD.Design | Event handlers (`IEventHandler<T>`, `IEnvelopeEventHandler<T>`) must be reference types (`class` / `record class`) |

