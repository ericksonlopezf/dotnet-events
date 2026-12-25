# Level 10 — Enterprise Reference Architecture

> **Showcase Level 10** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level10_EnterpriseReferenceArchitecture.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level10_EnterpriseReferenceArchitecture.cs)

---

## 1. Overview

Composes an end-to-end layered enterprise flow (`Domain` -> `Application` -> `Infrastructure`):
1. Initializes `StaticEventTypeRegistry` from compile-time `GeneratedEventRegistry.CreateRegistry()`.
2. Configures `EventBus` with `AddGeneratedEventHandlers()`, `AddEventsTracePropagation()`, `PayloadValidationMiddleware`, and `CausationDepthLimitMiddleware`.
3. Emits a domain fact from `OrderAggregate`, translates to `OrderPlacedIntegrationEvent`, derives a causal child `OrderShippedIntegrationEvent` using `EventMetadata.CreateChildFrom()`, and roundtrips heterogeneous `IEventEnvelope` records through `InMemoryOutboxStore` using `PolymorphicEventEnvelopeJsonConverter`.

## 2. Key Patterns

```csharp
using System.Threading;
using EricksonLopez.Events.Bus.Extensions;
using EricksonLopez.Events.Envelopes;
using EricksonLopez.Events.Generated;
using EricksonLopez.Events.Metadata;
using EricksonLopez.Events.OpenTelemetry;
using EricksonLopez.Events.Registry;
using EricksonLopez.Events.Serialization.SystemTextJson;
using EricksonLopez.Events.Showcase.Support;

IEventTypeRegistry generatedRegistry = GeneratedEventRegistry.CreateRegistry();
StaticEventTypeRegistry.SetCurrent(generatedRegistry, allowOverride: true);

var outbox = new InMemoryOutboxStore(EventsJsonSerializerOptionsExtensions.CreateDefaultOptions(generatedRegistry));
EventMetadata childMetadata = EventMetadata.CreateChildFrom(rootEnvelope);
await outbox.EnqueueAsync(rootEnvelope, CancellationToken.None);
```
