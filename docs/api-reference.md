# API Reference — EricksonLopez.Events

Microsoft Learn-style technical specification of the public API surface across all 7 packages of **EricksonLopez.Events**, synchronized 1:1 with [`docs/showcase/api-inventory.md`](showcase/api-inventory.md) and [`samples/EricksonLopez.Events.Showcase`](../samples/EricksonLopez.Events.Showcase/EricksonLopez.Events.Showcase.csproj).

---

## `EricksonLopez.Events.Contracts.IEvent`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IEvent
{
    EricksonLopez.Events.Identifiers.EventId Id { get; }
    System.DateTimeOffset OccurredAt { get; }
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | — | Interface contract exposing read-only identity and UTC occurrence timestamp properties. | Implementations must remain immutable (`ELE001`, `ELE006`). | N/A |

### 3. Returns
Exposes `EventId` (`Id`) and `DateTimeOffset` (`OccurredAt`) on every domain and integration event.

### 4. Exceptions & Failure Contracts
No exceptions are thrown by the interface contract itself. Implementations must remain immutable (`ELE001`, `ELE006`).

### 5. Remarks
`IEvent` is the root abstraction in `EricksonLopez.Events.Contracts` (zero third-party dependencies). Prefer implementing `IDomainEvent` for internal bounded-context facts or `IIntegrationEvent` for cross-boundary contracts.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

public sealed record HeartbeatEvent(EventId Id, string Node, DateTimeOffset OccurredAt) : IEvent;
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[EventName("telemetry.heartbeat")]
[EventVersion(1)]
public readonly record struct TelemetryHeartbeatEvent(
    EventId Id,
    string NodeName,
    int ActiveWorkers,
    DateTimeOffset OccurredAt) : IEvent;
```

### 8. Best Practices
- Implement `IEvent` as a `sealed record` or `readonly record struct` so value-type dispatch avoids heap boxing.

### 9. Performance Profile
Zero overhead; `readonly record struct` implementations dispatch through `HandlerInvoker<TEvent>` without boxing.

### 10. Common Errors
- Declaring mutable `{ get; set; }` properties on an `IEvent` triggers Roslyn error `ELE001`.

### 11. When to Use
Use directly for generic infrastructure events (such as `readonly record struct` telemetry events) that are neither strictly domain nor cross-service contracts.

### 12. When NOT to Use
Do not use raw `IEvent` when `IDomainEvent` or `IIntegrationEvent` expresses the architectural boundary more clearly.

---

## `EricksonLopez.Events.Contracts.IDomainEvent`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IDomainEvent : IEvent
{
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | — | Marker interface extending `IEvent` for internal bounded-context events. | Must not leak into `IIntegrationEvent` contracts (`ELE005`). | N/A |

### 3. Returns
Marker contract; inherits `Id` and `OccurredAt` from `IEvent`.

### 4. Exceptions & Failure Contracts
Compile-time analyzer `ELE005` emits a warning if any `IIntegrationEvent` embeds an `IDomainEvent` directly or transitively.

### 5. Remarks
Domain events capture facts using the Ubiquitous Language of a single bounded context and must never leak across service boundaries.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

public sealed record OrderPlacedDomainEvent(EventId Id, Guid OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
```

### 7. Advanced Example
```csharp
using System;
using System.Collections.Generic;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

public sealed class OrderAggregate
{
    private readonly List<IDomainEvent> _events = new();
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _events.AsReadOnly();
    public void RaisePlaced(Guid orderId) => _events.Add(new OrderPlacedDomainEvent(EventId.New(), orderId, DateTimeOffset.UtcNow));
}
```

### 8. Best Practices
- Keep `IDomainEvent` types inside your `Domain` assembly, which references only `EricksonLopez.Events.Contracts`.

### 9. Performance Profile
Zero runtime overhead beyond the implementing record or struct.

### 10. Common Errors
- Embedding an `IDomainEvent` inside an `IIntegrationEvent` property triggers `ELE005`.

### 11. When to Use
Use for Aggregate Root state transitions within a single bounded context.

### 12. When NOT to Use
Do not publish `IDomainEvent` directly to external message brokers; translate to `IIntegrationEvent` first.

---

## `EricksonLopez.Events.Contracts.IIntegrationEvent`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IIntegrationEvent : IEvent
{
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | — | Marker interface extending `IEvent` for cross-boundary contracts. | Checked at compile time by `ELE001`, `ELE005`, and `ELE006`. | N/A |

### 3. Returns
Marker contract; inherits `Id` and `OccurredAt` from `IEvent`.

### 4. Exceptions & Failure Contracts
Checked by `ELE001`, `ELE005`, and `ELE006` at compile time.

### 5. Remarks
Always pair `IIntegrationEvent` implementations with `[EventName]`, `[EventVersion]`, and `[EventSource]` for stable cross-service serialization and polymorphic deserialization.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[EventName("orders.placed")]
[EventVersion(1)]
public sealed record OrderPlacedIntegrationEvent(EventId Id, Guid OrderId, DateTimeOffset OccurredAt) : IIntegrationEvent;
```

### 7. Advanced Example
```csharp
using System;
using System.Collections.Immutable;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[EventName("orders.placed")]
[EventVersion(2)]
[EventSource("ordering-service")]
public sealed record OrderPlacedV2IntegrationEvent(
    EventId Id,
    Guid OrderId,
    ImmutableArray<string> Skus,
    DateTimeOffset OccurredAt) : IIntegrationEvent;
```

### 8. Best Practices
- Use immutable collections (`ImmutableArray<T>`, `IReadOnlyList<T>`) and primitives on integration contracts.

### 9. Performance Profile
Designed for zero-reflection `System.Text.Json` `JsonSerializerContext` serialization.

### 10. Common Errors
- Using `List<T>` properties on integration events triggers `ELE006`.

### 11. When to Use
Use for events crossing bounded contexts, outbox tables, or CNCF CloudEvents gateways.

### 12. When NOT to Use
Do not use for internal aggregate invariants that should remain private to a domain model.

---

## `EricksonLopez.Events.Contracts.IEventHandler<in TEvent>`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IEventHandler<in TEvent> where TEvent : IEvent
{
    System.Threading.Tasks.ValueTask HandleAsync(TEvent eventInstance, System.Threading.CancellationToken cancellationToken = default);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `eventInstance` | `TEvent` | Event instance to process. | Must be non-null; `TEvent` must implement `IEvent`. | Required |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token. | Checked before/during async execution. | `default` |

### 3. Returns
`ValueTask` representing the asynchronous handling operation (`ValueTask.CompletedTask` allocates 0 bytes synchronously).

### 4. Exceptions & Failure Contracts
Handlers must be reference types (`class` or `record class`); value-type handlers trigger compile-time error `ELE007`.

### 5. Remarks
Contravariant `in TEvent` allows a handler for a base event type to be dispatched polymorphically by `HandlerRegistry`.

### 6. Basic Example
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;

public sealed class OrderHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    public ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.CompletedTask;
    }
}
```

### 7. Advanced Example
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Contracts;

public sealed class TenantAwareOrderHandler : IEventHandler<OrderPlacedIntegrationEvent>
{
    public async ValueTask HandleAsync(OrderPlacedIntegrationEvent eventInstance, CancellationToken cancellationToken = default)
    {
        var tenant = EventContext.TenantId;
        await Task.Delay(1, cancellationToken).ConfigureAwait(false);
    }
}
```

### 8. Best Practices
- Always pass `cancellationToken` to downstream async I/O calls and return `ValueTask.CompletedTask` on synchronous paths.

### 9. Performance Profile
0 B allocation when completing synchronously via `ValueTask.CompletedTask`; zero payload boxing via `HandlerInvoker<TEvent>`.

### 10. Common Errors
- Declaring a `struct` handler causes `ELE007` compile error.

### 11. When to Use
Use for standard domain and integration event handlers that only need the payload (and optional `EventContext`).

### 12. When NOT to Use
When handlers require direct compile-time access to `IEventEnvelope<TEvent>` properties (`Type`, `Version`, `Metadata`), implement `IEnvelopeEventHandler<TEvent>` instead.

---

## `EricksonLopez.Events.Contracts.IEnvelopeEventHandler<in TEvent>`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IEnvelopeEventHandler<in TEvent> where TEvent : IEvent
{
    System.Threading.Tasks.ValueTask HandleAsync(
        EricksonLopez.Events.Envelopes.IEventEnvelope<TEvent> envelope,
        System.Threading.CancellationToken cancellationToken = default);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `envelope` | `IEventEnvelope<TEvent>` | Covariant envelope wrapping payload and `EventMetadata`. | Must be non-null with non-null `Payload`. | Required |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token. | Checked before/during async execution. | `default` |

### 3. Returns
`ValueTask` representing the asynchronous handling operation.

### 4. Exceptions & Failure Contracts
Requires reference-type implementation (`ELE007`).

### 5. Remarks
Register via `services.AddEnvelopeEventHandler<TEvent, THandler>()`, `GeneratedEventServiceCollectionExtensions.AddGeneratedEventHandlers()`, or `InMemoryEventPublisher.Subscribe<TEvent>(IEnvelopeEventHandler<TEvent>)`.

### 6. Basic Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;

public sealed class AuditEnvelopeHandler : IEnvelopeEventHandler<OrderPlacedIntegrationEvent>
{
    public ValueTask HandleAsync(IEventEnvelope<OrderPlacedIntegrationEvent> envelope, CancellationToken cancellationToken = default)
    {
        var tenant = envelope.Metadata.TenantId;
        return ValueTask.CompletedTask;
    }
}
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Bus.Extensions;
using Microsoft.Extensions.DependencyInjection;

public static class EnvelopeRegistration
{
    public static void Configure(IServiceCollection services)
    {
        services.AddEventBus();
        services.AddEnvelopeEventHandler<OrderPlacedIntegrationEvent, AuditEnvelopeHandler>();
    }
}
```

### 8. Best Practices
- Use for outbox relays, audit loggers, and multi-tenant routers that inspect `envelope.Type`, `envelope.Version`, and `envelope.Metadata`.

### 9. Performance Profile
If `EventContext.Current` already holds an `IEventEnvelope<TEvent>`, `EventBus` passes it without reallocating a new envelope wrapper.

### 10. Common Errors
- Registering an `IEnvelopeEventHandler<T>` with `AddEventHandler` instead of `AddEnvelopeEventHandler` fails type constraints.

### 11. When to Use
Use when handlers explicitly require envelope metadata, semantic `EventType`, or schema `EventVersion`.

### 12. When NOT to Use
Do not use for pure domain handlers that should stay decoupled from transport envelope concepts.

---

## `EricksonLopez.Events.Contracts.IEventPublisher` / `IEventBus` / `IEventSubscriber` / `EventPublisherExtensions`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Contracts;

public interface IEventPublisher
{
    System.Threading.Tasks.ValueTask PublishAsync<TEvent>(TEvent eventInstance, System.Threading.CancellationToken cancellationToken = default) where TEvent : IEvent;
    System.Threading.Tasks.ValueTask PublishEnvelopeAsync<TEvent>(EricksonLopez.Events.Envelopes.IEventEnvelope<TEvent> envelope, System.Threading.CancellationToken cancellationToken = default) where TEvent : IEvent;
}

public interface IEventBus : IEventPublisher { }

public interface IEventSubscriber
{
    void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent;
    void Unsubscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent;
    void Subscribe<TEvent>(IEnvelopeEventHandler<TEvent> handler) where TEvent : IEvent;
    void Unsubscribe<TEvent>(IEnvelopeEventHandler<TEvent> handler) where TEvent : IEvent;
}

public static class EventPublisherExtensions
{
    public static System.Threading.Tasks.ValueTask PublishAsync<TEvent>(this IEventPublisher publisher, EricksonLopez.Events.Envelopes.EventEnvelope<TEvent> envelope, System.Threading.CancellationToken cancellationToken = default) where TEvent : IEvent;
    public static System.Threading.Tasks.ValueTask PublishAsync<TEvent>(this IEventPublisher publisher, EricksonLopez.Events.Envelopes.IEventEnvelope<TEvent> envelope, System.Threading.CancellationToken cancellationToken = default) where TEvent : IEvent;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `eventInstance` | `TEvent` | Event instance to publish. | Must be non-null (`ArgumentNullException`). | Required |
| `envelope` | `EventEnvelope<TEvent>` / `IEventEnvelope<TEvent>` | Envelope wrapping payload and metadata. | Must be non-null with non-null `Payload`. | Required |
| `handler` | `IEventHandler<TEvent>` / `IEnvelopeEventHandler<TEvent>` | Handler instance to register or remove. | Must be non-null; compared by reference identity. | Required |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token. | Rethrows `OperationCanceledException` when canceled. | `default` |

### 3. Returns
`PublishAsync` / `PublishEnvelopeAsync` return `ValueTask`; `Subscribe` / `Unsubscribe` return `void`.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException` on null inputs, `OperationCanceledException` when canceled, `InvalidOperationException` on reentrancy/cascade limit breaches, and `EventTypeNotFoundException` or `EventDispatchException` per `EventBusOptions`.

### 5. Remarks
`IEventPublisher` provides a default interface implementation of `PublishEnvelopeAsync` that establishes `EventContext.SetCurrent(envelope)`; `EventBus` and `InMemoryEventPublisher` implement optimized fast paths.

### 6. Basic Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;

public static class PublisherUsage
{
    public static ValueTask EmitAsync(IEventPublisher publisher, OrderPlacedIntegrationEvent evt, CancellationToken ct) =>
        publisher.PublishAsync(evt, ct);
}
```

### 7. Advanced Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;

public static class EnvelopePublisherUsage
{
    public static ValueTask EmitWithEnvelopeAsync(IEventBus bus, OrderPlacedIntegrationEvent evt, CancellationToken ct)
    {
        var envelope = EventEnvelope.Wrap(evt, correlationId: CorrelationId.New(), tenantId: TenantId.From("tenant-a"));
        return bus.PublishAsync(envelope, ct);
    }
}
```

### 8. Best Practices
- Inject `IEventPublisher` into application services to keep them agnostic of whether `EventBus`, `InMemoryEventPublisher`, or `FakeEventPublisher` is bound.

### 9. Performance Profile
Zero boxing on `PublishAsync<TEvent>` for value-type events via `HandlerInvoker<TEvent>`.

### 10. Common Errors
- Passing a `null` payload inside a custom `IEventEnvelope<TEvent>` implementation throws `ArgumentNullException`.

### 11. When to Use
Use `IEventBus` for DI-backed pipelines with middleware; use `IEventSubscriber` + `InMemoryEventPublisher` for lightweight DI-free pub/sub.

### 12. When NOT to Use
Do not use `IEventPublisher` directly to send durable cross-service messages without `EricksonLopez.Outbox`.

---

## `EricksonLopez.Events.Identifiers.EventId` / `CorrelationId` / `CausationId` / `TenantId` / `EventType` / `EventVersion`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Identifiers;

public readonly record struct EventId : System.IComparable<EventId>, System.IComparable, System.IEquatable<EventId>, System.ISpanFormattable, System.IUtf8SpanFormattable, System.ISpanParsable<EventId>
{
    public static readonly EventId Empty;
    public System.Guid Value { get; }
    public bool IsEmpty { get; }
    public EventId(System.Guid value);
    public static EventId New();
    public static EventId New(System.DateTimeOffset timestamp);
    public static EventId New(System.TimeProvider timeProvider);
    public static EventId From(System.Guid value);
}

public readonly record struct TenantId : System.IComparable<TenantId>, System.IComparable, System.IEquatable<TenantId>, System.ISpanFormattable, System.IUtf8SpanFormattable, System.ISpanParsable<TenantId>
{
    public static readonly TenantId Empty;
    public string Value { get; }
    public bool IsEmpty { get; }
    public TenantId(string value);
    public static TenantId From(string value);
    public static TenantId From(System.Guid value);
    public bool TryToGuid(out System.Guid tenantGuid);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `Guid` / `string` / `uint` | Underlying identifier value. | String IDs reject ASCII control characters (`< 0x20`, `0x7F`); `EventVersion` requires `>= 1`. | Required |
| `timestamp` / `timeProvider` | `DateTimeOffset` / `TimeProvider` | Timestamp source encoding the 48-bit Unix millisecond prefix for RFC 9562 UUIDv7. | Uses `TimeProvider.System` on parameterless `EventId.New()`. | `TimeProvider.System` |

### 3. Returns
Immutable `readonly record struct` value types implementing `ISpanFormattable`, `IUtf8SpanFormattable`, `ISpanParsable<T>`, comparison operators (`<`, `<=`, `>`, `>=`), and explicit/implicit conversions.

### 4. Exceptions & Failure Contracts
Invalid strings containing ASCII control characters or `EventVersion(0)` throw `ArgumentException` / `ArgumentOutOfRangeException`. `TryParse` returns `false` cleanly on malformed input.

### 5. Remarks
`EventType` and `TenantId` enforce case-insensitive (`OrdinalIgnoreCase`) equality; `CorrelationId` and `CausationId` use `Ordinal`. `default(EventVersion)` reports `Value == 1` and `IsUninitialized == true`.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.Identifiers;

var eventId = EventId.New();
var correlationId = CorrelationId.New();
var tenantId = TenantId.From("tenant-eu-01");
var eventType = EventType.From("orders.order-placed");
var version = EventVersion.V1;
```

### 7. Advanced Example
```csharp
using System;
using System.Globalization;
using EricksonLopez.Events.Identifiers;

Span<char> chars = stackalloc char[36];
EventId id = EventId.New(TimeProvider.System);
id.TryFormat(chars, out _, default, CultureInfo.InvariantCulture);
EventId.TryParse((ReadOnlySpan<char>)chars, out EventId parsed);
```

### 8. Best Practices
- Use `EventId.New()` for all primary keys and `TryFormat(Span<char>/Span<byte>)` on hot formatting paths.

### 9. Performance Profile
0 B heap allocation for struct creation, `TryFormat`, and `TryParse(ReadOnlySpan<char>)`.

### 10. Common Errors
- Checking `version.Value == 0` instead of `version.IsUninitialized` to detect `default(EventVersion)`.

### 11. When to Use
Use across all event contracts, envelopes, metadata headers, and outbox schemas.

### 12. When NOT to Use
Do not bypass `EventId.New()` with `Guid.NewGuid()` when chronological database indexing is required.

---

## `EricksonLopez.Events.Attributes` (`EventNameAttribute`, `EventVersionAttribute`, `EventSourceAttribute`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Attributes;

[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class EventNameAttribute : System.Attribute
{
    public string Name { get; }
    public EventNameAttribute(string name);
    public EricksonLopez.Events.Identifiers.EventType AsEventType();
}

[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class EventVersionAttribute : System.Attribute
{
    public uint Version { get; }
    public EventVersionAttribute(uint version);
    public EricksonLopez.Events.Identifiers.EventVersion AsEventVersion();
}

[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct | System.AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
public sealed class EventSourceAttribute : System.Attribute
{
    public string Source { get; }
    public EventSourceAttribute(string source);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `name` | `string` | Semantic event type name. | Must be non-null and non-whitespace (`ELE003`). | Required |
| `version` | `uint` | 1-based schema version number. | Must be `>= 1` (`ELE002`). | Required |
| `source` | `string` | Producer identifier or URI. | Must be non-null and non-whitespace (`ELE004`). | Required |

### 3. Returns
Metadata attributes consumed at compile time by `EventIncrementalGenerator` and at runtime by `StaticEventTypeRegistry`. `AsEventType()` and `AsEventVersion()` convert to strongly typed identifiers.

### 4. Exceptions & Failure Contracts
Throws `ArgumentException` / `ArgumentOutOfRangeException` on invalid values and emits compile-time diagnostics `ELE002`, `ELE003`, `ELE004`.

### 5. Remarks
`[assembly: EventSource("...")]` provides a default source for all events in an assembly when type-level `[EventSource]` is omitted.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Identifiers;

[EventName("orders.placed")]
[EventVersion(1)]
[EventSource("ordering-api")]
public sealed record OrderPlaced(EventId Id, DateTimeOffset OccurredAt) : IIntegrationEvent;
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Attributes;

var eventType = new EventNameAttribute("orders.placed").AsEventType();
var eventVersion = new EventVersionAttribute(2).AsEventVersion();
```

### 8. Best Practices
- Decorate every `IIntegrationEvent` with `[EventName]` and `[EventVersion]` so wire contracts survive CLR namespace refactors.

### 9. Performance Profile
Evaluated once at compile time by `EventIncrementalGenerator` or cached in `StaticEventTypeRegistry.Cache<TEvent>`.

### 10. Common Errors
- Passing `0u` to `[EventVersion(0)]` triggers compile-time error `ELE002`.

### 11. When to Use
Use on all integration events and assembly-wide producer declarations.

### 12. When NOT to Use
Optional for internal `IDomainEvent` records unless persisted in an event store.

---

## `EricksonLopez.Events.Metadata.EventMetadata` / `EventMetadataBuilder`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Metadata;

public sealed record EventMetadata
{
    public const int MaxCustomHeaders = 8192;
    public static readonly EventMetadata Empty;
    public EricksonLopez.Events.Identifiers.CorrelationId CorrelationId { get; init; }
    public EricksonLopez.Events.Identifiers.CausationId CausationId { get; init; }
    public EricksonLopez.Events.Identifiers.TenantId TenantId { get; init; }
    public string? Source { get; init; }
    public string? ContentType { get; init; }
    public System.Collections.Generic.IReadOnlyDictionary<string, string> CustomHeaders { get; init; }

    public EventMetadata(CorrelationId correlationId, CausationId causationId, TenantId tenantId, string? source = null, string? contentType = null, System.Collections.Generic.IReadOnlyDictionary<string, string>? customHeaders = null);
    public static EventMetadata Create(CorrelationId? correlationId = null, CausationId? causationId = null, TenantId? tenantId = null, string? source = null, string? contentType = null, System.Collections.Generic.IReadOnlyDictionary<string, string>? customHeaders = null);
    public static EventMetadata CreateChildFrom(EricksonLopez.Events.Envelopes.IEventEnvelope parent, System.Func<string, bool>? headerFilter = null);
    public EventMetadata WithHeader(string key, string value);
    public bool TryGetHeader(string key, out string? value);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `correlationId`, `causationId`, `tenantId` | Strongly typed IDs | Causal and multi-tenant correlation identifiers. | Optional; default to `.Empty`. | `.Empty` (`null` on `Create`) |
| `source`, `contentType` | `string?` | Producer source URI and payload media type. | Must not contain ASCII control characters. | `null` |
| `customHeaders` | `IReadOnlyDictionary<string, string>?` | Arbitrary transport/domain header bag. | Max `8192` (`MaxCustomHeaders`) entries; normalized to case-insensitive read-only storage. | `null` |
| `parent` | `IEventEnvelope` | Parent envelope for causal child derivation (`CreateChildFrom`). | Must be non-null (`ArgumentNullException`). | Required (`CreateChildFrom`) |

### 3. Returns
Deeply immutable `EventMetadata` instances with structural value equality across `CustomHeaders`.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException`, `ArgumentException` (control chars or blank keys), or `ArgumentOutOfRangeException` (`> MaxCustomHeaders`).

### 5. Remarks
`CreateChildFrom` copies `CorrelationId`, `TenantId`, and non-hop-specific custom headers while linking `CausationId` to `parent.Id` and excluding `cloudevents.id` / `cloudeventsid` / `originalceid` by default.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

var meta = new EventMetadataBuilder()
    .WithCorrelationId(CorrelationId.New())
    .WithTenantId(TenantId.From("tenant-a"))
    .WithHeader("X-Region", "us-east-1")
    .Build();
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Metadata;

EventMetadata DeriveChild(IEventEnvelope parent) =>
    EventMetadata.CreateChildFrom(parent, key => !key.StartsWith("X-Internal-", StringComparison.OrdinalIgnoreCase));
```

### 8. Best Practices
- Use `EventMetadataBuilder` for initial creation and `WithHeader` / `CreateChildFrom` for immutable transformations.

### 9. Performance Profile
Uses `FrozenDictionary<string, string>` on `Build()` for zero-allocation `TryGetHeader` reads.

### 10. Common Errors
- Assuming `CustomHeaders` can be mutated by downcasting to `IDictionary<string, string>`.

### 11. When to Use
Use whenever events carry correlation, causation, tenant, or transport headers.

### 12. When NOT to Use
Do not store large binary payloads inside `CustomHeaders`; place business data on the event record itself.

---

## `EricksonLopez.Events.Envelopes.EventEnvelope` / `EventEnvelope<TEvent>` / `IEventEnvelope`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Envelopes;

public interface IEventEnvelope
{
    EricksonLopez.Events.Identifiers.EventId Id { get; }
    EricksonLopez.Events.Identifiers.EventType Type { get; }
    EricksonLopez.Events.Identifiers.EventVersion Version { get; }
    System.DateTimeOffset OccurredAt { get; }
    EricksonLopez.Events.Metadata.EventMetadata Metadata { get; }
    object GetPayload();
}

public interface IEventEnvelope<out TEvent> : IEventEnvelope where TEvent : EricksonLopez.Events.Contracts.IEvent
{
    TEvent Payload { get; }
}

public static class EventEnvelope
{
    public static EventEnvelope<TEvent> Create<TEvent>(TEvent @event, Metadata.EventMetadata? metadata = null, Identifiers.EventType? type = null, Identifiers.EventVersion? version = null) where TEvent : Contracts.IEvent;
    public static EventEnvelope<TEvent> Wrap<TEvent>(TEvent @event, Metadata.EventMetadata metadata) where TEvent : Contracts.IEvent;
    public static EventEnvelope<TEvent> Wrap<TEvent>(TEvent @event, Identifiers.CorrelationId? correlationId = null, Identifiers.CausationId? causationId = null, Identifiers.TenantId? tenantId = null, string? source = null) where TEvent : Contracts.IEvent;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `@event` / `payload` | `TEvent` | Event payload implementing `IEvent`. | Must be non-null (`ArgumentNullException`). | Required |
| `metadata` | `EventMetadata?` | Envelope metadata bag. | Populates `Source` from `[EventSource]` if empty. | `null` (`EventMetadata.Empty`) |

### 3. Returns
Immutable `EventEnvelope<TEvent>` (`sealed record`) implementing `IEventEnvelope<TEvent>`.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException` if `payload` is null and `ArgumentException` if `Type` is empty or `Version` is uninitialized.

### 5. Remarks
Defaults are resolved from `StaticEventTypeRegistry.GetDescriptor<TEvent>()` and `payload.Id` / `payload.OccurredAt`.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Metadata;

var envelope = EventEnvelope.Create(orderEvent, EventMetadata.Empty);
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;

var envelope = EventEnvelope.Wrap(
    orderEvent,
    correlationId: CorrelationId.New(),
    causationId: CausationId.From("CMD-01"),
    tenantId: TenantId.From("tenant-01"),
    source: "orders-api");
```

### 8. Best Practices
- Use `IEventEnvelope` for polymorphic outbox/inbox storage and `EventEnvelope<TEvent>` for typed serialization.

### 9. Performance Profile
Single record allocation (80 B baseline when reusing `EventMetadata.Empty`).

### 10. Common Errors
- Omitting `[JsonSerializable(typeof(EventEnvelope<T>))]` in Native AOT `JsonSerializerContext`.

### 11. When to Use
Use whenever wrapping events for metadata propagation, outbox staging, CloudEvents conversion, or AOT JSON serialization.

### 12. When NOT to Use
Do not wrap raw `IDomainEvent` inside aggregates; wrap at the application/infrastructure boundary.

---

## `EricksonLopez.Events.Context.EventContext` / `IEventExecutionTracker`

### 1. Signature
```csharp
namespace EricksonLopez.Events.Context;

public interface IEventExecutionTracker
{
    bool IsCompleted(Identifiers.EventId eventId, System.Type handlerType);
    void MarkCompleted(Identifiers.EventId eventId, System.Type handlerType);
}

public static class EventContext
{
    public static Envelopes.IEventEnvelope? Current { get; }
    public static Metadata.EventMetadata? Metadata { get; }
    public static Identifiers.TenantId? TenantId { get; }
    public static Identifiers.CorrelationId? CorrelationId { get; }
    public static Identifiers.CausationId? CausationId { get; }
    public static IEventExecutionTracker? ExecutionTracker { get; }
    public static bool IsHandlerCompleted(Identifiers.EventId eventId, System.Type handlerType);
    public static void MarkHandlerCompleted(Identifiers.EventId eventId, System.Type handlerType);
    public static void Clear();
    public static System.IDisposable SetExecutionTracker(IEventExecutionTracker? tracker);
    public static System.IDisposable SetCurrent(Envelopes.IEventEnvelope? envelope);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `envelope` | `IEventEnvelope?` | Envelope attached to the current `AsyncLocal` frame. | Disposed scope restores prior frame via CAS `ReferenceEquals`. | Required (`SetCurrent`) |
| `tracker` | `IEventExecutionTracker?` | Execution tracker attached to the current `AsyncLocal` frame. | Disposed scope restores prior tracker via CAS `ReferenceEquals`. | Required (`SetExecutionTracker`) |
| `eventId`, `handlerType` | `EventId`, `Type` | Event ID and handler CLR type for idempotency checks. | `handlerType` must be non-null (`ArgumentNullException`); `EventId.Empty` is never deduplicated. | Required |

### 3. Returns
`SetCurrent` and `SetExecutionTracker` return `IDisposable` scopes restoring the prior value via CAS `ReferenceEquals`.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException` if `handlerType` is null in `IsHandlerCompleted` / `MarkHandlerCompleted`.

### 5. Remarks
`EventBus` and `InMemoryEventPublisher` manage `EventContext.Current` automatically during dispatch.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Context;

var tenant = EventContext.TenantId;
var correlation = EventContext.CorrelationId;
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Events.Context;
using EricksonLopez.Events.Identifiers;

using IDisposable scope = EventContext.SetExecutionTracker(customTracker);
if (!EventContext.IsHandlerCompleted(eventId, typeof(OrderHandler)))
{
    EventContext.MarkHandlerCompleted(eventId, typeof(OrderHandler));
}
```

### 8. Best Practices
- Always wrap `SetCurrent` and `SetExecutionTracker` in `using` blocks to guarantee deterministic restoration.

### 9. Performance Profile
Zero-allocation `AsyncLocal` reads; small `Scope` class allocation on `SetCurrent`.

### 10. Common Errors
- Relying on `IsHandlerCompleted` with `EventId.Empty` (intentionally returns `false` to prevent cross-instance poisoning).

### 11. When to Use
Use to read ambient correlation/tenant context inside handlers or coordinate idempotent retry tracking.

### 12. When NOT to Use
Do not use `EventContext` as a general-purpose dependency injection locator.

---

## `EricksonLopez.Events.Registry` (`IEventTypeRegistry`, `EventTypeRegistry`, `EventTypeRegistryBuilder`, `EventTypeDescriptor`, `StaticEventTypeRegistry`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Registry;

public sealed record EventTypeDescriptor(System.Type ClrType, Identifiers.EventType EventType, Identifiers.EventVersion Version, string? Source = null)
{
    public static EventTypeDescriptor For<TEvent>(Identifiers.EventType eventType, Identifiers.EventVersion? version = null, string? source = null);
}

public interface IEventTypeRegistry
{
    bool TryGetDescriptor(Identifiers.EventType eventType, out EventTypeDescriptor? descriptor);
    bool TryGetDescriptor(Identifiers.EventType eventType, Identifiers.EventVersion version, out EventTypeDescriptor? descriptor);
    bool TryGetDescriptor(System.Type clrType, out EventTypeDescriptor? descriptor);
    bool TryGetDescriptor<TEvent>(out EventTypeDescriptor? descriptor) where TEvent : Contracts.IEvent;
    System.Collections.Generic.IReadOnlyCollection<EventTypeDescriptor> GetAllDescriptors();
}

public static class StaticEventTypeRegistry
{
    public static bool IsFrozen { get; }
    public static IEventTypeRegistry Current { get; set; }
    public static void Freeze();
    public static void SetCurrent(IEventTypeRegistry registry, bool allowOverride = false);
    public static bool TryInitialize(IEventTypeRegistry registry);
    public static void Reset();
    public static EventTypeDescriptor GetDescriptor<TEvent>() where TEvent : Contracts.IEvent;
    public static Identifiers.EventType GetEventType<TEvent>() where TEvent : Contracts.IEvent;
    public static Identifiers.EventVersion GetVersion<TEvent>() where TEvent : Contracts.IEvent;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `descriptors` | `IEnumerable<EventTypeDescriptor>` | Event descriptors used to populate `EventTypeRegistry`. | Rejects colliding CLR types for the same `(EventType, EventVersion)` (`InvalidOperationException`). | Required |
| `registry` | `IEventTypeRegistry` | Registry instance assigned to `StaticEventTypeRegistry`. | Must be non-null (`ArgumentNullException`). | Required |
| `allowOverride` | `bool` | Allows replacing an already-initialized non-frozen registry. | Throws `InvalidOperationException` if frozen or `allowOverride == false` when already set. | `false` |

### 3. Returns
`EventTypeRegistry` provides O(1) `FrozenDictionary` lookups; `StaticEventTypeRegistry.TryInitialize` returns `true` only on first initialization.

### 4. Exceptions & Failure Contracts
Throws `InvalidOperationException` on conflicting `(EventType, EventVersion)` descriptors, unauthorized overwrites, or mutations after `Freeze()`.

### 5. Remarks
Call `StaticEventTypeRegistry.Freeze()` after startup initialization in production hosts to seal global event-type resolution.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Registry;

var registry = EventTypeRegistry.CreateBuilder()
    .Register<OrderPlacedIntegrationEvent>()
    .Build();
StaticEventTypeRegistry.TryInitialize(registry);
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Registry;

var registry = EventTypeRegistry.CreateBuilder()
    .Register(EventTypeDescriptor.For<OrderPlacedIntegrationEvent>(EventType.From("orders.placed"), EventVersion.V1, "orders"))
    .Register<OrderPlacedIntegrationEvent>("orders.placed", version: 2, source: "orders-v2")
    .Build();
registry.TryGetDescriptor(EventType.From("orders.placed"), EventVersion.From(2), out var v2Desc);
```

### 8. Best Practices
- Prefer `GeneratedEventRegistry.CreateRegistry()` + `TryInitialize()` + `Freeze()` in Native AOT services.

### 9. Performance Profile
0 B allocation and single-nanosecond lookup via `FrozenDictionary` and generic `Cache<TEvent>`.

### 10. Common Errors
- Calling `Reset()` or `SetCurrent()` after `Freeze()` throws `InvalidOperationException`.

### 11. When to Use
Use whenever mapping between semantic `(EventType, EventVersion)` and CLR types for serialization or CloudEvents.

### 12. When NOT to Use
Do not call `Reset()` in production code; `Reset()` is strictly for unit-test isolation.

---

## `EricksonLopez.Events.Bus` (`EventBus`, `EventBusOptions`, `EventBusServiceCollectionExtensions`, `IExecutionStrategy`, `MiddlewarePipeline`, `CausationDepthLimitMiddleware`, `HandlerRegistry`, `EventBusDiagnostics`, `InMemoryEventPublisher`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Bus;

public sealed class EventBus : Contracts.IEventBus
{
    public EventBus(Registry.IHandlerRegistry registry, System.IServiceProvider serviceProvider, Configuration.EventBusOptions options, System.Collections.Generic.IEnumerable<Middleware.IEventMiddleware>? middlewares = null, Microsoft.Extensions.Logging.ILogger<EventBus>? logger = null);
    public System.Threading.Tasks.ValueTask PublishAsync<TEvent>(TEvent eventInstance, System.Threading.CancellationToken cancellationToken = default) where TEvent : Contracts.IEvent;
    public System.Threading.Tasks.ValueTask PublishEnvelopeAsync<TEvent>(Envelopes.IEventEnvelope<TEvent> envelope, System.Threading.CancellationToken cancellationToken = default) where TEvent : Contracts.IEvent;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `registry` | `IHandlerRegistry` | Handler descriptor registry. | Must be non-null (`ArgumentNullException`). | Required |
| `serviceProvider` | `IServiceProvider` | DI service provider for handler and scope resolution. | Must be non-null (`ArgumentNullException`). | Required |
| `options` | `EventBusOptions` | Validated bus execution options. | `MaxReentrancyDepth > 0`, `MaxTotalCascadeDispatches > 0`, `MaxDegreeOfParallelism >= 0`. | Required |
| `middlewares` | `IEnumerable<IEventMiddleware>?` | Ordered middleware pipeline list. | Executed in registration order around strategy dispatch. | `null` |

### 3. Returns
`ValueTask` completing after all middlewares and `IExecutionStrategy` handlers finish.

### 4. Exceptions & Failure Contracts
Throws `InvalidOperationException` on invalid options or reentrancy/cascade overflow, `EventTypeNotFoundException` when `ThrowOnUnregisteredEvent == true` with zero handlers, and `EventDispatchException` under `ErrorHandlingPolicy.AggregateAndContinue`.

### 5. Remarks
Supports `EventExecutionMode.Sequential` and `Parallel`, `HandlerScopePolicy` (`Auto`, `CreatePerHandler`, `ReuseAmbientScope`), polymorphic base/interface handlers, `CausationDepthLimitMiddleware`, and `EventBusDiagnostics.TagRedactor`.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Extensions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus(opts =>
{
    opts.ExecutionMode = EventExecutionMode.Sequential;
    opts.ErrorPolicy = ErrorHandlingPolicy.FailFast;
});
services.AddEventHandler<OrderPlacedIntegrationEvent, OrderHandler>();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Bus.Configuration;
using EricksonLopez.Events.Bus.Diagnostics;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Bus.Middleware;
using Microsoft.Extensions.DependencyInjection;

EventBusDiagnostics.TagRedactor = (key, value) => key == "tenant.id" ? "[REDACTED]" : value;
services.AddEventBus(opts =>
{
    opts.ExecutionMode = EventExecutionMode.Parallel;
    opts.ScopePolicy = HandlerScopePolicy.CreatePerHandler;
    opts.MaxDegreeOfParallelism = 4;
    opts.ErrorPolicy = ErrorHandlingPolicy.AggregateAndContinue;
});
services.AddEventMiddleware<CausationDepthLimitMiddleware>(ServiceLifetime.Singleton);
```

### 8. Best Practices
- Call `AddGeneratedEventHandlers()` with `EricksonLopez.Events.Generators` to eliminate manual handler wiring.

### 9. Performance Profile
Zero payload boxing via typed `HandlerInvoker<TEvent>`, cached compiled middleware pipelines, and `ConcurrentDictionary` polymorphic handler resolution.

### 10. Common Errors
- Configuring `EventExecutionMode.Parallel` with `HandlerScopePolicy.ReuseAmbientScope` throws `InvalidOperationException`.

### 11. When to Use
Use `EventBus` via DI for all production ASP.NET Core / Worker Service applications; use `InMemoryEventPublisher` for DI-free local tools.

### 12. When NOT to Use
Do not use `EventBus` as a durable message queue across process restarts; persist events with `EricksonLopez.Outbox`.

---

## `EricksonLopez.Events.Serialization.SystemTextJson` (`EventsJsonSerializerOptionsExtensions`, Converters, `PolymorphicEventEnvelopeJsonConverter`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Serialization.SystemTextJson;

public static class EventsJsonSerializerOptionsExtensions
{
    public static System.Text.Json.JsonSerializerOptions AddEventsConverters(this System.Text.Json.JsonSerializerOptions options, Registry.IEventTypeRegistry? registry = null);
    public static System.Text.Json.JsonSerializerOptions AddEventEnvelopeConverter<TEvent>(this System.Text.Json.JsonSerializerOptions options) where TEvent : Contracts.IEvent;
    public static System.Text.Json.JsonSerializerOptions CreateDefaultOptions(Registry.IEventTypeRegistry? registry = null);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `options` | `JsonSerializerOptions` | Serializer options instance to configure idempotently. | Must be non-null (`ArgumentNullException`). | Required |
| `registry` | `IEventTypeRegistry?` | Registry used by `PolymorphicEventEnvelopeJsonConverter`. | Defaults to `StaticEventTypeRegistry.Current` when `null`. | `null` |

### 3. Returns
Configured `JsonSerializerOptions` containing `EventIdJsonConverter`, `EventTypeJsonConverter`, `EventVersionJsonConverter`, `CorrelationIdJsonConverter`, `CausationIdJsonConverter`, `TenantIdJsonConverter`, `EventMetadataJsonConverter`, `EventEnvelopeJsonConverterFactory`, and `PolymorphicEventEnvelopeJsonConverter`.

### 4. Exceptions & Failure Contracts
All converters fail closed with `JsonException` on malformed tokens, invalid versions (`0`), missing envelope `payload`, or exceeding `EventMetadataJsonConverter` header caps (`DefaultMaxCustomHeaders = 256`).

### 5. Remarks
All 6 identifier converters implement `ReadAsPropertyName` and `WriteAsPropertyName` for `Dictionary<TIdentifier, TValue>`. `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` registers AOT converters for both classes and `readonly record struct` events.

### 6. Basic Example
```csharp
using System.Text.Json;
using EricksonLopez.Events.Serialization.SystemTextJson;

JsonSerializerOptions options = EventsJsonSerializerOptionsExtensions.CreateDefaultOptions();
```

### 7. Advanced Example
```csharp
using System.Text.Json;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;

JsonSerializerOptions options = new JsonSerializerOptions()
    .AddEventsConverters(StaticEventTypeRegistry.Current)
    .AddEventEnvelopeConverter<TelemetryHeartbeatEvent>();
```

### 8. Best Practices
- Combine `CreateDefaultOptions(registry)` with a compile-time `JsonSerializerContext` (`new MyJsonContext(options)`).

### 9. Performance Profile
Zero runtime reflection when paired with `JsonSerializerContext` and `EricksonLopez.Events.Generators`.

### 10. Common Errors
- Deserializing `IEventEnvelope` without registering `(EventType, EventVersion)` in `IEventTypeRegistry` throws `JsonException`.

### 11. When to Use
Use for all `System.Text.Json` serialization of events, identifiers, metadata, and polymorphic envelopes.

### 12. When NOT to Use
Do not use reflection-based `JsonSerializer.Serialize(obj, options)` in Native AOT; pass `JsonTypeInfo<T>` from your `JsonSerializerContext`.

---

## `EricksonLopez.Events.CloudEvents` (`CloudEvent<TData>`, `CloudEventExtensions`, `CloudEventsJsonSerializerOptionsExtensions`, `CloudEventsJsonSerializerContext`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.CloudEvents
{
    public static class CloudEventExtensions
    {
        public const string OriginalCloudEventIdHeader = "originalceid";
        public const int MaxExtensionAttributeNameLength = 20;
        public static CloudEvent<TEvent> ToCloudEvent<TEvent>(this Envelopes.EventEnvelope<TEvent> envelope, string defaultSource, System.Uri? schemaBaseUri = null, string? subject = null) where TEvent : Contracts.IEvent;
        public static CloudEvent<TEvent> ToCloudEvent<TEvent>(this Envelopes.EventEnvelope<TEvent> envelope, System.Uri? defaultSource = null, System.Uri? schemaBaseUri = null, string? subject = null) where TEvent : Contracts.IEvent;
        public static Envelopes.EventEnvelope<TEvent> ToEventEnvelope<TEvent>(this CloudEvent<TEvent> cloudEvent) where TEvent : Contracts.IEvent;
    }
}

namespace EricksonLopez.Events.CloudEvents.Serialization
{
    public static class CloudEventsJsonSerializerOptionsExtensions
    {
        public static System.Text.Json.JsonSerializerOptions ConfigureForCloudEvents(this System.Text.Json.JsonSerializerOptions options);
        public static System.Text.Json.JsonSerializerOptions AddCloudEventsJsonContext(this System.Text.Json.JsonSerializerOptions options);
    }
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `envelope` / `cloudEvent` | `EventEnvelope<TEvent>` / `CloudEvent<TEvent>` | Source envelope or CloudEvent to convert. | Must be non-null (`ArgumentNullException`); `SpecVersion` must equal `"1.0"`. | Required |
| `defaultSource` | `string` / `Uri?` | Fallback RFC 3986 URI-reference if `Metadata.Source` is absent. | Must be a valid URI-reference when provided. | `null` (`Uri?` overload) |
| `schemaBaseUri` | `Uri?` | Optional base URI for generating `schemas/{type}/v{version}`. | Combined with semantic type and version when non-null. | `null` |
| `subject` | `string?` | Optional CloudEvents `subject` attribute. | Forwarded as `CloudEvent.Subject`. | `null` |
| `options` | `JsonSerializerOptions` | Serializer options configured fluently for CloudEvents v1.0.2. | Must be non-null (`ArgumentNullException`). | Required |

### 3. Returns
`CloudEvent<TEvent>`, restored `EventEnvelope<TEvent>`, or the configured `JsonSerializerOptions` instance for fluent chaining.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException` if `options`, `envelope`, or `cloudEvent` is `null`, `JsonException` if `SpecVersion != "1.0"`, `ArgumentException` for invalid URI-references, and `InvalidOperationException` if custom header keys normalize to reserved names or collide.

### 5. Remarks
`CloudEventsJsonSerializerOptionsExtensions.ConfigureForCloudEvents(this JsonSerializerOptions options)` configures `PropertyNamingPolicy = JsonNamingPolicy.CamelCase`, enables `PropertyNameCaseInsensitive = true`, and idempotently registers all `EricksonLopez.Events` identifier, metadata, and envelope converters via `AddEventsConverters()`. `AddCloudEventsJsonContext(this JsonSerializerOptions options)` delegates to `ConfigureForCloudEvents()` and idempotently attaches `CloudEventsJsonSerializerContext.Default` (`CloudEvent<JsonElement>`, `CloudEvent<string>`, `CloudEvent<byte[]>`) to `TypeInfoResolverChain` for Native AOT.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Events.CloudEvents;

var ce = envelope.ToCloudEvent("https://orders.example.com");
var restored = ce.ToEventEnvelope();
```

### 7. Advanced Example
```csharp
using System.Text.Json;
using EricksonLopez.Events.CloudEvents.Serialization;

var configuredOptions = new JsonSerializerOptions().ConfigureForCloudEvents();
configuredOptions.TypeInfoResolverChain.Add(CloudEventsJsonSerializerContext.Default);

var contextOptions = new JsonSerializerOptions().AddCloudEventsJsonContext();
string json = JsonSerializer.Serialize(cloudEventString, CloudEventsJsonSerializerContext.Default.CloudEventString);
```

### 8. Best Practices
- Keep custom header names within 20 lowercase alphanumeric characters when expecting CNCF CloudEvents egress.

### 9. Performance Profile
Zero-reflection AOT serialization via `CloudEventsJsonSerializerContext`.

### 10. Common Errors
- Using custom header keys with spaces or exceeding 20 normalized characters throws `InvalidOperationException`.

### 11. When to Use
Use at HTTP webhook, Event Grid, EventBridge, or CNCF CloudEvents broker boundaries.

### 12. When NOT to Use
Not needed for purely internal in-process `EventBus` communication.

---

## `EricksonLopez.Events.OpenTelemetry` (`EventsOpenTelemetryExtensions`, `EventTraceContextPropagator`, `TraceContextPropagationMiddleware`, `EventsDiagnostics`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.OpenTelemetry;

public static class EventsOpenTelemetryExtensions
{
    public static global::OpenTelemetry.Trace.TracerProviderBuilder AddEventsInstrumentation(this global::OpenTelemetry.Trace.TracerProviderBuilder builder);
    public static global::OpenTelemetry.Metrics.MeterProviderBuilder AddEventsInstrumentation(this global::OpenTelemetry.Metrics.MeterProviderBuilder builder);
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddEventsTracePropagation(this Microsoft.Extensions.DependencyInjection.IServiceCollection services);
}

public static class EventTraceContextPropagator
{
    public const string TraceParentHeaderName = "traceparent";
    public const string TraceStateHeaderName = "tracestate";
    public const string BaggageHeaderName = "baggage";
    public static Metadata.EventMetadata Inject(Metadata.EventMetadata? metadata, System.Diagnostics.Activity? activity = null);
    public static Envelopes.EventEnvelope<TEvent> Inject<TEvent>(Envelopes.EventEnvelope<TEvent> envelope, System.Diagnostics.Activity? activity = null) where TEvent : Contracts.IEvent;
    public static EventTracePropagationContext Extract(Metadata.EventMetadata? metadata);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `builder` | `TracerProviderBuilder` / `MeterProviderBuilder` | OpenTelemetry SDK builder to instrument. | Must be non-null (`ArgumentNullException`). | Required |
| `services` | `IServiceCollection` | DI container receiving `TraceContextPropagationMiddleware`. | Must be non-null (`ArgumentNullException`). | Required |
| `metadata` / `envelope` | `EventMetadata?` / `EventEnvelope<TEvent>` | Carrier to inject/extract W3C `traceparent`, `tracestate`, and `baggage`. | `envelope` must be non-null on `Inject<TEvent>`. | Required |

### 3. Returns
Configured OpenTelemetry builders, `IServiceCollection`, enriched metadata/envelopes, or `EventTracePropagationContext`.

### 4. Exceptions & Failure Contracts
Throws `ArgumentNullException` on null arguments; gracefully returns `default` `ActivityContext` when no valid W3C `traceparent` header is present.

### 5. Remarks
`AddEventsInstrumentation` subscribes to both `EventsDiagnostics.SourceName` (`"EricksonLopez.Events"`, `EventsDiagnostics.Version == "2.0.0"`) and `EventBusDiagnostics.SourceName` (`"EricksonLopez.Events.Bus"`, `EventBusDiagnostics.SourceVersion == "2.0.0"`). Note that telemetry `Version` / `SourceVersion` constants remain `"2.0.0"` in `v3.0.0` for observability schema continuity.

### 6. Basic Example
```csharp
using EricksonLopez.Events.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;

services.AddEventsTracePropagation();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.OpenTelemetry;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

using var tracer = Sdk.CreateTracerProviderBuilder().AddEventsInstrumentation().Build();
using var meter = Sdk.CreateMeterProviderBuilder().AddEventsInstrumentation().Build();
var extracted = EventTraceContextPropagator.Extract(envelope.Metadata);
```

### 8. Best Practices
- Configure `EventBusDiagnostics.TagRedactor` in multi-tenant production services to sanitize `tenant.id` or `exception.message` tags.

### 9. Performance Profile
Zero allocations when no `ActivitySource` listener or `Meter` listener is attached (`HasListeners()` / `Enabled` fast paths).

### 10. Common Errors
- Forgetting to register an OpenTelemetry SDK exporter/processor in the host application (`EricksonLopez.Events.OpenTelemetry` depends only on `OpenTelemetry.Api`).

### 11. When to Use
Use in all distributed systems requiring W3C trace continuity and event bus throughput/latency metrics.

### 12. When NOT to Use
Skip `AddEventsTracePropagation()` if no distributed tracing or cross-process envelopes are used.

---

## `EricksonLopez.Events.Testing` (`FakeEventPublisher`, `TestEventHandler<TEvent>`, `EventTestBuilder`, `EventEnvelopeTestBuilder<TEvent>`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Testing;

public sealed class FakeEventPublisher : Contracts.IEventBus
{
    public System.Collections.Generic.IReadOnlyList<Contracts.IEvent> PublishedEvents { get; }
    public System.Collections.Generic.IReadOnlyList<Envelopes.IEventEnvelope> PublishedEnvelopes { get; }
    public int Count { get; }
    public void SimulateFailure(System.Exception exception, int failureCount = 1);
    public System.Collections.Generic.IReadOnlyList<TEvent> GetEvents<TEvent>() where TEvent : Contracts.IEvent;
    public System.Collections.Generic.IReadOnlyList<TEvent> GetEvents<TEvent>(System.Func<TEvent, bool> predicate) where TEvent : Contracts.IEvent;
    public TEvent GetSingleEvent<TEvent>() where TEvent : Contracts.IEvent;
    public FakeEventPublisher ShouldHavePublished<TEvent>() where TEvent : Contracts.IEvent;
    public FakeEventPublisher ShouldHavePublished<TEvent>(System.Func<TEvent, bool> predicate) where TEvent : Contracts.IEvent;
    public FakeEventPublisher ShouldNotHavePublished<TEvent>() where TEvent : Contracts.IEvent;
    public FakeEventPublisher ShouldNotHavePublished<TEvent>(System.Func<TEvent, bool> predicate) where TEvent : Contracts.IEvent;
    public FakeEventPublisher ShouldHavePublishedCount<TEvent>(int expectedCount) where TEvent : Contracts.IEvent;
    public void Reset();
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `exception` | `Exception` | Exception thrown during simulated failures. | Must be non-null (`ArgumentNullException`). | Required |
| `failureCount` | `int` | Count of failing publishes before reverting to normal recording. | Must be positive (`>= 1`). | `1` |
| `predicate` | `Func<TEvent, bool>` | Filter predicate evaluated against published events. | Must be non-null (`ArgumentNullException`). | Required |

### 3. Returns
Fluent assertion methods return `FakeEventPublisher` for chaining; `TestEventHandler<T>` fluent configuration methods return `TestEventHandler<T>`.

### 4. Exceptions & Failure Contracts
Assertions throw descriptive `InvalidOperationException` on expectation mismatches.

### 5. Remarks
All members of `FakeEventPublisher` and `TestEventHandler<TEvent>` are thread-safe using `System.Threading.Lock`.

### 6. Basic Example
```csharp
using System.Threading.Tasks;
using EricksonLopez.Events.Testing;

var fake = new FakeEventPublisher();
await fake.PublishAsync(myEvent);
fake.ShouldHavePublished<OrderPlacedIntegrationEvent>().ShouldHavePublishedCount<OrderPlacedIntegrationEvent>(1);
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Events.Testing;

var envelope = EventTestBuilder.For(myEvent)
    .WithCorrelationId("corr-test")
    .WithTenantId("tenant-test")
    .WithVersion(2)
    .Build();
var spy = new TestEventHandler<OrderPlacedIntegrationEvent>().WithDelay(TimeSpan.FromMilliseconds(5));
```

### 8. Best Practices
- Use `FakeEventPublisher` and `TestEventHandler<TEvent>` instead of dynamic reflection mocks (`Moq`/`NSubstitute`) for Native AOT test compatibility.

### 9. Performance Profile
In-memory lock-protected collections; zero network or DI overhead.

### 10. Common Errors
- Shipping `EricksonLopez.Events.Testing` inside production runtime deployment dependencies instead of test projects.

### 11. When to Use
Use in unit and integration tests for verifying domain/application event emission and handler timing/failures.

### 12. When NOT to Use
Never register `FakeEventPublisher` in production DI containers.

---

## `EricksonLopez.Events.Generators` (`EventIncrementalGenerator`, Analyzers `ELE001`–`ELE007`)

### 1. Signature
```csharp
namespace EricksonLopez.Events.Generated;

public static class GeneratedEventRegistry
{
    public static global::EricksonLopez.Events.Registry.IEventTypeRegistry CreateRegistry();
}

namespace Microsoft.Extensions.DependencyInjection;

public static class GeneratedEventServiceCollectionExtensions
{
    public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddGeneratedEventHandlers(
        this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        global::Microsoft.Extensions.DependencyInjection.ServiceLifetime lifetime = global::Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `services` | `IServiceCollection` | Service collection receiving generated handler registrations. | Must be non-null (`ArgumentNullException`). | Required |
| `lifetime` | `ServiceLifetime` | DI lifetime assigned to registered handlers. | Defined `ServiceLifetime` enum value. | `ServiceLifetime.Scoped` |

### 3. Returns
`CreateRegistry()` returns an immutable `IEventTypeRegistry`; `AddGeneratedEventHandlers()` initializes `StaticEventTypeRegistry` and registers all compile-time discovered handlers.

### 4. Exceptions & Failure Contracts
Compile-time Roslyn diagnostics: `ELE001` (Error: mutable event member), `ELE002` (Error: `[EventVersion(0)]`), `ELE003` (Warning: empty `[EventName]`), `ELE004` (Warning: empty `[EventSource]`), `ELE005` (Warning: `IDomainEvent` leaked inside `IIntegrationEvent`), `ELE006` (Warning: mutable collection on event), `ELE007` (Error: value-type handler).

### 5. Remarks
Reference `EricksonLopez.Events.Generators` with `OutputItemType="Analyzer" ReferenceOutputAssembly="false"`. Also emits a `[ModuleInitializer]` calling `EventEnvelopeJsonConverterFactory.RegisterConverter<TEvent>()` for all accessible `IEvent` types.

### 6. Basic Example
```csharp
using EricksonLopez.Events.Bus.Extensions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus();
services.AddGeneratedEventHandlers();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Registry;

IEventTypeRegistry compileTimeRegistry = GeneratedEventRegistry.CreateRegistry();
StaticEventTypeRegistry.TryInitialize(compileTimeRegistry);
StaticEventTypeRegistry.Freeze();
```

### 8. Best Practices
- Use `AddGeneratedEventHandlers()` in all Native AOT applications to guarantee zero-reflection handler and JSON converter registration.

### 9. Performance Profile
Zero startup reflection scanning; O(1) compile-time generated delegates and registry entries.

### 10. Common Errors
- Referencing `EricksonLopez.Events.Generators` without `OutputItemType="Analyzer" ReferenceOutputAssembly="false"` in `<ProjectReference>`.

### 11. When to Use
Use in all applications consuming `EricksonLopez.Events` for compile-time safety (`ELE001`–`ELE007`) and AOT registration.

### 12. When NOT to Use
Do not register handlers manually with `AddEventHandler` for the same types already discovered by `AddGeneratedEventHandlers()` unless intentional duplicate registration is desired.

---

## Additional Bus, Execution, Exception & Analyzer Types

### `EricksonLopez.Events.Exceptions.EventValidationException`
```csharp
namespace EricksonLopez.Events.Exceptions;

public sealed class EventValidationException : System.Exception
{
    public EventValidationException(string message);
    public EventValidationException(string message, System.Exception innerException);
}
```
Thrown when an event contract or metadata invariant fails validation outside deserialization boundaries.

### `EricksonLopez.Events.Bus.Registry.HandlerDescriptor` & `HandlerRegistrationToken`
```csharp
namespace EricksonLopez.Events.Bus.Registry
{
    public sealed class HandlerDescriptor
    {
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)]
        public System.Type HandlerType { get; }
        public System.Type ServiceType { get; }
        public System.Func<object, object, System.Threading.CancellationToken, System.Threading.Tasks.ValueTask> Invoker { get; }
        public object? TypedInvoker { get; }

        public HandlerDescriptor(
            [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] System.Type handlerType,
            System.Type serviceType,
            System.Func<object, object, System.Threading.CancellationToken, System.Threading.Tasks.ValueTask> invoker,
            object? typedInvoker = null);
    }
}

namespace EricksonLopez.Events.Bus.Extensions
{
    public sealed class HandlerRegistrationToken
    {
        public System.Type EventType { get; }
        public Registry.HandlerDescriptor Descriptor { get; }
        public HandlerRegistrationToken(System.Type eventType, Registry.HandlerDescriptor descriptor);
    }
}
```

| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `handlerType` | `Type` | Concrete handler implementation type (`PublicConstructors`). | Must be non-null; reference type (`ELE007`). | Required |
| `serviceType` | `Type` | Resolved handler service interface type (`IEventHandler<T>` or `IEnvelopeEventHandler<T>`). | Must be non-null. | Required |
| `invoker` | `Func<object, object, CancellationToken, ValueTask>` | Compiled or generated handler invocation delegate. | Must be non-null. | Required |
| `typedInvoker` | `object?` | Strongly-typed `HandlerInvoker<TEvent>` avoiding value-type payload boxing. | Optional; `null` falls back to `invoker`. | `null` |
| `eventType` | `Type` | Event CLR type associated with the registration token. | Must be non-null (`HandlerRegistrationToken`). | Required |
| `descriptor` | `HandlerDescriptor` | Descriptor tracked by `HandlerRegistrationToken`. | Must be non-null (`HandlerRegistrationToken`). | Required |

### `SequentialExecutionStrategy` & `ParallelExecutionStrategy`
```csharp
namespace EricksonLopez.Events.Bus.Execution;

public sealed class SequentialExecutionStrategy : IExecutionStrategy
{
    public System.Threading.Tasks.ValueTask ExecuteAsync<TEvent>(
        System.Collections.Generic.IReadOnlyList<Registry.HandlerDescriptor> handlers,
        TEvent eventInstance,
        System.IServiceProvider serviceProvider,
        Configuration.EventBusOptions options,
        System.Threading.CancellationToken cancellationToken) where TEvent : Contracts.IEvent;
}

public sealed class ParallelExecutionStrategy : IExecutionStrategy
{
    public System.Threading.Tasks.ValueTask ExecuteAsync<TEvent>(
        System.Collections.Generic.IReadOnlyList<Registry.HandlerDescriptor> handlers,
        TEvent eventInstance,
        System.IServiceProvider serviceProvider,
        Configuration.EventBusOptions options,
        System.Threading.CancellationToken cancellationToken) where TEvent : Contracts.IEvent;
}
```
Both strategies enforce `ErrorHandlingPolicy.FailFast` vs `ErrorHandlingPolicy.AggregateAndContinue` (`EventDispatchException`) identically across single and multiple handlers, preserve cooperative `OperationCanceledException` tokens, and honor `EventBusOptions.ScopePolicy` (`ParallelExecutionStrategy` also enforces `MaxDegreeOfParallelism`).

| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `handlers` | `IReadOnlyList<HandlerDescriptor>` | Ordered handler descriptors to execute. | Must be non-null (`ArgumentNullException`). | Required |
| `eventInstance` | `TEvent` | Dispatched event instance. | Must be non-null (`ArgumentNullException`). | Required |
| `serviceProvider` | `IServiceProvider` | Root/ambient service provider for resolving handler scopes. | Must be non-null (`ArgumentNullException`). | Required |
| `options` | `EventBusOptions` | Bus execution options controlling error policy, scope policy, and concurrency. | Must be non-null (`ArgumentNullException`). | Required |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token. | Rethrows `OperationCanceledException` when canceled. | Required |

### Roslyn Diagnostic Analyzer Classes (`EricksonLopez.Events.Generators.Analyzers`)
- `EventImmutabilityAnalyzer`: reports `ELE001` (mutable event properties/fields) and `ELE006` (mutable collection properties on `IEvent`).
- `EventAttributeValidationAnalyzer`: reports `ELE002` (`[EventVersion(0)]`), `ELE003` (empty `[EventName]`), and `ELE004` (empty `[EventSource]`).
- `DomainEventLeakAnalyzer`: reports `ELE005` (`IDomainEvent` embedded directly or transitively in `IIntegrationEvent`).
- `EventHandlerTypeAnalyzer`: reports `ELE007` (`struct` or `record struct` implementing `IEventHandler<T>` or `IEnvelopeEventHandler<T>`).

See [`docs/analyzers.md`](analyzers.md) for rule documentation and `HelpLinkUri` anchors (`#ele001`–`#ele007`).
