# Level 00 — Conceptual & Invariant Foundation

> **Showcase Level 00** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level00_ConceptualAndInvariantFoundation.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level00_ConceptualAndInvariantFoundation.cs)

---

## 1. Purpose & Core Invariant

**EricksonLopez.Events** isolates immutable past-tense event contracts (`IEvent`, `IDomainEvent`, `IIntegrationEvent`), monotonic RFC 9562 UUIDv7 identity (`EventId.New()`), ambient `EventMetadata`, and zero-reflection in-process dispatch from external message brokers and persistence infrastructure.

## 2. Boundary Matrix (ADR-002)

| Concern | Package | Scope |
|---|---|---|
| Pure domain/integration contracts & UUIDv7 | `EricksonLopez.Events.Contracts` | In-Scope (Zero third-party dependencies) |
| In-process bus, middleware, execution strategies | `EricksonLopez.Events` | In-Scope |
| Native AOT `System.Text.Json` converters | `EricksonLopez.Events.Serialization.SystemTextJson` | In-Scope |
| CNCF CloudEvents v1.0.2 adapter | `EricksonLopez.Events.CloudEvents` | In-Scope |
| OpenTelemetry W3C propagation & metrics | `EricksonLopez.Events.OpenTelemetry` | In-Scope |
| Deterministic unit-test doubles & builders | `EricksonLopez.Events.Testing` | In-Scope |
| Compile-time registry, DI codegen & `ELE001`–`ELE007` | `EricksonLopez.Events.Generators` | In-Scope (Roslyn Analyzer/Generator) |
| Durable outbox / inbox / broker transport | `EricksonLopez.Outbox` / `EricksonLopez.Inbox` / `EricksonLopez.Messaging` | Out-of-Scope (Tier L3) |

## 3. Executable Verification (`Level00`)

```csharp
using System;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Identifiers;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.Showcase.Support;

var domainEvent = new OrderPlacedDomainEvent(
    EventId.New(),
    OrderId.New(),
    CustomerId.New(),
    Money.Usd(149.95m),
    DateTimeOffset.UtcNow);

EventMetadata metadata = EventMetadata.Create(
    correlationId: CorrelationId.New(),
    causationId: CausationId.From(domainEvent.Id),
    tenantId: TenantId.From("tenant-foundation"),
    source: "ordering-domain");

EventEnvelope<OrderPlacedDomainEvent> envelope = EventEnvelope.Create(domainEvent, metadata);
```
