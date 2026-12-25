# EricksonLopez.Events.Contracts

Zero-dependency L0 Foundation contracts, monotonic RFC 9562 UUIDv7 identifiers, immutable metadata, and `EventEnvelope<TEvent>` abstractions for domain and integration events on `.NET 10 LTS` (`net10.0`), with 100% Native AOT and trimming compatibility (`IsAotCompatible=true`).

> **Full Ecosystem Documentation:** [Repository README](https://github.com/ericksonlopezf/dotnet-events#readme) | [Official Docs](https://github.com/ericksonlopezf/dotnet-events/tree/main/docs) | [Web Portal](https://ericksonlopez.dev/events)

## Installation

```bash
dotnet add package EricksonLopez.Events.Contracts
```

## Quick Start

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Events.Attributes;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;

var metadata = new EventMetadataBuilder()
    .WithCorrelationId(CorrelationId.New())
    .WithTenantId(TenantId.From("tenant-us-east"))
    .WithSource("ordering-service")
    .Build();

var domainEvent = new OrderPlacedDomainEvent(EventId.New(), Guid.NewGuid(), 199.99m, DateTimeOffset.UtcNow);
EventEnvelope<OrderPlacedDomainEvent> envelope = EventEnvelope.Create(domainEvent, metadata);

[EventName("orders.order-placed")]
[EventVersion(1)]
[EventSource("ordering-service")]
public sealed record OrderPlacedDomainEvent(
    EventId Id,
    Guid OrderId,
    decimal TotalAmount,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed class OrderPlacedHandler : IEventHandler<OrderPlacedDomainEvent>
{
    public ValueTask HandleAsync(OrderPlacedDomainEvent eventInstance, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
```

> [!NOTE]
> **Identifier Scoping (ADR-011):** `TenantId` in this package carries event correlation and partition routing identity inside `EventMetadata` / `EventEnvelope<TEvent>` (tenant resolution and database isolation belong to `EricksonLopez.MultiTenancy`), and `CorrelationId` is a domain value object distinct from `Error.CorrelationId` in `EricksonLopez.Result`.

## Key Types & Capabilities

| Type / Extension | Responsibility | Native AOT |
|---|---|:---:|
| `IEvent`, `IDomainEvent`, `IIntegrationEvent` | Core immutable domain and cross-boundary integration event contracts | ✅ |
| `EventId`, `CorrelationId`, `CausationId`, `TenantId` | Stack-allocated `readonly record struct` identifiers (`EventId.New()` emits monotonic RFC 9562 UUIDv7) | ✅ |
| `EventMetadata`, `EventMetadataBuilder` | Ambient correlation, causation, tenant, source, content type, and `FrozenDictionary` headers | ✅ |
| `EventEnvelope`, `EventEnvelope<TEvent>`, `IEventEnvelope<TEvent>` | Immutable envelope wrapping event payloads with `EventType`, `EventVersion`, and `EventMetadata` | ✅ |
| `IEventBus`, `IEventPublisher`, `IEventSubscriber` | In-process publishing and subscription contracts (`ValueTask`-based) | ✅ |
| `IEventHandler<TEvent>`, `IEnvelopeEventHandler<TEvent>` | Typed payload and envelope handler contracts | ✅ |
| `EventTypeRegistry`, `StaticEventTypeRegistry` | Native AOT-safe event type/version metadata lookup registries | ✅ |
