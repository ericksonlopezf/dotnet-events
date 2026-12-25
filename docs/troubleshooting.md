# Diagnostics and Troubleshooting Guide — EricksonLopez.Events

Guide to identify and resolve compile-time analyzer diagnostics and runtime exceptions when working with **EricksonLopez.Events**.

---

## 1. Roslyn Analyzer Diagnostic Codes

| Code | Severity | Message Summary | Cause | Resolution |
|---|---|---|---|---|
| **ELE001** | Error | Event types must be immutable | An `IEvent` type declares a non-`init` setter or a public/internal/protected non-`readonly` field. | Use `sealed record` / `readonly record struct` or `{ get; init; }` properties and `readonly` fields. |
| **ELE002** | Error | Invalid event version in `[EventVersion]` | `[EventVersion(0)]` was specified. | Specify a positive 1-based integer (`>= 1`). |
| **ELE003** | Warning | Empty event name in `[EventName]` | `[EventName]` argument is null, empty, or whitespace. | Provide a non-empty semantic event type name (e.g., `"orders.order-placed"`). |
| **ELE004** | Warning | Empty event source in `[EventSource]` | `[EventSource]` argument on a type or assembly is null, empty, or whitespace. | Provide a valid producer identifier or URI. |
| **ELE005** | Warning | Domain event leaked in integration event | An `IIntegrationEvent` exposes a property or field referencing an `IDomainEvent` directly or via arrays/generics. | Map domain data to flat integration DTO fields. |
| **ELE006** | Warning | Event properties should use immutable collections | An `IEvent` property exposes a mutable collection (`List<T>`, `Dictionary<,>`, `T[]`, `ConcurrentDictionary<,>`). | Replace with `ImmutableArray<T>`, `IReadOnlyList<T>`, or `IReadOnlyDictionary<,>`. |
| **ELE007** | Error | Event handlers must be reference types | A `struct` or `record struct` implements `IEventHandler<T>` or `IEnvelopeEventHandler<T>`. | Change the handler type to `sealed class` or `sealed record`. |

---

## 2. Common Runtime Exceptions

### `EventDispatchException`
- **Cause**: One or more handlers threw an exception during dispatch under `ErrorHandlingPolicy.AggregateAndContinue`.
- **Diagnosis**: Inspect `ex.EventType` and iterate `ex.InnerExceptions` to diagnose every failed handler.

### `EventTypeNotFoundException`
- **Cause**: `EventBusOptions.ThrowOnUnregisteredEvent` is `true` and no handlers are registered for the published event type.
- **Diagnosis**: Register handlers via `services.AddEventHandler<TEvent, THandler>()` or `services.AddGeneratedEventHandlers()`, or set `ThrowOnUnregisteredEvent = false`.

### `InvalidOperationException: Maximum reentrancy depth exceeded`
- **Cause**: Nested cascading publications exceeded `EventBusOptions.MaxReentrancyDepth` (default `10`), `MaxTotalCascadeDispatches` (default `1024`), or `CausationDepthLimitMiddleware.MaxDepth` (default `16`).
- **Diagnosis**: Break cyclic event loops between handlers or adjust depth limits deliberately.

### `NotSupportedException` during Native AOT JSON Serialization
- **Cause**: The event payload or `EventEnvelope<TEvent>` was not registered in a compile-time `JsonSerializerContext`, or a `readonly record struct` event envelope converter was not registered.
- **Diagnosis**: Add `[JsonSerializable(typeof(EventEnvelope<MyEvent>))]` to your `JsonSerializerContext` and reference `EricksonLopez.Events.Generators` (or call `options.AddEventEnvelopeConverter<MyEvent>()`).

---

## 3. .NET Code Analysis Warnings (`CA1305`)

- **Cause**: Calling `TryFormat` or `ToString()` without an explicit `IFormatProvider`.
- **Resolution**: Pass `System.Globalization.CultureInfo.InvariantCulture`.
