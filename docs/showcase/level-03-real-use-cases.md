# Level 03 — Real-World Domain Scenarios (DDD & In-Memory Pub/Sub)

> **Showcase Level 03** | Source: [`samples/EricksonLopez.Events.Showcase/Levels/Level03_RealWorldDomainScenarios.cs`](../../samples/EricksonLopez.Events.Showcase/Levels/Level03_RealWorldDomainScenarios.cs)

---

## 1. Overview

Demonstrates Clean Architecture aggregate roots (`OrderAggregate`) emitting `IDomainEvent` facts, DI-free `InMemoryEventPublisher` subscribing/unsubscribing both `IEventHandler<T>` and `IEnvelopeEventHandler<T>`, and staging serialized `IEventEnvelope` messages into a local `InMemoryOutboxStore`.

## 2. Key Patterns

```csharp
using System.Threading;
using EricksonLopez.Events.Contracts;
using EricksonLopez.Events.Dispatch;
using EricksonLopez.Events.Showcase.Support;

var order = new OrderAggregate(OrderId.New(), CustomerId.New(), Money.Usd(599.00m));
order.Cancel("Customer requested modification");

var publisher = new InMemoryEventPublisher { MaxReentrancyDepth = 8 };
var placedHandler = new OrderPlacedDomainHandler();
var shippedEnvelopeHandler = new OrderShippedEnvelopeAuditHandler();

publisher.Subscribe<OrderPlacedDomainEvent>(placedHandler);
publisher.Subscribe<OrderShippedIntegrationEvent>(shippedEnvelopeHandler);

await ((IEventPublisher)publisher).PublishEnvelopeAsync(envelope, CancellationToken.None);

publisher.Unsubscribe<OrderPlacedDomainEvent>(placedHandler);
publisher.Unsubscribe<OrderShippedIntegrationEvent>(shippedEnvelopeHandler);
```
