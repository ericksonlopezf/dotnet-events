# Roslyn Diagnostic Analyzers Reference

`EricksonLopez.Events.Generators` ships **7 Roslyn diagnostic analyzers** (`ELE001`–`ELE007`) that enforce event immutability, attribute validity, bounded-context isolation, and handler DI compatibility at compile time.

---

## Diagnostic Rules Summary

| Diagnostic ID | Analyzer Class | Category | Default Severity | Summary | CodeFix |
|---|---|---|---:|---|---:|
| [`ELE001`](#ele001) | `EventImmutabilityAnalyzer` | `DDD.Design` | **Error** | Event properties and fields must be immutable (`{ get; init; }` or `readonly`) | No |
| [`ELE002`](#ele002) | `EventAttributeValidationAnalyzer` | `DDD.Design` | **Error** | `[EventVersion]` argument must be greater than or equal to `1` | No |
| [`ELE003`](#ele003) | `EventAttributeValidationAnalyzer` | `DDD.Design` | Warning | `[EventName]` argument cannot be null, empty, or whitespace | No |
| [`ELE004`](#ele004) | `EventAttributeValidationAnalyzer` | `DDD.Design` | Warning | `[EventSource]` argument cannot be null, empty, or whitespace | No |
| [`ELE005`](#ele005) | `DomainEventLeakAnalyzer` | `DDD.Architecture` | Warning | `IIntegrationEvent` must not embed `IDomainEvent` directly or transitively | No |
| [`ELE006`](#ele006) | `EventImmutabilityAnalyzer` | `DDD.Design` | Warning | Event properties must not use mutable collection types or arrays | No |
| [`ELE007`](#ele007) | `EventHandlerTypeAnalyzer` | `DDD.Design` | **Error** | Event handlers (`IEventHandler<T>`, `IEnvelopeEventHandler<T>`) must be reference types | No |

---

## Rule Details

### ELE001

**Event types must be immutable (`EventImmutabilityAnalyzer`)**

- **Severity**: Error
- **Cause**: A concrete class or struct implementing `IEvent` declares an externally accessible property with a non-`init` setter or a non-`readonly` instance field anywhere in its inheritance hierarchy.
- **How to Fix**: Declare the event as a `sealed record` or `readonly record struct`, or restrict property setters to `init;` / `private set;`.

---

### ELE002

**Invalid event version in `[EventVersion]` (`EventAttributeValidationAnalyzer`)**

- **Severity**: Error
- **Cause**: `[EventVersion(0)]` is applied to an event type. Event schema versions are strictly 1-based.
- **How to Fix**: Supply a positive integer version (`>= 1`), such as `[EventVersion(1)]`.

---

### ELE003

**Empty event name in `[EventName]` (`EventAttributeValidationAnalyzer`)**

- **Severity**: Warning
- **Cause**: `[EventName]` is supplied a `null`, empty, or whitespace string.
- **How to Fix**: Provide a meaningful canonical event name (e.g., `[EventName("orders.placed")]`).

---

### ELE004

**Empty event source in `[EventSource]` (`EventAttributeValidationAnalyzer`)**

- **Severity**: Warning
- **Cause**: `[EventSource]` on an event type or assembly is supplied a `null`, empty, or whitespace string.
- **How to Fix**: Provide a non-empty producer identifier or RFC 3986 URI reference (e.g., `[EventSource("ordering-api")]`).

---

### ELE005

**Domain event leaked in integration event contract (`DomainEventLeakAnalyzer`)**

- **Severity**: Warning
- **Cause**: A concrete type implementing `IIntegrationEvent` exposes a property or accessible field whose type, array element type, or generic type argument implements `IDomainEvent`.
- **How to Fix**: Replace internal `IDomainEvent` references on integration contracts with independent DTO payloads or primitives.

---

### ELE006

**Event properties should use immutable collection types (`EventImmutabilityAnalyzer`)**

- **Severity**: Warning
- **Cause**: An `IEvent` property exposes an array (`T[]`) or mutable collection (`List<T>`, `Dictionary<K, V>`, `HashSet<T>`, `IList<T>`, `IDictionary<K, V>`, `ConcurrentDictionary<K, V>`, etc.).
- **How to Fix**: Replace mutable collections with `ImmutableArray<T>`, `IReadOnlyList<T>`, or `IReadOnlyDictionary<K, V>`.

---

### ELE007

**Event handlers must be reference types (`EventHandlerTypeAnalyzer`)**

- **Severity**: Error
- **Cause**: A `struct` or `record struct` implements `IEventHandler<TEvent>` or `IEnvelopeEventHandler<TEvent>`.
- **How to Fix**: Change the handler declaration to a `sealed class` or `sealed record class` so `Microsoft.Extensions.DependencyInjection` can manage its service lifetime.
